/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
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
/// Report 28 (Ade, 28 November 2026): commission by broker, "amounts earned, due dates, claw-backs; statements; recoveries owed". One row per
/// commission entitlement due in the period, from commission.commission_entitlement, with its clawback, its recovery and the statement it is
/// on, ordered by intermediary and due date; totals per currency. Commission is outside branch scope (OQ-174), as Distribution's own reads
/// are; who may run it is the tenant's catalogue.
/// </summary>
internal sealed class BrokerCommissionReport([FromKeyedServices(DistributionDbContext.SchemaName)] NpgsqlDataSource dataSource) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("BROKER_COMMISSION", "Commission by broker", "Distribution",
        "Each commission entitlement due from and to dates, by intermediary and due date: the amount earned and its status, what was clawed back, "
        + "the recovery still owed, and the statement it is on.",
        [
            new("dueFrom", "Due from", ReportParameterKind.Date, true, "year-start"), new("dueTo", "Due to", ReportParameterKind.Date, true, "today"),
            new("intermediary", "Intermediary", ReportParameterKind.Text, false),
            new("status", "Status", ReportParameterKind.Choice, false, null, ["ACCRUED", "PAYABLE", "PAID", "CLAWED_BACK"]),
        ],
        [
            new("intermediary", "Intermediary", ReportColumnKind.Code), new("name", "Name", ReportColumnKind.Text), new("product", "Product", ReportColumnKind.Code),
            new("source", "Source", ReportColumnKind.Code), new("dueDate", "Due date", ReportColumnKind.Date), new("currency", "Currency", ReportColumnKind.Code),
            new("earned", "Earned", ReportColumnKind.Money, "currency"), new("status", "Status", ReportColumnKind.Code),
            new("clawedBack", "Clawed back", ReportColumnKind.Money, "currency"), new("recoveryOwed", "Recovery owed", ReportColumnKind.Money, "currency"),
            new("statementPeriod", "Statement period", ReportColumnKind.Code), new("statementStatus", "Statement status", ReportColumnKind.Code),
        ],
        [
            new("intermediary", ReportTotalKind.Count), new("earned", ReportTotalKind.Sum), new("clawedBack", ReportTotalKind.Sum),
            new("recoveryOwed", ReportTotalKind.Sum),
        ],
        "All branches: commission is outside branch scope (OQ-174)");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken) => ReportSql.Rows(dataSource, query, """
        SELECT e.intermediary_code,
               (SELECT r.legal_name FROM commission.mst_intermediary_register r
                WHERE r.tenant_id = @t AND r.intermediary_code = e.intermediary_code AND r.record_status = ANY(@reference) AND r.effective_from <= @day
                  AND (r.effective_to IS NULL OR r.effective_to > @day)
                ORDER BY r.version DESC LIMIT 1),
               e.product_code, e.source_type, e.due_date, e.currency, e.amount, e.status,
               (SELECT sum(c.amount) FROM commission.clawback c WHERE c.tenant_id = @t AND c.entitlement_id = e.id),
               (SELECT r.amount - r.recovered_amount FROM commission.commission_recovery r WHERE r.tenant_id = @t AND r.entitlement_id = e.id),
               s.period_code, s.status
        FROM commission.commission_entitlement e
        LEFT JOIN commission.commission_statement s ON s.tenant_id = e.tenant_id AND s.id = e.statement_id
        WHERE e.tenant_id = @t AND e.due_date BETWEEN @from AND @to AND (@intermediary::text IS NULL OR e.intermediary_code = @intermediary)
          AND (@status::text IS NULL OR e.status = @status)
        ORDER BY e.intermediary_code, e.due_date, e.id LIMIT @max
        """, command =>
    {
        command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["dueFrom"], System.Globalization.CultureInfo.InvariantCulture) });
        command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["dueTo"], System.Globalization.CultureInfo.InvariantCulture) });
        command.Parameters.AddWithValue("reference", BuildingBlocks.Infrastructure.StaticData.StaticLifecycle.Reference.InForce);
        command.Parameters.AddWithValue("day", query.BusinessDate);
        command.Parameters.Add(new NpgsqlParameter("intermediary", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("intermediary") ?? DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("status") ?? DBNull.Value });
    }, cancellationToken);
}

/// <summary>
/// Reports batch 1 (Ade, 29 December 2026; RPT-001): commission per intermediary, "commission receivable" read as what is payable to intermediaries and
/// the recoveries they owe (decision 7), from commission.commission_entitlement, commission.clawback, commission.commission_recovery and
/// commission.mst_intermediary_register: per intermediary and currency, of the entitlements due in the period, the amounts accrued, payable and paid
/// (by the entitlement's status), what was clawed back from them, and the recovery still owed on them. Commission is outside branch scope (OQ-174), as
/// BROKER_COMMISSION is.
/// </summary>
internal sealed class IntermediaryCommissionReport([FromKeyedServices(DistributionDbContext.SchemaName)] NpgsqlDataSource dataSource) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("INTERMEDIARY_COMM", "Commission per intermediary", "Distribution",
        "Per intermediary and currency, of the commission due from and to dates: accrued, payable, paid, clawed back and the recovery still owed; optionally of "
        + "one intermediary.",
        [
            new("dueFrom", "Due from", ReportParameterKind.Date, true, "year-start"), new("dueTo", "Due to", ReportParameterKind.Date, true, "today"),
            new("intermediary", "Intermediary", ReportParameterKind.Text, false),
        ],
        [
            new("intermediary", "Intermediary", ReportColumnKind.Code), new("name", "Name", ReportColumnKind.Text), new("currency", "Currency", ReportColumnKind.Code),
            new("accrued", "Accrued", ReportColumnKind.Money, "currency"), new("payable", "Payable", ReportColumnKind.Money, "currency"),
            new("paid", "Paid", ReportColumnKind.Money, "currency"), new("clawedBack", "Clawed back", ReportColumnKind.Money, "currency"),
            new("recoveryOwed", "Recovery owed", ReportColumnKind.Money, "currency"),
        ],
        [
            new("intermediary", ReportTotalKind.Count), new("accrued", ReportTotalKind.Sum), new("payable", ReportTotalKind.Sum), new("paid", ReportTotalKind.Sum),
            new("clawedBack", ReportTotalKind.Sum), new("recoveryOwed", ReportTotalKind.Sum),
        ],
        "All branches: commission is outside branch scope (OQ-174)");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken) => ReportSql.Rows(dataSource, query, """
        WITH e AS (
          SELECT e.intermediary_code, e.currency, e.amount, e.status,
                 (SELECT coalesce(sum(c.amount), 0) FROM commission.clawback c WHERE c.tenant_id = @t AND c.entitlement_id = e.id) AS clawed,
                 (SELECT coalesce(sum(r.amount - r.recovered_amount), 0) FROM commission.commission_recovery r WHERE r.tenant_id = @t AND r.entitlement_id = e.id) AS owed
          FROM commission.commission_entitlement e
          WHERE e.tenant_id = @t AND e.due_date BETWEEN @from AND @to AND (@intermediary::text IS NULL OR e.intermediary_code = @intermediary))
        SELECT e.intermediary_code,
               (SELECT r.legal_name FROM commission.mst_intermediary_register r
                WHERE r.tenant_id = @t AND r.intermediary_code = e.intermediary_code AND r.record_status = ANY(@reference) AND r.effective_from <= @day
                  AND (r.effective_to IS NULL OR r.effective_to > @day)
                ORDER BY r.version DESC LIMIT 1),
               e.currency, coalesce(sum(e.amount) FILTER (WHERE e.status = 'ACCRUED'), 0), coalesce(sum(e.amount) FILTER (WHERE e.status = 'PAYABLE'), 0),
               coalesce(sum(e.amount) FILTER (WHERE e.status = 'PAID'), 0), sum(e.clawed), sum(e.owed)
        FROM e
        GROUP BY e.intermediary_code, e.currency
        ORDER BY e.intermediary_code, e.currency LIMIT @max
        """, command =>
    {
        command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["dueFrom"], System.Globalization.CultureInfo.InvariantCulture) });
        command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = DateOnly.Parse(query.Parameters["dueTo"], System.Globalization.CultureInfo.InvariantCulture) });
        command.Parameters.AddWithValue("reference", BuildingBlocks.Infrastructure.StaticData.StaticLifecycle.Reference.InForce);
        command.Parameters.AddWithValue("day", query.BusinessDate);
        command.Parameters.Add(new NpgsqlParameter("intermediary", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("intermediary") ?? DBNull.Value });
    }, cancellationToken);
}
