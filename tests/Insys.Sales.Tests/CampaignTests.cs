/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Sales.Tests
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
using Insys.Sales.Domain;

namespace Insys.Sales.Tests;

public sealed class SegmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static SegmentCriteria Any(int min = 1, int? max = null) => new(null, [], null, null, null, min, max, null, null);

    [Fact]
    public void ASegment_KeepsItsCriteria_WithCountriesInOrderOnce_SAL009()
    {
        var segment = Segment.Define(Guid.CreateVersion7(), " One product ", Any(max: 1) with { CountryCodes = ["FR", "BE", "FR"], PartyKind = "INDIVIDUAL" }, Now).Value;

        segment.Name.ShouldBe("One product");
        segment.CountryCodes.ShouldBe(["BE", "FR"]);
        segment.MaxProducts.ShouldBe(1, "a cross-sell list of customers with one product");
        segment.DomainEvents.OfType<SegmentDefined>().ShouldHaveSingleItem();
    }

    [Fact]
    public void ASegmentsCriteria_FitTogether_SAL009()
    {
        foreach (var (criteria, why) in new[]
                 {
                     (Any() with { PartyKind = "TRUST" }, "an unknown party kind"),
                     (Any() with { CountryCodes = ["fra"] }, "a country is two capital letters"),
                     (Any() with { ValueFrom = 100m }, "a value band has a currency"),
                     (Any() with { ValueCurrency = "ZAR" }, "a currency has a bound"),
                     (Any() with { ValueCurrency = "ZAR", ValueFrom = 100m, ValueTo = 50m }, "upper below lower"),
                     (Any(min: 0), "at least one product"),
                     (Any(min: 2, max: 1), "most below fewest"),
                     (Any() with { HoldsBusinessUnit = "LIFE", LacksBusinessUnit = "LIFE" }, "holds and lacks the same unit"),
                     (Any() with { LacksBusinessUnit = "MOTOR" }, "an unknown business unit"),
                 })
        {
            Segment.Define(Guid.CreateVersion7(), "S", criteria, Now).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed, why);
        }
    }

    [Fact]
    public void AnUnchangedSegment_RaisesNothing_AndAChangedOneRaisesChanged_SAL009()
    {
        var segment = Segment.Define(Guid.CreateVersion7(), "S", Any() with { CountryCodes = ["FR", "BE"] }, Now).Value;
        segment.Change("S", Any() with { CountryCodes = ["BE", "FR"] }, Now).IsSuccess.ShouldBeTrue();
        segment.DomainEvents.OfType<SegmentChanged>().ShouldBeEmpty("the same criteria, in another order");

        segment.Change("S", Any() with { LacksBusinessUnit = "LIFE" }, Now).IsSuccess.ShouldBeTrue();
        segment.LacksBusinessUnit.ShouldBe("LIFE");
        segment.DomainEvents.OfType<SegmentChanged>().ShouldHaveSingleItem();
    }
}

public sealed class CampaignTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 1);

    private static Result<Campaign> Create(string kind, DateOnly startsOn, DateOnly? endsOn) =>
        Campaign.Create(Guid.CreateVersion7(), "Year end", kind, Guid.CreateVersion7(), "SEASONAL_GREETING", "MARKETING", startsOn, endsOn, Today, Now);

    [Fact]
    public void ACampaignsDates_StartTodayOrLater_AndOnlyABirthdayGreetingHasAnEnd_SAL010_SAL012()
    {
        Create(CampaignKinds.Message, Today.AddDays(-1), null).Error!.Code.ShouldBe(SalesErrorCodes.CampaignDatesInvalid, "a start in the past");
        Create(CampaignKinds.SeasonalGreeting, Today, Today.AddDays(1)).Error!.Code.ShouldBe(SalesErrorCodes.CampaignDatesInvalid, "a seasonal greeting is one day");
        Create(CampaignKinds.BirthdayGreeting, Today, null).Error!.Code.ShouldBe(SalesErrorCodes.CampaignDatesInvalid, "a birthday greeting runs to an end date");
        Create(CampaignKinds.BirthdayGreeting, Today, Today.AddDays(-1)).Error!.Code.ShouldBe(SalesErrorCodes.CampaignDatesInvalid);
        Create("SURVEY", Today, null).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed, "SAL-011 isn't built");
        Create(CampaignKinds.BirthdayGreeting, Today, Today.AddDays(30)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void ACampaign_IsLaunchedOnce_SendsFromItsDate_AndCompletesWhenSent_SAL010()
    {
        var campaign = Create(CampaignKinds.Message, Today.AddDays(2), null).Value;
        campaign.TakesAttribution.ShouldBeFalse("a draft takes no leads");
        campaign.Launch(Today, Now).IsSuccess.ShouldBeTrue();
        campaign.Launch(Today, Now).Error!.Code.ShouldBe(SalesErrorCodes.CampaignNotDraft);
        campaign.TakesAttribution.ShouldBeTrue();

        campaign.SendsOn(Today.AddDays(1)).ShouldBeFalse("before its date");
        campaign.SendsOn(Today.AddDays(2)).ShouldBeTrue();
        campaign.Sent(Today.AddDays(2), 3, 1, dayDone: false, Now);
        campaign.Status.ShouldBe(CampaignStatuses.Launched);
        campaign.Sent(Today.AddDays(2), 2, 0, dayDone: true, Now);
        (campaign.Status, campaign.RequestedCount, campaign.NoConsentCount, campaign.LastSentOn).ShouldBe((CampaignStatuses.Completed, 5, 1, Today.AddDays(2)));
        campaign.DomainEvents.OfType<CampaignCompleted>().Single().RequestedCount.ShouldBe(5);
        campaign.Cancel(Today, Now).Error!.Code.ShouldBe(SalesErrorCodes.CampaignClosed);
        campaign.TakesAttribution.ShouldBeTrue("a completed campaign is still credited");
    }

    [Fact]
    public void ABirthdayGreeting_SendsEachDayOfItsPeriod_AndCompletesOnItsLastDayOrAfter_SAL012()
    {
        var campaign = Create(CampaignKinds.BirthdayGreeting, Today, Today.AddDays(1)).Value;
        campaign.Launch(Today, Now).IsSuccess.ShouldBeTrue();
        campaign.Sent(Today, 1, 0, dayDone: true, Now);
        campaign.Status.ShouldBe(CampaignStatuses.Launched, "the period goes on");
        campaign.Sent(Today.AddDays(1), 0, 0, dayDone: true, Now);
        campaign.Status.ShouldBe(CampaignStatuses.Completed);

        var missed = Create(CampaignKinds.BirthdayGreeting, Today, Today).Value;
        missed.Launch(Today, Now);
        missed.SendsOn(Today.AddDays(1)).ShouldBeFalse();
        missed.CompleteIfOver(Today.AddDays(1), Now);
        missed.Status.ShouldBe(CampaignStatuses.Completed, "a period the job missed the end of is completed");
    }

    [Fact]
    public void ACancelledCampaign_SendsNothingMore_AndTakesNoLeads_SAL010()
    {
        var campaign = Create(CampaignKinds.SeasonalGreeting, Today, null).Value;
        campaign.Launch(Today, Now);
        campaign.Cancel(Today, Now).IsSuccess.ShouldBeTrue();
        campaign.SendsOn(Today).ShouldBeFalse();
        campaign.TakesAttribution.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => campaign.Sent(Today, 1, 0, true, Now));
    }

    [Fact]
    public void ARecipient_IsRequestedOnlyWithConsent_SAL010()
    {
        CampaignRecipient.Of(Guid.CreateVersion7(), Guid.CreateVersion7(), Today, consented: true).Outcome.ShouldBe(RecipientOutcomes.Requested);
        CampaignRecipient.Of(Guid.CreateVersion7(), Guid.CreateVersion7(), Today, consented: false).Outcome.ShouldBe(RecipientOutcomes.NoConsent);
    }
}

public sealed class CustomerHoldingTests
{
    private static readonly DateOnly Today = new(2026, 12, 1);

    [Fact]
    public void AHolding_IsHeldToItsEndDate_UntilEnded_AndAgainOnceReinstated_SAL009()
    {
        var holding = CustomerHolding.Open(BusinessUnits.General, Guid.CreateVersion7(), "P-1", Guid.CreateVersion7(), "GEN-MOTOR", Money.Of(1_200m, "ZAR"), Today);
        holding.HeldOn(Today).ShouldBeTrue();
        holding.HeldOn(Today.AddDays(1)).ShouldBeFalse("after the period end");
        holding.Extend(Today.AddDays(30));
        holding.HeldOn(Today.AddDays(1)).ShouldBeTrue("extended");
        holding.End();
        holding.HeldOn(Today).ShouldBeFalse("cancelled or lapsed");
        holding.Reinstate(null);
        holding.HeldOn(Today.AddDays(30)).ShouldBeTrue("reinstated, to the same end");

        var party = Guid.CreateVersion7();
        holding.Endorse(1_500m, party);
        (holding.AnnualPremium, holding.PartyId).ShouldBe((1_500m, party));
    }
}
