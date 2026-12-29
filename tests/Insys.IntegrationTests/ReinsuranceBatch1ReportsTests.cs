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

namespace Insys.IntegrationTests;

/// <summary>
/// Reports batch 1, Reinsurance (Ade, 29 December 2026; RPT-001), through the reports framework: RE_RISK_PROFILE (a treaty's risks on a date in bands of
/// gross sum insured or premium, per currency, one risk per policy: decision 5) and RE_FAC_OUTWARD (each facultative cession in force, with its
/// arrangement's reinsurer and share: decision 6). Both only read reinsurance.cession; a cession isn't a branch's, so they are for an unrestricted caller.
/// </summary>
public sealed class ReinsuranceBatch1ReportsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private const string Reader = "reinsurance-batch1-reader";
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("reinsurance-batch1-reports", async () =>
        {
            var role = await ReportsBatch1.Reader(fixture, Tenant, Reader, "RE_RISK_PROFILE", "RE_FAC_OUTWARD");
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reinsurance.cession (tenant_id, id, created_at, created_by, treaty_code, source_type, source_id, period_start, period_end, ceded_sum_insured,
                                                 ceded_premium, currency, rule_code, rule_version, calculated_at, product_code, treaty_version, arrangement_code,
                                                 gross_sum_insured, gross_premium, ceded_share, supersedes_id)
                VALUES
                  -- The treaty's risks: P2's first cession is superseded; P4 is from before gross amounts were recorded; P5's period and P6's calculation miss the date.
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-RP-T', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000a1', DATE '2034-01-01', DATE '2034-12-31', 250000.00, 2500.00,
                   'ZAR', 'QS', 1, TIMESTAMPTZ '2034-01-01 06:00Z', 'RPT-RP-P', 1, NULL, 500000.00, 5000.00, 0.5, NULL),
                  (@t, 'b1b20000-0000-7000-8000-0000000000c1', now(), 'seed', 'RPT-RP-T', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000a2', DATE '2034-01-01', DATE '2034-12-31',
                   750000.00, 7500.00, 'ZAR', 'QS', 1, TIMESTAMPTZ '2034-01-01 06:00Z', 'RPT-RP-P', 1, NULL, 1500000.00, 15000.00, 0.5, NULL),
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-RP-T', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000a2', DATE '2034-01-01', DATE '2034-12-31', 1000000.00, 10000.00,
                   'ZAR', 'QS', 1, TIMESTAMPTZ '2034-02-01 06:00Z', 'RPT-RP-P', 1, NULL, 2000000.00, 20000.00, 0.5, 'b1b20000-0000-7000-8000-0000000000c1'),
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-RP-T', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000a3', DATE '2034-01-01', DATE '2034-12-31', 400000.00, 4000.00,
                   'USD', 'QS', 1, TIMESTAMPTZ '2034-01-01 06:00Z', 'RPT-RP-P', 1, NULL, 800000.00, 8000.00, 0.5, NULL),
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-RP-T', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000a4', DATE '2034-01-01', DATE '2034-12-31', 100000.00, 1000.00,
                   'ZAR', 'QS', 1, TIMESTAMPTZ '2034-01-01 06:00Z', 'RPT-RP-P', NULL, NULL, NULL, NULL, NULL, NULL),
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-RP-T', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000a5', DATE '2033-01-01', DATE '2033-12-31', 100000.00, 1000.00,
                   'ZAR', 'QS', 1, TIMESTAMPTZ '2033-01-01 06:00Z', 'RPT-RP-P', 1, NULL, 200000.00, 2000.00, 0.5, NULL),
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-RP-T', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000a6', DATE '2034-01-01', DATE '2034-12-31', 100000.00, 1000.00,
                   'ZAR', 'QS', 1, TIMESTAMPTZ '2034-07-15 06:00Z', 'RPT-RP-P', 1, NULL, 200000.00, 2000.00, 0.5, NULL),
                  -- Facultative: F3 is superseded by F2 (the arrangement's next version); F4's period starts before the year.
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-FO-A1', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000f1', DATE '2034-02-01', DATE '2035-01-31', 400000.00, 4000.00,
                   'ZAR', 'FACULTATIVE', 1, TIMESTAMPTZ '2034-02-01 06:00Z', 'RPT-FO-P', NULL, 'RPT-FO-A1', 1000000.00, 10000.00, 0.4, NULL),
                  (@t, 'b1b20000-0000-7000-8000-0000000000c3', now(), 'seed', 'RPT-FO-A2', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000f2', DATE '2034-03-01', DATE '2035-02-28',
                   150000.00, 1500.00, 'USD', 'FACULTATIVE', 1, TIMESTAMPTZ '2034-02-20 06:00Z', 'RPT-FO-Q', NULL, 'RPT-FO-A2', 500000.00, 5000.00, 0.3, NULL),
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-FO-A2', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000f2', DATE '2034-03-01', DATE '2035-02-28', 125000.00, 1250.00,
                   'USD', 'FACULTATIVE', 2, TIMESTAMPTZ '2034-03-01 06:00Z', 'RPT-FO-Q', NULL, 'RPT-FO-A2', 500000.00, 5000.00, 0.25, 'b1b20000-0000-7000-8000-0000000000c3'),
                  (@t, gen_random_uuid(), now(), 'seed', 'RPT-FO-A1', 'GENERAL_POLICY', 'b1b20000-0000-7000-8000-0000000000f4', DATE '2033-05-01', DATE '2034-04-30', 400000.00, 4000.00,
                   'ZAR', 'FACULTATIVE', 1, TIMESTAMPTZ '2033-05-01 06:00Z', 'RPT-FO-P', NULL, 'RPT-FO-A1', 1000000.00, 10000.00, 0.4, NULL);
                INSERT INTO reinsurance.mst_facultative_arrangements (tenant_id, code, version, effective_from, effective_to, record_status, created_by, arrangement_code,
                                                                      risk_reference, reinsurer, share, terms_ref)
                VALUES (@t, 'RPT-FO-A1', 1, DATE '2033-01-01', NULL, 'ACTIVE', 'seed', 'RPT-FO-A1', 'RPT-FO-POL1', 'RPT Re One', 40.00, 'Terms 1'),
                       (@t, 'RPT-FO-A2', 1, DATE '2034-01-01', DATE '2034-03-01', 'ACTIVE', 'seed', 'RPT-FO-A2', 'RPT-FO-POL2', 'RPT Re Old', 30.00, 'Terms 2'),
                       (@t, 'RPT-FO-A2', 2, DATE '2034-03-01', NULL, 'ACTIVE', 'seed', 'RPT-FO-A2', 'RPT-FO-POL2', 'RPT Re Two', 25.00, 'Terms 2');
                """, ("t", Tenant));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<System.Text.Json.JsonElement> Run(string code, object parameters, string user = Reader) => ReportsBatch1.Run(_factory, Tenant, user, code, parameters);

    [Fact]
    public async Task RiskProfile_BandsEachPolicysLatestCessionOnTheDate_PerCurrency_BySumInsured_RPT001()
    {
        var result = await Run("RE_RISK_PROFILE", new { treaty = "RPT-RP-T", asAt = "2034-06-30", bandBy = "SUM_INSURED", bands = "0,1000000" });
        ReportsBatch1.Rows(result, "RPT-RP-").ShouldBe([
            "RPT-RP-T|USD|0-1000000|0|1000000|1|800000.00|8000.00|400000.00|4000.00",
            "RPT-RP-T|ZAR|0-1000000|0|1000000|2|500000.00|5000.00|350000.00|3500.00",
            "RPT-RP-T|ZAR|1000000+|1000000|-|1|2000000.00|20000.00|1000000.00|10000.00",
        ], "one risk per policy, its latest cession; a cession with no gross amounts shows zero gross; outside the date or calculated after it, nothing");
        ReportsBatch1.Sum(result, "risks")[""].ShouldBe(4m);
        ReportsBatch1.Sum(result, "grossSumInsured").ShouldBe(new Dictionary<string, decimal> { ["USD"] = 800000.00m, ["ZAR"] = 2500000.00m });
        ReportsBatch1.Sum(result, "cededPremium").ShouldBe(new Dictionary<string, decimal> { ["USD"] = 4000.00m, ["ZAR"] = 13500.00m });
    }

    [Fact]
    public async Task RiskProfile_BandsByPremium_WhenAsked_AndRefusesBandsThatArentAscending_RPT001()
    {
        ReportsBatch1.Rows(await Run("RE_RISK_PROFILE", new { treaty = "RPT-RP-T", asAt = "2034-06-30", bandBy = "PREMIUM", bands = "0,6000" }), "RPT-RP-")
            .Select(r => string.Join('|', r.Split('|')[..3]) + "|" + r.Split('|')[5])
            .ShouldBe(["RPT-RP-T|USD|6000+|1", "RPT-RP-T|ZAR|0-6000|2", "RPT-RP-T|ZAR|6000+|1"]);
        var client = _factory.ClientFor(Tenant, Reader);
        var refused = await client.Send(HttpMethod.Post, "/api/v1/reports/RE_RISK_PROFILE/runs",
            new { parameters = new { asAt = "2034-06-30", bandBy = "SUM_INSURED", bands = "1000000,10" } }, idempotent: true);
        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await refused.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task FacultativeOutward_ListsEachFacultativeCessionInForce_WithItsArrangementsReinsurerAndShare_RPT001()
    {
        var result = await Run("RE_FAC_OUTWARD", new { periodFrom = "2034-01-01", periodTo = "2034-12-31" });
        ReportsBatch1.Rows(result, "RPT-FO-").ShouldBe([
            "RPT-FO-A1|RPT-FO-POL1|RPT Re One|0.400000|RPT-FO-P|2034-02-01|2035-01-31|ZAR|1000000.00|10000.00|400000.00|4000.00|2034-02-01",
            "RPT-FO-A2|RPT-FO-POL2|RPT Re Two|0.250000|RPT-FO-Q|2034-03-01|2035-02-28|USD|500000.00|5000.00|125000.00|1250.00|2034-03-01",
        ], "the superseded cession and the one whose period starts in 2033 aren't listed; the arrangement is the version the cession was calculated with");
        ReportsBatch1.Count(result, "arrangement").ShouldBe(2m);
        ReportsBatch1.Sum(result, "facPremium").ShouldBe(new Dictionary<string, decimal> { ["USD"] = 1250.00m, ["ZAR"] = 4000.00m });
        ReportsBatch1.Sum(result, "cededSumInsured").ShouldBe(new Dictionary<string, decimal> { ["USD"] = 125000.00m, ["ZAR"] = 400000.00m });
        ReportsBatch1.Rows(await Run("RE_FAC_OUTWARD", new { periodFrom = "2034-01-01", periodTo = "2034-12-31", reinsurer = "RPT Re Two" }), "RPT-FO-")
            .Select(r => r.Split('|')[0]).ShouldBe(["RPT-FO-A2"]);
        ReportsBatch1.Rows(await Run("RE_FAC_OUTWARD", new { periodFrom = "2033-01-01", periodTo = "2034-12-31", product = "RPT-FO-P" }), "RPT-FO-")
            .Select(r => r.Split('|')[5]).ShouldBe(["2033-05-01", "2034-02-01"]);
    }

    [Fact]
    public async Task BothReports_AreForAnUnrestrictedCallerOnly_F103()
    {
        await ReportsBatch1.Scoped(fixture, Tenant, "reinsurance-batch1-scoped", _role, ["RPT-FO-P"], null);
        ReportsBatch1.Rows(await Run("RE_FAC_OUTWARD", new { periodFrom = "2034-01-01", periodTo = "2034-12-31" }, "reinsurance-batch1-scoped"), "RPT-FO-").ShouldBeEmpty();
        ReportsBatch1.Rows(await Run("RE_RISK_PROFILE", new { treaty = "RPT-RP-T", asAt = "2034-06-30", bands = "0" }, "reinsurance-batch1-scoped"), "RPT-RP-").ShouldBeEmpty();
    }
}
