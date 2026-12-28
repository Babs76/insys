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

/// <summary>
/// The Sales module (A-001 design note (b), slices 1 and 2): prospects (SAL-001), opportunities through the tenant's configurable pipeline with days in each
/// stage (SAL-002), assignment to sales officers and teams (SAL-003) and lost reasons (SAL-004); links to quotes and proposals, won from their policies'
/// events, and renewals due into the pipeline (SAL-005).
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
                + "SALES_CODE_NOT_IN_FORCE (422) for a source, channel or team not in force; SALES_OWNER_NOT_ACTIVE (422) for an owner who isn't an active user with a role.")
            .RequirePermission(SalesPermissions.ProspectCreate).RequireIdempotencyKey();

        sales.MapGet("/prospects", async (Guid? ownerUserId, [System.ComponentModel.Description("A code of sales.cfg_sales_teams (team_code)")] string? teamCode, Guid? partyId, string? cursor, int? limit,
                IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListProspects(ownerUserId, teamCode, partyId, after, size), ct), p => p.Id))
            .Produces<CursorPage<ProspectView>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListProspects").WithSummary("List prospects, by owner, team or party, with cursor paging (SAL-003)")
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
                + "SALES_CODE_NOT_IN_FORCE (422) for a team not in force; SALES_OWNER_NOT_ACTIVE (422) for an owner who isn't an active user with a role. Owned by you unless ownerUserId is given.")
            .RequirePermission(SalesPermissions.OpportunityCreate).RequireIdempotencyKey();

        sales.MapGet("/opportunities", async (Guid? ownerUserId, [System.ComponentModel.Description("A code of sales.cfg_sales_teams (team_code)")] string? teamCode, Guid? partyId,
                [System.ComponentModel.Description("A code of sales.cfg_pipeline_stages (stage_code)")] string? stageCode,
                [System.ComponentModel.Description("true: still open (not WON or LOST); false: won or lost")] bool? open, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListOpportunities(ownerUserId, teamCode, partyId, stageCode, open, after, size), ct), o => o.Id))
            .Produces<CursorPage<OpportunitySummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("SalesListOpportunities")
            .WithSummary("List opportunities, by owner, team, party, stage or whether open, with the days in their current stage by the business date, cursor-paged")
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
