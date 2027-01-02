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
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Contracts.Approvals;
using Insys.BuildingBlocks.Domain;
using Insys.Identity.Contracts;
using Insys.StaticData.Contracts;
using Insys.Workflow.Contracts;
using Insys.Workflow.Domain.Approvals;
using Insys.Workflow.Domain.Processes;
using Microsoft.Extensions.Options;

namespace Insys.Workflow.Application;

/// <summary>Whether a scope covers the record an approval is about (F103): by product alone where the record has no node of its own (OQ-173).</summary>
public static class ApprovalScopeChecks
{
    public static bool Covers(this AccessScope scope, Approval approval) =>
        !approval.IsScoped || (approval.OrgNodeApplies ? scope : scope.WithoutOrgNodes()).Allows(approval.ProductCode, approval.OrgNodeCode);
}

public sealed class ApprovalOptions
{
    /// <summary>How long an approval waits when its type has no expiry in force (workflow.cfg_approval_expiry); not specified, so 14 days.</summary>
    public TimeSpan DefaultExpiry { get; set; } = TimeSpan.FromDays(14);
}

public interface IApprovalRepository
{
    Task<Approval?> Get(Guid id, CancellationToken cancellationToken);

    Task<Approval?> FindRequested(string businessRefType, Guid businessRefId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> DueForExpiry(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    void Add(Approval approval);
}

/// <summary>Approval authority in force (workflow.cfg_delegation_and_approval_authority) for a set of roles.</summary>
public interface IAuthorityReader
{
    Task<IReadOnlyList<AuthorityGrant>> For(IEnumerable<string> roleCodes, DateOnly day, CancellationToken cancellationToken);

    /// <summary>Whether any role in the tenant has authority in force for the approval type.</summary>
    Task<bool> IsConfigured(string approvalType, DateOnly day, CancellationToken cancellationToken);
}

/// <param name="Screen">The SCREEN function that opens the record the approval is about (BR-005); the console maps it to its route.</param>
public sealed record ApprovalView(Guid Id, [property: BusinessRefTypeField] string BusinessRefType, Guid BusinessRefId, [property: ApprovalTypeField] string ApprovalType,
    Guid MakerId, Guid? CheckerId, ApprovalStatus Status,
    decimal? Amount, string? Currency, string? Reason, string? DecisionReason, DateTimeOffset RequestedAt, DateTimeOffset? DecidedAt, DateTimeOffset? ExpiresAt,
    string? SubjectHash, string? RequiredPermission, long RowVersion, [property: BuildingBlocks.Contracts.AlwaysPresent] string? NotAppliedBy = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] DateTimeOffset? NotAppliedAt = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] ApprovalDecidability? MyDecision = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] ApprovalParkedOutcome? ParkedOutcome = null, int RequiredLevels = 1, int ApprovedLevels = 0,
    [property: BuildingBlocks.Contracts.AlwaysPresent, CodeList(ApprovalCategoryCodes.Table, "category_code")] string? Category = null)
{
    /// <summary>WFL-006, WFL-007: each level's decision so far, in order; empty while none is decided, and for an approval decided before multi-level approvals.</summary>
    public IReadOnlyList<ApprovalLevelView> Levels { get; init; } = [];

    [BuildingBlocks.Contracts.AlwaysPresent]
    public string? Screen => ApprovalKinds.ScreenFor(BusinessRefType);

    /// <summary>DE-020: the operationId of the read that opens the record the approval is about, by its businessRefId; null only for an undeclared type or one whose read depends on the record (ApprovalKinds.OpensByRecord), which no approval carries.</summary>
    [BuildingBlocks.Contracts.AlwaysPresent]
    public string? SubjectOperation => ApprovalKinds.ReadFor(BusinessRefType)?.OperationId;

    /// <summary>DE-020: that read's path with the businessRefId filled in, for example /api/v1/party/bank-accounts/{businessRefId}.</summary>
    [BuildingBlocks.Contracts.AlwaysPresent]
    public string? SubjectPath => ApprovalKinds.ReadFor(BusinessRefType)?.PathFor(BusinessRefId);

    /// <summary>BR-109: raised by the platform with no person acting (MakerId is the system requester); any person with authority decides it.</summary>
    public bool RaisedBySystem => MakerChecker.IsSystem(MakerId);

    public static ApprovalView Of(Approval a) =>
        new(a.Id, a.BusinessRefType, a.BusinessRefId, a.ApprovalType, a.MakerId, a.CheckerId, a.Status, a.Amount, a.Currency, a.Reason, a.DecisionReason,
            a.RequestedAt, a.DecidedAt, a.ExpiresAt, a.SubjectHash, a.RequiredPermission, a.RowVersion, a.NotAppliedBy, a.NotAppliedAt, RequiredLevels: a.RequiredLevels,
            ApprovedLevels: a.ApprovedLevels, Category: a.Category)
        {
            Levels = a.Levels.OrderBy(l => l.Level).Select(l => new ApprovalLevelView(l.Level, l.CheckerId, l.Decision, l.Reason, l.DecidedAt)).ToList(),
        };
}

/// <summary>
/// One level's decision on an approval (WFL-006, WFL-007): the requester and checkers see each level's outcome. The last level's is the approval's own
/// decision; an approval decided before multi-level approvals has none.
/// </summary>
public sealed record ApprovalLevelView(int Level, Guid CheckerId, [property: OneOf("APPROVED", "REJECTED")] string Decision,
    [property: BuildingBlocks.Contracts.AlwaysPresent] string? Reason, DateTimeOffset DecidedAt);

/// <summary>The claims approval categories (CLM-007), the Claims Framework's static data, named for the contract's code list.</summary>
public static class ApprovalCategoryCodes
{
    public const string Table = "claims.ref_claim_approval_categories";
}

/// <summary>
/// DE-023, DE-024: the approval's outcome its record would not take, still waiting in the parked deliveries: a grant (APPROVAL_NOT_APPLIED; the approval
/// is NotApplied) or an ending (APPROVAL_ENDING_NOT_APPLIED; the approval is Rejected, Expired or Withdrawn, and the record still waits). A holder of
/// RETRY_PARKED_DELIVERY retries it by <paramref name="ParkedDeliveryId"/> (GetParkedDelivery, RetryParkedDelivery). Null when none is waiting.
/// </summary>
/// <param name="Consumer">The module that would not take it.</param>
public sealed record ApprovalParkedOutcome(Guid ParkedDeliveryId,
    [property: OneOf(PrerequisiteCodes.ApprovalNotApplied, PrerequisiteCodes.ApprovalEndingNotApplied)] string Code, string Consumer, DateTimeOffset? ParkedAt);

/// <summary>DE-023, DE-024: each approval's parked outcome, from Integration's public query, one read per page.</summary>
public sealed class ParkedOutcomes(Integration.Contracts.IParkedApprovalOutcomes outcomes, ITenantContext tenant)
{
    public async Task<IReadOnlyList<ApprovalView>> Attach(IReadOnlyList<ApprovalView> views, CancellationToken cancellationToken)
    {
        if (views.Count == 0)
        {
            return views;
        }

        var parked = (await outcomes.Open(tenant.RequireTenantId(), views.Select(v => v.Id).ToList(), cancellationToken)).ToDictionary(o => o.ApprovalId);
        return views.Select(v => parked.TryGetValue(v.Id, out var o) ? v with { ParkedOutcome = new(o.ParkedDeliveryId, o.Code, o.Consumer, o.ParkedAt) } : v).ToList();
    }
}

/// <summary>
/// BR-156: whether the signed-in user could approve the approval now, by approving's own rules, and if not why: the error code approving would
/// answer with (APPROVAL_AUTHORITY_MISSING: no authority for the type; APPROVAL_AUTHORITY_EXCEEDED: the amount above the limit; MAKER_CHECKER_SAME_PERSON:
/// their own or one they contributed to; OUT_OF_SCOPE; FORBIDDEN or a segregation code: the permission the requester named; FUNCTION_NOT_GRANTED;
/// INVALID_STATE_TRANSITION: not waiting; APPROVAL_EXPIRED and the like from the approval itself).
/// </summary>
public sealed record ApprovalDecidability(bool CanApprove, [property: BuildingBlocks.Contracts.AlwaysPresent] string? RefusalCode);

public interface IApprovalQueries
{
    Task<IReadOnlyList<ApprovalView>> List(string? status, string? businessRefType, Guid? businessRefId, Guid? afterId, int limit, CancellationToken cancellationToken);

    Task<ApprovalView?> Get(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// DE-044: the approvals this user asked for, newest first, whatever their scope: they are the requester's own. With <paramref name="decidedSince"/>
    /// (WFL-007), only those still waiting or not applied, and those decided since then.
    /// </summary>
    Task<IReadOnlyList<ApprovalView>> Mine(Guid makerId, string? status, Guid? beforeId, int limit, CancellationToken cancellationToken, Guid? id = null,
        DateTimeOffset? decidedSince = null);

    /// <summary>Waiting approvals in the caller's scope that another user asked for, oldest first by ID (BR-004 candidates).</summary>
    Task<IReadOnlyList<Approval>> WaitingFromOthers(Guid userId, string? businessRefType, Guid? businessRefId, Guid? afterId, int limit,
        CancellationToken cancellationToken);
}

/// <param name="Reason">Optional (BR-001): why the checker approved; kept on the approval like a rejection's reason.</param>
public sealed record Approve(Guid ApprovalId, long ExpectedVersion, string? Reason = null) : ICommand<long>, IVersionedCommand;

public sealed class ApproveValidator : AbstractValidator<Approve>
{
    public ApproveValidator() => RuleFor(c => c.Reason).MaximumLength(2000);
}

/// <summary>The signed-in user's approval authority (BR-002): one row per role and approval type in force, with the limit's currency.</summary>
public sealed record MyAuthority : IQuery<IReadOnlyList<AuthorityView>>;

/// <param name="Currency">The limit's currency: the row's own, or the tenant's base currency when the row has none (OQ-112).</param>
/// <param name="Basis">
/// Where the authority comes from (BR-081): DELEGATION, the delegation table; MODULE_LIMIT, a module's own limits (Life
/// claims by claim type); PERMISSION, a static data approval type the delegation table does not configure, which a holder
/// of static_data.approve decides whatever the amount (Limit 0, RoleCode the permission).
/// </param>
/// <param name="AppliesTo">The records the row covers, as name=value (claimType=DEATH); null when it covers every record of the type.</param>
public sealed record AuthorityView([property: ApprovalTypeField] string ApprovalType, [property: CodeList("iam.cfg_roles_and_permission_sets", "role_code")] string RoleCode, decimal Limit, string? Currency,
    [property: OneOf(AuthorityBases.Delegation, AuthorityBases.ModuleLimit, AuthorityBases.Permission)] string Basis = AuthorityBases.Delegation,
    [property: BuildingBlocks.Contracts.AlwaysPresent] string? AppliesTo = null);

public static class AuthorityBases
{
    public const string Delegation = "DELEGATION";
    public const string ModuleLimit = "MODULE_LIMIT";
    public const string Permission = "PERMISSION";
}

public sealed record Reject(Guid ApprovalId, string Reason, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

/// <summary>Approve or reject the approval of a business reference, without its version (for the static data routes).</summary>
public sealed record DecideByReference(string BusinessRefType, Guid BusinessRefId, bool Approve, string? Reason) : ICommand<Guid>;

public sealed record ExpireApproval(Guid ApprovalId) : ICommand<long>, IReturnsSavedVersion;

/// <summary>Command WithdrawApproval: the requester no longer wants it; the owning module is told, as for a rejection.</summary>
public sealed record WithdrawApproval(Guid ApprovalId, string Reason, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

/// <summary>The amount bands of an approval type in force (workflow.cfg_approval_levels; WFL-006), for every category.</summary>
public interface IApprovalLevelConfiguration
{
    Task<IReadOnlyList<ApprovalLevelBand>> Bands(string approvalType, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>How long an approval of each type waits before it expires (workflow.cfg_approval_expiry); the default when none is in force.</summary>
public interface IApprovalExpiry
{
    Task<TimeSpan?> For(string approvalType, DateOnly day, CancellationToken cancellationToken);
}

/// <param name="Decidable">Only approvals the caller can decide now (BR-004): waiting, not their own, in scope, and within their authority.</param>
/// <summary>
/// How many approvals the caller can decide now (BR-004), up to <see cref="Cap"/>: each is checked as approving checks it, so the count stops at the cap
/// and <c>More</c> says there are more (front-end request, 18 November 2026: a badge on every back-office page).
/// </summary>
public sealed record CountDecidableApprovals : IQuery<DecidableCount>
{
    public const int Cap = 99;
}

/// <param name="Count">The approvals the caller can decide now, at most 99.</param>
/// <param name="More">True when there are more than <paramref name="Count"/>.</param>
public sealed record DecidableCount(int Count, bool More);

public sealed record ListApprovals(string? Status, string? BusinessRefType, Guid? BusinessRefId, Guid? AfterId, int Limit, bool Decidable = false)
    : IQuery<IReadOnlyList<ApprovalView>>;

public sealed record GetApproval(Guid ApprovalId) : IQuery<ApprovalView>;

public sealed record DueApprovals(DateTimeOffset Now) : IQuery<IReadOnlyList<Guid>>;

public sealed class RejectValidator : AbstractValidator<Reject>
{
    public RejectValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(2000);
}

public sealed class WithdrawApprovalValidator : AbstractValidator<WithdrawApproval>
{
    public WithdrawApprovalValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(2000);
}

/// <summary>
/// Tells the requester that their approval expired or was withdrawn for them: a follow-up task on the built-in process
/// APPROVAL_FOLLOW_UP, assigned to them, due in one business day, so it is in their work list.
/// </summary>
public sealed class RequesterFollowUp(IProcessRepository processes, Contracts.IBusinessTime businessTime, ITenantContext tenant, IClock clock, IAuditTrail audit)
{
    public const string QueueCode = "REQUESTER";

    public async Task Open(Approval approval, string ending, CancellationToken cancellationToken)
    {
        // BR-109: an approval the platform raised has no person to tell; the module that raised it receives the ending and acts on it.
        if (MakerChecker.IsSystem(approval.MakerId))
        {
            return;
        }

        var now = clock.UtcNow;
        var due = await businessTime.Add(tenant.RequireTenantId(), null, now, "P1D", cancellationToken);
        var process = ProcessRecordTypes.Start(Guid.CreateVersion7(), BuiltInProcesses.ApprovalFollowUp, approval.BusinessRefType, approval.BusinessRefId,
            _ => new TaskRouting(QueueCode, null, due), now).Value;
        process.AssignTask(process.OpenTask!.Id, approval.MakerId);
        await processes.Add(process, cancellationToken);
        audit.Record(new AuditEntry("WORKFLOW", "StartProcess", nameof(ProcessInstance), process.Id.ToString(),
            new Dictionary<string, string?> { ["process"] = BuiltInProcesses.ApprovalFollowUp.ProcessCode, ["approval"] = approval.Id.ToString(), ["ending"] = ending }));
    }
}

internal static class Checker
{
    public static Result<Guid> Require(IExecutionContext execution) =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "Approvals are decided by identified users.");
}

/// <summary>
/// Decides an approval: the checker's authority comes from their roles today and the authority in force (WFL-004).
/// Static data approvals are the exception while the tenant has no authority configured for their type: the authority
/// table is itself Tier 1 static data, so its first rows could never be approved. Until then the static_data.approve
/// permission on the route is the authority, with maker and checker still different (SDM-003; OQ-050).
/// </summary>
public sealed class ApprovalDecision(IUserRoleQuery roles, IAuthorityReader authority, IEnumerable<IApprovalAuthoritySource> sources, ITenantContext tenant,
    IExecutionContext execution, IBusinessDate businessDate, Tenancy.Contracts.ITenantBaseCurrency baseCurrency, IClock clock, IAuditTrail audit,
    IEnumerable<IApprovalCheckerExclusions> exclusions, IEnumerable<IApprovalFunctionSource> functionSources, ExecutionScope scope)
{
    private const string PermissionAuthority = "(static_data.approve)";

    public async Task<Result> Decide(Approval approval, Guid checkerId, bool approve, string? reason, CancellationToken cancellationToken)
    {
        audit.Record(new AuditEntry("APPROVAL", approve ? "Approve" : "Reject", nameof(Approval), approval.Id.ToString(),
            new Dictionary<string, string?>
            {
                ["type"] = approval.ApprovalType, ["businessRef"] = $"{approval.BusinessRefType}:{approval.BusinessRefId}",
                ["level"] = $"{approval.CurrentLevel} of {approval.RequiredLevels}",
            }));
        // F103 (addenda/access-scopes.md §4): the checker's scope for deciding approvals covers the record the approval is about.
        if (!execution.ScopeFor(WorkflowPermissions.ApprovalApprove).Covers(approval))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The record this approval is about is outside your scope.");
        }

        // The checker also holds the permission the requester named (bank_account.verify, say), for approving and rejecting alike.
        if (approval.RequiredPermission is { } permission && !execution.HasPermission(permission))
        {
            // SRS-002 (OQ-197): the permission was the release or verify side of a segregation-of-duties rule whose two sides the checker holds.
            if (scope.Functions?.BlockedPermissions?.GetValueOrDefault(permission) is { } block)
            {
                audit.Record(new AuditEntry("ACCESS", SegregationBlock.AuditOperation, "Function", block.Function,
                    new Dictionary<string, string?> { ["function"] = block.Function, ["heldWith"] = block.HeldWith, ["rule"] = block.Rule, ["approval"] = approval.Id.ToString() })
                {
                    Outcome = AuditOutcome.Denied,
                });
                return Error.Forbidden(block.Code, $"Your roles give you both {block.HeldWith} and {block.Function} (segregation-of-duties rule {block.Rule}, SRS-002), "
                    + $"so deciding this approval, which needs {block.Function}, is refused.");
            }

            return Error.Forbidden(ErrorCodes.Forbidden, $"Deciding this approval needs the {permission} permission.");
        }

        // ADR-026, SRS-002: and the function the owning module names (a static data change: the table's SD_{module}_APPROVE), on this route as on the table's own.
        if (await FunctionRefusal(approval, cancellationToken) is { } refusal)
        {
            return Error.Forbidden(refusal.Code, refusal.Function is { } function
                ? $"Deciding this approval needs the {function} function, which your roles do not grant."
                : "The record this approval is about was not found, so its function cannot be checked.");
        }

        // SRS-002, BR-109: nor anyone the owning module excludes (for enhanced due diligence, everyone who contributed to the assessment).
        if (await Excluded(approval, checkerId, cancellationToken))
        {
            return Error.Forbidden(ErrorCodes.MakerCheckerSamePerson, "You contributed to what this approval is about, so another person must decide it.");
        }

        if (!approve)
        {
            return approval.Reject(checkerId, reason ?? "", clock.UtcNow);
        }

        return approval.Approve(checkerId, await GrantsFor(approval, checkerId, cancellationToken), clock.UtcNow, await BaseCurrency(cancellationToken), reason);
    }

    /// <summary>
    /// Whether the checker could approve the approval now (BR-004), by the same rules as approving: scope, the permission
    /// the requester named, not their own, not expired, and authority for the type and amount. The scope is approval.approve's, whatever route asks
    /// (decidable=true is a read under approval.read).
    /// </summary>
    public async Task<bool> CanApprove(Approval approval, Guid checkerId, CancellationToken cancellationToken) =>
        await ApproveRefusal(approval, checkerId, cancellationToken) is null;

    /// <summary>
    /// BR-156: why the checker couldn't approve the approval now, as the error code approving would answer with, checked in approving's order; null
    /// when they could. APPROVAL_AUTHORITY_MISSING and APPROVAL_AUTHORITY_EXCEEDED are the authority's (none for the type; the amount above every limit).
    /// </summary>
    public async Task<string?> ApproveRefusal(Approval approval, Guid checkerId, CancellationToken cancellationToken)
    {
        if (!execution.ScopeFor(WorkflowPermissions.ApprovalApprove).Covers(approval))
        {
            return ErrorCodes.OutOfScope;
        }

        if (approval.RequiredPermission is { } permission && !execution.HasPermission(permission))
        {
            return scope.Functions?.BlockedPermissions?.GetValueOrDefault(permission) is { } block ? block.Code : ErrorCodes.Forbidden;
        }

        if (await FunctionRefusal(approval, cancellationToken) is { } refusal)
        {
            return refusal.Code;
        }

        if (await Excluded(approval, checkerId, cancellationToken))
        {
            return ErrorCodes.MakerCheckerSamePerson;
        }

        var allowed = approval.CanApprove(checkerId, await GrantsFor(approval, checkerId, cancellationToken), clock.UtcNow, await BaseCurrency(cancellationToken));
        return allowed.IsSuccess ? null : allowed.Error.Code;
    }

    /// <summary>
    /// The refusal of the function the owning module names for deciding the approval (ADR-026: functions come from the
    /// checker's role assignments, per request), or null when it names none or the checker may use it. A caller with no
    /// function access (a service) is not checked, as at the endpoint (FunctionChecks).
    /// </summary>
    private async Task<(string Code, string? Function)?> FunctionRefusal(Approval approval, CancellationToken cancellationToken)
    {
        if (scope.Functions is not { } functions)
        {
            return null;
        }

        foreach (var source in functionSources.Where(s => s.Covers(approval.BusinessRefType)))
        {
            if (await source.FunctionsFor(tenant.RequireTenantId(), approval.BusinessRefType, approval.BusinessRefId, cancellationToken) is not { Count: > 0 } required)
            {
                return (ErrorCodes.FunctionNotGranted, null);
            }

            // Each of them: a SETUP change set's approver holds every table's approve function, as approving each batch alone would need.
            foreach (var function in required)
            {
                if (functions.Refusal([function]) is { } code)
                {
                    return (code, function);
                }
            }
        }

        return null;
    }

    private async Task<bool> Excluded(Approval approval, Guid checkerId, CancellationToken cancellationToken)
    {
        foreach (var source in exclusions.Where(e => e.Covers(approval.ApprovalType)))
        {
            if (await source.Excludes(tenant.RequireTenantId(), approval.BusinessRefType, approval.BusinessRefId, checkerId, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The user's authority from the delegation table, for their roles today (BR-002).</summary>
    public async Task<IReadOnlyList<AuthorityGrant>> Authority(Guid userId, CancellationToken cancellationToken) =>
        await authority.For(await Roles(userId, cancellationToken), businessDate.Today, cancellationToken);

    /// <summary>
    /// BR-081: all the authority approving uses for the user today. The delegation table's rows, except for approval types
    /// a module decides from its own limits, whose rows come from the module; and the static data approval types the
    /// delegation table does not configure, decided by the static_data.approve permission (as GrantsFor does).
    /// </summary>
    public async Task<IReadOnlyList<AuthorityView>> AllAuthority(Guid userId, CancellationToken cancellationToken)
    {
        var userRoles = await Roles(userId, cancellationToken);
        var rows = (await authority.For(userRoles, businessDate.Today, cancellationToken))
            .Where(g => !sources.Any(s => s.Decides(g.ApprovalType)))
            .Select(g => new AuthorityView(g.ApprovalType, g.RoleCode, g.Limit, g.Currency)).ToList();
        foreach (var source in sources)
        {
            rows.AddRange((await source.Listed(tenant.RequireTenantId(), userRoles, businessDate.Today, cancellationToken))
                .Select(l => new AuthorityView(l.ApprovalType, l.RoleCode, l.Limit, null, AuthorityBases.ModuleLimit, l.AppliesTo)));
        }

        if (execution.HasPermission(StaticDataApprovalPermissions.Approve))
        {
            foreach (var type in ApprovalKinds.ApprovalTypes.Where(t => t.StartsWith(StaticDataApprovals.ApprovalTypePrefix, StringComparison.Ordinal)))
            {
                if (!await authority.IsConfigured(type, businessDate.Today, cancellationToken))
                {
                    rows.Add(new AuthorityView(type, PermissionAuthority, 0m, null, AuthorityBases.Permission));
                }
            }
        }

        return rows;
    }

    /// <summary>The tenant's base currency today, or null when it has none.</summary>
    public async Task<string?> BaseCurrency(CancellationToken cancellationToken)
    {
        if (!_baseCurrencyRead)
        {
            _baseCurrency = await baseCurrency.BaseCurrency(tenant.RequireTenantId(), businessDate.Today, cancellationToken);
            _baseCurrencyRead = true;
        }

        return _baseCurrency;
    }

    // Read once per request: a list of decidable approvals checks many approvals for the same checker.
    private string? _baseCurrency;
    private bool _baseCurrencyRead;
    private (Guid User, IReadOnlyList<string> Roles)? _roles;
    private readonly Dictionary<string, bool> _configured = new(StringComparer.Ordinal);

    private async Task<IReadOnlyList<string>> Roles(Guid userId, CancellationToken cancellationToken)
    {
        if (_roles is not { } cached || cached.User != userId)
        {
            _roles = cached = (userId, await roles.EffectiveRoles(tenant.RequireTenantId(), userId, cancellationToken));
        }

        return cached.Roles;
    }

    private async Task<IReadOnlyList<AuthorityGrant>> GrantsFor(Approval approval, Guid checkerId, CancellationToken cancellationToken)
    {
        var checkerRoles = await Roles(checkerId, cancellationToken);
        // A module that keeps the authority for this approval type in its own static data decides it (Life claims).
        var grants = sources.FirstOrDefault(s => s.Decides(approval.ApprovalType)) is { } source
            ? (await source.For(tenant.RequireTenantId(), approval.BusinessRefType, approval.BusinessRefId, checkerRoles, businessDate.Today, cancellationToken))
                .Select(a => new AuthorityGrant(a.RoleCode, approval.ApprovalType, a.Limit)).ToList()
            : await authority.For(checkerRoles, businessDate.Today, cancellationToken);
        if (approval.ApprovalType.StartsWith(StaticDataApprovals.ApprovalTypePrefix, StringComparison.Ordinal))
        {
            if (!_configured.TryGetValue(approval.ApprovalType, out var configured))
            {
                _configured[approval.ApprovalType] = configured = await authority.IsConfigured(approval.ApprovalType, businessDate.Today, cancellationToken);
            }

            if (!configured)
            {
                grants = [.. grants, new AuthorityGrant(PermissionAuthority, approval.ApprovalType, 0m)];
            }
        }

        return grants;
    }
}

internal sealed class ApproveHandler(IApprovalRepository approvals, ApprovalDecision decision, IExecutionContext execution) : ICommandHandler<Approve, long>
{
    public async Task<Result<long>> Handle(Approve command, CancellationToken cancellationToken)
    {
        var checker = Checker.Require(execution);
        var approval = await approvals.Get(command.ApprovalId, cancellationToken);
        if (checker.IsFailure || approval is null)
        {
            return checker.IsFailure ? checker.Error : Error.NotFound(ErrorCodes.NotFound, "The approval was not found.");
        }

        if (approval.RowVersion != command.ExpectedVersion)
        {
            return Error.PreconditionFailed(ErrorCodes.PreconditionFailed, "The approval has changed since it was read.");
        }

        var result = await decision.Decide(approval, checker.Value, approve: true, command.Reason, cancellationToken);
        return result.IsFailure ? result.Error : approval.RowVersion;
    }
}

internal sealed class RejectHandler(IApprovalRepository approvals, ApprovalDecision decision, IExecutionContext execution) : ICommandHandler<Reject, long>
{
    public async Task<Result<long>> Handle(Reject command, CancellationToken cancellationToken)
    {
        var checker = Checker.Require(execution);
        var approval = await approvals.Get(command.ApprovalId, cancellationToken);
        if (checker.IsFailure || approval is null)
        {
            return checker.IsFailure ? checker.Error : Error.NotFound(ErrorCodes.NotFound, "The approval was not found.");
        }

        if (approval.RowVersion != command.ExpectedVersion)
        {
            return Error.PreconditionFailed(ErrorCodes.PreconditionFailed, "The approval has changed since it was read.");
        }

        var result = await decision.Decide(approval, checker.Value, approve: false, command.Reason, cancellationToken);
        return result.IsFailure ? result.Error : approval.RowVersion;
    }
}

internal sealed class DecideByReferenceHandler(IApprovalRepository approvals, ApprovalDecision decision, IExecutionContext execution)
    : ICommandHandler<DecideByReference, Guid>
{
    public async Task<Result<Guid>> Handle(DecideByReference command, CancellationToken cancellationToken)
    {
        var checker = Checker.Require(execution);
        if (checker.IsFailure)
        {
            return checker.Error;
        }

        var approval = await approvals.FindRequested(command.BusinessRefType, command.BusinessRefId, cancellationToken);
        if (approval is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "No approval is waiting for this change. A just-submitted change appears within seconds.");
        }

        var result = await decision.Decide(approval, checker.Value, command.Approve, command.Reason, cancellationToken);
        return result.IsFailure ? result.Error : approval.Id;
    }
}

internal sealed class WithdrawApprovalHandler(IApprovalRepository approvals, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<WithdrawApproval, long>
{
    public async Task<Result<long>> Handle(WithdrawApproval command, CancellationToken cancellationToken)
    {
        var requester = Checker.Require(execution);
        var approval = await approvals.Get(command.ApprovalId, cancellationToken);
        if (requester.IsFailure || approval is null)
        {
            return requester.IsFailure ? requester.Error : Error.NotFound(ErrorCodes.NotFound, "The approval was not found.");
        }

        if (approval.RowVersion != command.ExpectedVersion)
        {
            return Error.PreconditionFailed(ErrorCodes.PreconditionFailed, "The approval has changed since it was read.");
        }

        audit.Record(new AuditEntry("APPROVAL", "Withdraw", nameof(Approval), approval.Id.ToString(), new Dictionary<string, string?> { ["reason"] = command.Reason }));
        var result = approval.WithdrawByRequester(requester.Value, command.Reason, clock.UtcNow);
        return result.IsFailure ? result.Error : approval.RowVersion;
    }
}

internal sealed class ExpireApprovalHandler(IApprovalRepository approvals, RequesterFollowUp followUp, IClock clock, IAuditTrail audit) : ICommandHandler<ExpireApproval, long>
{
    public async Task<Result<long>> Handle(ExpireApproval command, CancellationToken cancellationToken)
    {
        var approval = await approvals.Get(command.ApprovalId, cancellationToken);
        if (approval is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The approval was not found.");
        }

        audit.Record(new AuditEntry("APPROVAL", "Expire", nameof(Approval), approval.Id.ToString()));
        var result = approval.Expire(clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await followUp.Open(approval, Contracts.ApprovalEndings.Expired, cancellationToken);
        return approval.RowVersion;
    }
}

internal sealed class ListApprovalsHandler(IApprovalQueries queries, IApprovalRepository approvals, ApprovalDecision decision, IExecutionContext execution,
    ParkedOutcomes parked)
    : IQueryHandler<ListApprovals, IReadOnlyList<ApprovalView>>
{
    public async Task<Result<IReadOnlyList<ApprovalView>>> Handle(ListApprovals query, CancellationToken cancellationToken)
    {
        if (!query.Decidable)
        {
            var listed = await queries.List(query.Status, query.BusinessRefType, query.BusinessRefId, query.AfterId, query.Limit, cancellationToken);
            return Result.Success(await parked.Attach(await MyDecisions.For(listed, approvals, decision, execution, cancellationToken), cancellationToken));
        }

        var checker = Checker.Require(execution);
        if (checker.IsFailure)
        {
            return checker.Error;
        }

        // BR-004: the waiting approvals of others, checked one by one by the rules of approving, until the page is full.
        // The cursor is the last approval returned, so one checked and left out is checked again on the next page.
        var page = new List<ApprovalView>(query.Limit);
        var after = query.AfterId;
        var batchSize = Math.Max(query.Limit * 2, 50);
        while (page.Count < query.Limit)
        {
            var batch = await queries.WaitingFromOthers(checker.Value, query.BusinessRefType, query.BusinessRefId, after, batchSize, cancellationToken);
            foreach (var approval in batch)
            {
                if (await decision.CanApprove(approval, checker.Value, cancellationToken))
                {
                    page.Add(ApprovalView.Of(approval) with { MyDecision = new(true, null) });
                    if (page.Count == query.Limit)
                    {
                        break;
                    }
                }
            }

            if (batch.Count < batchSize)
            {
                break;
            }

            after = batch[^1].Id;
        }

        return Result.Success(await parked.Attach(page, cancellationToken));
    }
}

internal sealed class CountDecidableApprovalsHandler(IApprovalQueries queries, ApprovalDecision decision, IExecutionContext execution)
    : IQueryHandler<CountDecidableApprovals, DecidableCount>
{
    public async Task<Result<DecidableCount>> Handle(CountDecidableApprovals query, CancellationToken cancellationToken)
    {
        var checker = Checker.Require(execution);
        if (checker.IsFailure)
        {
            return checker.Error;
        }

        // The decidable list's rule (BR-004), checked one by one, stopping at one past the cap so the work is bounded.
        var count = 0;
        Guid? after = null;
        const int batchSize = 100;
        while (count <= CountDecidableApprovals.Cap)
        {
            var batch = await queries.WaitingFromOthers(checker.Value, null, null, after, batchSize, cancellationToken);
            foreach (var approval in batch)
            {
                if (await decision.CanApprove(approval, checker.Value, cancellationToken) && ++count > CountDecidableApprovals.Cap)
                {
                    break;
                }
            }

            if (batch.Count < batchSize)
            {
                break;
            }

            after = batch[^1].Id;
        }

        return new DecidableCount(Math.Min(count, CountDecidableApprovals.Cap), count > CountDecidableApprovals.Cap);
    }
}

internal sealed class MyAuthorityHandler(ApprovalDecision decision, IExecutionContext execution) : IQueryHandler<MyAuthority, IReadOnlyList<AuthorityView>>
{
    public async Task<Result<IReadOnlyList<AuthorityView>>> Handle(MyAuthority query, CancellationToken cancellationToken)
    {
        var user = Checker.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var baseCurrency = await decision.BaseCurrency(cancellationToken);
        return (await decision.AllAuthority(user.Value, cancellationToken))
            .Select(a => a with { Currency = a.Currency ?? baseCurrency })
            .OrderBy(a => a.ApprovalType, StringComparer.Ordinal).ThenBy(a => a.RoleCode, StringComparer.Ordinal).ThenBy(a => a.AppliesTo, StringComparer.Ordinal)
            .ToList();
    }
}

internal sealed class GetApprovalHandler(IApprovalQueries queries, IApprovalRepository approvals, ApprovalDecision decision, IExecutionContext execution,
    ParkedOutcomes parked)
    : IQueryHandler<GetApproval, ApprovalView>
{
    public async Task<Result<ApprovalView>> Handle(GetApproval query, CancellationToken cancellationToken) =>
        await queries.Get(query.ApprovalId, cancellationToken) is { } view
            ? (await parked.Attach(await MyDecisions.For([view], approvals, decision, execution, cancellationToken), cancellationToken))[0]
            : Error.NotFound(ErrorCodes.NotFound, "The approval was not found.");
}

/// <summary>BR-156: each approval's MyDecision for the signed-in user, by approving's rules; left null for a caller who isn't a user (a service).</summary>
internal static class MyDecisions
{
    public static async Task<IReadOnlyList<ApprovalView>> For(IReadOnlyList<ApprovalView> views, IApprovalRepository approvals, ApprovalDecision decision,
        IExecutionContext execution, CancellationToken cancellationToken)
    {
        if (Checker.Require(execution) is not { IsSuccess: true } checker)
        {
            return views;
        }

        var decided = new List<ApprovalView>(views.Count);
        foreach (var view in views)
        {
            var refusal = await approvals.Get(view.Id, cancellationToken) is { } approval
                ? await decision.ApproveRefusal(approval, checker.Value, cancellationToken)
                : ErrorCodes.NotFound;
            decided.Add(view with { MyDecision = new(refusal is null, refusal) });
        }

        return decided;
    }
}

internal sealed class DueApprovalsHandler(IApprovalRepository approvals) : IQueryHandler<DueApprovals, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(DueApprovals query, CancellationToken cancellationToken) =>
        Result.Success(await approvals.DueForExpiry(query.Now, 500, cancellationToken));
}

/// <summary>
/// Workflow's policy for workflow.ApprovalRequested: create the Approval (RequestApproval). A request for a business
/// reference that already has an approval waiting is a duplicate and changes nothing.
/// </summary>
public sealed class RequestApprovalPolicy(IApprovalRepository approvals, IClock clock, IOptions<ApprovalOptions> options, IEnumerable<IApprovalScopeSource> scopes,
    ITenantContext tenant, IApprovalExpiry expiry, IBusinessDate businessDate, IApprovalLevelConfiguration levels, Tenancy.Contracts.ITenantBaseCurrency baseCurrency,
    Finance.Contracts.IExchangeRates rates)
    : IIntegrationEventHandler<ApprovalRequested>
{
    public async Task Handle(ApprovalRequested requested, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        // BR-005: every approval and reference type is one a module declared, so the contract's enums and screens hold. An
        // undeclared one is a defect in the requesting module: the delivery fails and is retried, then dead-lettered.
        if (!ApprovalKinds.ApprovalTypes.Contains(requested.ApprovalType) || ApprovalKinds.ScreenFor(requested.BusinessRefType) is null)
        {
            throw new InvalidOperationException($"Approval type {requested.ApprovalType} for {requested.BusinessRefType} is not declared (ApprovalKinds, BR-005).");
        }

        if (await approvals.FindRequested(requested.BusinessRefType, requested.BusinessRefId, cancellationToken) is not null)
        {
            return;
        }

        var now = clock.UtcNow;
        var approval = Approval.RequestApproval(Guid.CreateVersion7(), requested.BusinessRefType, requested.BusinessRefId, requested.ApprovalType, requested.MakerId,
            requested.Amount, requested.Currency, requested.Reason, now,
            now + (await expiry.For(requested.ApprovalType, businessDate.Today, cancellationToken) ?? options.Value.DefaultExpiry), requested.SubjectHash,
            requested.RequiredPermission, await RequiredLevels(requested, cancellationToken), requested.Category);

        // F103 (addenda/access-scopes.md §4): an approval about a scoped record carries that record's product and node. OQ-176, fail closed: a type no
        // source covers and its module hasn't declared unscoped is decided only by a checker with unrestricted scope.
        if (scopes.FirstOrDefault(s => s.Covers(requested.BusinessRefType)) is { } source)
        {
            var scope = await source.ScopeOf(tenant.RequireTenantId(), requested.BusinessRefType, requested.BusinessRefId, cancellationToken);
            approval.ScopeTo(scope?.ProductCode, scope?.OrgNodeCode, scope?.OrgNodeApplies ?? true);
        }
        else if (!BuildingBlocks.Contracts.Approvals.ApprovalKinds.UnscopedTypes.ContainsKey(requested.BusinessRefType))
        {
            approval.ScopeTo(null, null);
        }

        approvals.Add(approval);
    }

    /// <summary>WFL-006: the levels the tenant's bands in force require, fixed now (OQ-232 item 1.3); one when the type has none.</summary>
    private async Task<int> RequiredLevels(ApprovalRequested requested, CancellationToken cancellationToken)
    {
        var bands = await levels.Bands(requested.ApprovalType, businessDate.Today, cancellationToken);
        if (bands.Count == 0)
        {
            return 1;
        }

        return ApprovalLevelBands.Required(bands, requested.Category, await AmountInBase(requested, cancellationToken));
    }

    /// <summary>
    /// Note (g), X1 (OQ-232 item 1.5): the amount in the tenant's base currency. Without an amount, 0; in the base currency (or none given), as it is; in
    /// another currency, at Finance's spot rate in force on the business date (IExchangeRates). Null, so failing closed to the most levels, when the
    /// tenant has no base currency or no such rate exists (OQ-239).
    /// </summary>
    private async Task<decimal?> AmountInBase(ApprovalRequested requested, CancellationToken cancellationToken)
    {
        if (requested.Amount is not { } amount)
        {
            return 0m;
        }

        var tenantId = tenant.RequireTenantId();
        var day = businessDate.Today;
        if (requested.Currency is null)
        {
            return amount;
        }

        if (await baseCurrency.BaseCurrency(tenantId, day, cancellationToken) is not { } baseCode)
        {
            return null;
        }

        return requested.Currency == baseCode ? amount : (await rates.Convert(tenantId, amount, requested.Currency, baseCode, day, cancellationToken))?.Amount;
    }
}

/// <summary>
/// Workflow's policy for workflow.ApprovalWithdrawn: the business reference's waiting approval is withdrawn for the
/// requester, who is told (a follow-up task); the owning module receives the ending, as for a rejection.
/// </summary>
public sealed class WithdrawApprovalPolicy(IApprovalRepository approvals, RequesterFollowUp followUp, IClock clock) : IIntegrationEventHandler<ApprovalWithdrawn>
{
    public async Task Handle(ApprovalWithdrawn withdrawn, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await approvals.FindRequested(withdrawn.BusinessRefType, withdrawn.BusinessRefId, cancellationToken) is { } approval
            && approval.Withdraw(withdrawn.Reason, clock.UtcNow).IsSuccess)
        {
            await followUp.Open(approval, Contracts.ApprovalEndings.Withdrawn, cancellationToken);
        }
    }
}

/// <summary>
/// Workflow's policy for integration.DeliveryParked (D-5, extended): a granted approval whose record would not take it
/// (its delivery parked as APPROVAL_NOT_APPLIED) is marked not applied, with the module that refused it, and the requester
/// gets a follow-up task. The parked delivery itself is alerted, escalated and retried under ADR-022.
/// </summary>
public sealed class ApprovalNotAppliedPolicy(IApprovalRepository approvals, RequesterFollowUp followUp, IClock clock, IAuditTrail audit)
    : IIntegrationEventHandler<Integration.Contracts.DeliveryParked>
{
    public const string FollowUpReason = "NOT_APPLIED";

    public async Task Handle(Integration.Contracts.DeliveryParked parked, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (ApprovalOf(parked.Code, parked.EventType, parked.Item) is not { } approvalId || await approvals.Get(approvalId, cancellationToken) is not { } approval)
        {
            return;
        }

        if (approval.MarkNotApplied(parked.Consumer, clock.UtcNow).IsSuccess)
        {
            audit.Record(new AuditEntry("APPROVAL", "MarkNotApplied", nameof(Approval), approval.Id.ToString(),
                new Dictionary<string, string?> { ["consumer"] = parked.Consumer, ["parkedDelivery"] = parked.ParkedDeliveryId.ToString() }));
            await followUp.Open(approval, FollowUpReason, cancellationToken);
        }
    }

    /// <summary>The approval a parked or resolved delivery is about: a granted approval parked as APPROVAL_NOT_APPLIED, item "TYPE:id".</summary>
    internal static Guid? ApprovalOf(string code, string eventType, string? item) =>
        code == PrerequisiteCodes.ApprovalNotApplied && eventType == IntegrationEventTypes.Describe(typeof(Contracts.ApprovalGranted)).Type
        && item?.LastIndexOf(':') is int colon and >= 0 && Guid.TryParse(item[(colon + 1)..], out var id)
            ? id
            : null;
}

/// <summary>
/// Workflow's policy for integration.ParkedDeliveryResolved: a retry of a not-applied approval's delivery succeeded, so the
/// record took it after all and the approval is approved again (D-5).
/// </summary>
public sealed class ApprovalAppliedPolicy(IApprovalRepository approvals, IAuditTrail audit) : IIntegrationEventHandler<Integration.Contracts.ParkedDeliveryResolved>
{
    public async Task Handle(Integration.Contracts.ParkedDeliveryResolved resolved, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (ApprovalNotAppliedPolicy.ApprovalOf(resolved.Code, resolved.EventType, resolved.Item) is { } approvalId
            && await approvals.Get(approvalId, cancellationToken) is { } approval && approval.MarkApplied().IsSuccess)
        {
            audit.Record(new AuditEntry("APPROVAL", "MarkApplied", nameof(Approval), approval.Id.ToString(),
                new Dictionary<string, string?> { ["consumer"] = resolved.Consumer, ["parkedDelivery"] = resolved.ParkedDeliveryId.ToString() }));
        }
    }
}
