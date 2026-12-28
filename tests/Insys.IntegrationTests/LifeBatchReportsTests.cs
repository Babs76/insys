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
/// The Life batch (Ade, 28 November 2026), through the reports framework: report 2 the new business pipeline (proposals with their underwriting
/// case), 3 policy loans, 4 the group schemes register (members today and their cover) and 12 Life claims by type (no cause or party).
/// </summary>
public sealed class LifeBatchReportsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        await fixture.Shared("life-batch-reports", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "life-batch-reader"), role);
            var underwriter = Guid.NewGuid();
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                SELECT @t, c, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', c, c, ARRAY[@r], false FROM unnest(ARRAY['LIFE_NEW_BUSINESS', 'LIFE_POLICY_LOANS', 'LIFE_GROUP_SCHEMES', 'LIFE_CLAIMS']) c;
                INSERT INTO life.proposal (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, proposal_number, product_code, product_version,
                                           applicant_party_id, channel_code, status, currency, frequency, quoted_premium, rating_request_id, submitted_at)
                VALUES (@t, 'aaaa0000-0000-7000-8000-00000000b001', 1, now(), 'seed', now(), 'seed', 'RPT-LB-P1', 'RPT-LB-A', 1, gen_random_uuid(), 'BRANCH', 'IN_UNDERWRITING', 'ZAR', 'MONTHLY',
                        250.00, gen_random_uuid(), TIMESTAMPTZ '2026-03-10 09:00Z'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-LB-P2', 'RPT-LB-A', 1, gen_random_uuid(), 'BRANCH', 'DRAFT', 'ZAR', 'MONTHLY', NULL, NULL, NULL);
                INSERT INTO life.underwriting_case (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, proposal_id, status, assigned_to)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'aaaa0000-0000-7000-8000-00000000b001', 'REFERRED', @u);
                INSERT INTO life.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, product_code, product_version,
                                         rating_version, policyholder_party_id, status, inception_date, term_end_date, currency, premium_frequency, billing_account_ref)
                VALUES (@t, 'aaaa0000-0000-7000-8000-00000000b002', 1, now(), 'seed', now(), 'seed', 'RPT-LB-POL', 'RPT-LB-A', 1, 1, gen_random_uuid(), 'IN_FORCE', DATE '2026-02-01', NULL, 'ZAR', 'MONTHLY', gen_random_uuid());
                INSERT INTO life.policy_loan (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, loan_number, policy_id, principal, rate_code, balance, status, issued_at)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-LB-L1', 'aaaa0000-0000-7000-8000-00000000b002', 10000.00, 'PRIME', 7500.00, 'ACTIVE', DATE '2026-04-01');
                INSERT INTO life.group_scheme (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, scheme_number, employer_party_id, product_code, product_version, status,
                                               renewal_date, start_date, scheme_type, currency)
                VALUES (@t, 'aaaa0000-0000-7000-8000-00000000b003', 1, now(), 'seed', now(), 'seed', 'RPT-LB-S1', gen_random_uuid(), 'RPT-LB-G', 1, 'ACTIVE', DATE '2027-01-01', DATE '2026-01-01', 'GROUP_LIFE', 'ZAR');
                INSERT INTO life.group_member (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, scheme_id, party_id, category_code, cover_amount, joined_on, left_on)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'aaaa0000-0000-7000-8000-00000000b003', gen_random_uuid(), 'STAFF', 300000.00, DATE '2026-01-01', NULL),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'aaaa0000-0000-7000-8000-00000000b003', gen_random_uuid(), 'STAFF', 200000.00, DATE '2026-01-01', DATE '2026-02-01');
                INSERT INTO life.claim (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, policy_id, claim_type, event_date, cause_code, claimant_party_id,
                                        status, currency, notified_at, claimed_amount, product_code)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-LB-C1', 'aaaa0000-0000-7000-8000-00000000b002', 'DEATH', DATE '2026-06-01', 'SECRET', gen_random_uuid(),
                        'IN_ASSESSMENT', 'ZAR', TIMESTAMPTZ '2026-06-03 10:00Z', 50000.00, 'RPT-LB-A');
                """, ("t", Tenant), ("r", role), ("u", underwriter));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<JsonElement> Run(string code, object parameters)
    {
        var client = _factory.ClientFor(Tenant, "life-batch-reader");
        var run = await client.Send(HttpMethod.Post, $"/api/v1/reports/{code}/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    private static List<JsonElement> Rows(JsonElement result, string prefix) =>
        [.. result.GetProperty("rows").EnumerateArray().Where(r => r[0].GetString()!.StartsWith(prefix, StringComparison.Ordinal))];

    [Fact]
    public async Task TheNewBusinessPipeline_ShowsEachProposalWithItsUnderwritingCase_Report2()
    {
        var rows = Rows(await Run("LIFE_NEW_BUSINESS", new { product = "RPT-LB-A" }), "RPT-LB-P");
        rows.Select(r => r[0].GetString()).ShouldBe(["RPT-LB-P1", "RPT-LB-P2"]);
        var first = rows[0];
        (first[2].GetString(), first[5].GetString(), first[6].GetString(), first[7].GetDecimal(), first[8].GetString()).ShouldBe(("IN_UNDERWRITING", "2026-03-10", "ZAR", 250.00m, "REFERRED"));
        first[9].GetString().ShouldNotBeNullOrEmpty("the case's underwriter, by user id");
        rows[1][8].ValueKind.ShouldBe(JsonValueKind.Null, "a draft has no underwriting case");
        Rows(await Run("LIFE_NEW_BUSINESS", new { caseStatus = "REFERRED" }), "RPT-LB-P").Select(r => r[0].GetString()).ShouldBe(["RPT-LB-P1"]);
    }

    [Fact]
    public async Task PolicyLoans_ShowEachLoanWithItsPolicyPrincipalAndBalance_Report3()
    {
        var row = Rows(await Run("LIFE_POLICY_LOANS", new { policy = "RPT-LB-POL" }), "RPT-LB-L").Single();
        (row[1].GetString(), row[3].GetString(), row[4].GetString(), row[5].GetString(), row[6].GetDecimal(), row[7].GetDecimal())
            .ShouldBe(("RPT-LB-POL", "ACTIVE", "2026-04-01", "ZAR", 10000.00m, 7500.00m));
        Rows(await Run("LIFE_POLICY_LOANS", new { status = "REPAID" }), "RPT-LB-L").ShouldBeEmpty();
    }

    [Fact]
    public async Task TheGroupSchemesRegister_CountsTodaysMembersAndTheirCover_Report4()
    {
        var row = Rows(await Run("LIFE_GROUP_SCHEMES", new { product = "RPT-LB-G" }), "RPT-LB-S").Single();
        (row[2].GetString(), row[3].GetString(), row[4].GetString(), row[5].GetString(), row[6].GetInt32(), row[8].GetDecimal())
            .ShouldBe(("GROUP_LIFE", "ACTIVE", "2026-01-01", "2027-01-01", 1, 300000.00m), "the member who left isn't counted");
    }

    [Fact]
    public async Task LifeClaimsByType_ShowTypeStatusAndAmounts_ButNoCause_Report12()
    {
        var result = await Run("LIFE_CLAIMS", new { claimType = "DEATH", product = "RPT-LB-A" });
        var row = Rows(result, "RPT-LB-C").Single();
        (row[1].GetString(), row[3].GetString(), row[4].GetString(), row[5].GetString(), row[8].GetDecimal()).ShouldBe(("RPT-LB-POL", "DEATH", "IN_ASSESSMENT", "2026-06-03", 50000.00m));
        row[9].ValueKind.ShouldBe(JsonValueKind.Null, "not yet approved");
        result.GetRawText().ShouldNotContain("SECRET", Case.Sensitive, "the cause is never shown");
    }
}
