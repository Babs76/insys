/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing.Tests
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

namespace Insys.Billing.Tests;

/// <summary>
/// Co-insurance slice 2 (GEN-010, decision A-1; Ade, 2 January 2027; OQ-228, OQ-242): when the tenant leads it bills 100% and owes each follower its
/// share of the premium, less its share of commission and less the lead fee. Each figure is rounded to the cent, half away from zero, per follower.
/// </summary>
public sealed class CoInsurerPayableTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 2);
    private static readonly Guid Follower = Guid.CreateVersion7();
    private static readonly InvoiceRef Invoice = new(Guid.CreateVersion7(), "GENERAL", Guid.CreateVersion7(), "ZAR", "CI-GMOT", "HQ");

    private static CoInsurerPayable Premium(decimal share, decimal leadFee, decimal net = 254.17m) =>
        CoInsurerPayable.ForPremium(Guid.CreateVersion7(), CoInsurerPayableEntryType.Premium, Follower, Invoice, Invoice.InvoiceId, share, leadFee, net, Today, Now).Value;

    [Fact]
    public void AFollowersPayable_IsItsShareOfPremium_LessItsShareOfCommission_LessTheLeadFee_GEN010()
    {
        // 25% of 254.17 is 63.5425, so 63.54; the 2.5% lead fee on it is 1.5885, so 1.59; 25% of the 25.42 commission is 6.355, so 6.36.
        var premium = Premium(25m, 2.5m);
        (premium.PremiumShare, premium.LeadFee, premium.CommissionShare, premium.Amount).ShouldBe((63.54m, 1.59m, 0m, 61.95m));
        var commission = CoInsurerPayable.ForCommission(Guid.CreateVersion7(), CoInsurerPayableEntryType.Commission, premium, Guid.CreateVersion7(), 25.42m, Today, Now).Value;
        (commission.PremiumShare, commission.CommissionShare, commission.LeadFee, commission.Amount).ShouldBe((0m, 6.36m, 0m, -6.36m));
        (premium.Amount + commission.Amount).ShouldBe(55.59m, "63.54 - 6.36 - 1.59");
        (commission.SharePct, commission.InvoiceId, commission.CoInsurerPartyId, commission.ProductCode).ShouldBe((25m, Invoice.InvoiceId, Follower, "CI-GMOT"));

        var recorded = premium.DomainEvents.OfType<CoInsurerPayableRecorded>().ShouldHaveSingleItem();
        (recorded.EntryType, recorded.PremiumShare, recorded.LeadFee, recorded.Amount, recorded.Currency).ShouldBe((CoInsurerPayableEntryType.Premium, 63.54m, 1.59m, 61.95m, "ZAR"));
    }

    [Fact]
    public void ALeadFeeOf0_TheDefault_LeavesTheFollowersShareLessItsCommission_GEN010()
    {
        var premium = Premium(15m, 0m);
        (premium.PremiumShare, premium.LeadFee, premium.Amount).ShouldBe((38.13m, 0m, 38.13m), "15% of 254.17 is 38.1255");
        var commission = CoInsurerPayable.ForCommission(Guid.CreateVersion7(), CoInsurerPayableEntryType.Commission, premium, Guid.CreateVersion7(), 25.42m, Today, Now).Value;
        (premium.Amount + commission.Amount).ShouldBe(34.32m, "38.13 - 3.81, as before there was a lead fee");
    }

    [Fact]
    public void EachFigure_IsRoundedToTheCentHalfAwayFromZero_PerFollower_SoTheLeadKeepsTheRemainder_OQ242()
    {
        // Three followers of a third each of 100.00 get 33.33 each (33.333...); the lead's own share keeps the remaining cent of 100.00.
        var shares = new[] { 33.3333m, 33.3333m, 33.3334m }.Select(s => Premium(s, 0m, 100m)).ToList();
        shares.Select(s => s.PremiumShare).ShouldBe([33.33m, 33.33m, 33.33m]);
        // Half away from zero: 50% of 0.05 is 0.025, so 0.03; a credit of it is -0.03.
        Premium(50m, 0m, 0.05m).PremiumShare.ShouldBe(0.03m);
        CoInsurerPayable.ForPremium(Guid.CreateVersion7(), CoInsurerPayableEntryType.PremiumCredit, Follower, Invoice, Guid.CreateVersion7(), 50m, 0m, -0.05m, Today, Now)
            .Value.PremiumShare.ShouldBe(-0.03m);
    }

    [Fact]
    public void ACreditNote_AndAClawback_TakeBackTheirShares_WithTheLeadFeeOnTheCredit_GEN010()
    {
        var premium = Premium(25m, 2.5m);
        var credit = CoInsurerPayable.ForPremium(Guid.CreateVersion7(), CoInsurerPayableEntryType.PremiumCredit, Follower, Invoice, Guid.CreateVersion7(), 25m, 2.5m, -254.17m,
            Today, Now).Value;
        (credit.PremiumShare, credit.LeadFee, credit.Amount).ShouldBe((-63.54m, -1.59m, -61.95m));
        (premium.Amount + credit.Amount).ShouldBe(0m, "a fully credited invoice leaves nothing payable");

        var commission = CoInsurerPayable.ForCommission(Guid.CreateVersion7(), CoInsurerPayableEntryType.Commission, premium, Guid.CreateVersion7(), 25.42m, Today, Now).Value;
        var clawback = CoInsurerPayable.ForCommission(Guid.CreateVersion7(), CoInsurerPayableEntryType.CommissionClawback, commission, Guid.CreateVersion7(), -25.42m, Today, Now).Value;
        (clawback.CommissionShare, clawback.Amount).ShouldBe((-6.36m, 6.36m));
    }

    [Fact]
    public void AnEntry_WithTheWrongSignOrBasis_IsRefused()
    {
        CoInsurerPayable.ForPremium(Guid.CreateVersion7(), CoInsurerPayableEntryType.Premium, Follower, Invoice, Invoice.InvoiceId, 25m, 0m, -1m, Today, Now).IsFailure.ShouldBeTrue();
        CoInsurerPayable.ForPremium(Guid.CreateVersion7(), CoInsurerPayableEntryType.Commission, Follower, Invoice, Invoice.InvoiceId, 25m, 0m, 1m, Today, Now).IsFailure.ShouldBeTrue();
        var premium = Premium(25m, 0m);
        CoInsurerPayable.ForCommission(Guid.CreateVersion7(), CoInsurerPayableEntryType.CommissionClawback, premium, Guid.CreateVersion7(), -1m, Today, Now).IsFailure
            .ShouldBeTrue("a clawback is taken at its accrual's share");
        CoInsurerPayable.ForCommission(Guid.CreateVersion7(), CoInsurerPayableEntryType.Commission, premium, Guid.CreateVersion7(), 0m, Today, Now).IsFailure.ShouldBeTrue();
    }
}
