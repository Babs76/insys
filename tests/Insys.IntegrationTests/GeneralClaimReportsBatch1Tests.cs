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
using System.Globalization;

namespace Insys.IntegrationTests;

/// <summary>
/// Reports batch 1, General's claims reports (Ade, 29 December 2026; RPT-001), through the reports framework: GENERAL_CLAIM_TAT (turnaround by status,
/// decision 1), GENERAL_CLAIM_STATUS (one row per status change, a first notification's number blank, decision 2) and GENERAL_PROV_LOAD (assessors and
/// repairers by party id, decision 4); their filters, totals and product scope (F103). The history is the database's own, written as the claims change.
/// </summary>
public sealed class GeneralClaimReportsBatch1Tests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private const string Reader = "general-batch1-reader";
    private const string Assessor = "b1b10000-0000-7000-8000-000000000a01", Repairer = "b1b10000-0000-7000-8000-000000000a02", OtherAssessor = "b1b10000-0000-7000-8000-000000000a03";
    private static readonly DateOnly Today = TestClock.Today;
    private InsysApiFactory _factory = null!;
    private string _role = "";

    private static int DaysSince(int year, int month, int day) => Today.DayNumber - new DateOnly(year, month, day).DayNumber;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("general-batch1-reports", async () =>
        {
            var role = await ReportsBatch1.Reader(fixture, Tenant, Reader, "GENERAL_CLAIM_TAT", "GENERAL_CLAIM_STATUS", "GENERAL_PROV_LOAD");
            // Each change stamps updated_at, and the status history trigger dates the change by it. 06:00 UTC is the same date in every test time zone.
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO general.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, product_code, product_version, rating_version,
                                            policyholder_party_id, status, period_start, period_end, currency, annual_premium, billing_account_ref, cover_starts_on)
                VALUES (@t, 'b1b10000-0000-7000-8000-00000000b001', 1, now(), 'seed', now(), 'seed', 'RPT-GT-POL', 'RPT-GT-A', 1, 1, gen_random_uuid(), 'IN_FORCE', DATE '2025-01-01',
                        DATE '2025-12-31', 'ZAR', 1200.00, gen_random_uuid(), 'ISSUE');
                INSERT INTO general.claim (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, policy_id, loss_date, notified_at, cause_code, peril_code,
                                           status, product_code, org_node_code)
                VALUES (@t, 'b1b10000-0000-7000-8000-00000000c001', 1, now(), 'seed', TIMESTAMPTZ '2025-01-10 06:00Z', 'seed', NULL, 'b1b10000-0000-7000-8000-00000000b001',
                        DATE '2025-01-05', TIMESTAMPTZ '2025-01-10 06:00Z', 'STORM', 'FLOOD', 'FIRST_NOTIFICATION', 'RPT-GT-A', 'RPT-GT-N'),
                       (@t, 'b1b10000-0000-7000-8000-00000000c002', 1, now(), 'seed', TIMESTAMPTZ '2025-01-15 06:00Z', 'seed', 'RPT-GT-C2', 'b1b10000-0000-7000-8000-00000000b001',
                        DATE '2025-01-14', TIMESTAMPTZ '2025-01-15 06:00Z', 'STORM', 'FLOOD', 'REGISTERED', 'RPT-GT-A', 'RPT-GT-N'),
                       (@t, 'b1b10000-0000-7000-8000-00000000c003', 1, now(), 'seed', TIMESTAMPTZ '2025-01-16 06:00Z', 'seed', NULL, 'b1b10000-0000-7000-8000-00000000b001',
                        DATE '2025-01-16', TIMESTAMPTZ '2025-01-16 06:00Z', 'STORM', 'FLOOD', 'FIRST_NOTIFICATION', 'RPT-GT-B', 'RPT-GT-N'),
                       (@t, 'b1b10000-0000-7000-8000-00000000c004', 1, now(), 'seed', TIMESTAMPTZ '2024-12-01 06:00Z', 'seed', 'RPT-GT-C4', 'b1b10000-0000-7000-8000-00000000b001',
                        DATE '2024-11-30', TIMESTAMPTZ '2024-12-01 06:00Z', 'STORM', 'FLOOD', 'REGISTERED', 'RPT-GT-A', 'RPT-GT-N');
                UPDATE general.claim SET status = 'REGISTERED', claim_number = 'RPT-GT-C1', updated_at = TIMESTAMPTZ '2025-01-12 06:00Z' WHERE tenant_id = @t AND id = 'b1b10000-0000-7000-8000-00000000c001';
                UPDATE general.claim SET status = 'UNDER_ASSESSMENT', updated_at = TIMESTAMPTZ '2025-01-18 06:00Z' WHERE tenant_id = @t AND id = 'b1b10000-0000-7000-8000-00000000c002';
                UPDATE general.claim SET status = 'UNDER_ASSESSMENT', updated_at = TIMESTAMPTZ '2025-01-20 06:00Z' WHERE tenant_id = @t AND id = 'b1b10000-0000-7000-8000-00000000c001';
                UPDATE general.claim SET status = 'APPROVED', decision_code = 'PAY', decision_rationale = 'Covered', decision_outcome = 'APPROVED',
                                         updated_at = TIMESTAMPTZ '2025-02-01 06:00Z' WHERE tenant_id = @t AND id = 'b1b10000-0000-7000-8000-00000000c001';
                INSERT INTO general.loss_assessment (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_id, assessor_party_id, status, currency,
                                                     assessed_amount, excess_applied, assessed_at)
                VALUES (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2025-03-01 06:00Z', 'seed', TIMESTAMPTZ '2025-03-01 06:00Z', 'seed', 'b1b10000-0000-7000-8000-00000000c001', @a,
                        'IN_PROGRESS', 'ZAR', NULL, NULL, NULL),
                       (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2025-03-10 06:00Z', 'seed', TIMESTAMPTZ '2025-03-12 06:00Z', 'seed', 'b1b10000-0000-7000-8000-00000000c002', @a,
                        'REPORTED', 'ZAR', 400.00, 0, TIMESTAMPTZ '2025-03-12 06:00Z'),
                       (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2025-02-01 06:00Z', 'seed', TIMESTAMPTZ '2025-04-05 06:00Z', 'seed', 'b1b10000-0000-7000-8000-00000000c001', @a,
                        'ACCEPTED', 'ZAR', 300.00, 0, TIMESTAMPTZ '2025-04-01 06:00Z'),
                       (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2025-03-20 06:00Z', 'seed', TIMESTAMPTZ '2025-03-20 06:00Z', 'seed', 'b1b10000-0000-7000-8000-00000000c003', @o,
                        'ASSIGNED', 'ZAR', NULL, NULL, NULL);
                INSERT INTO general.repair_estimate (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_id, repairer_party_id, amount, status)
                VALUES (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2025-03-15 06:00Z', 'seed', TIMESTAMPTZ '2025-03-15 06:00Z', 'seed', 'b1b10000-0000-7000-8000-00000000c001', @r, 1000.00, 'SUBMITTED'),
                       (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2025-03-16 06:00Z', 'seed', TIMESTAMPTZ '2025-04-10 06:00Z', 'seed', 'b1b10000-0000-7000-8000-00000000c002', @r, 800.00, 'ACCEPTED'),
                       (@t, gen_random_uuid(), 1, TIMESTAMPTZ '2025-03-17 06:00Z', 'seed', TIMESTAMPTZ '2025-04-11 06:00Z', 'seed', 'b1b10000-0000-7000-8000-00000000c002', @r, 50.00, 'REJECTED');
                """, ("t", Tenant), ("a", Guid.Parse(Assessor)), ("r", Guid.Parse(Repairer)), ("o", Guid.Parse(OtherAssessor)));
            return role;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<System.Text.Json.JsonElement> Run(string code, object parameters, string user = Reader) => ReportsBatch1.Run(_factory, Tenant, user, code, parameters);

    private static string Average(int a, int b) => Math.Round((a + b) / 2m, 1, MidpointRounding.AwayFromZero).ToString("0.0", CultureInfo.InvariantCulture);

    [Fact]
    public async Task Turnaround_CountsTheClaimsNotifiedInThePeriodThatEnteredEachStatus_WithTheirDaysInIt_RPT001()
    {
        var result = await Run("GENERAL_CLAIM_TAT", new { notifiedFrom = "2025-01-01", notifiedTo = "2025-01-31", product = "RPT-GT-A" });
        int assessing = DaysSince(2025, 1, 18), approved = DaysSince(2025, 2, 1);
        ReportsBatch1.Rows(result, "RPT-GT-", 1).ShouldBe([
            "FIRST_NOTIFICATION|RPT-GT-A|RPT-GT-N|1|0|2.0|2",
            "REGISTERED|RPT-GT-A|RPT-GT-N|2|0|5.5|8",
            $"UNDER_ASSESSMENT|RPT-GT-A|RPT-GT-N|2|1|{Average(12, assessing)}|{Math.Max(12, assessing)}",
            $"APPROVED|RPT-GT-A|RPT-GT-N|1|1|{approved}.0|{approved}",
        ], "in the statuses' order; a claim still in a status counts to the business date; the claim notified in December is outside the period");
        ReportsBatch1.Sum(result, "claims")[""].ShouldBe(6m);
    }

    [Fact]
    public async Task Turnaround_ForAProductScopedReader_IsOnlyTheirProducts_F103()
    {
        await ReportsBatch1.Scoped(fixture, Tenant, "general-batch1-tat-scoped", _role, ["RPT-GT-B"], null);
        ReportsBatch1.Rows(await Run("GENERAL_CLAIM_TAT", new { notifiedFrom = "2025-01-01", notifiedTo = "2025-01-31" }, "general-batch1-tat-scoped"), "RPT-GT-", 1)
            .ShouldBe([$"FIRST_NOTIFICATION|RPT-GT-B|RPT-GT-N|1|1|{DaysSince(2025, 1, 16)}.0|{DaysSince(2025, 1, 16)}"]);
    }

    [Fact]
    public async Task StatusRegister_ListsEachChangeInThePeriod_WithTheDaysInThePreviousStatus_AndAFirstNotificationsNumberBlank_RPT001()
    {
        var result = await Run("GENERAL_CLAIM_STATUS", new { changedFrom = "2025-01-01", changedTo = "2025-01-31" });
        const string c1 = "RPT-GT-C1|RPT-GT-A|RPT-GT-N|2025-01-05|2025-01-10|APPROVED", c2 = "RPT-GT-C2|RPT-GT-A|RPT-GT-N|2025-01-14|2025-01-15|UNDER_ASSESSMENT";
        ReportsBatch1.Rows(result, "RPT-GT-", 1).ShouldBe([
            $"{c1}|-|FIRST_NOTIFICATION|2025-01-10|-|APPROVED",
            $"{c1}|FIRST_NOTIFICATION|REGISTERED|2025-01-12|2|APPROVED",
            $"{c2}|-|REGISTERED|2025-01-15|-|-",
            "-|RPT-GT-B|RPT-GT-N|2025-01-16|2025-01-16|FIRST_NOTIFICATION|-|FIRST_NOTIFICATION|2025-01-16|-|-",
            $"{c2}|REGISTERED|UNDER_ASSESSMENT|2025-01-18|3|-",
            $"{c1}|REGISTERED|UNDER_ASSESSMENT|2025-01-20|8|APPROVED",
        ], "in the order of the changes; the approval on 1 February is outside the period (decision 2: a first notification shows, its number blank)");
        var assessing = await Run("GENERAL_CLAIM_STATUS", new { changedFrom = "2025-01-01", changedTo = "2025-02-28", status = "UNDER_ASSESSMENT", product = "RPT-GT-A" });
        ReportsBatch1.Rows(assessing, "RPT-GT-", 1).Select(r => r.Split('|')[0]).ShouldBe(["RPT-GT-C2", "RPT-GT-C1"]);
        ReportsBatch1.Count(assessing, "toStatus").ShouldBe(2m);
    }

    [Fact]
    public async Task StatusRegister_ForAProductScopedReader_IsOnlyTheirProducts_F103()
    {
        await ReportsBatch1.Scoped(fixture, Tenant, "general-batch1-status-scoped", _role, ["RPT-GT-B"], null);
        ReportsBatch1.Rows(await Run("GENERAL_CLAIM_STATUS", new { changedFrom = "2025-01-01", changedTo = "2025-01-31" }, "general-batch1-status-scoped"), "RPT-GT-", 1)
            .Select(r => r.Split('|')[1]).ShouldBe(["RPT-GT-B"]);
    }

    [Fact]
    public async Task ProviderWorkload_CountsOpenAndCompletedJobs_PerAssessorAndRepairer_WithTheOpenAmount_RPT001()
    {
        var result = await Run("GENERAL_PROV_LOAD", new { completedFrom = "2025-04-01", completedTo = "2025-04-30", product = "RPT-GT-A" });
        ReportsBatch1.Rows(result, "b1b10000-").ShouldBe([
            $"{Assessor}|ASSESSOR|2|1|{DaysSince(2025, 3, 1)}|ZAR|400.00",
            $"{Repairer}|REPAIRER|1|1|{DaysSince(2025, 3, 15)}|ZAR|1000.00",
        ], "open: assessments not yet accepted and estimates not decided; completed: accepted in the period; a rejected estimate is neither");
        ReportsBatch1.Sum(result, "open")[""].ShouldBe(3m);
        ReportsBatch1.Sum(result, "completed")[""].ShouldBe(2m);
        ReportsBatch1.Sum(result, "openAmount").ShouldBe(new Dictionary<string, decimal> { ["ZAR"] = 1400.00m });
        ReportsBatch1.Rows(await Run("GENERAL_PROV_LOAD", new { kind = "REPAIRER", completedFrom = "2025-05-01", completedTo = "2025-05-31", product = "RPT-GT-A" }), "b1b10000-")
            .ShouldBe([$"{Repairer}|REPAIRER|1|0|{DaysSince(2025, 3, 15)}|ZAR|1000.00"]);
    }

    [Fact]
    public async Task ProviderWorkload_ForAProductScopedReader_IsOnlyTheirProducts_F103()
    {
        await ReportsBatch1.Scoped(fixture, Tenant, "general-batch1-load-scoped", _role, ["RPT-GT-B"], null);
        ReportsBatch1.Rows(await Run("GENERAL_PROV_LOAD", new { }, "general-batch1-load-scoped"), "b1b10000-")
            .ShouldBe([$"{OtherAssessor}|ASSESSOR|1|0|{DaysSince(2025, 3, 20)}|ZAR|0"]);
    }
}
