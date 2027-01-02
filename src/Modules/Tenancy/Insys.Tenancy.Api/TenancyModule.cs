/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Tenancy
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
using Insys.BuildingBlocks.Application.Messaging;
using Insys.Tenancy.Api.StaticData;
using Insys.Tenancy.Application.Tenants;
using Insys.Tenancy.Contracts;
using Insys.Tenancy.Domain.Tenants;
using Insys.Tenancy.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Tenancy.Api;

/// <param name="Sample">A sample tenant, whose notifications and payments go only to stubs. It can't be changed later, by anyone.</param>
public sealed record RegisterTenantRequest(string TenantCode, string LegalName, IsolationProfile IsolationProfile, string TimeZone, bool Sample = false);

public sealed record TenantStatusRequest(string Reason);

/// <param name="Attestations">Waivers for this step's checks that allow one (TREATIES, WEBHOOKS_OR_NONE), with the reason.</param>
/// <param name="Outcome">PASSED or FAILED.</param>
public sealed record SmokeRunRequest(string RunReference, DateOnly RunDate, [property: BuildingBlocks.Domain.OneOf("PASSED", "FAILED")] string Outcome, string RanBy);

public sealed record OnboardingStepRequest(string Step, IReadOnlyList<OnboardingAttestationRequest>? Attestations = null);

public sealed record IsolationProfileRequest(IsolationProfile IsolationProfile, string ApprovedMigrationRef);

/// <param name="KeyRef">The tenant's signing key in the key service (a Transit key name, a DEW KMS key ID), created there by the platform operator, not exportable.</param>
/// <param name="Certificate">The X.509 certificate the tenant's chosen authority issued for that key: PEM or Base64 DER, the certificate only, never a private key.</param>
public sealed record SigningCredentialRequest(string KeyRef, string Certificate);

public sealed record WithdrawSigningCredentialRequest(string Reason);

/// <summary>
/// The Tenancy module. Tenant administration is for the platform operator tenant only (TEN-007, TEN-008); tenants
/// themselves never see these endpoints.
/// </summary>
public sealed class TenancyModule : IModule
{
    public string Name => "Tenancy";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => TenancyFunctions.All;

    /// <summary>A platform module: open to the operator tenant (ADR-024).</summary>
    public bool HoldsBusinessData => false;

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddTenancyInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        TenancyStaticDataEndpoints.MapStaticData(api);
        api.MapGroup("/tenancy").WithTags(Name).MapGet("/readiness", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetOwnTenantReadiness(), ct)).ToHttp(Results.Ok))
            .Produces<TenantReadinessView>(StatusCodes.Status200OK)
            .WithName("GetOwnTenantReadiness")
            .WithSummary("The signed-in user's own tenant's onboarding readiness: every step's checks and what each still needs")
            .WithDescription("BR-012: for the tenant's staff, while it onboards (their Home shows what is missing), and once active. The same view as the "
                + "platform operator's GetTenantReadiness, for the caller's own tenant only; nothing is completed.")
            .RequirePermission(TenancyPermissions.Read);

        var tenants = api.MapGroup("/tenancy/tenants").WithTags(Name);

        tenants.MapPost("/", async (RegisterTenantRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var tenantId = Guid.CreateVersion7();
                var result = await dispatcher.Send(new RegisterTenant(tenantId, request.TenantCode, request.LegalName, request.IsolationProfile, request.TimeZone, request.Sample), ct);
                return result.ToHttp(id =>
                {
                    Concurrency.SetETag(http, 1);
                    return Results.Created($"/api/v1/tenancy/tenants/{id}", new { id });
                });
            })
            .Produces<CreatedId>(StatusCodes.Status201Created)
            .WithName("RegisterTenant")
            .WithSummary("Register a tenant")
            .WithDescription("Creates the tenant with a new immutable identifier (TEN-001) and starts its onboarding case (TEN-008).")
            .RequirePlatformPermission(TenancyPermissions.Create)
            .RequireIdempotencyKey();

        tenants.MapGet("/", async (string? status, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                var result = await dispatcher.Query(new ListTenants(status, afterId, pageSize), ct);
                return result.ToHttp(items => Results.Ok(new CursorPage<TenantSummary>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<TenantSummary>>(StatusCodes.Status200OK)
            .WithName("ListTenants")
            .WithSummary("List tenants")
            .RequirePlatformPermission(TenancyPermissions.Read);

        tenants.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetTenant(id), ct)).ToHttp(tenant =>
                {
                    Concurrency.SetETag(http, tenant.RowVersion);
                    return Results.Ok(tenant);
                }))
            .Produces<TenantDetail>(StatusCodes.Status200OK)
            .WithName("GetTenant")
            .WithSummary("Get a tenant with its onboarding case and status history")
            .RequirePlatformPermission(TenancyPermissions.Read);

        tenants.MapPost("/{id:guid}/complete-onboarding-step", (Guid id, OnboardingStepRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new CompleteOnboardingStep(id, request.Step, version, request.Attestations), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireIfMatch()
            .WithName("CompleteOnboardingStep")
            .WithSummary("Complete the current onboarding step, once its readiness checks pass")
            .WithDescription("Steps follow the tenant load sequence in order; activation needs them all (TEN-008). The step's checks run in the tenant on its "
                + "business date; if any is not ready the step is refused with ONBOARDING_STEP_NOT_READY, whose errors name each check and what is missing, "
                + "and nothing changes. attestations record a waiver for TREATIES or WEBHOOKS_OR_NONE, or the end-to-end run's reference for SMOKE_RUN.")
            .RequirePlatformPermission(TenancyPermissions.Update);

        tenants.MapPost("/{id:guid}/smoke-run", (Guid id, SmokeRunRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new RecordSmokeRun(id, request.RunReference, request.RunDate, request.Outcome, request.RanBy, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireIfMatch()
            .WithName("RecordSmokeRun")
            .WithSummary("Record the end-to-end run for the END_TO_END_TESTS step: its reference, date, outcome and who ran it")
            .WithDescription("The run is made in a non-production environment with the same configuration (decided 24 October 2026, until configuration "
                + "promotion between environments exists). It stands in for SMOKE_RUN once a second platform operator approves it and its outcome is PASSED.")
            .RequirePlatformPermission(TenancyPermissions.Update);

        tenants.MapPost("/{id:guid}/smoke-run/approve", (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new ApproveSmokeRun(id, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("ApproveSmokeRun")
            .WithSummary("Approve the recorded end-to-end run, as a second platform operator (SRS-002): the one who recorded it cannot")
            .RequirePlatformPermission(TenancyPermissions.Update);

        tenants.MapGet("/{id:guid}/readiness", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetTenantReadiness(id), ct)).ToHttp(Results.Ok))
            .Produces<TenantReadinessView>(StatusCodes.Status200OK)
            .WithName("GetTenantReadiness")
            .WithSummary("Every onboarding step's readiness checks and their results, without completing anything (onboarding readiness)")
            .RequirePlatformPermission(TenancyPermissions.Read);

        MapStatus(tenants, "activate", TenantStatusAction.Activate, "Activate a tenant whose onboarding is complete");
        MapStatus(tenants, "suspend", TenantStatusAction.Suspend, "Suspend a tenant; its users can no longer act");
        MapStatus(tenants, "reactivate", TenantStatusAction.Reactivate, "Reactivate a suspended tenant; refused with PAYMENT_PROVIDER_NOT_ALLOWED while its payment configuration names a provider this environment refuses");
        MapStatus(tenants, "terminate", TenantStatusAction.Terminate, "Terminate a tenant");

        tenants.MapPost("/{id:guid}/change-isolation-profile", (Guid id, IsolationProfileRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new ChangeIsolationProfile(id, request.IsolationProfile, request.ApprovedMigrationRef, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("ChangeIsolationProfile")
            .WithSummary("Change a tenant's isolation profile")
            .WithDescription("Requires the reference of an approved data migration.")
            .RequirePlatformPermission(TenancyPermissions.Update);

        MapSigningCredentials(tenants);
    }

    /// <summary>DOC-005 (A-001 design note (i), row "Signing"): the tenant's signing key reference and certificate, loaded and approved by platform operators.</summary>
    private static void MapSigningCredentials(RouteGroupBuilder tenants)
    {
        tenants.MapGet("/{id:guid}/signing-credentials", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListSigningCredentials(id), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<SigningCredentialView>>(StatusCodes.Status200OK)
            .WithName("ListSigningCredentials")
            .WithSummary("A tenant's signing credentials: each key reference and certificate, its status, and the one in force")
            .WithDescription("DOC-005: signed document types are signed with the credential in force, the latest approved, not withdrawn, whose certificate is valid. "
                + "Only the public certificate's facts are shown; the private key never leaves the key service. The tenant's version, for If-Match, is GetTenant's ETag.")
            .RequirePlatformPermission(TenancyPermissions.Read);

        tenants.MapPost("/{id:guid}/signing-credentials", async (Guid id, SigningCredentialRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var expected = Concurrency.ExpectedVersion(http.Request);
                if (expected.IsFailure)
                {
                    return Problems.For(expected.Error);
                }

                return (await dispatcher.Send(new LoadSigningCredential(id, request.KeyRef, request.Certificate, expected.Value), ct)).ToHttp(loaded =>
                {
                    Concurrency.SetETag(http, loaded.RowVersion);
                    return Results.Created($"/api/v1/tenancy/tenants/{id}/signing-credentials/{loaded.Id}", new { id = loaded.Id });
                });
            })
            .Produces<CreatedId>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireIfMatch()
            .RequireIdempotencyKey()
            .WithName("LoadSigningCredential")
            .WithSummary("Load a tenant's signing certificate for its key in the key service; a second platform operator approves it")
            .WithDescription("DOC-005, BIL-010 (A-001 design note (i)): the certificate is the tenant's own, issued by the authority it chooses for the public key of "
                + "its signing key, which the platform operator created in the key service, not exportable. Refused with SIGNING_CERTIFICATE_INVALID when it "
                + "isn't a certificate, carries a private key, isn't valid now, or its key usage rules out signing; with SIGNING_KEY_MISMATCH when the key service "
                + "has no key at keyRef or the certificate isn't for it. One waits for approval at a time. The ETag is the tenant's new version.")
            .RequirePlatformPermission(TenancyPermissions.Update);

        tenants.MapPost("/{id:guid}/signing-credentials/{credentialId:guid}/approve", (Guid id, Guid credentialId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new ApproveSigningCredential(id, credentialId, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("ApproveSigningCredential")
            .WithSummary("Approve a loaded signing credential, as a second platform operator (SRS-002): the one who loaded it cannot")
            .WithDescription("From its approval it is the credential in force, until a later one is approved or it is withdrawn or expires. Documents parked for want "
                + "of a signing credential (DOCUMENT_SIGNING_NOT_IN_FORCE) are generated at their next retry.")
            .RequirePlatformPermission(TenancyPermissions.Update);

        tenants.MapPost("/{id:guid}/signing-credentials/{credentialId:guid}/withdraw", (Guid id, Guid credentialId, WithdrawSigningCredentialRequest request, IDispatcher dispatcher,
                HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new WithdrawSigningCredential(id, credentialId, request.Reason, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("WithdrawSigningCredential")
            .WithSummary("Withdraw a signing credential, with a reason: signed document types then park until another is in force")
            .RequirePlatformPermission(TenancyPermissions.Update);
    }

    private static void MapStatus(RouteGroupBuilder tenants, string action, TenantStatusAction statusAction, string summary) =>
        tenants.MapPost($"/{{id:guid}}/{action}", (Guid id, TenantStatusRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Versioned(http, version => dispatcher.Send(new ChangeTenantStatus(id, statusAction, request.Reason, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName($"{statusAction}Tenant")
            .WithSummary(summary)
            .WithDescription("A reason is required and the change is kept in the status history (TEN-008).")
            .RequirePlatformPermission(TenancyPermissions.Update);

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
