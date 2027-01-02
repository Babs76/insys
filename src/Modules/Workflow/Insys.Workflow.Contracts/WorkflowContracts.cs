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
using Insys.BuildingBlocks.Contracts;

namespace Insys.Workflow.Contracts;

public static class WorkflowPermissions
{
    public const string ApprovalRead = "approval.read";
    public const string ApprovalApprove = "approval.approve";
    public const string ProcessRead = "process.read";
    public const string ProcessCreate = "process.create";
    public const string ProcessUpdate = "process.update";

    /// <summary>DE-025: the caller's own open tasks (assigned to them, or in a queue their roles serve), never the full task list.</summary>
    public const string OwnTaskRead = "own_task.read";

    /// <summary>DE-025: claim and complete one of the caller's own tasks.</summary>
    public const string OwnTaskUpdate = "own_task.update";

    /// <summary>DE-044: the caller's own requests for approval, with their status and decision.</summary>
    public const string OwnApprovalRead = "own_approval.read";

    /// <summary>DE-044: withdraw one of the caller's own requests while it waits.</summary>
    public const string OwnApprovalWithdraw = "own_approval.withdraw";
}

/// <summary>An approval was granted. Consumers act on their own business references only.</summary>
[IntegrationEvent("workflow.ApprovalGranted")]
public sealed record ApprovalGranted(Guid ApprovalId, string BusinessRefType, Guid BusinessRefId, string ApprovalType, Guid MakerId, Guid CheckerId,
    string? SubjectHash = null) : IIntegrationEvent;

/// <summary>
/// The approval ended without being granted (every ending other than approval): rejected by a checker, expired, or withdrawn
/// (<see cref="Ending"/>, one of <see cref="ApprovalEndings"/>). The owning module puts its record back in a defined state
/// for each; one it cannot apply it to parks (ADR-022). The checker is Guid.Empty unless it was rejected.
/// </summary>
[IntegrationEvent("workflow.ApprovalRejected")]
public sealed record ApprovalRejected(Guid ApprovalId, string BusinessRefType, Guid BusinessRefId, string ApprovalType, Guid MakerId, Guid CheckerId, string Reason, string? SubjectHash = null,
    string Ending = ApprovalEndings.Rejected)
    : IIntegrationEvent;

/// <summary>
/// WFL-007 (OQ-232 slice 2): an approval was opened and waits for its first level. Workflow itself emails those who can decide it; no module needs to act.
/// </summary>
[IntegrationEvent("workflow.ApprovalOpened")]
public sealed record ApprovalOpened(Guid ApprovalId, string BusinessRefType, Guid BusinessRefId, string ApprovalType, Guid MakerId, int RequiredLevels) : IIntegrationEvent;

/// <summary>
/// WFL-006, WFL-007 (OQ-232 slice 2): a level below the last of a multi-level approval was approved; the approval waits for the next level. Workflow emails
/// the requester each level's outcome and the next level's approvers. The approval's final decision is still ApprovalGranted or ApprovalRejected.
/// </summary>
/// <param name="Level">The level approved, from 1; the approval now waits for <c>Level + 1</c> of <paramref name="RequiredLevels"/>.</param>
[IntegrationEvent("workflow.ApprovalLevelDecided")]
public sealed record ApprovalLevelDecided(Guid ApprovalId, string BusinessRefType, Guid BusinessRefId, string ApprovalType, Guid MakerId, int Level, int RequiredLevels,
    Guid CheckerId) : IIntegrationEvent;

/// <summary>How an approval that was not granted ended.</summary>
public static class ApprovalEndings
{
    public const string Rejected = "REJECTED";
    public const string Expired = "EXPIRED";
    public const string Withdrawn = "WITHDRAWN";
}

/// <summary>Consumed by Workflow itself: EscalateTask (domain-model.json).</summary>
[IntegrationEvent("workflow.SlaBreached")]
public sealed record SlaBreached(Guid ProcessInstanceId, Guid TaskId, string TaskType, string? SlaCode) : IIntegrationEvent;

/// <summary>A role's authority for one approval: it may approve amounts up to the limit.</summary>
public sealed record ApprovalAuthority(string RoleCode, decimal Limit);

/// <summary>A role's authority a module keeps, as a user's authority lists it (BR-081): AppliesTo says to which of its records, as name=value.</summary>
public sealed record ListedAuthority(string ApprovalType, string RoleCode, decimal Limit, string AppliesTo);

/// <summary>
/// People a module excludes from deciding one of its approvals besides the maker (SRS-002): for enhanced due diligence,
/// everyone who contributed to the party's current assessment (BR-109, Ade 30 October 2026). Workflow refuses them, and
/// leaves the approval off their list of approvals to decide.
/// </summary>
public interface IApprovalCheckerExclusions
{
    bool Covers(string approvalType);

    Task<bool> Excludes(Guid tenantId, string businessRefType, Guid businessRefId, Guid checkerId, CancellationToken cancellationToken);
}

/// <summary>
/// The function a checker must hold to decide a module's approval, found from the record it is about (ADR-026), on every
/// route that decides it: for a static data change, the table's own approve function (SD_{module}_APPROVE), as the
/// table's approve and reject route requires. Workflow refuses a checker without it (403 FUNCTION_NOT_GRANTED, or the
/// tenant's refusal of the function) and leaves the approval off their list of approvals to decide.
/// </summary>
public interface IApprovalFunctionSource
{
    bool Covers(string businessRefType);

    /// <summary>The function code, or null when the record is not found: the approval is then refused, never decided without the check.</summary>
    Task<string?> FunctionFor(Guid tenantId, string businessRefType, Guid businessRefId, CancellationToken cancellationToken);

    /// <summary>
    /// Every function the checker must hold, each of them, not any one: a record one approval decides across several modules (a SETUP change set, AIA-086)
    /// needs each module's. Null when the record is not found. By default, the one <see cref="FunctionFor"/> names.
    /// </summary>
    async Task<IReadOnlyList<string>?> FunctionsFor(Guid tenantId, string businessRefType, Guid businessRefId, CancellationToken cancellationToken) =>
        await FunctionFor(tenantId, businessRefType, businessRefId, cancellationToken) is { } function ? [function] : null;
}

/// <summary>
/// Authority a module keeps in its own static data, for its own approval types (Life claims: life.cfg_claims_authority_limits
/// by claim type). For an approval type a source decides, Workflow uses the source's authority instead of the
/// delegation table; maker and checker still differ (SRS-002, WFL-004).
/// </summary>
public interface IApprovalAuthoritySource
{
    bool Decides(string approvalType);

    Task<IReadOnlyList<ApprovalAuthority>> For(Guid tenantId, string businessRefType, Guid businessRefId, IReadOnlyCollection<string> roleCodes, DateOnly day,
        CancellationToken cancellationToken);

    /// <summary>All the authority the roles hold in force on the day, whatever the record (BR-081: my-authority lists it).</summary>
    Task<IReadOnlyList<ListedAuthority>> Listed(Guid tenantId, IReadOnlyCollection<string> roleCodes, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>The product and organisation node of the record an approval is about (F103, addenda/access-scopes.md §4).</summary>
/// <param name="OrgNodeApplies">False for a record scoped by product only, which has no node of its own (a product version, OQ-173).</param>
public sealed record RecordScope(string? ProductCode, string? OrgNodeCode, bool OrgNodeApplies = true)
{
    /// <summary>Only a checker with unrestricted scope sees and decides it (OQ-176: fail closed), as for a record spanning several scopes.</summary>
    public static readonly RecordScope UnrestrictedOnly = new(null, null);
}

/// <summary>
/// A module whose records are scoped (F103) says which product and node the record behind one of its approval types
/// belongs to. Workflow records it with the approval, and a checker sees and decides only approvals about records in their
/// scope. Every declared business reference type is either covered by a source or declared unscoped by its module, with its
/// reason (ApprovalKinds.Unscoped; OQ-176), which a test checks.
/// </summary>
public interface IApprovalScopeSource
{
    bool Covers(string businessRefType);

    /// <summary>The record's scope, or null when it is not found (the approval is then refused to every scoped checker).</summary>
    Task<RecordScope?> ScopeOf(Guid tenantId, string businessRefType, Guid businessRefId, CancellationToken cancellationToken);
}

/// <summary>
/// Public query interface: business time in a tenant. On the named calendar (workflow.ref_business_calendars) when it is
/// in force, otherwise Monday to Friday, 08:00 to 17:00, in the tenant's time zone (tenant.cfg_locale_defaults), or
/// Africa/Johannesburg when it has none (ADR-022 decision 6). Whole days in the duration are working days.
/// </summary>
public interface IBusinessTime
{
    /// <param name="isoDuration">An ISO 8601 duration such as PT4H or P1D.</param>
    Task<DateTimeOffset> Add(Guid tenantId, string? calendarCode, DateTimeOffset start, string isoDuration, CancellationToken cancellationToken);
}

/// <summary>
/// The latest way a record's approval ended without being granted (OQ-113): rejected (with the checker), expired or
/// withdrawn, when and why. Each record's view shows it as <c>latestRejection</c>.
/// </summary>
/// <param name="Ending">REJECTED, EXPIRED or WITHDRAWN.</param>
/// <param name="By">The checker who rejected it; null when it expired or was withdrawn.</param>
public sealed record LatestRejection([property: System.ComponentModel.DataAnnotations.AllowedValues("REJECTED", "EXPIRED", "WITHDRAWN")] string Ending,
    [property: BuildingBlocks.Contracts.Approvals.ApprovalTypeField] string ApprovalType, Guid? By, DateTimeOffset At, string Reason);

/// <summary>Public query interface: a record's latest approval that ended without being granted, or null (OQ-113).</summary>
public interface IApprovalHistory
{
    /// <summary>For the current tenant: the most recent of the record's approvals that ended without being granted, or null if none did.</summary>
    Task<LatestRejection?> Latest(string businessRefType, Guid businessRefId, CancellationToken cancellationToken);

    /// <summary>For the current tenant: the ID of the record's approval waiting for a decision, or null if none waits (BR-010).</summary>
    Task<Guid?> Waiting(string businessRefType, Guid businessRefId, CancellationToken cancellationToken);

    /// <summary>For the current tenant: who asked for the record's most recent approval and when, whatever its ending, or null (BR-024).</summary>
    Task<ApprovalRequest?> LatestRequest(string businessRefType, Guid businessRefId, CancellationToken cancellationToken);

    /// <summary>
    /// For the current tenant: the checker who decided the approval, or null when it is not found or nobody decided it (OQ-099 follow-up: a
    /// module records who granted an approval its record could not apply).
    /// </summary>
    Task<Guid?> Checker(Guid approvalId, CancellationToken cancellationToken);
}

/// <summary>Who asked for a record's approval (the maker) and when.</summary>
public sealed record ApprovalRequest(Guid RequestedBy, DateTimeOffset RequestedAt);
