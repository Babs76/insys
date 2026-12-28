/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : ClaimsFramework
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

namespace Insys.ClaimsFramework.Infrastructure.Persistence;

/// <summary>
/// Report 10 (Ade, 28 November 2026): the claims register over every line, from claims.claim_register: claim number, line, policy,
/// product, branch and the date registered (in the tenant's time zone), optionally of one line or product, or registered in a period.
/// The caller's branch and product scope (F103) applies over the registration's product and node, as the register's own list does. It
/// carries no claim detail, so a Health claim shows only what the register holds.
/// </summary>
internal sealed class ClaimsRegisterReport([FromKeyedServices(ClaimsFrameworkDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution,
    TenantTimeZones zones) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("CLAIMS_REGISTER", "Claims register", "Claims",
        "Every registered claim across Life, General and Health: claim number, line, policy, product, branch and date registered; optionally of one line or "
        + "product, or registered from and to dates.",
        [
            new("line", "Line", ReportParameterKind.Choice, false, Values: ["LIFE", "GENERAL", "HEALTH"]), new("product", "Product", ReportParameterKind.Text, false),
            new("registeredFrom", "Registered from", ReportParameterKind.Date, false), new("registeredTo", "Registered to", ReportParameterKind.Date, false),
        ],
        [
            new("claimNumber", "Claim number", ReportColumnKind.Code), new("line", "Line", ReportColumnKind.Code), new("policy", "Policy", ReportColumnKind.Code),
            new("product", "Product", ReportColumnKind.Code), new("branch", "Branch", ReportColumnKind.Code), new("registeredOn", "Registered", ReportColumnKind.Date),
        ],
        [new("claimNumber", ReportTotalKind.Count)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "r.product_code", "r.org_node_code", scopeCommand);
        // The register holds the policy's reference, not its number (the number is the owning line's). The beta shows the reference;
        // after the beta the number is stored at registration (Ade, 29 November 2026, OQ-206 (d)).
        return ReportSql.Rows(dataSource, query, $"""
            SELECT r.claim_number, r.domain, r.policy_ref::text, r.product_code, r.org_node_code, (r.registered_at AT TIME ZONE @zone)::date
            FROM claims.claim_register r
            WHERE r.tenant_id = @t AND {scope}
              AND (@line::text IS NULL OR r.domain = @line) AND (@product::text IS NULL OR r.product_code = @product)
              AND (@from::date IS NULL OR (r.registered_at AT TIME ZONE @zone)::date >= @from) AND (@to::date IS NULL OR (r.registered_at AT TIME ZONE @zone)::date <= @to)
            ORDER BY r.registered_at, r.claim_number LIMIT @max
            """, command =>
        {
            foreach (NpgsqlParameter p in scopeCommand.Parameters)
            {
                command.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value });
            }

            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
            command.Parameters.Add(new NpgsqlParameter("line", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("line") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("product", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("product") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.Date)
                { Value = query.Parameters.GetValueOrDefault("registeredFrom") is { } f ? DateOnly.Parse(f, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date)
                { Value = query.Parameters.GetValueOrDefault("registeredTo") is { } t ? DateOnly.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
        }, cancellationToken);
    }
}

/// <summary>
/// Report 17 (Ade, 28 November 2026): fraud cases by line and status, from claims.fraud_case: each case with its line, claim, status and outcome, the dates
/// opened and concluded (the tenant's time zone) and how many indicators raised it. No investigator, indicator code, party or reason. The case's product
/// and branch are its claim's in the register, and the caller's scope (F103) applies over them; a case raised on a policy with no claim has neither, so
/// it is only for a caller unrestricted by branch and product.
/// </summary>
internal sealed class FraudCasesReport([FromKeyedServices(ClaimsFrameworkDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones) : IReport
{
    public static readonly string[] Lines = ["LIFE", "GENERAL"];
    public static readonly string[] Statuses = ["OPENED", "INVESTIGATING", "CONCLUDED"];

    public ReportDescriptor Descriptor { get; } = new("FRAUD_CASES", "Fraud cases", "Claims",
        "Fraud cases by line and status, with their claim, outcome, the dates opened and concluded and how many indicators raised them.",
        [new("line", "Line", ReportParameterKind.Choice, false, Values: Lines), new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses)],
        [
            new("caseNumber", "Case number", ReportColumnKind.Code), new("line", "Line", ReportColumnKind.Code), new("claimNumber", "Claim number", ReportColumnKind.Code),
            new("status", "Status", ReportColumnKind.Code), new("outcome", "Outcome", ReportColumnKind.Code), new("openedOn", "Opened", ReportColumnKind.Date),
            new("concludedOn", "Concluded", ReportColumnKind.Date), new("indicators", "Indicators", ReportColumnKind.Integer),
            new("product", "Product", ReportColumnKind.Code), new("branch", "Branch", ReportColumnKind.Code),
        ],
        [new("caseNumber", ReportTotalKind.Count)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "r.product_code", "r.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT f.case_number, f.domain, f.claim_number, f.status, f.outcome, (f.created_at AT TIME ZONE @zone)::date, (f.concluded_at AT TIME ZONE @zone)::date,
                   coalesce(cardinality(f.indicator_codes), 0), r.product_code, r.org_node_code
            FROM claims.fraud_case f
            LEFT JOIN claims.claim_register r ON r.tenant_id = f.tenant_id AND r.claim_number = f.claim_number
            WHERE f.tenant_id = @t AND {scope}
              AND (@line::text IS NULL OR f.domain = @line) AND (@status::text IS NULL OR f.status = @status)
            ORDER BY f.domain, f.status, f.case_number LIMIT @max
            """, command =>
        {
            foreach (NpgsqlParameter p in scopeCommand.Parameters)
            {
                command.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value });
            }

            command.Parameters.Add(new NpgsqlParameter("line", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("line") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("status") ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}

