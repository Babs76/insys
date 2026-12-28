/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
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
/// Report 21, arrears ageing over the whole book (Ade, 28 November 2026), through the reports framework: each account in arrears with its age
/// band, days and amount overdue (totalled per currency), open cases unless asked; an account is in scope when one of its schedules is (F103).
/// </summary>
public sealed class ArrearsAgeingReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("arrears-report-role", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "arrears-report-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                VALUES (@t, 'ARREARS_AGEING', 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'ARREARS_AGEING', 'Arrears ageing', ARRAY[@r], false);
                WITH accounts (number, product, band, days, amount, currency, status) AS (VALUES
                    ('RPT-AR-1', 'RPT-AR-A', 'D30', 25, 150.00, 'ZAR', 'OPEN'), ('RPT-AR-2', 'RPT-AR-A', 'D60', 45, 300.50, 'ZAR', 'OPEN'),
                    ('RPT-AR-3', 'RPT-AR-B', 'D30', 10, 20.00, 'USD', 'OPEN'), ('RPT-AR-4', 'RPT-AR-B', 'D30', 5, 99.00, 'ZAR', 'CLEARED')),
                made AS (
                    INSERT INTO billing.billing_account (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, account_number, payer_party_id, currency, collection_method, status)
                    SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', number, gen_random_uuid(), currency, 'DEBIT_ORDER', 'IN_ARREARS' FROM accounts
                    RETURNING id, account_number),
                schedules AS (
                    INSERT INTO billing.premium_schedule (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, billing_account_id, source_domain, policy_ref,
                                                          frequency, start_date, instalment_amount, currency, product_code, product_version_ref)
                    SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', m.id, 'GENERAL', gen_random_uuid(), 'MONTHLY', DATE '2026-01-01', 10.00, a.currency, a.product, a.product || '@1'
                    FROM made m JOIN accounts a ON a.number = m.account_number RETURNING id)
                INSERT INTO billing.arrears_case (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, billing_account_id, bucket_code, days_overdue,
                                                  amount_overdue, currency, next_action, status)
                SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', m.id, a.band, a.days, a.amount, a.currency, 'REMINDER', a.status
                FROM made m JOIN accounts a ON a.number = m.account_number;
                """, ("t", Tenant), ("r", role));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<System.Text.Json.JsonElement> Result(HttpClient client, object parameters)
    {
        var run = await client.Send(HttpMethod.Post, "/api/v1/reports/ARREARS_AGEING/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    private static List<string> Accounts(System.Text.Json.JsonElement result) =>
        [.. result.GetProperty("rows").EnumerateArray().Select(r => r[0].GetString()!).Where(n => n.StartsWith("RPT-AR-", StringComparison.Ordinal))];

    [Fact]
    public async Task OpenArrears_AreListedOldestFirst_ByAgeBand_WithTheAmountsPerCurrency()
    {
        var reader = _factory.ClientFor(Tenant, "arrears-report-reader");
        var open = await Result(reader, new { });
        Accounts(open).ShouldBe(["RPT-AR-2", "RPT-AR-1", "RPT-AR-3"], "open cases by default, the most days overdue first");
        open.GetProperty("rows")[0][2].GetInt64().ShouldBe(45);
        open.GetProperty("totals").EnumerateArray().Where(t => t.GetProperty("column").GetString() == "amountOverdue")
            .ToDictionary(t => t.GetProperty("currency").GetString()!, t => t.GetProperty("value").GetDecimal())
            .ShouldBe(new Dictionary<string, decimal> { ["USD"] = 20.00m, ["ZAR"] = 450.50m });
        Accounts(await Result(reader, new { ageBand = "D30" })).ShouldBe(["RPT-AR-1", "RPT-AR-3"]);
        Accounts(await Result(reader, new { status = "CLEARED" })).ShouldBe(["RPT-AR-4"]);
    }

    [Fact]
    public async Task AnAccountIsInScopeWhenOneOfItsSchedulesIs_F103()
    {
        var scoped = await fixture.Database.UserWithPermissions(Tenant, "arrears-report-scoped");
        await fixture.Database.AssignRole(Tenant, scoped, _role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['RPT-AR-B'] WHERE tenant_id = @t AND user_id = @u", ("t", Tenant), ("u", scoped));
        Accounts(await Result(_factory.ClientFor(Tenant, "arrears-report-scoped"), new { })).ShouldBe(["RPT-AR-3"]);
    }
}
