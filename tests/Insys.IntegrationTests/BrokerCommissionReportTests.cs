/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : INSYS
 * COMPONENT     : IntegrationTests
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
using System.Net;
using Insys.Compliance.Contracts;

namespace Insys.IntegrationTests;

/// <summary>
/// Report 28, commission by broker (Ade, 28 November 2026), through the reports framework: per intermediary and currency, the entitlements
/// due in the period, earned, still to pay, paid, clawed back and recoveries still owed; commission is outside branch scope (OQ-174).
/// </summary>
public sealed class BrokerCommissionReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        await fixture.Shared("broker-commission-report-role", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "commission-report-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                VALUES (@t, 'BROKER_COMMISSION', 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'BROKER_COMMISSION', 'Commission by broker', ARRAY[@r], false);
                INSERT INTO commission.mst_intermediary_register (tenant_id, code, version, effective_from, record_status, created_by, intermediary_code, type, legal_name,
                                                                  licence_numbers, status, hierarchy_node)
                VALUES (@t, 'RPT-BC-1', 1, DATE '2020-01-01', 'ACTIVE', 'seed', 'RPT-BC-1', 'BROKER', 'Report Broker One', '["FSP-1"]', 'ACTIVE', 'ROOT');
                WITH entitlements (key, code, amount, currency, status, due) AS (VALUES
                    (1, 'RPT-BC-1', 100.00, 'ZAR', 'PAYABLE', DATE '2026-03-01'), (2, 'RPT-BC-1', 50.00, 'ZAR', 'PAID', DATE '2026-04-01'),
                    (3, 'RPT-BC-1', 30.00, 'ZAR', 'CLAWED_BACK', DATE '2026-05-01'), (4, 'RPT-BC-1', 999.00, 'ZAR', 'PAID', DATE '2025-12-01'),
                    (5, 'RPT-BC-1', 20.00, 'USD', 'ACCRUED', DATE '2026-02-01'), (6, 'RPT-BC-2', 40.00, 'ZAR', 'ACCRUED', DATE '2026-06-01')),
                made AS (
                    INSERT INTO commission.commission_entitlement (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, intermediary_code, source_type,
                                                                   source_id, policy_ref, plan_code, plan_version, basis_amount, rate, amount, currency, status, product_code,
                                                                   source_domain, due_date)
                    SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', code, 'INVOICE', gen_random_uuid(), gen_random_uuid(), 'PLAN-10', 1, amount * 10, 10,
                           amount, currency, status, 'RPT-BC-P', 'GENERAL', due
                    FROM entitlements RETURNING id, intermediary_code, policy_ref, currency, amount, status),
                clawed AS (
                    INSERT INTO commission.clawback (tenant_id, id, created_at, created_by, entitlement_id, reason, amount)
                    SELECT @t, gen_random_uuid(), now(), 'seed', id, 'CANCELLATION', amount FROM made WHERE status = 'CLAWED_BACK' RETURNING entitlement_id)
                INSERT INTO commission.commission_recovery (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, entitlement_id, intermediary_code,
                                                            policy_ref, currency, reason, amount, recovered_amount, on_statement_amount)
                SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', m.id, m.intermediary_code, m.policy_ref, m.currency, 'CANCELLATION', m.amount, 10.00, 0
                FROM made m JOIN clawed c ON c.entitlement_id = m.id;
                """, ("t", Tenant), ("r", role));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<System.Text.Json.JsonElement> Result(object parameters)
    {
        var client = _factory.ClientFor(Tenant, "commission-report-reader");
        var run = await client.Send(HttpMethod.Post, "/api/v1/reports/BROKER_COMMISSION/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    private static List<string> Rows(System.Text.Json.JsonElement result) =>
        [.. result.GetProperty("rows").EnumerateArray().Where(r => r[0].GetString()!.StartsWith("RPT-BC-", StringComparison.Ordinal))
            .Select(r => string.Join('|', r.EnumerateArray().Select(v => v.ValueKind == System.Text.Json.JsonValueKind.Null ? "-" : v.ToString())))];

    [Fact]
    public async Task EachBrokerAndCurrency_ShowsEarned_ToPay_Paid_ClawedBack_AndRecoveriesOwed_ForThePeriod()
    {
        Rows(await Result(new { dueFrom = "2026-01-01", dueTo = "2026-12-31" })).ShouldBe([
            "RPT-BC-1|Report Broker One|USD|1|20.00|20.00|0|0|0",
            "RPT-BC-1|Report Broker One|ZAR|3|180.00|100.00|50.00|30.00|20.00",
            "RPT-BC-2|-|ZAR|1|40.00|40.00|0|0|0",
        ], "one row per intermediary and currency; an intermediary with no register row has no name");
    }

    [Fact]
    public async Task TheIntermediaryFilter_AndThePeriod_NarrowTheRows_AndTotalsArePerCurrency()
    {
        var result = await Result(new { dueFrom = "2025-01-01", dueTo = "2026-12-31", intermediary = "RPT-BC-1" });
        Rows(result).Count.ShouldBe(2);
        result.GetProperty("rows").EnumerateArray().Select(r => r[0].GetString()).Distinct().ShouldBe(["RPT-BC-1"]);
        result.GetProperty("totals").EnumerateArray().Where(t => t.GetProperty("column").GetString() == "earned")
            .ToDictionary(t => t.GetProperty("currency").GetString()!, t => t.GetProperty("value").GetDecimal())
            .ShouldBe(new Dictionary<string, decimal> { ["USD"] = 20.00m, ["ZAR"] = 1179.00m }, "the 2025 entitlement is in this period");
    }
}
