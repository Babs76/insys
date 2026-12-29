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
using FluentValidation;
using Insys.Billing.Contracts;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Communications.Contracts;
using Insys.General.Contracts;
using Insys.Life.Contracts;
using Insys.Party.Contracts;
using Insys.Sales.Domain;
using Microsoft.Extensions.Logging;

namespace Insys.Sales.Application;

/// <summary>The code lists of other modules a campaign names (SAL-010), read only through their contracts.</summary>
public static class CampaignCodeLists
{
    public const string NotificationTypes = "communication.cfg_notification_types";

    /// <summary>The source type a campaign's notifications carry, with the campaign's id (communication.NotificationRequested).</summary>
    public const string NotificationSource = "SALES_CAMPAIGN";

    /// <summary>The one merge value a campaign's notification carries: a business reference, never a name or contact detail (INT-007).</summary>
    public const string CampaignNameField = "campaign_name";
}

public interface ISalesSegments
{
    Task<Segment?> Segment(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Segment>> Segments(ListSegments query, CancellationToken cancellationToken);

    void Add(Segment segment);
}

/// <summary>A policy a candidate holds in force (SAL-009), as a segment is worked out from.</summary>
public sealed record HeldPolicy(Guid PartyId, string BusinessUnit, string ProductCode, decimal AnnualPremium, string Currency);

/// <summary>Customers' holdings (SAL-009, RPT-002): Sales' own read model of General's and Life's policy events.</summary>
public interface ISalesHoldings
{
    Task<CustomerHolding?> Holding(string businessUnit, Guid policyId, CancellationToken cancellationToken);

    /// <summary>Up to <paramref name="limit"/> customers holding a policy in force on the day, by party id after <paramref name="afterPartyId"/>, in order.</summary>
    Task<IReadOnlyList<Guid>> Customers(DateOnly day, Guid? afterPartyId, int limit, CancellationToken cancellationToken);

    /// <summary>The policies in force on the day of the parties given.</summary>
    Task<IReadOnlyList<HeldPolicy>> HeldBy(IReadOnlyCollection<Guid> partyIds, DateOnly day, CancellationToken cancellationToken);

    void Add(CustomerHolding holding);
}

/// <summary>What a campaign is credited with (SAL-010).</summary>
public sealed record CampaignCredit(int Leads, int Opportunities, int OpportunitiesWon, int Quotes, int Policies, IReadOnlyList<CampaignAmount> WrittenPremium);

public interface ISalesCampaigns
{
    Task<Campaign?> Campaign(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Campaign>> Campaigns(ListCampaigns query, CancellationToken cancellationToken);

    /// <summary>The launched campaigns: the job sends those that send today and completes those that are over.</summary>
    Task<IReadOnlyList<Guid>> Launched(CancellationToken cancellationToken);

    /// <summary>Of the parties given, those the campaign already sent to on the day.</summary>
    Task<IReadOnlySet<Guid>> SentTo(Guid campaignId, DateOnly day, IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken);

    Task<CampaignCredit> Credit(Guid campaignId, CancellationToken cancellationToken);

    /// <summary>The policies credited to the campaign, by policy id after <paramref name="afterPolicyId"/>.</summary>
    Task<IReadOnlyList<CampaignPolicyView>> Policies(Guid campaignId, Guid? afterPolicyId, int limit, CancellationToken cancellationToken);

    void Add(Campaign campaign);

    void Add(CampaignRecipient recipient);

    /// <summary>Asks Communications for the member's notification, through sales.outbox_event in this transaction.</summary>
    void Request(NotificationRequested notice, DateTimeOffset now);
}

public sealed record SegmentView(Guid Id, string Name, [property: OneOf(SegmentPartyKinds.Individual, SegmentPartyKinds.Organisation)] string? PartyKind,
    IReadOnlyList<string> CountryCodes, string? ValueCurrency, decimal? ValueFrom, decimal? ValueTo, int MinProducts, int? MaxProducts,
    [property: OneOf(BusinessUnits.Life, BusinessUnits.General, BusinessUnits.Health)] string? HoldsBusinessUnit,
    [property: OneOf(BusinessUnits.Life, BusinessUnits.General, BusinessUnits.Health)] string? LacksBusinessUnit, long RowVersion)
{
    public static SegmentView From(Segment s) =>
        new(s.Id, s.Name, s.PartyKind, s.CountryCodes, s.ValueCurrency, s.ValueFrom, s.ValueTo, s.MinProducts, s.MaxProducts, s.HoldsBusinessUnit, s.LacksBusinessUnit,
            s.RowVersion);
}

/// <summary>An amount in a currency.</summary>
public sealed record CampaignAmount(decimal Amount, string Currency);

/// <summary>
/// A member of a segment on the business date (SAL-009): a customer, its kind and country, the distinct products and the business units it holds in force, and its
/// annual premium in force in each currency. Ids and codes only: the console names the party from Party.
/// </summary>
public sealed record SegmentMemberView(Guid PartyId, [property: OneOf(SegmentPartyKinds.Individual, SegmentPartyKinds.Organisation)] string PartyKind, string? CountryCode,
    int ProductCount, [property: CodeList(SalesCodeLists.Products, "code")] IReadOnlyList<string> ProductCodes, IReadOnlyList<string> BusinessUnits,
    IReadOnlyList<CampaignAmount> AnnualPremium);

public sealed record CampaignView(Guid Id, string Name,
    [property: OneOf(CampaignKinds.Message, CampaignKinds.SeasonalGreeting, CampaignKinds.BirthdayGreeting)] string Kind, Guid SegmentId,
    [property: CodeList(CampaignCodeLists.NotificationTypes, "type_code")] string NotificationTypeCode, string ConsentPurpose, DateOnly StartsOn, DateOnly? EndsOn,
    [property: OneOf(CampaignStatuses.Draft, CampaignStatuses.Launched, CampaignStatuses.Completed, CampaignStatuses.Cancelled)] string Status, DateOnly? LaunchedOn,
    DateOnly? ClosedOn, DateOnly? LastSentOn, int RequestedCount, int NoConsentCount, long RowVersion)
{
    public static CampaignView From(Campaign c) =>
        new(c.Id, c.Name, c.Kind, c.SegmentId, c.NotificationTypeCode, c.ConsentPurpose, c.StartsOn, c.EndsOn, c.Status, c.LaunchedOn, c.ClosedOn, c.LastSentOn,
            c.RequestedCount, c.NoConsentCount, c.RowVersion);
}

/// <summary>
/// What a campaign is credited with (SAL-010): the members it messaged and those held back for want of consent; the leads (prospects) and opportunities recorded
/// for it; the quotes and proposals linked to those opportunities; and the policies issued from them, with their written premium in each currency.
/// </summary>
public sealed record CampaignAttributionView(Guid CampaignId, int RequestedCount, int NoConsentCount, int Leads, int Opportunities, int OpportunitiesWon, int Quotes,
    int Policies, IReadOnlyList<CampaignAmount> WrittenPremium);

/// <summary>A policy credited to a campaign (SAL-010): issued from a quote or proposal linked to one of its opportunities.</summary>
public sealed record CampaignPolicyView(Guid PolicyId, [property: OneOf(BusinessUnits.Life, BusinessUnits.General, BusinessUnits.Health)] string BusinessUnit,
    string PolicyNumber, [property: CodeList(SalesCodeLists.Products, "code")] string ProductCode, DateOnly IssuedOn, decimal AnnualPremium, string Currency);

/// <summary>Command DefineSegment (SAL-009). minProducts defaults to 1.</summary>
public sealed record DefineSegment(string Name, [property: OneOf(SegmentPartyKinds.Individual, SegmentPartyKinds.Organisation)] string? PartyKind,
    IReadOnlyList<string>? CountryCodes, string? ValueCurrency, decimal? ValueFrom, decimal? ValueTo, int? MinProducts, int? MaxProducts,
    [property: OneOf(BusinessUnits.Life, BusinessUnits.General, BusinessUnits.Health)] string? HoldsBusinessUnit,
    [property: OneOf(BusinessUnits.Life, BusinessUnits.General, BusinessUnits.Health)] string? LacksBusinessUnit) : ICommand<SegmentView>
{
    internal SegmentCriteria Criteria => new(PartyKind, CountryCodes ?? [], ValueCurrency, ValueFrom, ValueTo, MinProducts ?? 1, MaxProducts, HoldsBusinessUnit,
        LacksBusinessUnit);
}

/// <summary>Command ChangeSegment (SAL-009): its name and criteria, replaced. If-Match is compared by the unit of work.</summary>
public sealed record ChangeSegment(Guid SegmentId, DefineSegment Segment) : ICommand<SegmentView>;

public sealed record GetSegment(Guid SegmentId) : IQuery<SegmentView>;

public sealed record ListSegments(Guid? AfterId, int Limit) : IQuery<IReadOnlyList<SegmentView>>;

/// <summary>A segment's members on the business date, by party id, with cursor paging: the cross-sell list (SAL-009).</summary>
public sealed record ListSegmentMembers(Guid SegmentId, Guid? AfterPartyId, int Limit) : IQuery<IReadOnlyList<SegmentMemberView>>;

/// <summary>Command CreateCampaign (SAL-010, SAL-012): a draft for a segment, sending a marketing notification type of Communications.</summary>
public sealed record CreateCampaign(string Name, [property: OneOf(CampaignKinds.Message, CampaignKinds.SeasonalGreeting, CampaignKinds.BirthdayGreeting)] string Kind,
    Guid SegmentId, [property: CodeList(CampaignCodeLists.NotificationTypes, "type_code")] string NotificationTypeCode, DateOnly StartsOn, DateOnly? EndsOn)
    : ICommand<CampaignView>;

/// <summary>Command LaunchCampaign (SAL-010): the draft goes out; audited.</summary>
public sealed record LaunchCampaign(Guid CampaignId) : ICommand<CampaignView>;

/// <summary>Command CancelCampaign: it sends nothing more; audited.</summary>
public sealed record CancelCampaign(Guid CampaignId) : ICommand<CampaignView>;

public sealed record GetCampaign(Guid CampaignId) : IQuery<CampaignView>;

public sealed record ListCampaigns([property: OneOf(CampaignStatuses.Draft, CampaignStatuses.Launched, CampaignStatuses.Completed, CampaignStatuses.Cancelled)] string? Status,
    [property: OneOf(CampaignKinds.Message, CampaignKinds.SeasonalGreeting, CampaignKinds.BirthdayGreeting)] string? Kind, Guid? SegmentId, Guid? AfterId, int Limit)
    : IQuery<IReadOnlyList<CampaignView>>;

public sealed record GetCampaignAttribution(Guid CampaignId) : IQuery<CampaignAttributionView>;

public sealed record ListCampaignPolicies(Guid CampaignId, Guid? AfterPolicyId, int Limit) : IQuery<IReadOnlyList<CampaignPolicyView>>;

/// <summary>The launched campaigns, for the daily job (SALES_CAMPAIGN_JOBS).</summary>
public sealed record LaunchedCampaigns : IQuery<IReadOnlyList<Guid>>;

/// <summary>
/// Command SendCampaign, run by the daily job (SAL-010, SAL-012): today's next batch of the campaign's members after <paramref name="AfterPartyId"/>. One transaction a
/// batch.
/// </summary>
public sealed record SendCampaign(Guid CampaignId, Guid? AfterPartyId, int Size) : ICommand<CampaignBatch>;

/// <param name="LastPartyId">The batch's last member, from which the next batch goes on.</param>
/// <param name="DayDone">Every member is done for today.</param>
public sealed record CampaignBatch(int Requested, int NoConsent, Guid? LastPartyId, bool DayDone);

public sealed class DefineSegmentValidator : AbstractValidator<DefineSegment>
{
    public DefineSegmentValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
        RuleFor(c => c.ValueCurrency).Matches("^[A-Z]{3}$").WithMessage("The currency is an ISO 4217 code, three capital letters.");
        RuleFor(c => c.ValueFrom).PrecisionScale(18, 2, true);
        RuleFor(c => c.ValueTo).PrecisionScale(18, 2, true);
        RuleFor(c => c.CountryCodes).Must(c => c is null || c.Count <= SegmentCriteria.MaxCountries).WithMessage($"At most {SegmentCriteria.MaxCountries} countries.");
    }
}

public sealed class ChangeSegmentValidator : AbstractValidator<ChangeSegment>
{
    public ChangeSegmentValidator() => RuleFor(c => c.Segment).NotNull().SetValidator(new DefineSegmentValidator());
}

public sealed class CreateCampaignValidator : AbstractValidator<CreateCampaign>
{
    public CreateCampaignValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(100);
        RuleFor(c => c.Kind).NotEmpty().Must(k => CampaignKinds.All.Contains(k)).WithMessage("The kind is MESSAGE, SEASONAL_GREETING or BIRTHDAY_GREETING.");
        RuleFor(c => c.SegmentId).NotEmpty();
        RuleFor(c => c.NotificationTypeCode).NotEmpty().MaximumLength(30);
    }
}

/// <summary>
/// A segment's members (SAL-009) on a day: customers holding policies in force that meet the criteria on holdings (products, business units, value band), and then,
/// through Party's contract, its kind and country, excluding those who may not be sent marketing (merged, anonymised, deceased). For a birthday greeting, only those
/// whose birthday the day is. Read a chunk of customers at a time, by party id.
/// </summary>
public sealed class SegmentMembers(ISalesHoldings holdings, IPartySegments parties, ITenantContext tenant)
{
    private const int Chunk = 500;

    /// <param name="More">Customers after the last member remain to be looked at.</param>
    public sealed record Page(IReadOnlyList<SegmentMemberView> Members, bool More);

    public async Task<Page> Read(SegmentCriteria criteria, DateOnly day, Guid? afterPartyId, int limit, bool birthdaysOnly, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var members = new List<SegmentMemberView>(limit);
        var after = afterPartyId;
        while (true)
        {
            var customers = await holdings.Customers(day, after, Chunk, cancellationToken);
            if (customers.Count == 0)
            {
                return new Page(members, false);
            }

            var held = (await holdings.HeldBy(customers, day, cancellationToken)).ToLookup(h => h.PartyId);
            var matching = customers.Where(p => Matches(criteria, held[p].ToList())).ToList();
            var facts = await parties.Facts(tenantId, matching, cancellationToken);
            var selected = matching.Where(p => facts.TryGetValue(p, out var f) && (criteria.PartyKind is null || f.Kind == criteria.PartyKind)
                                                && (criteria.CountryCodes.Count == 0 || (f.CountryCode is { } c && criteria.CountryCodes.Contains(c)))).ToList();
            if (birthdaysOnly && selected.Count > 0)
            {
                var birthdays = await parties.BirthdaysOn(tenantId, selected, day, cancellationToken);
                selected = selected.Where(birthdays.Contains).ToList();
            }

            foreach (var party in selected)
            {
                members.Add(View(party, facts[party], held[party].ToList()));
                if (members.Count == limit)
                {
                    // More remain if this chunk has customers after the member, or another chunk may follow.
                    return new Page(members, party != customers[^1] || customers.Count == Chunk);
                }
            }

            if (customers.Count < Chunk)
            {
                return new Page(members, false);
            }

            after = customers[^1];
        }
    }

    internal static bool Matches(SegmentCriteria c, IReadOnlyList<HeldPolicy> held)
    {
        var products = held.Select(h => h.ProductCode).Distinct(StringComparer.Ordinal).Count();
        if (products < c.MinProducts || products > c.MaxProducts)
        {
            return false;
        }

        if ((c.HoldsBusinessUnit is { } holds && held.All(h => h.BusinessUnit != holds)) || (c.LacksBusinessUnit is { } lacks && held.Any(h => h.BusinessUnit == lacks)))
        {
            return false;
        }

        if (c.ValueCurrency is not { } currency)
        {
            return true;
        }

        var value = held.Where(h => h.Currency == currency).Sum(h => h.AnnualPremium);
        return !(value < c.ValueFrom || value > c.ValueTo) && held.Any(h => h.Currency == currency);
    }

    private static SegmentMemberView View(Guid party, PartySegmentFacts facts, IReadOnlyList<HeldPolicy> held) =>
        new(party, facts.Kind, facts.CountryCode, held.Select(h => h.ProductCode).Distinct(StringComparer.Ordinal).Count(),
            held.Select(h => h.ProductCode).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            held.Select(h => h.BusinessUnit).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            held.GroupBy(h => h.Currency, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new CampaignAmount(g.Sum(h => h.AnnualPremium), g.Key))
                .ToList());
}

/// <summary>The checks the campaign commands share: a campaign leads and opportunities may be credited to.</summary>
public sealed class CampaignChecks(ISalesCampaigns campaigns)
{
    /// <summary>None, or a launched or completed campaign (SAL-010).</summary>
    public async Task<Result> Attributable(Guid? campaignId, CancellationToken cancellationToken)
    {
        if (campaignId is not { } id)
        {
            return Result.Success();
        }

        return await campaigns.Campaign(id, cancellationToken) switch
        {
            null => Error.Validation(ErrorCodes.ValidationFailed, "The campaign was not found."),
            { TakesAttribution: false } c => Error.Validation(SalesErrorCodes.CampaignNotLaunched, $"The campaign is {c.Status}."),
            _ => Result.Success(),
        };
    }
}

/// <summary>Segments (SAL-009): defined and changed with If-Match.</summary>
internal sealed class SegmentHandlers(ISalesSegments segments, IClock clock) :
    ICommandHandler<DefineSegment, SegmentView>,
    ICommandHandler<ChangeSegment, SegmentView>
{
    public Task<Result<SegmentView>> Handle(DefineSegment command, CancellationToken cancellationToken)
    {
        var defined = Segment.Define(Guid.CreateVersion7(), command.Name, command.Criteria, clock.UtcNow);
        if (defined.IsFailure)
        {
            return Task.FromResult<Result<SegmentView>>(defined.Error);
        }

        segments.Add(defined.Value);
        return Task.FromResult<Result<SegmentView>>(SegmentView.From(defined.Value));
    }

    public async Task<Result<SegmentView>> Handle(ChangeSegment command, CancellationToken cancellationToken)
    {
        if (await segments.Segment(command.SegmentId, cancellationToken) is not { } segment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The segment was not found.");
        }

        var changed = segment.Change(command.Segment.Name, command.Segment.Criteria, clock.UtcNow);
        return changed.IsFailure ? changed.Error : SegmentView.From(segment);
    }
}

/// <summary>
/// Campaigns (SAL-010, SAL-012): created as drafts for a segment and a marketing notification type in force, whose consent purpose they keep; launched and cancelled
/// with If-Match, audited.
/// TODO(spec): launching needs no second person's approval (OQ-227 item 6).
/// </summary>
internal sealed class CampaignHandlers(ISalesCampaigns campaigns, ISalesSegments segments, IMarketingNotificationTypes types, ITenantContext tenant,
    IBusinessDate businessDate, IClock clock, IAuditTrail audit) :
    ICommandHandler<CreateCampaign, CampaignView>,
    ICommandHandler<LaunchCampaign, CampaignView>,
    ICommandHandler<CancelCampaign, CampaignView>
{
    public async Task<Result<CampaignView>> Handle(CreateCampaign command, CancellationToken cancellationToken)
    {
        if (await segments.Segment(command.SegmentId, cancellationToken) is null)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The segment was not found.");
        }

        var today = businessDate.Today;
        if (await types.ConsentPurpose(tenant.RequireTenantId(), command.NotificationTypeCode, today, cancellationToken) is not { } purpose)
        {
            return Error.Validation(SalesErrorCodes.CampaignNotMarketing, $"{command.NotificationTypeCode} is not a marketing notification type in force.");
        }

        var created = Campaign.Create(Guid.CreateVersion7(), command.Name, command.Kind, command.SegmentId, command.NotificationTypeCode, purpose, command.StartsOn,
            command.EndsOn, today, clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        campaigns.Add(created.Value);
        return CampaignView.From(created.Value);
    }

    public async Task<Result<CampaignView>> Handle(LaunchCampaign command, CancellationToken cancellationToken)
    {
        if (await campaigns.Campaign(command.CampaignId, cancellationToken) is not { } campaign)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The campaign was not found.");
        }

        var today = businessDate.Today;
        // The type's consent purpose is checked again: a campaign sends only what Communications checks consent for by the purpose it keeps.
        if (await types.ConsentPurpose(tenant.RequireTenantId(), campaign.NotificationTypeCode, today, cancellationToken) != campaign.ConsentPurpose)
        {
            return Error.Validation(SalesErrorCodes.CampaignNotMarketing,
                $"{campaign.NotificationTypeCode} is no longer a marketing notification type in force for consent purpose {campaign.ConsentPurpose}.");
        }

        audit.Record(new AuditEntry("SALES", "LaunchCampaign", nameof(Campaign), campaign.Id.ToString(), new Dictionary<string, string?>
        {
            ["kind"] = campaign.Kind, ["segmentId"] = campaign.SegmentId.ToString(), ["notificationTypeCode"] = campaign.NotificationTypeCode,
            ["consentPurpose"] = campaign.ConsentPurpose,
        }));
        var launched = campaign.Launch(today, clock.UtcNow);
        return launched.IsFailure ? launched.Error : CampaignView.From(campaign);
    }

    public async Task<Result<CampaignView>> Handle(CancelCampaign command, CancellationToken cancellationToken)
    {
        if (await campaigns.Campaign(command.CampaignId, cancellationToken) is not { } campaign)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The campaign was not found.");
        }

        audit.Record(new AuditEntry("SALES", "CancelCampaign", nameof(Campaign), campaign.Id.ToString(), new Dictionary<string, string?> { ["status"] = campaign.Status }));
        var cancelled = campaign.Cancel(businessDate.Today, clock.UtcNow);
        return cancelled.IsFailure ? cancelled.Error : CampaignView.From(campaign);
    }
}

/// <summary>
/// Sending a campaign (SAL-010, SAL-012), a batch at a time: each member of its segment today (for a birthday greeting, those whose birthday it is) not yet sent to
/// today is recorded, and when the member's consent for the campaign's purpose is granted, its notification is asked of Communications, which checks consent again
/// when it queues and when it sends (communications §4). A member without consent is recorded as NO_CONSENT and never messaged. Nothing identifies the member but
/// its party id.
/// </summary>
internal sealed class SendCampaignHandler(ISalesCampaigns campaigns, ISalesSegments segments, SegmentMembers members, IPartyConsent consent, ITenantContext tenant,
    IBusinessDate businessDate, IClock clock) : ICommandHandler<SendCampaign, CampaignBatch>
{
    public async Task<Result<CampaignBatch>> Handle(SendCampaign command, CancellationToken cancellationToken)
    {
        if (await campaigns.Campaign(command.CampaignId, cancellationToken) is not { } campaign)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The campaign was not found.");
        }

        var today = businessDate.Today;
        var now = clock.UtcNow;
        if (!campaign.SendsOn(today))
        {
            campaign.CompleteIfOver(today, now);
            return new CampaignBatch(0, 0, null, true);
        }

        var segment = await segments.Segment(campaign.SegmentId, cancellationToken)
                      ?? throw new InvalidOperationException($"The segment of campaign {campaign.Id} was not found.");
        var page = await members.Read(segment.Criteria, today, command.AfterPartyId, command.Size, campaign.IsBirthday, cancellationToken);
        var ids = page.Members.Select(m => m.PartyId).ToList();
        var sent = await campaigns.SentTo(campaign.Id, today, ids, cancellationToken);
        var tenantId = tenant.RequireTenantId();
        int requested = 0, noConsent = 0;
        foreach (var party in ids.Where(p => !sent.Contains(p)))
        {
            var granted = await consent.IsGranted(tenantId, party, campaign.ConsentPurpose, cancellationToken);
            campaigns.Add(CampaignRecipient.Of(campaign.Id, party, today, granted));
            if (!granted)
            {
                noConsent++;
                continue;
            }

            requested++;
            campaigns.Request(new NotificationRequested(campaign.NotificationTypeCode, party, CampaignCodeLists.NotificationSource, campaign.Id,
                new Dictionary<string, string>(StringComparer.Ordinal) { [CampaignCodeLists.CampaignNameField] = campaign.Name }), now);
        }

        campaign.Sent(today, requested, noConsent, !page.More, now);
        return new CampaignBatch(requested, noConsent, ids.Count == 0 ? null : ids[^1], !page.More);
    }
}

internal sealed class CampaignQueries(ISalesSegments segments, ISalesCampaigns campaigns, SegmentMembers members, IBusinessDate businessDate) :
    IQueryHandler<GetSegment, SegmentView>,
    IQueryHandler<ListSegments, IReadOnlyList<SegmentView>>,
    IQueryHandler<ListSegmentMembers, IReadOnlyList<SegmentMemberView>>,
    IQueryHandler<GetCampaign, CampaignView>,
    IQueryHandler<ListCampaigns, IReadOnlyList<CampaignView>>,
    IQueryHandler<GetCampaignAttribution, CampaignAttributionView>,
    IQueryHandler<ListCampaignPolicies, IReadOnlyList<CampaignPolicyView>>,
    IQueryHandler<LaunchedCampaigns, IReadOnlyList<Guid>>
{
    public async Task<Result<SegmentView>> Handle(GetSegment query, CancellationToken cancellationToken) =>
        await segments.Segment(query.SegmentId, cancellationToken) is { } s ? SegmentView.From(s) : Error.NotFound(ErrorCodes.NotFound, "The segment was not found.");

    public async Task<Result<IReadOnlyList<SegmentView>>> Handle(ListSegments query, CancellationToken cancellationToken) =>
        (await segments.Segments(query, cancellationToken)).Select(SegmentView.From).ToList();

    public async Task<Result<IReadOnlyList<SegmentMemberView>>> Handle(ListSegmentMembers query, CancellationToken cancellationToken)
    {
        if (await segments.Segment(query.SegmentId, cancellationToken) is not { } segment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The segment was not found.");
        }

        return Result<IReadOnlyList<SegmentMemberView>>.Success(
            (await members.Read(segment.Criteria, businessDate.Today, query.AfterPartyId, query.Limit, false, cancellationToken)).Members);
    }

    public async Task<Result<CampaignView>> Handle(GetCampaign query, CancellationToken cancellationToken) =>
        await campaigns.Campaign(query.CampaignId, cancellationToken) is { } c ? CampaignView.From(c) : Error.NotFound(ErrorCodes.NotFound, "The campaign was not found.");

    public async Task<Result<IReadOnlyList<CampaignView>>> Handle(ListCampaigns query, CancellationToken cancellationToken) =>
        (await campaigns.Campaigns(query, cancellationToken)).Select(CampaignView.From).ToList();

    public async Task<Result<CampaignAttributionView>> Handle(GetCampaignAttribution query, CancellationToken cancellationToken)
    {
        if (await campaigns.Campaign(query.CampaignId, cancellationToken) is not { } campaign)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The campaign was not found.");
        }

        var credit = await campaigns.Credit(campaign.Id, cancellationToken);
        return new CampaignAttributionView(campaign.Id, campaign.RequestedCount, campaign.NoConsentCount, credit.Leads, credit.Opportunities, credit.OpportunitiesWon,
            credit.Quotes, credit.Policies, credit.WrittenPremium);
    }

    public async Task<Result<IReadOnlyList<CampaignPolicyView>>> Handle(ListCampaignPolicies query, CancellationToken cancellationToken) =>
        await campaigns.Campaign(query.CampaignId, cancellationToken) is null
            ? Error.NotFound(ErrorCodes.NotFound, "The campaign was not found.")
            : Result<IReadOnlyList<CampaignPolicyView>>.Success(await campaigns.Policies(query.CampaignId, query.AfterPolicyId, query.Limit, cancellationToken));

    public async Task<Result<IReadOnlyList<Guid>>> Handle(LaunchedCampaigns query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<Guid>>.Success(await campaigns.Launched(cancellationToken));
}

/// <summary>
/// The policies customers hold (SAL-009, RPT-002): General's and Life's policy events into Sales' own read model, so segments never read another module's schema. A
/// policy is in force from its issue to the end of its period or term, unless cancelled or lapsed, and again once reinstated. An endorsement changes its annual
/// premium (and policyholder, when it says so); an extension its period end. A Life policy's annual premium is its instalment times the instalments its frequency
/// has in a year, as for production (OQ-226 item 5). A change to a policy whose issue wasn't recorded is skipped.
/// TODO(spec): Health memberships aren't held (their events carry no premium for a year), a Life policy ended by a claim or surrender has no event and stays held to
/// its term end, and a merged party's holdings stay with the merged party (OQ-227 item 1).
/// </summary>
public sealed class SalesHoldingEvents(ISalesHoldings holdings, IPolicyArrears billing, ITenantContext tenant, ILogger<SalesHoldingEvents> logger) :
    IIntegrationEventHandler<GeneralPolicyIssued>,
    IIntegrationEventHandler<GeneralPolicyEndorsed>,
    IIntegrationEventHandler<GeneralPolicyCancelled>,
    IIntegrationEventHandler<GeneralPolicyLapsedUnpaid>,
    IIntegrationEventHandler<GeneralPolicyReinstated>,
    IIntegrationEventHandler<GeneralCoverExtended>,
    IIntegrationEventHandler<LifePolicyIssued>,
    IIntegrationEventHandler<LifePolicyLapsed>,
    IIntegrationEventHandler<LifePolicyReinstated>
{
    public async Task Handle(GeneralPolicyIssued issued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await holdings.Holding(BusinessUnits.General, issued.PolicyId, cancellationToken) is null)
        {
            holdings.Add(CustomerHolding.Open(BusinessUnits.General, issued.PolicyId, issued.PolicyNumber, issued.PolicyholderPartyId, issued.ProductCode,
                Money.Of(issued.AnnualPremium, issued.Currency), issued.PeriodEnd));
        }
    }

    public async Task Handle(LifePolicyIssued issued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await holdings.Holding(BusinessUnits.Life, issued.PolicyId, cancellationToken) is not null)
        {
            return;
        }

        var periods = await billing.PeriodsPerYear(tenant.RequireTenantId(), issued.BillingFrequency, issued.InceptionDate, cancellationToken)
                      ?? throw new PrerequisiteMissingException(PrerequisiteCodes.BillingFrequencyNotInForce, issued.BillingFrequency);
        holdings.Add(CustomerHolding.Open(BusinessUnits.Life, issued.PolicyId, issued.PolicyNumber, issued.PolicyholderPartyId, issued.ProductCode,
            Money.Of(issued.Premium * periods, issued.Currency), issued.TermEndDate));
    }

    public Task Handle(GeneralPolicyEndorsed endorsed, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(BusinessUnits.General, endorsed.PolicyId, nameof(GeneralPolicyEndorsed), h => h.Endorse(endorsed.NewAnnualPremium, endorsed.PolicyholderPartyId),
            cancellationToken);

    public Task Handle(GeneralPolicyCancelled cancelled, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(BusinessUnits.General, cancelled.PolicyId, nameof(GeneralPolicyCancelled), h => h.End(), cancellationToken);

    public Task Handle(GeneralPolicyLapsedUnpaid lapsed, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(BusinessUnits.General, lapsed.PolicyId, nameof(GeneralPolicyLapsedUnpaid), h => h.End(), cancellationToken);

    public Task Handle(GeneralPolicyReinstated reinstated, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(BusinessUnits.General, reinstated.PolicyId, nameof(GeneralPolicyReinstated), h => h.Reinstate(null), cancellationToken);

    public Task Handle(GeneralCoverExtended extended, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(BusinessUnits.General, extended.PolicyId, nameof(GeneralCoverExtended), h => h.Extend(extended.NewPeriodEnd), cancellationToken);

    public Task Handle(LifePolicyLapsed lapsed, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(BusinessUnits.Life, lapsed.PolicyId, nameof(LifePolicyLapsed), h => h.End(), cancellationToken);

    public Task Handle(LifePolicyReinstated reinstated, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(BusinessUnits.Life, reinstated.PolicyId, nameof(LifePolicyReinstated), h => h.Reinstate(reinstated.TermEndDate), cancellationToken);

    private async Task Change(string businessUnit, Guid policyId, string eventName, Action<CustomerHolding> change, CancellationToken cancellationToken)
    {
        if (await holdings.Holding(businessUnit, policyId, cancellationToken) is not { } holding)
        {
            // A policy issued before the read model existed isn't held, so neither is its change.
            logger.LogInformation("Policy {PolicyId}'s {Event} was not applied: its issue is not in the holdings read model", policyId, eventName);
            return;
        }

        change(holding);
    }
}
