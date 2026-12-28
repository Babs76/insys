/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Finance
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

namespace Insys.Finance.Infrastructure.Persistence;

/// <summary>
/// Report 26 (Ade, 28 November 2026): the trial balance of an accounting period, by account and currency, as FinanceTrialBalance gives it: the
/// debits and credits of the period's journals. The ledger has no product or branch, so only a caller whose scope for running reports is
/// unrestricted (F103) gets its rows; anyone narrower gets none.
/// </summary>
internal sealed class TrialBalanceReport([FromKeyedServices(FinanceDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("TRIAL_BALANCE", "Trial balance", "Finance",
        "Each account's debits, credits and balance (debits less credits) from the journals of an accounting period, by currency.",
        [new("period", "Accounting period", ReportParameterKind.Month, true, "this-month")],
        [
            new("account", "Account", ReportColumnKind.Code), new("currency", "Currency", ReportColumnKind.Code),
            new("debit", "Debit", ReportColumnKind.Money, "currency"), new("credit", "Credit", ReportColumnKind.Money, "currency"),
            new("balance", "Balance", ReportColumnKind.Money, "currency"),
        ],
        [new("debit", ReportTotalKind.Sum), new("credit", ReportTotalKind.Sum), new("balance", ReportTotalKind.Sum)],
        "The whole ledger: shown only to a caller unrestricted by branch and product");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT e.account_code, e.currency, sum(e.debit), sum(e.credit), sum(e.debit) - sum(e.credit)
            FROM finance.subledger_entry e
            WHERE e.tenant_id = @t AND EXISTS (SELECT 1 FROM finance.journal j WHERE j.tenant_id = e.tenant_id AND j.id = e.journal_id AND j.period_code = @period)
            GROUP BY e.account_code, e.currency ORDER BY e.account_code, e.currency LIMIT @max
            """, command => command.Parameters.Add(new NpgsqlParameter("period", NpgsqlDbType.Text) { Value = query.Parameters["period"] }), cancellationToken);
    }
}

/// <summary>
/// Report 27 (Ade, 28 November 2026): journals and posting exceptions, from finance.journal and finance.posting_exception: journals counted by period,
/// status and source, and posting exceptions by the month raised, status and event type, with the oldest's date. Never an exception's error text, which
/// can carry the event's data. The ledger, so, as the trial balance, only for a caller unrestricted by branch and product (F103).
/// </summary>
internal sealed class JournalsAndExceptionsReport([FromKeyedServices(FinanceDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Kinds = ["JOURNAL", "POSTING_EXCEPTION"];

    public ReportDescriptor Descriptor { get; } = new("JOURNALS", "Journals and posting exceptions", "Finance",
        "Journals by accounting period, status and source, and posting exceptions by month, status and event type; optionally of one kind or period.",
        [new("kind", "Kind", ReportParameterKind.Choice, false, Values: Kinds), new("period", "Period", ReportParameterKind.Text, false)],
        [
            new("kind", "Kind", ReportColumnKind.Code), new("period", "Period", ReportColumnKind.Code), new("status", "Status", ReportColumnKind.Code),
            new("source", "Source or event type", ReportColumnKind.Code), new("count", "Count", ReportColumnKind.Integer), new("oldest", "Oldest", ReportColumnKind.Date),
        ],
        [new("count", ReportTotalKind.Sum)],
        "The whole ledger: shown only to a caller unrestricted by branch and product");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT * FROM (
              SELECT 'JOURNAL' AS kind, j.period_code AS period, j.status, j.source_domain AS source, count(*)::int AS n, min(j.accounting_date) AS oldest
              FROM finance.journal j WHERE j.tenant_id = @t GROUP BY j.period_code, j.status, j.source_domain
              UNION ALL
              SELECT 'POSTING_EXCEPTION', to_char(e.created_at, 'YYYY-MM'), e.status, e.event_type, count(*)::int, min(e.created_at)::date
              FROM finance.posting_exception e WHERE e.tenant_id = @t GROUP BY to_char(e.created_at, 'YYYY-MM'), e.status, e.event_type) x
            WHERE (@kind::text IS NULL OR x.kind = @kind) AND (@period::text IS NULL OR x.period = @period)
            ORDER BY x.kind, x.period, x.status, x.source LIMIT @max
            """, command =>
        {
            command.Parameters.Add(new NpgsqlParameter("kind", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("kind") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("period", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("period") ?? DBNull.Value });
        }, cancellationToken);
    }
}

