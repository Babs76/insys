/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Analytics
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
using Insys.Analytics.Application;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace Insys.Analytics.Infrastructure.Persistence;

/// <summary>
/// Analytics' reports (Ade, 28 November 2026; reports 7, 18 and 20), from the projections the dashboard already reads: nothing rebuilt. Each
/// applies the caller's branch and product scope (F103) over the fact's product and branch, as the dashboard does: a fact with branch ALL
/// (no node) is outside every branch scope. Written premium and claims incurred don't include Health (Analytics.Application), so they say so.
/// </summary>
internal abstract class AnalyticsReport([FromKeyedServices(AnalyticsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public abstract ReportDescriptor Descriptor { get; }

    protected abstract string Sql(string scope);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "product_code", "branch_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, Sql(scope), command =>
        {
            foreach (NpgsqlParameter p in scopeCommand.Parameters)
            {
                command.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value });
            }

            command.Parameters.Add(new NpgsqlParameter("fromMonth", NpgsqlDbType.Text) { Value = query.Parameters["fromMonth"] });
            command.Parameters.Add(new NpgsqlParameter("toMonth", NpgsqlDbType.Text) { Value = query.Parameters["toMonth"] });
        }, cancellationToken);
    }

    protected static readonly ReportParameter[] Months =
    [
        new("fromMonth", "From month", ReportParameterKind.Month, true, "year-start-month"),
        new("toMonth", "To month", ReportParameterKind.Month, true, "this-month"),
    ];
}

/// <summary>Report 7: renewals and retention by month, product and branch (F026, F027).</summary>
internal sealed class RenewalsReport([FromKeyedServices(AnalyticsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution)
    : AnalyticsReport(dataSource, execution)
{
    public override ReportDescriptor Descriptor { get; } = new("RENEWALS", "Renewals and retention", "Analytics",
        "Renewals due, invited, accepted, renewed, declined, not renewed and lapsed, by month, product and branch, with the renewal rate (renewed over due) "
        + "and the retention rate (retained over retention cases closed).", Months,
        [
            new("month", "Month", ReportColumnKind.Month), new("product", "Product", ReportColumnKind.Code), new("branch", "Branch", ReportColumnKind.Code),
            new("due", "Due", ReportColumnKind.Integer), new("invited", "Invited", ReportColumnKind.Integer), new("accepted", "Accepted", ReportColumnKind.Integer),
            new("renewed", "Renewed", ReportColumnKind.Integer), new("declined", "Declined", ReportColumnKind.Integer),
            new("notRenewed", "Not renewed", ReportColumnKind.Integer), new("lapsed", "Lapsed", ReportColumnKind.Integer),
            new("renewalRate", "Renewal rate", ReportColumnKind.Percent), new("retentionRate", "Retention rate", ReportColumnKind.Percent),
        ],
        [
            new("due", ReportTotalKind.Sum), new("invited", ReportTotalKind.Sum), new("accepted", ReportTotalKind.Sum), new("renewed", ReportTotalKind.Sum),
            new("declined", ReportTotalKind.Sum), new("notRenewed", ReportTotalKind.Sum), new("lapsed", ReportTotalKind.Sum),
        ]);

    protected override string Sql(string scope) => $"""
        SELECT month_key, product_code, branch_code,
               sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.Due}')::bigint, sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.Invited}')::bigint,
               sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.Accepted}')::bigint, sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.Renewed}')::bigint,
               sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.Declined}')::bigint, sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.NotRenewed}')::bigint,
               sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.Lapsed}')::bigint,
               round(sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.Renewed}')::numeric
                     / nullif(sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.Due}'), 0), 4),
               round(sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.RetentionRetained}')::numeric
                     / nullif(sum(item_count) FILTER (WHERE measure = '{RenewalMeasures.RetentionClosed}'), 0), 4)
        FROM analytics.fact_renewals
        WHERE tenant_id = @t AND month_key BETWEEN @fromMonth AND @toMonth AND {scope}
        GROUP BY month_key, product_code, branch_code ORDER BY month_key, product_code, branch_code LIMIT @max
        """;
}

/// <summary>Report 18: claims incurred by month, product, branch and cause. General and Life only.</summary>
internal sealed class ClaimsIncurredReport([FromKeyedServices(AnalyticsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution)
    : AnalyticsReport(dataSource, execution)
{
    public override ReportDescriptor Descriptor { get; } = new("CLAIMS_INCURRED", "Claims incurred by month", "Analytics",
        "Claims reported and incurred by month, product, branch and cause, in each claim's currency.", Months,
        [
            new("month", "Month", ReportColumnKind.Month), new("product", "Product", ReportColumnKind.Code), new("branch", "Branch", ReportColumnKind.Code),
            new("cause", "Cause", ReportColumnKind.Code), new("claims", "Claims", ReportColumnKind.Integer),
            new("incurred", "Incurred", ReportColumnKind.Money, "currency"), new("currency", "Currency", ReportColumnKind.Code),
        ],
        [new("claims", ReportTotalKind.Sum), new("incurred", ReportTotalKind.Sum)], "General and Life only");

    protected override string Sql(string scope) => $"""
        SELECT month_key, product_code, branch_code, cause_code, sum(claim_count)::bigint, sum(incurred), trim(currency)
        FROM analytics.fact_claims_incurred
        WHERE tenant_id = @t AND month_key BETWEEN @fromMonth AND @toMonth AND {scope}
        GROUP BY month_key, product_code, branch_code, cause_code, trim(currency) ORDER BY month_key, product_code, branch_code, cause_code, trim(currency) LIMIT @max
        """;
}

/// <summary>Report 20: written premium by month, product, branch and channel. General and Life only.</summary>
internal sealed class WrittenPremiumReport([FromKeyedServices(AnalyticsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution)
    : AnalyticsReport(dataSource, execution)
{
    public override ReportDescriptor Descriptor { get; } = new("WRITTEN_PREMIUM", "Written premium by month", "Analytics",
        "Policies written and written premium by month, product, branch and channel, in each policy's currency.", Months,
        [
            new("month", "Month", ReportColumnKind.Month), new("product", "Product", ReportColumnKind.Code), new("branch", "Branch", ReportColumnKind.Code),
            new("channel", "Channel", ReportColumnKind.Code), new("policies", "Policies written", ReportColumnKind.Integer),
            new("writtenPremium", "Written premium", ReportColumnKind.Money, "currency"), new("currency", "Currency", ReportColumnKind.Code),
        ],
        [new("policies", ReportTotalKind.Sum), new("writtenPremium", ReportTotalKind.Sum)], "General and Life only");

    protected override string Sql(string scope) => $"""
        SELECT to_char(date_key, 'YYYY-MM') AS month, product_code, branch_code, channel_code, sum(policy_count)::bigint, sum(written_premium), trim(currency)
        FROM analytics.fact_written_premium
        WHERE tenant_id = @t AND to_char(date_key, 'YYYY-MM') BETWEEN @fromMonth AND @toMonth AND {scope}
        GROUP BY 1, product_code, branch_code, channel_code, trim(currency) ORDER BY 1, product_code, branch_code, channel_code, trim(currency) LIMIT @max
        """;
}

/// <summary>
/// Report 31 (Ade, 28 November 2026): the loss ratio by product and month, claims incurred divided by written premium in the same currency, from the
/// two facts of reports 18 and 20, each in the caller's scope (F103). Empty where nothing was written. General and Life only; earned premium comes later,
/// so this is incurred over written, as labelled.
/// </summary>
internal sealed class LossRatioReport([FromKeyedServices(AnalyticsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution)
    : AnalyticsReport(dataSource, execution)
{
    public override ReportDescriptor Descriptor { get; } = new("LOSS_RATIO", "Loss ratio by product and month", "Analytics",
        "Claims incurred divided by written premium, by month, product and currency (incurred over written; earned premium comes later).", Months,
        [
            new("month", "Month", ReportColumnKind.Month), new("product", "Product", ReportColumnKind.Code), new("currency", "Currency", ReportColumnKind.Code),
            new("incurred", "Incurred", ReportColumnKind.Money, "currency"), new("writtenPremium", "Written premium", ReportColumnKind.Money, "currency"),
            new("lossRatio", "Loss ratio", ReportColumnKind.Percent),
        ],
        [new("incurred", ReportTotalKind.Sum), new("writtenPremium", ReportTotalKind.Sum)], "General and Life only");

    protected override string Sql(string scope) => $"""
        SELECT coalesce(i.month, w.month), coalesce(i.product_code, w.product_code), coalesce(i.currency, w.currency), coalesce(i.incurred, 0), coalesce(w.written, 0),
               CASE WHEN coalesce(w.written, 0) = 0 THEN NULL ELSE round(coalesce(i.incurred, 0) / w.written, 4) END
        FROM (SELECT month_key AS month, product_code, trim(currency) AS currency, sum(incurred) AS incurred FROM analytics.fact_claims_incurred
              WHERE tenant_id = @t AND month_key BETWEEN @fromMonth AND @toMonth AND {scope} GROUP BY 1, 2, 3) i
        FULL JOIN (SELECT to_char(date_key, 'YYYY-MM') AS month, product_code, trim(currency) AS currency, sum(written_premium) AS written FROM analytics.fact_written_premium
                   WHERE tenant_id = @t AND to_char(date_key, 'YYYY-MM') BETWEEN @fromMonth AND @toMonth AND {scope} GROUP BY 1, 2, 3) w
          ON w.month = i.month AND w.product_code = i.product_code AND w.currency = i.currency
        ORDER BY 1, 2, 3 LIMIT @max
        """;
}

