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

public sealed class OpportunityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 12, 1);
    private static readonly PipelineStage Lead = new("LEAD", 1, PipelineStageKind.Open);
    private static readonly PipelineStage Qualified = new("QUALIFIED", 2, PipelineStageKind.Open);
    private static readonly PipelineStage Quoted = new("QUOTED", 3, PipelineStageKind.Quotation);
    private static readonly PipelineStage Won = new("WON", 4, PipelineStageKind.Won);
    private static readonly PipelineStage Lost = new("LOST", 5, PipelineStageKind.Lost);

    private static Opportunity Open(PipelineStage? first = null) =>
        Opportunity.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "LIF-TERM", Money.Of(12_500.50m, "ZAR"), first ?? Lead, Guid.CreateVersion7(), "CORPORATE", Now, Day).Value;

    [Fact]
    public void AnOpportunity_StartsAtAnOpenStage_AndRecordsIt_SAL002()
    {
        var opportunity = Open();

        opportunity.StageCode.ShouldBe("LEAD");
        opportunity.Stages.Single().EnteredOn.ShouldBe(Day);
        opportunity.DomainEvents.OfType<OpportunityCreated>().Single().StageCode.ShouldBe("LEAD");
        Opportunity.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "LIF-TERM", Money.Of(1m, "ZAR"), Quoted, Guid.CreateVersion7(), null, Now, Day)
            .Error!.Code.ShouldBe(SalesErrorCodes.NoOpenStage);
    }

    [Fact]
    public void AnOpenOpportunity_MovesToAnyOtherStage_AndEachMoveIsRecorded_SAL002()
    {
        var opportunity = Open();

        opportunity.MoveTo(Quoted, null, Now.AddDays(3), Day.AddDays(3)).IsSuccess.ShouldBeTrue();
        opportunity.MoveTo(Qualified, null, Now.AddDays(4), Day.AddDays(4)).IsSuccess.ShouldBeTrue("back to an earlier open stage too");
        opportunity.MoveTo(Qualified, null, Now.AddDays(5), Day.AddDays(5)).Error!.Code.ShouldBe(SalesErrorCodes.StageUnchanged);

        opportunity.Stages.Select(s => s.StageCode).ShouldBe(["LEAD", "QUOTED", "QUALIFIED"]);
        opportunity.DomainEvents.OfType<OpportunityStageChanged>().Select(e => $"{e.FromStageCode}>{e.ToStageCode}").ShouldBe(["LEAD>QUOTED", "QUOTED>QUALIFIED"]);
    }

    [Fact]
    public void AWonOpportunity_IsClosed_AndRaisesWon_SAL002()
    {
        var opportunity = Open();

        opportunity.MoveTo(Won, null, Now, Day).IsSuccess.ShouldBeTrue();

        opportunity.IsClosed.ShouldBeTrue();
        opportunity.DomainEvents.OfType<OpportunityWon>().Single().ExpectedPremium.ShouldBe(12_500.50m);
        opportunity.MoveTo(Qualified, null, Now, Day).Error!.Code.ShouldBe(SalesErrorCodes.OpportunityClosed);
    }

    [Fact]
    public void ALostStage_NeedsALostReason_AndRecordsIt_SAL004()
    {
        var opportunity = Open();

        opportunity.MoveTo(Lost, null, Now, Day).Error!.Code.ShouldBe(SalesErrorCodes.LostReasonRequired);
        opportunity.MoveTo(Lost, "  ", Now, Day).Error!.Code.ShouldBe(SalesErrorCodes.LostReasonRequired);
        opportunity.StageCode.ShouldBe("LEAD", "a refused move changes nothing");
        opportunity.Stages.Count.ShouldBe(1);

        opportunity.MoveTo(Lost, "PRICE", Now, Day).IsSuccess.ShouldBeTrue();
        opportunity.LostReasonCode.ShouldBe("PRICE");
        opportunity.DomainEvents.OfType<OpportunityLost>().Single().LostReasonCode.ShouldBe("PRICE");
        opportunity.MoveTo(Qualified, null, Now, Day).Error!.Code.ShouldBe(SalesErrorCodes.OpportunityClosed);
    }

    [Fact]
    public void ALostReason_IsGivenOnlyForALostStage_SAL004()
    {
        var opportunity = Open();

        opportunity.MoveTo(Qualified, "PRICE", Now, Day).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        opportunity.LostReasonCode.ShouldBeNull();
    }

    [Fact]
    public void DaysInEachStage_CountFromTheBusinessDateEntered_ToTheNextStagesOrToday_SAL002()
    {
        var opportunity = Open();
        opportunity.MoveTo(Qualified, null, Now.AddDays(3), Day.AddDays(3));
        opportunity.MoveTo(Quoted, null, Now.AddDays(10), Day.AddDays(10));

        var days = opportunity.DaysInStages(Day.AddDays(14));

        days.Select(d => (d.StageCode, d.Days)).ShouldBe([("LEAD", 3), ("QUALIFIED", 7), ("QUOTED", 4)]);
        days[0].LeftOn.ShouldBe(Day.AddDays(3));
        days[^1].LeftOn.ShouldBeNull("the current stage counts to today");
    }

    [Fact]
    public void DaysInStage_UseTheBusinessDate_NotTheInstant_SAL002()
    {
        // Entered late on one business date and moved early the next: one day, whatever the hours between.
        var opportunity = Open();
        opportunity.MoveTo(Qualified, null, Now.AddHours(2), Day.AddDays(1));

        opportunity.DaysInStages(Day.AddDays(1)).Select(d => d.Days).ShouldBe([1, 0]);
        opportunity.DaysInStages(Day.AddDays(-1)).Last().Days.ShouldBe(0, "never negative");
    }

    [Fact]
    public void TheExpectedPremium_IsADecimalAmountWithItsCurrency_DBA012()
    {
        var opportunity = Open();

        opportunity.ExpectedPremium.ShouldBeOfType<decimal>();
        opportunity.ExpectedPremium.ShouldBe(12_500.50m);
        opportunity.Currency.ShouldBe("ZAR");
        opportunity.Premium.ShouldBe(Money.Of(12_500.50m, "ZAR"));
        typeof(Opportunity).GetProperties().Where(p => p.PropertyType == typeof(double) || p.PropertyType == typeof(float)).ShouldBeEmpty();
        Should.Throw<ArgumentException>(() => Money.Of(1m, "zar"));
        Opportunity.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "LIF-TERM", Money.Of(-1m, "ZAR"), Lead, Guid.CreateVersion7(), null, Now, Day)
            .Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void AnOpportunity_IsAssignedAndReassigned_EvenOnceClosed_SAL003()
    {
        var opportunity = Open();
        var officer = Guid.CreateVersion7();
        opportunity.MoveTo(Won, null, Now, Day);

        opportunity.Assign(officer, null).IsSuccess.ShouldBeTrue();

        (opportunity.OwnerUserId, opportunity.TeamCode).ShouldBe((officer, (string?)null));
        opportunity.HasChanges.ShouldBeTrue();
    }

    [Fact]
    public void AProspect_IsAssignedAndReassigned_SAL003()
    {
        var prospect = Prospect.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "REFERRAL", "DIRECT", Guid.CreateVersion7(), null);
        var officer = Guid.CreateVersion7();

        prospect.Assign(officer, "CORPORATE").IsSuccess.ShouldBeTrue();

        (prospect.OwnerUserId, prospect.TeamCode).ShouldBe((officer, "CORPORATE"));
    }
}
