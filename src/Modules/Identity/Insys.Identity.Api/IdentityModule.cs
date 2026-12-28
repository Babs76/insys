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
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Api.Functions;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.Identity.Api.StaticData;
using Insys.Identity.Application.Access;
using Insys.Identity.Application.Tenants;
using Insys.Identity.Application.Users;
using Insys.Identity.Domain.Access;
using Insys.Identity.Domain.Users;
using Insys.Identity.Contracts;
using Insys.Identity.Infrastructure;
using Insys.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Insys.Identity.Api;

/// <param name="ExternalSubject">For a federated identity provider: the user's subject there. Not given for INSYS's own realm (idpCode KEYCLOAK).</param>
/// <param name="Email">For INSYS's own realm: INSYS creates the Keycloak user and Keycloak sends the invitation here.</param>
public sealed record ProvisionUserRequest(string Username, string DisplayName, [property: CodeList("iam.cfg_identity_provider_configurations", "idp_code")] string IdpCode, string? ExternalSubject, bool MfaEnrolled, string? Email = null);

/// <summary>A new tenant's first administrator (OQ-067): the user, and the functions of the tenant's TENANT_ADMIN role (ADR-026, OQ-099).</summary>
/// <param name="Administrators">Exactly two people (BR-013), each with a username of their own.</param>
/// <param name="Functions">The functions of the tenant's TENANT_ADMIN role: at least one, each a staff function in force in the catalogue (OQ-099).</param>
public sealed record ProvisionTenantAdministratorRequest(Guid TenantId,
    [property: System.ComponentModel.DataAnnotations.MinLength(2), System.ComponentModel.DataAnnotations.MaxLength(2)] IReadOnlyList<TenantAdministratorPersonInput> Administrators,
    [property: System.ComponentModel.DataAnnotations.MinLength(1)] string[] Functions);

public sealed record AdditionalAdministratorRequest(Guid TenantId, TenantAdministratorPersonInput Administrator);

public sealed record SubjectLinkRequest(Domain.Users.SubjectKind Kind, Guid? PartyId, [property: CodeList("commission.mst_intermediary_register", "intermediary_code")] string? IntermediaryCode, string? ProviderId);

public sealed record AssignRoleRequest([property: CodeList("iam.cfg_roles_and_permission_sets", "role_code")] string RoleCode, DateOnly? ValidFrom, DateOnly? ValidTo, string[]? ScopeProducts, string[]? ScopeBranches);

public sealed record RevokeRoleRequest([property: CodeList("iam.cfg_roles_and_permission_sets", "role_code")] string RoleCode);

public sealed record PreferredLanguageRequest(string? Language);

public sealed record RequestAccessRequest(Guid UserId, string Purpose, DateTimeOffset ValidFrom, DateTimeOffset ValidTo);

public sealed record RejectAccessRequest(string Reason);

public sealed record StartReviewRequest(ReviewScope Scope, Guid ReviewerId, DateOnly DueDate);

/// <summary>The Identity module: tenant-scoped users and role assignments (IAM-001), resolved per request into permissions.</summary>
public sealed class IdentityModule : IModule
{
    public string Name => "Identity";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => IdentityFunctions.All;

    /// <summary>A platform module: open to the operator tenant (ADR-024).</summary>
    public bool HoldsBusinessData => false;

    /// <summary>BR-006: the display-name rule of INSYS's own realm, in the description of each endpoint that provisions a user.</summary>
    private static readonly string DisplayNameRule = "With idpCode KEYCLOAK, displayName must not contain a character Keycloak's name validator refuses ("
        + string.Join(" ", KeycloakNames.ProhibitedCharacters.ToCharArray()) + " and control characters): a 422 with a field error on displayName (BR-006).";

    /// <summary>OQ-099 follow-up (Ade, 21 November 2026): a grant that can't be applied ends the request.</summary>
    private const string NotAppliedRule = "A request granted in Workflow whose grant can't be applied (the new tenant has had users since, the tenant's "
        + "TENANT_ADMIN role is no longer in force, a username is now taken, or the functions hold both sides of a platform baseline segregation-of-duties "
        + "rule) creates nothing and ends NotApplied, a final state: notAppliedReason says why in plain text (null otherwise), decidedBy is the "
        + "approval's checker and decidedAt when it ended, and the Workflow approval reads NotApplied. A new request may then be made for the tenant.";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddIdentityInfrastructure();
        services.AddSingleton<Application.Users.IRoleTemplateNames, RoleTemplateNames>();
        services.AddSingleton<Contracts.IRoleTemplateCatalogue, RoleTemplateNames>();
        services.AddSingleton<BuildingBlocks.Infrastructure.StaticData.IStaticRecordValidator, RoleFunctionGrantValidator>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        IdentityStaticDataEndpoints.MapStaticData(api);
        var me = api.MapGroup("/identity/me").WithTags(Name);
        me.MapGet("/", async (IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetMe(), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                }))
            .Produces<MeView>(StatusCodes.Status200OK)
            .WithName("GetMe")
            .WithSummary("The signed-in user: profile, tenant, languages, role assignments and effective permissions with their scopes (GAP-003)")
            .RequireSignedInUser()
            .ForPortal(BuildingBlocks.Application.Context.ExternalSubject.Party, BuildingBlocks.Application.Context.ExternalSubject.Intermediary,
                BuildingBlocks.Application.Context.ExternalSubject.Provider);

        me.MapGet("/menu", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetMyMenu(), ct)).ToHttp(view => Results.Ok(view)))
            .Produces<MenuView>(StatusCodes.Status200OK)
            .WithName("GetMyMenu")
            .WithSummary("The signed-in user's menu: the domains, sub-domains, screens and actions they may use now (ADR-026 §3)")
            .WithDescription("Filtered by the platform's catalogue, the tenant's enablement and feature entitlements, the user's roles in effect and their "
                + "audience (CUSTOMER, BROKER or PROVIDER for an external user, PLATFORM in the operator tenant, else STAFF). While the tenant is Onboarding "
                + "only the functions open then appear. Ordered by the catalogue; labelKey is the translation key, label the text in the request's language.")
            .RequireSignedInUser()
            .ForPortal(BuildingBlocks.Application.Context.ExternalSubject.Party, BuildingBlocks.Application.Context.ExternalSubject.Intermediary,
                BuildingBlocks.Application.Context.ExternalSubject.Provider);

        me.MapGet("/attention", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetMyAttention(), ct)).ToHttp(view => Results.Ok(view)))
            .Produces<AttentionView>(StatusCodes.Status200OK)
            .WithName("GetMyAttention")
            .WithSummary("What needs the signed-in portal user's attention: renewals to answer, invoices to pay, cases awaiting them (BR-137)")
            .WithDescription("One group per kind the user's portal reaches, each on a screen of their menu (functionCode) they may use now: up to five records, "
                + "oldest first, with more when there are others. Each record is exactly one the screen's list shows them; open it with that screen's read by its id. "
                + "A group with no items means nothing of that kind waits. A staff user gets no groups.")
            .RequireSignedInUser()
            .ForPortal(BuildingBlocks.Application.Context.ExternalSubject.Party, BuildingBlocks.Application.Context.ExternalSubject.Intermediary,
                BuildingBlocks.Application.Context.ExternalSubject.Provider);

        me.MapPut("/preferred-language", (PreferredLanguageRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, v => dispatcher.Send(new ChangeMyPreferredLanguage(request.Language, v), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("ChangeMyPreferredLanguage")
            .WithSummary("Set or clear the signed-in user's preferred language (one of the tenant's languages)")
            .RequireSignedInUser();

        // BR-134: a client's screen failed. Codes only, logged with the tenant and user for support; changes no record, so no Idempotency-Key.
        me.MapPost("/client-errors", async (ReportClientError request, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(request, ct)).ToHttp(_ => Results.Accepted()))
            .Produces(StatusCodes.Status202Accepted)
            .WithName("IdentityReportClientError")
            .WithSummary("Report that one of the client's screens failed, for support (BR-134)")
            .WithDescription("Codes only: the error type, the screen's function code, the app version, when it happened and the last X-Correlation-Id the client "
                + "received. No free text, stack trace or personal data. Kept in the API's log with the caller's tenant and user, nowhere else. Rate limited per user "
                + "(10 a minute by default); over the limit gives 429 with Retry-After.")
            .RequireRateLimiting(BuildingBlocks.Api.ClientErrorLimit.Policy)
            .RequireSignedInUser()
            .ForPortal(BuildingBlocks.Application.Context.ExternalSubject.Party, BuildingBlocks.Application.Context.ExternalSubject.Intermediary,
                BuildingBlocks.Application.Context.ExternalSubject.Provider);

        api.MapPost("/identity/users/display-names", async (DisplayNamesRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new LookupDisplayNames(request.Ids ?? []), ct)).ToHttp(names => Results.Ok(names)))
            .Produces<IReadOnlyList<DisplayNameView>>(StatusCodes.Status200OK)
            .WithTags(Name)
            .WithName("IdentityLookupDisplayNames")
            .WithSummary("Display names for up to 100 user IDs, for showing who did what (BR-021)")
            .WithDescription("For any signed-in staff user, for their own tenant: each ID that is a user of the tenant (active or not) comes back with its "
                + "display name, a platform operator's ID with \"Platform operator\", and any other ID is left out. Changes nothing (no Idempotency-Key). "
                + "Portal users cannot call it; their views show a role or team instead.")
            .RequireSignedInUser();

        api.MapGet("/identity/roles", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListRoles(), ct)).ToHttp(roles => Results.Ok(roles)))
            .WithTags(Name)
            .Produces<IReadOnlyList<RoleView>>(StatusCodes.Status200OK)
            .WithName("ListRoles")
            .WithSummary("List the roles the tenant can assign")
            .WithDescription("Each role says whether it is privileged, requires MFA and needs a second administrator's approval to assign (GAP-021, OQ-038). "
                + "Assigning a role that needs approval creates a PendingApproval assignment that gives no permission until approved.")
            .RequirePermission(IdentityPermissions.UserRead);

        // BR-088: the default role templates (OQ-111), read only, from the same source as the addendum and its tests. The
        // front end prefills a tenant's first-administrator request with TENANT_ADMIN's functions.
        var templates = api.MapGroup("/identity/role-templates").WithTags(Name);
        templates.MapGet("/", () => Results.Ok(RoleTemplates.Summaries(FunctionRegistry.All())))
            .Produces<IReadOnlyList<RoleTemplateSummary>>(StatusCodes.Status200OK)
            .WithName("IdentityListRoleTemplates")
            .WithSummary("List the default role templates (OQ-111)")
            .WithDescription("Starting points for a tenant's own roles, never seeded: copying one creates the tenant's role and its function grants, approved "
                + "like any Tier 1 change. Every template passes the segregation-of-duties rules. Platform templates (actorType PLATFORM) are for the operator tenant.")
            .RequirePermission(IdentityPermissions.UserRead);

        templates.MapGet("/{code}", async (string code, Guid? tenantId, ITenantContext tenant, IOptions<PlatformOptions> platform, ITenantProfiles profiles,
                ITenantFunctionSettings settings, IBusinessDate businessDate, CancellationToken ct) =>
            {
                if (RoleTemplates.All.All(t => t.Code != code))
                {
                    return Problems.For(ErrorCodes.NotFound, $"No role template has the code {code}.", StatusCodes.Status404NotFound);
                }

                if (tenantId is not { } target)
                {
                    return Results.Ok(RoleTemplates.View(code, FunctionRegistry.All()));
                }

                // A tenant reads availability for itself; the platform operator for any tenant (its first administrators).
                var operatorId = platform.Value.OperatorTenantId;
                if (target != tenant.RequireTenantId() && tenant.RequireTenantId() != operatorId)
                {
                    return Problems.For(ErrorCodes.Forbidden, "Only the platform operator reads a template for another tenant.", StatusCodes.Status403Forbidden);
                }

                if (await profiles.Get(target, ct) is null)
                {
                    return Problems.For(ErrorCodes.NotFound, "The tenant was not found.", StatusCodes.Status404NotFound);
                }

                // The checks a user holding the function meets (ADR-026 §2), as the first-administrator request applies them.
                var allowed = await settings.For(target, businessDate.TodayFor(target), ct);
                return Results.Ok(RoleTemplates.View(code, FunctionRegistry.All(), target, f => FunctionHolding.Refusal(f.Code, f.Feature, allowed, target == operatorId)));
            })
            .Produces<RoleTemplateView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("IdentityGetRoleTemplate")
            .WithSummary("Get a default role template with its functions, their audiences and privileged flags (OQ-111)")
            .WithDescription("The template's functions are expanded from the function catalogue as built: the screens and actions of its sub-domains for its "
                + "actor type, less JOB, privileged and excluded functions, then the functions it names. An action brings its screen. Privileged says whether "
                + "assigning a role holding the function is a PRIVILEGED_ROLE approval. With tenantId (the caller's own tenant, or any tenant for the platform "
                + "operator), each function says whether that tenant can hold it now: not disabled by the tenant and its feature entitled. Prefill a request "
                + "for the tenant, such as its first administrators' TENANT_ADMIN functions, with the available ones only.")
            .RequirePermission(IdentityPermissions.UserRead);

        api.MapGet("/identity/role-assignments/scoped", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListScopedAssignments(), ct)).ToHttp(items => Results.Ok(items)))
            .WithTags(Name)
            .Produces<IReadOnlyList<ScopedAssignmentView>>(StatusCodes.Status200OK)
            .WithName("IdentityListScopedAssignments")
            .WithSummary("Role assignments with product or organisation scopes, for review (F103)")
            .WithDescription("Each gives its role's permissions only for the records of its products and organisation nodes (with the nodes below them).")
            .RequirePermission(IdentityPermissions.UserRead);

        // DE-020: a role assignment and a subject link by the IDs their approvals carry.
        api.MapGet("/identity/role-assignments/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetRoleAssignment(id), ct)).ToHttp(Results.Ok))
            .WithTags(Name)
            .Produces<UserRoleAssignmentView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("IdentityGetRoleAssignment")
            .WithSummary("A role assignment by its ID, the businessRefId of its PRIVILEGED_ROLE approval, with the user who holds it (DE-020)")
            .WithDescription("Under the users screen (IDENTITY_USERS) and user.read, as GET /identity/users/{userId}, which shows the same assignment (OQ-203).")
            .RequirePermission(IdentityPermissions.UserRead);

        api.MapGet("/identity/subject-links/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSubjectLinkById(id), ct)).ToHttp(Results.Ok))
            .WithTags(Name)
            .Produces<SubjectLinkView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("IdentityGetSubjectLinkById")
            .WithSummary("An external user's subject link by its ID, the businessRefId of its EXTERNAL_SUBJECT_LINK approval, pending, in effect or ended (DE-020)")
            .WithDescription("userId names the user it is for; its changes are made on the user, with the user's ETag (GET /identity/users/{userId}). As the user's "
                + "own reads (OQ-203): the link pending or in effect, else the user's latest; an earlier link is not found (404 SUBJECT_LINK_NOT_FOUND).")
            .RequirePermission(IdentityPermissions.UserRead);

        var users = api.MapGroup("/identity/users").WithTags(Name);

        users.MapPost("/service-accounts", async (ProvisionServiceAccount request, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(request, ct)).ToHttp(id => Results.Created($"/api/v1/identity/users/{id}", new CreatedId(id))))
            .Produces<CreatedId>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("ProvisionServiceAccount").WithSummary("Register a client-credentials identity already made in the identity provider; only these may present a callback token (B-011)")
            .RequirePermission(IdentityPermissions.UserCreate).RequireIdempotencyKey();
        users.MapPost("/", async (ProvisionUserRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new ProvisionUser(request.Username, request.DisplayName, request.IdpCode, request.ExternalSubject, request.MfaEnrolled, request.Email), ct))
                .ToHttp(id =>
                {
                    Concurrency.SetETag(http, 1);
                    return Results.Created($"/api/v1/identity/users/{id}", new { id });
                }))
            .Produces<CreatedId>(StatusCodes.Status201Created)
            .WithName("ProvisionUser")
            .WithSummary("Provision a user")
            .WithDescription("For OFTSure UIP's own realm (idpCode KEYCLOAK) give email and no externalSubject: the user is PendingIdentity until OFTSure UIP has created its "
                + "Keycloak user, then Invited (Keycloak emails it to set a password, and a one-time code with mfaEnrolled) until its first sign-in. For a "
                + "federated identity provider give externalSubject: the user is Invited until the first request with a token for it. A user with no roles "
                + "can sign in, and do nothing until a role is assigned. " + DisplayNameRule)
            .WithEventualEffects("for OFTSure UIP's own realm, the user becomes Invited once its Keycloak user is created; if Keycloak cannot be reached, the "
                + "creation is parked (KEYCLOAK_UNAVAILABLE) and retried; if Keycloak refuses the user for a reason retrying cannot fix, it is parked "
                + "(KEYCLOAK_USER_REFUSED, with Keycloak's reason) for someone to correct.")
            .RequirePermission(IdentityPermissions.UserCreate)
            .RequireIdempotencyKey();

        users.MapPost("/{id:guid}/resend-invitation", (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new ResendInvitation(id, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("ResendInvitation")
            .WithSummary("Send Keycloak's invitation email again, to a user of OFTSure UIP's own realm who has not signed in yet")
            .WithEventualEffects("Keycloak sends the email; if it cannot be reached, sending is parked (KEYCLOAK_UNAVAILABLE) and retried.")
            .RequirePermission(IdentityPermissions.UserUpdate);

        users.MapGet("/", async (Domain.Users.UserStatus? status, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListUsers(afterId, pageSize, status), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<UserView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<UserView>>(StatusCodes.Status200OK)
            .WithName("ListUsers")
            .WithSummary("List users")
            .RequirePermission(IdentityPermissions.UserRead);

        users.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetUser(id), ct)).ToHttp(user =>
                {
                    Concurrency.SetETag(http, user.RowVersion);
                    return Results.Ok(user);
                }))
            .Produces<UserView>(StatusCodes.Status200OK)
            .WithName("GetUser")
            .WithSummary("Get a user with its role assignments")
            .RequirePermission(IdentityPermissions.UserRead);

        users.MapPost("/{id:guid}/subject-link", (Guid id, SubjectLinkRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new LinkSubject(id, request.Kind, request.PartyId, request.IntermediaryCode, request.ProviderId, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("IdentityLinkSubject")
            .WithSummary("Link an external user to the party, intermediary or provider they are")
            .WithDescription("External-user access §1: one link per user, to a party (member portal), an intermediary (broker portal, active and licensed) or a "
                + "provider (provider portal). It gives nothing until a second person approves it.")
            .WithEventualEffects("the EXTERNAL_SUBJECT_LINK approval appears in Workflow; the link stays Pending until it is decided.")
            .RequirePermission(IdentityPermissions.UserUpdate);

        users.MapPost("/{id:guid}/subject-link/end", (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new EndSubjectLink(id, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("IdentityEndSubjectLink")
            .WithSummary("End an external user's link: their next request is already without it")
            .RequirePermission(IdentityPermissions.UserUpdate);

        users.MapGet("/{id:guid}/subject-link", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSubjectLink(id), ct)).ToHttp(Results.Ok))
            .Produces<SubjectLinkView>(StatusCodes.Status200OK)
            .WithName("IdentityGetSubjectLink")
            .WithSummary("An external user's link pending or in effect")
            .RequirePermission(IdentityPermissions.UserRead);

        users.MapPost("/{id:guid}/assign-role", (Guid id, AssignRoleRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new AssignRole(id, request.RoleCode, request.ValidFrom, request.ValidTo, request.ScopeProducts,
                    request.ScopeBranches, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("AssignRole")
            .WithSummary("Assign a role")
            .WithDescription("Refused for roles with no version in force, MFA-required roles without MFA (IAM-003) and segregation-of-duties conflicts "
                + "(SRS-002). Product and organisation scopes limit the role's permissions to those records (F103).")
            .WithEventualEffects("for a privileged role (requiresApproval), the PRIVILEGED_ROLE approval appears in Workflow; the assignment stays "
                + "PendingApproval until it is decided.")
            .RequirePermission(IdentityPermissions.UserUpdate);

        users.MapPost("/{id:guid}/revoke-role", (Guid id, RevokeRoleRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new RevokeRole(id, request.RoleCode, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("RevokeRole")
            .WithSummary("Revoke a role")
            .WithDescription("Takes effect on the user's next request (IAM-005).")
            .RequirePermission(IdentityPermissions.UserUpdate);

        MapAccess(api.MapGroup("/identity").WithTags(Name));
        MapTenantAdministrators(api.MapGroup("/identity/tenant-administrators").WithTags(Name));

        MapStatus(users, "lock", UserStatusAction.Lock, "Lock a user");
        MapStatus(users, "unlock", UserStatusAction.Unlock, "Unlock a user");
        MapStatus(users, "disable", UserStatusAction.Disable, "Disable a user and revoke their sessions (IAM-005)");
    }

    private static void MapAccess(RouteGroupBuilder identity)
    {
        var grants = identity.MapGroup("/privileged-access");
        grants.MapPost("/", async (RequestAccessRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new RequestAccess(request.UserId, request.Purpose, request.ValidFrom, request.ValidTo), ct)).ToHttp(id =>
                {
                    Concurrency.SetETag(http, 1);
                    return Results.Created($"/api/v1/identity/privileged-access/{id}", new { id });
                }))
            .Produces<CreatedId>(StatusCodes.Status201Created)
            .WithName("RequestAccess")
            .WithSummary("Request time-limited privileged access")
            .WithDescription("A purpose is recorded and the window is limited; someone other than the requester approves it (TEN-007).")
            .RequirePermission(IdentityPermissions.PrivilegedAccessCreate)
            .RequireIdempotencyKey();

        grants.MapGet("/", async (string? status, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListGrants(status, afterId, pageSize), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<GrantView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<GrantView>>(StatusCodes.Status200OK)
            .WithName("ListPrivilegedAccess")
            .WithSummary("List privileged access requests and grants")
            .RequirePermission(IdentityPermissions.PrivilegedAccessRead);

        grants.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetGrant(id), ct)).ToHttp(grant =>
                {
                    Concurrency.SetETag(http, grant.RowVersion);
                    return Results.Ok(grant);
                }))
            .Produces<GrantView>(StatusCodes.Status200OK)
            .WithName("GetPrivilegedAccess")
            .WithSummary("Get a privileged access request or grant")
            .RequirePermission(IdentityPermissions.PrivilegedAccessRead);

        grants.MapPost("/{id:guid}/approve", (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new ApproveAccess(id, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("ApproveAccess")
            .WithSummary("Approve privileged access (not by the requester)")
            .RequirePermission(IdentityPermissions.PrivilegedAccessApprove);

        grants.MapPost("/{id:guid}/reject", (Guid id, RejectAccessRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new RejectAccess(id, request.Reason, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("RejectAccess")
            .WithSummary("Reject privileged access, with a reason")
            .RequirePermission(IdentityPermissions.PrivilegedAccessApprove);

        var reviews = identity.MapGroup("/access-reviews");
        reviews.MapPost("/", async (StartReviewRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new StartReview(request.Scope, request.ReviewerId, request.DueDate), ct)).ToHttp(id =>
                {
                    Concurrency.SetETag(http, 1);
                    return Results.Created($"/api/v1/identity/access-reviews/{id}", new { id });
                }))
            .Produces<CreatedId>(StatusCodes.Status201Created)
            .WithName("StartReview")
            .WithSummary("Start an access review")
            .WithDescription("Takes a snapshot of the role assignments in scope (AllUsers or Privileged) as review items.")
            .RequirePermission(IdentityPermissions.AccessReviewCreate)
            .RequireIdempotencyKey();

        reviews.MapGet("/", async (Domain.Access.ReviewStatus? status, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListReviews(afterId, pageSize, status), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<ReviewView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<ReviewView>>(StatusCodes.Status200OK)
            .WithName("ListAccessReviews")
            .WithSummary("List access reviews")
            .RequirePermission(IdentityPermissions.AccessReviewRead);

        // OQ-197 (Ade, 20 November 2026): who holds both sides of a BLOCK segregation-of-duties rule in force, for an access review; read on an existing
        // tenant before the deploy that enforces the baseline.
        reviews.MapGet("/segregation-conflicts", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListSegregationConflicts(), ct)).ToHttp(items => Results.Ok(items)))
            .Produces<IReadOnlyList<SegregationConflictView>>(StatusCodes.Status200OK)
            .WithName("IdentityListSegregationConflicts")
            .WithSummary("Users holding both sides of a segregation-of-duties rule in force, for access review (SRS-002)")
            .WithDescription("One row per user and BLOCK rule in force today, the platform baseline (SOD_CLAIM_PAYMENT, SOD_PAYOUT_BATCH, SOD_PAYEE_ACCOUNT) and the "
                + "tenant's own rules, whose two functions the user's role assignments in effect both give: the rule, its functions, the one refused to the user "
                + "(functionB, the release or verify side: 403 SEGREGATION_OF_DUTIES_BLOCKED, audited), and the roles giving each side. Names come from the "
                + "display-name lookup. Changes nothing. Read it on an existing tenant before enforcing the baseline there (OQ-197).")
            .RequirePermission(IdentityPermissions.AccessReviewRead);

        reviews.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetReview(id), ct)).ToHttp(review =>
                {
                    Concurrency.SetETag(http, review.RowVersion);
                    return Results.Ok(review);
                }))
            .Produces<ReviewView>(StatusCodes.Status200OK)
            .WithName("GetAccessReview")
            .WithSummary("Get an access review with its items")
            .RequirePermission(IdentityPermissions.AccessReviewRead);

        reviews.MapPost("/{id:guid}/items/{itemId:guid}/confirm", (Guid id, Guid itemId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new DecideReviewItem(id, itemId, Confirm: true, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("ConfirmAccess")
            .WithSummary("Confirm a reviewed access")
            .RequirePermission(IdentityPermissions.AccessReviewUpdate);

        reviews.MapPost("/{id:guid}/items/{itemId:guid}/revoke", (Guid id, Guid itemId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new DecideReviewItem(id, itemId, Confirm: false, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("RevokeAccess")
            .WithSummary("Revoke a reviewed access")
            .WithDescription("The role ends when the review completes (IAM-005).")
            .RequirePermission(IdentityPermissions.AccessReviewUpdate);

        reviews.MapPost("/{id:guid}/complete", (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new CompleteReview(id, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("CompleteReview")
            .WithSummary("Complete an access review")
            .WithDescription("Every item must be confirmed or revoked first. Revoked roles end at once (IAM-005).")
            .RequirePermission(IdentityPermissions.AccessReviewUpdate);
    }

    private static void MapStatus(RouteGroupBuilder users, string action, UserStatusAction statusAction, string summary) =>
        users.MapPost($"/{{id:guid}}/{action}", (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new ChangeUserStatus(id, statusAction, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName($"{statusAction}User")
            .WithSummary(summary)
            .RequirePermission(IdentityPermissions.UserUpdate);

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

    /// <summary>A new tenant's first administrator (OQ-067, GAP-019): requested and approved by two platform administrators.</summary>
    private static void MapTenantAdministrators(RouteGroupBuilder requests)
    {
        requests.MapPost("/", async (ProvisionTenantAdministratorRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new ProvisionTenantAdministrators(request.TenantId, request.Administrators ?? [], request.Functions ?? []), ct))
                .ToHttp(id =>
                {
                    Concurrency.SetETag(http, 1);
                    return Results.Created($"/api/v1/identity/tenant-administrators/{id}", new { id });
                }))
            .Produces<CreatedId>(StatusCodes.Status201Created)
            .WithName("ProvisionTenantAdministrator")
            .WithSummary("Request a new tenant's two first administrators")
            .WithDescription("Platform operator only, while the tenant is Onboarding and has no users. Names exactly two administrators (BR-013), so that "
                + "from the start one can approve what the other does (a privileged role, a static data change); else 422 VALIDATION_FAILED on "
                + "administrators. A second platform administrator approves it in Workflow (approval type TENANT_ADMINISTRATOR); a platform administrator "
                + "never approves anything inside the tenant. Then the tenant's TENANT_ADMIN role (granted these functions: at least one, each a staff "
                + "function in force in the catalogue, else 422 VALIDATION_FAILED on functions; never both sides of a platform baseline segregation-of-duties "
                + "rule, such as CLAIMS_DRAFT_INSTRUCTION and CLAIMS_RELEASE_INSTRUCTION, else 422 ROLE_SEGREGATION_OF_DUTIES on functions naming the pair, "
                + "SRS-002), both users and their active assignments are created. "
                + "status is then AwaitingIdentity until both identities are linked (Provisioned), IdentityParked while one waits on Keycloak, or "
                + "IdentityFailed when one needs a fix and a retry (BR-018). The ORGANISATION_AND_ACCESS step completes once both administrators are "
                + "active: identity linked and at least one successful authenticated request each. " + NotAppliedRule + " " + DisplayNameRule)
            .WithEventualEffects("the TENANT_ADMINISTRATOR approval appears in Workflow; after approval the users' identities are created and linked "
                + "(Provisioned), and Tenancy checks the onboarding step.")
            .RequirePlatformPermission(IdentityPermissions.UserCreate)
            .RequireIdempotencyKey();

        requests.MapPost("/additional", async (AdditionalAdministratorRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new RequestAdditionalAdministrator(request.TenantId, request.Administrator), ct))
                .ToHttp(id =>
                {
                    Concurrency.SetETag(http, 1);
                    return Results.Created($"/api/v1/identity/tenant-administrators/{id}", new { id });
                }))
            .Produces<CreatedId>(StatusCodes.Status201Created)
            .WithName("RequestAdditionalAdministrator")
            .WithSummary("Request one more administrator for an existing tenant")
            .WithDescription("Platform operator only (BR-013), for a tenant that is Active or Onboarding and has its TENANT_ADMIN role in force. A second "
                + "platform administrator approves it in Workflow (approval type TENANT_ADMINISTRATOR), never anyone inside the tenant; the user is then "
                + "created with an active TENANT_ADMIN assignment, and the request reads as a first-administrator request does (BR-018). 409 "
                + "DUPLICATE_RECORD when the tenant has the username or another request waits. " + NotAppliedRule + " " + DisplayNameRule)
            .WithEventualEffects("the TENANT_ADMINISTRATOR approval appears in Workflow; after approval the user's identity is created and linked.")
            .RequirePlatformPermission(IdentityPermissions.UserCreate)
            .RequireIdempotencyKey();

        requests.MapPost("/{id:guid}/retry-identity", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RetryAdministratorIdentity(id), ct)).ToHttp(count => Results.Ok(new IdentityRetryView(count))))
            .WithName("RetryAdministratorIdentity")
            .Produces<IdentityRetryView>(StatusCodes.Status200OK)
            .WithSummary("Retry the creation of an approved request's parked or failed identities")
            .WithDescription("BR-018: after the cause is fixed (a username conflict resolved in Keycloak, say), the identities that are IdentityParked or "
                + "IdentityFailed are tried again; the request reads AwaitingIdentity until they are linked. No request body. 409 INVALID_STATE_TRANSITION when none "
                + "is parked or failed.")
            .WithEventualEffects("the parking job tries each identity again; once linked the request reads Provisioned.")
            .RequirePlatformPermission(IdentityPermissions.UserCreate);

        requests.MapGet("/", async (Guid? tenantId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListTenantAdministratorRequests(tenantId), ct)).ToHttp(items => Results.Ok(items)))
            .Produces<IReadOnlyList<TenantAdministratorRequestView>>(StatusCodes.Status200OK)
            .WithName("ListTenantAdministratorRequests")
            .WithSummary("List first-administrator requests, optionally for one tenant")
            .WithDescription("Each request as GetTenantAdministratorRequest gives it, with status PendingApproval, AwaitingIdentity, IdentityParked, "
                + "IdentityFailed, Provisioned, Rejected or NotApplied. " + NotAppliedRule)
            .RequirePlatformPermission(IdentityPermissions.UserRead);

        requests.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetTenantAdministratorRequest(id), ct)).ToHttp(request =>
                {
                    Concurrency.SetETag(http, request.RowVersion);
                    return Results.Ok(request);
                }))
            .Produces<TenantAdministratorRequestView>(StatusCodes.Status200OK)
            .WithName("GetTenantAdministratorRequest")
            .WithSummary("Get a first-administrator request and its decision")
            .WithDescription("status is PendingApproval until a second platform administrator decides it in Workflow; then Rejected (every ending "
                + "other than approval, with latestRejection), NotApplied, or AwaitingIdentity, IdentityParked, IdentityFailed and Provisioned as "
                + "its administrators' identities are created (BR-018). " + NotAppliedRule)
            .RequirePlatformPermission(IdentityPermissions.UserRead);
    }
}

/// <param name="Retried">How many parked or failed identity creations were put back to be tried again.</param>
public sealed record IdentityRetryView(int Retried);

/// <param name="Ids">The user IDs to name: 1 to 100.</param>
public sealed record DisplayNamesRequest(IReadOnlyList<Guid>? Ids);
