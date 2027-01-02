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
using Insys.BuildingBlocks.Contracts;

namespace Insys.Identity.Contracts;

/// <summary>Permission codes for user administration (iam.ref_permission_catalogue format).</summary>
public static class IdentityPermissions
{
    public const string UserRead = "user.read";
    public const string UserCreate = "user.create";
    public const string UserUpdate = "user.update";
    public const string PrivilegedAccessRead = "privileged_access.read";
    public const string PrivilegedAccessCreate = "privileged_access.create";
    public const string PrivilegedAccessApprove = "privileged_access.approve";
    public const string AccessReviewRead = "access_review.read";
    public const string AccessReviewCreate = "access_review.create";
    public const string AccessReviewUpdate = "access_review.update";
}

/// <summary>A revoked review item, by reference only (INT-007).</summary>
public sealed record RevokedAccess(Guid UserId, string RoleCode);

/// <summary>Consumed by Identity itself: the roles revoked in the review end today (IAM-005).</summary>
[IntegrationEvent("iam.AccessReviewCompleted")]
public sealed record AccessReviewCompleted(Guid ReviewId, IReadOnlyList<RevokedAccess> Revoked) : IIntegrationEvent;

/// <summary>Consumed by Identity itself to drop cached permissions for the tenant (IAM-005).</summary>
[IntegrationEvent("iam.RoleAssigned")]
public sealed record RoleAssigned(Guid UserId, string RoleCode, DateOnly ValidFrom, DateOnly? ValidTo) : IIntegrationEvent;

[IntegrationEvent("iam.RoleRevoked")]
public sealed record RoleRevoked(Guid UserId, string RoleCode) : IIntegrationEvent;

[IntegrationEvent("iam.UserDisabled")]
public sealed record UserDisabled(Guid UserId) : IIntegrationEvent;

/// <summary>An unlocked user may sign in again; its Keycloak user is enabled again (keycloak-user-provisioning §5).</summary>
[IntegrationEvent("iam.UserReenabled")]
public sealed record UserReenabled(Guid UserId) : IIntegrationEvent;

/// <summary>
/// A user's preferred language changed (an ISO 639-1 code), or was cleared (null). Identity sets the Keycloak user's locale to it, so the next
/// sign-in page and the console's ID token agree with INSYS (French plan step 2, Ade, 2 December 2026).
/// </summary>
[IntegrationEvent("iam.UserPreferredLanguageChanged")]
public sealed record UserPreferredLanguageChanged(Guid UserId, string? Language) : IIntegrationEvent;

/// <summary>A user of INSYS's own realm waits for its Keycloak user (keycloak-user-provisioning §4). Carries no personal data (INT-007).</summary>
[IntegrationEvent("iam.UserIdentityRequested")]
public sealed record UserIdentityRequested(Guid UserId) : IIntegrationEvent;

/// <summary>Keycloak's required-actions email is to be sent to the user (UPDATE_PASSWORD, CONFIGURE_TOTP).</summary>
[IntegrationEvent("iam.UserInvitationRequested")]
public sealed record UserInvitationRequested(Guid UserId, IReadOnlyList<string> Actions) : IIntegrationEvent;

/// <summary>Public query interface: the roles a user holds today, for approval authority (WFL-004). Read on Identity's own connection.</summary>
public interface IUserRoleQuery
{
    Task<IReadOnlyList<string>> EffectiveRoles(Guid tenantId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Whether an active user holds, on the day, a role in force granting the function: for onboarding readiness.</summary>
    Task<bool> AnyActiveHolder(Guid tenantId, string functionCode, DateOnly day, CancellationToken cancellationToken, bool serviceAccountsOnly = false);

    /// <summary>
    /// OQ-232 slice 2: the active staff people of the tenant (person accounts with no external link; never a service account or a portal user) who hold, on
    /// the day, a role in force granting the function, by user ID: the candidates a module then checks one by one (who could decide an approval).
    /// </summary>
    Task<IReadOnlyList<Guid>> ActiveStaffHolders(Guid tenantId, string functionCode, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>
/// X2 (Ade, 2 January 2027): a user account's email address and preferred language, for Communications' notices to staff users. Personal data: never
/// logged, put in an event or an exception, or kept by the caller; <see cref="ToString"/> leaves the address out.
/// </summary>
/// <param name="PreferredLanguage">The account's preferred language (ISO 639-1), for the template's language; null when the user has set none.</param>
public sealed record UserEmailAddress(string Email, string? PreferredLanguage)
{
    public override string ToString() => $"UserEmailAddress {{ Email = ***, PreferredLanguage = {PreferredLanguage} }}";
}

/// <summary>
/// Public query interface (X2): the email address of a user account in the tenant, read on Identity's own connection under the tenant's row-level
/// security, so a user of another tenant is never resolved. Only an active person's account with an address resolves: an unknown, pending, invited,
/// locked or disabled user, a service account, or one with no address resolves to null ("no address").
/// </summary>
public interface IUserEmailAddresses
{
    Task<UserEmailAddress?> Resolve(Guid tenantId, Guid userId, CancellationToken cancellationToken);
}

/// <summary>A privileged role assignment is approved in Workflow (SRS-002, ADR-009): one approval per assignment.</summary>
public static class IdentityApprovals
{
    public const string BusinessRefType = "ROLE_ASSIGNMENT";

    public const string ApprovalType = "PRIVILEGED_ROLE";

    /// <summary>A new tenant's first administrator (OQ-067), approved by a second platform administrator.</summary>
    public const string TenantAdministratorBusinessRefType = "TENANT_ADMIN_REQUEST";

    public const string TenantAdministratorApprovalType = "TENANT_ADMINISTRATOR";

    /// <summary>An external user's link to a party, intermediary or provider (external-user-access.md §1), approved by a second person.</summary>
    public const string SubjectLinkBusinessRefType = "SUBJECT_LINK";

    public const string SubjectLinkApprovalType = "EXTERNAL_SUBJECT_LINK";
}

/// <summary>An external user's link took effect or ended: Identity drops cached principals for the tenant (IAM-005).</summary>
[IntegrationEvent("iam.SubjectLinkChanged")]
public sealed record SubjectLinkChanged(Guid UserId) : IIntegrationEvent;

/// <summary>
/// A new tenant's first administrator exists (OQ-067). Published in the platform operator tenant; Tenancy completes the
/// tenant's ORGANISATION_AND_ACCESS onboarding step when it is the current one.
/// </summary>
[IntegrationEvent("iam.TenantAdministratorProvisioned")]
public sealed record TenantAdministratorProvisioned(Guid TargetTenantId, Guid UserId, string RoleCode) : IIntegrationEvent;

/// <summary>
/// An administrator the platform provisioned (first or additional) holds the tenant administrator role (BR-013).
/// Published in the administrator's own tenant; Workflow puts the role's approval authority in force there if the
/// tenant has none for it yet.
/// </summary>
[IntegrationEvent("iam.AdministratorGranted")]
public sealed record AdministratorGranted(Guid UserId, string RoleCode) : IIntegrationEvent;

/// <summary>
/// The tenant's roles in force that grant portal functions (OQ-165, BR-140), for onboarding readiness CHANNELS: each with the functions it grants of one
/// portal audience (CUSTOMER, BROKER or PROVIDER), from the function catalogue's audiences. A role whose functions span audiences appears once per audience.
/// </summary>
public interface IPortalRoles
{
    Task<IReadOnlyList<(string RoleCode, string Audience, IReadOnlyList<string> Functions)>> InForce(Guid tenantId, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>
/// The tenant's staff roles in force with their permissions (onboarding readiness CHANNELS): every role except those whose
/// every holder is an external (portal) user, who act through partner channels instead, and those whose every function is a portal function (OQ-165).
/// </summary>
public interface IStaffRoles
{
    /// <summary>The staff roles in force with the permissions their functions grant (ADR-026 §2): who can act, for onboarding readiness.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlySet<string>>> Permissions(Guid tenantId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The staff roles in force with the functions they grant (ADR-026).</summary>
    Task<IReadOnlyList<(string RoleCode, IReadOnlyList<string> Functions)>> InForce(Guid tenantId, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>One of INSYS's role templates (BR-088, GET /identity/role-templates): its code and name.</summary>
public sealed record RoleTemplateEntry(string Code, string Name);

/// <summary>
/// Public query interface: INSYS's role templates, by code and name. AI-3 maps a tenant's role titles onto them, never onto permissions (OQ-188, Ade,
/// 19 November 2026), and its verifier drops a template code that isn't one of these.
/// </summary>
public interface IRoleTemplateCatalogue
{
    IReadOnlyList<RoleTemplateEntry> Templates { get; }
}
