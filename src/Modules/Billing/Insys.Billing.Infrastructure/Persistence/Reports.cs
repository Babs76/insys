/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : INSYS
 * COMPONENT     : Billing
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

namespace Insys.Billing.Infrastructure.Persistence;

/// <summary>
/// Report 21 (Ade, 28 November 2026): arrears ageing over the whole book, from billing.arrears_case: each account in arrears with its age band
/// (the case's bucket), days and amount overdue, the next action and the case's status; open cases unless asked. An account is in the caller's
/// branch and product scope (F103) when one of its premium schedules is, as Billing's account list decides; the amounts are per currency.
/// </summary>
internal sealed class ArrearsAgeingReport([FromKeyedServices(BillingDbContext.SchemaName)] NpgsqlDataSource dataSource, IExecutionContext execution) : IReport
{
    public ReportDescriptor Descriptor { get; } = new("ARREARS_AGEING", "Arrears ageing", "Billing",
        "Billing accounts in arrears across the whole book, by age band: days and amount overdue, the next action and the case's status; open cases unless asked.",
        [
            new("status", "Status", ReportParameterKind.Choice, true, "OPEN", ["OPEN", "CLEARED"]), new("ageBand", "Age band", ReportParameterKind.Text, false),
        ],
        [
            new("accountNumber", "Account", ReportColumnKind.Code), new("ageBand", "Age band", ReportColumnKind.Code),
            new("daysOverdue", "Days overdue", ReportColumnKind.Integer), new("amountOverdue", "Amount overdue", ReportColumnKind.Money, "currency"),
            new("currency", "Currency", ReportColumnKind.Code), new("nextAction", "Next action", ReportColumnKind.Code), new("status", "Status", ReportColumnKind.Code),
        ],
        [new("accountNumber", ReportTotalKind.Count), new("amountOverdue", ReportTotalKind.Sum)]);

    public Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken)
    {
        var scopeCommand = new NpgsqlCommand();
        var predicate = ScopeSql.Predicate(execution.CurrentScope, "s.product_code", "s.org_node_code", scopeCommand);
        var scope = predicate == "true" ? "true"
            : $"EXISTS (SELECT 1 FROM billing.premium_schedule s WHERE s.tenant_id = c.tenant_id AND s.billing_account_id = c.billing_account_id AND {predicate})";
        return ReportSql.Rows(dataSource, query, $"""
            SELECT a.account_number, c.bucket_code, c.days_overdue, c.amount_overdue, c.currency, c.next_action, c.status
            FROM billing.arrears_case c JOIN billing.billing_account a ON a.tenant_id = c.tenant_id AND a.id = c.billing_account_id
            WHERE c.tenant_id = @t AND c.status = @status AND (@band::text IS NULL OR c.bucket_code = @band) AND {scope}
            ORDER BY c.days_overdue DESC, a.account_number LIMIT @max
            """, command =>
        {
            foreach (NpgsqlParameter p in scopeCommand.Parameters)
            {
                command.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.NpgsqlDbType) { Value = p.Value });
            }

            command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = query.Parameters["status"] });
            command.Parameters.Add(new NpgsqlParameter("band", NpgsqlDbType.Text) { Value = (object?)query.Parameters.GetValueOrDefault("ageBand") ?? DBNull.Value });
        }, cancellationToken);
    }
}
