/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Sales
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

namespace Insys.Sales.Domain;

/// <summary>A tender's outcome once known (SAL-006). TODO(spec): the outcomes are a fixed list until the tenant's own are asked for (OQ-226 item 2).</summary>
public static class TenderOutcomes
{
    public const string Won = "WON";
    public const string Lost = "LOST";

    /// <summary>The tenant withdrew its bid, or didn't bid.</summary>
    public const string Withdrawn = "WITHDRAWN";

    /// <summary>The issuer cancelled the tender.</summary>
    public const string Cancelled = "CANCELLED";

    public static readonly IReadOnlyList<string> All = [Won, Lost, Withdrawn, Cancelled];
}

/// <summary>The business units a target is set by (SAL-007): the lines of the product taxonomy (OQ-226 item 4).</summary>
public static class BusinessUnits
{
    public const string Life = "LIFE";
    public const string General = "GENERAL";
    public const string Health = "HEALTH";

    public static readonly IReadOnlyList<string> All = [Life, General, Health];
}

public sealed record TenderRecorded(Guid TenderId, Guid OpportunityId, Guid PartyId, string ProductCode, string? TenderReference, DateOnly ClosingOn,
    IReadOnlyList<DateOnly> ReminderDates, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record TenderRescheduled(Guid TenderId, Guid OpportunityId, DateOnly ClosingOn, IReadOnlyList<DateOnly> ReminderDates, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record TenderOutcomeRecorded(Guid TenderId, Guid OpportunityId, string Outcome, DateOnly OutcomeOn, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The Tender aggregate (sales.tender; SAL-006): a tender or bid for an opportunity, with its closing date, the business dates its reminders fall due on,
/// and its outcome. Until the outcome is recorded it is open, and its dates may change; then it is closed.
/// </summary>
public sealed class Tender : AggregateRoot<Guid>
{
    public const int MaxReminders = 20;

    private Tender()
    {
    }

    public Guid OpportunityId { get; private set; }

    public Guid PartyId { get; private set; }

    public string ProductCode { get; private set; } = "";

    /// <summary>The issuer's reference for the tender, when known.</summary>
    public string? TenderReference { get; private set; }

    public DateOnly ClosingOn { get; private set; }

    /// <summary>The business dates reminders fall due on, in order, each on or before <see cref="ClosingOn"/>.</summary>
    public List<DateOnly> ReminderDates { get; private set; } = [];

    public string? Outcome { get; private set; }

    public DateOnly? OutcomeOn { get; private set; }

    public bool IsOpen => Outcome is null;

    /// <summary>Command RecordTender: for an open opportunity, whose party and product the caller passes.</summary>
    public static Result<Tender> Record(Guid id, Guid opportunityId, Guid partyId, string productCode, string? tenderReference, DateOnly closingOn,
        IEnumerable<DateOnly> reminderDates, DateOnly today, DateTimeOffset now)
    {
        var reminders = Dates(closingOn, reminderDates, today);
        if (reminders.IsFailure)
        {
            return reminders.Error;
        }

        var tender = new Tender
        {
            Id = Guard.NotEmpty(id), OpportunityId = Guard.NotEmpty(opportunityId), PartyId = Guard.NotEmpty(partyId), ProductCode = Guard.MaxLength(productCode, 20),
            TenderReference = string.IsNullOrWhiteSpace(tenderReference) ? null : Guard.MaxLength(tenderReference.Trim(), 60), ClosingOn = closingOn,
            ReminderDates = reminders.Value,
        };
        tender.Raise(new TenderRecorded(tender.Id, opportunityId, partyId, tender.ProductCode, tender.TenderReference, closingOn, tender.ReminderDates, now));
        return tender;
    }

    /// <summary>Command RescheduleTender: a new closing date and reminder dates, while the tender is open.</summary>
    public Result Reschedule(DateOnly closingOn, IEnumerable<DateOnly> reminderDates, DateOnly today, DateTimeOffset now)
    {
        if (!IsOpen)
        {
            return Error.Conflict(SalesErrorCodes.TenderClosed, $"The tender's outcome, {Outcome}, is recorded.");
        }

        var reminders = Dates(closingOn, reminderDates, today);
        if (reminders.IsFailure)
        {
            return reminders.Error;
        }

        if (closingOn == ClosingOn && reminders.Value.SequenceEqual(ReminderDates))
        {
            return Result.Success();
        }

        ClosingOn = closingOn;
        ReminderDates = reminders.Value;
        Raise(new TenderRescheduled(Id, OpportunityId, closingOn, ReminderDates, now));
        return Result.Success();
    }

    /// <summary>
    /// Command RecordTenderOutcome: WON, LOST, WITHDRAWN or CANCELLED, on today's business date; the tender is then closed.
    /// TODO(spec): an outcome may be recorded before the closing date, and it doesn't move the linked opportunity (OQ-226 item 2).
    /// </summary>
    public Result RecordOutcome(string outcome, DateOnly today, DateTimeOffset now)
    {
        if (!TenderOutcomes.All.Contains(outcome))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The outcome is WON, LOST, WITHDRAWN or CANCELLED.");
        }

        if (!IsOpen)
        {
            return Error.Conflict(SalesErrorCodes.TenderClosed, $"The tender's outcome, {Outcome}, is recorded.");
        }

        Outcome = outcome;
        OutcomeOn = today;
        Raise(new TenderOutcomeRecorded(Id, OpportunityId, outcome, today, now));
        return Result.Success();
    }

    /// <summary>
    /// Whether a reminder is due (OQ-226 item 1): the tender is open, its closing date not past, and a reminder falls due today or fell due earlier.
    /// </summary>
    public bool ReminderDue(DateOnly today) => IsOpen && today <= ClosingOn && ReminderDates.Any(d => d <= today);

    /// <summary>The next reminder after today, while the tender is open.</summary>
    public DateOnly? NextReminder(DateOnly today) => IsOpen && ReminderDates.Where(d => d > today).ToList() is [var next, ..] ? next : null;

    private static Result<List<DateOnly>> Dates(DateOnly closingOn, IEnumerable<DateOnly> reminderDates, DateOnly today)
    {
        if (closingOn < today)
        {
            return Error.Validation(SalesErrorCodes.TenderDatesInvalid, $"The closing date {closingOn:yyyy-MM-dd} is before today.");
        }

        var reminders = reminderDates.Distinct().Order().ToList();
        if (reminders.Count > MaxReminders)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"A tender has at most {MaxReminders} reminders.");
        }

        if (reminders.Any(d => d < today || d > closingOn))
        {
            return Error.Validation(SalesErrorCodes.TenderDatesInvalid, "Each reminder falls due on or before the closing date, and not before today.");
        }

        return reminders;
    }
}

/// <summary>What a target is set by (SAL-007). Each is optional: one left empty covers every value.</summary>
/// <param name="BranchCode">A BRANCH node of the tenant's organisation structure; production at the branch or below it counts.</param>
/// <param name="BusinessUnit">LIFE, GENERAL or HEALTH.</param>
/// <param name="ClassCode">A class or family code of the product taxonomy.</param>
/// <param name="SalesOfficerUserId">A user: the owner of the opportunity a policy came from.</param>
public sealed record TargetDimensions(string? BranchCode, string? BusinessUnit, string? ClassCode, Guid? SalesOfficerUserId);

public sealed record TargetSet(Guid TargetId, string? BranchCode, string? BusinessUnit, string? ClassCode, Guid? SalesOfficerUserId, DateOnly PeriodStart, DateOnly PeriodEnd,
    decimal Amount, string Currency, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record TargetAmended(Guid TargetId, decimal PreviousAmount, decimal Amount, string Currency, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>A target compared with actual production (SAL-007): the variance is actual less target, and achievement is actual as a percentage of target.</summary>
public sealed record TargetComparison(decimal Actual, decimal Variance, decimal AchievedPercent)
{
    public static TargetComparison Of(decimal target, decimal actual) =>
        new(actual, actual - target, target == 0m ? 0m : Math.Round(actual / target * 100m, 2, MidpointRounding.ToEven));
}

/// <summary>
/// The Target aggregate (sales.target; SAL-007): an amount in its currency for a period (from and to business dates, both included), by branch, business unit,
/// class and sales officer. Two targets for the same dimensions don't overlap in time; the caller checks that.
/// </summary>
public sealed class Target : AggregateRoot<Guid>
{
    private Target()
    {
    }

    public string? BranchCode { get; private set; }

    public string? BusinessUnit { get; private set; }

    public string? ClassCode { get; private set; }

    public Guid? SalesOfficerUserId { get; private set; }

    public DateOnly PeriodStart { get; private set; }

    public DateOnly PeriodEnd { get; private set; }

    /// <summary>The target's amount, in <see cref="Currency"/> (DBA-012: decimal, never float).</summary>
    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    public TargetDimensions Dimensions => new(BranchCode, BusinessUnit, ClassCode, SalesOfficerUserId);

    /// <summary>Command SetTarget.</summary>
    public static Result<Target> Set(Guid id, TargetDimensions dimensions, DateOnly periodStart, DateOnly periodEnd, Money amount, DateTimeOffset now)
    {
        if (periodEnd < periodStart)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The period ends on or after it starts.");
        }

        if (amount.Amount <= 0m)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A target's amount is more than zero.");
        }

        if (dimensions.BusinessUnit is { } unit && !BusinessUnits.All.Contains(unit))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The business unit is LIFE, GENERAL or HEALTH.");
        }

        var target = new Target
        {
            Id = Guard.NotEmpty(id), BranchCode = dimensions.BranchCode, BusinessUnit = dimensions.BusinessUnit, ClassCode = dimensions.ClassCode,
            SalesOfficerUserId = dimensions.SalesOfficerUserId is { } officer ? Guard.NotEmpty(officer) : null, PeriodStart = periodStart, PeriodEnd = periodEnd,
            Amount = amount.Amount, Currency = amount.Currency.Code,
        };
        target.Raise(new TargetSet(target.Id, target.BranchCode, target.BusinessUnit, target.ClassCode, target.SalesOfficerUserId, periodStart, periodEnd, target.Amount,
            target.Currency, now));
        return target;
    }

    /// <summary>Command AmendTarget: a new amount, in the target's own currency.</summary>
    public Result Amend(Money amount, DateTimeOffset now)
    {
        if (amount.Currency.Code != Currency)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"The amount is in the target's currency, {Currency}.");
        }

        if (amount.Amount <= 0m)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A target's amount is more than zero.");
        }

        if (amount.Amount == Amount)
        {
            return Result.Success();
        }

        var previous = Amount;
        Amount = amount.Amount;
        Raise(new TargetAmended(Id, previous, Amount, Currency, now));
        return Result.Success();
    }

    public TargetComparison Compare(decimal actual) => TargetComparison.Of(Amount, actual);
}

/// <summary>What an entry of actual production records (SAL-007): a policy issued, endorsed or cancelled.</summary>
public static class ProductionEntryKinds
{
    public const string Issued = "ISSUED";
    public const string Endorsed = "ENDORSED";
    public const string Cancelled = "CANCELLED";
}

/// <summary>
/// Entity ProductionEntry (sales.production_entry; SAL-007, RPT-002): one policy event as actual production, with the dimensions targets are set by.
/// Insert-only; one entry per event.
/// </summary>
public sealed class ProductionEntry : Entity<Guid>, ITenantScoped
{
    private ProductionEntry()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid EventId { get; private set; }

    public string EntryKind { get; private set; } = "";

    public string BusinessUnit { get; private set; } = "";

    public Guid PolicyId { get; private set; }

    public string PolicyNumber { get; private set; } = "";

    public string ProductCode { get; private set; } = "";

    public string ClassCode { get; private set; } = "";

    public string? OrgNodeCode { get; private set; }

    public Guid? SalesOfficerUserId { get; private set; }

    public DateOnly ProducedOn { get; private set; }

    /// <summary>The written premium's amount (negative for a refund or a reduction), in <see cref="Currency"/>.</summary>
    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    /// <summary>The campaign the policy is credited to (SAL-010): the campaign of the opportunity its quote or proposal is linked to, if any.</summary>
    public Guid? CampaignId { get; private set; }

    /// <summary>A policy issued: its first entry, whose dimensions its later entries keep.</summary>
    public static ProductionEntry Issued(Guid eventId, string businessUnit, Guid policyId, string policyNumber, string productCode, string classCode, string? orgNodeCode,
        Guid? salesOfficerUserId, DateOnly producedOn, Money amount, Guid? campaignId = null) =>
        new()
        {
            Id = Guid.CreateVersion7(), EventId = Guard.NotEmpty(eventId), EntryKind = ProductionEntryKinds.Issued, BusinessUnit = businessUnit, PolicyId = Guard.NotEmpty(policyId),
            PolicyNumber = Guard.MaxLength(policyNumber, 30), ProductCode = Guard.MaxLength(productCode, 20), ClassCode = Guard.MaxLength(classCode, 40),
            OrgNodeCode = orgNodeCode is null ? null : Guard.MaxLength(orgNodeCode, 15), SalesOfficerUserId = salesOfficerUserId, ProducedOn = producedOn,
            Amount = amount.Amount, Currency = amount.Currency.Code, CampaignId = campaignId,
        };

    /// <summary>A later change to the issued policy's premium, with the dimensions of its <paramref name="issued"/> entry.</summary>
    public static ProductionEntry Change(Guid eventId, string entryKind, ProductionEntry issued, DateOnly producedOn, decimal amount) =>
        new()
        {
            Id = Guid.CreateVersion7(), EventId = Guard.NotEmpty(eventId), EntryKind = entryKind, BusinessUnit = issued.BusinessUnit, PolicyId = issued.PolicyId,
            PolicyNumber = issued.PolicyNumber, ProductCode = issued.ProductCode, ClassCode = issued.ClassCode, OrgNodeCode = issued.OrgNodeCode,
            SalesOfficerUserId = issued.SalesOfficerUserId, ProducedOn = producedOn, Amount = amount, Currency = issued.Currency,
            CampaignId = issued.CampaignId,
        };
}
