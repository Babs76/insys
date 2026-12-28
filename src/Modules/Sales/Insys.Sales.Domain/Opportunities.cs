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
}

public sealed record OpportunityCreated(Guid OpportunityId, Guid PartyId, string ProductCode, decimal ExpectedPremium, string Currency, string StageCode, Guid OwnerUserId,
    string? TeamCode, DateTimeOffset OccurredAt) : IDomainEvent;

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

    public Guid OwnerUserId { get; private set; }

    public string? TeamCode { get; private set; }

    public string? LostReasonCode { get; private set; }

    public IReadOnlyList<OpportunityStageEntry> Stages => _stages;

    public Money Premium => Money.Of(ExpectedPremium, Currency);

    public bool IsClosed => StageKind is PipelineStageKind.Won or PipelineStageKind.Lost;

    /// <summary>Command CreateOpportunity: it starts at the pipeline's first open stage.</summary>
    public static Result<Opportunity> Create(Guid id, Guid partyId, string productCode, Money expectedPremium, PipelineStage firstStage, Guid ownerUserId, string? teamCode,
        DateTimeOffset now, DateOnly today)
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
            Currency = expectedPremium.Currency.Code, StageCode = firstStage.Code, StageKind = firstStage.Kind, OwnerUserId = Guard.NotEmpty(ownerUserId), TeamCode = teamCode,
        };
        opportunity._stages.Add(OpportunityStageEntry.Enter(opportunity.Id, firstStage, now, today));
        opportunity.Raise(new OpportunityCreated(opportunity.Id, partyId, opportunity.ProductCode, opportunity.ExpectedPremium, opportunity.Currency, firstStage.Code, ownerUserId,
            teamCode, now));
        return opportunity;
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

    /// <summary>Command CreateProspect; the caller checks the party holds the PROSPECT role and the codes are in force.</summary>
    public static Prospect Create(Guid id, Guid partyId, string sourceCode, string channelCode, Guid ownerUserId, string? teamCode)
    {
        var prospect = new Prospect
        {
            Id = Guard.NotEmpty(id), PartyId = Guard.NotEmpty(partyId), SourceCode = Guard.MaxLength(sourceCode, 20), ChannelCode = Guard.MaxLength(channelCode, 20),
            OwnerUserId = Guard.NotEmpty(ownerUserId), TeamCode = teamCode,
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
