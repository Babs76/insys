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
/// REI-005, REI-006, REI-010 (A-001; OQ-231 slice 2; Ade's decisions record of 2 January 2027): excess of loss recovers per occurrence and layer, on the
/// ultimate net loss the treaty's flags define, within each layer's aggregate deductible and annual aggregate limit; no platform default for the terms.
/// </summary>
public sealed class ExcessOfLossTests
{
    private static readonly NetLossTerms None = new(false, false, false);
    private static readonly ReinstatementTerms NoReinstatement = new(0, [], false, null);
    private static readonly TreatyLayer First = new("XL-L1", 1, 1_000_000m, 2_000_000m, null, 0m, "ZAR", NoReinstatement);
    private static readonly TreatyLayer Second = new("XL-L2", 2, 3_000_000m, 5_000_000m, null, 0m, "ZAR", NoReinstatement);

    private static OccurrenceClaim Claim(string number, decimal indemnity, decimal expenses = 0m, decimal salvage = 0m, decimal facultative = 0m, decimal share = 100m) =>
        new(number, new DateOnly(2027, 3, 1), indemnity, expenses, salvage, facultative, share);

    private static TreatyTerms Treaty(NetLossTerms? netLoss) =>
        new("XL-2027", 1, TreatyTypes.ExcessOfLoss, "0", 0m, new(2027, 1, 1), new(2027, 12, 31), [new ParticipantShare("RE-1", 100m)], netLoss);

    [Fact]
    public void ClaimsSharingAnEventCode_AreOneOccurrence_AndRecoverOncePerLayer_REI005()
    {
        // Two claims of one storm, 600 000.00 and 700 000.00: one occurrence of 1 300 000.00, the retention applied once.
        var storm = ExcessOfLoss.Occurrence(ExcessOfLoss.OccurrenceKey("STORM-1", "C-1"), "STORM-1", [Claim("C-1", 600_000m), Claim("C-2", 700_000m)], None);
        storm.UltimateNetLoss.ShouldBe(1_300_000m);
        ExcessOfLoss.LayerLoss(storm.UltimateNetLoss, First).ShouldBe(300_000m);
        ExcessOfLoss.LayerLoss(storm.UltimateNetLoss, Second).ShouldBe(0m);

        // The same two claims as their own occurrences each stay within the first layer's retention.
        ExcessOfLoss.LayerLoss(ExcessOfLoss.Occurrence("CLAIM:C-1", null, [Claim("C-1", 600_000m)], None).UltimateNetLoss, First).ShouldBe(0m);
        ExcessOfLoss.LayerLoss(ExcessOfLoss.Occurrence("CLAIM:C-2", null, [Claim("C-2", 700_000m)], None).UltimateNetLoss, First).ShouldBe(0m);

        // A large occurrence goes through both layers, each at most its limit per occurrence.
        var large = ExcessOfLoss.Occurrence("EVENT:STORM-2", "STORM-2", [Claim("C-3", 4_500_000.55m), Claim("C-4", 5_000_000m)], None);
        ExcessOfLoss.LayerLoss(large.UltimateNetLoss, First).ShouldBe(2_000_000m);
        ExcessOfLoss.LayerLoss(large.UltimateNetLoss, Second).ShouldBe(5_000_000m);
        ExcessOfLoss.LayerLoss(5_500_000.55m, Second).ShouldBe(2_500_000.55m);
    }

    [Fact]
    public void AClaimWithNoEventCode_IsItsOwnOccurrence_REI005()
    {
        ExcessOfLoss.OccurrenceKey(null, "GEN-00000001").ShouldBe("CLAIM:GEN-00000001");
        ExcessOfLoss.OccurrenceKey(" ", "GEN-00000001").ShouldBe("CLAIM:GEN-00000001");
        ExcessOfLoss.OccurrenceKey("CAT-2027-003", "GEN-00000001").ShouldBe("EVENT:CAT-2027-003");
        ExcessOfLoss.OccurrenceKey("CAT-2027-003", "GEN-00000002").ShouldBe(ExcessOfLoss.OccurrenceKey("CAT-2027-003", "GEN-00000001"));
    }

    [Theory]
    [InlineData(false, false, false, "600000.01")] // 60% of 1 000 000.01 is 600 000.006: 600 000.01
    [InlineData(false, false, true, "630000.01")] // expenses included: 60% of 1 050 000.01
    [InlineData(false, true, false, "582000.01")] // salvage and subrogation deducted: 60% of 970 000.01
    [InlineData(true, false, false, "500000.01")] // facultative deducted, already on the tenant's share
    [InlineData(true, true, true, "512000.01")] // all three: 60% of 1 020 000.01, less 100 000.00
    public void EachNetLossFlag_ChangesTheUltimateNetLoss_AsStated_AndCoInsurersSharesAreAlwaysDeducted_REI010(bool facultative, bool salvage, bool expenses,
        string expected)
    {
        var claim = Claim("C-1", 1_000_000.01m, expenses: 50_000m, salvage: 30_000m, facultative: 100_000m, share: 60m);
        ExcessOfLoss.NetLoss(claim, new NetLossTerms(facultative, salvage, expenses)).ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ANetLoss_IsNeverBelowZero_REI010() =>
        ExcessOfLoss.NetLoss(Claim("C-1", 10_000m, salvage: 30_000m, facultative: 5_000m), new NetLossTerms(true, true, false)).ShouldBe(0m);

    [Fact]
    public void ALayersRecoveries_StopAtItsAggregateLimit_AfterItsAggregateDeductible_InTheOrderTheOccurrencesHappened_REI006()
    {
        var layer = new TreatyLayer("XL-L1", 1, 100m, 500m, 600m, 200m, "ZAR");
        // 300 then 500 then 500: the first 200 is the tenant's, then 100 and 500 recover, and the aggregate of 600 is reached.
        ExcessOfLoss.Allocate(layer, [300m, 500m, 500m]).ShouldBe([100m, 500m, 0m]);
        ExcessOfLoss.Allocate(layer with { AggregateLimit = null }, [300m, 500m, 500m]).ShouldBe([100m, 500m, 500m]);
        ExcessOfLoss.Allocate(layer with { AggregateDeductible = 0m }, [150.25m, 0m, 500m]).ShouldBe([150.25m, 0m, 449.75m]);
    }

    [Fact]
    public void ATreatyWithoutItsNetLossFlagsOrLayers_CantRecover_ThereIsNoPlatformDefault_A3_REI010()
    {
        ExcessOfLoss.Terms(Treaty(null), [First]).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ExcessOfLoss.Terms(Treaty(None), []).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ExcessOfLoss.Terms(Treaty(None), [First, First with { LayerCode = "XL-L1B" }]).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ExcessOfLoss.Terms(Treaty(None), [First, Second with { Currency = "USD" }]).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ExcessOfLoss.Terms(Treaty(None) with { Type = TreatyTypes.QuotaShare }, [First]).Error!.Code.ShouldBe(ReinsuranceErrorCodes.TreatyNotSupported);
        ExcessOfLoss.Terms(Treaty(None), [Second, First]).Value.Layers.Select(l => l.LayerNo).ShouldBe([1, 2]);
    }

    [Fact]
    public void AnOccurrencesRecovery_TakesEachLayersPart_AndIsSplitAcrossTheParticipants_REI005_REI004()
    {
        var treaty = Treaty(None) with { Participants = [new("RE-1", 70m), new("RE-2", 30m)] };
        var (one, two) = (Row(First, 300_000.01m), Row(Second, 0.02m));
        var claim = new SettledClaim("GENERAL", Guid.CreateVersion7(), "C-2", Guid.CreateVersion7(), 700_000m, "ZAR");
        var recovery = ReinsuranceRecovery.Occurrence(Guid.CreateVersion7(), claim, treaty, "EVENT:STORM-1", [(one, one.ToIdentify), (two, two.ToIdentify)]).Value;

        recovery.Recoverable.ShouldBe(300_000.03m);
        recovery.OccurrenceKey.ShouldBe("EVENT:STORM-1");
        recovery.Layers.Select(l => (l.LayerCode, l.Amount)).ShouldBe([("XL-L1", 300_000.01m), ("XL-L2", 0.02m)]);
        recovery.Participants.Select(p => (p.Reinsurer, p.Recoverable)).ShouldBe([("RE-1", 210_000.02m), ("RE-2", 90_000.01m)]);
        (one.ToIdentify, two.ToIdentify).ShouldBe((0m, 0m), "once identified, the layers recover nothing more for the occurrence");

        one.Allocate(250_000m, DateTimeOffset.UnixEpoch);
        (one.ToIdentify, one.OverRecovered).ShouldBe((0m, 50_000.01m), "a lower recalculation shows what was identified beyond it, and changes no recovery");
    }

    private static LayerRecovery Row(TreatyLayer layer, decimal recoverable)
    {
        var row = LayerRecovery.Start(Guid.CreateVersion7(), "XL-2027", 1, layer, "EVENT:STORM-1", new DateOnly(2027, 3, 1));
        row.Allocate(recoverable, DateTimeOffset.UnixEpoch);
        return row;
    }
}
