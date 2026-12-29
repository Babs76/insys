/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : General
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

namespace Insys.General.Infrastructure.Persistence;

/// <summary>
/// Report 5 (Ade, 28 November 2026): the General policy register, from general.policy: each policy with its product, status, period and
/// annual premium, branch, channel and intermediary; optionally of one status or product, or starting in a period. F103 scope over the
/// policy's product and organisation node, as General's lists do. No party's name or identifier is shown.
/// </summary>
internal sealed class GeneralPolicyRegisterReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Statuses = ["ISSUED", "IN_FORCE", "CANCELLED", "EXPIRED", "RENEWED"];

    public ReportDescriptor Descriptor { get; } = new("GENERAL_POLICIES", "General policy register", "General",
        "General policies with their product, status, period of cover and annual premium, branch, channel and intermediary; optionally of one status or product, "
        + "or whose period starts from and to dates.",
        [
            new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("product", "Product", ReportParameterKind.Text, false),
            new("periodStartFrom", "Period starts from", ReportParameterKind.Date, false), new("periodStartTo", "Period starts to", ReportParameterKind.Date, false),
        ],
        [
            new("policyNumber", "Policy number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code),
            new("productVersion", "Product version", ReportColumnKind.Integer), new("status", "Status", ReportColumnKind.Code),
            new("periodStart", "Period start", ReportColumnKind.Date), new("periodEnd", "Period end", ReportColumnKind.Date),
            new("annualPremium", "Annual premium", ReportColumnKind.Money, "currency"), new("currency", "Currency", ReportColumnKind.Code),
            new("branch", "Branch", ReportColumnKind.Code), new("channel", "Channel", ReportColumnKind.Code), new("intermediary", "Intermediary", ReportColumnKind.Code),
        ],
        [new("policyNumber", ReportTotalKind.Count), new("annualPremium", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "p.product_code", "p.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT p.policy_number, p.product_code, p.product_version, p.status, p.period_start, p.period_end, p.annual_premium, p.currency, p.org_node_code,
                   p.channel_code, p.intermediary_code
            FROM general.policy p
            WHERE p.tenant_id = @t AND {scope}
              AND (@status::text IS NULL OR p.status = @status) AND (@product::text IS NULL OR p.product_code = @product)
              AND (@from::date IS NULL OR p.period_start >= @from) AND (@to::date IS NULL OR p.period_start <= @to)
            ORDER BY p.policy_number LIMIT @max
            """, command =>
        {
            foreach (NpgsqlParameter p in scopeCommand.Parameters)
            {
                command.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value });
            }

            command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("status") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("product", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("product") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date)
                { Value = query.Parameters.GetValueOrDefault("periodStartFrom") is { } f ? DateOnly.Parse(f, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date)
                { Value = query.Parameters.GetValueOrDefault("periodStartTo") is { } t ? DateOnly.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
        }, cancellationToken);
    }
}

/// <summary>Shared parameter plumbing for General's reports.</summary>
internal static class GeneralReportParameters
{
    public static void Text(NpgsqlCommand command, string name, ReportQuery query, string parameter) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault(parameter) ?? DBNull.Value });

    public static void Date(NpgsqlCommand command, string name, ReportQuery query, string parameter) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Date)
            { Value = query.Parameters.GetValueOrDefault(parameter) is { } d ? DateOnly.Parse(d, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });

    public static void Scope(NpgsqlCommand command, NpgsqlCommand scope)
    {
        foreach (NpgsqlParameter p in scope.Parameters)
        {
            command.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value });
        }
    }

    /// <summary>The age bands of the ageing reports: 0 to 30 days, 31 to 60, 61 to 90, over 90.</summary>
    public const string AgeBand = "CASE WHEN {0} <= 30 THEN '0-30' WHEN {0} <= 60 THEN '31-60' WHEN {0} <= 90 THEN '61-90' ELSE '90+' END";
}

/// <summary>
/// Report 6 (Ade, 28 November 2026): quote conversion (General), from general.quote, its proposal and the policy issued from it: each quote version
/// created in the period (the tenant's time zone) with its status and premium, its proposal's status and its policy's number. The count totals give
/// the funnel: quotes, then proposals, then policies. Scope over the quote's product and branch (F103). No party's name or identifier.
/// </summary>
internal sealed class GeneralQuoteConversionReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public ReportDescriptor Descriptor { get; } = new("GENERAL_CONVERSION", "Quote conversion (General)", "General",
        "General quotes made in the period, each with its proposal and the policy issued from it; the totals count quotes, proposals and policies.",
        [
            new("createdFrom", "Quoted from", ReportParameterKind.Date, true, "year-start"), new("createdTo", "Quoted to", ReportParameterKind.Date, true, "today"),
            new("product", "Product", ReportParameterKind.Text, false),
        ],
        [
            new("quoteNumber", "Quote number", ReportColumnKind.Code), new("quoteVersion", "Version", ReportColumnKind.Integer), new("product", "Product", ReportColumnKind.Code),
            new("quoteStatus", "Quote status", ReportColumnKind.Code), new("quotedOn", "Quoted", ReportColumnKind.Date), new("currency", "Currency", ReportColumnKind.Code),
            new("premium", "Premium", ReportColumnKind.Money, "currency"), new("proposalStatus", "Proposal status", ReportColumnKind.Code),
            new("policyNumber", "Policy number", ReportColumnKind.Code), new("channel", "Channel", ReportColumnKind.Code),
            new("intermediary", "Intermediary", ReportColumnKind.Code), new("branch", "Branch", ReportColumnKind.Code),
        ],
        [new("quoteNumber", ReportTotalKind.Count), new("proposalStatus", ReportTotalKind.Count), new("policyNumber", ReportTotalKind.Count), new("premium", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "q.product_code", "q.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT q.quote_number, q.quote_version, q.product_code, q.status, (q.created_at AT TIME ZONE @zone)::date, q.currency, q.premium,
                   (SELECT pr.status FROM general.proposal pr WHERE pr.tenant_id = q.tenant_id AND pr.quote_id = q.id ORDER BY pr.created_at DESC LIMIT 1),
                   (SELECT p.policy_number FROM general.policy p WHERE p.tenant_id = q.tenant_id AND p.quote_id = q.id ORDER BY p.created_at LIMIT 1),
                   q.channel_code, q.intermediary_code, q.org_node_code
            FROM general.quote q
            WHERE q.tenant_id = @t AND {scope}
              AND (q.created_at AT TIME ZONE @zone)::date BETWEEN @from AND @to AND (@product::text IS NULL OR q.product_code = @product)
            ORDER BY q.quote_number, q.quote_version LIMIT @max
            """, command =>
        {
            GeneralReportParameters.Scope(command, scopeCommand);
            GeneralReportParameters.Date(command, "from", query, "createdFrom");
            GeneralReportParameters.Date(command, "to", query, "createdTo");
            GeneralReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}

/// <summary>
/// Report 8 (Ade, 28 November 2026): risk accumulation, from general.exposure_snapshot and general.aggregation_alert: the latest snapshot's sum insured per
/// zone and peril, with the latest aggregation alert for it (its limit, the share it alerts at and when it was raised). Neither has a product or branch,
/// so, as the trial balance, its rows are only for a caller unrestricted by branch and product (F103).
/// </summary>
internal sealed class GeneralRiskAccumulationReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("GENERAL_ACCUMULATION", "Risk accumulation", "General",
        "The latest exposure snapshot's sum insured by zone and peril, with the latest aggregation alert for each; optionally of one zone or peril.",
        [new("zone", "Zone", ReportParameterKind.Text, false), new("peril", "Peril", ReportParameterKind.Text, false)],
        [
            new("zone", "Zone", ReportColumnKind.Code), new("peril", "Peril", ReportColumnKind.Code), new("asAt", "As at", ReportColumnKind.Date),
            new("currency", "Currency", ReportColumnKind.Code), new("sumInsured", "Sum insured", ReportColumnKind.Money, "currency"),
            new("limit", "Alert limit", ReportColumnKind.Money, "currency"), new("alertAt", "Alerts at", ReportColumnKind.Percent),
            new("alertRaisedOn", "Alert raised", ReportColumnKind.Date),
        ],
        [new("zone", ReportTotalKind.Count), new("sumInsured", ReportTotalKind.Sum)],
        "The whole book's exposure: shown only to a caller unrestricted by branch and product");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT e.zone, e.peril_code, e.as_at, e.currency, e.sum_insured, a.max_exposure, a.alert_at_pct / 100.0, a.raised_at::date
            FROM general.exposure_snapshot e
            LEFT JOIN LATERAL (SELECT x.max_exposure, x.alert_at_pct, x.raised_at FROM general.aggregation_alert x
                               WHERE x.tenant_id = e.tenant_id AND x.zone = e.zone AND x.peril_code = e.peril_code ORDER BY x.raised_at DESC LIMIT 1) a ON true
            WHERE e.tenant_id = @t AND e.as_at = (SELECT max(s.as_at) FROM general.exposure_snapshot s WHERE s.tenant_id = @t)
              AND (@zone::text IS NULL OR e.zone = @zone) AND (@peril::text IS NULL OR e.peril_code = @peril)
            ORDER BY e.zone, e.peril_code LIMIT @max
            """, command =>
        {
            GeneralReportParameters.Text(command, "zone", query, "zone");
            GeneralReportParameters.Text(command, "peril", query, "peril");
        }, cancellationToken);
    }
}

/// <summary>
/// Report 13 (Ade, 28 November 2026): outstanding loss assessments (General), from general.loss_assessment and its claim: each assessment not yet
/// accepted, by assessor and status, with the days since it was assigned and the amount assessed so far. TODO(spec): the assessor is shown by party id;
/// the name is Party's (OQ-208). Scope over the claim's product and branch (F103).
/// </summary>
internal sealed class GeneralLossAssessmentsReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public static readonly string[] Statuses = ["ASSIGNED", "IN_PROGRESS", "REPORTED"];

    public ReportDescriptor Descriptor { get; } = new("GENERAL_ASSESSMENTS", "Outstanding loss assessments (General)", "General",
        "General loss assessments not yet accepted, by assessor and status, with the days since assigned and the amount assessed so far.",
        [new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("product", "Product", ReportParameterKind.Text, false)],
        [
            new("assessor", "Assessor (party id)", ReportColumnKind.Code), new("status", "Status", ReportColumnKind.Code), new("claimNumber", "Claim number", ReportColumnKind.Code),
            new("product", "Product", ReportColumnKind.Code), new("assignedOn", "Assigned", ReportColumnKind.Date), new("daysOpen", "Days open", ReportColumnKind.Integer),
            new("currency", "Currency", ReportColumnKind.Code), new("assessed", "Assessed", ReportColumnKind.Money, "currency"), new("branch", "Branch", ReportColumnKind.Code),
        ],
        [new("claimNumber", ReportTotalKind.Count), new("assessed", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "c.product_code", "c.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT a.assessor_party_id::text, a.status, c.claim_number, c.product_code, (a.created_at AT TIME ZONE @zone)::date,
                   (@day - (a.created_at AT TIME ZONE @zone)::date)::int, a.currency, a.assessed_amount, c.org_node_code
            FROM general.loss_assessment a
            JOIN general.claim c ON c.tenant_id = a.tenant_id AND c.id = a.claim_id
            WHERE a.tenant_id = @t AND {scope} AND a.status IN ('ASSIGNED', 'IN_PROGRESS', 'REPORTED')
              AND (@status::text IS NULL OR a.status = @status) AND (@product::text IS NULL OR c.product_code = @product)
            ORDER BY a.assessor_party_id, a.status, c.claim_number LIMIT @max
            """, command =>
        {
            GeneralReportParameters.Scope(command, scopeCommand);
            GeneralReportParameters.Text(command, "status", query, "status");
            GeneralReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
            command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = query.BusinessDate });
        }, cancellationToken);
    }
}

/// <summary>
/// Report 11, General's part (Ade, 28 November 2026): open claims ageing (General), from general.claim: each claim not settled, closed or declined, with
/// its status, the date notified (the tenant's time zone), the days since and its age band (0-30, 31-60, 61-90, 90+). Scope over the claim's product and
/// branch (F103). No party, cause or description.
/// </summary>
internal sealed class GeneralOpenClaimsAgeingReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public static readonly string[] OpenStatuses = ["FIRST_NOTIFICATION", "REGISTERED", "UNDER_ASSESSMENT", "APPROVED", "REOPENED"];
    public static readonly string[] Bands = ["0-30", "31-60", "61-90", "90+"];

    public ReportDescriptor Descriptor { get; } = new("GENERAL_OPEN_CLAIMS", "Open claims ageing (General)", "General",
        "General claims still open, by status and days since notified, in age bands; optionally of one status, band or product.",
        [
            new("status", "Status", ReportParameterKind.Choice, false, Values: OpenStatuses), new("band", "Age band", ReportParameterKind.Choice, false, Values: Bands),
            new("product", "Product", ReportParameterKind.Text, false),
        ],
        [
            new("claimNumber", "Claim number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code), new("status", "Status", ReportColumnKind.Code),
            new("notifiedOn", "Notified", ReportColumnKind.Date), new("daysOpen", "Days open", ReportColumnKind.Integer), new("band", "Age band", ReportColumnKind.Code),
            new("branch", "Branch", ReportColumnKind.Code),
        ],
        [new("claimNumber", ReportTotalKind.Count)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "c.product_code", "c.org_node_code", scopeCommand);
        const string days = "(@day - (c.notified_at AT TIME ZONE @zone)::date)";
        var band = string.Format(System.Globalization.CultureInfo.InvariantCulture, GeneralReportParameters.AgeBand, days);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT c.claim_number, c.product_code, c.status, (c.notified_at AT TIME ZONE @zone)::date, {days}::int, {band}, c.org_node_code
            FROM general.claim c
            WHERE c.tenant_id = @t AND {scope} AND c.status IN ('FIRST_NOTIFICATION', 'REGISTERED', 'UNDER_ASSESSMENT', 'APPROVED', 'REOPENED')
              AND (@status::text IS NULL OR c.status = @status) AND (@product::text IS NULL OR c.product_code = @product)
              AND (@band::text IS NULL OR {band} = @band)
            ORDER BY {days} DESC, c.claim_number LIMIT @max
            """, command =>
        {
            GeneralReportParameters.Scope(command, scopeCommand);
            GeneralReportParameters.Text(command, "status", query, "status");
            GeneralReportParameters.Text(command, "band", query, "band");
            GeneralReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
            command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = query.BusinessDate });
        }, cancellationToken);
    }
}


/// <summary>
/// Reports batch 1 (Ade, 29 December 2026; RPT-001): claims turnaround by status (General), from general.claim_status_history and general.claim. A
/// claim's "stage" is its status (decision 1). For each status, of the claims notified in the period: how many entered it, how many are in it now, and
/// the average and longest days they spent in it (each claim's days summed over its entries; a claim still in it counts to the business date). Days
/// are between the tenant's dates of the changes. A claim that existed before the history began has one row, its status then. Scope over the claim's
/// product and branch (F103). Life and Health in a later batch.
/// </summary>
internal sealed class GeneralClaimTurnaroundReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public ReportDescriptor Descriptor { get; } = new("GENERAL_CLAIM_TAT", "Claims turnaround by status", "General",
        "For each status of General claims notified from and to dates: the claims that entered it, how many are still in it, and the average and longest days "
        + "in it; optionally of one product.",
        [
            new("notifiedFrom", "Notified from", ReportParameterKind.Date, true, "year-start"), new("notifiedTo", "Notified to", ReportParameterKind.Date, true, "today"),
            new("product", "Product", ReportParameterKind.Text, false),
        ],
        [
            new("status", "Status", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code), new("branch", "Branch", ReportColumnKind.Code),
            new("claims", "Claims", ReportColumnKind.Integer), new("stillIn", "Still in it", ReportColumnKind.Integer),
            new("averageDays", "Average days", ReportColumnKind.Decimal), new("longestDays", "Longest days", ReportColumnKind.Integer),
        ],
        [new("claims", ReportTotalKind.Sum)],
        "General claims; Life and Health in a later batch. A claim from before the status history began has one row, its status then");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "c.product_code", "c.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            WITH h AS (
              SELECT h.record_id, h.to_status, (h.changed_at AT TIME ZONE @zone)::date AS entered,
                     lead((h.changed_at AT TIME ZONE @zone)::date) OVER (PARTITION BY h.record_id ORDER BY h.changed_at, h.id) AS left_on
              FROM general.claim_status_history h WHERE h.tenant_id = @t),
            per AS (
              SELECT c.id, c.product_code, c.org_node_code, c.status AS current_status, h.to_status, sum(coalesce(h.left_on, @day) - h.entered) AS days
              FROM general.claim c JOIN h ON h.record_id = c.id
              WHERE c.tenant_id = @t AND {scope} AND (c.notified_at AT TIME ZONE @zone)::date BETWEEN @from AND @to
                AND (@product::text IS NULL OR c.product_code = @product)
              GROUP BY c.id, c.product_code, c.org_node_code, c.status, h.to_status)
            SELECT per.to_status, per.product_code, per.org_node_code, count(*)::int, (count(*) FILTER (WHERE per.current_status = per.to_status))::int,
                   round(avg(per.days), 1), max(per.days)::int
            FROM per
            GROUP BY per.to_status, per.product_code, per.org_node_code
            ORDER BY per.product_code, per.org_node_code, array_position(@order, per.to_status::text), per.to_status LIMIT @max
            """, command =>
        {
            GeneralReportParameters.Scope(command, scopeCommand);
            GeneralReportParameters.Date(command, "from", query, "notifiedFrom");
            GeneralReportParameters.Date(command, "to", query, "notifiedTo");
            GeneralReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
            command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = query.BusinessDate });
            command.Parameters.Add(new NpgsqlParameter("order", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = GeneralClaimStatusReport.Statuses });
        }, cancellationToken);
    }
}

/// <summary>
/// Reports batch 1 (Ade, 29 December 2026; RPT-001): the claims status register with history (General), from general.claim_status_history and
/// general.claim: one row per status change made in the period (the tenant's dates), with the claim's loss and notification dates, its current status,
/// the change, the days in the status it left, and its decision outcome. A first notification has no claim number: it shows, the number blank
/// (decision 2). TODO(spec): the status parameter is read as the status changed to (OQ-230). Scope over the claim's product and branch (F103).
/// </summary>
internal sealed class GeneralClaimStatusReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public static readonly string[] Statuses = ["FIRST_NOTIFICATION", "REGISTERED", "UNDER_ASSESSMENT", "APPROVED", "DECLINED", "SETTLED", "CLOSED", "REOPENED"];

    public ReportDescriptor Descriptor { get; } = new("GENERAL_CLAIM_STATUS", "Claims status register with history", "General",
        "Each status change of a General claim made from and to dates, with the claim's dates, current status, the days in the status it left and its "
        + "decision outcome; optionally to one status or of one product.",
        [
            new("changedFrom", "Changed from", ReportParameterKind.Date, true, "month-start"), new("changedTo", "Changed to", ReportParameterKind.Date, true, "today"),
            new("status", "Status changed to", ReportParameterKind.Choice, false, Values: Statuses), new("product", "Product", ReportParameterKind.Text, false),
        ],
        [
            new("claimNumber", "Claim number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code), new("branch", "Branch", ReportColumnKind.Code),
            new("lossDate", "Loss date", ReportColumnKind.Date), new("notifiedOn", "Notified", ReportColumnKind.Date),
            new("currentStatus", "Current status", ReportColumnKind.Code), new("fromStatus", "From status", ReportColumnKind.Code),
            new("toStatus", "To status", ReportColumnKind.Code), new("changedOn", "Changed", ReportColumnKind.Date),
            new("daysInPrevious", "Days in previous status", ReportColumnKind.Integer), new("decisionOutcome", "Decision outcome", ReportColumnKind.Code),
        ],
        [new("toStatus", ReportTotalKind.Count)],
        "General claims; a claim from before the status history began has one row, its status then");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "c.product_code", "c.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            WITH h AS (
              SELECT h.id, h.record_id, h.from_status, h.to_status, h.changed_at, (h.changed_at AT TIME ZONE @zone)::date AS changed_on,
                     lag((h.changed_at AT TIME ZONE @zone)::date) OVER (PARTITION BY h.record_id ORDER BY h.changed_at, h.id) AS previous_on
              FROM general.claim_status_history h WHERE h.tenant_id = @t)
            SELECT c.claim_number, c.product_code, c.org_node_code, c.loss_date, (c.notified_at AT TIME ZONE @zone)::date, c.status, h.from_status, h.to_status,
                   h.changed_on, (h.changed_on - h.previous_on)::int, c.decision_outcome
            FROM h JOIN general.claim c ON c.tenant_id = @t AND c.id = h.record_id
            WHERE {scope} AND h.changed_on BETWEEN @from AND @to
              AND (@status::text IS NULL OR h.to_status = @status) AND (@product::text IS NULL OR c.product_code = @product)
            ORDER BY h.changed_at, c.claim_number, h.id LIMIT @max
            """, command =>
        {
            GeneralReportParameters.Scope(command, scopeCommand);
            GeneralReportParameters.Date(command, "from", query, "changedFrom");
            GeneralReportParameters.Date(command, "to", query, "changedTo");
            GeneralReportParameters.Text(command, "status", query, "status");
            GeneralReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}

/// <summary>
/// Reports batch 1 (Ade, 29 December 2026; RPT-001): service provider workload (General), from general.loss_assessment, general.repair_estimate and
/// their claim: per assessor or repairer, by party id (decision 4, OQ-208), the open jobs (an assessment not yet accepted, as GENERAL_ASSESSMENTS
/// counts them; an estimate submitted and not decided), the jobs completed in the period (accepted), the oldest open job's days since it was made, and
/// the open amount (assessed so far, or estimated). TODO(spec): neither table records when a job was accepted, so completion is dated by the record's
/// last change; an estimate has no currency of its own, so it is its claim's policy's (BR-033, V0072) (OQ-230). Scope over the claim's product and
/// branch (F103).
/// </summary>
internal sealed class GeneralProviderLoadReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public static readonly string[] Kinds = ["ASSESSOR", "REPAIRER"];

    public ReportDescriptor Descriptor { get; } = new("GENERAL_PROV_LOAD", "Service provider workload", "General",
        "Per assessor or repairer on General claims: open jobs, jobs completed from and to dates, the oldest open job's days and the open amount; optionally of "
        + "one kind or product.",
        [
            new("kind", "Kind", ReportParameterKind.Choice, false, Values: Kinds), new("completedFrom", "Completed from", ReportParameterKind.Date, true, "month-start"),
            new("completedTo", "Completed to", ReportParameterKind.Date, true, "today"), new("product", "Product", ReportParameterKind.Text, false),
        ],
        [
            new("provider", "Provider (party id)", ReportColumnKind.Code), new("kind", "Kind", ReportColumnKind.Code), new("open", "Open", ReportColumnKind.Integer),
            new("completed", "Completed", ReportColumnKind.Integer), new("oldestOpenDays", "Oldest open (days)", ReportColumnKind.Integer),
            new("currency", "Currency", ReportColumnKind.Code), new("openAmount", "Open amount", ReportColumnKind.Money, "currency"),
        ],
        [new("open", ReportTotalKind.Sum), new("completed", ReportTotalKind.Sum), new("openAmount", ReportTotalKind.Sum)],
        "Providers by party id until their names are settled (OQ-208)");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "j.product_code", "j.org_node_code", scopeCommand);
        const string done = "j.done AND (j.updated_at AT TIME ZONE @zone)::date BETWEEN @from AND @to";
        return ReportSql.Rows(dataSource, query, $"""
            WITH j AS (
              SELECT a.assessor_party_id AS provider, 'ASSESSOR'::text AS kind, a.status IN ('ASSIGNED', 'IN_PROGRESS', 'REPORTED') AS open, a.status = 'ACCEPTED' AS done,
                     a.created_at, a.updated_at, a.currency, a.assessed_amount AS amount, c.product_code, c.org_node_code
              FROM general.loss_assessment a JOIN general.claim c ON c.tenant_id = a.tenant_id AND c.id = a.claim_id
              WHERE a.tenant_id = @t
              UNION ALL
              SELECT e.repairer_party_id, 'REPAIRER', e.status = 'SUBMITTED', e.status = 'ACCEPTED', e.created_at, e.updated_at, p.currency, e.amount, c.product_code,
                     c.org_node_code
              FROM general.repair_estimate e JOIN general.claim c ON c.tenant_id = e.tenant_id AND c.id = e.claim_id
              JOIN general.policy p ON p.tenant_id = c.tenant_id AND p.id = c.policy_id
              WHERE e.tenant_id = @t)
            SELECT j.provider::text, j.kind, (count(*) FILTER (WHERE j.open))::int, (count(*) FILTER (WHERE {done}))::int,
                   (max(@day - (j.created_at AT TIME ZONE @zone)::date) FILTER (WHERE j.open))::int, j.currency, coalesce(sum(j.amount) FILTER (WHERE j.open), 0)
            FROM j
            WHERE {scope} AND (@kind::text IS NULL OR j.kind = @kind) AND (@product::text IS NULL OR j.product_code = @product)
            GROUP BY j.provider, j.kind, j.currency
            HAVING count(*) FILTER (WHERE j.open OR ({done})) > 0
            ORDER BY j.kind, j.provider, j.currency LIMIT @max
            """, command =>
        {
            GeneralReportParameters.Scope(command, scopeCommand);
            GeneralReportParameters.Text(command, "kind", query, "kind");
            GeneralReportParameters.Date(command, "from", query, "completedFrom");
            GeneralReportParameters.Date(command, "to", query, "completedTo");
            GeneralReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
            command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = query.BusinessDate });
        }, cancellationToken);
    }
}
