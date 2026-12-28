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
/// The Billing and Payments batch (Ade, 28 November 2026), through the reports framework: report 22 collections by month, status and method, 23 refunds
/// by status, 24 payout batches and failed payouts, 25 outstanding bank reconciliation exceptions. Payments have no product or branch, so 22, 24 and 25
/// are for an unrestricted caller only.
/// </summary>
public sealed class MoneyBatchReportsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("money-batch-reports", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "money-batch-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                SELECT @t, c, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', c, c, ARRAY[@r], false FROM unnest(ARRAY['COLLECTIONS', 'REFUNDS', 'PAYOUTS', 'RECON_EXCEPTIONS']) c;
                INSERT INTO payment.payment (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, payment_ref, direction, purpose, method_code, provider_code, amount,
                                             currency, status, idempotency_key, initiated_at)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-MB-IN1', 'IN', 'PREMIUM', 'RPT-DEBIT', 'SIM', 100.00, 'ZAR', 'SUCCEEDED', 'rpt-mb-in1', TIMESTAMPTZ '2026-03-05 10:00Z'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-MB-IN2', 'IN', 'PREMIUM', 'RPT-DEBIT', 'SIM', 150.00, 'ZAR', 'SUCCEEDED', 'rpt-mb-in2', TIMESTAMPTZ '2026-03-20 10:00Z'),
                       (@t, 'dddd0000-0000-7000-8000-00000000e001', 1, now(), 'seed', now(), 'seed', 'RPT-MB-OUT1', 'OUT', 'CLAIM', 'EFT', 'SIM', 900.00, 'ZAR', 'FAILED', 'rpt-mb-out1', TIMESTAMPTZ '2026-04-02 10:00Z');
                INSERT INTO payment.payout_batch (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, batch_ref, purpose, payment_count, total_amount, currency, status, built_at)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-MB-B1', 'CLAIM', 2, 1800.00, 'ZAR', 'RELEASED', TIMESTAMPTZ '2026-04-01 09:00Z');
                INSERT INTO payment.reconciliation_exception (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, exception_type, payment_id, amount, status, raised_at)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-MB-UNMATCH', 'dddd0000-0000-7000-8000-00000000e001', 900.00, 'OPEN', now() - interval '3 days'),
                       (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-MB-UNMATCH', NULL, 5.00, 'RESOLVED', now() - interval '9 days');
                INSERT INTO billing.billing_account (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, account_number, payer_party_id, currency, collection_method, status)
                VALUES (@t, 'dddd0000-0000-7000-8000-00000000e002', 1, now(), 'seed', now(), 'seed', 'RPT-MB-ACC', gen_random_uuid(), 'ZAR', 'DEBIT_ORDER', 'ACTIVE');
                INSERT INTO billing.refund_request (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, billing_account_id, amount, currency, reason_code, status)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'dddd0000-0000-7000-8000-00000000e002', 75.00, 'ZAR', 'OVERPAID', 'REQUESTED');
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

    [Fact]
    public async Task Collections_SumPaymentsInByMonthStatusAndMethod_Report22()
    {
        var row = (await Run("money-batch-reader", "COLLECTIONS", new { initiatedFrom = "2026-01-01", initiatedTo = "2026-12-31", method = "RPT-DEBIT" })).GetProperty("rows").EnumerateArray().Single();
        (row[0].GetString(), row[1].GetString(), row[4].GetInt32(), row[5].GetDecimal()).ShouldBe(("2026-03", "SUCCEEDED", 2, 250.00m), "payments out aren't collections");
    }

    [Fact]
    public async Task Refunds_PayoutsAndReconciliationExceptions_ShowTheirStatusesAndAmounts_Reports23To25()
    {
        var refund = (await Run("money-batch-reader", "REFUNDS", new { })).GetProperty("rows").EnumerateArray().Single(r => r[0].GetString() == "RPT-MB-ACC");
        (refund[1].GetString(), refund[2].GetString(), refund[5].GetDecimal(), refund[6].GetString()).ShouldBe(("REQUESTED", "OVERPAID", 75.00m, "NO"));

        var payouts = (await Run("money-batch-reader", "PAYOUTS", new { })).GetProperty("rows").EnumerateArray().Where(r => r[1].GetString()!.StartsWith("RPT-MB-", StringComparison.Ordinal)).ToList();
        payouts.Select(r => (r[0].GetString(), r[1].GetString(), r[7].GetDecimal())).ShouldBe([("BATCH", "RPT-MB-B1", 1800.00m), ("FAILED_PAYOUT", "RPT-MB-OUT1", 900.00m)]);

        var exceptions = (await Run("money-batch-reader", "RECON_EXCEPTIONS", new { type = "RPT-MB-UNMATCH" })).GetProperty("rows").EnumerateArray().ToList();
        exceptions.Count.ShouldBe(1, "only the outstanding one");
        (exceptions[0][1].GetString(), exceptions[0][5].GetString(), exceptions[0][6].GetDecimal()).ShouldBe(("OPEN", "ZAR", 900.00m), "the currency from its payment");
    }

    [Fact]
    public async Task AReaderScopedToAProduct_SeesNoPayments_F103()
    {
        var scoped = await fixture.Database.UserWithPermissions(Tenant, "money-batch-scoped");
        await fixture.Database.AssignRole(Tenant, scoped, _role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['RPT-MB-P'] WHERE tenant_id = @t AND user_id = @u", ("t", Tenant), ("u", scoped));
        foreach (var code in new[] { "COLLECTIONS", "PAYOUTS", "RECON_EXCEPTIONS" })
        {
            (await Run("money-batch-scoped", code, new { })).GetProperty("rows").GetArrayLength().ShouldBe(0, code);
        }
    }
}
