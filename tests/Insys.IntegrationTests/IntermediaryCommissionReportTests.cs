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
/// Reports batch 1, INTERMEDIARY_COMM (Ade, 29 December 2026; RPT-001), through the reports framework: per intermediary and currency, of the commission due
/// in the period, what is accrued, payable and paid, clawed back, and the recovery still owed (decision 7); the intermediary filter; totals per currency.
/// Commission is outside branch scope (OQ-174), so a branch-limited reader sees the same.
/// </summary>
public sealed class IntermediaryCommissionReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private const string Code = "INTERMEDIARY_COMM", Reader = "intermediary-commission-reader";
    private static readonly object Year = new { dueFrom = "2035-01-01", dueTo = "2035-12-31" };
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("intermediary-commission-report", async () =>
        {
            var role = await ReportsBatch1.Reader(fixture, Tenant, Reader, Code);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO commission.mst_intermediary_register (tenant_id, code, version, effective_from, record_status, created_by, intermediary_code, type, legal_name,
                                                                  licence_numbers, status, hierarchy_node)
                VALUES (@t, 'RPT-IC-1', 1, DATE '2020-01-01', 'ACTIVE', 'seed', 'RPT-IC-1', 'BROKER', 'Report Intermediary One', '["FSP-1"]', 'ACTIVE', 'ROOT');
                WITH entitlements (key, code, amount, currency, status, due) AS (VALUES
                    (1, 'RPT-IC-1', 100.00, 'ZAR', 'ACCRUED', DATE '2035-02-01'), (2, 'RPT-IC-1', 200.00, 'ZAR', 'PAYABLE', DATE '2035-03-01'),
                    (3, 'RPT-IC-1', 50.00, 'ZAR', 'PAID', DATE '2035-04-01'), (4, 'RPT-IC-1', 30.00, 'ZAR', 'CLAWED_BACK', DATE '2035-05-01'),
                    (5, 'RPT-IC-1', 20.00, 'USD', 'ACCRUED', DATE '2035-06-01'), (6, 'RPT-IC-2', 40.00, 'ZAR', 'PAYABLE', DATE '2035-07-01'),
                    (7, 'RPT-IC-1', 999.00, 'ZAR', 'PAID', DATE '2034-12-01')),
                made AS (
                    INSERT INTO commission.commission_entitlement (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, intermediary_code, source_type,
                                                                   source_id, policy_ref, plan_code, plan_version, basis_amount, rate, amount, currency, status, product_code,
                                                                   source_domain, due_date)
                    SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', code, 'INVOICE', gen_random_uuid(), gen_random_uuid(), 'PLAN-10', 1, amount * 10, 10,
                           amount, currency, status, 'RPT-IC-P', 'GENERAL', due
                    FROM entitlements RETURNING id, intermediary_code, policy_ref, currency, amount, status),
                clawed AS (
                    INSERT INTO commission.clawback (tenant_id, id, created_at, created_by, entitlement_id, reason, amount)
                    SELECT @t, gen_random_uuid(), now(), 'seed', id, 'CANCELLATION', amount FROM made WHERE status = 'CLAWED_BACK' RETURNING entitlement_id)
                INSERT INTO commission.commission_recovery (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, entitlement_id, intermediary_code,
                                                            policy_ref, currency, reason, amount, recovered_amount, on_statement_amount)
                SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', m.id, m.intermediary_code, m.policy_ref, m.currency, 'CANCELLATION', m.amount, 10.00, 0
                FROM made m JOIN clawed c ON c.entitlement_id = m.id;
                """, ("t", Tenant));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<System.Text.Json.JsonElement> Run(object parameters, string user = Reader) => ReportsBatch1.Run(_factory, Tenant, user, Code, parameters);

    [Fact]
    public async Task EachIntermediary_ShowsAccruedPayablePaid_ClawedBack_AndRecoveryOwed_PerCurrency_RPT001()
    {
        var result = await Run(Year);
        ReportsBatch1.Rows(result, "RPT-IC-").ShouldBe([
            "RPT-IC-1|Report Intermediary One|USD|20.00|0|0|0|0",
            "RPT-IC-1|Report Intermediary One|ZAR|100.00|200.00|50.00|30.00|20.00",
            "RPT-IC-2|-|ZAR|0|40.00|0|0|0",
        ], "by the entitlement's status; the December 2034 entitlement is outside the period; an intermediary with no register row has no name");
        ReportsBatch1.Count(result, "intermediary").ShouldBe(3m);
        ReportsBatch1.Sum(result, "accrued").ShouldBe(new Dictionary<string, decimal> { ["USD"] = 20.00m, ["ZAR"] = 100.00m });
        ReportsBatch1.Sum(result, "payable")["ZAR"].ShouldBe(240.00m);
        ReportsBatch1.Sum(result, "paid")["ZAR"].ShouldBe(50.00m);
        ReportsBatch1.Sum(result, "clawedBack")["ZAR"].ShouldBe(30.00m);
        ReportsBatch1.Sum(result, "recoveryOwed")["ZAR"].ShouldBe(20.00m);
    }

    [Fact]
    public async Task TheIntermediaryFilter_NarrowsTheRows_RPT001()
    {
        ReportsBatch1.Rows(await Run(new { dueFrom = "2034-01-01", dueTo = "2035-12-31", intermediary = "RPT-IC-1" }), "RPT-IC-")
            .ShouldBe(["RPT-IC-1|Report Intermediary One|USD|20.00|0|0|0|0", "RPT-IC-1|Report Intermediary One|ZAR|100.00|200.00|1049.00|30.00|20.00"]);
    }

    [Fact]
    public async Task ABranchLimitedReader_SeesTheSame_CommissionIsOutsideBranchScope_OQ174()
    {
        await ReportsBatch1.Scoped(fixture, Tenant, "intermediary-commission-scoped", _role, null, ["RPT-IC-N"]);
        ReportsBatch1.Rows(await Run(Year, "intermediary-commission-scoped"), "RPT-IC-").Count.ShouldBe(3);
    }
}
