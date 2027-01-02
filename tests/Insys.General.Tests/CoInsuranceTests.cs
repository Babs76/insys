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
using Insys.BuildingBlocks.Domain;
using Insys.General.Domain;
using Insys.General.Domain.Policies;
using Insys.General.Domain.Underwriting;

namespace Insys.General.Tests;

/// <summary>Co-insurance slice 1 (A-001 design note (c)): the arrangement on the quote and the policy, its checks and the figures at the tenant's share.</summary>
public sealed class CoInsuranceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 21);
    private static readonly DateOnly Start = new(2026, 10, 1);
    private static readonly DateOnly End = new(2027, 9, 30);

    private static readonly ProductTerms Motor = new("MOTOR", 1, "MOTOR", ["OWN_DAMAGE", "THEFT"],
    [
        new("MOT-LIM", "OWN_DAMAGE", "LIMIT", 500_000m, null, "FIXED", "ZAR"),
    ]);

    private static readonly Guid Vehicle = Guid.CreateVersion7();
    private static readonly Guid Other = Guid.CreateVersion7();
    private static readonly Guid Third = Guid.CreateVersion7();
    private static readonly BillingArrangement Billing = new(Guid.CreateVersion7(), Guid.CreateVersion7(), "MONTHLY", "DEBIT_ORDER");
    private static readonly EndorsementType CoInsuranceType = new(GeneralEndorsement.CoInsuranceType, "NONE", [], false);

    private static RiskRequest Risk() => new(Vehicle, 200_000m, [new CoverageRequest("OWN_DAMAGE", 200_000m, null), new CoverageRequest("THEFT", 100_000m, null)]);

    private static CoInsuranceTerms Lead(decimal own = 60m, decimal follower = 40m) =>
        new(CoInsuranceRole.Lead, own, [new CoInsurerShare(Other, CoInsuranceRole.Follower, follower)]);

    private static Result<GeneralQuote> Quote(CoInsuranceTerms? terms) =>
        GeneralQuote.CreateQuote(Guid.CreateVersion7(), "GQ-1", null, Motor, Guid.CreateVersion7(), null, "ZAR", Start, End, [Risk()], Today, terms);

    private static GeneralPolicy Policy(CoInsuranceTerms? terms, decimal premium = 12_345.67m)
    {
        var quote = Quote(terms).Value;
        quote.RateQuote(Guid.CreateVersion7(), "MOTOR", 1, 3, premium, "ZAR").IsSuccess.ShouldBeTrue();
        quote.IssueQuote(Today.AddDays(30), Now).IsSuccess.ShouldBeTrue();
        quote.AcceptQuote(Today, Now).IsSuccess.ShouldBeTrue();
        return GeneralPolicy.IssuePolicy(Guid.CreateVersion7(), "GP1", quote, Billing, null, Today, Now).Value;
    }

    [Fact]
    public void TheShares_TotalExactly100_AndNoFollowerExceedsTheLead_GEN009()
    {
        Lead().Check().IsSuccess.ShouldBeTrue();
        Lead(60m, 39.9999m).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceSharesNotWhole);
        Lead(40m, 60m).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceFollowerAboveLead, "a follower above the leading tenant");
        Lead(50m, 50m).Check().IsSuccess.ShouldBeTrue("a follower equal to the lead doesn't exceed it");

        // The tenant follows: its own share is a follower's, so it doesn't exceed the lead's either.
        new CoInsuranceTerms(CoInsuranceRole.Follower, 30m, [new(Other, CoInsuranceRole.Lead, 40m), new(Third, CoInsuranceRole.Follower, 30m)]).Check().IsSuccess.ShouldBeTrue();
        new CoInsuranceTerms(CoInsuranceRole.Follower, 45m, [new(Other, CoInsuranceRole.Lead, 35m), new(Third, CoInsuranceRole.Follower, 20m)]).Check().Error!.Code
            .ShouldBe(GeneralErrorCodes.CoInsuranceFollowerAboveLead, "the tenant's share as a follower is above the lead's");
        new CoInsuranceTerms(CoInsuranceRole.Follower, 25m, [new(Other, CoInsuranceRole.Lead, 35m), new(Third, CoInsuranceRole.Follower, 40m)]).Check().Error!.Code
            .ShouldBe(GeneralErrorCodes.CoInsuranceFollowerAboveLead);
    }

    [Fact]
    public void AnArrangement_HasExactlyOneLead_EachCoInsurerOnce_AndSharesToFourDecimals_GEN009()
    {
        new CoInsuranceTerms(CoInsuranceRole.Lead, 60m, [new(Other, CoInsuranceRole.Lead, 40m)]).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "two leads");
        new CoInsuranceTerms(CoInsuranceRole.Follower, 50m, [new(Other, CoInsuranceRole.Follower, 50m)]).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "no lead");
        new CoInsuranceTerms(CoInsuranceRole.Lead, 100m, []).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "no co-insurer");
        new CoInsuranceTerms(CoInsuranceRole.Lead, 50m, [new(Other, CoInsuranceRole.Follower, 25m), new(Other, CoInsuranceRole.Follower, 25m)]).Check().Error!.Code
            .ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "a co-insurer twice");
        new CoInsuranceTerms(CoInsuranceRole.Lead, 100m, [new(Other, CoInsuranceRole.Follower, 0m)]).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "a share of 0");
        Lead(60.00005m, 39.99995m).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "five decimals");
        Lead(60.0001m, 39.9999m).Check().IsSuccess.ShouldBeTrue("four decimals");
        Quote(Lead(70m, 40m)).Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceSharesNotWhole, "a quote's arrangement is checked as it is made");
    }

    [Fact]
    public void TheQuotesArrangement_IsThePolicysFromItsStart_AndTheFiguresAreAt100AndAtTheTenantsShare_GEN009_GEN010()
    {
        var policy = Policy(Lead(), 12_345.67m);

        policy.AnnualPremium.ShouldBe(12_345.67m, "rated at 100%");
        var version = policy.CoInsuranceVersions.ShouldHaveSingleItem();
        (version.EffectiveFrom, version.Sequence, version.EndorsementId, version.OwnRole, version.OwnSharePct).ShouldBe((Start, 1, (Guid?)null, CoInsuranceRole.Lead, 60m));
        version.CoInsurers.ShouldHaveSingleItem().ShouldSatisfyAllConditions(c => c.PartyId.ShouldBe(Other), c => c.Role.ShouldBe(CoInsuranceRole.Follower), c => c.SharePct.ShouldBe(40m));
        policy.OwnSharePctOn(Today).ShouldBe(60m);
        CoInsuranceTerms.ShareOf(policy.AnnualPremium, 60m).ShouldBe(7_407.40m, "12,345.67 at 60%, to the cent");
        CoInsuranceTerms.ShareOf(policy.SumInsuredOn(Today), 60m).ShouldBe(120_000m);

        var issued = policy.DomainEvents.OfType<GeneralPolicyIssued>().Single();
        issued.AnnualPremium.ShouldBe(12_345.67m);
        issued.CoInsurance.ShouldBe(version, "the issue event carries the arrangement, for read models");
    }

    [Fact]
    public void APolicyWithoutAnArrangement_Is100PercentOwnShare_AndItsFiguresAndEventsAreUnchanged_GEN014()
    {
        var plain = Policy(null, 12_345.67m);

        plain.CoInsuranceVersions.ShouldBeEmpty();
        plain.CoInsuranceOn(Today).ShouldBeNull();
        plain.OwnSharePctOn(Today).ShouldBe(100m);
        plain.AnnualPremium.ShouldBe(12_345.67m);
        CoInsuranceTerms.ShareOf(plain.AnnualPremium, plain.OwnSharePctOn(Today)).ShouldBe(plain.AnnualPremium);
        plain.Coverages.ShouldAllBe(c => CoInsuranceTerms.ShareOf(c.Premium, 100m) == c.Premium && CoInsuranceTerms.ShareOf(c.SumInsured, 100m) == c.SumInsured);
        plain.DomainEvents.OfType<GeneralPolicyIssued>().Single().CoInsurance.ShouldBeNull("no arrangement on the event: Billing and the read models see what they saw before");

        // Its endorsements and renewal are as before too.
        var renewal = GeneralPolicy.RenewPolicy(Guid.CreateVersion7(), "GP9", plain, Today, Now).Value;
        renewal.CoInsuranceVersions.ShouldBeEmpty();
        renewal.AnnualPremium.ShouldBe(plain.AnnualPremium);
    }

    [Fact]
    public void AfterIssue_AShareChangesOnlyByAnApprovedEndorsement_FromItsEffectiveDate_GEN009()
    {
        var policy = Policy(Lead());
        var maker = Guid.CreateVersion7();
        var effective = new DateOnly(2027, 4, 1);
        var changed = new CoInsuranceTerms(CoInsuranceRole.Follower, 30m, [new(Other, CoInsuranceRole.Lead, 50m), new(Third, CoInsuranceRole.Follower, 20m)]);

        GeneralEndorsement.DraftCoInsuranceChange(Guid.CreateVersion7(), "GP1-E001", policy, new EndorsementType("CHANGE_SI", "PRO_RATA", [], false), effective, changed, maker)
            .IsFailure.ShouldBeTrue("only a CO_INSURANCE endorsement");
        GeneralEndorsement.DraftCoInsuranceChange(Guid.CreateVersion7(), "GP1-E001", policy, CoInsuranceType, effective, Lead(50m, 60m), maker).Error!.Code
            .ShouldBe(GeneralErrorCodes.CoInsuranceSharesNotWhole);
        GeneralEndorsement.DraftCoInsuranceChange(Guid.CreateVersion7(), "GP1-E001", policy, CoInsuranceType, End.AddDays(1), changed, maker).Error!.Code
            .ShouldBe(GeneralErrorCodes.OutsidePolicyPeriod, "effective within the policy period (GEN-003)");

        var endorsement = GeneralEndorsement.DraftCoInsuranceChange(Guid.CreateVersion7(), "GP1-E001", policy, CoInsuranceType, effective, changed, maker).Value;
        (endorsement.Status, endorsement.PremiumDelta, endorsement.NewAnnualPremium).ShouldBe((EndorsementStatus.Rated, 0m, (decimal?)policy.AnnualPremium), "rated at once: rating is at 100%");
        policy.ApplyEndorsement(endorsement, Motor, [], Now, Today).IsFailure.ShouldBeTrue("not before approval");
        endorsement.SubmitEndorsement(maker, "ZAR", Now).IsSuccess.ShouldBeTrue();
        endorsement.Decide(true, Guid.CreateVersion7(), maker, Now).IsFailure.ShouldBeTrue("the checker isn't the maker (SRS-002)");
        endorsement.Decide(true, Guid.CreateVersion7(), Guid.CreateVersion7(), Now).IsSuccess.ShouldBeTrue();
        var premium = policy.AnnualPremium;
        policy.ApplyEndorsement(endorsement, Motor, [], Now, Today).IsSuccess.ShouldBeTrue();

        policy.AnnualPremium.ShouldBe(premium);
        policy.CoInsuranceVersions.Count.ShouldBe(2);
        policy.OwnSharePctOn(effective.AddDays(-1)).ShouldBe(60m, "the issued arrangement until the effective date");
        policy.OwnSharePctOn(effective).ShouldBe(30m);
        policy.CoInsuranceOn(effective)!.ShouldSatisfyAllConditions(v => v.EndorsementId.ShouldBe(endorsement.Id), v => v.OwnRole.ShouldBe(CoInsuranceRole.Follower),
            v => v.Sequence.ShouldBe(2), v => v.Terms.CoInsurers.Select(c => (c.PartyId, c.Role)).ShouldBe([(Other, CoInsuranceRole.Lead), (Third, CoInsuranceRole.Follower)]));
        policy.DomainEvents.OfType<GeneralPolicyEndorsed>().Single().ShouldSatisfyAllConditions(e => e.CoInsurance!.OwnSharePct.ShouldBe(30m), e => e.PremiumDelta.ShouldBe(0m),
            e => e.NewAnnualPremium.ShouldBe(premium));
    }

    [Fact]
    public void ARenewal_KeepsTheArrangementInEffectOnTheLastDay_OQ228()
    {
        var policy = Policy(Lead());
        var renewal = GeneralPolicy.RenewPolicy(Guid.CreateVersion7(), "GP9", policy, Today, Now).Value;

        var version = renewal.CoInsuranceVersions.ShouldHaveSingleItem();
        (version.EffectiveFrom, version.OwnRole, version.OwnSharePct, version.EndorsementId).ShouldBe((End.AddDays(1), CoInsuranceRole.Lead, 60m, (Guid?)null));
        renewal.DomainEvents.OfType<GeneralPolicyIssued>().Single().CoInsurance.ShouldBe(version);
    }

    [Fact]
    public void TheLeadFee_DefaultsTo0_AndIsKeptOnlyWhenTheTenantLeads_GEN010()
    {
        Lead().LeadFeePct.ShouldBe(0m, "no lead fee unless the arrangement says so");
        Lead().CommissionOnOwnShare.ShouldBeFalse();
        (Lead() with { LeadFeePct = 2.5m }).Check().IsSuccess.ShouldBeTrue();
        (Lead() with { LeadFeePct = 2.50001m }).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "five decimals");
        (Lead() with { LeadFeePct = -1m }).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid);
        (Lead() with { LeadFeePct = 100m }).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid);
        var following = new CoInsuranceTerms(CoInsuranceRole.Follower, 40m, [new(Other, CoInsuranceRole.Lead, 60m)]);
        (following with { LeadFeePct = 2.5m }).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "a following tenant keeps no lead fee");
    }

    [Fact]
    public void CommissionOnTheOwnShare_IsChosenOnlyWhenTheTenantFollows_AndTheVersionKeepsBothTerms_GEN010()
    {
        var following = new CoInsuranceTerms(CoInsuranceRole.Follower, 40m, [new(Other, CoInsuranceRole.Lead, 60m)], CommissionOnOwnShare: true);
        following.Check().IsSuccess.ShouldBeTrue();
        (Lead() with { CommissionOnOwnShare = true }).Check().Error!.Code.ShouldBe(GeneralErrorCodes.CoInsuranceInvalid, "leading, commission is on 100%");

        var policy = Policy(Lead() with { LeadFeePct = 1.25m });
        var version = policy.CoInsuranceOn(Start).ShouldNotBeNull();
        (version.LeadFeePct, version.CommissionOnOwnShare, version.Terms.LeadFeePct).ShouldBe((1.25m, false, 1.25m));
        Policy(following).CoInsuranceOn(Start)!.Terms.CommissionOnOwnShare.ShouldBeTrue();
    }
}
