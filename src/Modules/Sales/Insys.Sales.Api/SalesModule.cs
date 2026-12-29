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
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.Sales.Api.StaticData;
using Insys.Sales.Application;
using Insys.Sales.Contracts;
using Insys.Sales.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Sales.Api;

/// <summary>Assign or reassign to a sales officer (a user's id) and, optionally, a team (SAL-003).</summary>
public sealed record SalesAssignmentRequest(Guid OwnerUserId, [property: CodeList(SalesCodeLists.SalesTeams, "team_code")] string? TeamCode);

/// <summary>Move to a stage in force; lostReasonCode only, and then required, for a LOST stage (SAL-004).</summary>
public sealed record SalesStageRequest([property: CodeList(SalesCodeLists.PipelineStages, "stage_code")] string StageCode,
    [property: CodeList(SalesCodeLists.LostReasons, "reason_code")] string? LostReasonCode);

/// <summary>Mark lost with a reason in force (SAL-004), at the LOST stage given or else the pipeline's first LOST stage.</summary>
public sealed record SalesLostRequest([property: CodeList(SalesCodeLists.LostReasons, "reason_code")] string LostReasonCode,
    [property: CodeList(SalesCodeLists.PipelineStages, "stage_code")] string? StageCode);

/// <summary>Link a General quote version (GENERAL) or a Life proposal (LIFE) by its id (SAL-002). Health keeps no quotes yet.</summary>
public sealed record SalesQuoteLinkRequest([property: OneOf("GENERAL", "LIFE", "HEALTH")] string Domain, Guid QuoteId);

/// <summary>A tender's new closing date and the business dates its reminders fall due on (SAL-006).</summary>
public sealed record SalesTenderScheduleRequest(DateOnly ClosingOn, IReadOnlyList<DateOnly>? ReminderDates);

/// <summary>A tender's outcome (SAL-006).</summary>
public sealed record SalesTenderOutcomeRequest([property: OneOf("WON", "LOST", "WITHDRAWN", "CANCELLED")] string Outcome);

/// <summary>A target's new amount, in its own currency (SAL-007).</summary>
public sealed record SalesTargetAmountRequest(decimal Amount, string Currency);

/// <summary>A segment's new name and criteria, which replace its own (SAL-009).</summary>
public sealed record SalesSegmentRequest(string Name, [property: OneOf("INDIVIDUAL", "ORGANISATION")] string? PartyKind, IReadOnlyList<string>? CountryCodes,
    string? ValueCurrency, decimal? ValueFrom, decimal? ValueTo, int? MinProducts, int? MaxProducts, [property: OneOf("LIFE", "GENERAL", "HEALTH")] string? HoldsBusinessUnit,
    [property: OneOf("LIFE", "GENERAL", "HEALTH")] string? LacksBusinessUnit)
{
    public DefineSegment Command() =>
        new(Name, PartyKind, CountryCodes, ValueCurrency, ValueFrom, ValueTo, MinProducts, MaxProducts, HoldsBusinessUnit, LacksBusinessUnit);
}

/// <summary>
/// The Sales module (A-001 design note (b), slices 1 to 4): prospects (SAL-001), opportunities through the tenant's configurable pipeline with days in each
/// stage (SAL-002), assignment to sales officers and teams (SAL-003) and lost reasons (SAL-004); links to quotes and proposals, won from their policies'
/// events, and renewals due into the pipeline (SAL-005); tenders with their closing dates, reminders and outcome (SAL-006); and targets compared with
/// actual production (SAL-007); customer segments and cross-sell lists (SAL-009), and campaigns and greetings sent through Communications with marketing consent,
/// credited with the leads, opportunities, quotes and policies they bring (SAL-010, SAL-012).
/// </summary>
public sealed class SalesModule : IModule
{
    public string Name => "Sales";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => SalesFunctions.All;

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddSalesInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        SalesStaticDataEndpoints.MapStaticData(api);
        var sales = api.MapGroup("/sales").WithTags(Name).ETagsFromRowVersion();

        sales.MapPost("/prospects", async (CreateProspect r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/sales/prospects/{v.Id}", v)))
            .Produces<ProspectView>(StatusCodes.Status201Created)
            .WithName("SalesCreateProspect")
            .WithSummary("Record a prospect (SAL-001): a party that holds the PROSPECT role in Party, with its source and channel; owned by you unless ownerUserId is given")
            .WithDescription("SALES_PROSPECT_ROLE_MISSING (422) when the party doesn't hold the PROSPECT role today; SALES_PROSPECT_EXISTS (409) when it is a prospect already; "
                + "SALES_CODE_NOT_IN_FORCE (422) for a source, channel or team not in force; SALES_OWNER_NOT_ACTIVE (422) for an owner who isn't an active user with a role; "
                + "SALES_CAMPAIGN_NOT_LAUNCHED (422) for a campaignId of a draft or cancelled campaign. A lead from a campaign is credited to it (SAL-010).")
            .RequirePermission(SalesPermissions.ProspectCreate).RequireIdempotencyKey();

        sales.MapGet("/prospects", async (Guid? ownerUserId, [System.ComponentModel.Description("A code of sales.cfg_sales_teams (team_code)")] string? teamCode, Guid? partyId,
                [System.ComponentModel.Description("Leads credited to this campaign (SAL-010)")] Guid? campaignId, string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListProspects(ownerUserId, teamCode, partyId, after, size, campaignId), ct), p => p.Id))
            .Produces<CursorPage<ProspectView>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListProspects").WithSummary("List prospects, by owner, team, party or campaign, with cursor paging (SAL-003, SAL-010)")
            .RequirePermission(SalesPermissions.ProspectRead);

        sales.MapGet("/prospects/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetProspect(id), ct)).ToHttp(Results.Ok))
            .Produces<ProspectView>(StatusCodes.Status200OK)
            .WithName("SalesGetProspect").WithSummary("A prospect, with its rowVersion as the ETag")
            .RequirePermission(SalesPermissions.ProspectRead);

        sales.MapPost("/prospects/{id:guid}/assign", async (Guid id, SalesAssignmentRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AssignProspect(id, r.OwnerUserId, r.TeamCode), ct)).ToHttp(Results.Ok))
            .Produces<ProspectView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesAssignProspect").WithSummary("Assign or reassign a prospect to a sales officer and team (SAL-003); audited")
            .RequirePermission(SalesPermissions.ProspectAssign);

        sales.MapPost("/opportunities", async (CreateOpportunity r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/sales/opportunities/{v.Id}", v)))
            .Produces<OpportunityView>(StatusCodes.Status201Created)
            .WithName("SalesCreateOpportunity")
            .WithSummary("Open an opportunity (SAL-002) for a prospect or customer party, on a product on sale, with its expected premium and currency; it starts at the pipeline's first OPEN stage")
            .WithDescription("SALES_PRODUCT_NOT_ON_SALE (422) for a product not on sale today; SALES_NO_OPEN_STAGE (422) when the pipeline has no OPEN stage in force; "
                + "SALES_CODE_NOT_IN_FORCE (422) for a team not in force; SALES_OWNER_NOT_ACTIVE (422) for an owner who isn't an active user with a role. Owned by you unless ownerUserId is given. "
                + "With campaignId (a launched or completed campaign, else SALES_CAMPAIGN_NOT_LAUNCHED, 422), the opportunity, its quotes and the policies issued from them are credited to the campaign (SAL-010).")
            .RequirePermission(SalesPermissions.OpportunityCreate).RequireIdempotencyKey();

        sales.MapGet("/opportunities", async (Guid? ownerUserId, [System.ComponentModel.Description("A code of sales.cfg_sales_teams (team_code)")] string? teamCode, Guid? partyId,
                [System.ComponentModel.Description("A code of sales.cfg_pipeline_stages (stage_code)")] string? stageCode,
                [System.ComponentModel.Description("true: still open (not WON or LOST); false: won or lost")] bool? open,
                [System.ComponentModel.Description("Opportunities credited to this campaign (SAL-010)")] Guid? campaignId, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListOpportunities(ownerUserId, teamCode, partyId, stageCode, open, after, size, campaignId), ct), o => o.Id))
            .Produces<CursorPage<OpportunitySummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListOpportunities")
            .WithSummary("List opportunities, by owner, team, party, stage, campaign or whether open, with the days in their current stage by the business date, cursor-paged")
            .WithDescription("Opportunities on products in your scope (F103).")
            .RequirePermission(SalesPermissions.OpportunityRead);

        sales.MapGet("/opportunities/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetOpportunity(id), ct)).ToHttp(Results.Ok))
            .Produces<OpportunityView>(StatusCodes.Status200OK)
            .WithName("SalesGetOpportunity")
            .WithSummary("An opportunity with each stage it entered and the days it spent there, by the tenant's business date (SAL-002); its rowVersion is the ETag")
            .RequirePermission(SalesPermissions.OpportunityRead);

        sales.MapPost("/opportunities/{id:guid}/stage", async (Guid id, SalesStageRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new MoveOpportunityStage(id, r.StageCode, r.LostReasonCode), ct)).ToHttp(Results.Ok))
            .Produces<OpportunityView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesMoveOpportunityStage")
            .WithSummary("Move an open opportunity to another stage in force (SAL-002); a LOST stage needs lostReasonCode (SAL-004)")
            .WithDescription("SALES_OPPORTUNITY_CLOSED (409) once won or lost; SALES_STAGE_UNCHANGED (409) for its current stage; SALES_LOST_REASON_REQUIRED (422) for a LOST stage "
                + "without a lost reason in force; SALES_CODE_NOT_IN_FORCE (422) for a stage not in force.")
            .RequirePermission(SalesPermissions.OpportunityUpdate);

        sales.MapPost("/opportunities/{id:guid}/lost", async (Guid id, SalesLostRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new MarkOpportunityLost(id, r.LostReasonCode, r.StageCode), ct)).ToHttp(Results.Ok))
            .Produces<OpportunityView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesMarkOpportunityLost")
            .WithSummary("Mark an open opportunity lost with a reason in force (SAL-004), at the LOST stage given or the pipeline's first LOST stage")
            .WithDescription("SALES_LOST_REASON_REQUIRED (422) without a lost reason in force; SALES_OPPORTUNITY_CLOSED (409) once won or lost.")
            .RequirePermission(SalesPermissions.OpportunityUpdate);

        sales.MapPost("/opportunities/{id:guid}/quotes", async (Guid id, SalesQuoteLinkRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new LinkOpportunityQuote(id, r.Domain, r.QuoteId), ct)).ToHttp(Results.Ok))
            .Produces<OpportunityView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesLinkOpportunityQuote")
            .WithSummary("Link an open opportunity to a General quote version or a Life proposal (SAL-002); at an OPEN stage it moves to the pipeline's first QUOTATION stage in force, if any")
            .WithDescription("The quote or proposal is for the opportunity's party and product. Once its policy is issued, the opportunity moves to the first WON stage in force "
                + "(sales.OpportunityWon). SALES_QUOTE_NOT_FOUND (422) for a quote or proposal not found in the domain; SALES_QUOTE_MISMATCH (422) for another party or product; "
                + "SALES_QUOTE_LINKED (409) when it is linked to an opportunity already, by any of a General quote's versions; SALES_OPPORTUNITY_CLOSED (409) once won or lost; "
                + "VALIDATION_FAILED (422) for HEALTH, which keeps no quotes yet.")
            .RequirePermission(SalesPermissions.OpportunityUpdate);

        sales.MapPost("/opportunities/{id:guid}/assign", async (Guid id, SalesAssignmentRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AssignOpportunity(id, r.OwnerUserId, r.TeamCode), ct)).ToHttp(Results.Ok))
            .Produces<OpportunityView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesAssignOpportunity").WithSummary("Assign or reassign an opportunity to a sales officer and team (SAL-003); audited")
            .RequirePermission(SalesPermissions.OpportunityAssign);

        sales.MapPost("/tenders", async (RecordTender r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/sales/tenders/{v.Id}", v)))
            .Produces<TenderView>(StatusCodes.Status201Created)
            .WithName("SalesRecordTender")
            .WithSummary("Record a tender or bid (SAL-006) for an open opportunity, with its closing date and the business dates its reminders fall due on")
            .WithDescription("SALES_TENDER_DATES_INVALID (422) for a closing date before today, or a reminder before today or after the closing date; "
                + "SALES_OPPORTUNITY_CLOSED (409) for a won or lost opportunity; VALIDATION_FAILED (422) for an opportunity not found. A reminder is due from its date "
                + "until the tender closes or has an outcome; it isn't sent yet (OQ-226).")
            .RequirePermission(SalesPermissions.TenderCreate).RequireIdempotencyKey();

        sales.MapGet("/tenders", async (Guid? opportunityId, [System.ComponentModel.Description("true: no outcome yet; false: with an outcome")] bool? open,
                [System.ComponentModel.Description("true: open, its closing date not past, and a reminder due today or earlier")] bool? reminderDue, string? cursor, int? limit,
                IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListTenders(opportunityId, open, reminderDue, after, size), ct), t => t.Id))
            .Produces<CursorPage<TenderView>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListTenders").WithSummary("List tenders, by opportunity, whether open, or whether a reminder is due by the business date, cursor-paged (SAL-006)")
            .WithDescription("Tenders on products in your scope (F103).")
            .RequirePermission(SalesPermissions.TenderRead);

        sales.MapGet("/tenders/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetTender(id), ct)).ToHttp(Results.Ok))
            .Produces<TenderView>(StatusCodes.Status200OK)
            .WithName("SalesGetTender").WithSummary("A tender, with whether a reminder is due and the next one by the business date; its rowVersion is the ETag")
            .RequirePermission(SalesPermissions.TenderRead);

        sales.MapPost("/tenders/{id:guid}/schedule", async (Guid id, SalesTenderScheduleRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RescheduleTender(id, r.ClosingOn, r.ReminderDates), ct)).ToHttp(Results.Ok))
            .Produces<TenderView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesRescheduleTender").WithSummary("Change an open tender's closing date and reminder dates (SAL-006); the reminders given replace its reminders")
            .WithDescription("SALES_TENDER_DATES_INVALID (422) for dates out of order; SALES_TENDER_CLOSED (409) once its outcome is recorded.")
            .RequirePermission(SalesPermissions.TenderUpdate);

        sales.MapPost("/tenders/{id:guid}/outcome", async (Guid id, SalesTenderOutcomeRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RecordTenderOutcome(id, r.Outcome), ct)).ToHttp(Results.Ok))
            .Produces<TenderView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesRecordTenderOutcome").WithSummary("Record a tender's outcome, WON, LOST, WITHDRAWN or CANCELLED, on the business date (SAL-006); the tender is then closed")
            .WithDescription("SALES_TENDER_CLOSED (409) once an outcome is recorded. The outcome doesn't move the linked opportunity (OQ-226).")
            .RequirePermission(SalesPermissions.TenderUpdate);

        sales.MapPost("/targets", async (SetTarget r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/sales/targets/{v.Id}", v)))
            .Produces<TargetView>(StatusCodes.Status201Created)
            .WithName("SalesSetTarget")
            .WithSummary("Set a target or budget (SAL-007) for a period, by branch, business unit, class and sales officer, each optional (empty covers every value)")
            .WithDescription("SALES_TARGET_DIMENSION_UNKNOWN (422) for a branch not a BRANCH of the organisation structure today, or a class not in the product taxonomy; "
                + "SALES_OWNER_NOT_ACTIVE (422) for a sales officer who isn't an active user with a role; SALES_TARGET_OVERLAPS (409) when a target for the same "
                + "dimensions covers part of the period. The response compares it with actual production.")
            .RequirePermission(SalesPermissions.TargetCreate).RequireIdempotencyKey();

        sales.MapGet("/targets", async ([System.ComponentModel.Description("A node of tenant.mst_organisation_structure (node_code)")] string? branchCode,
                [System.ComponentModel.Description("LIFE, GENERAL or HEALTH")] string? businessUnit,
                [System.ComponentModel.Description("A class or family code of product.ref_product_taxonomy")] string? classCode, Guid? salesOfficerUserId,
                [System.ComponentModel.Description("Targets whose period covers this day")] DateOnly? activeOn, string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListTargets(branchCode, businessUnit, classCode, salesOfficerUserId, activeOn, after, size), ct), t => t.Id))
            .Produces<CursorPage<TargetView>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListTargets")
            .WithSummary("List targets, by their dimensions or a day their period covers, each compared with actual production to the business date (SAL-007), cursor-paged")
            .WithDescription("A dimension filter matches that value exactly. Actual production is in the target's currency, from Sales' own read model of policy events (RPT-002).")
            .RequirePermission(SalesPermissions.TargetRead);

        sales.MapGet("/targets/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetTarget(id), ct)).ToHttp(Results.Ok))
            .Produces<TargetView>(StatusCodes.Status200OK)
            .WithName("SalesGetTarget").WithSummary("A target compared with actual production to the business date: actual, variance and percentage achieved (SAL-007); its rowVersion is the ETag")
            .RequirePermission(SalesPermissions.TargetRead);

        sales.MapPost("/targets/{id:guid}/amount", async (Guid id, SalesTargetAmountRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AmendTarget(id, r.Amount, r.Currency), ct)).ToHttp(Results.Ok))
            .Produces<TargetView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesAmendTarget").WithSummary("Amend a target's amount, in its own currency (SAL-007); audited")
            .RequirePermission(SalesPermissions.TargetUpdate);

        sales.MapPost("/segments", async (SalesSegmentRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r.Command(), ct)).ToHttp(v => Results.Created($"/api/v1/sales/segments/{v.Id}", v)))
            .Produces<SegmentView>(StatusCodes.Status201Created)
            .WithName("SalesDefineSegment")
            .WithSummary("Define a segment of customers (SAL-009) by party kind, value band, country and the products and business units they hold; each criterion is optional")
            .WithDescription("A customer is a party holding a policy in force, from Sales' own read model of General and Life policy events (RPT-002). The value band is the "
                + "annual premium in force in valueCurrency, valueFrom and valueTo included; country is Party's (the latest address, else nationality); minProducts (default 1) "
                + "and maxProducts count distinct products in force, so maxProducts 1 is a cross-sell list of customers with one product; lacksBusinessUnit lists customers "
                + "with no policy in that business unit. VALIDATION_FAILED (422) for criteria that don't fit together (OQ-227).")
            .RequirePermission(SalesPermissions.SegmentCreate).RequireIdempotencyKey();

        sales.MapGet("/segments", async (string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListSegments(after, size), ct), s => s.Id))
            .Produces<CursorPage<SegmentView>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListSegments").WithSummary("List segments, cursor-paged (SAL-009)")
            .RequirePermission(SalesPermissions.SegmentRead);

        sales.MapGet("/segments/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetSegment(id), ct)).ToHttp(Results.Ok))
            .Produces<SegmentView>(StatusCodes.Status200OK)
            .WithName("SalesGetSegment").WithSummary("A segment's criteria; its rowVersion is the ETag")
            .RequirePermission(SalesPermissions.SegmentRead);

        sales.MapPost("/segments/{id:guid}/criteria", async (Guid id, SalesSegmentRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ChangeSegment(id, r.Command()), ct)).ToHttp(Results.Ok))
            .Produces<SegmentView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesChangeSegment")
            .WithSummary("Replace a segment's name and criteria (SAL-009); a campaign sends to the members it has on the day it sends")
            .RequirePermission(SalesPermissions.SegmentUpdate);

        sales.MapGet("/segments/{id:guid}/members", async (Guid id, string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListSegmentMembers(id, after, size), ct), m => m.PartyId))
            .Produces<CursorPage<SegmentMemberView>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListSegmentMembers")
            .WithSummary("A segment's members by the business date, by party id, cursor-paged: the cross-sell list (SAL-009)")
            .WithDescription("Each member's kind and country, the distinct products and business units it holds in force, and its annual premium in force in each currency. "
                + "Parties that may not be sent marketing (merged, anonymised or deceased) are left out. Ids and codes only: name the party from Party.")
            .RequirePermission(SalesPermissions.SegmentRead);

        sales.MapPost("/campaigns", async (CreateCampaign r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/sales/campaigns/{v.Id}", v)))
            .Produces<CampaignView>(StatusCodes.Status201Created)
            .WithName("SalesCreateCampaign")
            .WithSummary("Create a draft campaign (SAL-010, SAL-012): a MESSAGE or SEASONAL_GREETING sent once on startsOn, or a BIRTHDAY_GREETING sent each day from startsOn to endsOn to members whose birthday it is")
            .WithDescription("notificationTypeCode is a MARKETING notification type of Communications in force; its templates are the wording, and the campaign keeps its consent "
                + "purpose. SALES_CAMPAIGN_NOT_MARKETING (422) for a service type or one not in force; SALES_CAMPAIGN_DATES_INVALID (422) for a start before today, a birthday "
                + "greeting without an end date on or after its start, or an end date on a message; VALIDATION_FAILED (422) for a segment not found.")
            .RequirePermission(SalesPermissions.CampaignCreate).RequireIdempotencyKey();

        sales.MapGet("/campaigns", async ([System.ComponentModel.Description("DRAFT, LAUNCHED, COMPLETED or CANCELLED")] string? status,
                [System.ComponentModel.Description("MESSAGE, SEASONAL_GREETING or BIRTHDAY_GREETING")] string? kind, Guid? segmentId, string? cursor, int? limit,
                IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListCampaigns(status, kind, segmentId, after, size), ct), c => c.Id))
            .Produces<CursorPage<CampaignView>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListCampaigns").WithSummary("List campaigns, by status, kind or segment, cursor-paged (SAL-010, SAL-012)")
            .RequirePermission(SalesPermissions.CampaignRead);

        sales.MapGet("/campaigns/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetCampaign(id), ct)).ToHttp(Results.Ok))
            .Produces<CampaignView>(StatusCodes.Status200OK)
            .WithName("SalesGetCampaign").WithSummary("A campaign, with how many members it messaged and how many it held back for want of consent; its rowVersion is the ETag")
            .RequirePermission(SalesPermissions.CampaignRead);

        sales.MapPost("/campaigns/{id:guid}/launch", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new LaunchCampaign(id), ct)).ToHttp(Results.Ok))
            .Produces<CampaignView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesLaunchCampaign")
            .WithSummary("Launch a draft campaign (SAL-010); the daily job sends it from its start date through Communications, only to members whose marketing consent is granted; audited")
            .WithDescription("Each member is sent to once a day: Sales checks the member's consent for the campaign's purpose, and Communications checks it again when it "
                + "queues and sends. SALES_CAMPAIGN_NOT_DRAFT (409) once launched, completed or cancelled; SALES_CAMPAIGN_DATES_INVALID (422) for a start date now past; "
                + "SALES_CAMPAIGN_NOT_MARKETING (422) when the notification type is no longer marketing for the campaign's consent purpose.")
            .RequirePermission(SalesPermissions.CampaignLaunch);

        sales.MapPost("/campaigns/{id:guid}/cancel", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelCampaign(id), ct)).ToHttp(Results.Ok))
            .Produces<CampaignView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("SalesCancelCampaign").WithSummary("Cancel a draft or launched campaign: it sends nothing more; what it sent stays sent; audited")
            .WithDescription("SALES_CAMPAIGN_CLOSED (409) once completed or cancelled.")
            .RequirePermission(SalesPermissions.CampaignCancel);

        sales.MapGet("/campaigns/{id:guid}/attribution", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetCampaignAttribution(id), ct)).ToHttp(Results.Ok))
            .Produces<CampaignAttributionView>(StatusCodes.Status200OK)
            .WithName("SalesGetCampaignAttribution")
            .WithSummary("What a campaign is credited with (SAL-010): members messaged and held back, leads, opportunities (and how many won), their quotes and proposals, and the policies issued from them with their written premium")
            .WithDescription("Leads and opportunities are those recorded with the campaign's id; their lists are GET /sales/prospects and /sales/opportunities with campaignId.")
            .RequirePermission(SalesPermissions.CampaignRead);

        sales.MapGet("/campaigns/{id:guid}/policies", async (Guid id, string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListCampaignPolicies(id, after, size), ct), p => p.PolicyId))
            .Produces<CursorPage<CampaignPolicyView>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListCampaignPolicies")
            .WithSummary("The policies credited to a campaign (SAL-010): issued from a quote or proposal linked to one of its opportunities, with the annual premium at issue, cursor-paged")
            .RequirePermission(SalesPermissions.CampaignRead);
    }

    private static async Task<IResult> Page<T>(string? cursor, int? limit, Func<Guid?, int, Task<Result<IReadOnlyList<T>>>> query, Func<T, Guid> id)
    {
        if (!Cursor.TryDecode(cursor, out var after))
        {
            return Problems.For(ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
        }

        var size = Cursor.ClampLimit(limit);
        return (await query(after, size)).ToHttp(items => Results.Ok(new CursorPage<T>(items, items.Count == size ? Cursor.Encode(id(items[^1])) : null)));
    }
}
