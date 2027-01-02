/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Reinsurance.Tests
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
using Insys.Reinsurance.Domain;

namespace Insys.Reinsurance.Tests;

/// <summary>
/// REI-007, REI-008, REI-009 (A-001; OQ-231 slice 3; Ade's decisions record of 2 January 2027): a layer's reinstatement terms decide the premium due when a
/// recovery uses its cover, pro rata as to amount always and as to time when the layer says so, each reinstatement at its own rate; reinstatements restore
/// the cover up to their number (or without limit); a stability clause adjusts the retention and limit only when the index moved beyond the franchise.
/// </summary>
public sealed class ReinstatementTests
{
    private static readonly DateOnly PeriodFrom = new(2027, 1, 1);
    private static readonly DateOnly PeriodTo = new(2027, 12, 31);

    private static TreatyLayer Layer(int? count, decimal[] rates, bool proRataTime = false, decimal premium = 250_000m, decimal limit = 1_000_000m, decimal? aggregate = null) =>
        new("XL-L1", 1, 1_000_000m, limit, aggregate, 0m, "ZAR", new ReinstatementTerms(count, rates, proRataTime, premium));

    private static IReadOnlyList<ReinstatementLine> Premium(TreatyLayer layer, decimal usedBefore, decimal amount, DateOnly? lossDate = null) =>
        Reinstatements.Premium(layer, layer.Reinstatements!, usedBefore, amount, lossDate ?? PeriodFrom, PeriodFrom, PeriodTo);

    [Fact]
    public void ReinstatementPremium_IsProRataAsToAmount_EachReinstatementAtItsOwnRate_AndNoneBeyondTheLast_REI008()
    {
        var layer = Layer(2, [100m, 50m]);

        // 400 000.00 of a 1 000 000.00 limit used: 40% of the first reinstatement, at 100% of the 250 000.00 premium.
        Premium(layer, 0m, 400_000m).Select(l => (l.ReinstatementNo, l.AmountReinstated, l.RatePct, l.Premium)).ShouldBe([(1, 400_000m, 100m, 100_000m)]);
        // 900 000.00 more: the rest of the first reinstatement at 100%, then 300 000.00 of the second at 50%.
        Premium(layer, 400_000m, 900_000m).Select(l => (l.ReinstatementNo, l.AmountReinstated, l.Premium)).ShouldBe([(1, 600_000m, 150_000m), (2, 300_000m, 37_500m)]);
        // 1 000 000.00 more: the last 700 000.00 of the second reinstatement; the 300 000.00 beyond it isn't reinstated.
        Premium(layer, 1_300_000m, 1_000_000m).Select(l => (l.ReinstatementNo, l.AmountReinstated, l.Premium)).ShouldBe([(2, 700_000m, 87_500m)]);
        Premium(layer, 2_000_000m, 500_000m).ShouldBeEmpty("the cover after the last reinstatement is used without being reinstated");

        // Exact decimals: 123 456.78 × 100% × 333 333.33 / 1 000 000.00 = 41 152.2558..., rounded half away from zero.
        Premium(Layer(1, [100m], premium: 123_456.78m), 0m, 333_333.33m).Single().Premium.ShouldBe(41_152.26m);
        // 250 000.00 × 37.5% × one third = 31 250.00.
        Premium(Layer(1, [37.5m], limit: 3_000_000m), 0m, 1_000_000m).Single().Premium.ShouldBe(31_250m);
    }

    [Fact]
    public void ReinstatementPremium_IsAlsoProRataAsToTime_WhenTheLayerSaysSo_FromTheLossDateToThePeriodsEnd_REI008()
    {
        var lossDate = new DateOnly(2027, 7, 1);
        // 184 of 365 days left, both counted: 250 000.00 × 100% × 40% × 184 / 365 = 50 410.9589...
        var line = Premium(Layer(1, [100m], proRataTime: true), 0m, 400_000m, lossDate).Single();
        (line.DaysRemaining, line.DaysInPeriod, line.Premium).ShouldBe((184, 365, 50_410.96m));
        // Not flagged: as to amount only, whatever the loss date.
        Premium(Layer(1, [100m]), 0m, 400_000m, lossDate).Single().Premium.ShouldBe(100_000m);
        // A loss on the period's first day pays the full premium; on its last, one day's worth.
        Premium(Layer(1, [100m], proRataTime: true), 0m, 1_000_000m, PeriodFrom).Single().Premium.ShouldBe(250_000m);
        Premium(Layer(1, [100m], proRataTime: true), 0m, 1_000_000m, PeriodTo).Single().Premium.ShouldBe(684.93m);
    }

    [Fact]
    public void UnlimitedReinstatements_ApplyTheLastRateToEveryLaterReinstatement_AndLeaveTheCoverUnlimited_REI008_REI009()
    {
        var layer = Layer(null, [100m, 50m]);
        Premium(layer, 0m, 3_500_000m).Select(l => (l.ReinstatementNo, l.RatePct, l.Premium))
            .ShouldBe([(1, 100m, 250_000m), (2, 50m, 125_000m), (3, 50m, 125_000m), (4, 50m, 62_500m)]);
        ExcessOfLoss.Cover(layer).ShouldBeNull();
        ExcessOfLoss.Capacity(layer).ShouldBeNull();
        ExcessOfLoss.Capacity(layer with { AggregateLimit = 5_000_000m }).ShouldBe(5_000_000m);
        ExcessOfLoss.Allocate(layer with { OccurrenceLimit = 500m }, [500m, 500m, 500m, 500m]).ShouldBe([500m, 500m, 500m, 500m]);
    }

    [Fact]
    public void Reinstatements_RestoreTheCoverUpToTheirNumber_AndTheLayerIsExhaustedAfterTheLast_REI008_REI009()
    {
        // One reinstatement of a 500.00 limit: 1 000.00 over the period; the third occurrence finds the layer exhausted.
        var one = Layer(1, [100m], limit: 500m);
        ExcessOfLoss.Cover(one).ShouldBe(1_000m);
        ExcessOfLoss.Allocate(one, [500m, 500m, 500m]).ShouldBe([500m, 500m, 0m]);
        ExcessOfLoss.Allocate(one, [300m, 500m, 500m]).ShouldBe([300m, 500m, 200m]);
        // No reinstatement: the limit once. An aggregate limit below the cover still caps it.
        ExcessOfLoss.Allocate(Layer(0, [], limit: 500m), [400m, 400m]).ShouldBe([400m, 100m]);
        ExcessOfLoss.Allocate(Layer(2, [100m, 100m], limit: 500m, aggregate: 800m), [500m, 500m, 500m]).ShouldBe([500m, 300m, 0m]);
        ExcessOfLoss.Capacity(Layer(2, [100m, 100m], limit: 500m, aggregate: 800m)).ShouldBe(800m);
    }

    [Theory]
    [InlineData("112", "10", true, "1120000.00", "4480000.00")] // 12% beyond a 10% franchise
    [InlineData("108", "10", false, "1000000.00", "4000000.00")] // within the franchise
    [InlineData("110", "10", false, "1000000.00", "4000000.00")] // exactly at it: not beyond
    [InlineData("85", "10", true, "850000.00", "3400000.00")] // downwards too
    [InlineData("112", "0", true, "1120000.00", "4480000.00")] // no franchise: any move
    public void Indexation_AdjustsTheRetentionAndLimit_OnlyBeyondTheFranchise_REI007(string settlementValue, string franchise, bool applies, string retention,
        string limit)
    {
        var ratio = new IndexationRatio("CPI", PeriodFrom, 100m, new DateOnly(2027, 9, 30), Parse(settlementValue), Parse(franchise));
        ratio.Applies.ShouldBe(applies);
        var indexed = ExcessOfLoss.Indexed(new TreatyLayer("XL-L1", 1, 1_000_000m, 4_000_000m, 8_000_000m, 50_000m, "ZAR"), ratio);
        (indexed.Retention, indexed.OccurrenceLimit).ShouldBe((Parse(retention), Parse(limit)));
        (indexed.AggregateLimit, indexed.AggregateDeductible).ShouldBe((8_000_000m, 50_000m), "the aggregate limit and deductible aren't indexed");
    }

    [Fact]
    public void Indexation_RoundsTheAdjustedAmountsToTheCent_AndATreatyWithoutAnIndexIsntAdjusted_REI007()
    {
        var ratio = new IndexationRatio("CPI", PeriodFrom, 100.3m, new DateOnly(2027, 9, 30), 113.7m, 5m);
        var indexed = ExcessOfLoss.Indexed(new TreatyLayer("XL-L1", 1, 1_000_000.01m, 4_000_000m, null, 0m, "ZAR"), ratio);
        (indexed.Retention, indexed.OccurrenceLimit).ShouldBe((1_133_599.21m, 4_534_396.81m));
        ExcessOfLoss.Indexed(indexed, null).ShouldBe(indexed);
    }

    [Fact]
    public void MissingOrInconsistentTerms_CantBeApplied_ThereIsNoPlatformDefault_A3_REI008_REI007()
    {
        ReinstatementTerms.Problem(1, null, [100m], true, 1m).ShouldNotBeNull("whether reinstatements are unlimited is stated");
        ReinstatementTerms.Problem(null, false, [100m], true, 1m).ShouldNotBeNull("the number is stated when not unlimited");
        ReinstatementTerms.Problem(2, true, [100m], true, 1m).ShouldNotBeNull("no number when unlimited");
        ReinstatementTerms.Problem(2, false, [100m], true, 1m).ShouldNotBeNull("one rate per reinstatement");
        ReinstatementTerms.Problem(null, true, [], true, 1m).ShouldNotBeNull("unlimited needs at least one rate");
        ReinstatementTerms.Problem(1, false, [100.00001m], true, 1m).ShouldNotBeNull("four decimals at most");
        ReinstatementTerms.Problem(1, false, [100m], null, 1m).ShouldNotBeNull("the time flag is stated");
        ReinstatementTerms.Problem(1, false, [100m], false, null).ShouldNotBeNull("the layer's premium is stated");
        ReinstatementTerms.Problem(0, false, null, null, null).ShouldBeNull("no reinstatement needs no rate, flag or premium");
        ReinstatementTerms.Problem(0, false, [100m], null, null).ShouldNotBeNull();
        ReinstatementTerms.Problem(null, true, [100m], false, 0m).ShouldBeNull();
        ReinstatementTerms.From(1, null, [100m], true, 1m).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);

        var treaty = new TreatyTerms("XL-2027", 1, TreatyTypes.ExcessOfLoss, "0", 0m, PeriodFrom, PeriodTo, [new ParticipantShare("RE-1", 100m)],
            new NetLossTerms(false, false, false));
        var stated = Layer(1, [100m]);
        ExcessOfLoss.Terms(treaty, [stated with { Reinstatements = null }]).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ExcessOfLoss.Terms(treaty with { IndexCode = "CPI" }, [stated]).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ExcessOfLoss.Terms(treaty with { IndexFranchisePct = 5m }, [stated]).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ExcessOfLoss.Terms(treaty with { IndexCode = "CPI", IndexFranchisePct = 5m }, [stated]).IsSuccess.ShouldBeTrue();
        (treaty with { IndexCode = "CPI", IndexFranchisePct = 5m }).Indexation.ShouldBe(new TreatyIndexation("CPI", 5m));
        treaty.Indexation.ShouldBeNull();
    }

    [Fact]
    public void ARecoveryRecordsTheReinstatementPremiumItMakesDue_AndRaisesItForTheTechnicalAccounts_REI008()
    {
        var layer = Layer(2, [100m, 50m]);
        var treaty = new TreatyTerms("XL-2027", 1, TreatyTypes.ExcessOfLoss, "0", 0m, PeriodFrom, PeriodTo, [new ParticipantShare("RE-1", 100m)],
            new NetLossTerms(false, false, false));
        var row = LayerRecovery.Start(Guid.CreateVersion7(), "XL-2027", 1, layer, "CLAIM:C-1", new DateOnly(2027, 3, 1));
        row.Allocate(1_200_000m, DateTimeOffset.UnixEpoch);
        var claim = new SettledClaim("GENERAL", Guid.CreateVersion7(), "C-1", Guid.CreateVersion7(), 2_200_000m, "ZAR");
        var recovery = ReinsuranceRecovery.Occurrence(Guid.CreateVersion7(), claim, treaty, "CLAIM:C-1", [(row, row.ToIdentify)]).Value;
        recovery.ReinstatementsDue([(row, layer, Premium(layer, 0m, 1_200_000m))], DateTimeOffset.UnixEpoch);

        recovery.Reinstatements.Select(r => (r.ReinstatementNo, r.AmountReinstated, r.RatePct, r.Premium, r.LayerPremium, r.OccurrenceLimit))
            .ShouldBe([(1, 1_000_000m, 100m, 250_000m, 250_000m, 1_000_000m), (2, 200_000m, 50m, 25_000m, 250_000m, 1_000_000m)]);
        var due = recovery.DomainEvents.OfType<ReinstatementPremiumDue>().Single();
        (due.Premium, due.Currency, due.OccurrenceKey, due.TreatyVersion, due.Lines.Count).ShouldBe((275_000m, "ZAR", "CLAIM:C-1", 1, 2));

        // A free reinstatement is recorded, but raises nothing to bill.
        var free = Layer(1, [0m]);
        var other = ReinsuranceRecovery.Occurrence(Guid.CreateVersion7(), claim, treaty, "CLAIM:C-1", [(Row(free), 100m)]).Value;
        other.ReinstatementsDue([(Row(free), free, Premium(free, 0m, 100m))], DateTimeOffset.UnixEpoch);
        other.Reinstatements.Single().Premium.ShouldBe(0m);
        other.DomainEvents.OfType<ReinstatementPremiumDue>().ShouldBeEmpty();
    }

    private static LayerRecovery Row(TreatyLayer layer)
    {
        var row = LayerRecovery.Start(Guid.CreateVersion7(), "XL-2027", 1, layer, "CLAIM:C-1", new DateOnly(2027, 3, 1));
        row.Allocate(100m, DateTimeOffset.UnixEpoch);
        return row;
    }

    private static decimal Parse(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
