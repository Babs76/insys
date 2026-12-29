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

/// <summary>What a pipeline stage means (SAL-002): still open, a quote raised, won (a policy) or lost (with a reason, SAL-004).</summary>
public enum PipelineStageKind
{
    Open,
    Quotation,
    Won,
    Lost,
}

/// <summary>A stage of the tenant's pipeline in force (sales.cfg_pipeline_stages), as a command uses it.</summary>
public sealed record PipelineStage(string Code, int Order, PipelineStageKind Kind)
{
    /// <summary>Won and lost end the opportunity.</summary>
    public bool Closes => Kind is PipelineStageKind.Won or PipelineStageKind.Lost;
}

public static class SalesErrorCodes
{
    [ErrorCode(422, "error.sales.prospect_role_missing", Means = "The party doesn't hold the PROSPECT role in Party today, so it can't be recorded as a prospect.",
        Remedy = "Give the party the PROSPECT role on its page in Party, then record the prospect again.")]
    public const string ProspectRoleMissing = "SALES_PROSPECT_ROLE_MISSING";

    [ErrorCode(409, "error.sales.prospect_exists", Means = "The party is already recorded as a prospect.",
        Remedy = "Open the existing prospect, and reassign it if someone else should follow it up.")]
    public const string ProspectExists = "SALES_PROSPECT_EXISTS";

    [ErrorCode(422, "error.sales.code_not_in_force", Means = "A source, channel, team, stage or lost reason isn't in force in your organisation's sales configuration today.",
        Remedy = "Choose a value from the current list, or ask whoever maintains the sales configuration to add it.")]
    public const string CodeNotInForce = "SALES_CODE_NOT_IN_FORCE";

    [ErrorCode(422, "error.sales.no_open_stage", Means = "The pipeline has no open stage in force today, so a new opportunity has nowhere to start.",
        Remedy = "Ask whoever maintains the sales configuration to put an OPEN pipeline stage in force.")]
    public const string NoOpenStage = "SALES_NO_OPEN_STAGE";

    [ErrorCode(422, "error.sales.owner_not_active", Means = "The owner isn't an active user holding a role today, so the record can't be assigned to them.",
        Remedy = "Choose an active sales officer as the owner.")]
    public const string OwnerNotActive = "SALES_OWNER_NOT_ACTIVE";

    [ErrorCode(422, "error.sales.product_not_on_sale", Means = "The product isn't on sale today, so an opportunity can't be opened for it.",
        Remedy = "Choose a product that is on sale.")]
    public const string ProductNotOnSale = "SALES_PRODUCT_NOT_ON_SALE";

    [ErrorCode(422, "error.sales.lost_reason_required", Means = "An opportunity moves to a lost stage only with a reason in force (SAL-004).",
        Remedy = "Choose why the opportunity was lost from the current list of lost reasons.")]
    public const string LostReasonRequired = "SALES_LOST_REASON_REQUIRED";

    [ErrorCode(409, "error.sales.opportunity_closed", Means = "The opportunity is already won or lost, so its stage no longer changes.",
        Remedy = "Open a new opportunity if the prospect or customer is interested again.")]
    public const string OpportunityClosed = "SALES_OPPORTUNITY_CLOSED";

    [ErrorCode(409, "error.sales.stage_unchanged", Means = "The opportunity is already at that stage.",
        Remedy = "Choose a different stage.")]
    public const string StageUnchanged = "SALES_STAGE_UNCHANGED";

    [ErrorCode(422, "error.sales.quote_not_found", Means = "No quote or proposal with that id was found in the domain given.",
        Remedy = "Check the domain and the quote or proposal, then link it again.")]
    public const string QuoteNotFound = "SALES_QUOTE_NOT_FOUND";

    [ErrorCode(422, "error.sales.quote_mismatch", Means = "The quote or proposal is for another party or another product than the opportunity.",
        Remedy = "Link a quote or proposal for the opportunity's party and product, or open an opportunity for the one you have.")]
    public const string QuoteMismatch = "SALES_QUOTE_MISMATCH";

    [ErrorCode(409, "error.sales.quote_linked", Means = "The quote or proposal is already linked to an opportunity, so it can't be linked again.",
        Remedy = "Open the opportunity it is linked to.")]
    public const string QuoteLinked = "SALES_QUOTE_LINKED";

    [ErrorCode(422, "error.sales.tender_dates_invalid", Means = "A tender's closing date is today or later, and each reminder falls due on or before the closing date, not before today.",
        Remedy = "Correct the closing date or the reminder dates, then save the tender again.")]
    public const string TenderDatesInvalid = "SALES_TENDER_DATES_INVALID";

    [ErrorCode(409, "error.sales.tender_closed", Means = "The tender's outcome is already recorded, so it no longer changes.",
        Remedy = "Record a new tender if the opportunity is tendered again.")]
    public const string TenderClosed = "SALES_TENDER_CLOSED";

    [ErrorCode(409, "error.sales.target_overlaps", Means = "A target for the same branch, business unit, class and sales officer already covers part of that period.",
        Remedy = "Change the existing target's amount, or choose a period it doesn't cover.")]
    public const string TargetOverlaps = "SALES_TARGET_OVERLAPS";

    [ErrorCode(422, "error.sales.target_dimension_unknown", Means = "The branch isn't a branch of your organisation structure today, or the class isn't in your product taxonomy today.",
        Remedy = "Choose a branch and a class from the current lists.")]
    public const string TargetDimensionUnknown = "SALES_TARGET_DIMENSION_UNKNOWN";

    [ErrorCode(422, "error.sales.campaign_not_marketing", Means = "The notification type isn't a marketing type in force with a consent purpose, so a campaign can't send it.",
        Remedy = "Choose a marketing notification type in force, or ask whoever maintains the communications configuration to set one up.")]
    public const string CampaignNotMarketing = "SALES_CAMPAIGN_NOT_MARKETING";

    [ErrorCode(422, "error.sales.campaign_dates_invalid", Means = "A campaign starts today or later. A birthday greeting runs to an end date on or after its start; a message or seasonal greeting is sent on its start date and has no end date.",
        Remedy = "Correct the campaign's dates, then save it again.")]
    public const string CampaignDatesInvalid = "SALES_CAMPAIGN_DATES_INVALID";

    [ErrorCode(409, "error.sales.campaign_not_draft", Means = "The campaign is already launched, completed or cancelled, so it can't be launched again.",
        Remedy = "Create a new campaign to send again.")]
    public const string CampaignNotDraft = "SALES_CAMPAIGN_NOT_DRAFT";

    [ErrorCode(409, "error.sales.campaign_closed", Means = "The campaign is already completed or cancelled.",
        Remedy = "Create a new campaign if it should run again.")]
    public const string CampaignClosed = "SALES_CAMPAIGN_CLOSED";

    [ErrorCode(422, "error.sales.campaign_not_launched", Means = "Only a launched or completed campaign can be credited with a lead or an opportunity.",
        Remedy = "Choose a campaign that has been launched, or leave the campaign out.")]
    public const string CampaignNotLaunched = "SALES_CAMPAIGN_NOT_LAUNCHED";
}

/// <summary>The domains an opportunity links to (A-001 note (b)).</summary>
public static class LinkedDomains
{
    public const string General = "GENERAL";
    public const string Life = "LIFE";
    public const string Health = "HEALTH";
}

/// <summary>What an opportunity links to: a General quote, a Life proposal, or the General renewal it was opened for (SAL-005).</summary>
public static class LinkedRecordTypes
{
    public const string Quote = "QUOTE";
    public const string Proposal = "PROPOSAL";
    public const string Renewal = "RENEWAL";
}

public sealed record OpportunityCreated(Guid OpportunityId, Guid PartyId, string ProductCode, decimal ExpectedPremium, string Currency, string StageCode, Guid? OwnerUserId,
    string? TeamCode, DateTimeOffset OccurredAt, Guid? CampaignId = null) : IDomainEvent;

public sealed record OpportunityStageChanged(Guid OpportunityId, string FromStageCode, string ToStageCode, string ToStageKind, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record OpportunityWon(Guid OpportunityId, Guid PartyId, string ProductCode, decimal ExpectedPremium, string Currency, string StageCode, DateTimeOffset OccurredAt)
    : IDomainEvent;

public sealed record OpportunityLost(Guid OpportunityId, Guid PartyId, string ProductCode, string StageCode, string LostReasonCode, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Entity OpportunityStageEntry (sales.opportunity_stage_entry): a stage the opportunity entered, when, and on which business date. Insert-only.</summary>
public sealed class OpportunityStageEntry : Entity<Guid>, ITenantScoped
{
    private OpportunityStageEntry()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid OpportunityId { get; private set; }

    public string StageCode { get; private set; } = "";

    public PipelineStageKind StageKind { get; private set; }

    public DateTimeOffset EnteredAt { get; private set; }

    /// <summary>The tenant's business date it was entered on (ADR-025), from which days in the stage count.</summary>
    public DateOnly EnteredOn { get; private set; }

    internal static OpportunityStageEntry Enter(Guid opportunityId, PipelineStage stage, DateTimeOffset now, DateOnly today) =>
        new() { Id = Guid.CreateVersion7(), OpportunityId = opportunityId, StageCode = stage.Code, StageKind = stage.Kind, EnteredAt = now, EnteredOn = today };
}

/// <summary>
/// Entity OpportunityLink (sales.opportunity_link): a General quote or renewal, or a Life proposal, the opportunity is linked to, by its id and its own
/// number (<see cref="RecordRef"/>: a General quote's number, shared by its versions; a proposal's number; a renewing policy's number). Insert-only.
/// </summary>
public sealed class OpportunityLink : Entity<Guid>, ITenantScoped
{
    private OpportunityLink()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid OpportunityId { get; private set; }

    public string Domain { get; private set; } = "";

    public string RecordType { get; private set; } = "";

    public Guid RecordId { get; private set; }

    public string RecordRef { get; private set; } = "";

    public DateTimeOffset LinkedAt { get; private set; }

    internal static OpportunityLink Of(Guid opportunityId, string domain, string recordType, Guid recordId, string recordRef, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(), OpportunityId = opportunityId, Domain = Guard.MaxLength(domain, 10), RecordType = Guard.MaxLength(recordType, 10),
            RecordId = Guard.NotEmpty(recordId), RecordRef = Guard.MaxLength(recordRef, 30), LinkedAt = now,
        };

    public bool Names(string domain, string recordType, Guid recordId, string recordRef) =>
        Domain == domain && RecordType == recordType && (RecordId == recordId || RecordRef == recordRef);
}

/// <summary>Days in one stage (SAL-002): from the business date it was entered to the one the next stage was entered, or to today for the current stage.</summary>
public sealed record StageDays(string StageCode, PipelineStageKind StageKind, DateTimeOffset EnteredAt, DateOnly EnteredOn, DateOnly? LeftOn, int Days);

/// <summary>
/// The Opportunity aggregate (sales.opportunity; SAL-002 to SAL-004): a prospect or customer party, a product, the expected premium in its currency,
/// the current stage of the tenant's pipeline and the history of the stages it entered, its owner (a sales officer) and team, and why it was lost.
/// A won or lost opportunity is closed: its stage no longer changes.
/// </summary>
public sealed class Opportunity : AggregateRoot<Guid>
{
    private readonly List<OpportunityStageEntry> _stages = [];
    private readonly List<OpportunityLink> _links = [];

    private Opportunity()
    {
    }

    public Guid PartyId { get; private set; }

    public string ProductCode { get; private set; } = "";

    /// <summary>The expected premium's amount, in <see cref="Currency"/> (DBA-012: decimal, never float).</summary>
    public decimal ExpectedPremium { get; private set; }

    public string Currency { get; private set; } = "";

    public string StageCode { get; private set; } = "";

    public PipelineStageKind StageKind { get; private set; }

    /// <summary>The sales officer; null for a renewal's opportunity until someone assigns it (SAL-005, OQ-225).</summary>
    public Guid? OwnerUserId { get; private set; }

    public string? TeamCode { get; private set; }

    public string? LostReasonCode { get; private set; }

    /// <summary>The campaign the opportunity is credited to, when it came from one (SAL-010).</summary>
    public Guid? CampaignId { get; private set; }

    public IReadOnlyList<OpportunityStageEntry> Stages => _stages;

    public IReadOnlyList<OpportunityLink> Links => _links;

    public Money Premium => Money.Of(ExpectedPremium, Currency);

    public bool IsClosed => StageKind is PipelineStageKind.Won or PipelineStageKind.Lost;

    /// <summary>Command CreateOpportunity: it starts at the pipeline's first open stage.</summary>
    public static Result<Opportunity> Create(Guid id, Guid partyId, string productCode, Money expectedPremium, PipelineStage firstStage, Guid? ownerUserId, string? teamCode,
        DateTimeOffset now, DateOnly today, Guid? campaignId = null)
    {
        if (expectedPremium.IsNegative)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The expected premium is not negative.");
        }

        if (firstStage.Kind != PipelineStageKind.Open)
        {
            return Error.Validation(SalesErrorCodes.NoOpenStage, "An opportunity starts at an open stage.");
        }

        var opportunity = new Opportunity
        {
            Id = Guard.NotEmpty(id), PartyId = Guard.NotEmpty(partyId), ProductCode = Guard.MaxLength(productCode, 20), ExpectedPremium = expectedPremium.Amount,
            Currency = expectedPremium.Currency.Code, StageCode = firstStage.Code, StageKind = firstStage.Kind, OwnerUserId = ownerUserId is { } owner ? Guard.NotEmpty(owner) : null, TeamCode = teamCode,
            CampaignId = campaignId is { } campaign ? Guard.NotEmpty(campaign) : null,
        };
        opportunity._stages.Add(OpportunityStageEntry.Enter(opportunity.Id, firstStage, now, today));
        opportunity.Raise(new OpportunityCreated(opportunity.Id, partyId, opportunity.ProductCode, opportunity.ExpectedPremium, opportunity.Currency, firstStage.Code, ownerUserId,
            teamCode, now, opportunity.CampaignId));
        return opportunity;
    }

    /// <summary>
    /// From GeneralRenewalOpened (SAL-005): the renewing policy's opportunity, for its policyholder and product, at the pipeline's first open stage,
    /// linked to the renewal. It has no owner until someone assigns it.
    /// TODO(spec): design note (b) assigns it to "the policy's sales officer", which no record holds (OQ-225).
    /// </summary>
    public static Result<Opportunity> OpenForRenewal(Guid id, Guid renewalId, string policyNumber, Guid partyId, string productCode, Money expectedPremium,
        PipelineStage firstStage, DateTimeOffset now, DateOnly today)
    {
        var created = Create(id, partyId, productCode, expectedPremium, firstStage, null, null, now, today);
        if (created.IsSuccess)
        {
            created.Value._links.Add(OpportunityLink.Of(created.Value.Id, LinkedDomains.General, LinkedRecordTypes.Renewal, renewalId, policyNumber, now));
        }

        return created;
    }

    /// <summary>
    /// Command LinkQuote (SAL-002): link a quote or proposal, checked by the caller in its own module. An open opportunity at an OPEN stage moves to
    /// <paramref name="quotationStage"/>, the pipeline's first QUOTATION stage in force, when there is one; at a QUOTATION stage already, it stays there.
    /// A record links once; a closed opportunity takes no links.
    /// </summary>
    public Result Link(string domain, string recordType, Guid recordId, string recordRef, PipelineStage? quotationStage, DateTimeOffset now, DateOnly today)
    {
        if (IsClosed)
        {
            return Error.Conflict(SalesErrorCodes.OpportunityClosed, $"The opportunity is {StageKind.ToString().ToLowerInvariant()} and closed.");
        }

        if (_links.Any(l => l.Names(domain, recordType, recordId, recordRef)))
        {
            return Error.Conflict(SalesErrorCodes.QuoteLinked, $"{recordRef} is already linked to this opportunity.");
        }

        if (quotationStage is not null && quotationStage.Kind != PipelineStageKind.Quotation)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"Stage {quotationStage.Code} is not a quotation stage.");
        }

        _links.Add(OpportunityLink.Of(Id, domain, recordType, recordId, recordRef, now));
        MarkChanged();
        return quotationStage is not null && StageKind == PipelineStageKind.Open ? MoveTo(quotationStage, null, now, today) : Result.Success();
    }

    /// <summary>
    /// A linked quote, proposal or renewal became a policy (SAL-002): the open opportunity moves to <paramref name="wonStage"/>, the pipeline's first WON stage
    /// in force, and raises OpportunityWon. A closed opportunity is left as it is.
    /// </summary>
    public Result Win(PipelineStage wonStage, DateTimeOffset now, DateOnly today)
    {
        if (wonStage.Kind != PipelineStageKind.Won)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"Stage {wonStage.Code} is not a won stage.");
        }

        return IsClosed
            ? Error.Conflict(SalesErrorCodes.OpportunityClosed, $"The opportunity is {StageKind.ToString().ToLowerInvariant()} and closed.")
            : MoveTo(wonStage, null, now, today);
    }

    /// <summary>
    /// Command MoveToStage (SAL-002): to any other stage in force while the opportunity is open. A lost stage needs a lost reason in force (SAL-004);
    /// the caller checks the reason is in force, and passes it only for a lost stage.
    /// </summary>
    public Result MoveTo(PipelineStage stage, string? lostReasonCode, DateTimeOffset now, DateOnly today)
    {
        if (IsClosed)
        {
            // TODO(spec): whether a won or lost opportunity can be reopened (OQ-224 item 3). Refused until decided.
            return Error.Conflict(SalesErrorCodes.OpportunityClosed, $"The opportunity is {StageKind.ToString().ToLowerInvariant()} and closed.");
        }

        if (stage.Code == StageCode)
        {
            return Error.Conflict(SalesErrorCodes.StageUnchanged, $"The opportunity is already at {stage.Code}.");
        }

        if (stage.Kind == PipelineStageKind.Lost && string.IsNullOrWhiteSpace(lostReasonCode))
        {
            return Error.Validation(SalesErrorCodes.LostReasonRequired, "A lost opportunity records why it was lost (SAL-004).");
        }

        if (stage.Kind != PipelineStageKind.Lost && lostReasonCode is not null)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A lost reason is given only for a lost stage.");
        }

        var from = StageCode;
        StageCode = stage.Code;
        StageKind = stage.Kind;
        LostReasonCode = stage.Kind == PipelineStageKind.Lost ? lostReasonCode : null;
        _stages.Add(OpportunityStageEntry.Enter(Id, stage, now, today));
        Raise(new OpportunityStageChanged(Id, from, stage.Code, stage.Kind.ToString().ToUpperInvariant(), now));
        if (stage.Kind == PipelineStageKind.Won)
        {
            Raise(new OpportunityWon(Id, PartyId, ProductCode, ExpectedPremium, Currency, stage.Code, now));
        }
        else if (stage.Kind == PipelineStageKind.Lost)
        {
            Raise(new OpportunityLost(Id, PartyId, ProductCode, stage.Code, lostReasonCode!, now));
        }

        return Result.Success();
    }

    /// <summary>Command AssignOpportunity (SAL-003): to a sales officer and, optionally, a team. A closed opportunity may still be reassigned.</summary>
    public Result Assign(Guid ownerUserId, string? teamCode)
    {
        if (ownerUserId == OwnerUserId && teamCode == TeamCode)
        {
            return Result.Success();
        }

        OwnerUserId = Guard.NotEmpty(ownerUserId);
        TeamCode = teamCode;
        MarkChanged();
        return Result.Success();
    }

    /// <summary>
    /// Days in each stage (SAL-002), in the order entered: from its business date entered to the next stage's, or to <paramref name="today"/> (the
    /// tenant's business date, ADR-025) for the current stage, closed or not.
    /// </summary>
    public IReadOnlyList<StageDays> DaysInStages(DateOnly today) => DaysIn(_stages, today);

    public static IReadOnlyList<StageDays> DaysIn(IEnumerable<OpportunityStageEntry> entries, DateOnly today)
    {
        var ordered = entries.OrderBy(e => e.EnteredAt).ThenBy(e => e.Id).ToList();
        return ordered.Select((entry, i) =>
        {
            DateOnly? left = i + 1 < ordered.Count ? ordered[i + 1].EnteredOn : null;
            var end = left ?? today;
            return new StageDays(entry.StageCode, entry.StageKind, entry.EnteredAt, entry.EnteredOn, left, Math.Max(0, end.DayNumber - entry.EnteredOn.DayNumber));
        }).ToList();
    }
}

/// <summary>
/// The Prospect aggregate (sales.prospect; SAL-001, SAL-003): Sales' own record of a party that holds the PROSPECT role in Party, with where it came
/// from (source), the channel it is sold through, and its owner and team. The person or organisation stays Party's.
/// </summary>
public sealed class Prospect : AggregateRoot<Guid>
{
    private Prospect()
    {
    }

    public Guid PartyId { get; private set; }

    public string SourceCode { get; private set; } = "";

    public string ChannelCode { get; private set; } = "";

    public Guid OwnerUserId { get; private set; }

    public string? TeamCode { get; private set; }

    /// <summary>The campaign the lead is credited to, when it came from one (SAL-010).</summary>
    public Guid? CampaignId { get; private set; }

    /// <summary>Command CreateProspect; the caller checks the party holds the PROSPECT role, the codes are in force and the campaign is launched.</summary>
    public static Prospect Create(Guid id, Guid partyId, string sourceCode, string channelCode, Guid ownerUserId, string? teamCode, Guid? campaignId = null)
    {
        var prospect = new Prospect
        {
            Id = Guard.NotEmpty(id), PartyId = Guard.NotEmpty(partyId), SourceCode = Guard.MaxLength(sourceCode, 20), ChannelCode = Guard.MaxLength(channelCode, 20),
            OwnerUserId = Guard.NotEmpty(ownerUserId), TeamCode = teamCode, CampaignId = campaignId is { } campaign ? Guard.NotEmpty(campaign) : null,
        };
        prospect.MarkChanged();
        return prospect;
    }

    /// <summary>Command AssignProspect (SAL-003): to a sales officer and, optionally, a team.</summary>
    public Result Assign(Guid ownerUserId, string? teamCode)
    {
        if (ownerUserId == OwnerUserId && teamCode == TeamCode)
        {
            return Result.Success();
        }

        OwnerUserId = Guard.NotEmpty(ownerUserId);
        TeamCode = teamCode;
        MarkChanged();
        return Result.Success();
    }
}
