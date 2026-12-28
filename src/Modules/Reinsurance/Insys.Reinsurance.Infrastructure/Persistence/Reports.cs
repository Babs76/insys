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
