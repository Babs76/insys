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
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Identity.Contracts;
using Insys.Identity.Domain.Users;
using Insys.Tenancy.Contracts;
using Insys.Workflow.Contracts;

namespace Insys.Identity.Application.Users;

public interface IUserRepository
{
    Task<UserAccount?> Get(Guid userId, CancellationToken cancellationToken);

    Task<bool> UsernameExists(string username, CancellationToken cancellationToken);

    /// <summary>The user holding the role assignment with this ID.</summary>
    Task<UserAccount?> ByAssignment(Guid assignmentId, CancellationToken cancellationToken);

    /// <summary>The user with the subject link with this ID (external-user-access.md).</summary>
    Task<UserAccount?> ByLink(Guid linkId, CancellationToken cancellationToken);

    void Add(UserAccount user);
}

/// <summary>Reads role definitions and policies from the IAM static data in force on a day.</summary>
public interface IRolePolicyReader
{
    Task<IReadOnlyList<RoleFacts>> Roles(IEnumerable<string> roleCodes, DateOnly day, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyConflictRule>> ConflictRules(DateOnly day, CancellationToken cancellationToken);

    /// <summary>Roles that require MFA under the authentication policies in force (IAM-003): the privileged roles.</summary>
    Task<IReadOnlySet<string>> PrivilegedRoles(DateOnly day, CancellationToken cancellationToken);

    /// <summary>Every role in force for the tenant (its own and the global ones it does not override), by role code.</summary>
    Task<IReadOnlyList<RoleFacts>> AllRoles(DateOnly day, CancellationToken cancellationToken);
}

/// <summary>The per-request permission cache (OQ-014). Evicted after a change commits, and again when its event arrives.</summary>
/// <summary>The function catalogue in force (ADR-026): which of these codes are not staff functions in force on the day.</summary>
public interface IFunctionCatalogueQuery
{
    Task<IReadOnlyList<string>> NotForStaff(IReadOnlyCollection<string> functionCodes, DateOnly day, CancellationToken cancellationToken);

    /// <summary>
    /// The functions a tenant cannot hold now, each with its refusal (<see cref="FunctionHolding.Refusal"/>): a role holding
    /// one would be granted it and refused on every use.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> NotHoldable(Guid tenantId, IReadOnlyCollection<string> functionCodes, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>
/// Whether a tenant allows a function (ADR-026 §2), in the order a user holding it meets the checks: disabled by the
/// tenant (FUNCTION_DISABLED), then needing a feature the tenant is not entitled to (FEATURE_NOT_ENTITLED, OQ-091). The
/// operator tenant keeps platform data for every feature, so it needs no entitlement. Null when the tenant allows it.
/// </summary>
public static class FunctionHolding
{
    /// <param name="audiences">A function only for the platform can't be held by any other tenant, whatever a role grants it.</param>
    public static string? Refusal(string functionCode, string? feature, TenantFunctionSettings settings, bool operatorTenant, IReadOnlyCollection<string>? audiences = null) =>
        !operatorTenant && audiences is { Count: 1 } && audiences.Single() == "PLATFORM" ? ErrorCodes.FunctionNotGranted
        : settings.DisabledFunctions.Contains(functionCode) ? ErrorCodes.FunctionDisabled
        : feature is { } f && !operatorTenant && !settings.EntitledFeatures.Contains(f) ? ErrorCodes.FeatureNotEntitled
        : null;
}

public interface IPermissionCache
{
    void EvictTenant(Guid tenantId);
}

/// <param name="Status">PendingApproval for a privileged assignment waiting for a second person; only Active gives permissions.</param>
/// <param name="Privileged">The role is privileged (OQ-038): in an authentication policy's MFA roles, or holding a permission such a role holds.</param>
/// <param name="RequiresMfa">An authentication policy in force names the role in its MFA roles (IAM-003).</param>
/// <param name="RequiresApproval">Assigning the role needs a second administrator's approval: true for every privileged role (OQ-038).</param>
/// <param name="RevokedAt">When a Revoked assignment was revoked (GAP-020); it gave no permission from the next request.</param>
public sealed record RoleAssignmentView(Guid Id, [property: CodeList("iam.cfg_roles_and_permission_sets", "role_code")] string RoleCode, AssignmentStatus Status, DateOnly ValidFrom, DateOnly? ValidTo, string[]? ScopeProducts, string[]? ScopeBranches,
    Guid AssignedBy, Guid? ApprovedBy, bool Privileged, bool RequiresMfa, bool RequiresApproval, DateTimeOffset? RevokedAt, Guid? RevokedBy,
    Workflow.Contracts.LatestRejection? LatestRejection = null);

/// <summary>
/// A role the tenant can assign (GAP-021), with what assigning it involves: a privileged role needs MFA under the
/// policies that name it and a second administrator's approval (OQ-038), so the assignment starts as PendingApproval.
/// </summary>
/// <param name="Label">The role's name to show: its definition's label in the caller's languages, else its role template's name, else null (show the code).</param>
public sealed record RoleView([property: CodeList("iam.cfg_roles_and_permission_sets", "role_code")] string RoleCode, bool Privileged, bool RequiresMfa, bool RequiresApproval, string[] Permissions, string[]? ScopeProducts,
    string[]? ScopeBranches, string? Label = null);

/// <summary>The signed-off role templates' names by code (the Api's RoleTemplates), for a role with no label of its own.</summary>
public interface IRoleTemplateNames
{
    string? NameOf(string roleCode);
}

/// <summary>A role's name to show (front-end request, 18 November 2026): its own label in the caller's languages, else its template's name.</summary>
public static class RoleLabels
{
    public static string? For(RoleFacts role, IReadOnlyList<string> chain, IRoleTemplateNames? templates) =>
        (role.Labels is { } labels ? BuildingBlocks.Application.Localisation.LanguageChain.Pick(chain, language => labels.GetValueOrDefault(language))?.Text : null)
        ?? templates?.NameOf(role.RoleCode);
}

public sealed record ListRoles : IQuery<IReadOnlyList<RoleView>>;

/// <summary>A role assignment made with scopes before they were refused (F103 interim control), for review.</summary>
public sealed record ScopedAssignmentView(Guid AssignmentId, Guid UserId, string Username, [property: CodeList("iam.cfg_roles_and_permission_sets", "role_code")] string RoleCode, AssignmentStatus Status, string[]? ScopeProducts,
    string[]? ScopeBranches, DateOnly ValidFrom, DateOnly? ValidTo);

/// <summary>
/// Query ListScopedAssignments (F103 interim control): every assignment with product or organisation scopes, which give
/// their role's permissions without the scope until enforcement is built. Review them: revoke, or keep knowing the scope has no effect.
/// </summary>
public sealed record ListScopedAssignments : IQuery<IReadOnlyList<ScopedAssignmentView>>;

public sealed record UserView(
    Guid Id, string Username, string DisplayName, [property: CodeList("iam.cfg_identity_provider_configurations", "idp_code")] string IdpCode, string? ExternalSubject, UserStatus Status, bool MfaEnrolled, DateTimeOffset? LastLoginAt,
    IReadOnlyList<RoleAssignmentView> RoleAssignments, long RowVersion, string? Email = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] ExternalSubjectLinkView? ExternalSubjectLink = null);

/// <summary>
/// The user's external-subject link on their view (BR-010): the pending or active one, else the latest. Key is the party
/// ID, intermediary code or provider ID, by kind; approvalId is the Workflow approval while the link waits for it.
/// </summary>
public sealed record ExternalSubjectLinkView(Guid Id, SubjectKind Kind, string Key, SubjectLinkStatus Status, Guid? ApprovalId);

public interface IUserQueries
{
    Task<IReadOnlyList<ScopedAssignmentView>> ScopedAssignments(CancellationToken cancellationToken);

    Task<IReadOnlyList<UserView>> List(Guid? afterId, int limit, CancellationToken cancellationToken, UserStatus? status = null);

    Task<UserView?> Get(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// Command ProvisionUser. For INSYS's own realm (idpCode KEYCLOAK) INSYS creates the Keycloak user: email is required, no
/// external subject is given, and the user is PendingIdentity until it is linked (keycloak-user-provisioning). For a
/// federated identity provider the external subject is required, and nothing is created in Keycloak (OQ-037).
/// </summary>
public sealed record ProvisionUser(string Username, string DisplayName, string IdpCode, string? ExternalSubject, bool MfaEnrolled, string? Email = null) : ICommand<Guid>;

/// <summary>Command ResendInvitation: Keycloak's required-actions email again, for a user of INSYS's own realm who has not signed in.</summary>
public sealed record ResendInvitation(Guid UserId, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record AssignRole(Guid UserId, string RoleCode, DateOnly? ValidFrom, DateOnly? ValidTo, string[]? ScopeProducts, string[]? ScopeBranches,
    long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record RevokeRole(Guid UserId, string RoleCode, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public enum UserStatusAction
{
    Lock,
    Unlock,
    Disable,
}

/// <summary>Commands LockUser, UnlockUser and DisableUser.</summary>
public sealed record ChangeUserStatus(Guid UserId, UserStatusAction Action, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record ListUsers(Guid? AfterId, int Limit, UserStatus? Status = null) : IQuery<IReadOnlyList<UserView>>;

public sealed record GetUser(Guid UserId) : IQuery<UserView>;

/// <summary>DE-020: a role assignment by its own ID, the ID its PRIVILEGED_ROLE approval carries, with the user who holds it.</summary>
public sealed record GetRoleAssignment(Guid AssignmentId) : IQuery<UserRoleAssignmentView>;

/// <summary>A role assignment with its user (DE-020): GET /identity/users/{userId} opens the user, whose ETag its changes take.</summary>
public sealed record UserRoleAssignmentView(Guid UserId, string Username, string DisplayName, RoleAssignmentView Assignment);

/// <summary>B-011: registers a client-credentials identity already made in the identity provider, for one tenant and provider. Roles are assigned as for anyone.</summary>
/// <param name="ExternalSubject">The service account's subject, the sub of its tokens.</param>
public sealed record ProvisionServiceAccount(string Username, string DisplayName, string IdpCode, string ExternalSubject) : ICommand<Guid>;

public sealed class ProvisionServiceAccountValidator : AbstractValidator<ProvisionServiceAccount>
{
    public ProvisionServiceAccountValidator()
    {
        RuleFor(c => c.Username).NotEmpty().MaximumLength(120);
        RuleFor(c => c.DisplayName).NotEmpty().MaximumLength(120);
        RuleFor(c => c.IdpCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.ExternalSubject).NotEmpty().MaximumLength(120);
    }
}

internal sealed class ProvisionServiceAccountHandler(IUserRepository users, IExecutionContext execution, IAuditTrail audit) : ICommandHandler<ProvisionServiceAccount, Guid>
{
    public Task<Result<Guid>> Handle(ProvisionServiceAccount command, CancellationToken cancellationToken)
    {
        var administrator = Administrator.Require(execution);
        if (administrator.IsFailure)
        {
            return Task.FromResult<Result<Guid>>(administrator.Error);
        }

        var account = UserAccount.ProvisionServiceAccount(Guid.CreateVersion7(), command.Username, command.DisplayName, command.IdpCode, command.ExternalSubject);
        users.Add(account);
        audit.Record(new AuditEntry("IDENTITY", "ProvisionServiceAccount", nameof(UserAccount), account.Id.ToString()));
        return Task.FromResult(Result.Success(account.Id));
    }
}

public sealed class ProvisionUserValidator : AbstractValidator<ProvisionUser>
{
    public ProvisionUserValidator()
    {
        RuleFor(c => c.Username).NotEmpty().MaximumLength(120);
        RuleFor(c => c.DisplayName).NotEmpty().MaximumLength(120);
        // BR-006: INSYS's own realm takes the name to Keycloak, whose person-name validator refuses some characters.
        RuleFor(c => c.DisplayName).Must(name => KeycloakNames.Refused(name).Count == 0).When(c => c.IdpCode == UserAccount.OwnRealm)
            .WithMessage(c => $"Keycloak does not accept these characters in a name: {string.Join(" ", KeycloakNames.Refused(c.DisplayName))}.");
        RuleFor(c => c.IdpCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.ExternalSubject).NotEmpty().MaximumLength(120).When(c => c.IdpCode != UserAccount.OwnRealm);
        RuleFor(c => c.ExternalSubject).Empty().When(c => c.IdpCode == UserAccount.OwnRealm)
            .WithMessage("OFTSure UIP creates the Keycloak user of its own realm; give its email, not an external subject.");
        RuleFor(c => c.Email).NotEmpty().MaximumLength(254).EmailAddress().When(c => c.IdpCode == UserAccount.OwnRealm);
    }
}

public sealed class AssignRoleValidator : AbstractValidator<AssignRole>
{
    public AssignRoleValidator()
    {
        RuleFor(c => c.RoleCode).NotEmpty().MaximumLength(30);
        RuleFor(c => c.ValidTo).GreaterThan(c => c.ValidFrom).When(c => c.ValidFrom is not null && c.ValidTo is not null);
    }
}

public sealed class RevokeRoleValidator : AbstractValidator<RevokeRole>
{
    public RevokeRoleValidator() => RuleFor(c => c.RoleCode).NotEmpty().MaximumLength(30);
}

internal static class Administrator
{
    /// <summary>User administration is done by identified users; their ID is assigned_by (IAM-006).</summary>
    public static Result<Guid> Require(IExecutionContext execution) =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "User administration is done by identified users.");

    public static async Task<Result<UserAccount>> Load(IUserRepository users, Guid userId, long expectedVersion, CancellationToken cancellationToken)
    {
        var user = await users.Get(userId, cancellationToken);
        if (user is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The user was not found.");
        }

        return user.RowVersion == expectedVersion
            ? user
            : Error.PreconditionFailed(ErrorCodes.PreconditionFailed, "The user has changed since it was read.");
    }
}

internal sealed class ProvisionUserHandler(IUserRepository users, IExecutionContext execution, IClock clock, IAuditTrail audit) : ICommandHandler<ProvisionUser, Guid>
{
    public async Task<Result<Guid>> Handle(ProvisionUser command, CancellationToken cancellationToken)
    {
        var administrator = Administrator.Require(execution);
        if (administrator.IsFailure)
        {
            return administrator.Error;
        }

        if (await users.UsernameExists(command.Username, cancellationToken))
        {
            return Error.Conflict(IdentityErrorCodes.UsernameTaken, "Another user in this tenant has this username.");
        }

        var user = command.IdpCode == UserAccount.OwnRealm
            ? UserAccount.ProvisionUserInOwnRealm(Guid.CreateVersion7(), command.Username, command.DisplayName, command.Email!, command.MfaEnrolled, clock.UtcNow)
            : UserAccount.ProvisionUser(Guid.CreateVersion7(), command.Username, command.DisplayName, command.IdpCode, command.ExternalSubject!, command.MfaEnrolled);
        users.Add(user);
        audit.Record(new AuditEntry("IDENTITY", "ProvisionUser", nameof(UserAccount), user.Id.ToString(),
            new Dictionary<string, string?> { ["idp"] = command.IdpCode }));
        return user.Id;
    }
}

internal sealed class AssignRoleHandler(IUserRepository users, IRolePolicyReader policy, IExecutionContext execution, ITenantContext tenant, IClock clock, IBusinessDate businessDate,
    IAuditTrail audit, IAfterCommit afterCommit, IPermissionCache cache) : ICommandHandler<AssignRole, long>
{
    public async Task<Result<long>> Handle(AssignRole command, CancellationToken cancellationToken)
    {
        var administrator = Administrator.Require(execution);
        if (administrator.IsFailure)
        {
            return administrator.Error;
        }

        var user = await Administrator.Load(users, command.UserId, command.ExpectedVersion, cancellationToken);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var today = businessDate.Today;
        var held = user.Value.EffectiveAssignments(today).Select(a => a.RoleCode).ToList();
        var roles = await policy.Roles([command.RoleCode, .. held], today, cancellationToken);
        var role = roles.FirstOrDefault(r => r.RoleCode == command.RoleCode) ?? new RoleFacts(command.RoleCode, false, new HashSet<string>(), false);

        var rules = await policy.ConflictRules(today, cancellationToken);
        audit.Record(new AuditEntry("IDENTITY", "AssignRole", nameof(UserAccount), command.UserId.ToString(),
            new Dictionary<string, string?> { ["role"] = command.RoleCode }));

        var result = user.Value.AssignRole(role, roles.Where(r => held.Contains(r.RoleCode)).ToList(), rules, command.ValidFrom ?? today, command.ValidTo,
            command.ScopeProducts, command.ScopeBranches, administrator.Value, today, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        var tenantId = tenant.RequireTenantId();
        afterCommit.Enqueue(() => cache.EvictTenant(tenantId));
        return user.Value.RowVersion;
    }
}

internal sealed class RevokeRoleHandler(IUserRepository users, IExecutionContext execution, ITenantContext tenant, IClock clock, IBusinessDate businessDate, IAuditTrail audit,
    IAfterCommit afterCommit, IPermissionCache cache) : ICommandHandler<RevokeRole, long>
{
    public async Task<Result<long>> Handle(RevokeRole command, CancellationToken cancellationToken)
    {
        var administrator = Administrator.Require(execution);
        if (administrator.IsFailure)
        {
            return administrator.Error;
        }

        var user = await Administrator.Load(users, command.UserId, command.ExpectedVersion, cancellationToken);
        if (user.IsFailure)
        {
            return user.Error;
        }

        audit.Record(new AuditEntry("IDENTITY", "RevokeRole", nameof(UserAccount), command.UserId.ToString(),
            new Dictionary<string, string?> { ["role"] = command.RoleCode }));
        var result = user.Value.RevokeRole(command.RoleCode, administrator.Value, businessDate.Today, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        // IAM-005: evict as soon as the revocation commits, so the very next request is resolved without the role.
        var tenantId = tenant.RequireTenantId();
        afterCommit.Enqueue(() => cache.EvictTenant(tenantId));
        return user.Value.RowVersion;
    }
}

internal sealed class ChangeUserStatusHandler(IUserRepository users, IExecutionContext execution, ITenantContext tenant, IClock clock, IAuditTrail audit,
    IAfterCommit afterCommit, IPermissionCache cache) : ICommandHandler<ChangeUserStatus, long>
{
    public async Task<Result<long>> Handle(ChangeUserStatus command, CancellationToken cancellationToken)
    {
        var administrator = Administrator.Require(execution);
        if (administrator.IsFailure)
        {
            return administrator.Error;
        }

        var user = await Administrator.Load(users, command.UserId, command.ExpectedVersion, cancellationToken);
        if (user.IsFailure)
        {
            return user.Error;
        }

        audit.Record(new AuditEntry("IDENTITY", $"{command.Action}User", nameof(UserAccount), command.UserId.ToString()));
        var result = command.Action switch
        {
            UserStatusAction.Lock => user.Value.LockUser(clock.UtcNow),
            UserStatusAction.Unlock => user.Value.UnlockUser(clock.UtcNow),
            _ => user.Value.DisableUser(clock.UtcNow),
        };
        if (result.IsFailure)
        {
            return result.Error;
        }

        var tenantId = tenant.RequireTenantId();
        afterCommit.Enqueue(() => cache.EvictTenant(tenantId));
        return user.Value.RowVersion;
    }
}

internal sealed class ListUsersHandler(IUserQueries queries) : IQueryHandler<ListUsers, IReadOnlyList<UserView>>
{
    public async Task<Result<IReadOnlyList<UserView>>> Handle(ListUsers query, CancellationToken cancellationToken) =>
        Result.Success(await queries.List(query.AfterId, query.Limit, cancellationToken, query.Status));
}

internal sealed class ListScopedAssignmentsHandler(IUserQueries queries) : IQueryHandler<ListScopedAssignments, IReadOnlyList<ScopedAssignmentView>>
{
    public async Task<Result<IReadOnlyList<ScopedAssignmentView>>> Handle(ListScopedAssignments query, CancellationToken cancellationToken) =>
        Result.Success(await queries.ScopedAssignments(cancellationToken));
}

internal sealed class ListRolesHandler(IRolePolicyReader roles, IBusinessDate businessDate, BuildingBlocks.Application.Localisation.RequestLanguage request,
    IEnumerable<IRoleTemplateNames> templates) : IQueryHandler<ListRoles, IReadOnlyList<RoleView>>
{
    public async Task<Result<IReadOnlyList<RoleView>>> Handle(ListRoles query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<RoleView>>((await roles.AllRoles(businessDate.Today, cancellationToken))
            .Select(r => new RoleView(r.RoleCode, r.Privileged, r.RequiresMfa, r.Privileged, [.. r.Permissions.Order(StringComparer.Ordinal)], r.ScopeProducts,
                r.ScopeBranches, RoleLabels.For(r, request.Chain, templates.FirstOrDefault())))
            .ToList());
}

internal sealed class GetUserHandler(IUserQueries queries, IUserRepository users, IApprovalHistory history)
    : IQueryHandler<GetUser, UserView>, IQueryHandler<GetRoleAssignment, UserRoleAssignmentView>
{
    public async Task<Result<UserRoleAssignmentView>> Handle(GetRoleAssignment query, CancellationToken cancellationToken)
    {
        var holder = await users.ByAssignment(query.AssignmentId, cancellationToken);
        if (holder is null || await Handle(new GetUser(holder.Id), cancellationToken) is not { IsSuccess: true } user
            || user.Value.RoleAssignments.SingleOrDefault(a => a.Id == query.AssignmentId) is not { } assignment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The role assignment was not found.");
        }

        return new UserRoleAssignmentView(user.Value.Id, user.Value.Username, user.Value.DisplayName, assignment);
    }

    public async Task<Result<UserView>> Handle(GetUser query, CancellationToken cancellationToken)
    {
        if (await queries.Get(query.UserId, cancellationToken) is not { } user)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The user was not found.");
        }

        // OQ-113: an assignment that needed approval shows how its latest approval ended without being granted.
        var assignments = new List<RoleAssignmentView>(user.RoleAssignments.Count);
        foreach (var assignment in user.RoleAssignments)
        {
            assignments.Add(assignment.RequiresApproval || assignment.Status is AssignmentStatus.Rejected or AssignmentStatus.PendingApproval
                ? assignment with { LatestRejection = await history.Latest(IdentityApprovals.BusinessRefType, assignment.Id, cancellationToken) }
                : assignment);
        }

        return user with { RoleAssignments = assignments };
    }
}

/// <summary>
/// Identity's policy for Workflow's decision on a privileged role assignment (OQ-038): granted, the assignment becomes
/// active and RoleAssigned evicts the permission cache; rejected, it never applies. The same for an external user's
/// subject link. A redelivered decision already applied changes nothing; one the record will not take (it changed after
/// it was submitted) parks the delivery (D-5, ADR-022): an ending as APPROVAL_ENDING_NOT_APPLIED, a grant as
/// APPROVAL_NOT_APPLIED, which Workflow marks not applied and tells the requester.
/// </summary>
public sealed class PrivilegedRoleApprovalPolicy(IUserRepository users, IClock clock) :
    IIntegrationEventHandler<ApprovalGranted>,
    IIntegrationEventHandler<ApprovalRejected>
{
    public Task Handle(ApprovalGranted granted, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Decide(granted.BusinessRefType, granted.BusinessRefId, approved: true, granted.ApprovalId, granted.ApprovalType, granted.CheckerId, cancellationToken);

    public Task Handle(ApprovalRejected rejected, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Decide(rejected.BusinessRefType, rejected.BusinessRefId, approved: false, rejected.ApprovalId, rejected.ApprovalType, rejected.CheckerId, cancellationToken);

    private async Task Decide(string businessRefType, Guid assignmentId, bool approved, Guid approvalId, string approvalType, Guid checkerId,
        CancellationToken cancellationToken)
    {
        // Every ending other than approval (rejected, expired, withdrawn) rejects it; one already rejected, or a grant
        // already applied by this checker, is a redelivery.
        if (businessRefType == IdentityApprovals.BusinessRefType && await users.ByAssignment(assignmentId, cancellationToken) is { } user
            && !(approved ? user.AssignmentApprovalApplied(assignmentId, checkerId) : user.AssignmentEndingApplied(assignmentId)))
        {
            Applied(user.DecideAssignment(assignmentId, approved, checkerId, clock.UtcNow), approved, approvalType, approvalId);
        }

        // An external user's link (external-user-access.md §1): approved, it takes effect; any other ending, it never does.
        if (businessRefType == IdentityApprovals.SubjectLinkBusinessRefType && await users.ByLink(assignmentId, cancellationToken) is { } linked
            && !(approved ? linked.SubjectLinkApprovalApplied(assignmentId, checkerId) : linked.SubjectLinkEndingApplied(assignmentId)))
        {
            Applied(linked.DecideSubjectLink(assignmentId, approved, checkerId, clock.UtcNow), approved, approvalType, approvalId);
        }
    }

    /// <summary>D-5: a decision the record would not take parks the delivery (ADR-022); a granted one is never only logged.</summary>
    private static void Applied(Result decided, bool approved, string approvalType, Guid approvalId)
    {
        if (decided.IsFailure)
        {
            throw new PrerequisiteMissingException(approved ? PrerequisiteCodes.ApprovalNotApplied : PrerequisiteCodes.ApprovalEndingNotApplied,
                $"{approvalType}:{approvalId}");
        }
    }
}

internal sealed class ResendInvitationHandler(IUserRepository users, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<ResendInvitation, long>
{
    public async Task<Result<long>> Handle(ResendInvitation command, CancellationToken cancellationToken)
    {
        var administrator = Administrator.Require(execution);
        if (administrator.IsFailure)
        {
            return administrator.Error;
        }

        var user = await Administrator.Load(users, command.UserId, command.ExpectedVersion, cancellationToken);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var result = user.Value.ResendInvitation(clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        audit.Record(new AuditEntry("IDENTITY", "ResendInvitation", nameof(UserAccount), command.UserId.ToString()));
        return user.Value.RowVersion;
    }
}
