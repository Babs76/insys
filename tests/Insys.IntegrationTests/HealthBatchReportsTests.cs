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
/// The Health batch (Ade, 28 November 2026), through the reports framework: counts and amounts only, no member, patient or diagnosis (HLT-008).
/// Report 9 memberships by scheme, plan and status; 14 claimed against paid by provider and month; 15 pre-authorisations by status; 16 care management
/// counts; 30 provider payments, for an unrestricted caller only.
/// </summary>
public sealed class HealthBatchReportsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        await fixture.Shared("health-batch-reports", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "health-batch-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                SELECT @t, c, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', c, c, ARRAY[@r], false
                FROM unnest(ARRAY['HEALTH_MEMBERSHIPS', 'HEALTH_CLAIMS_PAID', 'HEALTH_PREAUTHS', 'HEALTH_CARE_MGMT', 'HEALTH_PROVIDER_PAY']) c;
                INSERT INTO health.membership (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, member_number, principal_party_id, plan_code, option_code, plan_version,
                                               status, start_date, product_code, currency)
                VALUES (@t, 'cccc0000-0000-7000-8000-00000000d001', 1, now(), 'seed', now(), 'seed', 'RPT-HB-M1', gen_random_uuid(), 'RPT-HB-PLAN', 'CORE', 1, 'ACTIVE', DATE '2026-01-01', 'RPT-HB-P', 'ZAR'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-HB-M2', gen_random_uuid(), 'RPT-HB-PLAN', 'CORE', 1, 'ACTIVE', DATE '2026-01-01', 'RPT-HB-P', 'ZAR');
                INSERT INTO health.medical_claim (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, source, provider_id, membership_id, patient_party_id,
                                                  service_date, submitted_at, format_code, total_claimed, total_paid, status, currency)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-HB-C1', 'PROVIDER', 'RPT-HB-PRV', 'cccc0000-0000-7000-8000-00000000d001', gen_random_uuid(),
                        DATE '2026-04-10', now(), 'EDI', 1000.00, 800.00, 'PAID', 'ZAR'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-HB-C2', 'PROVIDER', 'RPT-HB-PRV', 'cccc0000-0000-7000-8000-00000000d001', gen_random_uuid(),
                        DATE '2026-04-20', now(), 'EDI', 500.00, NULL, 'PENDED', 'ZAR');
                INSERT INTO health.preauthorisation (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, auth_number, membership_id, patient_party_id, provider_id,
                                                     diagnosis_codes, requested_amount, authorised_amount, status)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-HB-A1', 'cccc0000-0000-7000-8000-00000000d001', gen_random_uuid(), 'RPT-HB-PRV', ARRAY['SECRET-DX'],
                        2000.00, 1500.00, 'APPROVED');
                INSERT INTO health.utilisation_case (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, membership_id, rule_code, status, opened_at)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'cccc0000-0000-7000-8000-00000000d001', 'RPT-HB-RULE', 'OPEN', now());
                INSERT INTO health.provider_payment_run (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, run_code, cut_off, claim_count, total_amount, status, currency)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-HB-RUN', TIMESTAMPTZ '2026-04-30 12:00Z', 1, 800.00, 'RELEASED', 'ZAR');
                """, ("t", Tenant), ("r", role));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<JsonElement> Run(string code, object parameters)
    {
        var client = _factory.ClientFor(Tenant, "health-batch-reader");
        var run = await client.Send(HttpMethod.Post, $"/api/v1/reports/{code}/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    [Fact]
    public async Task TheHealthReports_GiveCountsAndAmounts_NeverAMemberOrDiagnosis_Reports9To16()
    {
        var memberships = await Run("HEALTH_MEMBERSHIPS", new { product = "RPT-HB-P" });
        var row = memberships.GetProperty("rows").EnumerateArray().Single();
        (row[2].GetString(), row[3].GetString(), row[4].GetInt32()).ShouldBe(("RPT-HB-PLAN", "ACTIVE", 2));

        var claims = await Run("HEALTH_CLAIMS_PAID", new { provider = "RPT-HB-PRV", servedFrom = "2026-01-01", servedTo = "2026-12-31" });
        var month = claims.GetProperty("rows").EnumerateArray().Single();
        (month[1].GetString(), month[3].GetInt32(), month[4].GetDecimal(), month[5].GetDecimal()).ShouldBe(("2026-04", 2, 1500.00m, 800.00m), "claimed against paid");

        var preauths = await Run("HEALTH_PREAUTHS", new { product = "RPT-HB-P" });
        var p = preauths.GetProperty("rows").EnumerateArray().Single();
        (p[0].GetString(), p[3].GetInt32(), p[4].GetDecimal(), p[5].GetDecimal()).ShouldBe(("APPROVED", 1, 2000.00m, 1500.00m));

        var care = await Run("HEALTH_CARE_MGMT", new { product = "RPT-HB-P" });
        var c = care.GetProperty("rows").EnumerateArray().Single();
        (c[0].GetString(), c[1].GetString(), c[3].GetInt32()).ShouldBe(("UTILISATION_CASE", "OPEN", 1));

        foreach (var result in new[] { memberships, claims, preauths, care })
        {
            result.GetRawText().ShouldNotContain("RPT-HB-M1", Case.Sensitive, "no member");
            result.GetRawText().ShouldNotContain("SECRET-DX", Case.Sensitive, "no diagnosis");
        }
    }

    [Fact]
    public async Task ProviderPayments_ListRunsWithTheirAmounts_Report30()
    {
        var row = (await Run("HEALTH_PROVIDER_PAY", new { kind = "PAYMENT_RUN" })).GetProperty("rows").EnumerateArray().Single(r => r[1].GetString() == "RPT-HB-RUN");
        (row[3].GetString(), row[4].GetString(), row[5].GetString(), row[6].GetDecimal()).ShouldBe(("RELEASED", "2026-04-30", "ZAR", 800.00m));
    }
}
