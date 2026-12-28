/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Health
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
using Insys.Health.Domain;
using Insys.Health.Domain.Care;
using Insys.Health.Domain.Payments;
using Insys.Party.Contracts;

namespace Insys.Health.Application;

public sealed record OpenPaymentRun([property: CodeList("health.cfg_payment_run_calendars", "run_code")] string RunCode, string Currency) : ICommand<PaymentRunView>;

public sealed record CutOffPaymentRun(Guid RunId) : ICommand<PaymentRunView>;

public sealed record CalculatePaymentRun(Guid RunId) : ICommand<PaymentRunView>;

public sealed record ReleasePaymentRun(Guid RunId) : ICommand<PaymentRunView>;

public sealed record GetPaymentRun(Guid RunId) : IQuery<PaymentRunView>;

/// <summary>
/// DE-057: the claims approved for payment that wait for a run, as a run would take them (a member's claim, or a provider's, with an amount to pay),
/// one total per currency: counts and amounts only, no claim, member, provider or medical detail (as Health's reports). AllInYourScope says whether
/// the caller covers them all, which calculating a run needs (F103).
/// </summary>
public sealed record GetClaimsAwaitingRun : IQuery<ClaimsAwaitingRunView>;

/// <param name="OldestApprovedAt">When the longest-waiting of them was approved for payment.</param>
public sealed record AwaitingRunTotal(string Currency, int ClaimCount, decimal Amount, DateTimeOffset? OldestApprovedAt);

public sealed record ClaimsAwaitingRunView(IReadOnlyList<AwaitingRunTotal> Totals, bool AllInYourScope);

/// <summary>
/// DE-008: pay a FAILED remittance of a released run again. <paramref name="PaymentRef"/> is the failed payment's reference, typed by the person;
/// <paramref name="BankAccountId"/>, when given, another verified (ACTIVE) account of the provider in the run's currency.
/// </summary>
public sealed record ReissueRemittance(Guid RunId, Guid RemittanceId, string PaymentRef, string Reason, Guid? BankAccountId) : ICommand<PaymentRunView>;

public sealed record OpenUtilisationCase(Guid MembershipId, [property: CodeList("health.cfg_utilisation_rules", "rule_code")] string RuleCode, Guid? ClaimId) : ICommand<UtilisationCaseView>;

public sealed record ReviewUtilisationCase(Guid CaseId) : ICommand<UtilisationCaseView>;

public sealed record ConcludeUtilisationCase(Guid CaseId, string Outcome) : ICommand<UtilisationCaseView>;

public sealed record GetUtilisationCase(Guid CaseId) : IQuery<UtilisationCaseView>;

public sealed record InvestigateFraudCase(Guid CaseId) : ICommand<FraudCaseView>;

public sealed record ConcludeFraudCase(Guid CaseId, string OutcomeCode) : ICommand<FraudCaseView>;

public sealed record GetFraudCase(Guid CaseId) : IQuery<FraudCaseView>;

public sealed class OpenPaymentRunValidator : AbstractValidator<OpenPaymentRun>
{
    public OpenPaymentRunValidator()
    {
        RuleFor(c => c.RunCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.Currency).Length(3);
    }
}

public sealed class ReissueRemittanceValidator : AbstractValidator<ReissueRemittance>
{
    public ReissueRemittanceValidator()
    {
        RuleFor(c => c.PaymentRef).NotEmpty().MaximumLength(25);
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(500);
    }
}

internal sealed class OpenPaymentRunHandler(IHealthRepository health, IHealthCodes codes, IBusinessDate businessDate, IClock clock, IAuditTrail audit) : ICommandHandler<OpenPaymentRun, PaymentRunView>
{
    public async Task<Result<PaymentRunView>> Handle(OpenPaymentRun command, CancellationToken cancellationToken)
    {
        if (!await codes.RunCalendarExists(command.RunCode, businessDate.Today, cancellationToken))
        {
            return Error.Validation(HealthErrorCodes.CodeNotInForce, $"{command.RunCode} is not a payment run calendar in force.");
        }

        var run = ProviderPaymentRun.OpenRun(Guid.CreateVersion7(), command.RunCode, command.Currency, clock.UtcNow);
        health.Add(run);
        audit.Record(new AuditEntry("HEALTH", "OpenRun", nameof(ProviderPaymentRun), run.Id.ToString()));
        return PaymentRunView.From(run);
    }
}

/// <summary>
/// Commands CutOffRun, CalculateRun and ReleaseRun. Calculation takes the claims approved for payment before the
/// cut-off and not in another run, one remittance per provider into the provider party's verified account (ADR-013),
/// and assigns the claims to the run in the same transaction so no claim is paid twice (ADR-012). Member reimbursement
/// claims are paid in the same run, one remittance per membership (its member number as the payee reference) into the
/// principal member's verified account (Phase 5 review, item 5).
/// </summary>
internal sealed class PaymentRunHandlers(IHealthRepository health, IHealthCodes codes, IBankAccounts bankAccounts, ITenantContext tenant, IExecutionContext execution,
    IBusinessDate businessDate, IClock clock, IAuditTrail audit) :
    ICommandHandler<CutOffPaymentRun, PaymentRunView>,
    ICommandHandler<CalculatePaymentRun, PaymentRunView>,
    ICommandHandler<ReleasePaymentRun, PaymentRunView>,
    ICommandHandler<ReissueRemittance, PaymentRunView>
{
    public Task<Result<PaymentRunView>> Handle(CutOffPaymentRun command, CancellationToken cancellationToken) =>
        Apply(command.RunId, "CutOffRun", run => Task.FromResult(run.CutOffRun(clock.UtcNow)), cancellationToken);

    public Task<Result<PaymentRunView>> Handle(CalculatePaymentRun command, CancellationToken cancellationToken) =>
        Apply(command.RunId, "CalculateRun", async run =>
        {
            var user = Users.Require(execution);
            if (user.IsFailure)
            {
                return user.Error;
            }

            var claims = (await health.ClaimsForRun(run.CutOff, run.Currency, cancellationToken))
                .Where(c => (c.Source == ClaimSources.Member || c.ProviderId is not null) && (c.TotalPaid ?? 0) > 0).ToList();

            // F103: a run pays every claim ready for it, so it is calculated only by a caller covering them all.
            if (!RunVisibility.CoversAll(claims, await health.MembershipScopes(claims.Select(c => c.MembershipId).Distinct().ToList(), cancellationToken), execution.CurrentScope))
            {
                return Error.Forbidden(ErrorCodes.OutOfScope, "Some claims ready for payment are outside your scope, so you cannot calculate the run.");
            }
            var repayments = (await health.RecoveriesToRepay(run.Currency, cancellationToken)).Where(r => r.ProviderId is not null).ToList();
            var remittances = new List<RemittanceRequest>();
            foreach (var group in claims.Where(c => c.Source == ClaimSources.Member).GroupBy(c => c.MembershipId))
            {
                if (await health.Membership(group.Key, cancellationToken) is not { } membership
                    || await bankAccounts.Current(tenant.RequireTenantId(), membership.PrincipalPartyId, run.Currency, cancellationToken) is not { IsPayable: true } account)
                {
                    return Error.Validation(HealthErrorCodes.ProviderNotPayable, $"The principal member of membership {group.Key} has no verified bank account in {run.Currency}.");
                }

                remittances.Add(new RemittanceRequest(membership.MemberNumber, membership.PrincipalPartyId, account.Id, group.Sum(c => c.TotalPaid!.Value), group.Count()));
            }

            foreach (var group in claims.Where(c => c.Source != ClaimSources.Member).GroupBy(c => c.ProviderId!))
            {
                if (await codes.Provider(group.Key, businessDate.Today, cancellationToken) is not { PartyId: { } partyId }
                    || await bankAccounts.Current(tenant.RequireTenantId(), partyId, run.Currency, cancellationToken) is not { IsPayable: true } account)
                {
                    return Error.Validation(HealthErrorCodes.ProviderNotPayable, $"Provider {group.Key} has no party with a verified bank account in {run.Currency}.");
                }

                remittances.Add(await Net(run, group.Key, partyId, account.Id, group.Sum(c => c.TotalPaid!.Value), group.Count(), repayments, cancellationToken));
            }

            // Gap 2: a provider with only an offset to repay still gets its remittance (§4.7).
            foreach (var provider in repayments.Select(r => r.ProviderId!).Distinct().Where(p => remittances.All(r => r.ProviderId != p)).ToList())
            {
                if (await codes.Provider(provider, businessDate.Today, cancellationToken) is not { PartyId: { } partyId }
                    || await bankAccounts.Current(tenant.RequireTenantId(), partyId, run.Currency, cancellationToken) is not { IsPayable: true } account)
                {
                    return Error.Validation(HealthErrorCodes.ProviderNotPayable, $"Provider {provider} has no party with a verified bank account in {run.Currency}.");
                }

                remittances.Add(await Net(run, provider, partyId, account.Id, 0, 0, repayments, cancellationToken));
            }

            var calculated = run.CalculateRun(remittances, user.Value, clock.UtcNow);
            if (calculated.IsFailure)
            {
                return calculated;
            }

            foreach (var claim in claims)
            {
                var assigned = claim.AssignToRun(run.Id);
                if (assigned.IsFailure)
                {
                    return assigned;
                }
            }

            return Result.Success();
        }, cancellationToken);

    /// <summary>
    /// A provider's remittance: its open recoveries deducted oldest first, never below nil, and any offset to repay added (gap 2, OQ-139).
    /// The deductions are reserved with the run: its release takes them; its approval ending releases them.
    /// </summary>
    private async Task<RemittanceRequest> Net(ProviderPaymentRun run, string providerId, Guid partyId, Guid accountId, decimal gross, int claims, IReadOnlyList<ProviderRecovery> repayments, CancellationToken cancellationToken)
    {
        var id = Guid.CreateVersion7();
        var repaid = repayments.Where(r => r.ProviderId == providerId).Sum(r => r.ClaimRepayment(run.Id));
        var available = gross + repaid;
        var offset = 0m;
        foreach (var recovery in await health.OffsettableRecoveries(providerId, run.Currency, cancellationToken))
        {
            var taken = recovery.ReserveOffset(run.Id, id, available - offset);
            offset += taken;
            if (available == offset)
            {
                break;
            }
        }

        return new RemittanceRequest(providerId, partyId, accountId, available - offset, claims, gross, offset, repaid, id);
    }

    /// <summary>Releasing needs a remittance advice format in force, whose template Documents generates each advice from.</summary>
    public Task<Result<PaymentRunView>> Handle(ReleasePaymentRun command, CancellationToken cancellationToken) =>
        Apply(command.RunId, "ReleaseRun", async run => await codes.RemittanceTemplate(businessDate.Today, cancellationToken) is { } template
            ? run.ReleaseRun(businessDate.Today, template, clock.UtcNow)
            : Error.Validation(HealthErrorCodes.CodeNotInForce, "No remittance advice format is in force."), cancellationToken);

    /// <summary>
    /// DE-008: a failed remittance is asked to be paid again, for a second person's approval (PAYOUT_RETRY). A named account must be the provider's own,
    /// verified and ACTIVE, in the run's currency (ADR-013); otherwise the remittance's account (or its last reissue's) is paid again.
    /// </summary>
    public Task<Result<PaymentRunView>> Handle(ReissueRemittance command, CancellationToken cancellationToken) =>
        Apply(command.RunId, "ReissueRemittance", async run =>
        {
            var user = Users.Require(execution);
            if (user.IsFailure)
            {
                return user.Error;
            }

            if (run.Remittances.SingleOrDefault(r => r.Id == command.RemittanceId) is not { } remittance)
            {
                return Error.NotFound(ErrorCodes.NotFound, "The remittance is not in this run.");
            }

            if (command.BankAccountId is { } accountId
                && (await bankAccounts.Get(tenant.RequireTenantId(), accountId, cancellationToken) is not { IsPayable: true } account || account.PartyId != remittance.ProviderPartyId
                    || !string.Equals(account.Currency, run.Currency, StringComparison.Ordinal)))
            {
                return Error.Validation(HealthErrorCodes.ProviderNotPayable, $"The account named is not a verified, active account of the payee in {run.Currency}.");
            }

            return run.RequestRemittanceReissue(command.RemittanceId, command.PaymentRef, command.Reason, command.BankAccountId, user.Value, clock.UtcNow);
        }, cancellationToken, new Dictionary<string, string?> { ["remittance"] = command.RemittanceId.ToString(), ["bankAccountChanged"] = (command.BankAccountId is not null).ToString() });

    private async Task<Result<PaymentRunView>> Apply(Guid id, string operation, Func<ProviderPaymentRun, Task<Result>> change, CancellationToken cancellationToken,
        Dictionary<string, string?>? details = null)
    {
        if (await health.Run(id, cancellationToken) is not { } run)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payment run was not found.");
        }

        // F103: acting on a run acts on all of it, so the caller covers every claim it pays (one with none in scope is not found).
        var claims = await health.ClaimsInRun(run.Id, cancellationToken);
        var memberships = await health.MembershipScopes(claims.Select(c => c.MembershipId).Distinct().ToList(), cancellationToken);
        if (!RunVisibility.CoversAll(claims, memberships, execution.CurrentScope))
        {
            return RunVisibility.Of(run.Remittances, claims, memberships, execution.CurrentScope).Visible.Count == 0
                ? Error.NotFound(ErrorCodes.NotFound, "The payment run was not found.")
                : Error.Forbidden(ErrorCodes.OutOfScope, "The run also pays claims outside your scope.");
        }

        audit.Record(new AuditEntry("HEALTH", operation, nameof(ProviderPaymentRun), run.Id.ToString(), details));
        var result = await change(run);
        return result.IsFailure ? result.Error : PaymentRunView.From(run);
    }
}

internal sealed class GetClaimsAwaitingRunHandler(IHealthRepository health, IExecutionContext execution) : IQueryHandler<GetClaimsAwaitingRun, ClaimsAwaitingRunView>
{
    public async Task<Result<ClaimsAwaitingRunView>> Handle(GetClaimsAwaitingRun query, CancellationToken cancellationToken)
    {
        // The claims a run's calculation would pay (CalculatePaymentRun's filter), whatever the cut-off.
        var claims = (await health.ClaimsAwaitingRun(cancellationToken))
            .Where(c => (c.Source == ClaimSources.Member || c.ProviderId is not null) && (c.TotalPaid ?? 0) > 0).ToList();
        var all = execution.CurrentScope.IsUnrestricted
            || RunVisibility.CoversAll(claims, await health.MembershipScopes(claims.Select(c => c.MembershipId).Distinct().ToList(), cancellationToken), execution.CurrentScope);
        var totals = claims.GroupBy(c => c.Currency, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new AwaitingRunTotal(g.Key, g.Count(), g.Sum(c => c.TotalPaid!.Value), g.Min(c => c.ApprovedAt))).ToList();
        return new ClaimsAwaitingRunView(totals, all);
    }
}

/// <summary>A run, with only its remittances in the caller's scope; one with none in scope is not found (F103).</summary>
internal sealed class GetPaymentRunHandler(IHealthRepository health, IExecutionContext execution, Workflow.Contracts.IApprovalHistory approvals)
    : IQueryHandler<GetPaymentRun, PaymentRunView>
{
    public async Task<Result<PaymentRunView>> Handle(GetPaymentRun query, CancellationToken cancellationToken)
    {
        if (await health.Run(query.RunId, cancellationToken) is not { } run)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payment run was not found.");
        }

        if (execution.CurrentScope.IsUnrestricted)
        {
            return PaymentRunView.From(run) with { LatestRejection = await Latest(run, cancellationToken) };
        }

        var claims = await health.ClaimsInRun(run.Id, cancellationToken);
        var (visible, partly) = RunVisibility.Of(run.Remittances, claims,
            await health.MembershipScopes(claims.Select(c => c.MembershipId).Distinct().ToList(), cancellationToken), execution.CurrentScope);
        return visible.Count == 0 && run.Remittances.Count > 0
            ? Error.NotFound(ErrorCodes.NotFound, "The payment run was not found.")
            : PaymentRunView.Of(run, visible, partly) with { LatestRejection = await Latest(run, cancellationToken) };
    }

    private Task<Workflow.Contracts.LatestRejection?> Latest(ProviderPaymentRun run, CancellationToken cancellationToken) =>
        approvals.Latest(Contracts.HealthApprovals.RunBusinessRefType, run.Id, cancellationToken);
}

internal sealed class CaseHandlers(IHealthRepository health, IExecutionContext execution, IClock clock, IAuditTrail audit) :
    ICommandHandler<OpenUtilisationCase, UtilisationCaseView>,
    ICommandHandler<ReviewUtilisationCase, UtilisationCaseView>,
    ICommandHandler<ConcludeUtilisationCase, UtilisationCaseView>,
    IQueryHandler<GetUtilisationCase, UtilisationCaseView>,
    ICommandHandler<InvestigateFraudCase, FraudCaseView>,
    ICommandHandler<ConcludeFraudCase, FraudCaseView>,
    IQueryHandler<GetFraudCase, FraudCaseView>
{
    public async Task<Result<UtilisationCaseView>> Handle(OpenUtilisationCase command, CancellationToken cancellationToken)
    {
        if (await health.Membership(command.MembershipId, cancellationToken) is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The membership was not found.");
        }

        var opened = UtilisationCase.OpenCase(Guid.CreateVersion7(), command.MembershipId, command.RuleCode, command.ClaimId, clock.UtcNow);
        health.Add(opened);
        audit.Record(new AuditEntry("HEALTH", "OpenUtilisationCase", nameof(UtilisationCase), opened.Id.ToString()));
        return UtilisationCaseView.From(opened);
    }

    public Task<Result<UtilisationCaseView>> Handle(ReviewUtilisationCase command, CancellationToken cancellationToken) =>
        Utilisation(command.CaseId, (c, user) => c.ReviewCase(user), cancellationToken);

    public Task<Result<UtilisationCaseView>> Handle(ConcludeUtilisationCase command, CancellationToken cancellationToken) =>
        Utilisation(command.CaseId, (c, user) => c.ConcludeCase(command.Outcome, user, clock.UtcNow), cancellationToken);

    public async Task<Result<UtilisationCaseView>> Handle(GetUtilisationCase query, CancellationToken cancellationToken) =>
        await health.UtilisationCase(query.CaseId, cancellationToken) is { } found ? UtilisationCaseView.From(found) : Error.NotFound(ErrorCodes.NotFound, "The case was not found.");

    public Task<Result<FraudCaseView>> Handle(InvestigateFraudCase command, CancellationToken cancellationToken) =>
        Fraud(command.CaseId, (c, user) => c.Investigate(user), cancellationToken);

    public Task<Result<FraudCaseView>> Handle(ConcludeFraudCase command, CancellationToken cancellationToken) =>
        Fraud(command.CaseId, (c, user) => c.ConcludeCase(command.OutcomeCode, user, clock.UtcNow), cancellationToken);

    public async Task<Result<FraudCaseView>> Handle(GetFraudCase query, CancellationToken cancellationToken) =>
        await health.FraudCase(query.CaseId, cancellationToken) is { } found ? FraudCaseView.From(found) : Error.NotFound(ErrorCodes.NotFound, "The case was not found.");

    private async Task<Result<UtilisationCaseView>> Utilisation(Guid id, Func<UtilisationCase, Guid, Result> change, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await health.UtilisationCase(id, cancellationToken) is not { } found)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The case was not found.");
        }

        var result = change(found, user.Value);
        return result.IsFailure ? result.Error : UtilisationCaseView.From(found);
    }

    private async Task<Result<FraudCaseView>> Fraud(Guid id, Func<HealthFraudCase, Guid, Result> change, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await health.FraudCase(id, cancellationToken) is not { } found)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The case was not found.");
        }

        audit.Record(new AuditEntry("HEALTH", "FraudCase", nameof(HealthFraudCase), found.Id.ToString()));
        var result = change(found, user.Value);
        return result.IsFailure ? result.Error : FraudCaseView.From(found);
    }
}
