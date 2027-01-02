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
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Communications.Contracts;
using Insys.Identity.Contracts;
using Insys.Workflow.Contracts;
using Insys.Workflow.Domain.Approvals;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Workflow.Application;

/// <summary>Requests the approvals' emails (WFL-007) through Workflow's outbox, in the consumer's transaction.</summary>
public interface IApprovalNotices
{
    void Request(NotificationRequested notice, Guid approvalId, DateTimeOffset now);
}

/// <summary>
/// Whether the signed-in user could approve the approval now, by approving's rules (BR-156, <see cref="ApprovalDecision.ApproveRefusal"/>), in its own
/// transaction under the tenant's row-level security. Used by <see cref="ApprovalApprovers"/> in a scope of each candidate's own; no endpoint.
/// </summary>
public sealed record CheckMyDecision(Guid ApprovalId) : IQuery<ApprovalDecidability>;

internal sealed class CheckMyDecisionHandler(IApprovalRepository approvals, ApprovalDecision decision, IExecutionContext execution)
    : IQueryHandler<CheckMyDecision, ApprovalDecidability>
{
    public async Task<Result<ApprovalDecidability>> Handle(CheckMyDecision query, CancellationToken cancellationToken)
    {
        if (Checker.Require(execution) is not { IsSuccess: true } checker || await approvals.Get(query.ApprovalId, cancellationToken) is not { } approval)
        {
            return new ApprovalDecidability(false, ErrorCodes.NotFound);
        }

        var refusal = await decision.ApproveRefusal(approval, checker.Value, cancellationToken);
        return new ApprovalDecidability(refusal is null, refusal);
    }
}

/// <summary>A user who could decide an approval's waiting level, with the roles in effect that made them one (for queue addresses).</summary>
public sealed record Approver(Guid UserId, IReadOnlyCollection<string> RoleCodes);

/// <summary>
/// WFL-007 (Ade's decisions record of 2 January 2027, row Slice 2): the "approvers" of an approval's waiting level are every user with the authority,
/// scope and function to decide it. Found as the inbox finds what a user may decide (BR-004), not by a second copy of its rules: each active staff person
/// holding the approvals screen's approve function (WORKFLOW_APPROVE) is resolved from their own role assignments, as a request of theirs would be, and
/// asked <see cref="ApprovalDecision.ApproveRefusal"/> in a scope of their own. The scope only reads: nothing is done as them. The maker, anyone who decided
/// an earlier level and anyone the owning module excludes are refused by that check (<see cref="CheckMyDecision"/>, read in the candidate's scope), so the requester is never told as an approver of their own request.
/// </summary>
public sealed class ApprovalApprovers(IServiceScopeFactory scopes, IPrincipalResolver principals, IUserRoleQuery roles, ITenantContext tenant, IBusinessDate businessDate)
{
    /// <summary>The approvals screen's approve function (WorkflowFunctions): the inbox's approve action.</summary>
    public const string ApproveFunction = "WORKFLOW_APPROVE";

    public async Task<IReadOnlyList<Approver>> For(Approval approval, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var approvers = new List<Approver>();
        if (approval.Status != ApprovalStatus.Requested)
        {
            return approvers;
        }

        foreach (var userId in await roles.ActiveStaffHolders(tenantId, ApproveFunction, businessDate.Today, cancellationToken))
        {
            // SRS-002, BR-109: never the requester, nor the reserved system requester; ApproveRefusal refuses them too.
            if (userId == approval.MakerId || MakerChecker.IsSystem(userId)
                || await principals.ResolveUserForCheck(tenantId, userId, cancellationToken) is not { External: null } principal
                || principal.UserId != userId || principal.Functions?.Usable.Contains(ApproveFunction) != true
                || !principal.Permissions.Contains(WorkflowPermissions.ApprovalApprove))
            {
                continue;
            }

            await using var scope = scopes.CreateAsyncScope();
            var execution = scope.ServiceProvider.GetRequiredService<ExecutionScope>();
            execution.InitialiseForUser(tenantId, userId.ToString(), principal.Permissions, null, principal.Grants, clientId: null, principal.RoleCodes,
                external: null, multiFactor: false, principal.ConfigurationOnly, principal.Functions);
            if (await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new CheckMyDecision(approval.Id), cancellationToken) is { IsSuccess: true, Value.CanApprove: true })
            {
                approvers.Add(new Approver(userId, principal.RoleCodes ?? []));
            }
        }

        return approvers;
    }
}

/// <summary>
/// WFL-007 (OQ-232 slice 2; X2): emails to approvers and requesters, besides the inbox. Three notices, each from Workflow's own events:
/// <list type="bullet">
/// <item>APPROVAL_REQUESTED, when an approval is opened (ApprovalOpened) and when a lower level is approved (ApprovalLevelDecided), to every approver of
/// the level it now waits for; where a role an approver holds has a queue address (communication.cfg_staff_queue_addresses), to that address instead
/// of the role's users;</item>
/// <item>APPROVAL_LEVEL_DECIDED, when a lower level is approved, to the requester;</item>
/// <item>APPROVAL_DECIDED, when it is granted or rejected (ApprovalGranted, ApprovalRejected with ending REJECTED), to the requester.</item>
/// </list>
/// An approval the platform raised (BR-109) has no requester to tell. Each is a staff notice (X2) with business references only; a user may turn each
/// off (Communications' email preferences), and the inbox always shows the approval. A redelivered event sends nothing twice (the inbox).
/// </summary>
public sealed class ApprovalEmails(IApprovalRepository approvals, ApprovalApprovers approvers, IStaffQueueAddresses queues, IApprovalNotices notices,
    ITenantContext tenant, IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<Contracts.ApprovalOpened>,
    IIntegrationEventHandler<Contracts.ApprovalLevelDecided>,
    IIntegrationEventHandler<Contracts.ApprovalGranted>,
    IIntegrationEventHandler<Contracts.ApprovalRejected>
{
    public async Task Handle(Contracts.ApprovalOpened opened, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        // Under the tenant's row-level security: an event naming another tenant's approval finds nothing.
        if (await approvals.Get(opened.ApprovalId, cancellationToken) is { ApprovedLevels: 0 } approval)
        {
            await TellApprovers(approval, cancellationToken);
        }
    }

    public async Task Handle(Contracts.ApprovalLevelDecided decided, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await approvals.Get(decided.ApprovalId, cancellationToken) is not { } approval)
        {
            return;
        }

        TellRequester(approval, NotificationTypes.ApprovalLevelDecided, decided.Level, "APPROVED");

        // The next level's approvers, unless the approval has moved on since (decided, or a later level approved): that event tells its own.
        if (approval.ApprovedLevels == decided.Level)
        {
            await TellApprovers(approval, cancellationToken);
        }
    }

    public async Task Handle(Contracts.ApprovalGranted granted, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await approvals.Get(granted.ApprovalId, cancellationToken) is { } approval)
        {
            TellRequester(approval, NotificationTypes.ApprovalDecided, approval.RequiredLevels, "APPROVED");
        }
    }

    public async Task Handle(Contracts.ApprovalRejected rejected, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        // TODO(spec): "approval decided" is read as a checker's decision; an approval that expired or was withdrawn is told by the requester's follow-up
        // task, as before (OQ-246).
        if (rejected.Ending == ApprovalEndings.Rejected && await approvals.Get(rejected.ApprovalId, cancellationToken) is { } approval)
        {
            TellRequester(approval, NotificationTypes.ApprovalDecided, Math.Max(approval.Levels.Count, 1), "REJECTED");
        }
    }

    private async Task TellApprovers(Approval approval, CancellationToken cancellationToken)
    {
        var found = await approvers.For(approval, cancellationToken);
        if (found.Count == 0)
        {
            return;
        }

        // A role's queue address replaces its users (TODO(spec), OQ-246): each approver holding such a role is told through the queue, once per role.
        var withQueue = await queues.RolesWithAddress(tenant.RequireTenantId(), businessDate.Today, cancellationToken);
        var queueRoles = new SortedSet<string>(StringComparer.Ordinal);
        var values = Values(approval, approval.CurrentLevel, "");
        foreach (var approver in found)
        {
            var queued = approver.RoleCodes.Where(withQueue.Contains).ToList();
            if (queued.Count > 0)
            {
                queueRoles.UnionWith(queued);
                continue;
            }

            notices.Request(NotificationRequested.ToUser(NotificationTypes.ApprovalRequested, approver.UserId, NotificationSourceTypes.WorkflowApproval, approval.Id, values,
                approval.ProductCode, approval.OrgNodeCode), approval.Id, clock.UtcNow);
        }

        foreach (var role in queueRoles)
        {
            notices.Request(NotificationRequested.ToQueue(NotificationTypes.ApprovalRequested, role, NotificationSourceTypes.WorkflowApproval, approval.Id, values,
                approval.ProductCode, approval.OrgNodeCode), approval.Id, clock.UtcNow);
        }
    }

    private void TellRequester(Approval approval, string type, int level, string decision)
    {
        // BR-109: an approval the platform raised has no person to tell.
        if (MakerChecker.IsSystem(approval.MakerId))
        {
            return;
        }

        notices.Request(NotificationRequested.ToUser(type, approval.MakerId, NotificationSourceTypes.WorkflowApproval, approval.Id, Values(approval, level, decision),
            approval.ProductCode, approval.OrgNodeCode), approval.Id, clock.UtcNow);
    }

    /// <summary>Business references only (INT-007): never the request's reason, which is free text.</summary>
    private static Dictionary<string, string> Values(Approval approval, int level, string decision) => new(StringComparer.Ordinal)
    {
        [ApprovalNoticeFields.ApprovalType] = approval.ApprovalType,
        [ApprovalNoticeFields.RecordType] = approval.BusinessRefType,
        [ApprovalNoticeFields.Level] = level.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [ApprovalNoticeFields.RequiredLevels] = approval.RequiredLevels.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [ApprovalNoticeFields.Decision] = decision,
    };
}
