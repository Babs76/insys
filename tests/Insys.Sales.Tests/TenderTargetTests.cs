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

public sealed class TenderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 1);

    private static Tender Open(DateOnly? closingOn = null, params DateOnly[] reminders) =>
        Tender.Record(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "GEN-MOTOR", " RFP-7 ", closingOn ?? Today.AddDays(30), reminders, Today, Now).Value;

    [Fact]
    public void ATender_RecordsItsClosingDate_AndItsRemindersInOrder_SAL006()
    {
        var tender = Open(Today.AddDays(30), Today.AddDays(20), Today.AddDays(10), Today.AddDays(20));

        tender.ClosingOn.ShouldBe(Today.AddDays(30));
        tender.ReminderDates.ShouldBe([Today.AddDays(10), Today.AddDays(20)], "in order, once each");
        tender.TenderReference.ShouldBe("RFP-7");
        tender.IsOpen.ShouldBeTrue();
        tender.DomainEvents.OfType<TenderRecorded>().Single().ReminderDates.Count.ShouldBe(2);
    }

    [Fact]
    public void ATendersDates_AreAClosingDateNotPast_AndRemindersFromTodayToTheClosingDate_SAL006()
    {
        Tender.Record(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "GEN-MOTOR", null, Today.AddDays(-1), [], Today, Now)
            .Error!.Code.ShouldBe(SalesErrorCodes.TenderDatesInvalid, "closing before today");
        Tender.Record(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "GEN-MOTOR", null, Today.AddDays(5), [Today.AddDays(6)], Today, Now)
            .Error!.Code.ShouldBe(SalesErrorCodes.TenderDatesInvalid, "a reminder after closing");
        Tender.Record(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "GEN-MOTOR", null, Today.AddDays(5), [Today.AddDays(-1)], Today, Now)
            .Error!.Code.ShouldBe(SalesErrorCodes.TenderDatesInvalid, "a reminder before today");
        Tender.Record(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "GEN-MOTOR", null, Today, [Today], Today, Now).IsSuccess
            .ShouldBeTrue("closing and reminding today");
    }

    [Fact]
    public void AReminder_IsDueFromItsDate_UntilTheTenderClosesOrHasAnOutcome_SAL006()
    {
        var tender = Open(Today.AddDays(30), Today.AddDays(10), Today.AddDays(20));

        tender.ReminderDue(Today.AddDays(9)).ShouldBeFalse();
        tender.NextReminder(Today.AddDays(9)).ShouldBe(Today.AddDays(10));
        tender.ReminderDue(Today.AddDays(10)).ShouldBeTrue();
        tender.NextReminder(Today.AddDays(10)).ShouldBe(Today.AddDays(20));
        tender.ReminderDue(Today.AddDays(30)).ShouldBeTrue("due on the closing date too");
        tender.ReminderDue(Today.AddDays(31)).ShouldBeFalse("the closing date has passed");

        tender.RecordOutcome(TenderOutcomes.Withdrawn, Today.AddDays(12), Now).IsSuccess.ShouldBeTrue();
        tender.ReminderDue(Today.AddDays(12)).ShouldBeFalse("a tender with an outcome reminds no one");
        tender.NextReminder(Today.AddDays(12)).ShouldBeNull();
    }

    [Fact]
    public void AnOutcome_ClosesTheTender_SoNeitherItsDatesNorItsOutcomeChange_SAL006()
    {
        var tender = Open();

        tender.RecordOutcome("MAYBE", Today, Now).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        tender.RecordOutcome(TenderOutcomes.Won, Today, Now).IsSuccess.ShouldBeTrue();
        (tender.Outcome, tender.OutcomeOn, tender.IsOpen).ShouldBe((TenderOutcomes.Won, (DateOnly?)Today, false));
        tender.DomainEvents.OfType<TenderOutcomeRecorded>().Single().Outcome.ShouldBe("WON");

        tender.RecordOutcome(TenderOutcomes.Lost, Today, Now).Error!.Code.ShouldBe(SalesErrorCodes.TenderClosed);
        tender.Reschedule(Today.AddDays(40), [], Today, Now).Error!.Code.ShouldBe(SalesErrorCodes.TenderClosed);
    }

    [Fact]
    public void AnOpenTender_IsRescheduled_AndTheRemindersGivenReplaceItsReminders_SAL006()
    {
        var tender = Open(Today.AddDays(30), Today.AddDays(10));

        tender.Reschedule(Today.AddDays(45), [Today.AddDays(40)], Today, Now).IsSuccess.ShouldBeTrue();
        (tender.ClosingOn, tender.ReminderDates.Single()).ShouldBe((Today.AddDays(45), Today.AddDays(40)));
        tender.DomainEvents.OfType<TenderRescheduled>().Count().ShouldBe(1);

        tender.Reschedule(Today.AddDays(45), [Today.AddDays(40)], Today, Now).IsSuccess.ShouldBeTrue();
        tender.DomainEvents.OfType<TenderRescheduled>().Count().ShouldBe(1, "no change, no event");
        tender.Reschedule(Today.AddDays(20), [Today.AddDays(40)], Today, Now).Error!.Code.ShouldBe(SalesErrorCodes.TenderDatesInvalid);
        tender.ClosingOn.ShouldBe(Today.AddDays(45), "a refused change changes nothing");
    }
}

public sealed class TargetTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Start = new(2027, 1, 1);
    private static readonly DateOnly End = new(2027, 3, 31);
    private static readonly TargetDimensions ByBranch = new("BR-NORTH", BusinessUnits.General, "MOTOR", null);

    [Fact]
    public void ATarget_IsAnAmountInItsCurrency_ForAPeriod_ByItsDimensions_SAL007()
    {
        var target = Target.Set(Guid.CreateVersion7(), ByBranch, Start, End, Money.Of(250_000.50m, "ZAR"), Now).Value;

        target.Dimensions.ShouldBe(ByBranch);
        (target.PeriodStart, target.PeriodEnd, target.Amount, target.Currency).ShouldBe((Start, End, 250_000.50m, "ZAR"));
        target.Amount.ShouldBeOfType<decimal>("DBA-012: money is decimal");
        target.DomainEvents.OfType<TargetSet>().Single().BranchCode.ShouldBe("BR-NORTH");
    }

    [Fact]
    public void ATarget_HasAPositiveAmount_APeriodInOrder_AndAKnownBusinessUnit_SAL007()
    {
        Target.Set(Guid.CreateVersion7(), ByBranch, End, Start, Money.Of(1m, "ZAR"), Now).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        Target.Set(Guid.CreateVersion7(), ByBranch, Start, End, Money.Of(0m, "ZAR"), Now).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        Target.Set(Guid.CreateVersion7(), ByBranch with { BusinessUnit = "MARINE" }, Start, End, Money.Of(1m, "ZAR"), Now).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        Target.Set(Guid.CreateVersion7(), new TargetDimensions(null, null, null, null), Start, Start, Money.Of(1m, "ZAR"), Now).IsSuccess
            .ShouldBeTrue("every dimension is optional, and a period may be one day");
    }

    [Fact]
    public void ATargetsAmount_IsAmendedInItsOwnCurrency_SAL007()
    {
        var target = Target.Set(Guid.CreateVersion7(), ByBranch, Start, End, Money.Of(100m, "ZAR"), Now).Value;

        target.Amend(Money.Of(150m, "USD"), Now).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        target.Amend(Money.Of(150m, "ZAR"), Now).IsSuccess.ShouldBeTrue();
        target.Amount.ShouldBe(150m);
        var amended = target.DomainEvents.OfType<TargetAmended>().Single();
        (amended.PreviousAmount, amended.Amount).ShouldBe((100m, 150m));
    }

    [Fact]
    public void ATarget_IsComparedWithActualProduction_AsVarianceAndPercentageAchieved_SAL007()
    {
        var target = Target.Set(Guid.CreateVersion7(), ByBranch, Start, End, Money.Of(300m, "ZAR"), Now).Value;

        target.Compare(100m).ShouldBe(new TargetComparison(100m, -200m, 33.33m));
        target.Compare(450m).ShouldBe(new TargetComparison(450m, 150m, 150m));
        target.Compare(0m).ShouldBe(new TargetComparison(0m, -300m, 0m));
    }

    [Fact]
    public void AChangeInProduction_KeepsTheDimensionsOfThePolicysIssue_SAL007()
    {
        var officer = Guid.CreateVersion7();
        var issued = ProductionEntry.Issued(Guid.CreateVersion7(), BusinessUnits.General, Guid.CreateVersion7(), "GP-1", "GEN-MOTOR", "MOTOR", "BR-NORTH", officer, Start,
            Money.Of(1_200m, "ZAR"));
        var cancelled = ProductionEntry.Change(Guid.CreateVersion7(), ProductionEntryKinds.Cancelled, issued, End, -300m);

        (cancelled.BusinessUnit, cancelled.ClassCode, cancelled.OrgNodeCode, cancelled.SalesOfficerUserId, cancelled.Currency)
            .ShouldBe((BusinessUnits.General, "MOTOR", "BR-NORTH", (Guid?)officer, "ZAR"));
        (cancelled.EntryKind, cancelled.ProducedOn, cancelled.Amount).ShouldBe((ProductionEntryKinds.Cancelled, End, -300m));
    }
}
