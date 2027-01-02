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
using Insys.Reinsurance.Domain;

namespace Insys.Reinsurance.Tests;

/// <summary>REI-004 (A-001; OQ-231 slice 1): a treaty's share split across its participating reinsurers, and cessions and recoveries per participant.</summary>
public sealed class ParticipantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Start = new(2027, 1, 1);
    private static readonly CessionRule Rule = new("CR-MOTOR", 1, "QS-2027", ["MOTOR"], AllocationBases.SumInsured);

    private static TreatyTerms QuotaShare(IReadOnlyList<ParticipantShare> participants) =>
        new("QS-2027", 2, TreatyTypes.QuotaShare, "30", 5_000_000m, new(2027, 1, 1), new(2027, 12, 31), participants);

    private static PolicyRisk Risk(decimal sumInsured, decimal premium) =>
        new("GENERAL", Guid.CreateVersion7(), "GP-1", "MOTOR", sumInsured, premium, "ZAR", Start, Start.AddYears(1).AddDays(-1));

    private static SettledClaim Claim(decimal paid) => new("GENERAL", Guid.CreateVersion7(), "GEN-00000001", Guid.CreateVersion7(), paid, "ZAR");

    [Fact]
    public void ATreatysParticipants_TotalExactly100Percent_EachOnce_WithAShareAbove0AndAtMost100_ToFourDecimals_REI004()
    {
        Participants.Problem([new("RE-1", 60m), new("RE-2", 40m)]).ShouldBeNull();
        Participants.Problem([new("RE-1", 100m)]).ShouldBeNull();
        Participants.Problem([new("RE-1", 33.3333m), new("RE-2", 33.3333m), new("RE-3", 33.3334m)]).ShouldBeNull();

        Participants.Problem([]).ShouldNotBeNull();
        Participants.Problem([new("RE-1", 60m), new("RE-2", 39.9999m)])!.ShouldContain("not exactly 100%");
        Participants.Problem([new("RE-1", 60m), new("RE-2", 40.0001m)])!.ShouldContain("not exactly 100%");
        Participants.Problem([new("RE-1", 60m), new("RE-1", 40m)])!.ShouldContain("once");
        Participants.Problem([new("RE-1", 100m), new("RE-2", 0m)]).ShouldNotBeNull();
        Participants.Problem([new("RE-1", 120m), new("RE-2", -20m)]).ShouldNotBeNull();
        Participants.Problem([new("RE-1", 50.00005m), new("RE-2", 49.99995m)])!.ShouldContain("four decimals");
        Participants.Problem([new("", 100m)]).ShouldNotBeNull();
        Participants.Problem([new(new string('R', 16), 100m)]).ShouldNotBeNull();
    }

    [Fact]
    public void ACession_IsSplitAcrossTheParticipants_AndThePartsTotalItExactly_REI004()
    {
        var cession = Cession.CalculateCession(Guid.CreateVersion7(), Risk(2_000_000m, 12_000m), QuotaShare([new("RE-1", 60m), new("RE-2", 40m)]), Rule, null, Now)
            .Value;
        (cession.CededSumInsured, cession.CededPremium).ShouldBe((1_400_000m, 8_400m), "the cession itself is calculated as before");
        cession.Participants.Select(p => (p.Sequence, p.Reinsurer, p.SharePct, p.CededSumInsured, p.CededPremium, p.Currency, p.CessionId))
            .ShouldBe([(1, "RE-1", 60m, 840_000m, 5_040m, "ZAR", cession.Id), (2, "RE-2", 40m, 560_000m, 3_360m, "ZAR", cession.Id)]);
        cession.Shares.ShouldBe([new ParticipantShare("RE-1", 60m), new ParticipantShare("RE-2", 40m)]);
    }

    [Fact]
    public void ATreatyWithOneReinsurerAt100Percent_CedesTheSameAmountsAsBefore_AllToIt_REI004()
    {
        var cession = Cession.CalculateCession(Guid.CreateVersion7(), Risk(2_000_000m, 12_000m), QuotaShare([new("RE-1", 100m)]), Rule, null, Now).Value;
        (cession.CededShare, cession.CededSumInsured, cession.CededPremium).ShouldBe((0.7m, 1_400_000m, 8_400m));
        cession.Participants.Select(p => (p.Reinsurer, p.CededSumInsured, p.CededPremium)).ShouldBe([("RE-1", 1_400_000m, 8_400m)]);
        cession.DomainEvents.OfType<CessionCalculated>().Single().CededPremium.ShouldBe(8_400m, "the event is unchanged");
    }

    [Fact]
    public void ATreatyWhoseParticipantsDontTotal100Percent_IsNotApplied_REI004()
    {
        var risk = Risk(2_000_000m, 12_000m);
        Cession.CalculateCession(Guid.CreateVersion7(), risk, QuotaShare([new("RE-1", 60m)]), Rule, null, Now).Error!.Code
            .ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        Cession.CalculateCession(Guid.CreateVersion7(), risk, QuotaShare([]), Rule, null, Now).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ReinsuranceRecovery.Occurrence(Guid.CreateVersion7(), Claim(400_000m),
                new TreatyTerms("XL-2027", 1, TreatyTypes.ExcessOfLoss, "250000", 1_000_000m, new(2027, 1, 1), new(2027, 12, 31), [new("RE-1", 50m)]), "CLAIM:C-1",
                [(Layer(150_000m), 150_000m)])
            .Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
    }

    [Fact]
    public void TheRemainderCents_GoToTheLargestRemainders_TheEarlierListedFirstOnATie_SoThePartsTotalTheWhole_REI004()
    {
        // 100.00 in thirds: 33.33 each, and the cent left goes to the third participant, whose exact part (33.334) lost most.
        Participants.Split(100m, [new("RE-1", 33.3333m), new("RE-2", 33.3333m), new("RE-3", 33.3334m)]).ShouldBe([33.33m, 33.33m, 33.34m]);

        // An even split of an odd cent: the tie goes to the lead.
        Participants.Split(0.01m, [new("RE-1", 50m), new("RE-2", 50m)]).ShouldBe([0.01m, 0m]);
        Participants.Split(0.03m, [new("RE-1", 50m), new("RE-2", 50m)]).ShouldBe([0.02m, 0.01m]);

        // Never negative, and always the whole, however small the amount and however many participants.
        var many = Enumerable.Range(1, 7).Select(i => new ParticipantShare($"RE-{i}", i == 7 ? 100m - (6 * 14.2857m) : 14.2857m)).ToList();
        foreach (var amount in new[] { 0m, 0.01m, 0.02m, 0.05m, 1m, 999_999.99m, 1_234_567.89m })
        {
            var parts = Participants.Split(amount, many);
            parts.Sum().ShouldBe(amount);
            parts.ShouldAllBe(p => p >= 0 && decimal.Round(p, 2) == p);
        }
    }

    [Fact]
    public void AProportionalRecovery_IsSplitByTheSharesItsCessionWasSplitBy_REI004()
    {
        var cession = Cession.CalculateCession(Guid.CreateVersion7(), Risk(2_000_000m, 12_000m),
            QuotaShare([new("RE-1", 50m), new("RE-2", 30m), new("RE-3", 20m)]), Rule, null, Now).Value;
        var recovery = ReinsuranceRecovery.Proportional(Guid.CreateVersion7(), Claim(100_000.03m), cession.Id, cession.TreatyCode, cession.CededShare, cession.Shares)
            .Value;
        recovery.Recoverable.ShouldBe(70_000.02m);
        recovery.Participants.Select(p => (p.Sequence, p.Reinsurer, p.SharePct, p.Recoverable, p.RecoveryId))
            .ShouldBe([(1, "RE-1", 50m, 35_000.01m, recovery.Id), (2, "RE-2", 30m, 21_000.01m, recovery.Id), (3, "RE-3", 20m, 14_000.00m, recovery.Id)]);

        // Its lifecycle is the treaty's, as before: billed and settled whole.
        recovery.BillRecovery(Start, Now).IsSuccess.ShouldBeTrue();
        recovery.SettleRecovery(70_000.02m, Start, Now).IsSuccess.ShouldBeTrue();
        recovery.Participants.Sum(p => p.Recoverable).ShouldBe(70_000.02m);
    }

    [Fact]
    public void ARecoveryOnACessionWithNoKnownShares_IsUnsplit_AsBefore_REI004()
    {
        var recovery = ReinsuranceRecovery.Proportional(Guid.CreateVersion7(), Claim(100_000m), Guid.CreateVersion7(), "QS-2027", 0.7m, []).Value;
        (recovery.Recoverable, recovery.Participants.Count).ShouldBe((70_000m, 0));
    }

    [Fact]
    public void AnExcessOfLossRecovery_IsSplitAcrossTheTreatysParticipants_REI004()
    {
        var excess = new TreatyTerms("XL-2027", 1, TreatyTypes.ExcessOfLoss, "250000", 1_000_000m, new(2027, 1, 1), new(2027, 12, 31),
            [new("RE-1", 70m), new("RE-2", 30m)]);
        var recovery = ReinsuranceRecovery.Occurrence(Guid.CreateVersion7(), Claim(400_000m), excess, "CLAIM:C-1", [(Layer(150_000m), 150_000m)]).Value;
        recovery.Participants.Select(p => (p.Reinsurer, p.Recoverable)).ShouldBe([("RE-1", 105_000m), ("RE-2", 45_000m)]);
        excess.LeadReinsurer.ShouldBe("RE-1");
    }

    [Fact]
    public void AFacultativeCession_GoesWhollyToTheArrangementsReinsurer_REI004()
    {
        var cession = Cession.CalculateFacultative(Guid.CreateVersion7(), Risk(2_000_000m, 12_000m), new FacultativeArrangement("FAC-1", 3, "GP-1", "RE-FAC", 40m), null,
            Now).Value;
        cession.Participants.Select(p => (p.Reinsurer, p.SharePct, p.CededSumInsured, p.CededPremium)).ShouldBe([("RE-FAC", 100m, 800_000m, 4_800m)]);
    }

    [Fact]
    public void ARecalculatedCession_IsSplitAfresh_AndTheSupersededOnesPartsStayAsTheyWere_REI002_REI004()
    {
        var risk = Risk(2_000_000m, 12_000m);
        var first = Cession.CalculateCession(Guid.CreateVersion7(), risk, QuotaShare([new("RE-1", 60m), new("RE-2", 40m)]), Rule, null, Now).Value;
        var second = Cession.CalculateCession(Guid.CreateVersion7(), risk with { SumInsured = 3_000_000m, Premium = 15_000m },
            QuotaShare([new("RE-1", 50m), new("RE-3", 50m)]), Rule, first, Now).Value;
        second.Participants.Select(p => (p.Reinsurer, p.CededPremium)).ShouldBe([("RE-1", 5_250m), ("RE-3", 5_250m)]);
        first.Participants.Select(p => (p.Reinsurer, p.CededPremium)).ShouldBe([("RE-1", 5_040m), ("RE-2", 3_360m)]);
    }

    /// <summary>An occurrence's recovery from one layer, with what is recoverable.</summary>
    private static LayerRecovery Layer(decimal recoverable)
    {
        var row = LayerRecovery.Start(Guid.CreateVersion7(), "XL-2027", 1, new TreatyLayer("XL-2027-L1", 1, 250_000m, 1_000_000m, null, 0m, "ZAR"), "CLAIM:C-1",
            new DateOnly(2027, 3, 1));
        row.Allocate(recoverable, DateTimeOffset.UnixEpoch);
        return row;
    }
}
