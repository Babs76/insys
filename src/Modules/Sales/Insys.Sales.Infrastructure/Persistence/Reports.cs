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
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace Insys.Sales.Infrastructure.Persistence;

// Reports batch 1 (Ade, 29 December 2026; RPT-001, SAL-008). For the sales and operations roles, product scope only (decision 9): an opportunity has no
// organisation node, so a grant limited to nodes covers none, as Sales' own lists (OQ-224 item 2). Owners show by user id; no party is shown.

/// <summary>Shared parameter plumbing for Sales' reports.</summary>
internal static class SalesReportParameters
{
    public static readonly string[] StageKinds = ["OPEN", "QUOTATION", "WON", "LOST"];

    public static string Scope(IExecutionContext execution, NpgsqlCommand command) => ScopeSql.Predicate(execution.CurrentScope, "o.product_code", "NULL::text", command);

    public static void Text(NpgsqlCommand command, string name, ReportQuery query, string parameter) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault(parameter) ?? DBNull.Value });

    public static void CopyScope(NpgsqlCommand command, NpgsqlCommand scope)
    {
        foreach (NpgsqlParameter p in scope.Parameters)
        {
            command.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value });
        }
    }
}

/// <summary>
/// The sales pipeline, from sales.opportunity and sales.opportunity_stage_entry: each opportunity at a stage kind (open by default), with its product,
/// stage, owner, team, the dates created and its stage entered, the days in that stage (to the business date), its expected premium and lost reason.
/// </summary>
internal sealed class SalesPipelineReport([FromKeyedServices(SalesDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("SALES_PIPELINE", "Pipeline", "Sales",
        "Opportunities at a stage kind, with their stage, owner and team, the days in their stage and the expected premium; optionally of one product or team.",
        [
            new("stageKind", "Stage kind", ReportParameterKind.Choice, true, "OPEN", SalesReportParameters.StageKinds),
            new("product", "Product", ReportParameterKind.Text, false), new("team", "Team", ReportParameterKind.Text, false),
        ],
        [
            new("opportunity", "Opportunity", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code), new("stage", "Stage", ReportColumnKind.Code),
            new("stageKind", "Stage kind", ReportColumnKind.Code), new("owner", "Owner (user id)", ReportColumnKind.Code), new("team", "Team", ReportColumnKind.Code),
            new("createdOn", "Created", ReportColumnKind.Date), new("stageEnteredOn", "Stage entered", ReportColumnKind.Date),
            new("daysInStage", "Days in stage", ReportColumnKind.Integer), new("currency", "Currency", ReportColumnKind.Code),
            new("expectedPremium", "Expected premium", ReportColumnKind.Money, "currency"), new("lostReason", "Lost reason", ReportColumnKind.Code),
        ],
        [new("opportunity", ReportTotalKind.Count), new("expectedPremium", ReportTotalKind.Sum)],
        "Product scope only: an opportunity has no branch");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = SalesReportParameters.Scope(execution, scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT o.id::text, o.product_code, o.stage_code, o.stage_kind, o.owner_user_id::text, o.team_code, (o.created_at AT TIME ZONE @zone)::date, s.entered_on,
                   greatest(@day - s.entered_on, 0), o.currency, o.expected_premium, o.lost_reason_code
            FROM sales.opportunity o
            LEFT JOIN LATERAL (SELECT e.entered_on FROM sales.opportunity_stage_entry e WHERE e.tenant_id = o.tenant_id AND e.opportunity_id = o.id
                               ORDER BY e.entered_at DESC, e.id DESC LIMIT 1) s ON true
            WHERE o.tenant_id = @t AND {scope} AND o.stage_kind = @stageKind
              AND (@product::text IS NULL OR o.product_code = @product) AND (@team::text IS NULL OR o.team_code = @team)
            ORDER BY o.stage_code, s.entered_on, o.id LIMIT @max
            """, command =>
        {
            SalesReportParameters.CopyScope(command, scopeCommand);
            SalesReportParameters.Text(command, "stageKind", query, "stageKind");
            SalesReportParameters.Text(command, "product", query, "product");
            SalesReportParameters.Text(command, "team", query, "team");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
            command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = query.BusinessDate });
        }, cancellationToken);
    }
}

/// <summary>
/// Sales conversion, from sales.opportunity and sales.opportunity_stage_entry: per product, team or owner and currency, of the opportunities created in
/// the period (the tenant's dates), how many were created, reached quotation (entered a QUOTATION or WON stage), were won, lost or are still open, the
/// conversion and win rates and the expected premium won. Built now from the stages; slice 2's links move them to quotation and won (decision 10).
/// TODO(spec): the rates are read as conversion = won / created and win rate = won / (won + lost), empty when there is nothing to divide by (OQ-230).
/// </summary>
internal sealed class SalesConversionReport([FromKeyedServices(SalesDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones) : IReport
{
    public static readonly string[] GroupBy = ["PRODUCT", "TEAM", "OWNER"];

    public ReportDescriptor Descriptor { get; } = new("SALES_CONVERSION", "Conversion", "Sales",
        "Per product, team or owner, of the opportunities created from and to dates: created, reached quotation, won, lost and open, the conversion rate (won "
        + "of created), the win rate (won of won and lost) and the expected premium won.",
        [
            new("createdFrom", "Created from", ReportParameterKind.Date, true, "year-start"), new("createdTo", "Created to", ReportParameterKind.Date, true, "today"),
            new("groupBy", "Group by", ReportParameterKind.Choice, true, "PRODUCT", GroupBy),
        ],
        [
            new("groupValue", "Group", ReportColumnKind.Code), new("currency", "Currency", ReportColumnKind.Code), new("created", "Created", ReportColumnKind.Integer),
            new("reachedQuotation", "Reached quotation", ReportColumnKind.Integer), new("won", "Won", ReportColumnKind.Integer), new("lost", "Lost", ReportColumnKind.Integer),
            new("open", "Open", ReportColumnKind.Integer), new("conversionRate", "Conversion rate", ReportColumnKind.Percent),
            new("winRate", "Win rate", ReportColumnKind.Percent), new("expectedPremiumWon", "Expected premium won", ReportColumnKind.Money, "currency"),
        ],
        [
            new("created", ReportTotalKind.Sum), new("reachedQuotation", ReportTotalKind.Sum), new("won", ReportTotalKind.Sum), new("lost", ReportTotalKind.Sum),
            new("open", ReportTotalKind.Sum), new("expectedPremiumWon", ReportTotalKind.Sum),
        ],
        "Product scope only: an opportunity has no branch");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = SalesReportParameters.Scope(execution, scopeCommand);
        var group = query.Parameters["groupBy"] switch
        {
            "TEAM" => "o.team_code",
            "OWNER" => "o.owner_user_id::text",
            _ => "o.product_code",
        };
        return ReportSql.Rows(dataSource, query, $"""
            WITH o AS (
              SELECT {group} AS group_value, o.currency, o.stage_kind, o.expected_premium,
                     EXISTS (SELECT 1 FROM sales.opportunity_stage_entry e WHERE e.tenant_id = o.tenant_id AND e.opportunity_id = o.id
                             AND e.stage_kind IN ('QUOTATION', 'WON')) AS quoted
              FROM sales.opportunity o
              WHERE o.tenant_id = @t AND {scope} AND (o.created_at AT TIME ZONE @zone)::date BETWEEN @from AND @to)
            SELECT o.group_value, o.currency, count(*)::int, (count(*) FILTER (WHERE o.quoted))::int, (count(*) FILTER (WHERE o.stage_kind = 'WON'))::int,
                   (count(*) FILTER (WHERE o.stage_kind = 'LOST'))::int, (count(*) FILTER (WHERE o.stage_kind IN ('OPEN', 'QUOTATION')))::int,
                   round((count(*) FILTER (WHERE o.stage_kind = 'WON'))::numeric / count(*), 4),
                   round((count(*) FILTER (WHERE o.stage_kind = 'WON'))::numeric / nullif(count(*) FILTER (WHERE o.stage_kind IN ('WON', 'LOST')), 0), 4),
                   coalesce(sum(o.expected_premium) FILTER (WHERE o.stage_kind = 'WON'), 0)
            FROM o
            GROUP BY o.group_value, o.currency
            ORDER BY o.group_value NULLS LAST, o.currency LIMIT @max
            """, command =>
        {
            SalesReportParameters.CopyScope(command, scopeCommand);
            command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["createdFrom"], System.Globalization.CultureInfo.InvariantCulture) });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["createdTo"], System.Globalization.CultureInfo.InvariantCulture) });
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}
