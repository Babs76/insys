/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing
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
using Insys.Billing.Domain.Billing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.Health.Contracts;

namespace Insys.Billing.Application;

/// <summary>
/// Billing's reactions to Health memberships (process "Health care to provider payment": CreateSchedule for
/// contributions). A membership with a known monthly contribution (scheme members) is billed monthly from its start:
/// the member's part to the payer's account, the employer's share to the scheme sponsor's account on a schedule of its
/// own (source domain HEALTH_ER). A change of members amends both; termination ends both. TODO(spec): the monthly
/// billing frequency code and the contribution of individual members (no scheme) are not specified (OQ-061).
/// </summary>
public sealed class HealthContributionBilling(IBillingRepository billing, IBillingCodes codes, IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<HealthMembershipMigrated>,
    IIntegrationEventHandler<HealthMemberEnrolled>,
    IIntegrationEventHandler<DependantAdded>,
    IIntegrationEventHandler<HealthMemberStatusChanged>,
    IIntegrationEventHandler<MembershipProductAssigned>
{
    public const string SourceDomain = HealthReferences.SourceDomain;
    public const string EmployerSourceDomain = HealthReferences.EmployerSourceDomain;
    public const string Monthly = "MONTHLY";

    /// <summary>OQ-158: the member's and the employer's schedules, as on enrolment, with what fell due by today invoiced in the source system.</summary>
    public async Task Handle(HealthMembershipMigrated migrated, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var enrolled = new HealthMemberEnrolled(migrated.MembershipId, migrated.MemberNumber, migrated.PayerPartyId, null, migrated.PlanCode, migrated.OptionCode, migrated.StartDate, migrated.PayerPartyId, migrated.BillingAccountRef, migrated.CollectionMethod,
            migrated.Currency, migrated.MonthlyContribution, migrated.EmployerContribution, migrated.SponsorPartyId, null, migrated.ProductCode);
        if (migrated.MonthlyContribution > 0 && await billing.AccountForPolicy(SourceDomain, migrated.MembershipId, cancellationToken) is null)
        {
            var account = await Open(migrated.BillingAccountRef, migrated.PayerPartyId, enrolled, cancellationToken);
            await Schedule(account, SourceDomain, enrolled, migrated.MonthlyContribution, cancellationToken, takenOver: true);
        }

        if (migrated is { EmployerContribution: > 0, SponsorPartyId: { } sponsor } && await billing.AccountForPolicy(EmployerSourceDomain, migrated.MembershipId, cancellationToken) is null)
        {
            var account = await billing.OpenAccountOf(sponsor, migrated.Currency, cancellationToken) ?? await Open(Guid.CreateVersion7(), sponsor, enrolled, cancellationToken);
            await Schedule(account, EmployerSourceDomain, enrolled, migrated.EmployerContribution, cancellationToken, takenOver: true);
        }
    }

    public async Task Handle(HealthMemberEnrolled enrolled, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (enrolled.MonthlyContribution is > 0 && await billing.AccountForPolicy(SourceDomain, enrolled.MembershipId, cancellationToken) is null)
        {
            var account = await billing.Account(enrolled.BillingAccountRef, cancellationToken);
            if (account is null)
            {
                account = await Open(enrolled.BillingAccountRef, enrolled.PayerPartyId, enrolled, cancellationToken);
            }
            else if (account.Currency != enrolled.Currency || account.PayerPartyId != enrolled.PayerPartyId)
            {
                throw new InvalidOperationException($"Billing account {account.AccountNumber} is not the payer's account in {enrolled.Currency} for member {enrolled.MemberNumber}.");
            }

            await Schedule(account, SourceDomain, enrolled, enrolled.MonthlyContribution.Value, cancellationToken);
        }

        if (enrolled is { EmployerContribution: > 0, SponsorPartyId: { } sponsor }
            && await billing.AccountForPolicy(EmployerSourceDomain, enrolled.MembershipId, cancellationToken) is null)
        {
            var account = await billing.OpenAccountOf(sponsor, enrolled.Currency, cancellationToken)
                          ?? await Open(Guid.CreateVersion7(), sponsor, enrolled, cancellationToken);
            await Schedule(account, EmployerSourceDomain, enrolled, enrolled.EmployerContribution.Value, cancellationToken);
        }
    }

    public async Task Handle(DependantAdded added, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        await Amend(SourceDomain, added.MembershipId, added.MemberNumber, added.MonthlyContribution, added.StartDate, cancellationToken);
        await Amend(EmployerSourceDomain, added.MembershipId, added.MemberNumber, added.EmployerContribution, added.StartDate, cancellationToken);
    }

    public async Task Handle(HealthMemberStatusChanged changed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (changed.Status == "Terminated")
        {
            foreach (var domain in new[] { SourceDomain, EmployerSourceDomain })
            {
                if (await billing.AccountForPolicy(domain, changed.MembershipId, cancellationToken) is { } account
                    && account.ScheduleFor(domain, changed.MembershipId) is { } schedule)
                {
                    account.EndSchedule(schedule.Id, changed.EffectiveDate.AddDays(1));
                }
            }

            return;
        }

        await Amend(SourceDomain, changed.MembershipId, changed.MemberNumber, changed.MonthlyContribution, changed.EffectiveDate, cancellationToken);
        await Amend(EmployerSourceDomain, changed.MembershipId, changed.MemberNumber, changed.EmployerContribution, changed.EffectiveDate, cancellationToken);
    }

    private async Task<BillingAccount> Open(Guid id, Guid payerPartyId, HealthMemberEnrolled enrolled, CancellationToken cancellationToken)
    {
        if (!await codes.CollectionMethodExists(enrolled.CollectionMethod, businessDate.Today, cancellationToken))
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.CollectionMethodNotInForce, enrolled.CollectionMethod);
        }

        var account = BillingAccount.OpenAccount(id, payerPartyId, enrolled.Currency, enrolled.CollectionMethod, null, clock.UtcNow);
        billing.Add(account);
        return account;
    }

    private async Task Schedule(BillingAccount account, string sourceDomain, HealthMemberEnrolled enrolled, decimal amount, CancellationToken cancellationToken, bool takenOver = false)
    {
        var schedule = account.CreateSchedule(sourceDomain, enrolled.MembershipId, $"{enrolled.PlanCode}/{enrolled.OptionCode}", await Frequency(enrolled.MemberNumber, cancellationToken),
            enrolled.StartDate, null, amount);
        if (schedule.IsFailure)
        {
            throw new InvalidOperationException($"Member {enrolled.MemberNumber} cannot be scheduled: {schedule.Error.Message}");
        }

        schedule.Value.ScopeTo(enrolled.ProductCode, enrolled.OrgNodeCode); // F103; the plan's product (addenda/health-plan-products.md)
        if (takenOver)
        {
            schedule.Value.TakenOverOn(businessDate.Today);
            return;
        }

        await DueInvoices.Issue(account, businessDate.Today, billing, codes, clock, businessDate, cancellationToken, firstBilling: true);
    }

    private async Task Amend(string sourceDomain, Guid membershipId, string memberNumber, decimal? contribution, DateOnly from, CancellationToken cancellationToken)
    {
        if (contribution is not > 0 || await billing.AccountForPolicy(sourceDomain, membershipId, cancellationToken) is not { } account
            || account.ScheduleFor(sourceDomain, membershipId) is not { } schedule)
        {
            return;
        }

        var amended = account.AmendSchedule(schedule.Id, await Frequency(memberNumber, cancellationToken), contribution.Value, from);
        if (amended.IsFailure)
        {
            throw new InvalidOperationException($"Member {memberNumber}'s contribution cannot be amended: {amended.Error.Message}");
        }
    }

    private async Task<BillingFrequency> Frequency(string memberNumber, CancellationToken cancellationToken) =>
        await codes.Frequency(Monthly, businessDate.Today, cancellationToken)
        ?? throw new PrerequisiteMissingException(PrerequisiteCodes.BillingFrequencyNotInForce, Monthly);

    /// <summary>
    /// The membership is now on a product: its schedules (member's and employer's) carry it, and so do the invoices raised
    /// from them from now on (F103). Invoices already raised keep what they had.
    /// </summary>
    public async Task Handle(MembershipProductAssigned assigned, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        foreach (var domain in new[] { SourceDomain, EmployerSourceDomain })
        {
            if (await billing.AccountForPolicy(domain, assigned.MembershipId, cancellationToken) is { } account)
            {
                foreach (var schedule in account.Schedules.Where(s => s.SourceDomain == domain && s.PolicyRef == assigned.MembershipId))
                {
                    schedule.UseProduct(assigned.ProductCode);
                }
            }
        }
    }
}
