/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Payments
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

namespace Insys.Payments.Infrastructure.Persistence;

// The Payments part of the Billing and Payments batch (Ade, 28 November 2026). A payment, payout batch or reconciliation exception has no product or
// branch, so, as the trial balance, these reports' rows are only for a caller unrestricted by branch and product (F103). No counterparty, bank
// detail, external reference, narrative or failure text.

/// <summary>Shared parameter plumbing for Payments' reports.</summary>
internal static class PaymentReportParameters
{
    public static void Text(NpgsqlCommand command, string name, ReportQuery query, string parameter) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault(parameter) ?? DBNull.Value });

    public static void Date(NpgsqlCommand command, string name, ReportQuery query, string parameter) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Date)
            { Value = query.Parameters.GetValueOrDefault(parameter) is { } d ? DateOnly.Parse(d, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });

    public const string Unrestricted = "Payments aren't a product's or a branch's: shown only to a caller unrestricted by branch and product";
}

/// <summary>Report 22: collections, payments in counted and summed by month initiated (the tenant's time zone), status and method.</summary>
internal sealed class CollectionsReport([FromKeyedServices(PaymentsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones) : IReport
{
    public static readonly string[] Statuses = ["INITIATED", "PENDING", "SUCCEEDED", "FAILED", "UNKNOWN", "REVERSED"];

    public ReportDescriptor Descriptor { get; } = new("COLLECTIONS", "Collections", "Payments",
        "Payments in by month, status and method: how many and how much; initiated from and to dates, optionally of one status or method.",
        [
            new("initiatedFrom", "Initiated from", ReportParameterKind.Date, true, "year-start"), new("initiatedTo", "Initiated to", ReportParameterKind.Date, true, "today"),
            new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("method", "Method", ReportParameterKind.Text, false),
        ],
        [
            new("month", "Month", ReportColumnKind.Month), new("status", "Status", ReportColumnKind.Code), new("method", "Method", ReportColumnKind.Code),
            new("currency", "Currency", ReportColumnKind.Code), new("payments", "Payments", ReportColumnKind.Integer), new("amount", "Amount", ReportColumnKind.Money, "currency"),
        ],
        [new("payments", ReportTotalKind.Sum), new("amount", ReportTotalKind.Sum)],
        PaymentReportParameters.Unrestricted);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT to_char((p.initiated_at AT TIME ZONE @zone)::date, 'YYYY-MM'), p.status, p.method_code, p.currency, count(*)::int, sum(p.amount)
            FROM payment.payment p
            WHERE p.tenant_id = @t AND p.direction = 'IN' AND (p.initiated_at AT TIME ZONE @zone)::date BETWEEN @from AND @to
              AND (@status::text IS NULL OR p.status = @status) AND (@method::text IS NULL OR p.method_code = @method)
            GROUP BY 1, p.status, p.method_code, p.currency
            ORDER BY 1, p.status, p.method_code LIMIT @max
            """, command =>
        {
            PaymentReportParameters.Date(command, "from", query, "initiatedFrom");
            PaymentReportParameters.Date(command, "to", query, "initiatedTo");
            PaymentReportParameters.Text(command, "status", query, "status");
            PaymentReportParameters.Text(command, "method", query, "method");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}

/// <summary>Report 24: payouts, each payout batch with its status, count and total, and each failed payout, with the date (the tenant's time zone).</summary>
internal sealed class PayoutsReport([FromKeyedServices(PaymentsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones) : IReport
{
    public static readonly string[] Kinds = ["BATCH", "FAILED_PAYOUT"];

    public ReportDescriptor Descriptor { get; } = new("PAYOUTS", "Payouts", "Payments",
        "Payout batches by status, with their count and total, and failed payouts; optionally of one kind or status.",
        [new("kind", "Kind", ReportParameterKind.Choice, false, Values: Kinds), new("status", "Status", ReportParameterKind.Text, false)],
        [
            new("kind", "Kind", ReportColumnKind.Code), new("reference", "Reference", ReportColumnKind.Code), new("purpose", "Purpose", ReportColumnKind.Code),
            new("status", "Status", ReportColumnKind.Code), new("date", "Date", ReportColumnKind.Date), new("currency", "Currency", ReportColumnKind.Code),
            new("payments", "Payments", ReportColumnKind.Integer), new("amount", "Amount", ReportColumnKind.Money, "currency"),
        ],
        [new("reference", ReportTotalKind.Count), new("amount", ReportTotalKind.Sum)],
        PaymentReportParameters.Unrestricted);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT * FROM (
              SELECT 'BATCH' AS kind, b.batch_ref AS reference, b.purpose, b.status, (coalesce(b.built_at, b.created_at) AT TIME ZONE @zone)::date AS on_date, b.currency,
                     b.payment_count, b.total_amount
              FROM payment.payout_batch b WHERE b.tenant_id = @t
              UNION ALL
              SELECT 'FAILED_PAYOUT', p.payment_ref, p.purpose, p.status, (p.initiated_at AT TIME ZONE @zone)::date, p.currency, 1, p.amount
              FROM payment.payment p WHERE p.tenant_id = @t AND p.direction = 'OUT' AND p.status = 'FAILED') x
            WHERE (@kind::text IS NULL OR x.kind = @kind) AND (@status::text IS NULL OR x.status = @status)
            ORDER BY x.kind, x.on_date DESC, x.reference LIMIT @max
            """, command =>
        {
            PaymentReportParameters.Text(command, "kind", query, "kind");
            PaymentReportParameters.Text(command, "status", query, "status");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}

/// <summary>Report 25: bank reconciliation exceptions outstanding (open or investigating), with the statement date, the days since raised and the amount.</summary>
internal sealed class ReconciliationExceptionsReport([FromKeyedServices(PaymentsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public static readonly string[] Statuses = ["OPEN", "INVESTIGATING"];

    public ReportDescriptor Descriptor { get; } = new("RECON_EXCEPTIONS", "Bank reconciliation exceptions", "Payments",
        "Bank reconciliation exceptions outstanding, by type and status, with the statement date, days open and the amount; optionally of one status or type.",
        [new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("type", "Type", ReportParameterKind.Text, false)],
        [
            new("type", "Type", ReportColumnKind.Code), new("status", "Status", ReportColumnKind.Code), new("raisedOn", "Raised", ReportColumnKind.Date),
            new("daysOpen", "Days open", ReportColumnKind.Integer), new("statementDate", "Statement date", ReportColumnKind.Date), new("currency", "Currency", ReportColumnKind.Code),
            new("amount", "Amount", ReportColumnKind.Money, "currency"),
        ],
        [new("type", ReportTotalKind.Count), new("amount", ReportTotalKind.Sum)],
        PaymentReportParameters.Unrestricted);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT e.exception_type, e.status, (e.raised_at AT TIME ZONE @zone)::date, (@day - (e.raised_at AT TIME ZONE @zone)::date)::int, l.statement_date,
                   coalesce(l.currency, p.currency), e.amount
            FROM payment.reconciliation_exception e
            LEFT JOIN payment.bank_statement_line l ON l.tenant_id = e.tenant_id AND l.id = e.statement_line_id
            LEFT JOIN payment.payment p ON p.tenant_id = e.tenant_id AND p.id = e.payment_id
            WHERE e.tenant_id = @t AND e.status IN ('OPEN', 'INVESTIGATING')
              AND (@status::text IS NULL OR e.status = @status) AND (@type::text IS NULL OR e.exception_type = @type)
            ORDER BY e.raised_at, e.exception_type LIMIT @max
            """, command =>
        {
            PaymentReportParameters.Text(command, "status", query, "status");
            PaymentReportParameters.Text(command, "type", query, "type");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
            command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = query.BusinessDate });
        }, cancellationToken);
    }
}

/// <summary>
/// Reports batch 1 (Ade, 29 December 2026; RPT-001): payments and receipts combined, from payment.payment: each payment, in or out, initiated in the
/// period (the tenant's dates), with its purpose, the kind of record it is for, method, provider, status and value date; money in shows as received,
/// money out as paid out (decision 8: each payment; a summary later if wanted). "Receipts" are payments in, not the numbered receipts E06 adds.
/// </summary>
internal sealed class CashMovementsReport([FromKeyedServices(PaymentsDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones) : IReport
{
    public static readonly string[] Directions = ["IN", "OUT"];

    public ReportDescriptor Descriptor { get; } = new("CASH_MOVEMENTS", "Payments and receipts combined", "Payments",
        "Each payment in or out initiated from and to dates, with its purpose, method, provider, status and value date: money received and paid out; "
        + "optionally of one direction, status or method.",
        [
            new("from", "Initiated from", ReportParameterKind.Date, true, "month-start"), new("to", "Initiated to", ReportParameterKind.Date, true, "today"),
            new("direction", "Direction", ReportParameterKind.Choice, false, Values: Directions),
            new("status", "Status", ReportParameterKind.Choice, false, Values: CollectionsReport.Statuses), new("method", "Method", ReportParameterKind.Text, false),
        ],
        [
            new("paymentRef", "Payment reference", ReportColumnKind.Code), new("direction", "Direction", ReportColumnKind.Code), new("purpose", "Purpose", ReportColumnKind.Code),
            new("businessRefType", "For", ReportColumnKind.Code), new("method", "Method", ReportColumnKind.Code), new("provider", "Provider", ReportColumnKind.Code),
            new("status", "Status", ReportColumnKind.Code), new("initiatedOn", "Initiated", ReportColumnKind.Date), new("valueDate", "Value date", ReportColumnKind.Date),
            new("currency", "Currency", ReportColumnKind.Code), new("received", "Received", ReportColumnKind.Money, "currency"),
            new("paidOut", "Paid out", ReportColumnKind.Money, "currency"),
        ],
        [new("paymentRef", ReportTotalKind.Count), new("received", ReportTotalKind.Sum), new("paidOut", ReportTotalKind.Sum)],
        PaymentReportParameters.Unrestricted + ". Receipts are payments in, not numbered receipts");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT p.payment_ref, p.direction, p.purpose, p.business_ref_type, p.method_code, p.provider_code, p.status, (p.initiated_at AT TIME ZONE @zone)::date,
                   p.value_date, p.currency, CASE WHEN p.direction = 'IN' THEN p.amount END, CASE WHEN p.direction = 'OUT' THEN p.amount END
            FROM payment.payment p
            WHERE p.tenant_id = @t AND (p.initiated_at AT TIME ZONE @zone)::date BETWEEN @from AND @to
              AND (@direction::text IS NULL OR p.direction = @direction) AND (@status::text IS NULL OR p.status = @status)
              AND (@method::text IS NULL OR p.method_code = @method)
            ORDER BY p.initiated_at, p.payment_ref LIMIT @max
            """, command =>
        {
            PaymentReportParameters.Date(command, "from", query, "from");
            PaymentReportParameters.Date(command, "to", query, "to");
            PaymentReportParameters.Text(command, "direction", query, "direction");
            PaymentReportParameters.Text(command, "status", query, "status");
            PaymentReportParameters.Text(command, "method", query, "method");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}
