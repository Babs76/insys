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
namespace Insys.IntegrationTests;

/// <summary>
/// Reports batch 1, Sales (Ade, 29 December 2026; RPT-001, SAL-008), through the reports framework: SALES_PIPELINE (opportunities at a stage kind with
/// their days in stage) and SALES_CONVERSION (per product, team or owner: created, reached quotation, won, lost, open and the rates, built now from the
/// stages: decision 10); their filters and totals per currency; product scope only, so a grant limited to branches covers none (decision 9).
/// </summary>
public sealed class SalesReportsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private const string Reader = "sales-reports-reader", U1 = "b1b30000-0000-7000-8000-0000000000e1", U2 = "b1b30000-0000-7000-8000-0000000000e2";
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly object June = new { createdFrom = "2025-06-01", createdTo = "2025-06-30" };
    private InsysApiFactory _factory = null!;
    private string _role = "";

    private static string O(int n) => $"b1b30000-0000-7000-8000-00000000000{n}";

    private static int DaysSince(int year, int month, int day) => Today.DayNumber - new DateOnly(year, month, day).DayNumber;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("sales-reports", async () =>
        {
            var role = await ReportsBatch1.Reader(fixture, Tenant, Reader, "SALES_PIPELINE", "SALES_CONVERSION");
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO sales.opportunity (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, party_id, product_code, expected_premium, currency,
                                               stage_code, stage_kind, owner_user_id, team_code, lost_reason_code)
                SELECT @t, id::uuid, 1, created, 'seed', created, 'seed', gen_random_uuid(), product, premium, currency, stage, kind, owner::uuid, team, reason
                FROM (VALUES
                  ('b1b30000-0000-7000-8000-000000000001', TIMESTAMPTZ '2025-06-01 06:00Z', 'RPT-SP-A', 1000.00, 'ZAR', 'PROSPECT', 'OPEN', @u1, 'RPT-SP-T1', NULL),
                  ('b1b30000-0000-7000-8000-000000000002', TIMESTAMPTZ '2025-06-02 06:00Z', 'RPT-SP-A', 2000.00, 'ZAR', 'QUOTED', 'QUOTATION', @u1, 'RPT-SP-T1', NULL),
                  ('b1b30000-0000-7000-8000-000000000003', TIMESTAMPTZ '2025-06-03 06:00Z', 'RPT-SP-A', 3000.00, 'ZAR', 'WON', 'WON', @u2, 'RPT-SP-T2', NULL),
                  ('b1b30000-0000-7000-8000-000000000004', TIMESTAMPTZ '2025-06-04 06:00Z', 'RPT-SP-A', 500.00, 'ZAR', 'LOST', 'LOST', @u2, 'RPT-SP-T1', 'PRICE'),
                  ('b1b30000-0000-7000-8000-000000000005', TIMESTAMPTZ '2025-06-05 06:00Z', 'RPT-SP-B', 700.00, 'USD', 'PROSPECT', 'OPEN', @u1, 'RPT-SP-T2', NULL),
                  ('b1b30000-0000-7000-8000-000000000006', TIMESTAMPTZ '2025-06-06 06:00Z', 'RPT-SP-A', 400.00, 'USD', 'WON', 'WON', @u1, 'RPT-SP-T1', NULL),
                  ('b1b30000-0000-7000-8000-000000000007', TIMESTAMPTZ '2025-05-01 06:00Z', 'RPT-SP-A', 100.00, 'ZAR', 'PROSPECT', 'OPEN', @u1, 'RPT-SP-T1', NULL))
                  AS o (id, created, product, premium, currency, stage, kind, owner, team, reason);
                INSERT INTO sales.opportunity_stage_entry (tenant_id, id, created_at, created_by, opportunity_id, stage_code, stage_kind, entered_at, entered_on)
                SELECT @t, gen_random_uuid(), now(), 'seed', id::uuid, stage, kind, entered::timestamptz + interval '6 hours', entered
                FROM (VALUES
                  ('b1b30000-0000-7000-8000-000000000001', 'PROSPECT', 'OPEN', DATE '2025-06-01'),
                  ('b1b30000-0000-7000-8000-000000000002', 'PROSPECT', 'OPEN', DATE '2025-06-02'), ('b1b30000-0000-7000-8000-000000000002', 'QUOTED', 'QUOTATION', DATE '2025-06-10'),
                  ('b1b30000-0000-7000-8000-000000000003', 'PROSPECT', 'OPEN', DATE '2025-06-03'), ('b1b30000-0000-7000-8000-000000000003', 'QUOTED', 'QUOTATION', DATE '2025-06-05'),
                  ('b1b30000-0000-7000-8000-000000000003', 'WON', 'WON', DATE '2025-06-20'),
                  ('b1b30000-0000-7000-8000-000000000004', 'PROSPECT', 'OPEN', DATE '2025-06-04'), ('b1b30000-0000-7000-8000-000000000004', 'LOST', 'LOST', DATE '2025-06-15'),
                  ('b1b30000-0000-7000-8000-000000000005', 'PROSPECT', 'OPEN', DATE '2025-06-05'),
                  ('b1b30000-0000-7000-8000-000000000006', 'PROSPECT', 'OPEN', DATE '2025-06-06'), ('b1b30000-0000-7000-8000-000000000006', 'WON', 'WON', DATE '2025-06-25'),
                  ('b1b30000-0000-7000-8000-000000000007', 'PROSPECT', 'OPEN', DATE '2025-05-01'))
                  AS e (id, stage, kind, entered);
                """, ("t", Tenant), ("u1", U1), ("u2", U2));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<System.Text.Json.JsonElement> Run(string code, object parameters, string user = Reader) => ReportsBatch1.Run(_factory, Tenant, user, code, parameters);

    [Fact]
    public async Task Pipeline_ListsTheOpportunitiesAtTheStageKind_OpenByDefault_WithTheirDaysInStage_RPT001_SAL008()
    {
        var result = await Run("SALES_PIPELINE", new { product = "RPT-SP-A" });
        ReportsBatch1.Rows(result, "b1b30000-").ShouldBe([
            $"{O(7)}|RPT-SP-A|PROSPECT|OPEN|{U1}|RPT-SP-T1|2025-05-01|2025-05-01|{DaysSince(2025, 5, 1)}|ZAR|100.00|-",
            $"{O(1)}|RPT-SP-A|PROSPECT|OPEN|{U1}|RPT-SP-T1|2025-06-01|2025-06-01|{DaysSince(2025, 6, 1)}|ZAR|1000.00|-",
        ], "open by default, longest in stage first");
        ReportsBatch1.Count(result, "opportunity").ShouldBe(2m);
        ReportsBatch1.Sum(result, "expectedPremium").ShouldBe(new Dictionary<string, decimal> { ["ZAR"] = 1100.00m });
        ReportsBatch1.Rows(await Run("SALES_PIPELINE", new { stageKind = "LOST", product = "RPT-SP-A" }), "b1b30000-")
            .ShouldBe([$"{O(4)}|RPT-SP-A|LOST|LOST|{U2}|RPT-SP-T1|2025-06-04|2025-06-15|{DaysSince(2025, 6, 15)}|ZAR|500.00|PRICE"]);
        ReportsBatch1.Rows(await Run("SALES_PIPELINE", new { team = "RPT-SP-T2" }), "b1b30000-").Select(r => r.Split('|')[0]).ShouldBe([O(5)]);
    }

    [Fact]
    public async Task Conversion_CountsTheFunnelPerProductAndCurrency_WithConversionAndWinRates_RPT001()
    {
        var result = await Run("SALES_CONVERSION", June);
        ReportsBatch1.Rows(result, "RPT-SP-").ShouldBe([
            "RPT-SP-A|USD|1|1|1|0|0|1.0000|1.0000|400.00",
            "RPT-SP-A|ZAR|4|2|1|1|2|0.2500|0.5000|3000.00",
            "RPT-SP-B|USD|1|0|0|0|1|0.0000|-|0",
        ], "a win counts as reaching quotation; the win rate is empty with nothing won or lost; May's opportunity is outside the period");
        ReportsBatch1.Sum(result, "created")[""].ShouldBe(6m);
        ReportsBatch1.Sum(result, "won")[""].ShouldBe(2m);
        ReportsBatch1.Sum(result, "expectedPremiumWon").ShouldBe(new Dictionary<string, decimal> { ["USD"] = 400.00m, ["ZAR"] = 3000.00m });
        ReportsBatch1.Rows(await Run("SALES_CONVERSION", new { createdFrom = "2025-06-01", createdTo = "2025-06-30", groupBy = "TEAM" }), "RPT-SP-").ShouldBe([
            "RPT-SP-T1|USD|1|1|1|0|0|1.0000|1.0000|400.00",
            "RPT-SP-T1|ZAR|3|1|0|1|2|0.0000|0.0000|0",
            "RPT-SP-T2|USD|1|0|0|0|1|0.0000|-|0",
            "RPT-SP-T2|ZAR|1|1|1|0|0|1.0000|1.0000|3000.00",
        ]);
        ReportsBatch1.Rows(await Run("SALES_CONVERSION", new { createdFrom = "2025-06-01", createdTo = "2025-06-30", groupBy = "OWNER" }), U2)
            .ShouldBe([$"{U2}|ZAR|2|1|1|1|0|0.5000|0.5000|3000.00"]);
    }

    [Fact]
    public async Task BothReports_TakeProductScopeOnly_AndAGrantLimitedToBranchesCoversNone_Decision9_F103()
    {
        await ReportsBatch1.Scoped(fixture, Tenant, "sales-reports-product", _role, ["RPT-SP-B"], null);
        ReportsBatch1.Rows(await Run("SALES_PIPELINE", new { }, "sales-reports-product"), "b1b30000-").Select(r => r.Split('|')[0]).ShouldBe([O(5)]);
        ReportsBatch1.Rows(await Run("SALES_CONVERSION", June, "sales-reports-product"), "RPT-SP-").Select(r => r.Split('|')[0]).ShouldBe(["RPT-SP-B"]);
        await ReportsBatch1.Scoped(fixture, Tenant, "sales-reports-branch", _role, null, ["RPT-SP-N"]);
        ReportsBatch1.Rows(await Run("SALES_PIPELINE", new { }, "sales-reports-branch"), "b1b30000-").ShouldBeEmpty("an opportunity has no branch");
    }
}
