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
using Insys.General.Contracts;
using Insys.Reinsurance.Application;
using Insys.Reinsurance.Domain;

namespace Insys.Reinsurance.Tests;

/// <summary>
/// Co-insurance slice 4 (GEN-012, A-001 design note (c), OQ-229): Reinsurance cedes only the tenant's share of a co-insured General risk, and a policy
/// without an arrangement cedes exactly as before (GEN-014).
/// </summary>
public sealed class CoInsuranceCessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Start = new(2027, 1, 1);
    private static readonly TreatyTerms QuotaShare = new("QS-2027", 1, TreatyTypes.QuotaShare, "30", 5_000_000m, new(2027, 1, 1), new(2027, 12, 31), [new ParticipantShare("RE-1", 100m)]);
    private static readonly TreatyTerms Surplus = new("SUR-2027", 1, TreatyTypes.Surplus, "1000000", 4_000_000m, new(2027, 1, 1), new(2027, 12, 31), [new ParticipantShare("RE-1", 100m)]);
    private static readonly CessionRule Rule = new("CR-MOTOR", 1, "QS-2027", ["MOTOR"], AllocationBases.SumInsured);
    private static readonly FacultativeArrangement Facultative = new("FAC-1", 1, "GP-1", "RE-2", 40m);

    private static PolicyRisk Risk(decimal sumInsured, decimal premium) =>
        new("GENERAL", Guid.CreateVersion7(), "GP-1", "MOTOR", sumInsured, premium, "ZAR", Start, Start.AddYears(1).AddDays(-1));

    private static GeneralCoInsurance Leading(decimal ownSharePct, DateOnly? from = null, int sequence = 1) =>
        new(from ?? Start, CoInsuranceRoles.Lead, ownSharePct, [new GeneralCoInsurer(Guid.CreateVersion7(), CoInsuranceRoles.Follower, 100m - ownSharePct)], null, sequence);

    private static GeneralCoInsurance Following(decimal ownSharePct, DateOnly from, int sequence) =>
        new(from, CoInsuranceRoles.Follower, ownSharePct, [new GeneralCoInsurer(Guid.CreateVersion7(), CoInsuranceRoles.Lead, 100m - ownSharePct)], Guid.CreateVersion7(), sequence);

    [Fact]
    public void ACoInsuredRisk_CedesOnlyTheTenantsShareOfItsSumInsuredAndPremium_UnderAQuotaShare_GEN012()
    {
        var risk = CoInsuredRisks.OwnShare(Risk(100_000m, 3_050m), Leading(60m));
        (risk.SumInsured, risk.Premium).ShouldBe((60_000m, 1_830m), "the tenant's 60% share, as General's ShareOf works it out");

        var cession = Cession.CalculateCession(Guid.CreateVersion7(), risk, QuotaShare, Rule, null, Now).Value;
        (cession.GrossSumInsured, cession.GrossPremium, cession.CededShare, cession.CededSumInsured, cession.CededPremium)
            .ShouldBe((60_000m, 1_830m, 0.7m, 42_000m, 1_281m), "70% of the tenant's share is ceded; the followers' 40% is never ceded");
    }

    [Fact]
    public void ASurplusRetention_AppliesToTheTenantsShare_SoAShareWithinItCedesNothing_GEN012_OQ229()
    {
        var full = Risk(1_600_000m, 16_000m);
        Cession.CalculateCession(Guid.CreateVersion7(), full, Surplus, Rule with { TreatyCode = "SUR-2027" }, null, Now).Value.CededSumInsured.ShouldBe(600_000m);

        var half = CoInsuredRisks.OwnShare(full, Leading(50m));
        Cession.CalculateCession(Guid.CreateVersion7(), half, Surplus, Rule with { TreatyCode = "SUR-2027" }, null, Now).Error!.Code
            .ShouldBe(ReinsuranceErrorCodes.NothingCeded, "the tenant's 800,000 is within the 1,000,000 retention");

        var most = CoInsuredRisks.OwnShare(full, Leading(75m));
        var cession = Cession.CalculateCession(Guid.CreateVersion7(), most, Surplus, Rule with { TreatyCode = "SUR-2027" }, null, Now).Value;
        (cession.GrossSumInsured, cession.CededSumInsured, cession.CededShare, cession.CededPremium).ShouldBe((1_200_000m, 200_000.40m, 0.166667m, 2_000m));
    }

    [Fact]
    public void AFacultativeArrangement_CedesItsShareOfTheTenantsShare_GEN012_OQ229()
    {
        var cession = Cession.CalculateFacultative(Guid.CreateVersion7(), CoInsuredRisks.OwnShare(Risk(2_000_000m, 20_000m), Leading(60m)), Facultative, null, Now).Value;
        (cession.GrossSumInsured, cession.CededSumInsured, cession.CededPremium, cession.ArrangementCode).ShouldBe((1_200_000m, 480_000m, 4_800m, "FAC-1"));
    }

    [Fact]
    public void TheTenantsShare_IsEachFigureToTheCent_HalfAwayFromZero_AsGeneralsShareOf_OQ229()
    {
        var risk = CoInsuredRisks.OwnShare(Risk(100_000.01m, 3_050.05m), Leading(12.5m));
        (risk.SumInsured, risk.Premium).ShouldBe((12_500.00m, 381.26m));
        risk.Premium.ShouldBe(GeneralCoInsurance.ShareOf(3_050.05m, 12.5m));
    }

    [Fact]
    public void APolicyWithoutAnArrangement_CedesExactlyAsBefore_GEN014()
    {
        var risk = Risk(2_000_000m, 12_000m);
        CoInsuredRisks.OwnShare(risk, null).ShouldBeSameAs(risk, "100% own share: the risk is the policy's own figures");

        var before = Cession.CalculateCession(Guid.CreateVersion7(), risk, QuotaShare, Rule, null, Now).Value;
        var after = Cession.CalculateCession(Guid.CreateVersion7(), CoInsuredRisks.OwnShare(risk, null), QuotaShare, Rule, null, Now).Value;
        (after.GrossSumInsured, after.GrossPremium, after.CededShare, after.CededSumInsured, after.CededPremium)
            .ShouldBe((before.GrossSumInsured, before.GrossPremium, before.CededShare, before.CededSumInsured, before.CededPremium));
        (after.CededSumInsured, after.CededPremium).ShouldBe((1_400_000m, 8_400m));
    }

    [Fact]
    public void AShareChangedByEndorsement_IsReCededAsANewCessionSupersedingTheOld_WhichStaysAsItWas_GEN012_REI002()
    {
        var gross = Risk(100_000m, 3_050m);
        var issued = Cession.CalculateCession(Guid.CreateVersion7(), CoInsuredRisks.OwnShare(gross, Leading(60m)), QuotaShare, Rule, null, Now).Value;

        var endorsed = CoInsuredRisks.OwnShare(gross, Following(30m, Start.AddDays(30), 2));
        var recalculated = Cession.CalculateCession(Guid.CreateVersion7(), endorsed, QuotaShare, Rule, issued, Now).Value;
        (recalculated.SupersedesId, recalculated.GrossSumInsured, recalculated.CededSumInsured, recalculated.CededPremium).ShouldBe((issued.Id, 30_000m, 21_000m, 640.50m));
        recalculated.DomainEvents.OfType<CessionCalculated>().Single().PremiumChange.ShouldBe(640.50m - 1_281m, "the change from the superseded cession");
        (issued.GrossSumInsured, issued.CededSumInsured, issued.CededPremium).ShouldBe((60_000m, 42_000m, 1_281m), "the superseded cession is never changed");
    }
}
