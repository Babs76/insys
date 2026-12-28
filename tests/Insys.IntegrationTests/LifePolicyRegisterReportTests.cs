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
/// Report 1, the Life policy register (Ade, 28 November 2026), through the reports framework: every policy with its product, status,
/// inception and term end, filtered by status, product or inception dates, within the caller's branch and product scope (F103).
/// </summary>
public sealed class LifePolicyRegisterReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("life-register-role", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "life-register-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                VALUES (@t, 'LIFE_POLICIES', 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'LIFE_POLICIES', 'Life policy register', ARRAY[@r], false);
                INSERT INTO life.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, product_code, product_version,
                                         rating_version, policyholder_party_id, status, inception_date, term_end_date, currency, premium_frequency, billing_account_ref)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-LP-1', 'RPT-LIFE-A', 1, 1, gen_random_uuid(), 'IN_FORCE', DATE '2026-02-01', DATE '2046-02-01', 'ZAR', 'MONTHLY', gen_random_uuid()),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-LP-2', 'RPT-LIFE-A', 1, 1, gen_random_uuid(), 'LAPSED', DATE '2026-05-01', NULL, 'ZAR', 'MONTHLY', gen_random_uuid()),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-LP-3', 'RPT-LIFE-B', 2, 1, gen_random_uuid(), 'IN_FORCE', DATE '2026-08-01', DATE '2036-08-01', 'USD', 'ANNUAL', gen_random_uuid());
                """, ("t", Tenant), ("r", role));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<List<string>> PolicyNumbers(HttpClient client, object parameters)
    {
        var run = await client.Send(HttpMethod.Post, "/api/v1/reports/LIFE_POLICIES/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        var id = (await run.Json()).GetProperty("id").GetGuid();
        var result = await (await client.GetAsync($"/api/v1/reports/runs/{id}?limit=500")).Json();
        return [.. result.GetProperty("rows").EnumerateArray().Select(r => r[0].GetString()!).Where(n => n.StartsWith("RPT-LP-", StringComparison.Ordinal))];
    }

    [Fact]
    public async Task TheRegister_ListsEachPolicyWithItsStatusAndDates_FilteredByStatusProductOrInception()
    {
        var reader = _factory.ClientFor(Tenant, "life-register-reader");
        (await PolicyNumbers(reader, new { })).ShouldBe(["RPT-LP-1", "RPT-LP-2", "RPT-LP-3"]);
        (await PolicyNumbers(reader, new { status = "IN_FORCE" })).ShouldBe(["RPT-LP-1", "RPT-LP-3"]);
        (await PolicyNumbers(reader, new { product = "RPT-LIFE-B" })).ShouldBe(["RPT-LP-3"]);
        (await PolicyNumbers(reader, new { inceptionFrom = "2026-03-01", inceptionTo = "2026-06-30" })).ShouldBe(["RPT-LP-2"]);
        (await (await reader.Send(HttpMethod.Post, "/api/v1/reports/LIFE_POLICIES/runs", new { parameters = new { status = "ACTIVE" } }, idempotent: true)).Code())
            .ShouldBe("REPORT_PARAMETER_INVALID");

        var run = await reader.Send(HttpMethod.Post, "/api/v1/reports/LIFE_POLICIES/runs", new { parameters = new { product = "RPT-LIFE-A" } }, idempotent: true);
        var result = await (await reader.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}")).Json();
        var first = result.GetProperty("rows")[0];
        (first[3].GetString(), first[4].GetString(), first[5].GetString(), first[7].GetString()).ShouldBe(("IN_FORCE", "2026-02-01", "2046-02-01", "ZAR"));
        result.GetProperty("rows")[1][5].ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null, "a policy with no term end shows none");
        result.GetProperty("totals").EnumerateArray().Single().GetProperty("value").GetDecimal().ShouldBe(2m);
    }

    [Fact]
    public async Task AReaderScopedToAProduct_SeesOnlyItsPolicies_F103()
    {
        var scoped = await fixture.Database.UserWithPermissions(Tenant, "life-register-scoped");
        await fixture.Database.AssignRole(Tenant, scoped, _role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['RPT-LIFE-B'] WHERE tenant_id = @t AND user_id = @u", ("t", Tenant), ("u", scoped));
        (await PolicyNumbers(_factory.ClientFor(Tenant, "life-register-scoped"), new { })).ShouldBe(["RPT-LP-3"]);
    }
}
