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
/// Reports batch 1, CASH_MOVEMENTS (Ade, 29 December 2026; RPT-001), through the reports framework: each payment in or out in the period (decision 8),
/// money in as received and out as paid out, totals per currency; the direction, status and method filters; a payment isn't a branch's, so only an
/// unrestricted caller sees rows (F103).
/// </summary>
public sealed class CashMovementsReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private const string Code = "CASH_MOVEMENTS", Reader = "cash-movements-reader";
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("cash-movements-report", async () =>
        {
            var role = await ReportsBatch1.Reader(fixture, Tenant, Reader, Code);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO payment.payment (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, payment_ref, direction, purpose, method_code, provider_code,
                                             amount, currency, status, idempotency_key, initiated_at, value_date, business_ref_type, business_ref_id)
                SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', ref, direction, purpose, method, provider, amount, currency, status, 'rpt-cm-' || ref, at, value_date,
                       ref_type, CASE WHEN ref_type IS NOT NULL THEN gen_random_uuid() END
                FROM (VALUES ('RPT-CM-1', 'IN', 'PREMIUM', 'EFT', 'PROV1', 100.00, 'ZAR', 'SUCCEEDED', TIMESTAMPTZ '2035-04-02 06:00Z', DATE '2035-04-03', 'INVOICE'),
                             ('RPT-CM-2', 'OUT', 'CLAIM', 'EFT', 'PROV1', 250.00, 'ZAR', 'PENDING', TIMESTAMPTZ '2035-04-05 06:00Z', NULL, 'CLAIM_INSTRUCTION'),
                             ('RPT-CM-3', 'IN', 'PREMIUM', 'CARD', 'PROV2', 40.00, 'USD', 'FAILED', TIMESTAMPTZ '2035-04-06 06:00Z', NULL, NULL),
                             ('RPT-CM-4', 'IN', 'PREMIUM', 'EFT', 'PROV1', 70.00, 'ZAR', 'SUCCEEDED', TIMESTAMPTZ '2035-05-01 06:00Z', NULL, NULL))
                     AS p (ref, direction, purpose, method, provider, amount, currency, status, at, value_date, ref_type);
                """, ("t", Tenant));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<System.Text.Json.JsonElement> Run(object parameters, string user = Reader) => ReportsBatch1.Run(_factory, Tenant, user, Code, parameters);

    [Fact]
    public async Task EachPaymentInAndOutInThePeriod_IsListed_AsReceivedOrPaidOut_WithTotalsPerCurrency_RPT001()
    {
        var result = await Run(new { from = "2035-04-01", to = "2035-04-30" });
        ReportsBatch1.Rows(result, "RPT-CM-").ShouldBe([
            "RPT-CM-1|IN|PREMIUM|INVOICE|EFT|PROV1|SUCCEEDED|2035-04-02|2035-04-03|ZAR|100.00|-",
            "RPT-CM-2|OUT|CLAIM|CLAIM_INSTRUCTION|EFT|PROV1|PENDING|2035-04-05|-|ZAR|-|250.00",
            "RPT-CM-3|IN|PREMIUM|-|CARD|PROV2|FAILED|2035-04-06|-|USD|40.00|-",
        ], "in the order initiated; May's payment is outside the period");
        ReportsBatch1.Count(result, "paymentRef").ShouldBe(3m);
        ReportsBatch1.Sum(result, "received").ShouldBe(new Dictionary<string, decimal> { ["USD"] = 40.00m, ["ZAR"] = 100.00m });
        ReportsBatch1.Sum(result, "paidOut").ShouldBe(new Dictionary<string, decimal> { ["ZAR"] = 250.00m });
    }

    [Fact]
    public async Task TheDirection_Status_AndMethodFilters_NarrowThePayments_RPT001()
    {
        ReportsBatch1.Rows(await Run(new { from = "2035-04-01", to = "2035-04-30", direction = "OUT" }), "RPT-CM-").Select(r => r.Split('|')[0]).ShouldBe(["RPT-CM-2"]);
        ReportsBatch1.Rows(await Run(new { from = "2035-04-01", to = "2035-04-30", status = "SUCCEEDED" }), "RPT-CM-").Select(r => r.Split('|')[0]).ShouldBe(["RPT-CM-1"]);
        ReportsBatch1.Rows(await Run(new { from = "2035-04-01", to = "2035-05-31", method = "EFT", direction = "IN" }), "RPT-CM-").Select(r => r.Split('|')[0])
            .ShouldBe(["RPT-CM-1", "RPT-CM-4"]);
    }

    [Fact]
    public async Task AScopedReader_SeesNoPayments_F103()
    {
        await ReportsBatch1.Scoped(fixture, Tenant, "cash-movements-scoped", _role, ["RPT-CM-P"], null);
        ReportsBatch1.Rows(await Run(new { from = "2035-04-01", to = "2035-04-30" }, "cash-movements-scoped"), "RPT-CM-").ShouldBeEmpty();
    }
}
