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
/// The General batch (Ade, 28 November 2026), through the reports framework: report 6 quote conversion (quote, proposal, policy), 8 risk accumulation
/// (the latest snapshot with its alert, for an unrestricted caller only), 13 outstanding loss assessments and 11's General part, open claims ageing.
/// </summary>
public sealed class GeneralBatchReportsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("general-batch-reports", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "general-batch-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                SELECT @t, c, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', c, c, ARRAY[@r], false
                FROM unnest(ARRAY['GENERAL_CONVERSION', 'GENERAL_ACCUMULATION', 'GENERAL_ASSESSMENTS', 'GENERAL_OPEN_CLAIMS']) c;
                INSERT INTO general.quote (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, quote_number, quote_version, product_code, product_version,
                                           proposer_party_id, status, valid_until, currency, premium, rating_request_id, rating_version)
                VALUES (@t, 'bbbb0000-0000-7000-8000-00000000c001', 1, now(), 'seed', now(), 'seed', 'RPT-GB-Q1', 1, 'RPT-GB-A', 1, gen_random_uuid(), 'ACCEPTED', current_date + 30, 'ZAR', 1200.00, gen_random_uuid(), 1),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-GB-Q2', 1, 'RPT-GB-A', 1, gen_random_uuid(), 'DRAFT', current_date + 30, 'ZAR', NULL, NULL, NULL);
                INSERT INTO general.proposal (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, quote_id, submitted_at, status)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'bbbb0000-0000-7000-8000-00000000c001', now(), 'CONVERTED');
                INSERT INTO general.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, product_code, product_version, rating_version,
                                            policyholder_party_id, status, period_start, period_end, currency, annual_premium, billing_account_ref, cover_starts_on, quote_id)
                VALUES (@t, 'bbbb0000-0000-7000-8000-00000000c002', 1, now(), 'seed', now(), 'seed', 'RPT-GB-POL', 'RPT-GB-A', 1, 1, gen_random_uuid(), 'IN_FORCE', current_date,
                        current_date + 364, 'ZAR', 1200.00, gen_random_uuid(), 'ISSUE', 'bbbb0000-0000-7000-8000-00000000c001');
                INSERT INTO general.exposure_snapshot (tenant_id, refreshed_at, as_at, zone, peril_code, sum_insured, currency)
                VALUES (@t, now(), DATE '2099-01-01', 'RPT-GB-Z1', 'FLOOD', 5000000.00, 'ZAR'), (@t, now(), DATE '2098-01-01', 'RPT-GB-Z1', 'FIRE', 1.00, 'ZAR');
                INSERT INTO general.aggregation_alert (tenant_id, id, zone, peril_code, currency, exposure, max_exposure, alert_at_pct, as_at, raised_at)
                VALUES (@t, gen_random_uuid(), 'RPT-GB-Z1', 'FLOOD', 'ZAR', 5000000.00, 6000000.00, 80, DATE '2099-01-01', TIMESTAMPTZ '2099-01-01 08:00Z');
                INSERT INTO general.claim (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, policy_id, loss_date, notified_at, cause_code, peril_code,
                                           status, product_code)
                VALUES (@t, 'bbbb0000-0000-7000-8000-00000000c003', 1, now(), 'seed', now(), 'seed', 'RPT-GB-C1', 'bbbb0000-0000-7000-8000-00000000c002', current_date - 45, now() - interval '45 days',
                        'STORM', 'FLOOD', 'UNDER_ASSESSMENT', 'RPT-GB-A'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-GB-C2', 'bbbb0000-0000-7000-8000-00000000c002', current_date - 5, now() - interval '5 days',
                        'STORM', 'FLOOD', 'REGISTERED', 'RPT-GB-A'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-GB-C3', 'bbbb0000-0000-7000-8000-00000000c002', current_date - 5, now() - interval '5 days',
                        'STORM', 'FLOOD', 'CLOSED', 'RPT-GB-A');
                INSERT INTO general.loss_assessment (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_id, assessor_party_id, status, currency)
                VALUES (@t, gen_random_uuid(), 1, now() - interval '10 days', 'seed', now(), 'seed', 'bbbb0000-0000-7000-8000-00000000c003', gen_random_uuid(), 'IN_PROGRESS', 'ZAR');
                """, ("t", Tenant), ("r", role));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<JsonElement> Run(string user, string code, object parameters)
    {
        var client = _factory.ClientFor(Tenant, user);
        var run = await client.Send(HttpMethod.Post, $"/api/v1/reports/{code}/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    private static List<JsonElement> Rows(JsonElement result, int column, string prefix) =>
        [.. result.GetProperty("rows").EnumerateArray().Where(r => r[column].GetString()?.StartsWith(prefix, StringComparison.Ordinal) == true)];

    [Fact]
    public async Task QuoteConversion_FollowsEachQuoteToItsProposalAndPolicy_Report6()
    {
        var result = await Run("general-batch-reader", "GENERAL_CONVERSION", new { product = "RPT-GB-A", createdFrom = "2000-01-01", createdTo = "2099-12-31" });
        var rows = Rows(result, 0, "RPT-GB-Q");
        rows.Select(r => r[0].GetString()).ShouldBe(["RPT-GB-Q1", "RPT-GB-Q2"]);
        (rows[0][3].GetString(), rows[0][6].GetDecimal(), rows[0][7].GetString(), rows[0][8].GetString()).ShouldBe(("ACCEPTED", 1200.00m, "CONVERTED", "RPT-GB-POL"));
        (rows[1][7].ValueKind, rows[1][8].ValueKind).ShouldBe((JsonValueKind.Null, JsonValueKind.Null), "a draft quote went no further");
        var totals = result.GetProperty("totals").EnumerateArray().Where(t => t.GetProperty("kind").GetString() == "COUNT").ToDictionary(t => t.GetProperty("column").GetString()!, t => t.GetProperty("value").GetDecimal());
        (totals["quoteNumber"], totals["proposalStatus"], totals["policyNumber"]).ShouldBe((2m, 1m, 1m), "the funnel: quotes, proposals, policies");
    }

    [Fact]
    public async Task RiskAccumulation_ShowsTheLatestSnapshotWithItsAlert_OnlyToAnUnrestrictedCaller_Report8()
    {
        var row = Rows(await Run("general-batch-reader", "GENERAL_ACCUMULATION", new { zone = "RPT-GB-Z1" }), 0, "RPT-GB-Z").Single();
        (row[1].GetString(), row[2].GetString(), row[4].GetDecimal(), row[5].GetDecimal(), row[6].GetDecimal()).ShouldBe(("FLOOD", "2099-01-01", 5000000.00m, 6000000.00m, 0.8m),
            "only the latest snapshot, with its alert");
        var scoped = await fixture.Database.UserWithPermissions(Tenant, "general-batch-scoped");
        await fixture.Database.AssignRole(Tenant, scoped, _role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['RPT-GB-A'] WHERE tenant_id = @t AND user_id = @u", ("t", Tenant), ("u", scoped));
        Rows(await Run("general-batch-scoped", "GENERAL_ACCUMULATION", new { }), 0, "RPT-GB-Z").ShouldBeEmpty("the whole book's exposure isn't a product's");
    }

    [Fact]
    public async Task OutstandingLossAssessments_ListThoseNotYetAccepted_ByAssessor_Report13()
    {
        var row = Rows(await Run("general-batch-reader", "GENERAL_ASSESSMENTS", new { product = "RPT-GB-A" }), 2, "RPT-GB-C").Single();
        (row[1].GetString(), row[2].GetString(), row[6].GetString()).ShouldBe(("IN_PROGRESS", "RPT-GB-C1", "ZAR"));
        row[5].GetInt32().ShouldBeInRange(9, 11, "about ten days since assigned");
        row[0].GetString().ShouldNotBeNullOrEmpty("by assessor");
    }

    [Fact]
    public async Task OpenClaimsAgeing_BandsTheOpenClaimsByDaysSinceNotified_Report11General()
    {
        var rows = Rows(await Run("general-batch-reader", "GENERAL_OPEN_CLAIMS", new { product = "RPT-GB-A" }), 0, "RPT-GB-C");
        rows.Select(r => (r[0].GetString(), r[5].GetString())).ShouldBe([("RPT-GB-C1", "31-60"), ("RPT-GB-C2", "0-30")], "oldest first; the closed claim isn't open");
        Rows(await Run("general-batch-reader", "GENERAL_OPEN_CLAIMS", new { band = "31-60", product = "RPT-GB-A" }), 0, "RPT-GB-C").Select(r => r[0].GetString())
            .ShouldBe(["RPT-GB-C1"]);
    }
}
