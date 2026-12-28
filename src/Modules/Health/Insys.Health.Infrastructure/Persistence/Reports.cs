/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Health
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

namespace Insys.Health.Infrastructure.Persistence;

// The Health batch (Ade, 28 November 2026): counts and amounts only. No member, patient, dependant, diagnosis, condition, tariff, clinical reason or
// note is read or shown (HLT-008); a provider is its code. Where a record belongs to a membership, the membership's product and branch are its scope
// (F103); a record with neither (payment runs, statements) is only for a caller unrestricted by branch and product.

/// <summary>Shared parameter plumbing for Health's reports.</summary>
internal static class HealthReportParameters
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
}

/// <summary>Report 9: the health membership register, members by scheme, plan and status (counts only).</summary>
internal sealed class HealthMembershipRegisterReport([FromKeyedServices(HealthDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Statuses = ["PENDING", "ACTIVE", "SUSPENDED", "TERMINATED"];

    public ReportDescriptor Descriptor { get; } = new("HEALTH_MEMBERSHIPS", "Health membership register", "Health",
        "Memberships counted by scheme, plan and status; optionally of one status or product. Counts only.",
        [new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("product", "Product", ReportParameterKind.Text, false)],
        [
            new("scheme", "Scheme", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code), new("plan", "Plan", ReportColumnKind.Code),
            new("status", "Status", ReportColumnKind.Code), new("memberships", "Memberships", ReportColumnKind.Integer),
        ],
        [new("memberships", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "m.product_code", "m.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT s.scheme_number, m.product_code, m.plan_code, m.status, count(*)::int
            FROM health.membership m
            LEFT JOIN health.scheme s ON s.tenant_id = m.tenant_id AND s.id = m.scheme_id
            WHERE m.tenant_id = @t AND {scope} AND (@status::text IS NULL OR m.status = @status) AND (@product::text IS NULL OR m.product_code = @product)
            GROUP BY s.scheme_number, m.product_code, m.plan_code, m.status
            ORDER BY s.scheme_number NULLS FIRST, m.product_code, m.plan_code, m.status LIMIT @max
            """, command =>
        {
            HealthReportParameters.Scope(command, scopeCommand);
            HealthReportParameters.Text(command, "status", query, "status");
            HealthReportParameters.Text(command, "product", query, "product");
        }, cancellationToken);
    }
}

/// <summary>Report 14: health claims, claimed against paid, by provider and service month (counts and amounts only).</summary>
internal sealed class HealthClaimsPaidReport([FromKeyedServices(HealthDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("HEALTH_CLAIMS_PAID", "Health claims, claimed against paid", "Health",
        "Health claims by provider and service month: how many, claimed and paid; optionally of one provider, served from and to months. Counts and amounts only.",
        [
            new("servedFrom", "Served from", ReportParameterKind.Date, true, "year-start"), new("servedTo", "Served to", ReportParameterKind.Date, true, "today"),
            new("provider", "Provider", ReportParameterKind.Text, false),
        ],
        [
            new("provider", "Provider", ReportColumnKind.Code), new("serviceMonth", "Service month", ReportColumnKind.Month), new("currency", "Currency", ReportColumnKind.Code),
            new("claims", "Claims", ReportColumnKind.Integer), new("claimed", "Claimed", ReportColumnKind.Money, "currency"), new("paid", "Paid", ReportColumnKind.Money, "currency"),
        ],
        [new("claims", ReportTotalKind.Sum), new("claimed", ReportTotalKind.Sum), new("paid", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "m.product_code", "m.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT c.provider_id, to_char(c.service_date, 'YYYY-MM'), c.currency, count(*)::int, sum(c.total_claimed), sum(coalesce(c.total_paid, 0))
            FROM health.medical_claim c
            JOIN health.membership m ON m.tenant_id = c.tenant_id AND m.id = c.membership_id
            WHERE c.tenant_id = @t AND {scope} AND c.status <> 'REVERSED' AND c.service_date BETWEEN @from AND @to
              AND (@provider::text IS NULL OR c.provider_id = @provider)
            GROUP BY c.provider_id, to_char(c.service_date, 'YYYY-MM'), c.currency
            ORDER BY c.provider_id, 2 LIMIT @max
            """, command =>
        {
            HealthReportParameters.Scope(command, scopeCommand);
            HealthReportParameters.Date(command, "from", query, "servedFrom");
            HealthReportParameters.Date(command, "to", query, "servedTo");
            HealthReportParameters.Text(command, "provider", query, "provider");
        }, cancellationToken);
    }
}

/// <summary>Report 15: health pre-authorisations by status (counts and amounts only, in the membership's currency).</summary>
internal sealed class HealthPreauthorisationsReport([FromKeyedServices(HealthDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Statuses = ["REQUESTED", "IN_REVIEW", "APPROVED", "CONDITIONALLY_APPROVED", "REJECTED", "UTILISED", "EXPIRED", "CANCELLED"];

    public ReportDescriptor Descriptor { get; } = new("HEALTH_PREAUTHS", "Health pre-authorisations", "Health",
        "Pre-authorisations by status and product: how many, requested and authorised; optionally of one status or product. Counts and amounts only.",
        [new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("product", "Product", ReportParameterKind.Text, false)],
        [
            new("status", "Status", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code), new("currency", "Currency", ReportColumnKind.Code),
            new("preauthorisations", "Pre-authorisations", ReportColumnKind.Integer), new("requested", "Requested", ReportColumnKind.Money, "currency"),
            new("authorised", "Authorised", ReportColumnKind.Money, "currency"),
        ],
        [new("preauthorisations", ReportTotalKind.Sum), new("requested", ReportTotalKind.Sum), new("authorised", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "m.product_code", "m.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT p.status, m.product_code, m.currency, count(*)::int, sum(coalesce(p.requested_amount, 0)), sum(coalesce(p.authorised_amount, 0))
            FROM health.preauthorisation p
            JOIN health.membership m ON m.tenant_id = p.tenant_id AND m.id = p.membership_id
            WHERE p.tenant_id = @t AND {scope} AND (@status::text IS NULL OR p.status = @status) AND (@product::text IS NULL OR m.product_code = @product)
            GROUP BY p.status, m.product_code, m.currency
            ORDER BY p.status, m.product_code LIMIT @max
            """, command =>
        {
            HealthReportParameters.Scope(command, scopeCommand);
            HealthReportParameters.Text(command, "status", query, "status");
            HealthReportParameters.Text(command, "product", query, "product");
        }, cancellationToken);
    }
}

/// <summary>Report 16: health care management, utilisation and complex cases, chronic registrations and referrals by status (counts only).</summary>
internal sealed class HealthCareManagementReport([FromKeyedServices(HealthDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Kinds = ["UTILISATION_CASE", "COMPLEX_CASE", "CHRONIC_REGISTRATION", "REFERRAL"];

    public ReportDescriptor Descriptor { get; } = new("HEALTH_CARE_MGMT", "Health care management", "Health",
        "Utilisation cases, complex cases, chronic registrations and referrals counted by kind, status and product; optionally of one kind. Counts only, no medical detail.",
        [new("kind", "Kind", ReportParameterKind.Choice, false, Values: Kinds), new("product", "Product", ReportParameterKind.Text, false)],
        [
            new("kind", "Kind", ReportColumnKind.Code), new("status", "Status", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code),
            new("count", "Count", ReportColumnKind.Integer),
        ],
        [new("count", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "m.product_code", "m.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT x.kind, x.status, m.product_code, count(*)::int
            FROM (SELECT tenant_id, membership_id, 'UTILISATION_CASE' AS kind, status FROM health.utilisation_case
                  UNION ALL SELECT tenant_id, membership_id, 'COMPLEX_CASE', status FROM health.complex_case
                  UNION ALL SELECT tenant_id, membership_id, 'CHRONIC_REGISTRATION', status FROM health.chronic_registration
                  UNION ALL SELECT tenant_id, membership_id, 'REFERRAL', status FROM health.clinical_referral) x
            JOIN health.membership m ON m.tenant_id = x.tenant_id AND m.id = x.membership_id
            WHERE x.tenant_id = @t AND {scope} AND (@kind::text IS NULL OR x.kind = @kind) AND (@product::text IS NULL OR m.product_code = @product)
            GROUP BY x.kind, x.status, m.product_code
            ORDER BY x.kind, x.status, m.product_code LIMIT @max
            """, command =>
        {
            HealthReportParameters.Scope(command, scopeCommand);
            HealthReportParameters.Text(command, "kind", query, "kind");
            HealthReportParameters.Text(command, "product", query, "product");
        }, cancellationToken);
    }
}

/// <summary>
/// Report 30: health provider payments: payment runs, provider statements, recoveries and credit notes, each with its reference, status, date and
/// amount. None has a product or branch, so only for a caller unrestricted by branch and product (F103).
/// </summary>
internal sealed class HealthProviderPaymentsReport([FromKeyedServices(HealthDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Kinds = ["PAYMENT_RUN", "STATEMENT", "RECOVERY", "CREDIT_NOTE"];

    public ReportDescriptor Descriptor { get; } = new("HEALTH_PROVIDER_PAY", "Health provider payments", "Health",
        "Provider payment runs, statements, recoveries and credit notes, with their status, date and amount; optionally of one kind or provider.",
        [new("kind", "Kind", ReportParameterKind.Choice, false, Values: Kinds), new("provider", "Provider", ReportParameterKind.Text, false)],
        [
            new("kind", "Kind", ReportColumnKind.Code), new("reference", "Reference", ReportColumnKind.Code), new("provider", "Provider", ReportColumnKind.Code),
            new("status", "Status", ReportColumnKind.Code), new("date", "Date", ReportColumnKind.Date), new("currency", "Currency", ReportColumnKind.Code),
            new("amount", "Amount", ReportColumnKind.Money, "currency"), new("balance", "Balance", ReportColumnKind.Money, "currency"),
        ],
        [new("reference", ReportTotalKind.Count), new("amount", ReportTotalKind.Sum), new("balance", ReportTotalKind.Sum)],
        "Provider payments aren't a product's or a branch's: shown only to a caller unrestricted by branch and product");

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted)
        {
            return Task.FromResult(new ReportRows([]));
        }

        return ReportSql.Rows(dataSource, query, """
            SELECT * FROM (
              SELECT 'PAYMENT_RUN' AS kind, r.run_code AS reference, NULL::text AS provider, r.status, r.cut_off::date AS on_date, r.currency, r.total_amount, NULL::numeric
              FROM health.provider_payment_run r WHERE r.tenant_id = @t
              UNION ALL
              SELECT 'STATEMENT', s.statement_ref, s.provider_id, s.status, s.period_to, s.currency, NULL::numeric, NULL::numeric
              FROM health.provider_statement s WHERE s.tenant_id = @t
              UNION ALL
              SELECT 'RECOVERY', v.recovery_number, v.provider_id, v.status, v.raised_on, v.currency, v.original_amount, v.balance
              FROM health.provider_recovery v WHERE v.tenant_id = @t
              UNION ALL
              SELECT 'CREDIT_NOTE', n.credit_note_number, n.provider_id, n.status, n.created_at::date, n.currency, n.amount, NULL::numeric
              FROM health.provider_credit_note n WHERE n.tenant_id = @t) x
            WHERE (@kind::text IS NULL OR x.kind = @kind) AND (@provider::text IS NULL OR x.provider = @provider)
            ORDER BY x.kind, x.on_date DESC NULLS LAST, x.reference LIMIT @max
            """, command =>
        {
            HealthReportParameters.Text(command, "kind", query, "kind");
            HealthReportParameters.Text(command, "provider", query, "provider");
        }, cancellationToken);
    }
}
