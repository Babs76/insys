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
/// The Finance, Reinsurance and Analytics batches (Ade, 28 November 2026), through the reports framework: report 27 journals and posting exceptions
/// (never the error text), 19 reinsurance recoveries, 29 cessions by treaty and period (none superseded), 31 the loss ratio (incurred over written).
/// </summary>
public sealed class LedgerTreatyLossReportsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        await fixture.Shared("ledger-treaty-loss-reports", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "ledger-batch-reader"), role);
            var superseded = Guid.NewGuid();
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                SELECT @t, c, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', c, c, ARRAY[@r], false FROM unnest(ARRAY['JOURNALS', 'RE_RECOVERIES', 'RE_CESSIONS', 'LOSS_RATIO']) c;
                INSERT INTO finance.journal (tenant_id, id, created_at, created_by, journal_number, accounting_date, period_code, source_event_id, source_domain, status, posted_at)
                VALUES (@t, 'eeee0000-0000-7000-8000-00000000f001', now(), 'seed', 'RPT-LT-J1', DATE '2026-06-10', '2026-06', gen_random_uuid(), 'RPT-LT-SRC', 'POSTED', now()),
                       (@t, 'eeee0000-0000-7000-8000-00000000f002', now(), 'seed', 'RPT-LT-J2', DATE '2026-06-12', '2026-06', gen_random_uuid(), 'RPT-LT-SRC', 'POSTED', now());
                INSERT INTO finance.subledger_entry (tenant_id, id, created_at, created_by, journal_id, line_no, account_code, debit, credit, currency, base_amount,
                                                     accounting_date, transaction_date, business_ref_type, business_ref_id, posting_rule_code, posting_rule_version)
                SELECT @t, gen_random_uuid(), now(), 'seed', j.id, l.n, l.account, l.debit, l.credit, 'ZAR', 10.00, j.d, j.d, 'INVOICE', gen_random_uuid(), 'PR', 1
                FROM (VALUES ('eeee0000-0000-7000-8000-00000000f001'::uuid, DATE '2026-06-10'), ('eeee0000-0000-7000-8000-00000000f002'::uuid, DATE '2026-06-12')) j(id, d)
                CROSS JOIN (VALUES (1::smallint, '1000', 10.00, 0.00), (2::smallint, '2000', 0.00, 10.00)) l(n, account, debit, credit);
                INSERT INTO finance.posting_exception (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, source_event_id, event_type, error, status)
                VALUES (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2026-06-15 10:00Z', 'seed', now(), 'seed', gen_random_uuid(), 'RPT-LT-EVENT', 'SECRET-ERROR-TEXT', 'OPEN');
                INSERT INTO reinsurance.recovery (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, treaty_code, recoverable, currency, status, source_domain)
                VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', 'RPT-LT-CL1', 'RPT-LT-TRT', 4000.00, 'ZAR', 'BILLED', 'GENERAL');
                INSERT INTO reinsurance.cession (tenant_id, id, created_at, created_by, treaty_code, source_type, source_id, period_start, period_end, ceded_sum_insured, ceded_premium, currency,
                                                 rule_code, rule_version, calculated_at, gross_sum_insured, gross_premium, supersedes_id)
                VALUES (@t, @s, now(), 'seed', 'RPT-LT-TRT', 'POLICY', gen_random_uuid(), DATE '2026-01-01', DATE '2026-12-31', 999.00, 99.00, 'ZAR', 'R', 1, now(), 999.00, 99.00, NULL),
                       (@t, gen_random_uuid(), now(), 'seed', 'RPT-LT-TRT', 'POLICY', gen_random_uuid(), DATE '2026-01-01', DATE '2026-12-31', 500000.00, 1000.00, 'ZAR', 'R', 1, now(), 1000000.00, 2000.00, @s);
                INSERT INTO analytics.fact_claims_incurred (tenant_id, refreshed_at, month_key, product_code, cause_code, claim_count, incurred, currency, branch_code)
                VALUES (@t, now(), '2026-05', 'RPT-LT-P', 'FIRE', 1, 300.00, 'ZAR', 'B1');
                INSERT INTO analytics.fact_written_premium (tenant_id, refreshed_at, date_key, product_code, channel_code, branch_code, policy_count, written_premium, currency)
                VALUES (@t, now(), DATE '2026-05-03', 'RPT-LT-P', 'BRANCH', 'B1', 2, 1200.00, 'ZAR');
                """, ("t", Tenant), ("r", role), ("s", superseded));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<JsonElement> Run(string code, object parameters)
    {
        var client = _factory.ClientFor(Tenant, "ledger-batch-reader");
        var run = await client.Send(HttpMethod.Post, $"/api/v1/reports/{code}/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    [Fact]
    public async Task Journals_CountByPeriodAndSource_AndExceptionsNeverShowTheirError_Report27()
    {
        var result = await Run("JOURNALS", new { period = "2026-06" });
        var rows = result.GetProperty("rows").EnumerateArray().Where(r => r[3].GetString()!.StartsWith("RPT-LT-", StringComparison.Ordinal)).ToList();
        rows.Select(r => (r[0].GetString(), r[2].GetString(), r[3].GetString(), r[4].GetInt32())).ShouldBe([("JOURNAL", "POSTED", "RPT-LT-SRC", 2), ("POSTING_EXCEPTION", "OPEN", "RPT-LT-EVENT", 1)]);
        result.GetRawText().ShouldNotContain("SECRET-ERROR-TEXT", Case.Sensitive);
    }

    [Fact]
    public async Task ReinsuranceRecoveriesAndCessions_ShowTheTreatysFigures_NoneSuperseded_Reports19And29()
    {
        var recovery = (await Run("RE_RECOVERIES", new { treaty = "RPT-LT-TRT" })).GetProperty("rows").EnumerateArray().Single();
        (recovery[0].GetString(), recovery[1].GetString(), recovery[3].GetString(), recovery[5].GetDecimal()).ShouldBe(("RPT-LT-CL1", "GENERAL", "BILLED", 4000.00m));
        var cession = (await Run("RE_CESSIONS", new { treaty = "RPT-LT-TRT" })).GetProperty("rows").EnumerateArray().Single();
        (cession[4].GetInt32(), cession[5].GetDecimal(), cession[6].GetDecimal(), cession[8].GetDecimal()).ShouldBe((1, 1000000.00m, 500000.00m, 1000.00m), "the superseded cession isn't counted");
    }

    [Fact]
    public async Task TheLossRatio_IsIncurredOverWritten_ByMonthAndProduct_Report31()
    {
        var row = (await Run("LOSS_RATIO", new { fromMonth = "2026-05", toMonth = "2026-05" })).GetProperty("rows").EnumerateArray().Single(r => r[1].GetString() == "RPT-LT-P");
        (row[0].GetString(), row[3].GetDecimal(), row[4].GetDecimal(), row[5].GetDecimal()).ShouldBe(("2026-05", 300.00m, 1200.00m, 0.25m));
    }
}
