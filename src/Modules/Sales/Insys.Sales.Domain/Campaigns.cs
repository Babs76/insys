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

/// <summary>The kinds of party a segment selects (SAL-009): Party's own party kinds.</summary>
public static class SegmentPartyKinds
{
    public const string Individual = "INDIVIDUAL";
    public const string Organisation = "ORGANISATION";

    public static readonly IReadOnlyList<string> All = [Individual, Organisation];
}

/// <summary>
/// What a segment selects (SAL-009), among customers: parties holding at least one policy in force, by Sales' own read model of policy events (RPT-002).
/// Every criterion is optional, except that a customer holds at least <see cref="MinProducts"/> products.
/// TODO(spec): the criteria, the value band as an annual premium range in one currency, and location as country (OQ-227 items 1 to 3).
/// </summary>
/// <param name="PartyKind">INDIVIDUAL or ORGANISATION.</param>
/// <param name="CountryCodes">The customer's country (ISO 3166 alpha-2, as Party holds it) is one of these; empty for any.</param>
/// <param name="ValueCurrency">The currency the value band is in; given with <paramref name="ValueFrom"/>, <paramref name="ValueTo"/> or both.</param>
/// <param name="ValueFrom">The least annual premium in force, in <paramref name="ValueCurrency"/>, both bounds included.</param>
/// <param name="ValueTo">The most annual premium in force, in <paramref name="ValueCurrency"/>.</param>
/// <param name="MinProducts">The fewest distinct products held in force: one or more.</param>
/// <param name="MaxProducts">The most distinct products held in force; 1 makes a cross-sell list of customers with one product.</param>
/// <param name="HoldsBusinessUnit">The customer holds a policy in force in this business unit (LIFE, GENERAL or HEALTH).</param>
/// <param name="LacksBusinessUnit">The customer holds no policy in force in this business unit: a cross-sell list.</param>
public sealed record SegmentCriteria(string? PartyKind, IReadOnlyList<string> CountryCodes, string? ValueCurrency, decimal? ValueFrom, decimal? ValueTo, int MinProducts,
    int? MaxProducts, string? HoldsBusinessUnit, string? LacksBusinessUnit)
{
    public const int MaxCountries = 50;

    public Result Check()
    {
        if (PartyKind is { } kind && !SegmentPartyKinds.All.Contains(kind))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The party kind is INDIVIDUAL or ORGANISATION.");
        }

        if (CountryCodes.Count > MaxCountries || CountryCodes.Any(c => c.Length != 2 || !c.All(char.IsAsciiLetterUpper)))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"At most {MaxCountries} countries, each an ISO 3166 alpha-2 code in capitals.");
        }

        if ((ValueFrom is not null || ValueTo is not null) != (ValueCurrency is not null))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A value band has a currency and at least one bound.");
        }

        if (ValueFrom < 0m || ValueTo < ValueFrom || ValueTo < 0m)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A value band's bounds are not negative, and its upper bound is not below its lower bound.");
        }

        if (MinProducts < 1 || MaxProducts < MinProducts)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A customer holds at least one product; the most products is not below the fewest.");
        }

        foreach (var unit in new[] { HoldsBusinessUnit, LacksBusinessUnit })
        {
            if (unit is not null && !BusinessUnits.All.Contains(unit))
            {
                return Error.Validation(ErrorCodes.ValidationFailed, "The business unit is LIFE, GENERAL or HEALTH.");
            }
        }

        return HoldsBusinessUnit is not null && HoldsBusinessUnit == LacksBusinessUnit
            ? Error.Validation(ErrorCodes.ValidationFailed, "A segment can't both hold and lack the same business unit.")
            : Result.Success();
    }

    /// <summary>The same criteria, with the countries in order and without repeats, so equal criteria compare equal.</summary>
    public SegmentCriteria Normalised() => this with { CountryCodes = CountryCodes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList() };

    public bool SameAs(SegmentCriteria other) =>
        PartyKind == other.PartyKind && CountryCodes.SequenceEqual(other.CountryCodes) && ValueCurrency == other.ValueCurrency && ValueFrom == other.ValueFrom
        && ValueTo == other.ValueTo && MinProducts == other.MinProducts && MaxProducts == other.MaxProducts && HoldsBusinessUnit == other.HoldsBusinessUnit
        && LacksBusinessUnit == other.LacksBusinessUnit;
}

public sealed record SegmentDefined(Guid SegmentId, string Name, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record SegmentChanged(Guid SegmentId, string Name, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The Segment aggregate (sales.segment; SAL-009): a named selection of customers by party kind, value band, location and the products they hold. Its members are
/// worked out when they are read or messaged, never stored: a segment is a rule, and its members change as customers' policies do.
/// </summary>
public sealed class Segment : AggregateRoot<Guid>
{
    private Segment()
    {
    }

    public string Name { get; private set; } = "";

    public string? PartyKind { get; private set; }

    public List<string> CountryCodes { get; private set; } = [];

    public string? ValueCurrency { get; private set; }

    /// <summary>The value band's lower bound, in <see cref="ValueCurrency"/> (DBA-012: decimal, never float).</summary>
    public decimal? ValueFrom { get; private set; }

    public decimal? ValueTo { get; private set; }

    public int MinProducts { get; private set; } = 1;

    public int? MaxProducts { get; private set; }

    public string? HoldsBusinessUnit { get; private set; }

    public string? LacksBusinessUnit { get; private set; }

    public SegmentCriteria Criteria => new(PartyKind, CountryCodes, ValueCurrency, ValueFrom, ValueTo, MinProducts, MaxProducts, HoldsBusinessUnit, LacksBusinessUnit);

    /// <summary>Command DefineSegment.</summary>
    public static Result<Segment> Define(Guid id, string name, SegmentCriteria criteria, DateTimeOffset now)
    {
        var segment = new Segment { Id = Guard.NotEmpty(id) };
        var applied = segment.Apply(name, criteria);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        segment.Raise(new SegmentDefined(segment.Id, segment.Name, now));
        return segment;
    }

    /// <summary>Command ChangeSegment: a new name and criteria. A campaign sends to the segment's members as they are on the day it sends.</summary>
    public Result Change(string name, SegmentCriteria criteria, DateTimeOffset now)
    {
        var normalised = criteria.Normalised();
        if (name.Trim() == Name && normalised.SameAs(Criteria))
        {
            return Result.Success();
        }

        var applied = Apply(name, normalised);
        if (applied.IsSuccess)
        {
            Raise(new SegmentChanged(Id, Name, now));
        }

        return applied;
    }

    private Result Apply(string name, SegmentCriteria criteria)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A segment has a name.");
        }

        var checkedCriteria = criteria.Check();
        if (checkedCriteria.IsFailure)
        {
            return checkedCriteria;
        }

        var c = criteria.Normalised();
        Name = Guard.MaxLength(name.Trim(), 100);
        PartyKind = c.PartyKind;
        CountryCodes = [.. c.CountryCodes];
        ValueCurrency = c.ValueCurrency;
        ValueFrom = c.ValueFrom;
        ValueTo = c.ValueTo;
        MinProducts = c.MinProducts;
        MaxProducts = c.MaxProducts;
        HoldsBusinessUnit = c.HoldsBusinessUnit;
        LacksBusinessUnit = c.LacksBusinessUnit;
        return Result.Success();
    }
}

/// <summary>
/// What a campaign sends (SAL-010, SAL-012): a marketing message once, a seasonal greeting once on its date, or a birthday greeting on each day of its period to the
/// members whose birthday it is. TODO(spec): seasons are not a list; a seasonal greeting is sent on the date the tenant gives it (OQ-227 item 4).
/// </summary>
public static class CampaignKinds
{
    public const string Message = "MESSAGE";
    public const string SeasonalGreeting = "SEASONAL_GREETING";
    public const string BirthdayGreeting = "BIRTHDAY_GREETING";

    public static readonly IReadOnlyList<string> All = [Message, SeasonalGreeting, BirthdayGreeting];
}

public static class CampaignStatuses
{
    public const string Draft = "DRAFT";
    public const string Launched = "LAUNCHED";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";
}

/// <summary>Whether a campaign's message was asked of Communications for a member, or held back because the member's consent for its purpose isn't granted.</summary>
public static class RecipientOutcomes
{
    public const string Requested = "REQUESTED";
    public const string NoConsent = "NO_CONSENT";
}

public sealed record CampaignCreated(Guid CampaignId, string Name, string Kind, Guid SegmentId, string NotificationTypeCode, string ConsentPurpose, DateOnly StartsOn,
    DateOnly? EndsOn, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record CampaignLaunched(Guid CampaignId, DateOnly LaunchedOn, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record CampaignCancelled(Guid CampaignId, DateOnly CancelledOn, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record CampaignCompleted(Guid CampaignId, DateOnly CompletedOn, int RequestedCount, int NoConsentCount, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The Campaign aggregate (sales.campaign; SAL-010, SAL-012): a segment, the message (a marketing notification type of Communications, whose templates are the
/// wording), the consent purpose that type needs, and when it sends. A draft is launched, then sent by the daily job, and completed once sent; it may be cancelled
/// until then. Leads, opportunities, and through them quotes and policies, are credited to a launched or completed campaign.
/// </summary>
public sealed class Campaign : AggregateRoot<Guid>
{
    private Campaign()
    {
    }

    public string Name { get; private set; } = "";

    public string Kind { get; private set; } = "";

    public Guid SegmentId { get; private set; }

    /// <summary>The MARKETING notification type of Communications (communication.cfg_notification_types) whose templates are the message.</summary>
    public string NotificationTypeCode { get; private set; } = "";

    /// <summary>The consent purpose the notification type needs: Sales and Communications each check it is granted before a member is messaged.</summary>
    public string ConsentPurpose { get; private set; } = "";

    /// <summary>The business date a message or seasonal greeting is sent on, or a birthday greeting's first day.</summary>
    public DateOnly StartsOn { get; private set; }

    /// <summary>A birthday greeting's last day; null for a message or seasonal greeting.</summary>
    public DateOnly? EndsOn { get; private set; }

    public string Status { get; private set; } = CampaignStatuses.Draft;

    public DateOnly? LaunchedOn { get; private set; }

    public DateOnly? ClosedOn { get; private set; }

    /// <summary>The last business date the campaign sent on.</summary>
    public DateOnly? LastSentOn { get; private set; }

    public int RequestedCount { get; private set; }

    public int NoConsentCount { get; private set; }

    public bool IsBirthday => Kind == CampaignKinds.BirthdayGreeting;

    /// <summary>Leads and opportunities are credited only to a campaign that has gone out.</summary>
    public bool TakesAttribution => Status is CampaignStatuses.Launched or CampaignStatuses.Completed;

    /// <summary>Command CreateCampaign: a draft. The caller checks the segment exists and the notification type is marketing with this consent purpose.</summary>
    public static Result<Campaign> Create(Guid id, string name, string kind, Guid segmentId, string notificationTypeCode, string consentPurpose, DateOnly startsOn,
        DateOnly? endsOn, DateOnly today, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A campaign has a name.");
        }

        if (!CampaignKinds.All.Contains(kind))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The kind is MESSAGE, SEASONAL_GREETING or BIRTHDAY_GREETING.");
        }

        var dates = Dates(kind, startsOn, endsOn, today);
        if (dates.IsFailure)
        {
            return dates.Error;
        }

        var campaign = new Campaign
        {
            Id = Guard.NotEmpty(id), Name = Guard.MaxLength(name.Trim(), 100), Kind = kind, SegmentId = Guard.NotEmpty(segmentId),
            NotificationTypeCode = Guard.MaxLength(notificationTypeCode, 30), ConsentPurpose = Guard.MaxLength(consentPurpose, 20), StartsOn = startsOn, EndsOn = endsOn,
        };
        campaign.Raise(new CampaignCreated(campaign.Id, campaign.Name, kind, segmentId, campaign.NotificationTypeCode, campaign.ConsentPurpose, startsOn, endsOn, now));
        return campaign;
    }

    /// <summary>Command LaunchCampaign: a draft whose start date is not past goes out; the daily job sends it from its start date.</summary>
    public Result Launch(DateOnly today, DateTimeOffset now)
    {
        if (Status != CampaignStatuses.Draft)
        {
            return Error.Conflict(SalesErrorCodes.CampaignNotDraft, $"The campaign is {Status}.");
        }

        var dates = Dates(Kind, StartsOn, EndsOn, today);
        if (dates.IsFailure)
        {
            return dates;
        }

        Status = CampaignStatuses.Launched;
        LaunchedOn = today;
        Raise(new CampaignLaunched(Id, today, now));
        return Result.Success();
    }

    /// <summary>Command CancelCampaign: a draft or launched campaign sends nothing more. What it has sent stays sent.</summary>
    public Result Cancel(DateOnly today, DateTimeOffset now)
    {
        if (Status is CampaignStatuses.Completed or CampaignStatuses.Cancelled)
        {
            return Error.Conflict(SalesErrorCodes.CampaignClosed, $"The campaign is {Status}.");
        }

        Status = CampaignStatuses.Cancelled;
        ClosedOn = today;
        Raise(new CampaignCancelled(Id, today, now));
        return Result.Success();
    }

    /// <summary>
    /// Whether the campaign sends today: launched, and today is on or after a message's or seasonal greeting's date (late if the job didn't run on it), or within a
    /// birthday greeting's period. TODO(spec): a message is sent late when the job missed its date; a birthday missed is not (OQ-227 item 5).
    /// </summary>
    public bool SendsOn(DateOnly today) => Status == CampaignStatuses.Launched && today >= StartsOn && (!IsBirthday || today <= EndsOn);

    /// <summary>Whether a launched birthday greeting's period is over, so it completes without sending.</summary>
    public bool IsOver(DateOnly today) => Status == CampaignStatuses.Launched && IsBirthday && today > EndsOn;

    /// <summary>
    /// A batch of members was sent to today. Once the day's members are all done (<paramref name="dayDone"/>), a message or seasonal greeting is completed, and so is a
    /// birthday greeting on its last day.
    /// </summary>
    public void Sent(DateOnly today, int requested, int noConsent, bool dayDone, DateTimeOffset now)
    {
        if (!SendsOn(today))
        {
            throw new InvalidOperationException($"Campaign {Id} does not send on {today:yyyy-MM-dd}.");
        }

        if (requested + noConsent > 0)
        {
            RequestedCount += requested;
            NoConsentCount += noConsent;
            LastSentOn = today;
            MarkChanged();
        }

        if (dayDone && (!IsBirthday || today >= EndsOn))
        {
            Complete(today, now);
        }
    }

    /// <summary>A birthday greeting whose period ended is completed.</summary>
    public void CompleteIfOver(DateOnly today, DateTimeOffset now)
    {
        if (IsOver(today))
        {
            Complete(today, now);
        }
    }

    private void Complete(DateOnly today, DateTimeOffset now)
    {
        Status = CampaignStatuses.Completed;
        ClosedOn = today;
        Raise(new CampaignCompleted(Id, today, RequestedCount, NoConsentCount, now));
    }

    private static Result Dates(string kind, DateOnly startsOn, DateOnly? endsOn, DateOnly today)
    {
        if (startsOn < today)
        {
            return Error.Validation(SalesErrorCodes.CampaignDatesInvalid, $"The start date {startsOn:yyyy-MM-dd} is before today.");
        }

        return kind == CampaignKinds.BirthdayGreeting
            ? endsOn is { } end && end >= startsOn
                ? Result.Success()
                : Error.Validation(SalesErrorCodes.CampaignDatesInvalid, "A birthday greeting has an end date on or after its start date.")
            : endsOn is null
                ? Result.Success()
                : Error.Validation(SalesErrorCodes.CampaignDatesInvalid, "A message or seasonal greeting is sent on its start date and has no end date.");
    }
}

/// <summary>
/// Entity CampaignRecipient (sales.campaign_recipient; SAL-010, SAL-012): a member a campaign sent to on a business date, and whether its message was asked of
/// Communications or held back for want of consent. Ids only. Insert-only; once per campaign, party and day.
/// </summary>
public sealed class CampaignRecipient : Entity<Guid>, ITenantScoped
{
    private CampaignRecipient()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid CampaignId { get; private set; }

    public Guid PartyId { get; private set; }

    public DateOnly SentOn { get; private set; }

    public string Outcome { get; private set; } = "";

    public static CampaignRecipient Of(Guid campaignId, Guid partyId, DateOnly sentOn, bool consented) =>
        new()
        {
            Id = Guid.CreateVersion7(), CampaignId = Guard.NotEmpty(campaignId), PartyId = Guard.NotEmpty(partyId), SentOn = sentOn,
            Outcome = consented ? RecipientOutcomes.Requested : RecipientOutcomes.NoConsent,
        };
}

public static class HoldingStatuses
{
    public const string InForce = "IN_FORCE";
    public const string Ended = "ENDED";
}

/// <summary>
/// The CustomerHolding read model (sales.customer_holding; SAL-009, RPT-002): a policy a customer holds, from General's and Life's policy events, with its annual
/// premium and the date its cover ends. Segments select customers from it; Sales never reads another module's schema for it.
/// </summary>
public sealed class CustomerHolding : AggregateRoot<Guid>
{
    private CustomerHolding()
    {
    }

    public string BusinessUnit { get; private set; } = "";

    public Guid PolicyId { get; private set; }

    public string PolicyNumber { get; private set; } = "";

    /// <summary>The policyholder.</summary>
    public Guid PartyId { get; private set; }

    public string ProductCode { get; private set; } = "";

    /// <summary>The annual premium's amount, in <see cref="Currency"/> (DBA-012: decimal, never float).</summary>
    public decimal AnnualPremium { get; private set; }

    public string Currency { get; private set; } = "";

    /// <summary>The last day of cover: a General policy's period end, a Life policy's term end; null for a whole-of-life policy.</summary>
    public DateOnly? EndsOn { get; private set; }

    public string Status { get; private set; } = HoldingStatuses.InForce;

    public bool HeldOn(DateOnly day) => Status == HoldingStatuses.InForce && (EndsOn is null || EndsOn >= day);

    public static CustomerHolding Open(string businessUnit, Guid policyId, string policyNumber, Guid partyId, string productCode, Money annualPremium, DateOnly? endsOn)
    {
        var holding = new CustomerHolding
        {
            Id = Guid.CreateVersion7(), BusinessUnit = businessUnit, PolicyId = Guard.NotEmpty(policyId), PolicyNumber = Guard.MaxLength(policyNumber, 30),
            PartyId = Guard.NotEmpty(partyId), ProductCode = Guard.MaxLength(productCode, 20), AnnualPremium = annualPremium.Amount, Currency = annualPremium.Currency.Code,
            EndsOn = endsOn,
        };
        holding.MarkChanged();
        return holding;
    }

    /// <summary>An endorsement's new annual premium and, when it changed, policyholder.</summary>
    public void Endorse(decimal annualPremium, Guid? partyId)
    {
        AnnualPremium = annualPremium;
        PartyId = partyId is { } party && party != Guid.Empty ? party : PartyId;
        MarkChanged();
    }

    public void Extend(DateOnly endsOn)
    {
        EndsOn = endsOn;
        MarkChanged();
    }

    public void End()
    {
        Status = HoldingStatuses.Ended;
        MarkChanged();
    }

    /// <summary>A reinstated policy is in force again, to the term end given when there is one.</summary>
    public void Reinstate(DateOnly? endsOn)
    {
        Status = HoldingStatuses.InForce;
        EndsOn = endsOn ?? EndsOn;
        MarkChanged();
    }
}
