/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Reinsurance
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

namespace Insys.Reinsurance.Infrastructure.Persistence;

// The Reinsurance batch (Ade, 28 November 2026). A treaty's cessions and recoveries have no branch, and a recovery no product of its own, so, as the
// ledger, these reports are for a caller unrestricted by branch and product (F103). No reinsurer contact, party or policy holder.

/// <summary>Report 19: reinsurance recoveries on claims by status, with their claim, line, treaty, the amounts recoverable and settled, and the dates.</summary>
internal sealed class ReinsuranceRecoveriesReport([FromKeyedServices(ReinsuranceDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Statuses = ["IDENTIFIED", "BILLED", "SETTLED"];

    public ReportDescriptor Descriptor { get; } = new("RE_RECOVERIES", "Reinsurance recoveries on claims", "Reinsurance",
        "Reinsurance recoveries on claims by status, with the claim, line, treaty, amounts recoverable and settled, and the dates billed and settled.",
        [new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("treaty", "Treaty", ReportParameterKind.Text, false)],
        [
            new("claimNumber", "Claim number", ReportColumnKind.Code), new("line", "Line", ReportColumnKind.Code), new("treaty", "Treaty", ReportColumnKind.Code),
            new("status", "Status", ReportColumnKind.Code), new("currency", "Currency", ReportColumnKind.Code),
            new("recoverable", "Recoverable", ReportColumnKind.Money, "currency"), new("settled", "Settled", ReportColumnKind.Money, "currency"),
            new("billedOn", "Billed", ReportColumnKind.Date), new("settledOn", "Settled on", ReportColumnKind.Date),
        ],
        [new("claimNumber", ReportTotalKind.Count), new("recoverable", ReportTotalKind.Sum), new("settled", ReportTotalKind.Sum)],
        "A treaty's recoveries aren't a branch's: shown only to a caller unrestricted by branch and product");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT r.claim_number, r.source_domain, r.treaty_code, r.status, r.currency, r.recoverable, r.settled_amount, r.billed_on, r.settled_on
            FROM reinsurance.recovery r
            WHERE r.tenant_id = @t AND (@status::text IS NULL OR r.status = @status) AND (@treaty::text IS NULL OR r.treaty_code = @treaty)
            ORDER BY r.status, r.treaty_code, r.claim_number LIMIT @max
            """, command =>
        {
            command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("status") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("treaty", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("treaty") ?? DBNull.Value });
        }, cancellationToken);
    }
}

/// <summary>
/// Report 29: reinsurance cessions by treaty and period, the cessions in force (none superseded) totalled: how many, gross and ceded sum insured and
/// premium. The treaty's bordereaux stay as they are; this is their summary.
/// </summary>
internal sealed class ReinsuranceCessionsReport([FromKeyedServices(ReinsuranceDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("RE_CESSIONS", "Reinsurance cessions", "Reinsurance",
        "Reinsurance cessions by treaty and period: how many, gross and ceded sum insured and premium; optionally of one treaty, periods from and to dates.",
        [
            new("treaty", "Treaty", ReportParameterKind.Text, false), new("periodFrom", "Periods from", ReportParameterKind.Date, false),
            new("periodTo", "Periods to", ReportParameterKind.Date, false),
        ],
        [
            new("treaty", "Treaty", ReportColumnKind.Code), new("periodStart", "Period start", ReportColumnKind.Date), new("periodEnd", "Period end", ReportColumnKind.Date),
            new("currency", "Currency", ReportColumnKind.Code), new("cessions", "Cessions", ReportColumnKind.Integer),
            new("grossSumInsured", "Gross sum insured", ReportColumnKind.Money, "currency"), new("cededSumInsured", "Ceded sum insured", ReportColumnKind.Money, "currency"),
            new("grossPremium", "Gross premium", ReportColumnKind.Money, "currency"), new("cededPremium", "Ceded premium", ReportColumnKind.Money, "currency"),
        ],
        [new("cessions", ReportTotalKind.Sum), new("cededSumInsured", ReportTotalKind.Sum), new("cededPremium", ReportTotalKind.Sum)],
        "A treaty's cessions aren't a branch's: shown only to a caller unrestricted by branch and product");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT c.treaty_code, c.period_start, c.period_end, c.currency, count(*)::int, sum(coalesce(c.gross_sum_insured, 0)), sum(c.ceded_sum_insured),
                   sum(coalesce(c.gross_premium, 0)), sum(c.ceded_premium)
            FROM reinsurance.cession c
            WHERE c.tenant_id = @t AND NOT EXISTS (SELECT 1 FROM reinsurance.cession n WHERE n.tenant_id = c.tenant_id AND n.supersedes_id = c.id)
              AND (@treaty::text IS NULL OR c.treaty_code = @treaty) AND (@from::date IS NULL OR c.period_start >= @from) AND (@to::date IS NULL OR c.period_start <= @to)
            GROUP BY c.treaty_code, c.period_start, c.period_end, c.currency
            ORDER BY c.treaty_code, c.period_start LIMIT @max
            """, command =>
        {
            command.Parameters.Add(new NpgsqlParameter("treaty", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("treaty") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date)
                { Value = query.Parameters.GetValueOrDefault("periodFrom") is { } f ? DateOnly.Parse(f, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date)
                { Value = query.Parameters.GetValueOrDefault("periodTo") is { } t ? DateOnly.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
        }, cancellationToken);
    }
}

/// <summary>
/// Reports batch 1 (Ade, 29 December 2026; RPT-001): the treaty risk profile, from reinsurance.cession: the risks ceded under each treaty on the as-at
/// date, in bands of gross sum insured or gross premium given as a parameter, per currency, one risk per policy (decision 5): each policy's latest
/// cession under the treaty calculated by that date whose period covers it, if it cedes anything. Facultative cessions aren't a treaty's. A cession
/// from before gross amounts were recorded shows, and is banded at, zero gross.
/// </summary>
internal sealed class ReinsuranceRiskProfileReport([FromKeyedServices(ReinsuranceDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution,
    TenantTimeZones zones) : IReport
{
    public static readonly string[] BandBy = ["SUM_INSURED", "PREMIUM"];

    /// <summary>The most bands a run takes.</summary>
    public const int MaxBands = 20;

    public ReportDescriptor Descriptor { get; } = new("RE_RISK_PROFILE", "Treaty risk profile", "Reinsurance",
        "The risks ceded under each treaty on a date, per currency, in bands of gross sum insured or premium: how many, and their gross and ceded sum insured "
        + "and premium. Bands are their lower bounds, ascending and comma-separated, such as 0,1000000,5000000; optionally of one treaty.",
        [
            new("treaty", "Treaty", ReportParameterKind.Text, false), new("asAt", "As at", ReportParameterKind.Date, true, "today"),
            new("bandBy", "Band by", ReportParameterKind.Choice, true, "SUM_INSURED", BandBy), new("bands", "Bands (lower bounds)", ReportParameterKind.Text, true),
        ],
        [
            new("treaty", "Treaty", ReportColumnKind.Code), new("currency", "Currency", ReportColumnKind.Code), new("band", "Band", ReportColumnKind.Code),
            new("bandFrom", "Band from", ReportColumnKind.Money, "currency"), new("bandTo", "Band to", ReportColumnKind.Money, "currency"),
            new("risks", "Risks", ReportColumnKind.Integer), new("grossSumInsured", "Gross sum insured", ReportColumnKind.Money, "currency"),
            new("grossPremium", "Gross premium", ReportColumnKind.Money, "currency"), new("cededSumInsured", "Ceded sum insured", ReportColumnKind.Money, "currency"),
            new("cededPremium", "Ceded premium", ReportColumnKind.Money, "currency"),
        ],
        [
            new("risks", ReportTotalKind.Sum), new("grossSumInsured", ReportTotalKind.Sum), new("grossPremium", ReportTotalKind.Sum),
            new("cededSumInsured", ReportTotalKind.Sum), new("cededPremium", ReportTotalKind.Sum),
        ],
        "A treaty's cessions aren't a branch's: shown only to a caller unrestricted by branch and product");

    /// <summary>The bands' lower bounds, ascending from zero; a list that isn't one is refused (422).</summary>
    public static decimal[] Bounds(string bands)
    {
        var bounds = new List<decimal>();
        foreach (var part in bands.Split(',', StringSplitOptions.TrimEntries))
        {
            if (!decimal.TryParse(part, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var bound)
                || (bounds.Count > 0 && bound <= bounds[^1]))
            {
                throw new BuildingBlocks.Domain.GuardException("bands", "bands are amounts of zero or more, ascending and comma-separated, such as 0,1000000,5000000.");
            }

            bounds.Add(bound);
        }

        if (bounds[0] > 0)
        {
            bounds.Insert(0, 0m);
        }

        return bounds.Count > MaxBands
            ? throw new BuildingBlocks.Domain.GuardException("bands", $"bands are at most {MaxBands}.")
            : [.. bounds];
    }

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var bounds = Bounds(query.Parameters["bands"]);
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            WITH c AS (
              SELECT DISTINCT ON (c.treaty_code, c.source_id) c.treaty_code, c.source_id, c.currency, coalesce(c.gross_sum_insured, 0) AS gross_si,
                     coalesce(c.gross_premium, 0) AS gross_p, c.ceded_sum_insured, c.ceded_premium
              FROM reinsurance.cession c
              WHERE c.tenant_id = @t AND c.arrangement_code IS NULL AND (@treaty::text IS NULL OR c.treaty_code = @treaty)
                AND c.period_start <= @asAt AND c.period_end >= @asAt AND (c.calculated_at AT TIME ZONE @zone)::date <= @asAt
              ORDER BY c.treaty_code, c.source_id, c.calculated_at DESC, c.id DESC),
            b AS (
              SELECT c.*, (SELECT max(i) FROM generate_subscripts(@bounds, 1) i
                           WHERE (@bounds)[i] <= CASE WHEN @bandBy = 'PREMIUM' THEN c.gross_p ELSE c.gross_si END) AS band
              FROM c WHERE c.ceded_sum_insured > 0 OR c.ceded_premium > 0)
            SELECT b.treaty_code, b.currency,
                   CASE WHEN b.band < cardinality(@bounds) THEN (@bounds)[b.band]::text || '-' || (@bounds)[b.band + 1]::text ELSE (@bounds)[b.band]::text || '+' END,
                   (@bounds)[b.band], (@bounds)[b.band + 1], count(*)::int, sum(b.gross_si), sum(b.gross_p), sum(b.ceded_sum_insured), sum(b.ceded_premium)
            FROM b
            GROUP BY b.treaty_code, b.currency, b.band
            ORDER BY b.treaty_code, b.currency, b.band LIMIT @max
            """, command =>
        {
            command.Parameters.Add(new NpgsqlParameter("treaty", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("treaty") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("asAt", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["asAt"], System.Globalization.CultureInfo.InvariantCulture) });
            command.Parameters.Add(new NpgsqlParameter("bandBy", NpgsqlDbType.Text) { Value = query.Parameters["bandBy"] });
            command.Parameters.Add(new NpgsqlParameter("bounds", NpgsqlDbType.Array | NpgsqlDbType.Numeric) { Value = bounds });
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}

/// <summary>
/// Reports batch 1 (Ade, 29 December 2026; RPT-001): the facultative outward premium register, from reinsurance.cession and
/// reinsurance.mst_facultative_arrangements: each facultative cession in force (none superseded) whose period starts in the dates, with its arrangement
/// (the version it was calculated with), the policy (the arrangement's risk reference), reinsurer, share, product, period, gross and ceded amounts and
/// when it was calculated. An arrangement has one reinsurer and no commission until E01 (decision 6). Read only: cessions are calculated elsewhere.
/// </summary>
internal sealed class ReinsuranceFacultativeOutwardReport([FromKeyedServices(ReinsuranceDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution,
    TenantTimeZones zones) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("RE_FAC_OUTWARD", "Facultative outward premium register", "Reinsurance",
        "Each facultative cession whose period starts from and to dates: its arrangement, policy, reinsurer and share, product, period, gross and ceded sum "
        + "insured and premium; optionally of one reinsurer or product.",
        [
            new("periodFrom", "Periods from", ReportParameterKind.Date, true, "year-start"), new("periodTo", "Periods to", ReportParameterKind.Date, true, "today"),
            new("reinsurer", "Reinsurer", ReportParameterKind.Text, false), new("product", "Product", ReportParameterKind.Text, false),
        ],
        [
            new("arrangement", "Arrangement", ReportColumnKind.Code), new("policyNumber", "Policy number", ReportColumnKind.Code),
            new("reinsurer", "Reinsurer", ReportColumnKind.Text), new("share", "Share", ReportColumnKind.Percent), new("product", "Product", ReportColumnKind.Code),
            new("periodStart", "Period start", ReportColumnKind.Date), new("periodEnd", "Period end", ReportColumnKind.Date), new("currency", "Currency", ReportColumnKind.Code),
            new("grossSumInsured", "Gross sum insured", ReportColumnKind.Money, "currency"), new("grossPremium", "Gross premium", ReportColumnKind.Money, "currency"),
            new("cededSumInsured", "Ceded sum insured", ReportColumnKind.Money, "currency"), new("facPremium", "Facultative premium", ReportColumnKind.Money, "currency"),
            new("calculatedOn", "Calculated", ReportColumnKind.Date),
        ],
        [new("arrangement", ReportTotalKind.Count), new("cededSumInsured", ReportTotalKind.Sum), new("facPremium", ReportTotalKind.Sum)],
        "A cession isn't a branch's: shown only to a caller unrestricted by branch and product. One reinsurer per arrangement, without commission, until E01");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT c.arrangement_code, f.risk_reference, f.reinsurer, coalesce(c.ceded_share, f.share / 100), c.product_code, c.period_start, c.period_end, c.currency,
                   coalesce(c.gross_sum_insured, 0), coalesce(c.gross_premium, 0), c.ceded_sum_insured, c.ceded_premium, (c.calculated_at AT TIME ZONE @zone)::date
            FROM reinsurance.cession c
            LEFT JOIN LATERAL (SELECT a.risk_reference, a.reinsurer, a.share FROM reinsurance.mst_facultative_arrangements a
                               WHERE a.tenant_id = c.tenant_id AND a.arrangement_code = c.arrangement_code AND a.version = c.rule_version
                               ORDER BY a.effective_from DESC LIMIT 1) f ON true
            WHERE c.tenant_id = @t AND c.arrangement_code IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM reinsurance.cession n WHERE n.tenant_id = c.tenant_id AND n.supersedes_id = c.id)
              AND c.period_start BETWEEN @from AND @to AND (@reinsurer::text IS NULL OR f.reinsurer = @reinsurer) AND (@product::text IS NULL OR c.product_code = @product)
            ORDER BY c.arrangement_code, c.period_start, c.id LIMIT @max
            """, command =>
        {
            command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["periodFrom"], System.Globalization.CultureInfo.InvariantCulture) });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["periodTo"], System.Globalization.CultureInfo.InvariantCulture) });
            command.Parameters.Add(new NpgsqlParameter("reinsurer", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("reinsurer") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("product", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("product") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}
