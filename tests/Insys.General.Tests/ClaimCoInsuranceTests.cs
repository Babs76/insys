/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : General.Tests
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
using Insys.General.Domain.Claims;
using Insys.General.Domain.Policies;
using Insys.General.Domain.Underwriting;

namespace Insys.General.Tests;

/// <summary>
/// Co-insurance slice 3 (GEN-011; Ade's decisions record of 2 January 2027, row "228 slice 3"; OQ-253): a claim on a co-insured policy keeps its figures at
/// 100% with each participant's share by the arrangement in effect on the loss date, and each follower is told at registration and at payment.
/// </summary>
public sealed class ClaimCoInsuranceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 21);
    private static readonly DateOnly Start = new(2026, 10, 1);
    private static readonly DateOnly End = new(2027, 9, 30);

    private static readonly ProductTerms Motor = new("MOTOR", 1, "MOTOR", ["OWN_DAMAGE", "THEFT"], [new("MOT-LIM", "OWN_DAMAGE", "LIMIT", 500_000m, null, "FIXED", "ZAR")]);
    private static readonly Guid Vehicle = Guid.CreateVersion7();
    private static readonly Guid First = Guid.CreateVersion7();
    private static readonly Guid Second = Guid.CreateVersion7();
    private static readonly BillingArrangement Billing = new(Guid.CreateVersion7(), Guid.CreateVersion7(), "MONTHLY", "DEBIT_ORDER");
    private static readonly EndorsementType CoInsuranceType = new(GeneralEndorsement.CoInsuranceType, "NONE", [], false);

    private static readonly CoInsuranceTerms Leading = new(CoInsuranceRole.Lead, 60m, [new(First, CoInsuranceRole.Follower, 25m), new(Second, CoInsuranceRole.Follower, 15m)]);
    private static readonly CoInsuranceTerms Following = new(CoInsuranceRole.Follower, 30m, [new(First, CoInsuranceRole.Lead, 50m), new(Second, CoInsuranceRole.Follower, 20m)]);

    private static GeneralPolicy Policy(CoInsuranceTerms? terms)
    {
        var quote = GeneralQuote.CreateQuote(Guid.CreateVersion7(), "GQ-1", null, Motor, Guid.CreateVersion7(), null, "ZAR", Start, End,
            [new RiskRequest(Vehicle, 200_000m, [new CoverageRequest("OWN_DAMAGE", 200_000m, null)])], Today, terms).Value;
        quote.RateQuote(Guid.CreateVersion7(), "MOTOR", 1, 3, 12_000m, "ZAR").IsSuccess.ShouldBeTrue();
        quote.IssueQuote(Today.AddDays(30), Now).IsSuccess.ShouldBeTrue();
        quote.AcceptQuote(Today, Now).IsSuccess.ShouldBeTrue();
        return GeneralPolicy.IssuePolicy(Guid.CreateVersion7(), "GP1", quote, Billing, null, Today, Now).Value;
    }

    private static List<(Guid?, decimal)> Amounts(decimal amount, CoInsuranceTerms terms) => ClaimShares.Of(amount, terms).Select(s => (s.PartyId, s.Amount)).ToList();

    [Fact]
    public void EachParticipantsShareOfAClaimFigure_IsToTheCent_HalfAwayFromZero_AndTheLeadKeepsTheRemainder_GEN011()
    {
        // Leading 60%: 25% of 1,000.02 is 250.005, so 250.01; 15% is 150.003, so 150.00; the tenant, as lead, keeps 600.01, and the shares add up exactly.
        Amounts(1_000.02m, Leading).ShouldBe([(null, 600.01m), (First, 250.01m), (Second, 150.00m)]);
        // Following 30%: its own 30% of 100.05 is 30.015, so 30.02; the other follower's 20% is 20.01; the lead keeps 50.02.
        Amounts(100.05m, Following).ShouldBe([(null, 30.02m), (First, 50.02m), (Second, 20.01m)]);
        Amounts(0m, Leading).ShouldBe([(null, 0m), (First, 0m), (Second, 0m)], "nothing reserved, paid or recovered is nothing at every share");
        ClaimShares.Of(1_000.02m, Leading).Sum(s => s.Amount).ShouldBe(1_000.02m);
        ClaimShares.Of(1_000.02m, Leading).Select(s => (s.Role, s.SharePct)).ShouldBe([(CoInsuranceRole.Lead, 60m), (CoInsuranceRole.Follower, 25m), (CoInsuranceRole.Follower, 15m)]);
    }

    [Fact]
    public void AClaimsShares_AreByTheArrangementInEffectOnItsLossDate_NotTheBusinessDate_GEN011()
    {
        var policy = Policy(Leading);
        var maker = Guid.CreateVersion7();
        var effective = new DateOnly(2027, 4, 1);
        var changed = new CoInsuranceTerms(CoInsuranceRole.Lead, 50m, [new(First, CoInsuranceRole.Follower, 30m), new(Second, CoInsuranceRole.Follower, 20m)]);
        var endorsement = GeneralEndorsement.DraftCoInsuranceChange(Guid.CreateVersion7(), "GP1-E001", policy, CoInsuranceType, effective, changed, maker).Value;
        endorsement.SubmitEndorsement(maker, "ZAR", Now).IsSuccess.ShouldBeTrue();
        endorsement.Decide(true, Guid.CreateVersion7(), Guid.CreateVersion7(), Now).IsSuccess.ShouldBeTrue();
        policy.ApplyEndorsement(endorsement, Motor, [], Now, Today).IsSuccess.ShouldBeTrue();

        // A loss before the change is shared as issued, one on or after it as changed, whatever the business date.
        Amounts(12_345.67m, policy.CoInsuranceOn(effective.AddDays(-1))!.Terms).ShouldBe([(null, 7_407.40m), (First, 3_086.42m), (Second, 1_851.85m)],
            "25% of 12,345.67 is 3,086.4175 and 15% is 1,851.8505");
        Amounts(12_345.67m, policy.CoInsuranceOn(effective)!.Terms).ShouldBe([(null, 6_172.84m), (First, 3_703.70m), (Second, 2_469.13m)],
            "30% is 3,703.701 and 20% is 2,469.134");
        Policy(null).CoInsuranceOn(Today).ShouldBeNull("a policy without an arrangement is 100% own share and shares nothing (GEN-014)");
    }

    [Fact]
    public void EachFollower_IsToldAtRegistrationWithTheReserve_AndAtPaymentWithTheAmountItOwes_OnlyWhenTheTenantLeads_GEN011()
    {
        var policy = Policy(Leading);
        var claim = GeneralClaim.NotifyLoss(Guid.CreateVersion7(), policy.Id, Vehicle, "OWN_DAMAGE", Today, "COLLISION", "ACC", null, null, Today, Now).Value;
        claim.RegisterClaim(policy, "GEN-C1", Now).IsSuccess.ShouldBeTrue();
        claim.NoticeCoInsurersOfLoss(policy.CoInsuranceOn(claim.LossDate)!.Terms, policy.PolicyNumber, 10_000.10m, "ZAR", Now).ShouldBe(2);
        claim.DomainEvents.OfType<CoInsurerLossNoticeDue>().Select(e => (e.CoInsurerPartyId, e.ClaimNumber, e.PolicyNumber, e.LossDate, e.SharePct, e.Reserve, e.ReserveShare))
            .ShouldBe([(First, "GEN-C1", "GP1", Today, 25m, 10_000.10m, 2_500.03m), (Second, "GEN-C1", "GP1", Today, 15m, 10_000.10m, 1_500.02m)],
                "25% of 10,000.10 is 2,500.025 and 15% is 1,500.015, each half away from zero");

        claim.AppointAssessor(Guid.CreateVersion7(), Now);
        claim.RequestSettlement(new SettlementRequest(40_000m, 5_000m, Guid.CreateVersion7(), Guid.CreateVersion7(), "bank-hash", "INDEMNITY", "SETTLE", "Repair quote"),
            policy.Coverage(Vehicle, "OWN_DAMAGE")!, [], "ZAR", Guid.CreateVersion7(), Now).IsSuccess.ShouldBeTrue();
        claim.DecideSettlement(true, Guid.CreateVersion7(), Guid.CreateVersion7(), claim.SettlementSubjectHash, Now).IsSuccess.ShouldBeTrue();
        claim.DomainEvents.OfType<CoInsurerClaimPaidNoticeDue>().ShouldBeEmpty("an approved settlement isn't paid yet");
        var payment = Guid.CreateVersion7();
        claim.SettleClaim(Today, Now, payment).IsSuccess.ShouldBeTrue();
        claim.DomainEvents.OfType<GeneralClaimSettled>().Single().ShouldSatisfyAllConditions(e => e.PaymentId.ShouldBe(payment), e => e.Amount.ShouldBe(35_000m));
        claim.NoticeCoInsurersOfPayment(policy.CoInsuranceOn(claim.LossDate)!.Terms, policy.PolicyNumber, 35_000m, Today, Now).ShouldBe(2);
        claim.DomainEvents.OfType<CoInsurerClaimPaidNoticeDue>().Select(e => (e.CoInsurerPartyId, e.AmountPaid, e.AmountOwed, e.Currency, e.PaidOn))
            .ShouldBe([(First, 35_000m, 8_750m, "ZAR", Today), (Second, 35_000m, 5_250m, "ZAR", Today)]);

        // Following, the lead handles the claim and tells the market: the tenant sends no notice (OQ-253 item 5); nor for a policy with no arrangement.
        var followed = Policy(Following);
        var other = GeneralClaim.NotifyLoss(Guid.CreateVersion7(), followed.Id, Vehicle, "OWN_DAMAGE", Today, "COLLISION", "ACC", null, null, Today, Now).Value;
        other.RegisterClaim(followed, "GEN-C2", Now).IsSuccess.ShouldBeTrue();
        other.NoticeCoInsurersOfLoss(followed.CoInsuranceOn(other.LossDate)!.Terms, followed.PolicyNumber, 1_000m, "ZAR", Now).ShouldBe(0);
        other.NoticeCoInsurersOfLoss(null, followed.PolicyNumber, 1_000m, "ZAR", Now).ShouldBe(0);
        other.DomainEvents.OfType<CoInsurerLossNoticeDue>().ShouldBeEmpty();
    }
}
