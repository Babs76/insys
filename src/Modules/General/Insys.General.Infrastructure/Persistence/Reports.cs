/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : INSYS
 * COMPONENT     : General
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

namespace Insys.General.Infrastructure.Persistence;

/// <summary>
/// Report 5 (Ade, 28 November 2026): the General policy register, from general.policy: each policy with its product, status, period and
/// annual premium, branch, channel and intermediary; optionally of one status or product, or starting in a period. F103 scope over the
/// policy's product and organisation node, as General's lists do. No party's name or identifier is shown.
/// </summary>
internal sealed class GeneralPolicyRegisterReport([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public static readonly string[] Statuses = ["ISSUED", "IN_FORCE", "CANCELLED", "EXPIRED", "RENEWED"];

    public ReportDescriptor Descriptor { get; } = new("GENERAL_POLICIES", "General policy register", "General",
        "General policies with their product, status, period of cover and annual premium, branch, channel and intermediary; optionally of one status or product, "
        + "or whose period starts from and to dates.",
        [
            new("status", "Status", ReportParameterKind.Choice, false, Values: Statuses), new("product", "Product", ReportParameterKind.Text, false),
            new("periodStartFrom", "Period starts from", ReportParameterKind.Date, false), new("periodStartTo", "Period starts to", ReportParameterKind.Date, false),
        ],
        [
            new("policyNumber", "Policy number", ReportColumnKind.Code), new("product", "Product", ReportColumnKind.Code),
            new("productVersion", "Product version", ReportColumnKind.Integer), new("status", "Status", ReportColumnKind.Code),
            new("periodStart", "Period start", ReportColumnKind.Date), new("periodEnd", "Period end", ReportColumnKind.Date),
            new("annualPremium", "Annual premium", ReportColumnKind.Money, "currency"), new("currency", "Currency", ReportColumnKind.Code),
            new("branch", "Branch", ReportColumnKind.Code), new("channel", "Channel", ReportColumnKind.Code), new("intermediary", "Intermediary", ReportColumnKind.Code),
        ],
        [new("policyNumber", ReportTotalKind.Count), new("annualPremium", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var scope = ScopeSql.Predicate(execution.CurrentScope, "p.product_code", "p.org_node_code", scopeCommand);
        return ReportSql.Rows(dataSource, query, $"""
            SELECT p.policy_number, p.product_code, p.product_version, p.status, p.period_start, p.period_end, p.annual_premium, p.currency, p.org_node_code,
                   p.channel_code, p.intermediary_code
            FROM general.policy p
            WHERE p.tenant_id = @t AND {scope}
              AND (@status::text IS NULL OR p.status = @status) AND (@product::text IS NULL OR p.product_code = @product)
              AND (@from::date IS NULL OR p.period_start >= @from) AND (@to::date IS NULL OR p.period_start <= @to)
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
                { Value = query.Parameters.GetValueOrDefault("periodStartFrom") is { } f ? DateOnly.Parse(f, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Date)
                { Value = query.Parameters.GetValueOrDefault("periodStartTo") is { } t ? DateOnly.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value });
        }, cancellationToken);
    }
}
