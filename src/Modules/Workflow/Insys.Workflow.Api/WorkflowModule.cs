/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Workflow
 * CONFIDENTIALITY AND INTELLECTUAL PROPERTY NOTICE
 * This source code and its associated documentation contain confidential and
 * proprietary information belonging to OpenFactor Technology Group or its
 * applicable intellectual property rights holder.
 * This material is provided solely for authorised development, maintenance,
 * operation or evaluation purposes, as applicable. No person may reproduce,
 * modify, distribute, disclose, publish or otherwise use this material except
 * as expressly permitted by an applicable written agreement or licence.
 * No ownership rights or licence to any intellectual property are granted
 * by the inclusion of this notice, except as expressly provided in an
 * applicable written agreement or licence.
 * Third-party software, open-source components and customer-owned materials
 * remain subject to their respective ownership rights and applicable licences
 * or agreements.
 * UNAUTHORISED ACCESS, USE, COPYING OR DISCLOSURE IS PROHIBITED.
 * ============================================================================
 */
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Api.StaticData;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.StaticData.Contracts;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.Party.Contracts;
using Insys.Workflow.Api.StaticData;
using Insys.Workflow.Application;
using Insys.Workflow.Contracts;
using Insys.Workflow.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Workflow.Api;

public sealed record RejectApprovalRequest(string Reason);

/// <param name="Reason">Optional: why the checker approved (BR-001), kept on the approval as its decisionReason, at most 2000 characters.</param>
public sealed record ApproveApprovalRequest([property: System.ComponentModel.DataAnnotations.MaxLength(2000)] string? Reason);

public sealed record StartProcessRequest(string ProcessCode, [property: BuildingBlocks.Contracts.Approvals.TaskRecordTypeField(Startable = true)] string BusinessRefType, Guid BusinessRefId);

public sealed record AssignTaskRequest(Guid? AssigneeId);

/// <param name="ToState">The state the process moves to; it must be a defined transition from the current state.</param>
/// <param name="Variables">Values for the transition guard and the owning module's validation.</param>
public sealed record CompleteTaskRequest(string ToState, JsonElement? Variables);

/// <param name="ToState">The state the process moves to, one of the task's allowedTransitions; leave it out when there is only one ("done").</param>
/// <param name="Variables">Values for the transition guard and the owning module's validation.</param>
public sealed record CompleteMyTaskRequest([property: System.ComponentModel.DataAnnotations.MaxLength(20)] string? ToState, JsonElement? Variables);

public sealed record CaseNoteRequest(string Note);

public sealed record RejectChangeRequest(string Reason);

/// <summary>The Workflow module: approvals with delegated authority (WFL-004), process instances, tasks, SLA timers and escalation.</summary>
/// <summary>The static data change request a decision was made on.</summary>
public sealed record StaticDataDecision(Guid ChangeRequestId);

public sealed class WorkflowModule : IModule
{
    public string Name => "Workflow";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => WorkflowFunctions.All;

    /// <summary>A platform module: open to the operator tenant (ADR-024).</summary>
    public bool HoldsBusinessData => false;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        DescribeStaticFields();
        services.AddWorkflowInfrastructure();
    }

    /// <summary>The generated static data fields whose rules a client needs in the OpenAPI documents (API review, Wave 2 batch 1).</summary>
    private static void DescribeStaticFields()
    {
        const string expiresAfter = "How long an approval of this type waits for a decision before it expires: an ISO 8601 duration of at least one hour, "
            + "for example P14D or PT48H. An approval type with no row in force expires after 14 days.";
        const string currency = "The ISO 4217 currency the limit is in. A limit counts only for approvals in its currency; empty means the tenant's base currency.";
        foreach (var type in new[] { typeof(Infrastructure.StaticData.ApprovalExpiry), typeof(Infrastructure.StaticData.ApprovalExpiryInput) })
        {
            StateEnums.Describe(type, "expiresAfter", expiresAfter, "duration");
        }

        foreach (var type in new[] { typeof(Infrastructure.StaticData.DelegationAndApprovalAuthority), typeof(Infrastructure.StaticData.DelegationAndApprovalAuthorityInput) })
        {
            StateEnums.Describe(type, "currency", currency);
        }

        StateEnums.Describe(typeof(Application.AuthorityView), "currency", "The limit's ISO 4217 currency: the authority row's own, or the tenant's base currency when the row has none.");
        StateEnums.Describe(typeof(Application.ApprovalView), "screen",
            "The SCREEN function (its code) that opens the record the approval is about, for example PAYMENT_PAYOUT_BATCHES (BR-005); the console maps it to its route.");
        const string duration = "An ISO 8601 duration, for example P10D or PT48H.";
        foreach (var (type, field, description) in new (Type, string, string)[]
                 {
                     (typeof(Infrastructure.StaticData.CaseTimelines), "duration", "How long the step may take. " + duration),
                     (typeof(Infrastructure.StaticData.CaseTimelinesInput), "duration", "How long the step may take. " + duration),
                     (typeof(Infrastructure.StaticData.CaseTimelines), "maxExtension", "The most the step's timeline may be extended in all. " + duration),
                     (typeof(Infrastructure.StaticData.CaseTimelinesInput), "maxExtension", "The most the step's timeline may be extended in all. " + duration),
                     (typeof(Infrastructure.StaticData.CaseReportability), "queryWindow", "Business days from receipt (PPR 18.1). " + duration),
                     (typeof(Infrastructure.StaticData.CaseReportabilityInput), "queryWindow", "Business days from receipt (PPR 18.1). " + duration),
                     (typeof(Infrastructure.StaticData.CaseRetention), "retainFor", "From closure; 5 years (P5Y) when none is in force (OQ-106). " + duration),
                     (typeof(Infrastructure.StaticData.CaseRetentionInput), "retainFor", "From closure; 5 years (P5Y) when none is in force (OQ-106). " + duration),
                     (typeof(ExtendCaseRequest), "extendBy", "Counted as the step's timeline is (business or calendar days). " + duration),
                 })
        {
            StateEnums.Describe(type, field, description, "duration");
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        WorkflowStaticDataEndpoints.MapStaticData(api);
        var governance = api.MapGroup("").WithMetadata(new StaticDataEndpointMetadata());
        MapStaticDataDecisions(governance.MapGroup("/{module}/static/{entity}").WithTags("StaticData governance"), global: false);
        MapStaticDataDecisions(governance.MapGroup("/{module}/static/{entity}/global").WithTags("StaticData governance"), global: true);
        var workflow = api.MapGroup("/workflow").WithTags(Name);
        CaseEndpoints.Map(api, Name);

        var approvals = workflow.MapGroup("/approvals");
        approvals.MapGet("/decidable-count", async (IDispatcher dispatcher, IExecutionContext execution, ITenantContext tenant, IMemoryCache cache,
                CancellationToken ct) =>
            {
                // Cached for 30 seconds a user, so a badge on every page costs one count every 30 seconds at most; a decision shows within that.
                var key = $"decidable-count:{tenant.RequireTenantId()}:{execution.ActorId}";
                if (cache.TryGetValue(key, out DecidableCount? cached) && cached is not null)
                {
                    return Results.Ok(cached);
                }

                var result = await dispatcher.Query(new CountDecidableApprovals(), ct);
                if (result.IsSuccess)
                {
                    cache.Set(key, result.Value, TimeSpan.FromSeconds(30));
                }

                return result.ToHttp(Results.Ok);
            })
            .Produces<DecidableCount>(StatusCodes.Status200OK)
            .WithName("WorkflowCountDecidableApprovals")
            .WithSummary("How many approvals the signed-in user can decide now, up to 99")
            .WithDescription("The approvals that decidable=true on the approvals list gives (BR-004), counted up to 99; more is true when there are more. "
                + "Cached for 30 seconds for each user, so a new approval or a decision can take up to 30 seconds to show. Changes nothing.")
            .RequirePermission(WorkflowPermissions.ApprovalRead);
        approvals.MapGet("/", async (string? status, string? businessRefType, Guid? businessRefId, bool? decidable, string? cursor, int? limit, IDispatcher dispatcher,
                CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListApprovals(status, businessRefType, businessRefId, afterId, pageSize, decidable == true), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<ApprovalView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<ApprovalView>>(StatusCodes.Status200OK)
            .WithName("WorkflowListApprovals")
            .WithSummary("List approvals")
            .WithDescription("status is one of Requested, Approved, NotApplied, Rejected, Expired, Withdrawn (any case). With decidable=true, only the "
                + "approvals the signed-in user can decide now (BR-004): waiting, asked for by someone else, in their scope, with any permission the "
                + "requester named, and within their authority for the type and amount (as approving checks it); status is then ignored. Paging is "
                + "the same cursor paging, so a page can be shorter than limit only at the end.")
            .RequirePermission(WorkflowPermissions.ApprovalRead);

        workflow.MapGet("/approval-types", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListApprovalTypes(), ct)).ToHttp(rows => Results.Ok(rows)))
            .Produces<IReadOnlyList<ApprovalTypeName>>(StatusCodes.Status200OK)
            .WithName("WorkflowListApprovalTypes")
            .WithSummary("The approval types, with their names")
            .WithDescription("BR-138: every approvalType an approval or an authority row can carry, in code order, each with its label in the request's "
                + "language (Accept-Language among the tenant's languages, else English; a type with no name there shows its English name). The same for "
                + "every user, so a client may cache it for the session. Changes nothing.")
            .RequirePermission(WorkflowPermissions.ApprovalRead);

        approvals.MapGet("/my-authority", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new MyAuthority(), ct)).ToHttp(rows => Results.Ok(rows)))
            .Produces<IReadOnlyList<AuthorityView>>(StatusCodes.Status200OK)
            .WithName("WorkflowMyAuthority")
            .WithSummary("The signed-in user's approval authority")
            .WithDescription("BR-002, BR-081: all the authority approving checks for the signed-in user's roles today, one row per role, approval "
                + "type and scope, with the limit and its currency (the tenant's base currency when the row has none). basis DELEGATION rows come from "
                + "workflow/static/delegation-and-approval-authority; MODULE_LIMIT rows from a module's own limits, which replace the delegation table "
                + "for that approval type (Life claims by claim type: appliesTo claimType=DEATH); PERMISSION rows are static data approval types the "
                + "delegation table does not configure, which a holder of static_data.approve decides whatever the amount. Approving also checks the "
                + "record's scope and any permission the requester named: decidable=true on the approvals list gives the result per approval.")
            .RequirePermission(WorkflowPermissions.ApprovalRead);

        approvals.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetApproval(id), ct)).ToHttp(approval =>
                {
                    Concurrency.SetETag(http, approval.RowVersion);
                    return Results.Ok(approval);
                }))
            .Produces<ApprovalView>(StatusCodes.Status200OK)
            .WithName("WorkflowGetApproval")
            .WithSummary("Get an approval")
            .RequirePermission(WorkflowPermissions.ApprovalRead);

        approvals.MapPost("/{id:guid}/approve", (Guid id, ApproveApprovalRequest? request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new Approve(id, version, request?.Reason), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowApprove")
            .AlsoChecks(PartyPermissions.BankAccountVerify, "the approval is a bank account verification (businessRefType BANK_ACCOUNT; requiredPermission names it)")
            .AlsoChecks(PartyPermissions.MatchResolve, "the approval is a portal registration match resolution (businessRefType PARTY_MATCH; requiredPermission names it)")
            .AlsoChecks(PartyPermissions.DueDiligenceApproveEnhanced, "the approval clears enhanced due diligence (businessRefType DUE_DILIGENCE; requiredPermission names it)")
            .AlsoChecks(PartyPermissions.DueDiligenceOverrideRisk, "the approval overrides a risk class (businessRefType DUE_DILIGENCE_RISK_OVERRIDE; requiredPermission names it)")
            .AlsoChecks(PartyPermissions.DueDiligenceUnblock, "the approval unblocks a party's due diligence (businessRefType DUE_DILIGENCE_UNBLOCK; requiredPermission names it)")
            .AlsoChecks(Insys.General.Contracts.GeneralPermissions.PolicyNonRenew, "the approval is an insurer's non-renewal (businessRefType GENERAL_RENEWAL, type GENERAL_NON_RENEWAL; requiredPermission names it)")
            .WithSummary("Approve (not by the maker, within the checker's authority)")
            .WithDescription("The checker needs a role with authority for the approval type and, where there is an amount, a limit at least that amount (WFL-004). "
                + "The body is optional: a reason (BR-001) is kept as the approval's decisionReason, as a rejection's is. "
                + "A static data change approval (businessRefType STATIC_DATA_CHANGE) also needs the approve function of the table the change is for "
                + "(SD_{catalogue module}_APPROVE), as the table's own approve and reject operations do: 403 FUNCTION_NOT_GRANTED without it (ADR-026, SRS-002).")
            .WithEventualEffects("the decision reaches the record that asked for it (a static data version, product version, role assignment, bank "
                + "account, payment or claim instruction, first tenant administrator ...) and its own follow-ups, such as a product's publication; read that "
                + "record again to see it.")
            .RequirePermission(WorkflowPermissions.ApprovalApprove);

        approvals.MapPost("/{id:guid}/reject", (Guid id, RejectApprovalRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new Reject(id, request.Reason, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowReject")
            .AlsoChecks(PartyPermissions.BankAccountVerify, "the approval is a bank account verification (businessRefType BANK_ACCOUNT; requiredPermission names it)")
            .AlsoChecks(PartyPermissions.MatchResolve, "the approval is a portal registration match resolution (businessRefType PARTY_MATCH; requiredPermission names it)")
            .AlsoChecks(PartyPermissions.DueDiligenceApproveEnhanced, "the approval clears enhanced due diligence (businessRefType DUE_DILIGENCE; requiredPermission names it)")
            .AlsoChecks(PartyPermissions.DueDiligenceOverrideRisk, "the approval overrides a risk class (businessRefType DUE_DILIGENCE_RISK_OVERRIDE; requiredPermission names it)")
            .AlsoChecks(PartyPermissions.DueDiligenceUnblock, "the approval unblocks a party's due diligence (businessRefType DUE_DILIGENCE_UNBLOCK; requiredPermission names it)")
            .AlsoChecks(Insys.General.Contracts.GeneralPermissions.PolicyNonRenew, "the approval is an insurer's non-renewal (businessRefType GENERAL_RENEWAL, type GENERAL_NON_RENEWAL; requiredPermission names it)")
            .WithSummary("Reject, with a reason")
            .WithDescription("A static data change approval (businessRefType STATIC_DATA_CHANGE) also needs the approve function of the table the change is for "
                + "(SD_{catalogue module}_APPROVE), as the table's own approve and reject operations do: 403 FUNCTION_NOT_GRANTED without it (ADR-026, SRS-002).")
            .WithEventualEffects("the rejection reaches the record that asked for it, which is put back in a defined state (an expiry or withdrawal does the same); read that record again.")
            .RequirePermission(WorkflowPermissions.ApprovalApprove);

        approvals.MapPost("/{id:guid}/withdraw", (Guid id, RejectApprovalRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new WithdrawApproval(id, request.Reason, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowWithdraw")
            .WithSummary("Withdraw your own request for approval, with a reason")
            .WithDescription("Only the person who asked for it (403 APPROVAL_NOT_REQUESTER otherwise), while it is waiting. The record it was for is put "
                + "back as for a rejection.")
            .WithEventualEffects("the withdrawal reaches the record that asked for it, which is put back as for a rejection; read that record again.")
            .RequireSignedInUser();

        var processes = workflow.MapGroup("/processes");
        processes.MapPost("/", async (StartProcessRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new StartProcess(request.ProcessCode, request.BusinessRefType, request.BusinessRefId), ct)).ToHttp(id =>
                {
                    Concurrency.SetETag(http, 1);
                    return Results.Created($"/api/v1/workflow/processes/{id}", new { id });
                }))
            .Produces<CreatedId>(StatusCodes.Status201Created)
            .WithName("WorkflowStartProcess")
            .WithSummary("Start a process from the workflow definition in force")
            .RequirePermission(WorkflowPermissions.ProcessCreate)
            .RequireIdempotencyKey();

        processes.MapGet("/", async (string? businessRefType, Guid? businessRefId, Domain.Processes.ProcessStatus? status, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListProcesses(businessRefType, businessRefId, afterId, pageSize, status), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<ProcessView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<ProcessView>>(StatusCodes.Status200OK)
            .WithName("WorkflowListProcesses")
            .WithSummary("List process instances")
            .WithDescription("BR-170: a process stored with a record type that is not declared shows the declared type it matches once trimmed and "
                + "ignoring letter case, else its declared equivalent, else UNDECLARED (no screen), with the stored value in storedBusinessRefType (null "
                + "when the stored value is declared as it is). The businessRefType filter finds a process by the type its view shows: a declared type "
                + "also finds the stored values that match it trimmed and ignoring letter case, and UNDECLARED finds every process shown so; any other "
                + "value matches the stored value exactly.")
            .RequirePermission(WorkflowPermissions.ProcessRead);

        processes.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetProcess(id), ct)).ToHttp(process =>
                {
                    Concurrency.SetETag(http, process.RowVersion);
                    return Results.Ok(process);
                }))
            .Produces<ProcessView>(StatusCodes.Status200OK)
            .WithName("WorkflowGetProcess")
            .WithSummary("Get a process instance with its tasks and case notes")
            .RequirePermission(WorkflowPermissions.ProcessRead);

        foreach (var action in Enum.GetValues<ProcessAction>())
        {
            var verb = action.ToString().ToLowerInvariant();
            processes.MapPost($"/{{id:guid}}/{verb}", (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                    Versioned(http, version => dispatcher.Send(new ChangeProcess(id, action, version), ct)))
                .Produces(StatusCodes.Status204NoContent)
                .RequireIfMatch()
                .WithName($"Workflow{action}Process")
                .WithSummary($"{action} a process")
                .RequirePermission(WorkflowPermissions.ProcessUpdate);
        }

        processes.MapPost("/{id:guid}/notes", (Guid id, CaseNoteRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new AddCaseNote(id, request.Note, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowAddCaseNote")
            .WithSummary("Add a case note")
            .RequirePermission(WorkflowPermissions.ProcessUpdate);

        processes.MapPost("/{id:guid}/tasks/{taskId:guid}/assign", (Guid id, Guid taskId, AssignTaskRequest request, IDispatcher dispatcher, HttpContext http,
                CancellationToken ct) => Versioned(http, version => dispatcher.Send(new AssignTask(id, taskId, request.AssigneeId, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowAssignTask")
            .WithSummary("Assign or reassign a task; without an assignee the caller takes it")
            .RequirePermission(WorkflowPermissions.ProcessUpdate);

        processes.MapPost("/{id:guid}/tasks/{taskId:guid}/complete", (Guid id, Guid taskId, CompleteTaskRequest request, IDispatcher dispatcher, HttpContext http,
                CancellationToken ct) => Versioned(http, version => dispatcher.Send(new CompleteTask(id, taskId, request.ToState, request.Variables, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowCompleteTask")
            .WithSummary("Complete a task and move the process along a defined transition")
            .WithDescription("The transition guard is evaluated on the variables, then the owning module's validation (by DomainValidation code) runs; either can refuse.")
            .RequirePermission(WorkflowPermissions.ProcessUpdate);

        processes.MapPost("/{id:guid}/tasks/{taskId:guid}/escalate", async (Guid id, Guid taskId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new EscalateTask(id, taskId), ct)).ToHttp(version =>
                {
                    Concurrency.SetETag(http, version);
                    return Results.NoContent();
                }))
            .Produces(StatusCodes.Status204NoContent)
            .WithName("WorkflowEscalateTask")
            .WithSummary("Escalate a task to the next escalation level")
            .RequirePermission(WorkflowPermissions.ProcessUpdate);

        workflow.MapGet("/tasks", async (string? queueCode, Guid? assigneeId, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!OpenTaskCursors.TryDecode(cursor, out var after))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListOpenTasks(queueCode, assigneeId, pageSize, after), ct)).ToHttp(items =>
                    Results.Ok(new CursorPage<OpenTaskView>(items, items.Count == pageSize ? OpenTaskCursors.Encode(items[^1].Task) : null)));
            })
            .Produces<CursorPage<OpenTaskView>>(StatusCodes.Status200OK)
            .WithName("WorkflowListOpenTasks")
            .WithSummary("List open tasks by queue or assignee, earliest due first")
            .RequirePermission(WorkflowPermissions.ProcessRead);

        MapMyWork(workflow, approvals);
    }

    /// <summary>
    /// DE-025, DE-044: the caller's own tasks and requests, under functions every staff template holds, so no one needs the full task list
    /// (WORKFLOW_TASKS) or the approvals screen (WORKFLOW_APPROVALS) to see and work what is theirs.
    /// </summary>
    private static void MapMyWork(RouteGroupBuilder workflow, RouteGroupBuilder approvals)
    {
        var mine = workflow.MapGroup("/tasks/mine");
        mine.MapGet("/", async (string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!OpenTaskCursors.TryDecode(cursor, out var after))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListMyTasks(pageSize, after), ct)).ToHttp(items =>
                    Results.Ok(new CursorPage<MyTaskView>(items, items.Count == pageSize ? OpenTaskCursors.Encode(items[^1].DueAt, items[^1].Id) : null)));
            })
            .Produces<CursorPage<MyTaskView>>(StatusCodes.Status200OK)
            .WithName("WorkflowListMyTasks")
            .WithSummary("My open tasks, earliest due first")
            .WithDescription("DE-025: the open tasks assigned to the signed-in user, and the unassigned ones they serve: in a queue that is one of their roles "
                + "in effect, or of a process a function of theirs does (a held claim payment for whoever releases instructions, a parked delivery for "
                + "whoever retries them, a party match review for whoever resolves matches, and the step after an approval: docs/specs/addenda/my-work.md). "
                + "An unassigned task is listed only within the user's scope (F103) and never to the person its process excludes (the maker of a release, "
                + "SRS-002). Each item names its record (businessRefType, businessRefId and the screen that opens it) and the moves completing it may make; "
                + "a process stored with a record type no longer declared shows its equivalent, or UNDECLARED with no screen, and the stored value in "
                + "storedBusinessRefType (BR-170). "
                + "Never the full task list: that is WorkflowListOpenTasks.")
            .RequirePermission(WorkflowPermissions.OwnTaskRead);

        mine.MapGet("/{taskId:guid}", async (Guid taskId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetMyTask(taskId), ct)).ToHttp(task =>
                {
                    Concurrency.SetETag(http, task.RowVersion);
                    return Results.Ok(task);
                }))
            .Produces<MyTaskView>(StatusCodes.Status200OK)
            .WithName("WorkflowGetMyTask")
            .WithSummary("One of my open tasks")
            .WithDescription("As my tasks lists it, with its ETag (the process's version) for claiming and completing it. 404 when it isn't one of my open tasks.")
            .RequirePermission(WorkflowPermissions.OwnTaskRead);

        mine.MapPost("/{taskId:guid}/claim", (Guid taskId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new ClaimMyTask(taskId, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowClaimMyTask")
            .WithSummary("Take one of my tasks: assign an unassigned task I serve to me")
            .WithDescription("If-Match is the task's rowVersion from my tasks (its process's). Claiming a task already mine changes nothing; one someone else "
                + "took is refused (409 TASK_CLAIMED_BY_ANOTHER), as is one I don't serve (403 TASK_NOT_YOURS) or whose process excludes me (403 "
                + "MAKER_CHECKER_SAME_PERSON).")
            .RequirePermission(WorkflowPermissions.OwnTaskUpdate);

        mine.MapPost("/{taskId:guid}/complete", (Guid taskId, CompleteMyTaskRequest? request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new CompleteMyTask(taskId, request?.ToState, request?.Variables, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowCompleteMyTask")
            .WithSummary("Complete one of my tasks")
            .WithDescription("toState is one of the task's allowedTransitions; with only one (most tasks, and every informational one) the body may be left out: "
                + "\"done\". An unassigned task I serve is taken by me as it completes. The transition guard and the owning module's validation apply, as on "
                + "WorkflowCompleteTask. A task its record closes (the step after an approval, a parked delivery) also closes by itself when the record moves on.")
            .RequirePermission(WorkflowPermissions.OwnTaskUpdate);

        approvals.MapGet("/mine", async (string? status, bool? includeOlder, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var beforeId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListMyApprovals(status, beforeId, pageSize, includeOlder ?? false), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<ApprovalView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<ApprovalView>>(StatusCodes.Status200OK)
            .WithName("WorkflowListMyApprovals")
            .WithSummary("My requests for approval, newest first")
            .WithDescription("DE-044: the approvals the signed-in user asked for, with their status and decision (checkerId, decisionReason, decidedAt). status "
                + "is one of Requested, Approved, NotApplied, Rejected, Expired, Withdrawn (any case). The requester is told of each decision by a task in my "
                + "tasks: APPROVAL_OUTCOME when approved or rejected (informational), APPROVAL_FOLLOW_UP when it expired, was withdrawn for them or was "
                + "not applied. WFL-007 (OQ-232 slice 3): with no status and includeOlder false (the default), the list holds the approvals still waiting "
                + "(Requested, NotApplied) and those decided within the tenant's requester window (workflow/static/requester-window, 30 days by default) of "
                + "their decidedAt. Older ones stay findable: by status, with includeOlder=true, and by ID (WorkflowGetMyApproval).")
            .RequirePermission(WorkflowPermissions.OwnApprovalRead);

        approvals.MapGet("/mine/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetMyApproval(id), ct)).ToHttp(approval =>
                {
                    Concurrency.SetETag(http, approval.RowVersion);
                    return Results.Ok(approval);
                }))
            .Produces<ApprovalView>(StatusCodes.Status200OK)
            .WithName("WorkflowGetMyApproval")
            .WithSummary("One of my requests for approval")
            .WithDescription("With its status, decision and ETag, for withdrawing it. 404 when someone else asked for it.")
            .RequirePermission(WorkflowPermissions.OwnApprovalRead);

        approvals.MapPost("/mine/{id:guid}/withdraw", (Guid id, RejectApprovalRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new WithdrawApproval(id, request.Reason, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WorkflowWithdrawMyRequest")
            .WithSummary("Withdraw one of my requests for approval, with a reason")
            .WithDescription("DE-044: as WorkflowWithdraw, from my requests, without the approvals screen. If-Match is the approval's rowVersion from my requests. "
                + "Only while it waits, and only my own (403 APPROVAL_NOT_REQUESTER otherwise).")
            .WithEventualEffects("the withdrawal reaches the record that asked for it, which is put back as for a rejection; read that record again.")
            .RequirePermission(WorkflowPermissions.OwnApprovalWithdraw);
    }

    /// <summary>
    /// Approve and reject for every static data table, on the same paths as each table's lifecycle actions. The change
    /// request is found through Static Data's public query and decided as a Workflow approval (ADR-009).
    /// </summary>
    private static void MapStaticDataDecisions(RouteGroupBuilder group, bool global)
    {
        // ADR-026: the table's catalogue module's approve function, found from the route when the request comes.
        group.WithMetadata(new BuildingBlocks.Api.Functions.StaticDataDecisionFunctionMetadata());
        var suffix = global ? "Global" : "";
        var approve = group.MapPost("/{code}/versions/{versionNumber:int}/approve", (string module, string entity, string code, int versionNumber,
                IEnumerable<ModuleStaticDataTables> modules, IStaticDataChangeLookup lookup, ITenantContext tenant, IDispatcher dispatcher, CancellationToken ct) =>
                DecideStaticDataChange(modules, lookup, tenant, dispatcher, module, entity, code, versionNumber, global, approve: true, reason: null, ct))
            .Produces<StaticDataDecision>(StatusCodes.Status200OK)
            .WithName($"ApproveStaticDataChange{suffix}")
            .WithSummary("Approve the pending change of a static data version")
            .WithDescription("The checker must not be the maker for Tier 1 and Tier 2 data (SDM-003). Workflow records the approval; the owning module then marks the version approved.");

        var reject = group.MapPost("/{code}/versions/{versionNumber:int}/reject", (string module, string entity, string code, int versionNumber,
                RejectChangeRequest request, IEnumerable<ModuleStaticDataTables> modules, IStaticDataChangeLookup lookup, ITenantContext tenant,
                IDispatcher dispatcher, CancellationToken ct) =>
                DecideStaticDataChange(modules, lookup, tenant, dispatcher, module, entity, code, versionNumber, global, approve: false, request.Reason, ct))
            .Produces<StaticDataDecision>(StatusCodes.Status200OK)
            .WithName($"RejectStaticDataChange{suffix}")
            .WithSummary("Reject the pending change of a static data version; it returns to draft");

        if (global)
        {
            approve.RequirePlatformPermission(StaticDataPermissions.Approve);
            reject.RequirePlatformPermission(StaticDataPermissions.Approve);
        }
        else
        {
            approve.RequirePermission(StaticDataPermissions.Approve);
            reject.RequirePermission(StaticDataPermissions.Approve);
        }
    }

    private static async Task<IResult> DecideStaticDataChange(IEnumerable<ModuleStaticDataTables> modules, IStaticDataChangeLookup lookup, ITenantContext tenant,
        IDispatcher dispatcher, string module, string entity, string code, int version, bool global, bool approve, string? reason, CancellationToken ct)
    {
        var descriptor = modules.Where(m => m.ModuleRoute == module).SelectMany(m => m.Descriptors).FirstOrDefault(d => d.EntityRoute == entity);
        if (descriptor is null)
        {
            return Problems.For(BuildingBlocks.Domain.ErrorCodes.NotFound, "There is no such static data entity.", StatusCodes.Status404NotFound);
        }

        if (await lookup.PendingChange(tenant.RequireTenantId(), descriptor.EntityCode, code, version, global, ct) is not { } changeRequestId)
        {
            return Problems.For(BuildingBlocks.Domain.ErrorCodes.NotFound,
                "No change request is pending for this version. Submit it first; a just-submitted change appears within seconds.", StatusCodes.Status404NotFound);
        }

        return (await dispatcher.Send(new DecideByReference(StaticDataApprovals.BusinessRefType, changeRequestId, approve, reason), ct))
            .ToHttp(_ => Results.Ok(new StaticDataDecision(changeRequestId)));
    }

    private static async Task<IResult> Versioned(HttpContext http, Func<long, Task<BuildingBlocks.Domain.Result<long>>> send)
    {
        var expected = Concurrency.ExpectedVersion(http.Request);
        if (expected.IsFailure)
        {
            return Problems.For(expected.Error);
        }

        return (await send(expected.Value)).ToHttp(version =>
        {
            Concurrency.SetETag(http, version);
            return Results.NoContent();
        });
    }
}

/// <summary>The open task list's cursor (BR-028): the last task's due time and ID, as the list is ordered.</summary>
internal static class OpenTaskCursors
{
    public static string Encode(TaskView last) => Encode(last.DueAt, last.Id);

    public static string Encode(DateTimeOffset dueAt, Guid id) => Cursor.EncodeKey($"{dueAt.UtcTicks}|{id:N}");

    public static bool TryDecode(string? cursor, out OpenTaskCursor? after)
    {
        after = null;
        if (!Cursor.TryDecodeKey(cursor, out var key))
        {
            return false;
        }

        if (key is null)
        {
            return true;
        }

        var parts = key.Split('|');
        if (parts.Length != 2 || !long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks) || !Guid.TryParseExact(parts[1], "N", out var id)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return false;
        }

        after = new OpenTaskCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}
