/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : ClaimsFramework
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
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.ClaimsFramework.Api.StaticData;
using Insys.ClaimsFramework.Application;
using Insys.ClaimsFramework.Contracts;
using Insys.ClaimsFramework.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.ClaimsFramework.Api;

/// <summary>Asking for evidence of a type (BR-039: its own schema; it takes no document).</summary>
public sealed record EvidenceRequest([property: BuildingBlocks.Domain.CodeList(CodeLists.EvidenceTypes, "code")] string EvidenceType);

/// <summary>Recording evidence received (BR-039): always as a stored document.</summary>
/// <param name="DocumentId">The stored document that is the evidence (Documents); required.</param>
public sealed record RecordEvidenceRequest([property: BuildingBlocks.Domain.CodeList(CodeLists.EvidenceTypes, "code")] string EvidenceType,
    [property: BuildingBlocks.Domain.RequiredField] Guid DocumentId);

/// <param name="Reason">Why the reserve moves; required (OQ-079: an assessor adjusts a claim's reserve with a reason).</param>
public sealed record ReserveRequest(ReserveAction Action, [property: BuildingBlocks.Domain.CodeList(CodeLists.ReserveTypes, "code")] string ReserveType, decimal Amount,
    string Currency, string Reason);

public sealed record DraftInstructionRequest(string InstructionRef, Guid PayeePartyId, Guid BankAccountId, decimal Amount, decimal ApprovedAmount, string Currency,
    [property: BuildingBlocks.Domain.CodeList(CodeLists.ReserveTypes, "code")] string ReserveType);

public sealed record PayeeRequest(Guid PayeePartyId, Guid BankAccountId);

/// <summary>
/// The ClaimsFramework module: what the domain claims share (CLM-001): claim numbers (CLM-005), evidence,
/// communications, fraud indicators, reserves and recoveries as financial movements (CLM-004), and claim payment
/// instructions released only after maker-checker approval (SRS-002). The domains own adjudication (CLM-002).
/// </summary>
public sealed class ClaimsFrameworkModule : IModule
{
    public string Name => "ClaimsFramework";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => ClaimsFrameworkFunctions.All;

    /// <summary>Business commands wait for the tenant to be activated (onboarding readiness).</summary>
    public bool TransactsBusiness => true;

    /// <summary>F005: its commands create or change a customer's business, so they are checked against the request's channel.</summary>
    public bool ChannelScoped => true;

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddClaimsFrameworkInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        AuditTargetTypes.Register(nameof(Domain.Claims.ClaimFinancials)); // an aggregate kept as movements, not an IAggregateRoot
        ClaimsFrameworkStaticDataEndpoints.MapStaticData(api);
        var claims = api.MapGroup("/claims").WithTags(Name).ETagsFromRowVersion();

        claims.MapPost("/fraud-cases", async (OpenFraudCase r, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/claims/fraud-cases/{v.Id}", v)))
            .Produces<FraudCaseView>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("ClaimsOpenFraudCase").WithSummary("Open a fraud case on a Life or General claim or policy (F058); hidden from portals and its subject").RequirePermission(ClaimsPermissions.FraudCaseCreate).RequireIdempotencyKey();
        claims.MapGet("/fraud-cases", async (string? status, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var after))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var size = Cursor.ClampLimit(limit);
                return (await dispatcher.Send(new ReadFraudCases(after, size, status), ct)).ToHttp(items => Results.Ok(new CursorPage<FraudCaseView>(items, items.Count == size ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<FraudCaseView>>(StatusCodes.Status200OK).WithName("ClaimsListFraudCases").WithSummary("Fraud cases, for the fraud function, optionally by status (DE-053); every read is audited")
            .WithKnownValues("status", [Domain.Claims.FraudCaseStatus.Opened, Domain.Claims.FraudCaseStatus.Investigating, Domain.Claims.FraudCaseStatus.Concluded], "OPENED, INVESTIGATING or CONCLUDED.").RequirePermission(ClaimsPermissions.FraudCaseRead);
        claims.MapGet("/fraud-cases/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ReadFraudCase(id), ct)).ToHttp(Results.Ok))
            .Produces<FraudCaseView>(StatusCodes.Status200OK).WithName("ClaimsGetFraudCase").WithSummary("A fraud case, for the fraud function; every read is audited").RequirePermission(ClaimsPermissions.FraudCaseRead);
        claims.MapPost("/fraud-cases/{id:guid}/assign", async (Guid id, AssignFraudRequest r, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new AssignFraudInvestigator(id, r.InvestigatorId), ct)).ToHttp(Results.Ok))
            .Produces<FraudCaseView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status409Conflict).TakesIfMatch()
            .WithName("ClaimsAssignFraudInvestigator").WithSummary("Name the investigator").RequirePermission(ClaimsPermissions.FraudCaseUpdate);
        claims.MapPost("/fraud-cases/{id:guid}/conclude", async (Guid id, ConcludeFraudRequest r, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ConcludeFraudCase(id, r.Outcome, r.Reason), ct)).ToHttp(Results.Ok))
            .Produces<FraudCaseView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity).TakesIfMatch()
            .WithName("ClaimsConcludeFraudCase").WithSummary("The investigator concludes; holding or releasing a claim stays a person's separate act").RequirePermission(ClaimsPermissions.FraudCaseUpdate);

        claims.MapPost("/claims", async (AllocateClaimNumber r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(r, ct)).ToHttp(view => Results.Created($"/api/v1/claims/claims/{view.ClaimNumber}", view)))
            .Produces<ClaimView>(StatusCodes.Status201Created)
            .RequireIdempotencyKey()
            .WithName("ClaimsAllocateNumber")
            .WithSummary("Register a domain claim and allocate its claim number; a repeat returns the same number (CLM-005)")
            .RequirePermission(ClaimsPermissions.ClaimCreate);

        claims.MapGet("/claims", async (string? claimNumber, [System.ComponentModel.Description("LIFE, GENERAL or HEALTH")] string? domain, Guid? policyRef,
                [System.ComponentModel.Description("An instant (ISO 8601 with its offset): claims registered at or after it")] DateTimeOffset? registeredFrom,
                [System.ComponentModel.Description("An instant (ISO 8601 with its offset): claims registered before it")] DateTimeOffset? registeredTo,
                string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var after))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var size = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new SearchClaimRegister(claimNumber, domain?.ToUpperInvariant(), policyRef, registeredFrom, registeredTo, after, size), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<ClaimRegisterSummary>(items, items.Count == size ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<ClaimRegisterSummary>>(StatusCodes.Status200OK)
            .WithName("ClaimsSearchRegister")
            .WithSummary("Search the claim register across domains by number, domain, policy and registration time (BR-034)")
            .RequirePermission(ClaimsPermissions.ClaimRead);

        claims.MapGet("/claims/{claimNumber}", async (string claimNumber, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetClaim(claimNumber), ct)).ToHttp(Results.Ok))
            .Produces<ClaimView>(StatusCodes.Status200OK)
            .WithName("ClaimsGet")
            .WithSummary("Get a claim's registration, evidence and fraud indicator hits")
            .RequirePermission(ClaimsPermissions.ClaimRead);

        claims.MapGet("/claims/{claimNumber}/communications", async (string claimNumber, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListClaimCommunications(claimNumber), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<ClaimCommunicationView>>(StatusCodes.Status200OK)
            .WithName("ClaimsListCommunications")
            .WithSummary("List a claim's communications, newest first: each inbound or outbound entry of its correspondence log")
            .WithDescription("Notices sent by Communications are logged here as outbound on their channel. The claim's view keeps the count.")
            .RequirePermission(ClaimsPermissions.ClaimRead);

        claims.MapGet("/evidence-requests", async ([System.ComponentModel.Description("REQUESTED (still outstanding) or RECEIVED")] string? status,
                string? evidenceType, [System.ComponentModel.Description("LIFE, GENERAL or HEALTH")] string? domain, string? claimNumber, string? cursor, int? limit,
                IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var after))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var size = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new SearchEvidenceRequests(status, evidenceType, domain?.ToUpperInvariant(), claimNumber, after, size), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<EvidenceRequestView>(items, items.Count == size ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<EvidenceRequestView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("ClaimsSearchEvidenceRequests")
            .WithSummary("List evidence requests across claims, by status, evidence type, domain or claim number, on claims in the caller's scope (DE-054)")
            .WithDescription("status=REQUESTED lists the evidence still outstanding. In id order, a page at a time: pass nextCursor back as cursor.")
            .RequirePermission(ClaimsPermissions.ClaimRead);

        claims.MapPost("/claims/{claimNumber}/evidence-requests", async (string claimNumber, EvidenceRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RequestEvidence(claimNumber, r.EvidenceType), ct)).ToHttp(Results.Ok))
            .Produces<ClaimView>(StatusCodes.Status200OK)
            .RequireIdempotencyKey()
            .WithName("ClaimsRequestEvidence")
            .WithSummary("Request evidence of a type")
            .RequirePermission(ClaimsPermissions.ClaimUpdate);

        claims.MapPost("/claims/{claimNumber}/evidence", async (string claimNumber, RecordEvidenceRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RecordEvidence(claimNumber, r.EvidenceType, r.DocumentId), ct)).ToHttp(Results.Ok))
            .Produces<ClaimView>(StatusCodes.Status200OK)
            .RequireIdempotencyKey()
            .WithName("ClaimsRecordEvidence")
            .WithSummary("Record evidence received, as a stored document")
            .RequirePermission(ClaimsPermissions.ClaimUpdate);

        claims.MapPost("/claims/{claimNumber}/communications", async (string claimNumber, RecordCommunication r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(r with { ClaimNumber = claimNumber }, ct)).ToHttp(Results.Ok))
            .Produces<ClaimView>(StatusCodes.Status200OK)
            .RequireIdempotencyKey()
            .WithName("ClaimsRecordCommunication")
            .WithSummary("Record a communication on a claim")
            .RequirePermission(ClaimsPermissions.ClaimUpdate);

        claims.MapPost("/claims/{claimNumber}/fraud-evaluations", async (string claimNumber, JsonElement facts, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new EvaluateFraudIndicators(claimNumber, facts), ct)).ToHttp(Results.Ok))
            .Produces<ClaimView>(StatusCodes.Status200OK)
            .RequireIdempotencyKey()
            .WithName("ClaimsEvaluateFraud")
            .WithSummary("Evaluate the fraud indicators in force against the claim's facts")
            .WithDescription("The body is an object of facts by name, each a number, string or boolean (for example {\"days_since_inception\": 12}). "
                + "GET /claims/fraud-indicators lists the indicators in force and the facts each reads; an indicator whose facts are not all given is "
                + "skipped and recorded with the missing ones (F009).")
            .RequirePermission(ClaimsPermissions.ClaimUpdate);

        claims.MapGet("/fraud-indicators", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListFraudIndicatorFacts(), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<FraudIndicatorFactsView>>(StatusCodes.Status200OK)
            .WithName("ClaimsListFraudIndicatorFacts")
            .WithSummary("The fraud indicators in force and the facts each reads, for ClaimsEvaluateFraud (BR-039)")
            .RequirePermission(ClaimsPermissions.ClaimUpdate);

        claims.MapGet("/claims/{claimNumber}/financials", async (string claimNumber, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetFinancials(claimNumber), ct)).ToHttp(Results.Ok))
            .Produces<FinancialsView>(StatusCodes.Status200OK)
            .WithName("ClaimsGetFinancials")
            .WithSummary("Get a claim's financial movements and outstanding reserves (CLM-004)")
            .RequirePermission(ClaimsPermissions.FinancialsRead);

        claims.MapPost("/claims/{claimNumber}/reserves", async (string claimNumber, ReserveRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MoveReserve(claimNumber, r.Action, r.ReserveType, r.Amount, r.Currency, r.Reason), ct)).ToHttp(Results.Ok))
            .Produces<FinancialsView>(StatusCodes.Status200OK)
            .RequireIdempotencyKey()
            .WithName("ClaimsMoveReserve")
            .WithSummary("Set or change a reserve, or record a recovery, with a reason; a reserve never goes below zero")
            .RequirePermission(ClaimsPermissions.FinancialsUpdate);

        claims.MapPost("/claims/{claimNumber}/payment-instructions", async (string claimNumber, DraftInstructionRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DraftInstruction(claimNumber, r.InstructionRef, r.PayeePartyId, r.BankAccountId, r.Amount, r.ApprovedAmount, r.Currency, r.ReserveType), ct))
                .ToHttp(view => Results.Created($"/api/v1/claims/payment-instructions/{view.Id}", view)))
            .Produces<InstructionView>(StatusCodes.Status201Created)
            .RequireIdempotencyKey()
            .WithName("ClaimsDraftInstruction")
            .WithSummary("Draft a claim payment within the approved amount; a repeat reference returns the same instruction (PAY-001)")
            .RequirePermission(ClaimsPermissions.InstructionCreate);

        claims.MapGet("/claims/{claimNumber}/payment-instructions", async (string claimNumber, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListInstructions(claimNumber), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<InstructionView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ClaimsListInstructions")
            .WithSummary("A claim's payment instructions, oldest first, each with its payment once created (GAP-036)")
            .RequirePermission(ClaimsPermissions.InstructionRead);

        claims.MapGet("/payment-instructions", async (Domain.Claims.InstructionStatus? status,
                [System.ComponentModel.Description("true: only instructions held (heldReason set); false: only those not held")] bool? held, string? claimNumber,
                string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var after))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var size = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new SearchInstructions(status, held, claimNumber, after, size), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<InstructionView>(items, items.Count == size ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<InstructionView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("ClaimsSearchInstructions")
            .WithSummary("List payment instructions across claims, by status, held or claim number, on claims in the caller's scope (DE-029)")
            .RequirePermission(ClaimsPermissions.InstructionRead);

        claims.MapGet("/payment-instructions/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetInstruction(id), ct)).ToHttp(Results.Ok))
            .Produces<InstructionView>(StatusCodes.Status200OK)
            .WithName("ClaimsGetInstruction")
            .WithSummary("Get a claim payment instruction")
            .RequirePermission(ClaimsPermissions.InstructionRead);

        claims.MapPost("/payment-instructions/{id:guid}/submit", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ChangeInstruction(id, InstructionAction.Submit), ct)).ToHttp(Results.Ok))
            .Produces<InstructionView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("ClaimsSubmitInstruction")
            .WithSummary("Submit for a second person's approval in Workflow (SRS-002)")
            .RequirePermission(ClaimsPermissions.InstructionCreate)
            .HasApprovalFlow();

        claims.MapPost("/payment-instructions/{id:guid}/release", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ChangeInstruction(id, InstructionAction.Release), ct)).ToHttp(Results.Ok))
            .Produces<InstructionView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("ClaimsReleaseInstruction")
            .WithSummary("Release an approved instruction to Payments, within the outstanding reserve")
            .RequirePermission(ClaimsPermissions.InstructionRelease);

        claims.MapPost("/payment-instructions/{id:guid}/retry", async (Guid id, PayeeRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RetryInstruction(id, r.PayeePartyId, r.BankAccountId), ct)).ToHttp(Results.Ok))
            .Produces<InstructionView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("ClaimsRetryInstruction")
            .WithSummary("Release a failed instruction again, as a new payment; new payee or bank details are approved by a second person first (SRS-002)")
            .RequirePermission(ClaimsPermissions.InstructionRelease);

        claims.MapPost("/payment-instructions/{id:guid}/redirect", async (Guid id, PayeeRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RedirectInstruction(id, r.PayeePartyId, r.BankAccountId), ct)).ToHttp(Results.Ok))
            .Produces<InstructionView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("ClaimsRedirectInstruction")
            .WithSummary("Redirect an approved instruction to another payee or bank account; a second person approves it before release (SRS-002)")
            .RequirePermission(ClaimsPermissions.InstructionRelease);
    }
}

public sealed record AssignFraudRequest(Guid InvestigatorId);

public sealed record ConcludeFraudRequest([property: BuildingBlocks.Domain.OneOf(Domain.Claims.FraudOutcomes.Confirmed, Domain.Claims.FraudOutcomes.NotConfirmed)] string Outcome, string Reason);
