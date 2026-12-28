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
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.Tenancy.Domain.Tenants;

namespace Insys.Tenancy.Application.Tenants;

public interface ITenantRepository
{
    Task<Tenant?> Get(Guid tenantId, CancellationToken cancellationToken);

    Task<bool> CodeExists(string tenantCode, CancellationToken cancellationToken);

    void Add(Tenant tenant);
}

/// <param name="Sample">BR-135: a tenant for sample data only, fixed for its life; it reaches no real channel or money.</param>
public sealed record TenantSummary(Guid Id, string TenantCode, string LegalName, string IsolationProfile, TenantStatus Status, long RowVersion, string? TimeZone = null, bool Sample = false);

public sealed record StatusChangeView(TenantStatus FromStatus, TenantStatus ToStatus, string Reason, Guid ChangedBy, DateTimeOffset ChangedAt);

public sealed record TenantDetail(
    Guid Id, string TenantCode, string LegalName, string IsolationProfile, TenantStatus Status, string? OnboardingStep, [property: OneOf("IN_PROGRESS", "COMPLETED")] string? OnboardingStatus,
    IReadOnlyList<string> OnboardingSteps, IReadOnlyList<StatusChangeView> StatusHistory, long RowVersion, string? TimeZone = null, bool Sample = false);

public interface ITenantQueries
{
    Task<IReadOnlyList<TenantSummary>> List(string? status, Guid? afterId, int limit, CancellationToken cancellationToken);

    Task<TenantDetail?> Get(Guid tenantId, CancellationToken cancellationToken);
}

// Platform operator commands. Each runs as the target tenant (ITargetTenantRequest), so the onboarding case, status
// history, outbox and audit rows belong to that tenant (TEN-007).

/// <param name="TimeZone">An IANA time zone such as Africa/Johannesburg: the tenant's business dates follow it (ADR-025).</param>
public sealed record RegisterTenant(Guid TenantId, string TenantCode, string LegalName, IsolationProfile IsolationProfile, string TimeZone, bool Sample = false) : ICommand<Guid>, ITargetTenantRequest
{
    public Guid TargetTenantId => TenantId;
}

/// <param name="Attestations">Waivers or evidence for the step's checks that allow them (onboarding readiness §2), recorded before the checks run.</param>
public sealed record CompleteOnboardingStep(Guid TenantId, string Step, long ExpectedVersion, IReadOnlyList<OnboardingAttestationRequest>? Attestations = null)
    : ICommand<long>, ITargetTenantRequest, IVersionedCommand
{
    public Guid TargetTenantId => TenantId;
}

public enum TenantStatusAction
{
    Activate,
    Suspend,
    Reactivate,
    Terminate,
}

/// <summary>Commands ActivateTenant, SuspendTenant, ReactivateTenant and TerminateTenant.</summary>
public sealed record ChangeTenantStatus(Guid TenantId, TenantStatusAction Action, string Reason, long ExpectedVersion)
    : ICommand<long>, ITargetTenantRequest, IVersionedCommand
{
    public Guid TargetTenantId => TenantId;
}

public sealed record ChangeIsolationProfile(Guid TenantId, IsolationProfile IsolationProfile, string ApprovedMigrationRef, long ExpectedVersion)
    : ICommand<long>, ITargetTenantRequest, IVersionedCommand
{
    public Guid TargetTenantId => TenantId;
}

public sealed record ListTenants(string? Status, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<TenantSummary>>;

public sealed record GetTenant(Guid TenantId) : IQuery<TenantDetail>, ITargetTenantRequest
{
    public Guid TargetTenantId => TenantId;
}

public sealed class RegisterTenantValidator : AbstractValidator<RegisterTenant>
{
    public RegisterTenantValidator()
    {
        RuleFor(c => c.TenantId).NotEmpty();
        RuleFor(c => c.TenantCode).NotEmpty().MaximumLength(10).Matches("^[A-Z0-9_]+$").WithMessage("tenantCode is upper-case letters, digits and underscores.");
        RuleFor(c => c.LegalName).NotEmpty().MaximumLength(150);
        RuleFor(c => c.IsolationProfile).IsInEnum();
        RuleFor(c => c.TimeZone).NotEmpty().MaximumLength(50).Must(IanaTimeZone.IsValid)
            .WithMessage("timeZone is an IANA time zone, such as Africa/Johannesburg (ADR-025).");
    }
}

/// <summary>An IANA time zone name that this platform can convert to (ADR-025).</summary>
public static class IanaTimeZone
{
    public static bool IsValid(string? id) =>
        !string.IsNullOrWhiteSpace(id) && (id == "UTC" || id.Contains('/', StringComparison.Ordinal))
        && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && zone.HasIanaId;
}

public sealed class ChangeTenantStatusValidator : AbstractValidator<ChangeTenantStatus>
{
    public ChangeTenantStatusValidator()
    {
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(2000);
        RuleFor(c => c.Action).IsInEnum();
    }
}

public sealed class CompleteOnboardingStepValidator : AbstractValidator<CompleteOnboardingStep>
{
    public CompleteOnboardingStepValidator()
    {
        RuleFor(c => c.Step).NotEmpty().Must(s => OnboardingSteps.All.Contains(s)).WithMessage($"step must be one of: {string.Join(", ", OnboardingSteps.All)}.");
        RuleForEach(c => c.Attestations).ChildRules(a =>
        {
            a.RuleFor(x => x.Check).NotEmpty().MaximumLength(30);
            a.RuleFor(x => x.Note).NotEmpty().MaximumLength(500);
        });
    }
}

internal static class Operator
{
    /// <summary>The acting operator: an identified user of the platform operator tenant (TEN-007).</summary>
    public static Result<Guid> Require(IExecutionContext execution) =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "Tenant administration is done by identified platform operators.");

    public static async Task<Result<Tenant>> Load(ITenantRepository tenants, Guid tenantId, long expectedVersion, CancellationToken cancellationToken)
    {
        var tenant = await tenants.Get(tenantId, cancellationToken);
        if (tenant is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The tenant was not found.");
        }

        return tenant.RowVersion == expectedVersion
            ? tenant
            : Error.PreconditionFailed(ErrorCodes.PreconditionFailed, "The tenant has changed since it was read.");
    }
}

internal sealed class RegisterTenantHandler(ITenantRepository tenants, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<RegisterTenant, Guid>
{
    public async Task<Result<Guid>> Handle(RegisterTenant command, CancellationToken cancellationToken)
    {
        var operatorId = Operator.Require(execution);
        if (operatorId.IsFailure)
        {
            return operatorId.Error;
        }

        if (await tenants.CodeExists(command.TenantCode, cancellationToken))
        {
            return Error.Conflict(TenancyErrorCodes.TenantCodeTaken, "Another tenant already uses this tenant code.");
        }

        var tenant = Tenant.RegisterTenant(command.TenantId, command.TenantCode, command.LegalName, command.IsolationProfile, command.TimeZone, clock.UtcNow, command.Sample);
        if (tenant.IsFailure)
        {
            return tenant.Error;
        }

        tenants.Add(tenant.Value);
        audit.Record(new AuditEntry("TENANT", "RegisterTenant", nameof(Tenant), tenant.Value.Id.ToString(),
            new Dictionary<string, string?>
            {
                ["tenantCode"] = command.TenantCode, ["isolationProfile"] = command.IsolationProfile.ToString(), ["timeZone"] = command.TimeZone,
            }));
        return tenant.Value.Id;
    }
}

internal sealed class CompleteOnboardingStepHandler(ITenantRepository tenants, OnboardingReadiness readiness, IExecutionContext execution, IClock clock,
    IAuditTrail audit) : ICommandHandler<CompleteOnboardingStep, long>
{
    public async Task<Result<long>> Handle(CompleteOnboardingStep command, CancellationToken cancellationToken)
    {
        var operatorId = Operator.Require(execution);
        if (operatorId.IsFailure)
        {
            return operatorId.Error;
        }

        var tenant = await Operator.Load(tenants, command.TenantId, command.ExpectedVersion, cancellationToken);
        if (tenant.IsFailure)
        {
            return tenant.Error;
        }

        foreach (var attestation in command.Attestations ?? [])
        {
            var attested = tenant.Value.AttestOnboarding(attestation.Check, attestation.Note, operatorId.Value, clock.UtcNow);
            if (attested.IsFailure)
            {
                return attested.Error;
            }

            audit.Record(new AuditEntry("TENANT", "AttestOnboardingCheck", nameof(Tenant), command.TenantId.ToString(),
                new Dictionary<string, string?> { ["check"] = attestation.Check }));
        }

        // Onboarding readiness: the current step's checks must all be ready (a step out of order is refused by the domain).
        if (tenant.Value.Onboarding is { IsCompleted: false } onboarding && onboarding.CurrentStep == command.Step
            && OnboardingReadiness.NotReady(await readiness.For(tenant.Value, cancellationToken, command.Step), command.Step) is { } notReady)
        {
            return notReady;
        }

        audit.Record(new AuditEntry("TENANT", "CompleteOnboardingStep", nameof(Tenant), command.TenantId.ToString(),
            new Dictionary<string, string?> { ["step"] = command.Step }));
        var result = tenant.Value.CompleteOnboardingStep(command.Step, clock.UtcNow);
        return result.IsFailure ? result.Error : tenant.Value.RowVersion;
    }
}

internal sealed class ChangeTenantStatusHandler(ITenantRepository tenants, IExecutionContext execution, IClock clock, IAuditTrail audit, Payments.Contracts.ITenantPaymentProviders providers,
    StaticData.Contracts.ISetupChangeSetState setups, OnboardingReadiness readiness)
    : ICommandHandler<ChangeTenantStatus, long>
{
    public async Task<Result<long>> Handle(ChangeTenantStatus command, CancellationToken cancellationToken)
    {
        var operatorId = Operator.Require(execution);
        if (operatorId.IsFailure)
        {
            return operatorId.Error;
        }

        var tenant = await Operator.Load(tenants, command.TenantId, command.ExpectedVersion, cancellationToken);
        if (tenant.IsFailure)
        {
            return tenant.Error;
        }

        // The start-up check reads active tenants only, so a tenant naming a refused provider can't become active, for the first time or again.
        if (((command.Action == TenantStatusAction.Reactivate && tenant.Value.Status == TenantStatus.Suspended)
                || (command.Action == TenantStatusAction.Activate && tenant.Value.Status == TenantStatus.Onboarding))
            && await providers.NamesARefusedProvider(command.TenantId, cancellationToken))
        {
            return Error.Validation(Payments.Contracts.ITenantPaymentProviders.ProviderNotAllowed,
                "The tenant's provider register or callback endpoints name a provider that is not allowed in this environment.");
        }

        if (command.Action == TenantStatusAction.Activate && tenant.Value.Status == TenantStatus.Onboarding
            && await SetupGuard(tenant.Value, cancellationToken) is { } refused)
        {
            return refused;
        }

        var now = clock.UtcNow;
        var operation = $"{command.Action}Tenant";
        audit.Record(new AuditEntry("TENANT", operation, nameof(Tenant), command.TenantId.ToString(),
            new Dictionary<string, string?> { ["from"] = tenant.Value.Status.ToString() }));
        var result = command.Action switch
        {
            TenantStatusAction.Activate => tenant.Value.ActivateTenant(operatorId.Value, command.Reason, now),
            TenantStatusAction.Suspend => tenant.Value.SuspendTenant(operatorId.Value, command.Reason, now),
            TenantStatusAction.Reactivate => tenant.Value.ReactivateTenant(operatorId.Value, command.Reason, now),
            _ => tenant.Value.TerminateTenant(operatorId.Value, command.Reason, now),
        };
        return result.IsFailure ? result.Error : tenant.Value.RowVersion;
    }

    /// <summary>
    /// The activation guard for a tenant set up by a SETUP change set (AIA-085, AIA-086, option C). It can't go live while a set waits for its approval or is
    /// partly applied; and once one is applied, every onboarding step's readiness is run again, as steps completed before the set was applied were checked
    /// without it. Steps completed after it pass again unless something changed since.
    /// </summary>
    private async Task<Error?> SetupGuard(Tenant tenant, CancellationToken cancellationToken)
    {
        var state = await setups.For(tenant.Id, cancellationToken);
        if (state.Open > 0)
        {
            return Error.Conflict(TenancyErrorCodes.OnboardingIncomplete,
                "A SETUP change set is waiting for its approval or partly applied; the tenant goes live only once it is applied in full (AIA-086).");
        }

        // OQ-180: a set abandoned part-applied leaves some of the setup in force; activation waits for a new set to complete.
        if (state.AbandonedSinceApplied > 0)
        {
            return Error.Conflict(TenancyErrorCodes.OnboardingIncomplete,
                "A SETUP change set was abandoned before it finished; the tenant goes live only once a new set is applied in full (OQ-180).");
        }

        if (state.Applied == 0)
        {
            return null;
        }

        var view = await readiness.For(tenant, cancellationToken);
        var failing = view.Steps.SelectMany(s => s.Checks.Where(c => !c.Ready && !c.Advisory).Select(c => (s.Step, Check: c))).ToList();
        return failing.Count == 0
            ? null
            : Error.Validation(TenancyErrorCodes.OnboardingStepNotReady,
                $"The tenant was set up by a SETUP change set, so every onboarding step's readiness runs again before go-live (AIA-085); not ready: {string.Join(", ", failing.Select(f => $"{f.Step} {f.Check.Code}"))}.",
                failing.ToDictionary(f => $"{f.Step}.{f.Check.Code}", f => f.Check.Missing.ToArray()));
    }
}

internal sealed class ChangeIsolationProfileHandler(ITenantRepository tenants, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<ChangeIsolationProfile, long>
{
    public async Task<Result<long>> Handle(ChangeIsolationProfile command, CancellationToken cancellationToken)
    {
        var operatorId = Operator.Require(execution);
        if (operatorId.IsFailure)
        {
            return operatorId.Error;
        }

        var tenant = await Operator.Load(tenants, command.TenantId, command.ExpectedVersion, cancellationToken);
        if (tenant.IsFailure)
        {
            return tenant.Error;
        }

        audit.Record(new AuditEntry("TENANT", "ChangeIsolationProfile", nameof(Tenant), command.TenantId.ToString(),
            new Dictionary<string, string?> { ["to"] = command.IsolationProfile.ToString(), ["migration"] = command.ApprovedMigrationRef }));
        var result = tenant.Value.ChangeIsolationProfile(command.IsolationProfile, command.ApprovedMigrationRef, operatorId.Value, clock.UtcNow);
        return result.IsFailure ? result.Error : tenant.Value.RowVersion;
    }
}

internal sealed class ListTenantsHandler(ITenantQueries queries) : IQueryHandler<ListTenants, IReadOnlyList<TenantSummary>>
{
    public async Task<Result<IReadOnlyList<TenantSummary>>> Handle(ListTenants query, CancellationToken cancellationToken) =>
        Result.Success(await queries.List(query.Status, query.AfterId, query.Limit, cancellationToken));
}

internal sealed class GetTenantHandler(ITenantQueries queries) : IQueryHandler<GetTenant, TenantDetail>
{
    public async Task<Result<TenantDetail>> Handle(GetTenant query, CancellationToken cancellationToken) =>
        await queries.Get(query.TenantId, cancellationToken) is { } tenant ? tenant : Error.NotFound(ErrorCodes.NotFound, "The tenant was not found.");
}
