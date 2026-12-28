/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Identity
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
using Insys.BuildingBlocks.Domain;

namespace Insys.Identity.Domain.Users;

/// <summary>States from domain-model.json (iam › UserAccount), stored upper-case in iam.user_account.status.</summary>
public enum UserStatus
{
    /// <summary>Provisioned in INSYS's own realm, waiting for its Keycloak user (keycloak-user-provisioning §4): it cannot sign in yet.</summary>
    PendingIdentity,
    Invited,
    Active,
    Locked,
    Disabled,
}

public enum UserTrigger
{
    LinkIdentity,
    FirstSignIn,
    LockUser,
    UnlockUser,
    DisableUser,
}

/// <summary>iam.user_role_assignment.status (V0013, V0025). Only an Active assignment gives permissions.</summary>
public enum AssignmentStatus
{
    PendingApproval,
    Active,
    Rejected,
    Revoked,
}

/// <summary>
/// Entity RoleAssignment (iam.user_role_assignment). A revoked assignment is Revoked, with when and by whom, so it
/// stops applying at once (IAM-005, GAP-020). A privileged assignment is pending until a second person approves it in Workflow (SRS-002, ADR-009).
/// </summary>
public sealed class RoleAssignment : Entity<Guid>, ITenantScoped
{
    private RoleAssignment()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string RoleCode { get; private set; } = "";

    public string[]? ScopeProducts { get; private set; }

    public string[]? ScopeBranches { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    public DateOnly? ValidTo { get; private set; }

    public Guid AssignedBy { get; private set; }

    public AssignmentStatus Status { get; private set; }

    /// <summary>The checker of a privileged assignment.</summary>
    public Guid? ApprovedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public Guid? RevokedBy { get; private set; }

    public long RowVersion { get; private set; }

    /// <summary>In effect on <paramref name="day"/>: active, valid_from inclusive, valid_to exclusive.</summary>
    public bool IsEffectiveOn(DateOnly day) => Status == AssignmentStatus.Active && ValidFrom <= day && (ValidTo is null || ValidTo > day);

    internal static RoleAssignment Create(Guid userId, string roleCode, DateOnly validFrom, DateOnly? validTo, string[]? scopeProducts, string[]? scopeBranches,
        Guid assignedBy, bool pending) =>
        new()
        {
            Id = Guid.CreateVersion7(), UserId = userId, RoleCode = roleCode, ValidFrom = validFrom, ValidTo = validTo,
            ScopeProducts = scopeProducts, ScopeBranches = scopeBranches, AssignedBy = assignedBy,
            Status = pending ? AssignmentStatus.PendingApproval : AssignmentStatus.Active,
        };

    internal void Decide(bool approved, Guid checkerId, DateTimeOffset now)
    {
        Status = approved ? AssignmentStatus.Active : AssignmentStatus.Rejected;
        ApprovedBy = approved ? checkerId : null;
        DecidedAt = now;
    }

    /// <summary>
    /// Revoked from now. The validity period also ends today where it began before today; an assignment that began today
    /// (or begins later) keeps its dates, since an empty period is not valid; its status ends it.
    /// </summary>
    internal void Revoke(Guid revokedBy, DateOnly today, DateTimeOffset now)
    {
        Status = AssignmentStatus.Revoked;
        RevokedAt = now;
        RevokedBy = revokedBy;
        if (ValidFrom < today && (ValidTo is null || ValidTo > today))
        {
            ValidTo = today;
        }
    }
}

/// <summary>Entity Session (iam.session). Sessions are issued by the identity provider; disabling a user revokes them.</summary>
public sealed class Session : Entity<Guid>, ITenantScoped
{
    private Session()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset IssuedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public long RowVersion { get; private set; }

    internal void Revoke(DateTimeOffset now)
    {
        if (RevokedAt is null && ExpiresAt > now)
        {
            RevokedAt = now;
        }
    }
}

/// <summary>What the role policy knows about a role, read from static data in force today.</summary>
/// <param name="Exists">The role has a version in force (iam.cfg_roles_and_permission_sets).</param>
/// <param name="RequiresMfa">The role is in an authentication policy's mfa_required_roles (IAM-003).</param>
/// <param name="Privileged">
/// The role requires MFA, or holds a permission that an MFA-required role holds: assigning it needs a second person
/// (SRS-002, OQ-038). Copying a privileged role's permissions into a new role does not avoid the approval.
/// </param>
public sealed record RoleFacts(string RoleCode, bool Exists, IReadOnlySet<string> Permissions, bool RequiresMfa, bool Privileged = false)
{
    /// <summary>The role definition's labels by language (its static row's labels), where it has any.</summary>
    public IReadOnlyDictionary<string, string>? Labels { get; init; }

    /// <summary>The role definition's default scopes (null = all), where the definition gives them.</summary>
    public string[]? ScopeProducts { get; init; }

    public string[]? ScopeBranches { get; init; }

    /// <summary>The functions the role grants (ADR-026); its permissions are theirs.</summary>
    public IReadOnlySet<string> Functions { get; init; } = new HashSet<string>();
}

/// <summary>
/// A segregation-of-duties rule on a pair of functions (iam.cfg_segregation_of_duties_conflict_rules, ADR-026 §4, or the platform baseline): Block or Warn.
/// A user holding both sides of a Block rule is refused <see cref="FunctionB"/>, the release or verify side (OQ-197).
/// </summary>
public sealed record DutyConflictRule(string FunctionA, string FunctionB, string Conflict, string? Code = null);

public sealed record RoleAssigned(Guid UserId, string RoleCode, DateOnly ValidFrom, DateOnly? ValidTo, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>An administrator the platform provisioned (first or additional) holds the tenant administrator role (BR-013).</summary>
public sealed record AdministratorGranted(Guid UserId, string RoleCode, DateTimeOffset OccurredAt) : IDomainEvent;

public enum SubjectKind
{
    Party,
    Intermediary,
    Provider,
}

public enum SubjectLinkStatus
{
    Pending,
    Active,
    Ended,
    Rejected,
}

/// <summary>
/// An external user's link to the one party, intermediary or provider they are (external-user-access.md §1). It gives
/// nothing until a second person approves it; ended, it stops at the next request.
/// </summary>
public sealed class SubjectLink : Entity<Guid>, ITenantScoped
{
    private SubjectLink()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public SubjectKind Kind { get; private set; }

    public Guid? PartyId { get; private set; }

    public string? IntermediaryCode { get; private set; }

    public string? ProviderId { get; private set; }

    public SubjectLinkStatus Status { get; private set; }

    public Guid RequestedBy { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public Guid? EndedBy { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public long RowVersion { get; private set; }

    /// <summary>What the link names: the party ID, the intermediary code or the provider ID.</summary>
    public string Key => Kind switch
    {
        SubjectKind.Party => PartyId!.Value.ToString(),
        SubjectKind.Intermediary => IntermediaryCode!,
        _ => ProviderId!,
    };

    internal static SubjectLink Create(Guid userId, SubjectKind kind, Guid? partyId, string? intermediaryCode, string? providerId, Guid requestedBy) => new()
    {
        Id = Guid.CreateVersion7(), UserId = userId, Kind = kind, Status = SubjectLinkStatus.Pending, RequestedBy = requestedBy,
        PartyId = kind == SubjectKind.Party ? Guard.NotEmpty(partyId!.Value) : null,
        IntermediaryCode = kind == SubjectKind.Intermediary ? Guard.MaxLength(Guard.NotNullOrWhiteSpace(intermediaryCode!), 15) : null,
        ProviderId = kind == SubjectKind.Provider ? Guard.MaxLength(Guard.NotNullOrWhiteSpace(providerId!), 15) : null,
    };

    internal void Decide(bool approved, Guid checkerId, DateTimeOffset now) =>
        (Status, DecidedBy, DecidedAt) = (approved ? SubjectLinkStatus.Active : SubjectLinkStatus.Rejected, checkerId == Guid.Empty ? null : checkerId, now);

    internal void End(Guid endedBy, DateTimeOffset now) => (Status, EndedBy, EndedAt) = (SubjectLinkStatus.Ended, endedBy, now);
}

/// <summary>A link waits for a second person's approval in Workflow (EXTERNAL_SUBJECT_LINK, SRS-002).</summary>
public sealed record SubjectLinkRequested(Guid UserId, Guid LinkId, SubjectKind Kind, string Key, Guid RequestedBy, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>A link took effect or ended: cached principals are dropped, so the next request has the change.</summary>
public sealed record SubjectLinkChanged(Guid UserId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record RoleRevoked(Guid UserId, string RoleCode, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>A privileged assignment waits for approval: Workflow is asked for a PRIVILEGED_ROLE approval (ADR-009).</summary>
public sealed record PrivilegedRoleRequested(Guid UserId, Guid AssignmentId, string RoleCode, Guid AssignedBy, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record UserDisabled(Guid UserId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>An unlocked user may sign in again: its Keycloak user is enabled again (keycloak-user-provisioning §5).</summary>
public sealed record UserReenabled(Guid UserId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>The user's preferred language changed, or was cleared (null): its Keycloak user's locale follows it.</summary>
public sealed record UserPreferredLanguageChanged(Guid UserId, string? Language, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>A user of INSYS's own realm needs its Keycloak user (keycloak-user-provisioning §4).</summary>
public sealed record UserIdentityRequested(Guid UserId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Keycloak's required-actions email is to be sent: UPDATE_PASSWORD, and CONFIGURE_TOTP for a user who needs MFA.</summary>
public sealed record UserInvitationRequested(Guid UserId, IReadOnlyList<string> Actions, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The UserAccount aggregate. Identities and permissions are tenant-scoped (IAM-001); conflicting permissions are
/// never held together (SRS-002); privileged roles require MFA (IAM-003); revocation takes effect at once (IAM-005).
/// </summary>
public sealed class UserAccount : AggregateRoot<Guid>
{
    public static readonly StateMachine<UserStatus, UserTrigger> Lifecycle = new StateMachine<UserStatus, UserTrigger>()
        .Allow(UserStatus.PendingIdentity, UserTrigger.LinkIdentity, UserStatus.Invited)
        .Allow(UserStatus.PendingIdentity, UserTrigger.DisableUser, UserStatus.Disabled)
        .Allow(UserStatus.Invited, UserTrigger.FirstSignIn, UserStatus.Active)
        // Go-live register row 31 (Ade, 2 November 2026): an administrator revokes an invitation not yet accepted by disabling the user.
        .Allow(UserStatus.Invited, UserTrigger.DisableUser, UserStatus.Disabled)
        .Allow(UserStatus.Active, UserTrigger.LockUser, UserStatus.Locked)
        .Allow(UserStatus.Locked, UserTrigger.UnlockUser, UserStatus.Active)
        .Allow(UserStatus.Active, UserTrigger.DisableUser, UserStatus.Disabled)
        .Allow(UserStatus.Locked, UserTrigger.DisableUser, UserStatus.Disabled);

    private readonly List<RoleAssignment> _roleAssignments = [];
    private readonly List<SubjectLink> _subjectLinks = [];
    private readonly List<Session> _sessions = [];

    private UserAccount()
    {
    }

    public string Username { get; private set; } = "";

    public string DisplayName { get; private set; } = "";

    /// <summary>The identity provider that authenticates the user. TODO(spec): mapping from token issuer to idp_code (SRS §30).</summary>
    public string IdpCode { get; private set; } = "";

    /// <summary>The token's sub claim at that identity provider.</summary>
    public string? ExternalSubject { get; private set; }

    /// <summary>Where Keycloak sends the invitation, for users of INSYS's own realm (keycloak-user-provisioning §2).</summary>
    public string? Email { get; private set; }

    public UserStatus Status { get; private set; }

    public bool MfaEnrolled { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }

    /// <summary>The user's preferred language (ISO 639-1), or null for the tenant's default (V0024; GAP-003).</summary>
    public string? PreferredLanguage { get; private set; }

    public IReadOnlyList<RoleAssignment> RoleAssignments => _roleAssignments;

    public IReadOnlyList<SubjectLink> SubjectLinks => _subjectLinks;

    /// <summary>The link pending approval or in effect, if any: at most one (external-user-access.md §1).</summary>
    public SubjectLink? CurrentLink => _subjectLinks.SingleOrDefault(l => l.Status is SubjectLinkStatus.Pending or SubjectLinkStatus.Active);

    /// <summary>
    /// Command LinkSubject: links the user to the one party, intermediary or provider they are, pending a second person's
    /// approval. Refused while another link is pending or in effect.
    /// </summary>
    public Result LinkSubject(SubjectKind kind, Guid? partyId, string? intermediaryCode, string? providerId, Guid requestedBy, DateTimeOffset now)
    {
        if (CurrentLink is { } current)
        {
            return Error.Conflict(IdentityErrorCodes.SubjectLinkExists, $"The user is already linked, or waiting to be linked, to {current.Kind} {current.Key}; end that link first.");
        }

        var link = SubjectLink.Create(Id, kind, partyId, intermediaryCode, providerId, requestedBy);
        _subjectLinks.Add(link);
        Raise(new SubjectLinkRequested(Id, link.Id, kind, link.Key, requestedBy, now));
        MarkChanged();
        return Result.Success();
    }

    /// <summary>Whether a non-approval ending is already applied to the link (it is Rejected): a redelivery changes nothing.</summary>
    public bool SubjectLinkEndingApplied(Guid linkId) => _subjectLinks.Any(l => l.Id == linkId && l.Status == SubjectLinkStatus.Rejected);

    /// <summary>Whether a non-approval ending is already applied to the assignment (it is Rejected): a redelivery changes nothing.</summary>
    public bool AssignmentEndingApplied(Guid assignmentId) => _roleAssignments.Any(a => a.Id == assignmentId && a.Status == AssignmentStatus.Rejected);

    /// <summary>
    /// Whether that checker's approval is already applied to the link (it took effect, and may have ended since): a
    /// redelivery changes nothing.
    /// </summary>
    public bool SubjectLinkApprovalApplied(Guid linkId, Guid checkerId) =>
        _subjectLinks.Any(l => l.Id == linkId && l.Status is (SubjectLinkStatus.Active or SubjectLinkStatus.Ended) && l.DecidedBy == checkerId);

    /// <summary>
    /// Whether that checker's approval is already applied to the assignment (it became active, and may have been revoked
    /// since): a redelivery changes nothing.
    /// </summary>
    public bool AssignmentApprovalApplied(Guid assignmentId, Guid checkerId) =>
        _roleAssignments.Any(a => a.Id == assignmentId && a.Status is (AssignmentStatus.Active or AssignmentStatus.Revoked) && a.ApprovedBy == checkerId);

    /// <summary>
    /// Workflow's decision on a pending link; the checker is never the one who requested it (SRS-002). Every ending other
    /// than approval (rejected, expired, withdrawn) rejects it; with no checker (expired, withdrawn) nobody is recorded.
    /// </summary>
    public Result DecideSubjectLink(Guid linkId, bool approved, Guid checkerId, DateTimeOffset now)
    {
        if (_subjectLinks.SingleOrDefault(l => l.Id == linkId && l.Status == SubjectLinkStatus.Pending) is not { } link)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "No link with that ID is waiting for approval.");
        }

        if (checkerId != Guid.Empty && checkerId == link.RequestedBy)
        {
            return MakerChecker.EnsureDifferentPeople(link.RequestedBy.ToString(), checkerId.ToString());
        }

        if (approved && checkerId == Guid.Empty)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "A link is approved by a checker.");
        }

        link.Decide(approved, checkerId, now);
        Raise(new SubjectLinkChanged(Id, now));
        MarkChanged();
        return Result.Success();
    }

    /// <summary>Command EndSubjectLink: at once; the user's next request is already without it (IAM-005).</summary>
    public Result EndSubjectLink(Guid endedBy, DateTimeOffset now)
    {
        if (CurrentLink is not { } link)
        {
            return Error.NotFound(IdentityErrorCodes.SubjectLinkNotFound, "The user has no link to end.");
        }

        link.End(endedBy, now);
        Raise(new SubjectLinkChanged(Id, now));
        MarkChanged();
        return Result.Success();
    }

    public IReadOnlyList<Session> Sessions => _sessions;

    public const string PersonKind = "PERSON";

    public const string ServiceKind = "SERVICE";

    /// <summary>B-011: PERSON, or SERVICE for a client-credentials identity, which alone may present a callback token.</summary>
    public string AccountKind { get; private set; } = PersonKind;

    /// <summary>B-011: a client's identity, active at once: it never signs in, and its subject is the service account's in the identity provider.</summary>
    public static UserAccount ProvisionServiceAccount(Guid id, string username, string displayName, string idpCode, string externalSubject) =>
        new()
        {
            Id = Guard.NotEmpty(id), Username = Guard.MaxLength(Guard.NotNullOrWhiteSpace(username), 120), DisplayName = Guard.MaxLength(Guard.NotNullOrWhiteSpace(displayName), 120),
            IdpCode = Guard.MaxLength(Guard.NotNullOrWhiteSpace(idpCode), 15), ExternalSubject = Guard.MaxLength(Guard.NotNullOrWhiteSpace(externalSubject), 120), MfaEnrolled = false,
            Status = UserStatus.Active, AccountKind = ServiceKind,
        };

    /// <summary>Command ProvisionUser: the user is Invited until first sign-in.</summary>
    public static UserAccount ProvisionUser(Guid id, string username, string displayName, string idpCode, string externalSubject, bool mfaEnrolled) =>
        new()
        {
            Id = Guard.NotEmpty(id),
            Username = Guard.MaxLength(Guard.NotNullOrWhiteSpace(username), 120),
            DisplayName = Guard.MaxLength(Guard.NotNullOrWhiteSpace(displayName), 120),
            IdpCode = Guard.MaxLength(Guard.NotNullOrWhiteSpace(idpCode), 15),
            ExternalSubject = Guard.MaxLength(Guard.NotNullOrWhiteSpace(externalSubject), 120),
            MfaEnrolled = mfaEnrolled,
            Status = UserStatus.Invited,
        };

    public IEnumerable<RoleAssignment> EffectiveAssignments(DateOnly day) => _roleAssignments.Where(a => a.IsEffectiveOn(day));

    /// <summary>
    /// A new tenant's first administrator (OQ-067): an active assignment approved by a second platform administrator.
    /// assigned_by must be a user of the same tenant, so it is the user itself, as in the operator bootstrap (OQ-031);
    /// the requesting platform administrator is on the tenant administrator request.
    /// </summary>
    public void GrantFirstAdministratorRole(string roleCode, DateOnly validFrom, Guid approvedBy, DateTimeOffset now)
    {
        var assignment = RoleAssignment.Create(Id, roleCode, validFrom, null, null, null, Id, pending: true);
        assignment.Decide(approved: true, approvedBy, now);
        _roleAssignments.Add(assignment);
        Raise(new RoleAssigned(Id, roleCode, validFrom, null, now));
        Raise(new AdministratorGranted(Id, roleCode, now));
    }

    /// <summary>
    /// Command AssignRole. <paramref name="currentRoles"/> are the facts for the roles the user already holds today;
    /// the assignment is refused if it would combine functions that a Block rule forbids together (SRS-002, ADR-026 §4).
    /// </summary>
    public Result AssignRole(RoleFacts role, IReadOnlyCollection<RoleFacts> currentRoles, IReadOnlyCollection<DutyConflictRule> rules, DateOnly validFrom,
        DateOnly? validTo, string[]? scopeProducts, string[]? scopeBranches, Guid assignedBy, DateOnly today, DateTimeOffset now)
    {
        if (Status == UserStatus.Disabled)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "Roles cannot be assigned to a disabled user.");
        }

        if (!role.Exists)
        {
            return Error.Validation(IdentityErrorCodes.RoleNotFound, $"Role {role.RoleCode} has no version in force.");
        }

        if (validTo is { } end && end <= validFrom)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "validTo must be after validFrom.");
        }

        if (EffectiveAssignments(today).Any(a => a.RoleCode == role.RoleCode))
        {
            return Error.Conflict(IdentityErrorCodes.RoleAlreadyAssigned, $"The user already holds {role.RoleCode}.");
        }

        if (_roleAssignments.Any(a => a.RoleCode == role.RoleCode && a.Status == AssignmentStatus.PendingApproval))
        {
            return Error.Conflict(IdentityErrorCodes.RoleAlreadyAssigned, $"An assignment of {role.RoleCode} to the user is waiting for approval.");
        }

        if (role.RequiresMfa && !MfaEnrolled)
        {
            return Error.Conflict(IdentityErrorCodes.MfaRequired, $"{role.RoleCode} is a privileged role and requires MFA enrolment (IAM-003).");
        }

        // ADR-026 §4: the functions of the new role against those the user holds through their roles in effect.
        var held = currentRoles.SelectMany(r => r.Functions).ToHashSet(StringComparer.Ordinal);
        var conflict = rules.FirstOrDefault(rule => rule.Conflict == "BLOCK"
            && ((role.Functions.Contains(rule.FunctionA) && (held.Contains(rule.FunctionB) || role.Functions.Contains(rule.FunctionB)))
                || (role.Functions.Contains(rule.FunctionB) && held.Contains(rule.FunctionA))));
        if (conflict is not null)
        {
            return Error.Conflict(IdentityErrorCodes.SegregationOfDuties,
                $"The user cannot hold both {conflict.FunctionA} and {conflict.FunctionB} (segregation of duties, SRS-002).");
        }

        var assignment = RoleAssignment.Create(Id, role.RoleCode, validFrom, validTo, scopeProducts, scopeBranches, assignedBy, pending: role.Privileged);
        _roleAssignments.Add(assignment);
        Raise(role.Privileged
            ? new PrivilegedRoleRequested(Id, assignment.Id, role.RoleCode, assignedBy, now)
            : new RoleAssigned(Id, role.RoleCode, validFrom, validTo, now));
        return Result.Success();
    }

    /// <summary>
    /// Workflow's decision on a pending privileged assignment: approved, it becomes active (and gives its permissions);
    /// rejected, it never applies. The checker is never the administrator who requested it (SRS-002).
    /// </summary>
    public Result DecideAssignment(Guid assignmentId, bool approved, Guid checkerId, DateTimeOffset now)
    {
        var assignment = _roleAssignments.SingleOrDefault(a => a.Id == assignmentId && a.Status == AssignmentStatus.PendingApproval);
        if (assignment is null)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "No assignment with that ID is waiting for approval.");
        }

        if (checkerId != Guid.Empty && checkerId == assignment.AssignedBy)
        {
            return MakerChecker.EnsureDifferentPeople(assignment.AssignedBy.ToString(), checkerId.ToString());
        }

        if (approved && checkerId == Guid.Empty)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "An assignment is approved by a checker.");
        }

        assignment.Decide(approved, checkerId, now);
        if (approved)
        {
            Raise(new RoleAssigned(Id, assignment.RoleCode, assignment.ValidFrom, assignment.ValidTo, now));
        }

        MarkChanged();
        return Result.Success();
    }

    /// <summary>
    /// Command RevokeRole: the role's current and future assignments become Revoked, so the next request is already
    /// without it (IAM-005, GAP-020). <paramref name="revokedBy"/> is the administrator, or the reviewer of an access review.
    /// </summary>
    public Result RevokeRole(string roleCode, Guid revokedBy, DateOnly today, DateTimeOffset now)
    {
        var assignments = _roleAssignments.Where(a => a.RoleCode == roleCode && a.Status == AssignmentStatus.Active && (a.ValidTo is null || a.ValidTo > today)).ToList();
        if (assignments.Count == 0)
        {
            return Error.NotFound(IdentityErrorCodes.RoleNotAssigned, $"The user does not hold {roleCode}.");
        }

        foreach (var assignment in assignments)
        {
            assignment.Revoke(revokedBy, today, now);
        }

        Raise(new RoleRevoked(Id, roleCode, now));
        return Result.Success();
    }

    /// <summary>The first request from the identity provider activates an invited user (transition "First sign-in").</summary>
    public Result RecordSignIn(DateTimeOffset now)
    {
        if (Status == UserStatus.Invited)
        {
            var next = Lifecycle.Fire(Status, UserTrigger.FirstSignIn);
            if (next.IsFailure)
            {
                return next.Error;
            }

            Status = next.Value;
        }

        LastLoginAt = now;
        MarkChanged();
        return Result.Success();
    }

    /// <summary>Command LockUser: temporary. The user's Keycloak user is disabled too and its sessions ended (keycloak-user-provisioning §5).</summary>
    public Result LockUser(DateTimeOffset now)
    {
        var result = Transition(UserTrigger.LockUser);
        if (result.IsSuccess)
        {
            Raise(new UserDisabled(Id, now));
        }

        return result;
    }

    public Result UnlockUser(DateTimeOffset now)
    {
        var result = Transition(UserTrigger.UnlockUser);
        if (result.IsSuccess)
        {
            Raise(new UserReenabled(Id, now));
        }

        return result;
    }

    /// <summary>The IdP code of INSYS's own realm (ADR-017): INSYS creates these users in Keycloak itself.</summary>
    public const string OwnRealm = "KEYCLOAK";

    /// <summary>
    /// Command ProvisionUser for INSYS's own realm (keycloak-user-provisioning §1, §4): the user waits in PendingIdentity,
    /// unable to sign in, until Identity's consumer has created its Keycloak user and linked it. With
    /// <paramref name="mfa"/>, the invitation has the user set up a one-time code, which Keycloak requires before the first
    /// sign-in completes; so the user counts as enrolled for roles that require MFA (IAM-003).
    /// </summary>
    public static UserAccount ProvisionUserInOwnRealm(Guid id, string username, string displayName, string email, bool mfa, DateTimeOffset now)
    {
        var user = new UserAccount
        {
            Id = Guard.NotEmpty(id),
            Username = Guard.MaxLength(Guard.NotNullOrWhiteSpace(username), 120),
            DisplayName = Guard.MaxLength(Guard.NotNullOrWhiteSpace(displayName), 120),
            IdpCode = OwnRealm,
            Email = Guard.MaxLength(Guard.NotNullOrWhiteSpace(email), 254),
            MfaEnrolled = mfa,
            Status = UserStatus.PendingIdentity,
        };
        user.Raise(new UserIdentityRequested(id, now));
        return user;
    }

    /// <summary>
    /// The Keycloak user exists: its id becomes the external subject, the user is Invited, and the invitation email is
    /// asked for. A user already linked is left as it is (a replayed event, INT-005).
    /// </summary>
    public Result LinkIdentity(string externalSubject, DateTimeOffset now)
    {
        if (Status != UserStatus.PendingIdentity)
        {
            return Result.Success();
        }

        var result = Transition(UserTrigger.LinkIdentity);
        if (result.IsSuccess)
        {
            ExternalSubject = Guard.MaxLength(Guard.NotNullOrWhiteSpace(externalSubject), 120);
            Raise(new UserInvitationRequested(Id, Invitation.Actions(MfaEnrolled), now));
        }

        return result;
    }

    /// <summary>Command ResendInvitation: a new required-actions email, while the user has not signed in yet (keycloak-user-provisioning).</summary>
    public Result ResendInvitation(DateTimeOffset now)
    {
        if (IdpCode != OwnRealm || Status != UserStatus.Invited)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "An invitation is sent again only to a user of OFTSure UIP's own realm who has not signed in yet.");
        }

        Raise(new UserInvitationRequested(Id, Invitation.Actions(MfaEnrolled), now));
        MarkChanged();
        return Result.Success();
    }

    /// <summary>
    /// The user sets or clears their own preferred language; a two-letter code the caller has checked is one of the tenant's languages. A change
    /// is raised so the user's Keycloak locale follows it (French plan step 2, Ade, 2 December 2026); setting the same language raises nothing.
    /// </summary>
    public Result ChangePreferredLanguage(string? language, DateTimeOffset now)
    {
        if (language is not null && (language.Length != 2 || !language.All(char.IsAsciiLetterLower)))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "language must be a two-letter lower-case ISO 639-1 code.");
        }

        if (!string.Equals(PreferredLanguage, language, StringComparison.Ordinal))
        {
            Raise(new UserPreferredLanguageChanged(Id, language, now));
        }

        PreferredLanguage = language;
        MarkChanged();
        return Result.Success();
    }

    /// <summary>Command DisableUser: open sessions are revoked and the user can no longer act (IAM-005).</summary>
    public Result DisableUser(DateTimeOffset now)
    {
        var result = Transition(UserTrigger.DisableUser);
        if (result.IsSuccess)
        {
            foreach (var session in _sessions)
            {
                session.Revoke(now);
            }

            Raise(new UserDisabled(Id, now));
        }

        return result;
    }

    private Result Transition(UserTrigger trigger)
    {
        var next = Lifecycle.Fire(Status, trigger);
        if (next.IsFailure)
        {
            return next.Error;
        }

        Status = next.Value;
        MarkChanged();
        return Result.Success();
    }
}

/// <summary>The Keycloak required actions INSYS asks for (keycloak-user-provisioning §2).</summary>
public static class Invitation
{
    public const string UpdatePassword = "UPDATE_PASSWORD";
    public const string ConfigureTotp = "CONFIGURE_TOTP";

    public static IReadOnlyList<string> Actions(bool mfa) => mfa ? [UpdatePassword, ConfigureTotp] : [UpdatePassword];
}

public static class IdentityErrorCodes
{
    /// <summary>
    /// OQ-190 (Ade, 19 November 2026): a role granted ASSIST_PRODUCT_DRAFT_RUN must also hold ASSIST_PRODUCT_DRAFT_REVIEW; a grant without it, or ending
    /// REVIEW while RUN stays, is refused (Insys.Identity.Domain.Access.FunctionRequirements).
    /// </summary>
    [ErrorCode(422, "error.identity.assist_run_needs_review", Means = "A role that can start an AI product draft must also be able to review it.",
        Remedy = "Grant ASSIST_PRODUCT_DRAFT_REVIEW to the role first, or end ASSIST_PRODUCT_DRAFT_RUN before ending the review function.")]
    public const string AssistRunNeedsReview = "ASSIST_RUN_NEEDS_REVIEW";

    [ErrorCode(422, "error.identity.role_not_found", Means = "The role has no version in force.",
        Remedy = "Choose a role in force, or ask your administrator to put it in force first.")]
    public const string RoleNotFound = "ROLE_NOT_FOUND";

    /// <summary>External-user access §1: the user already has a link pending or in effect.</summary>
    [ErrorCode(409, "error.identity.subject_link_exists", Means = "The user already has a portal link pending or in effect.",
        Remedy = "Use the existing link, or end it before making another.")]
    public const string SubjectLinkExists = "SUBJECT_LINK_EXISTS";

    /// <summary>The user has no link pending or in effect.</summary>
    [ErrorCode(404, "error.identity.subject_link_not_found", Means = "The user has no portal link pending or in effect.",
        Remedy = "Make the link first.")]
    public const string SubjectLinkNotFound = "SUBJECT_LINK_NOT_FOUND";

    /// <summary>The party, intermediary or provider to link to is not in force (or the intermediary is not active and licensed).</summary>
    [ErrorCode(422, "error.identity.subject_not_found", Means = "The customer, intermediary or provider to link the user to isn't in force, or the intermediary isn't active and licensed.",
        Remedy = "Check the record to link to, and that it's in force.")]
    public const string SubjectNotFound = "LINK_SUBJECT_NOT_FOUND";

    [ErrorCode(409, "error.identity.role_already_assigned", Means = "The user already holds this role, or its assignment is waiting for approval.",
        Remedy = "Nothing to do, or wait for the pending approval.")]
    public const string RoleAlreadyAssigned = "ROLE_ALREADY_ASSIGNED";

    [ErrorCode(404, "error.identity.role_not_assigned", Means = "The user doesn't hold this role.",
        Remedy = "Check the user's roles in force.")]
    public const string RoleNotAssigned = "ROLE_NOT_ASSIGNED";

    [ErrorCode(409, "error.identity.mfa_required", Means = "This role is privileged and needs the user to be enrolled for a second factor.",
        Remedy = "Enrol the user for a second factor, then assign the role.")]
    public const string MfaRequired = "MFA_REQUIRED";

    [ErrorCode(409, "error.identity.segregation_of_duties", Means = "The role would give the user two duties your organisation keeps apart, such as preparing and releasing the same payment.",
        Remedy = "Give the role to someone else, or remove the conflicting role first.")]
    public const string SegregationOfDuties = "SEGREGATION_OF_DUTIES";

    /// <summary>
    /// SRS-002 (Ade, 20 November 2026): a role's grants may not hold both functions of a BLOCK rule in force, nor give one to a user who holds the other through
    /// another role; checked when a grant is submitted.
    /// </summary>
    [ErrorCode(422, "error.identity.role_segregation_of_duties", Means = "The role would hold two duties your organisation keeps apart, such as preparing and releasing the same payment, or would give a user holding it both through their other roles.",
        Remedy = "Grant the function to a different role, or end the role's conflicting function first.")]
    public const string RoleSegregationOfDuties = "ROLE_SEGREGATION_OF_DUTIES";

    /// <summary>
    /// SRS-002 (Ade, 20 November 2026, OQ-197): a user whose roles give both sides of a BLOCK rule in force (the platform baseline or the tenant's) is refused the
    /// rule's release or verify side, at every operation carrying that function; the draft, build or add side still works. Audited (IAM-006).
    /// </summary>
    [ErrorCode(403, "error.identity.segregation_of_duties_blocked", Means = "Your roles give you two duties your organisation keeps apart, such as preparing and releasing the same payment, so you can't do the release or verification part.",
        Remedy = "Ask another person to do it, or ask your administrator to end one of the conflicting roles.")]
    public const string SegregationOfDutiesBlocked = "SEGREGATION_OF_DUTIES_BLOCKED";

    /// <summary>SRS-002 (Ade, 20 November 2026, OQ-197): a tenant's rule on a platform baseline pair can't be retired, end-dated, set to WARN or moved to another pair.</summary>
    [ErrorCode(422, "error.identity.segregation_baseline_protected", Means = "This segregation-of-duties rule is part of the platform's baseline, which every organisation keeps in force as a block.",
        Remedy = "Leave the rule as a block with no end date; you can add rules of your own on other pairs of functions.")]
    public const string SegregationBaselineProtected = "SEGREGATION_BASELINE_PROTECTED";

    [ErrorCode(409, "error.identity.username_taken", Means = "The username is already in use.",
        Remedy = "Choose another username.")]
    public const string UsernameTaken = "USERNAME_TAKEN";

    [ErrorCode(422, "error.identity.access_window_too_long", Means = "Privileged access is granted for a limited time, and the period asked for is longer than allowed.",
        Remedy = "Ask for a shorter period.")]
    public const string AccessWindowTooLong = "ACCESS_WINDOW_TOO_LONG";

    [ErrorCode(422, "error.identity.nothing_to_review", Means = "No role assignments fall in the scope of this access review.",
        Remedy = "Widen the review's scope, or no review is needed.")]
    public const string NothingToReview = "NOTHING_TO_REVIEW";

    [ErrorCode(409, "error.identity.review_incomplete", Means = "The review can't be completed while some of its items are neither confirmed nor revoked.",
        Remedy = "Confirm or revoke each remaining item, then complete the review.")]
    public const string ReviewIncomplete = "REVIEW_INCOMPLETE";

    [ErrorCode(409, "error.identity.tenant_not_onboarding", Means = "First administrators are set up only while the organisation is being onboarded.",
        Remedy = "For a live organisation, ask for an additional administrator instead.")]
    public const string TenantNotOnboarding = "TENANT_NOT_ONBOARDING";

    [ErrorCode(409, "error.identity.tenant_has_users", Means = "The organisation already has users, so first administrators can't be set up again.",
        Remedy = "Ask for an additional administrator instead.")]
    public const string TenantHasUsers = "TENANT_HAS_USERS";

}

/// <summary>
/// The names Keycloak accepts for a user (BR-006): its default user profile validates firstName and lastName with
/// person-name-prohibited-characters and at most 255 characters. INSYS checks a display name for INSYS's own realm with
/// the same rule when the user is provisioned, so Keycloak never refuses it later.
/// </summary>
public static partial class KeycloakNames
{
    /// <summary>The characters Keycloak's person-name-prohibited-characters validator refuses by default, and control characters.</summary>
    public const string ProhibitedCharacters = "<>&\"$%!#?§;*~/\\|^=[]{}()";

    [System.Text.RegularExpressions.GeneratedRegex("[<>&\"$%!#?§;*~/\\\\|^=\\[\\]{}()\\u0000-\\u001F\\u007F]")]
    private static partial System.Text.RegularExpressions.Regex Prohibited();

    /// <summary>The characters of <paramref name="name"/> Keycloak would refuse, each once; empty when it accepts the name.</summary>
    public static IReadOnlyList<char> Refused(string? name) =>
        string.IsNullOrEmpty(name) ? [] : Prohibited().Matches(name).Select(m => m.Value[0]).Distinct().ToList();
}
