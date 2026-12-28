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
using System.Text.Json;
using Insys.Compliance.Contracts;

namespace Insys.IntegrationTests;

/// <summary>
/// Report 17, fraud cases by line and status (Ade, 28 November 2026), through the reports framework: each case with its claim, status, outcome and
/// dates, and a count of the indicators, never their codes; a case on a policy with no claim has no product or branch, so only an unrestricted caller
/// sees it (F103).
/// </summary>
public sealed class FraudCasesReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("fraud-cases-report", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "fraud-report-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                VALUES (@t, 'FRAUD_CASES', 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'FRAUD_CASES', 'Fraud cases', ARRAY[@r], false);
                INSERT INTO claims.claim_register (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, domain, domain_claim_id, policy_ref, registered_at,
                                                   product_code, org_node_code)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-FC-CL1', 'GENERAL', gen_random_uuid(), gen_random_uuid(), now(), 'RPT-FC-G', 'RPT-FC-N');
                INSERT INTO claims.fraud_case (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, case_number, domain, claim_number, policy_ref, indicator_codes,
                                               status, opened_by)
                VALUES (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2026-05-01 10:00Z', 'seed', now(), 'seed', 'RPT-FC-1', 'GENERAL', 'RPT-FC-CL1', NULL, ARRAY['SECRET-IND-A', 'SECRET-IND-B'],
                        'INVESTIGATING', gen_random_uuid()),
                       (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2026-05-02 10:00Z', 'seed', now(), 'seed', 'RPT-FC-2', 'LIFE', NULL, gen_random_uuid(), ARRAY['SECRET-IND-C'],
                        'OPENED', gen_random_uuid());
                """, ("t", Tenant), ("r", role));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<JsonElement> Run(string user, object parameters)
    {
        var client = _factory.ClientFor(Tenant, user);
        var run = await client.Send(HttpMethod.Post, "/api/v1/reports/FRAUD_CASES/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    private static List<JsonElement> Rows(JsonElement result) =>
        [.. result.GetProperty("rows").EnumerateArray().Where(r => r[0].GetString()!.StartsWith("RPT-FC-", StringComparison.Ordinal))];

    [Fact]
    public async Task FraudCases_ShowLineStatusAndAnIndicatorCount_NeverTheIndicators_Report17()
    {
        var result = await Run("fraud-report-reader", new { });
        var rows = Rows(result);
        rows.Select(r => (r[0].GetString(), r[1].GetString(), r[3].GetString(), r[7].GetInt32())).ShouldBe([("RPT-FC-1", "GENERAL", "INVESTIGATING", 2), ("RPT-FC-2", "LIFE", "OPENED", 1)]);
        (rows[0][2].GetString(), rows[0][5].GetString(), rows[0][8].GetString()).ShouldBe(("RPT-FC-CL1", "2026-05-01", "RPT-FC-G"), "the claim's product, from the register");
        result.GetRawText().ShouldNotContain("SECRET-IND", Case.Sensitive, "the indicators are counted, never shown");
        Rows(await Run("fraud-report-reader", new { line = "LIFE" })).Select(r => r[0].GetString()).ShouldBe(["RPT-FC-2"]);
    }

    [Fact]
    public async Task AReaderScopedToAProduct_SeesOnlyItsClaimsCases_F103()
    {
        var scoped = await fixture.Database.UserWithPermissions(Tenant, "fraud-report-scoped");
        await fixture.Database.AssignRole(Tenant, scoped, _role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['RPT-FC-G'] WHERE tenant_id = @t AND user_id = @u", ("t", Tenant), ("u", scoped));
        Rows(await Run("fraud-report-scoped", new { })).Select(r => r[0].GetString()).ShouldBe(["RPT-FC-1"], "the case with no claim has no product");
    }
}
