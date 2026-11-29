/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : INSYS
 * COMPONENT     : Distribution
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
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace Insys.Distribution.Infrastructure.Persistence;

/// <summary>
/// Report 28 (Ade, 28 November 2026): commission by broker, from commission.commission_entitlement, clawback and commission_recovery: per
/// intermediary and currency, the entitlements due in a period, what they earned, what is still to pay, what was paid and clawed back, and
/// the recoveries still owed on them. Commission is outside branch scope (OQ-174), as Distribution's own reads are; who may run it is the
/// tenant's catalogue.
/// </summary>
internal sealed class BrokerCommissionReport([FromKeyedServices(DistributionDbContext.SchemaName)] NpgsqlDataSource dataSource) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("BROKER_COMMISSION", "Commission by broker", "Distribution",
        "Per intermediary and currency, the commission entitlements due from and to dates: earned, still to pay (accrued or payable), paid, clawed back, "
        + "and recoveries still owed on them.",
        [
            new("dueFrom", "Due from", ReportParameterKind.Date, true, "year-start"), new("dueTo", "Due to", ReportParameterKind.Date, true, "today"),
            new("intermediary", "Intermediary", ReportParameterKind.Text, false),
        ],
        [
            new("intermediary", "Intermediary", ReportColumnKind.Code), new("name", "Name", ReportColumnKind.Text), new("currency", "Currency", ReportColumnKind.Code),
            new("entitlements", "Entitlements", ReportColumnKind.Integer), new("earned", "Earned", ReportColumnKind.Money, "currency"),
            new("toPay", "To pay", ReportColumnKind.Money, "currency"), new("paid", "Paid", ReportColumnKind.Money, "currency"),
            new("clawedBack", "Clawed back", ReportColumnKind.Money, "currency"), new("recoveriesOwed", "Recoveries owed", ReportColumnKind.Money, "currency"),
        ],
        [
            new("entitlements", ReportTotalKind.Sum), new("earned", ReportTotalKind.Sum), new("toPay", ReportTotalKind.Sum), new("paid", ReportTotalKind.Sum),
            new("clawedBack", ReportTotalKind.Sum), new("recoveriesOwed", ReportTotalKind.Sum),
        ],
        "All branches: commission is outside branch scope (OQ-174)");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken) => ReportSql.Rows(dataSource, query, """
        WITH e AS (
            SELECT e.id, e.intermediary_code, trim(e.currency) AS currency, e.amount, e.status FROM commission.commission_entitlement e
            WHERE e.tenant_id = @t AND e.due_date BETWEEN @from AND @to AND (@intermediary::text IS NULL OR e.intermediary_code = @intermediary))
        SELECT e.intermediary_code,
               (SELECT r.legal_name FROM commission.mst_intermediary_register r
                WHERE r.tenant_id = @t AND r.intermediary_code = e.intermediary_code AND r.record_status = ANY(@reference) AND r.effective_from <= @day
                  AND (r.effective_to IS NULL OR r.effective_to > @day)
                ORDER BY r.version DESC LIMIT 1),
               e.currency, count(*), sum(e.amount),
               coalesce(sum(e.amount) FILTER (WHERE e.status IN ('ACCRUED', 'PAYABLE')), 0), coalesce(sum(e.amount) FILTER (WHERE e.status = 'PAID'), 0),
               coalesce(sum((SELECT sum(c.amount) FROM commission.clawback c WHERE c.tenant_id = @t AND c.entitlement_id = e.id)), 0),
               coalesce(sum((SELECT sum(r.amount - r.recovered_amount) FROM commission.commission_recovery r WHERE r.tenant_id = @t AND r.entitlement_id = e.id)), 0)
        FROM e GROUP BY e.intermediary_code, e.currency ORDER BY e.intermediary_code, e.currency LIMIT @max
        """, command =>
    {
        command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["dueFrom"], System.Globalization.CultureInfo.InvariantCulture) });
        command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["dueTo"], System.Globalization.CultureInfo.InvariantCulture) });
        command.Parameters.AddWithValue("reference", BuildingBlocks.Infrastructure.StaticData.StaticLifecycle.Reference.InForce);
        command.Parameters.AddWithValue("day", query.BusinessDate);
        command.Parameters.Add(new NpgsqlParameter("intermediary", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("intermediary") ?? DBNull.Value });
    }, cancellationToken);
}
