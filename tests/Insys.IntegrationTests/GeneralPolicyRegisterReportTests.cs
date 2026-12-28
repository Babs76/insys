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
/// Report 5, the General policy register (Ade, 28 November 2026), through the reports framework: every policy with its product, status,
/// period and annual premium (totalled per currency), filtered by status, product or period start, within the caller's branch and product scope (F103).
/// </summary>
public sealed class GeneralPolicyRegisterReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("general-register-role", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "general-register-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                VALUES (@t, 'GENERAL_POLICIES', 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'GENERAL_POLICIES', 'General policy register', ARRAY[@r], false);
                INSERT INTO general.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, product_code, product_version,
                                            rating_version, policyholder_party_id, status, period_start, period_end, currency, annual_premium, billing_account_ref, cover_starts_on)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-GP-1', 'RPT-GEN-A', 1, 1, gen_random_uuid(), 'IN_FORCE', DATE '2026-02-01', DATE '2027-01-31', 'ZAR', 1200.00, gen_random_uuid(), 'ISSUE'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-GP-2', 'RPT-GEN-A', 1, 1, gen_random_uuid(), 'CANCELLED', DATE '2026-05-01', DATE '2027-04-30', 'ZAR', 800.50, gen_random_uuid(), 'ISSUE'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-GP-3', 'RPT-GEN-B', 2, 1, gen_random_uuid(), 'IN_FORCE', DATE '2026-08-01', DATE '2027-07-31', 'USD', 300.00, gen_random_uuid(), 'ISSUE');
                """, ("t", Tenant), ("r", role));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<List<string>> PolicyNumbers(HttpClient client, object parameters)
    {
        var run = await client.Send(HttpMethod.Post, "/api/v1/reports/GENERAL_POLICIES/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        var id = (await run.Json()).GetProperty("id").GetGuid();
        var result = await (await client.GetAsync($"/api/v1/reports/runs/{id}?limit=500")).Json();
        return [.. result.GetProperty("rows").EnumerateArray().Select(r => r[0].GetString()!).Where(n => n.StartsWith("RPT-GP-", StringComparison.Ordinal))];
    }

    [Fact]
    public async Task TheRegister_ListsEachPolicyWithItsPeriodAndPremium_FilteredByStatusProductOrPeriodStart()
    {
        var reader = _factory.ClientFor(Tenant, "general-register-reader");
        (await PolicyNumbers(reader, new { })).ShouldBe(["RPT-GP-1", "RPT-GP-2", "RPT-GP-3"]);
        (await PolicyNumbers(reader, new { status = "IN_FORCE" })).ShouldBe(["RPT-GP-1", "RPT-GP-3"]);
        (await PolicyNumbers(reader, new { product = "RPT-GEN-B" })).ShouldBe(["RPT-GP-3"]);
        (await PolicyNumbers(reader, new { periodStartFrom = "2026-03-01", periodStartTo = "2026-06-30" })).ShouldBe(["RPT-GP-2"]);
        (await (await reader.Send(HttpMethod.Post, "/api/v1/reports/GENERAL_POLICIES/runs", new { parameters = new { status = "ACTIVE" } }, idempotent: true)).Code())
            .ShouldBe("REPORT_PARAMETER_INVALID");

        var run = await reader.Send(HttpMethod.Post, "/api/v1/reports/GENERAL_POLICIES/runs", new { parameters = new { product = "RPT-GEN-A" } }, idempotent: true);
        var result = await (await reader.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}")).Json();
        var first = result.GetProperty("rows")[0];
        (first[3].GetString(), first[4].GetString(), first[5].GetString(), first[6].GetDecimal(), first[7].GetString()).ShouldBe(("IN_FORCE", "2026-02-01", "2027-01-31", 1200.00m, "ZAR"));
        var totals = result.GetProperty("totals").EnumerateArray().ToList();
        totals.Single(t => t.GetProperty("column").GetString() == "policyNumber").GetProperty("value").GetDecimal().ShouldBe(2m);
        totals.Single(t => t.GetProperty("column").GetString() == "annualPremium").GetProperty("value").GetDecimal().ShouldBe(2000.50m);
    }

    [Fact]
    public async Task AReaderScopedToAProduct_SeesOnlyItsPolicies_F103()
    {
        var scoped = await fixture.Database.UserWithPermissions(Tenant, "general-register-scoped");
        await fixture.Database.AssignRole(Tenant, scoped, _role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['RPT-GEN-B'] WHERE tenant_id = @t AND user_id = @u", ("t", Tenant), ("u", scoped));
        (await PolicyNumbers(_factory.ClientFor(Tenant, "general-register-scoped"), new { })).ShouldBe(["RPT-GP-3"]);
    }
}
