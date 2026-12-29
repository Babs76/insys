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
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.General.Contracts;
using Insys.Identity.Contracts;
using Insys.Life.Contracts;
using Insys.Party.Contracts;
using Insys.ProductFactory.Contracts;
using Insys.Sales.Domain;
using Microsoft.Extensions.Logging;

namespace Insys.Sales.Application;

/// <summary>The Sales module's tenant code lists (A-001 note (b)), as their tables name them.</summary>
public static class SalesCodeLists
{
    public const string PipelineStages = "sales.cfg_pipeline_stages";
    public const string LostReasons = "sales.cfg_lost_reasons";
    public const string ProspectSources = "sales.cfg_prospect_sources";
    public const string SalesChannels = "sales.cfg_sales_channels";
    public const string SalesTeams = "sales.cfg_sales_teams";
    public const string Products = "product.cfg_product_definitions_and_versions";
}

public interface ISalesRepository
{
    Task<Prospect?> Prospect(Guid id, CancellationToken cancellationToken);

    Task<bool> ProspectExistsFor(Guid partyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Prospect>> Prospects(ListProspects query, CancellationToken cancellationToken);

    void Add(Prospect prospect);

    Task<Opportunity?> Opportunity(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<OpportunitySummary>> Opportunities(ListOpportunities query, AccessScope scope, CancellationToken cancellationToken);

    /// <summary>The opportunities linked to the record, by its id or, when given, its number (a General quote's versions share its number).</summary>
    Task<IReadOnlyList<Opportunity>> LinkedTo(string domain, string recordType, Guid recordId, string? recordRef, CancellationToken cancellationToken);

    void Add(Opportunity opportunity);
}

/// <summary>The Sales code lists in force on a day (tenant static data).</summary>
public interface ISalesCodes
{
    Task<PipelineStage?> Stage(string stageCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The stages in force, in pipeline order.</summary>
    Task<IReadOnlyList<PipelineStage>> Stages(DateOnly day, CancellationToken cancellationToken);

    /// <summary>Whether the code is in force in the list (one of <see cref="SalesCodeLists"/>' sales tables other than the stages).</summary>
    Task<bool> InForce(string list, string code, DateOnly day, CancellationToken cancellationToken);
}

public sealed record ProspectView(Guid Id, Guid PartyId, [property: CodeList(SalesCodeLists.ProspectSources, "source_code")] string SourceCode,
    [property: CodeList(SalesCodeLists.SalesChannels, "channel_code")] string ChannelCode, Guid OwnerUserId,
    [property: CodeList(SalesCodeLists.SalesTeams, "team_code")] string? TeamCode, long RowVersion, Guid? CampaignId = null)
{
    public static ProspectView From(Prospect p) => new(p.Id, p.PartyId, p.SourceCode, p.ChannelCode, p.OwnerUserId, p.TeamCode, p.RowVersion, p.CampaignId);
}

/// <summary>
/// A record the opportunity is linked to (SAL-002, SAL-005): a General quote version (QUOTE) or renewal (RENEWAL), or a Life proposal (PROPOSAL), by its id,
/// with its own number: the quote's number (shared by its versions), the proposal's, or the renewing policy's.
/// </summary>
public sealed record OpportunityLinkView([property: OneOf("GENERAL", "LIFE", "HEALTH")] string Domain, [property: OneOf("QUOTE", "PROPOSAL", "RENEWAL")] string RecordType,
    Guid RecordId, string RecordRef, DateTimeOffset LinkedAt);

/// <summary>A stage the opportunity entered, and the days it spent there (SAL-002): to the next stage's business date, or to today for the current one.</summary>
public sealed record OpportunityStageView([property: CodeList(SalesCodeLists.PipelineStages, "stage_code")] string StageCode,
    [property: OneOf("OPEN", "QUOTATION", "WON", "LOST")] string StageKind, DateTimeOffset EnteredAt, DateOnly EnteredOn, DateOnly? LeftOn, int Days);

public sealed record OpportunityView(Guid Id, Guid PartyId, [property: CodeList(SalesCodeLists.Products, "code")] string ProductCode, decimal ExpectedPremium, string Currency,
    [property: CodeList(SalesCodeLists.PipelineStages, "stage_code")] string StageCode, [property: OneOf("OPEN", "QUOTATION", "WON", "LOST")] string StageKind,
    bool Closed, Guid? OwnerUserId, [property: CodeList(SalesCodeLists.SalesTeams, "team_code")] string? TeamCode,
    [property: CodeList(SalesCodeLists.LostReasons, "reason_code")] string? LostReasonCode, int DaysInStage, IReadOnlyList<OpportunityStageView> Stages,
    IReadOnlyList<OpportunityLinkView> Links, long RowVersion, Guid? CampaignId = null)
{
    public static OpportunityView From(Opportunity o, DateOnly today)
    {
        var stages = o.DaysInStages(today).Select(s => new OpportunityStageView(s.StageCode, Kind(s.StageKind), s.EnteredAt, s.EnteredOn, s.LeftOn, s.Days)).ToList();
        return new(o.Id, o.PartyId, o.ProductCode, o.ExpectedPremium, o.Currency, o.StageCode, Kind(o.StageKind), o.IsClosed, o.OwnerUserId, o.TeamCode, o.LostReasonCode,
            stages.Count == 0 ? 0 : stages[^1].Days, stages,
            o.Links.OrderBy(l => l.LinkedAt).ThenBy(l => l.Id).Select(l => new OpportunityLinkView(l.Domain, l.RecordType, l.RecordId, l.RecordRef, l.LinkedAt)).ToList(),
            o.RowVersion, o.CampaignId);
    }

    internal static string Kind(PipelineStageKind kind) => kind.ToString().ToUpperInvariant();
}

/// <summary>An opportunity in a list: its current stage, the business date it entered it and the days since (SAL-002).</summary>
public sealed record OpportunitySummary(Guid Id, Guid PartyId, [property: CodeList(SalesCodeLists.Products, "code")] string ProductCode, decimal ExpectedPremium, string Currency,
    [property: CodeList(SalesCodeLists.PipelineStages, "stage_code")] string StageCode, [property: OneOf("OPEN", "QUOTATION", "WON", "LOST")] string StageKind,
    Guid? OwnerUserId, [property: CodeList(SalesCodeLists.SalesTeams, "team_code")] string? TeamCode,
    [property: CodeList(SalesCodeLists.LostReasons, "reason_code")] string? LostReasonCode, DateOnly StageEnteredOn, int DaysInStage, long RowVersion,
    Guid? CampaignId = null);

/// <summary>
/// Command CreateProspect (SAL-001): for a party that holds the PROSPECT role in Party. The owner is the caller unless another is given. A lead from a campaign is
/// credited to it (SAL-010).
/// </summary>
public sealed record CreateProspect(Guid PartyId, [property: CodeList(SalesCodeLists.ProspectSources, "source_code")] string SourceCode,
    [property: CodeList(SalesCodeLists.SalesChannels, "channel_code")] string ChannelCode, Guid? OwnerUserId,
    [property: CodeList(SalesCodeLists.SalesTeams, "team_code")] string? TeamCode, Guid? CampaignId = null) : ICommand<ProspectView>;

/// <summary>Command AssignProspect (SAL-003): to a sales officer and, optionally, a team. If-Match is compared by the unit of work.</summary>
public sealed record AssignProspect(Guid ProspectId, Guid OwnerUserId, [property: CodeList(SalesCodeLists.SalesTeams, "team_code")] string? TeamCode) : ICommand<ProspectView>;

public sealed record GetProspect(Guid ProspectId) : IQuery<ProspectView>;

public sealed record ListProspects(Guid? OwnerUserId, string? TeamCode, Guid? PartyId, Guid? AfterId, int Limit, Guid? CampaignId = null) : IQuery<IReadOnlyList<ProspectView>>;

/// <summary>
/// Command CreateOpportunity (SAL-002): for a party (a prospect or a customer), on a product on sale, with the expected premium in its currency.
/// It starts at the pipeline's first open stage. The owner is the caller unless another is given. One from a campaign is credited to it, and so are its quotes and
/// policies (SAL-010).
/// </summary>
public sealed record CreateOpportunity(Guid PartyId, [property: CodeList(SalesCodeLists.Products, "code")] string ProductCode, decimal ExpectedPremium, string Currency,
    Guid? OwnerUserId, [property: CodeList(SalesCodeLists.SalesTeams, "team_code")] string? TeamCode, Guid? CampaignId = null) : ICommand<OpportunityView>;

/// <summary>Command MoveToStage (SAL-002): to another stage in force; a lost stage needs a lost reason in force (SAL-004).</summary>
public sealed record MoveOpportunityStage(Guid OpportunityId, [property: CodeList(SalesCodeLists.PipelineStages, "stage_code")] string StageCode,
    [property: CodeList(SalesCodeLists.LostReasons, "reason_code")] string? LostReasonCode) : ICommand<OpportunityView>;

/// <summary>Command MarkLost (SAL-004): to the lost stage given, or the pipeline's first lost stage in force, with a lost reason in force.</summary>
public sealed record MarkOpportunityLost(Guid OpportunityId, [property: CodeList(SalesCodeLists.LostReasons, "reason_code")] string LostReasonCode,
    [property: CodeList(SalesCodeLists.PipelineStages, "stage_code")] string? StageCode) : ICommand<OpportunityView>;

/// <summary>Command AssignOpportunity (SAL-003): to a sales officer and, optionally, a team.</summary>
public sealed record AssignOpportunity(Guid OpportunityId, Guid OwnerUserId, [property: CodeList(SalesCodeLists.SalesTeams, "team_code")] string? TeamCode)
    : ICommand<OpportunityView>;

/// <summary>
/// Command LinkQuote (SAL-002): link a General quote version or a Life proposal, checked through its module's contract, for the opportunity's party and
/// product. An opportunity at an OPEN stage moves to the pipeline's first QUOTATION stage in force, if there is one.
/// </summary>
public sealed record LinkOpportunityQuote(Guid OpportunityId, [property: OneOf("GENERAL", "LIFE", "HEALTH")] string Domain, Guid QuoteId) : ICommand<OpportunityView>;

public sealed record GetOpportunity(Guid OpportunityId) : IQuery<OpportunityView>;

/// <summary>Opportunities, by owner, team, party, stage or whether still open, oldest first, with cursor paging.</summary>
public sealed record ListOpportunities(Guid? OwnerUserId, string? TeamCode, Guid? PartyId, string? StageCode, bool? Open, Guid? AfterId, int Limit,
    Guid? CampaignId = null) : IQuery<IReadOnlyList<OpportunitySummary>>;

public sealed class CreateProspectValidator : AbstractValidator<CreateProspect>
{
    public CreateProspectValidator()
    {
        RuleFor(c => c.PartyId).NotEmpty();
        RuleFor(c => c.SourceCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.ChannelCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.OwnerUserId).Must(o => o != Guid.Empty).WithMessage("The owner, when given, is a user's id.");
        RuleFor(c => c.TeamCode).MaximumLength(20);
    }
}

public sealed class AssignProspectValidator : AbstractValidator<AssignProspect>
{
    public AssignProspectValidator()
    {
        RuleFor(c => c.OwnerUserId).NotEmpty();
        RuleFor(c => c.TeamCode).MaximumLength(20);
    }
}

public sealed class CreateOpportunityValidator : AbstractValidator<CreateOpportunity>
{
    public CreateOpportunityValidator()
    {
        RuleFor(c => c.PartyId).NotEmpty();
        RuleFor(c => c.ProductCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.ExpectedPremium).GreaterThanOrEqualTo(0m).PrecisionScale(18, 2, true);
        RuleFor(c => c.Currency).NotEmpty().Matches("^[A-Z]{3}$").WithMessage("The currency is an ISO 4217 code, three capital letters.");
        RuleFor(c => c.OwnerUserId).Must(o => o != Guid.Empty).WithMessage("The owner, when given, is a user's id.");
        RuleFor(c => c.TeamCode).MaximumLength(20);
    }
}

public sealed class MoveOpportunityStageValidator : AbstractValidator<MoveOpportunityStage>
{
    public MoveOpportunityStageValidator()
    {
        RuleFor(c => c.StageCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.LostReasonCode).MaximumLength(20);
    }
}

public sealed class MarkOpportunityLostValidator : AbstractValidator<MarkOpportunityLost>
{
    public MarkOpportunityLostValidator()
    {
        RuleFor(c => c.LostReasonCode).MaximumLength(20); // an empty reason is refused as SALES_LOST_REASON_REQUIRED (SAL-004)
        RuleFor(c => c.StageCode).MaximumLength(20);
    }
}

public sealed class LinkOpportunityQuoteValidator : AbstractValidator<LinkOpportunityQuote>
{
    public LinkOpportunityQuoteValidator()
    {
        RuleFor(c => c.Domain).NotEmpty().Must(d => d is LinkedDomains.General or LinkedDomains.Life or LinkedDomains.Health)
            .WithMessage("The domain is GENERAL, LIFE or HEALTH.");
        RuleFor(c => c.QuoteId).NotEmpty();
    }
}

public sealed class AssignOpportunityValidator : AbstractValidator<AssignOpportunity>
{
    public AssignOpportunityValidator()
    {
        RuleFor(c => c.OwnerUserId).NotEmpty();
        RuleFor(c => c.TeamCode).MaximumLength(20);
    }
}

/// <summary>The checks the Sales commands share: the caller, the owner and the codes in force.</summary>
public sealed class SalesChecks(ISalesCodes codes, IUserRoleQuery roles, IExecutionContext execution, ITenantContext tenant)
{
    public Result<Guid> Caller() =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "This is done by an identified user.");

    /// <summary>
    /// The owner given, or else the caller. An owner is an active user holding a role today.
    /// TODO(spec): whether the owner must hold a sales function, not only some role (OQ-224 item 4).
    /// </summary>
    public async Task<Result<Guid>> Owner(Guid? given, CancellationToken cancellationToken)
    {
        Guid owner;
        if (given is { } chosen)
        {
            owner = chosen;
        }
        else if (Caller() is { IsSuccess: true } caller)
        {
            owner = caller.Value;
        }
        else
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "An owner is given when the caller is not a user.");
        }

        return (await roles.EffectiveRoles(tenant.RequireTenantId(), owner, cancellationToken)).Count > 0
            ? owner
            : Error.Validation(SalesErrorCodes.OwnerNotActive, "The owner is not an active user holding a role today.");
    }

    public async Task<Result> InForce(string list, string field, string? code, DateOnly day, CancellationToken cancellationToken) =>
        code is null || await codes.InForce(list, code, day, cancellationToken)
            ? Result.Success()
            : Error.Validation(SalesErrorCodes.CodeNotInForce, $"{field} {code} is not in force in {list}.");
}

internal sealed class CreateProspectHandler(ISalesRepository sales, SalesChecks checks, CampaignChecks campaigns, IPartyDirectory parties, ITenantContext tenant,
    IBusinessDate businessDate) : ICommandHandler<CreateProspect, ProspectView>
{
    public async Task<Result<ProspectView>> Handle(CreateProspect command, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        if (!await parties.HoldsRole(tenant.RequireTenantId(), command.PartyId, PartyRoleCodes.Prospect, today, cancellationToken))
        {
            return Error.Validation(SalesErrorCodes.ProspectRoleMissing, "The party does not hold the PROSPECT role in Party today.");
        }

        if (await sales.ProspectExistsFor(command.PartyId, cancellationToken))
        {
            // TODO(spec): one prospect record per party (OQ-224 item 1).
            return Error.Conflict(SalesErrorCodes.ProspectExists, "The party is already a prospect.");
        }

        foreach (var (list, field, code) in new[]
                 {
                     (SalesCodeLists.ProspectSources, "sourceCode", (string?)command.SourceCode), (SalesCodeLists.SalesChannels, "channelCode", command.ChannelCode),
                     (SalesCodeLists.SalesTeams, "teamCode", command.TeamCode),
                 })
        {
            var inForce = await checks.InForce(list, field, code, today, cancellationToken);
            if (inForce.IsFailure)
            {
                return inForce.Error;
            }
        }

        var owner = await checks.Owner(command.OwnerUserId, cancellationToken);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var campaign = await campaigns.Attributable(command.CampaignId, cancellationToken);
        if (campaign.IsFailure)
        {
            return campaign.Error;
        }

        var prospect = Prospect.Create(Guid.CreateVersion7(), command.PartyId, command.SourceCode, command.ChannelCode, owner.Value, command.TeamCode, command.CampaignId);
        sales.Add(prospect);
        return ProspectView.From(prospect);
    }
}

internal sealed class AssignProspectHandler(ISalesRepository sales, SalesChecks checks, IBusinessDate businessDate, IAuditTrail audit)
    : ICommandHandler<AssignProspect, ProspectView>
{
    public async Task<Result<ProspectView>> Handle(AssignProspect command, CancellationToken cancellationToken)
    {
        if (await sales.Prospect(command.ProspectId, cancellationToken) is not { } prospect)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The prospect was not found.");
        }

        var team = await checks.InForce(SalesCodeLists.SalesTeams, "teamCode", command.TeamCode, businessDate.Today, cancellationToken);
        if (team.IsFailure)
        {
            return team.Error;
        }

        var owner = await checks.Owner(command.OwnerUserId, cancellationToken);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        audit.Record(new AuditEntry("SALES", "AssignProspect", nameof(Prospect), prospect.Id.ToString(),
            new Dictionary<string, string?> { ["ownerUserId"] = owner.Value.ToString(), ["teamCode"] = command.TeamCode }));
        var result = prospect.Assign(owner.Value, command.TeamCode);
        return result.IsFailure ? result.Error : ProspectView.From(prospect);
    }
}

internal sealed class CreateOpportunityHandler(ISalesRepository sales, ISalesCodes codes, SalesChecks checks, CampaignChecks campaigns, IPartyDirectory parties,
    ISellableProducts products, ITenantContext tenant, IExecutionContext execution, IBusinessDate businessDate, IClock clock) : ICommandHandler<CreateOpportunity, OpportunityView>
{
    public async Task<Result<OpportunityView>> Handle(CreateOpportunity command, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        var tenantId = tenant.RequireTenantId();
        if (!await parties.Exists(tenantId, command.PartyId, cancellationToken))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The party was not found.");
        }

        // TODO(spec): an opportunity is for a product on sale today (OQ-224 item 2).
        if (await products.Sellable(tenantId, command.ProductCode, null, today, cancellationToken) is null)
        {
            return Error.Validation(SalesErrorCodes.ProductNotOnSale, $"{command.ProductCode} is not on sale today.");
        }

        if (!execution.CurrentScope.Allows(command.ProductCode, null))
        {
            return Error.Forbidden(ErrorCodes.Forbidden, "The product is outside your scope.");
        }

        var team = await checks.InForce(SalesCodeLists.SalesTeams, "teamCode", command.TeamCode, today, cancellationToken);
        if (team.IsFailure)
        {
            return team.Error;
        }

        var owner = await checks.Owner(command.OwnerUserId, cancellationToken);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var campaign = await campaigns.Attributable(command.CampaignId, cancellationToken);
        if (campaign.IsFailure)
        {
            return campaign.Error;
        }

        if ((await codes.Stages(today, cancellationToken)).FirstOrDefault(s => s.Kind == PipelineStageKind.Open) is not { } first)
        {
            return Error.Validation(SalesErrorCodes.NoOpenStage, "The pipeline has no open stage in force today.");
        }

        var created = Opportunity.Create(Guid.CreateVersion7(), command.PartyId, command.ProductCode, Money.Of(command.ExpectedPremium, command.Currency), first, owner.Value,
            command.TeamCode, clock.UtcNow, today, command.CampaignId);
        if (created.IsFailure)
        {
            return created.Error;
        }

        sales.Add(created.Value);
        return OpportunityView.From(created.Value, today);
    }
}

/// <summary>Moving through the pipeline (SAL-002) and marking lost (SAL-004).</summary>
internal sealed class OpportunityStageHandlers(ISalesRepository sales, ISalesCodes codes, IExecutionContext execution, IBusinessDate businessDate, IClock clock)
    : ICommandHandler<MoveOpportunityStage, OpportunityView>, ICommandHandler<MarkOpportunityLost, OpportunityView>
{
    public async Task<Result<OpportunityView>> Handle(MoveOpportunityStage command, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        if (await codes.Stage(command.StageCode, today, cancellationToken) is not { } stage)
        {
            return Error.Validation(SalesErrorCodes.CodeNotInForce, $"Stage {command.StageCode} is not in force.");
        }

        return await Move(command.OpportunityId, stage, command.LostReasonCode, today, cancellationToken);
    }

    public async Task<Result<OpportunityView>> Handle(MarkOpportunityLost command, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        var stages = await codes.Stages(today, cancellationToken);
        var stage = command.StageCode is null
            ? stages.FirstOrDefault(s => s.Kind == PipelineStageKind.Lost)
            : stages.FirstOrDefault(s => s.Code == command.StageCode);
        if (stage is null)
        {
            return Error.Validation(SalesErrorCodes.CodeNotInForce,
                command.StageCode is null ? "The pipeline has no lost stage in force today." : $"Stage {command.StageCode} is not in force.");
        }

        if (stage.Kind != PipelineStageKind.Lost)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"Stage {stage.Code} is not a lost stage.");
        }

        return await Move(command.OpportunityId, stage, command.LostReasonCode, today, cancellationToken);
    }

    private async Task<Result<OpportunityView>> Move(Guid id, PipelineStage stage, string? lostReasonCode, DateOnly today, CancellationToken cancellationToken)
    {
        if (await sales.Opportunity(id, cancellationToken) is not { } opportunity || !execution.CurrentScope.Allows(opportunity.ProductCode, null))
        {
            return Error.NotFound(ErrorCodes.NotFound, "The opportunity was not found.");
        }

        if (stage.Kind == PipelineStageKind.Lost && lostReasonCode is not null && !await codes.InForce(SalesCodeLists.LostReasons, lostReasonCode, today, cancellationToken))
        {
            return Error.Validation(SalesErrorCodes.LostReasonRequired, $"Lost reason {lostReasonCode} is not in force (SAL-004).");
        }

        var moved = opportunity.MoveTo(stage, lostReasonCode, clock.UtcNow, today);
        return moved.IsFailure ? moved.Error : OpportunityView.From(opportunity, today);
    }
}

internal sealed class AssignOpportunityHandler(ISalesRepository sales, SalesChecks checks, IExecutionContext execution, IBusinessDate businessDate, IAuditTrail audit)
    : ICommandHandler<AssignOpportunity, OpportunityView>
{
    public async Task<Result<OpportunityView>> Handle(AssignOpportunity command, CancellationToken cancellationToken)
    {
        if (await sales.Opportunity(command.OpportunityId, cancellationToken) is not { } opportunity || !execution.CurrentScope.Allows(opportunity.ProductCode, null))
        {
            return Error.NotFound(ErrorCodes.NotFound, "The opportunity was not found.");
        }

        var today = businessDate.Today;
        var team = await checks.InForce(SalesCodeLists.SalesTeams, "teamCode", command.TeamCode, today, cancellationToken);
        if (team.IsFailure)
        {
            return team.Error;
        }

        var owner = await checks.Owner(command.OwnerUserId, cancellationToken);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        audit.Record(new AuditEntry("SALES", "AssignOpportunity", nameof(Opportunity), opportunity.Id.ToString(),
            new Dictionary<string, string?> { ["ownerUserId"] = owner.Value.ToString(), ["teamCode"] = command.TeamCode }));
        var result = opportunity.Assign(owner.Value, command.TeamCode);
        return result.IsFailure ? result.Error : OpportunityView.From(opportunity, today);
    }
}

internal sealed class LinkOpportunityQuoteHandler(ISalesRepository sales, ISalesCodes codes, IGeneralSalesRecords general, ILifeSalesRecords life,
    ITenantContext tenant, IExecutionContext execution, IBusinessDate businessDate, IClock clock) : ICommandHandler<LinkOpportunityQuote, OpportunityView>
{
    public async Task<Result<OpportunityView>> Handle(LinkOpportunityQuote command, CancellationToken cancellationToken)
    {
        if (await sales.Opportunity(command.OpportunityId, cancellationToken) is not { } opportunity || !execution.CurrentScope.Allows(opportunity.ProductCode, null))
        {
            return Error.NotFound(ErrorCodes.NotFound, "The opportunity was not found.");
        }

        var tenantId = tenant.RequireTenantId();
        (string Type, string Ref, Guid PartyId, string ProductCode)? record = command.Domain switch
        {
            LinkedDomains.General => await general.Quote(tenantId, command.QuoteId, cancellationToken) is { } q
                ? (LinkedRecordTypes.Quote, q.QuoteNumber, q.ProposerPartyId, q.ProductCode)
                : null,
            LinkedDomains.Life => await life.Proposal(tenantId, command.QuoteId, cancellationToken) is { } p
                ? (LinkedRecordTypes.Proposal, p.ProposalNumber, p.ApplicantPartyId, p.ProductCode)
                : null,
            // TODO(spec): Health keeps no quote or proposal, so nothing can be linked there yet (OQ-225 item 1).
            _ => null,
        };
        if (record is not { } found)
        {
            return command.Domain == LinkedDomains.Health
                ? Error.Validation(ErrorCodes.ValidationFailed, "Health has no quotes or proposals to link yet.")
                : Error.Validation(SalesErrorCodes.QuoteNotFound, $"No {command.Domain} quote or proposal {command.QuoteId} was found.");
        }

        // TODO(spec): a linked quote or proposal is for the opportunity's own party and product (OQ-225 item 2).
        if (found.PartyId != opportunity.PartyId || found.ProductCode != opportunity.ProductCode)
        {
            return Error.Validation(SalesErrorCodes.QuoteMismatch, $"{found.Ref} is for another party or product than the opportunity.");
        }

        if ((await sales.LinkedTo(command.Domain, found.Type, command.QuoteId, found.Ref, cancellationToken)).Any(o => o.Id != opportunity.Id))
        {
            return Error.Conflict(SalesErrorCodes.QuoteLinked, $"{found.Ref} is already linked to another opportunity.");
        }

        var today = businessDate.Today;
        var quotation = (await codes.Stages(today, cancellationToken)).FirstOrDefault(s => s.Kind == PipelineStageKind.Quotation);
        var linked = opportunity.Link(command.Domain, found.Type, command.QuoteId, found.Ref, quotation, clock.UtcNow, today);
        return linked.IsFailure ? linked.Error : OpportunityView.From(opportunity, today);
    }
}

/// <summary>
/// The events that move the pipeline (A-001 note (b)): a linked General quote or Life proposal became a policy, or a linked renewal renewed, so its open
/// opportunity is won (SAL-002); a General renewal opened, so the renewing policy enters the pipeline (SAL-005). With no stage of the kind needed in force,
/// the delivery is parked until the pipeline is configured (ADR-022).
/// </summary>
public sealed class SalesPipelineEvents(ISalesRepository sales, ISalesCodes codes, IGeneralSalesRecords general, ITenantContext tenant, IBusinessDate businessDate,
    IClock clock, ILogger<SalesPipelineEvents> logger) :
    IIntegrationEventHandler<GeneralPolicyIssued>,
    IIntegrationEventHandler<LifePolicyIssued>,
    IIntegrationEventHandler<GeneralRenewalOpened>,
    IIntegrationEventHandler<GeneralRenewalRenewed>
{
    /// <summary>A General policy issued from a quote: the opportunity linked to that quote, by any of its versions, is won.</summary>
    public async Task Handle(GeneralPolicyIssued issued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await general.Policy(tenant.RequireTenantId(), issued.PolicyId, cancellationToken) is { QuoteId: { } quoteId, QuoteNumber: { } quoteNumber })
        {
            await Win(LinkedDomains.General, LinkedRecordTypes.Quote, quoteId, quoteNumber, cancellationToken);
        }
    }

    /// <summary>A Life policy issued from a proposal: the opportunity linked to the proposal is won.</summary>
    public Task Handle(LifePolicyIssued issued, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Win(LinkedDomains.Life, LinkedRecordTypes.Proposal, issued.ProposalId, null, cancellationToken);

    /// <summary>F027: the renewal's policy renewed, so the renewal's opportunity is won.</summary>
    public Task Handle(GeneralRenewalRenewed renewed, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Win(LinkedDomains.General, LinkedRecordTypes.Renewal, renewed.RenewalId, null, cancellationToken);

    /// <summary>SAL-005: a renewal due enters the pipeline, once, as an opportunity for the renewing policy's policyholder and product.</summary>
    public async Task Handle(GeneralRenewalOpened opened, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if ((await sales.LinkedTo(LinkedDomains.General, LinkedRecordTypes.Renewal, opened.RenewalId, null, cancellationToken)).Count > 0)
        {
            return;
        }

        var today = businessDate.Today;
        var stages = await codes.Stages(today, cancellationToken);
        if (stages.Count == 0)
        {
            // TODO(spec): a tenant with no pipeline stage in force doesn't use Sales, so its renewals aren't parked for ever (OQ-225 item 5).
            logger.LogInformation("Renewal {RenewalId} did not enter the pipeline: the tenant has no pipeline stage in force", opened.RenewalId);
            return;
        }

        var first = stages.FirstOrDefault(s => s.Kind == PipelineStageKind.Open)
            ?? throw new PrerequisiteMissingException(PrerequisiteCodes.SalesStageNotInForce, "OPEN");
        var policy = await general.Policy(tenant.RequireTenantId(), opened.PolicyId, cancellationToken)
            ?? throw new InvalidOperationException($"The policy of renewal {opened.RenewalId} was not found.");

        // TODO(spec): the expected premium is the renewing policy's current annual premium until an offer is made (OQ-225 item 4).
        var created = Opportunity.OpenForRenewal(Guid.CreateVersion7(), opened.RenewalId, policy.PolicyNumber, policy.PolicyholderPartyId, policy.ProductCode,
            Money.Of(policy.AnnualPremium, policy.Currency), first, clock.UtcNow, today);
        if (created.IsFailure)
        {
            throw new InvalidOperationException($"Renewal {opened.RenewalId} could not enter the pipeline: {created.Error.Message}");
        }

        sales.Add(created.Value);
        logger.LogInformation("Renewal {RenewalId} entered the pipeline as opportunity {OpportunityId}", opened.RenewalId, created.Value.Id);
    }

    private async Task Win(string domain, string recordType, Guid recordId, string? recordRef, CancellationToken cancellationToken)
    {
        var open = (await sales.LinkedTo(domain, recordType, recordId, recordRef, cancellationToken)).Where(o => !o.IsClosed).ToList();
        if (open.Count == 0)
        {
            return;
        }

        var today = businessDate.Today;
        var won = (await codes.Stages(today, cancellationToken)).FirstOrDefault(s => s.Kind == PipelineStageKind.Won)
            ?? throw new PrerequisiteMissingException(PrerequisiteCodes.SalesStageNotInForce, "WON");
        foreach (var opportunity in open)
        {
            var result = opportunity.Win(won, clock.UtcNow, today);
            if (result.IsFailure)
            {
                throw new InvalidOperationException($"Opportunity {opportunity.Id} could not be won: {result.Error.Message}");
            }

            logger.LogInformation("Opportunity {OpportunityId} won from {Domain} {RecordType} {RecordId}", opportunity.Id, domain, recordType, recordId);
        }
    }
}

internal sealed class SalesQueries(ISalesRepository sales, IExecutionContext execution, IBusinessDate businessDate) :
    IQueryHandler<GetProspect, ProspectView>,
    IQueryHandler<ListProspects, IReadOnlyList<ProspectView>>,
    IQueryHandler<GetOpportunity, OpportunityView>,
    IQueryHandler<ListOpportunities, IReadOnlyList<OpportunitySummary>>
{
    public async Task<Result<ProspectView>> Handle(GetProspect query, CancellationToken cancellationToken) =>
        await sales.Prospect(query.ProspectId, cancellationToken) is { } p ? ProspectView.From(p) : Error.NotFound(ErrorCodes.NotFound, "The prospect was not found.");

    public async Task<Result<IReadOnlyList<ProspectView>>> Handle(ListProspects query, CancellationToken cancellationToken) =>
        (await sales.Prospects(query, cancellationToken)).Select(ProspectView.From).ToList();

    public async Task<Result<OpportunityView>> Handle(GetOpportunity query, CancellationToken cancellationToken) =>
        await sales.Opportunity(query.OpportunityId, cancellationToken) is { } o && execution.CurrentScope.Allows(o.ProductCode, null)
            ? OpportunityView.From(o, businessDate.Today)
            : Error.NotFound(ErrorCodes.NotFound, "The opportunity was not found.");

    public async Task<Result<IReadOnlyList<OpportunitySummary>>> Handle(ListOpportunities query, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        return (await sales.Opportunities(query, execution.CurrentScope, cancellationToken))
            .Select(o => o with { DaysInStage = Math.Max(0, today.DayNumber - o.StageEnteredOn.DayNumber) }).ToList();
    }
}
