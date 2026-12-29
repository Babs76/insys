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
/// Reports batch 1, CLAIM_RESERVE_MOVES (Ade, 29 December 2026; RPT-001), through the reports framework: every reserve, payment and recovery movement
/// in the period with the outstanding reserve after it; Life and General only (decision 3); the filters; totals per currency; product scope (F103).
/// </summary>
public sealed class ClaimReserveMovesReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private const string Code = "CLAIM_RESERVE_MOVES";
    private static readonly object March = new { movedFrom = "2032-03-01", movedTo = "2032-03-31" };
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("reserve-moves-report", async () =>
        {
            var role = await ReportsBatch1.Reader(fixture, Tenant, "reserve-moves-reader", Code);
            // 06:00 UTC is the same date in every test time zone (Johannesburg, Kiritimati).
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO claims.claim_register (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, domain, domain_claim_id,
                                                   policy_ref, registered_at, product_code, org_node_code)
                SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', number, line, gen_random_uuid(), gen_random_uuid(), now(), product, 'RPT-RM-N'
                FROM (VALUES ('RPT-RM-1', 'GENERAL', 'RPT-RM-G'), ('RPT-RM-2', 'LIFE', 'RPT-RM-L'), ('RPT-RM-3', 'HEALTH', 'RPT-RM-H')) AS c (number, line, product);
                INSERT INTO claims.claim_financial_movement (tenant_id, id, created_at, created_by, claim_number, movement_type, reserve_type, amount, currency, movement_at,
                                                             premium_offset, net_amount)
                VALUES (@t, gen_random_uuid(), now(), 'seed', 'RPT-RM-1', 'RESERVE', 'INDEMNITY', 1000.00, 'ZAR', TIMESTAMPTZ '2032-02-20 06:00Z', NULL, NULL),
                       (@t, gen_random_uuid(), now(), 'seed', 'RPT-RM-1', 'RESERVE', 'INDEMNITY', 500.00, 'ZAR', TIMESTAMPTZ '2032-03-05 06:00Z', NULL, NULL),
                       (@t, gen_random_uuid(), now(), 'seed', 'RPT-RM-1', 'PAYMENT', 'INDEMNITY', 600.00, 'ZAR', TIMESTAMPTZ '2032-03-10 06:00Z', 100.00, 500.00),
                       (@t, gen_random_uuid(), now(), 'seed', 'RPT-RM-1', 'RECOVERY', 'INDEMNITY', 50.00, 'ZAR', TIMESTAMPTZ '2032-03-12 06:00Z', NULL, NULL),
                       (@t, gen_random_uuid(), now(), 'seed', 'RPT-RM-2', 'RESERVE', 'BENEFIT', 2000.00, 'USD', TIMESTAMPTZ '2032-03-15 06:00Z', NULL, NULL),
                       (@t, gen_random_uuid(), now(), 'seed', 'RPT-RM-3', 'RESERVE', 'HOSPITAL', 300.00, 'ZAR', TIMESTAMPTZ '2032-03-16 06:00Z', NULL, NULL);
                """, ("t", Tenant));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EachMovementInThePeriod_ShowsTheOutstandingAfterIt_LifeAndGeneralOnly_WithTotalsPerCurrency_RPT001()
    {
        var result = await ReportsBatch1.Run(_factory, Tenant, "reserve-moves-reader", Code, March);
        ReportsBatch1.Rows(result, "RPT-RM-").ShouldBe([
            "RPT-RM-1|GENERAL|RPT-RM-G|RPT-RM-N|2032-03-05|RESERVE|INDEMNITY|ZAR|500.00|-|-|-|-|1500.00",
            "RPT-RM-1|GENERAL|RPT-RM-G|RPT-RM-N|2032-03-10|PAYMENT|INDEMNITY|ZAR|-|600.00|-|100.00|500.00|900.00",
            "RPT-RM-1|GENERAL|RPT-RM-G|RPT-RM-N|2032-03-12|RECOVERY|INDEMNITY|ZAR|-|-|50.00|-|-|900.00",
            "RPT-RM-2|LIFE|RPT-RM-L|RPT-RM-N|2032-03-15|RESERVE|BENEFIT|USD|2000.00|-|-|-|-|2000.00",
        ], "the February reserve counts in the outstanding but isn't listed; a recovery leaves the reserve as it was; Health is for a later batch");
        ReportsBatch1.Count(result, "claimNumber").ShouldBe(4m);
        ReportsBatch1.Sum(result, "reserveChange").ShouldBe(new Dictionary<string, decimal> { ["USD"] = 2000.00m, ["ZAR"] = 500.00m });
        ReportsBatch1.Sum(result, "paid").ShouldBe(new Dictionary<string, decimal> { ["ZAR"] = 600.00m });
        ReportsBatch1.Sum(result, "recovered").ShouldBe(new Dictionary<string, decimal> { ["ZAR"] = 50.00m });
    }

    [Fact]
    public async Task TheMovementType_Line_AndReserveTypeFilters_NarrowTheRows_RPT001()
    {
        ReportsBatch1.Rows(await ReportsBatch1.Run(_factory, Tenant, "reserve-moves-reader", Code, new { movedFrom = "2032-03-01", movedTo = "2032-03-31", movementType = "PAYMENT" }), "RPT-RM-")
            .Select(r => r.Split('|')[4]).ShouldBe(["2032-03-10"]);
        ReportsBatch1.Rows(await ReportsBatch1.Run(_factory, Tenant, "reserve-moves-reader", Code, new { movedFrom = "2032-03-01", movedTo = "2032-03-31", line = "LIFE" }), "RPT-RM-")
            .Select(r => r.Split('|')[0]).ShouldBe(["RPT-RM-2"]);
        ReportsBatch1.Rows(await ReportsBatch1.Run(_factory, Tenant, "reserve-moves-reader", Code, new { movedFrom = "2032-03-11", movedTo = "2032-03-31", reserveType = "INDEMNITY" }), "RPT-RM-")
            .ShouldBe(["RPT-RM-1|GENERAL|RPT-RM-G|RPT-RM-N|2032-03-12|RECOVERY|INDEMNITY|ZAR|-|-|50.00|-|-|900.00"]);
    }

    [Fact]
    public async Task AProductScopedReader_SeesOnlyTheirProductsMovements_F103()
    {
        await ReportsBatch1.Scoped(fixture, Tenant, "reserve-moves-scoped", _role, ["RPT-RM-L"], null);
        ReportsBatch1.Rows(await ReportsBatch1.Run(_factory, Tenant, "reserve-moves-scoped", Code, March), "RPT-RM-").Select(r => r.Split('|')[0]).ShouldBe(["RPT-RM-2"]);
    }
}
