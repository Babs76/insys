/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Life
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

namespace Insys.Life.Infrastructure.Persistence;

/// <summary>
/// Report 1 (Ade, 28 November 2026): the Life policy register, from life.policy: each policy with its product, status, inception and term
/// end, branch and currency, optionally of one status or product, or incepted in a period. The caller's branch and product scope (F103)
/// applies over the policy's product and organisation node, as Life's lists do. No party's name or identifier is shown.
/// </summary>
internal sealed class LifePolicyRegisterReport([FromKeyedServices(LifeDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Statuses = ["ISSUED", "IN_FORCE", "LAPSED", "TERMINATED", "PAID_UP", "SURRENDERED", "CLAIMED", "MATURED"];

    public ReportDescriptor Descriptor { get; } = new("LIFE_POLICIES", "Life policy register", "Life",
        "Life policies with their product, status, inception and term end, branch and currency; optionally of one status or product, or incepted from and to dates.",
        [
            new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("product", "Product", ReportParameterKind.Text, false),
            new("inceptionFrom", "Incepted from", ReportParameterKind.Date, false), new("inceptionTo", "Incepted to", ReportParameterKind.Date, false),
        ],
        [
            new("policyNumber", "Policy number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code),
            new("productVersion", "Product version", ReportColumnKind.Integer), new("status", "Status", ReportColumnKind.Code),
            new("inceptionDate", "Inception", ReportColumnKind.Date), new("termEndDate", "Term end", ReportColumnKind.Date),
            new("branch", "Branch", ReportColumnKind.Code), new("currency", "Currency", ReportColumnKind.Code),
            new("premiumFrequency", "Premium frequency", ReportColumnKind.Code), new("intermediary", "Intermediary", ReportColumnKind.Code),
        ],
        [new("policyNumber", ReportTotalKind.Count)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "p.product_code", "p.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT p.policy_number, p.product_code, p.product_version, p.status, p.inception_date, p.term_end_date, p.org_node_code, p.currency,
                   p.premium_frequency, p.intermediary_code
            FROM life.policy p
            WHERE p.tenant_id = @t AND {scope}
              AND (@status::text IS NULL OR p.status = @status) AND (@product::text IS NULL OR p.product_code = @product)
              AND (@from::date IS NULL OR p.inception_date >= @from) AND (@to::date IS NULL OR p.inception_date <= @to)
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
                { Value = query.Parameters.GetValueOrDefault("inceptionFrom") is { } f ? DateOnly.Parse(f, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date)
                { Value = query.Parameters.GetValueOrDefault("inceptionTo") is { } t ? DateOnly.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
        }, cancellationToken);
    }
}

/// <summary>Shared parameter plumbing for Life's reports: optional text and date parameters, and the caller's scope copied in.</summary>
internal static class LifeReportParameters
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

/// <summary>
/// Report 2 (Ade, 28 November 2026): the Life new business pipeline, from life.proposal and its underwriting case: each proposal with its product,
/// status, channel, intermediary, the date submitted (the tenant's time zone) and quoted premium, and its underwriting case's status and the user it is
/// assigned to. TODO(spec): the underwriter is shown by user id; a name lives in Identity, which a Life report can't read (OQ-208). Scope over the
/// proposal's product and branch (F103). No party's name or identifier.
/// </summary>
internal sealed class LifeNewBusinessReport([FromKeyedServices(LifeDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public static readonly string[] Statuses = ["DRAFT", "QUOTED", "SUBMITTED", "IN_UNDERWRITING", "ACCEPTED", "DECLINED", "POSTPONED", "WITHDRAWN", "CONVERTED"];
    public static readonly string[] CaseStatuses = ["OPEN", "AWAITING_EVIDENCE", "IN_ASSESSMENT", "REFERRED", "DECIDED"];

    public ReportDescriptor Descriptor { get; } = new("LIFE_NEW_BUSINESS", "Life new business pipeline", "Life",
        "Life proposals by status, with their underwriting case's status and underwriter; optionally of one status, case status or product.",
        [
            new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("caseStatus", "Underwriting status", ReportParameterKind.Choice, false, Values: CaseStatuses),
            new("product", "Product", ReportParameterKind.Text, false),
        ],
        [
            new("proposalNumber", "Proposal number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code), new("status", "Status", ReportColumnKind.Code),
            new("channel", "Channel", ReportColumnKind.Code), new("intermediary", "Intermediary", ReportColumnKind.Code), new("submittedOn", "Submitted", ReportColumnKind.Date),
            new("currency", "Currency", ReportColumnKind.Code), new("quotedPremium", "Quoted premium", ReportColumnKind.Money, "currency"),
            new("caseStatus", "Underwriting status", ReportColumnKind.Code), new("underwriter", "Underwriter (user id)", ReportColumnKind.Code),
            new("branch", "Branch", ReportColumnKind.Code),
        ],
        [new("proposalNumber", ReportTotalKind.Count), new("quotedPremium", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "p.product_code", "p.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT p.proposal_number, p.product_code, p.status, p.channel_code, p.intermediary_code, (p.submitted_at AT TIME ZONE @zone)::date, p.currency,
                   p.quoted_premium, u.status, u.assigned_to::text, p.org_node_code
            FROM life.proposal p
            LEFT JOIN life.underwriting_case u ON u.tenant_id = p.tenant_id AND u.proposal_id = p.id
            WHERE p.tenant_id = @t AND {scope}
              AND (@status::text IS NULL OR p.status = @status) AND (@caseStatus::text IS NULL OR u.status = @caseStatus)
              AND (@product::text IS NULL OR p.product_code = @product)
            ORDER BY p.proposal_number LIMIT @max
            """, command =>
        {
            LifeReportParameters.Scope(command, scopeCommand);
            LifeReportParameters.Text(command, "status", query, "status");
            LifeReportParameters.Text(command, "caseStatus", query, "caseStatus");
            LifeReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}

/// <summary>
/// Report 3 (Ade, 28 November 2026): Life policy loans, from life.policy_loan and its policy: each loan with its policy, product, status, date issued,
/// principal and balance in the policy's currency; optionally of one status or policy. Scope over the policy's product and branch (F103).
/// </summary>
internal sealed class LifePolicyLoansReport([FromKeyedServices(LifeDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Statuses = ["ACTIVE", "REPAID", "OFFSET"];

    public ReportDescriptor Descriptor { get; } = new("LIFE_POLICY_LOANS", "Life policy loans", "Life",
        "Life policy loans by status and policy, with principal and balance; optionally of one status or policy.",
        [new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("policy", "Policy number", ReportParameterKind.Text, false)],
        [
            new("loanNumber", "Loan number", ReportColumnKind.Code), new("policyNumber", "Policy number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code),
            new("status", "Status", ReportColumnKind.Code), new("issuedOn", "Issued", ReportColumnKind.Date), new("currency", "Currency", ReportColumnKind.Code),
            new("principal", "Principal", ReportColumnKind.Money, "currency"), new("balance", "Balance", ReportColumnKind.Money, "currency"),
            new("branch", "Branch", ReportColumnKind.Code),
        ],
        [new("loanNumber", ReportTotalKind.Count), new("principal", ReportTotalKind.Sum), new("balance", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "p.product_code", "p.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT l.loan_number, p.policy_number, p.product_code, l.status, l.issued_at, p.currency, l.principal, l.balance, p.org_node_code
            FROM life.policy_loan l
            JOIN life.policy p ON p.tenant_id = l.tenant_id AND p.id = l.policy_id
            WHERE l.tenant_id = @t AND {scope}
              AND (@status::text IS NULL OR l.status = @status) AND (@policy::text IS NULL OR p.policy_number = @policy)
            ORDER BY p.policy_number, l.loan_number LIMIT @max
            """, command =>
        {
            LifeReportParameters.Scope(command, scopeCommand);
            LifeReportParameters.Text(command, "status", query, "status");
            LifeReportParameters.Text(command, "policy", query, "policy");
        }, cancellationToken);
    }
}

/// <summary>
/// Report 4 (Ade, 28 November 2026): the group schemes register, from life.group_scheme: each scheme with its product, type, status, start and renewal
/// dates, its members today and their cover. TODO(spec): "by employer": the employer is a party, whose name Party holds and a Life report can't read, so
/// it isn't shown (OQ-208). Scope over the scheme's product and branch (F103).
/// </summary>
internal sealed class LifeGroupSchemesReport([FromKeyedServices(LifeDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Statuses = ["SET_UP", "ACTIVE", "TERMINATED"];

    public ReportDescriptor Descriptor { get; } = new("LIFE_GROUP_SCHEMES", "Group schemes register", "Life",
        "Group schemes with their product, type, status, start and renewal dates, members today and their cover; optionally of one status or product.",
        [new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("product", "Product", ReportParameterKind.Text, false)],
        [
            new("schemeNumber", "Scheme number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code), new("schemeType", "Scheme type", ReportColumnKind.Code),
            new("status", "Status", ReportColumnKind.Code), new("startDate", "Start", ReportColumnKind.Date), new("renewalDate", "Renewal", ReportColumnKind.Date),
            new("members", "Members", ReportColumnKind.Integer), new("currency", "Currency", ReportColumnKind.Code),
            new("cover", "Cover", ReportColumnKind.Money, "currency"), new("branch", "Branch", ReportColumnKind.Code),
        ],
        [new("schemeNumber", ReportTotalKind.Count), new("members", ReportTotalKind.Sum), new("cover", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "g.product_code", "g.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT g.scheme_number, g.product_code, g.scheme_type, g.status, g.start_date, g.renewal_date,
                   (SELECT count(*) FROM life.group_member m WHERE m.tenant_id = g.tenant_id AND m.scheme_id = g.id AND m.joined_on <= @day AND (m.left_on IS NULL OR m.left_on > @day))::int,
                   g.currency,
                   (SELECT coalesce(sum(m.cover_amount), 0) FROM life.group_member m WHERE m.tenant_id = g.tenant_id AND m.scheme_id = g.id AND m.joined_on <= @day AND (m.left_on IS NULL OR m.left_on > @day)),
                   g.org_node_code
            FROM life.group_scheme g
            WHERE g.tenant_id = @t AND {scope}
              AND (@status::text IS NULL OR g.status = @status) AND (@product::text IS NULL OR g.product_code = @product)
            ORDER BY g.scheme_number LIMIT @max
            """, command =>
        {
            LifeReportParameters.Scope(command, scopeCommand);
            LifeReportParameters.Text(command, "status", query, "status");
            LifeReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Date) { Value = query.BusinessDate });
        }, cancellationToken);
    }
}

/// <summary>
/// Report 12 (Ade, 28 November 2026): Life claims by type, from life.claim and its policy: each claim with its type, status, the date notified (the
/// tenant's time zone), the decision's outcome and the claimed, approved and paid amounts; optionally of one type, status or product. No cause, party or
/// medical detail. Scope over the claim's product and branch (F103).
/// </summary>
internal sealed class LifeClaimsByTypeReport([FromKeyedServices(LifeDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution, TenantTimeZones zones)
    : IReport
{
    public static readonly string[] Statuses = ["NOTIFIED", "REGISTERED", "IN_ASSESSMENT", "APPROVED", "DECLINED", "SETTLED", "CLOSED"];

    public ReportDescriptor Descriptor { get; } = new("LIFE_CLAIMS", "Life claims by type", "Life",
        "Life claims by type and status, with the decision and the claimed, approved and paid amounts; optionally of one type, status or product.",
        [
            new("claimType", "Claim type", ReportParameterKind.Text, false), new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses),
            new("product", "Product", ReportParameterKind.Text, false),
        ],
        [
            new("claimNumber", "Claim number", ReportColumnKind.Code), new("policyNumber", "Policy number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code),
            new("claimType", "Claim type", ReportColumnKind.Code), new("status", "Status", ReportColumnKind.Code), new("notifiedOn", "Notified", ReportColumnKind.Date),
            new("decision", "Decision", ReportColumnKind.Code), new("currency", "Currency", ReportColumnKind.Code),
            new("claimed", "Claimed", ReportColumnKind.Money, "currency"), new("approved", "Approved", ReportColumnKind.Money, "currency"),
            new("paid", "Paid", ReportColumnKind.Money, "currency"), new("branch", "Branch", ReportColumnKind.Code),
        ],
        [new("claimNumber", ReportTotalKind.Count), new("claimed", ReportTotalKind.Sum), new("approved", ReportTotalKind.Sum), new("paid", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "c.product_code", "c.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT c.claim_number, p.policy_number, c.product_code, c.claim_type, c.status, (c.notified_at AT TIME ZONE @zone)::date, c.decision_outcome,
                   coalesce(c.currency, p.currency), c.claimed_amount, c.approved_amount, c.paid_amount, c.org_node_code
            FROM life.claim c
            JOIN life.policy p ON p.tenant_id = c.tenant_id AND p.id = c.policy_id
            WHERE c.tenant_id = @t AND {scope}
              AND (@claimType::text IS NULL OR c.claim_type = @claimType) AND (@status::text IS NULL OR c.status = @status)
              AND (@product::text IS NULL OR c.product_code = @product)
            ORDER BY c.claim_type, c.claim_number LIMIT @max
            """, command =>
        {
            LifeReportParameters.Scope(command, scopeCommand);
            LifeReportParameters.Text(command, "claimType", query, "claimType");
            LifeReportParameters.Text(command, "status", query, "status");
            LifeReportParameters.Text(command, "product", query, "product");
            command.Parameters.Add(new NpgsqlParameter("zone", NpgsqlDbType.Text) { Value = zones.For(query.TenantId).Id });
        }, cancellationToken);
    }
}

