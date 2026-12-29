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
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.Compliance.Application;
using Insys.Compliance.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// The reports framework (Ade, 28 November 2026): one contract for every report the modules declare. GET /reports lists what the tenant's
/// catalogue gives the caller's roles; a run is synchronous with an Idempotency-Key, refused above the row cap; its rows are read in pages
/// with totals per currency, by its requester only; its CSV export is audited and follows the catalogue; branch and product scope (F103)
/// applies to every run.
/// </summary>
/// <summary>Every report the modules declare, in code order: a new report adds its code here, so the list can't drift.</summary>
public static class ReportCodes
{
    public static readonly string[] All = ["ARREARS_AGEING", "BROKER_COMMISSION", "CASH_MOVEMENTS", "CLAIMS_INCURRED", "CLAIMS_REGISTER", "CLAIM_RESERVE_MOVES", "COLLECTIONS", "FRAUD_CASES", "GENERAL_ACCUMULATION", "GENERAL_ASSESSMENTS", "GENERAL_CLAIM_STATUS", "GENERAL_CLAIM_TAT", "GENERAL_CONVERSION", "GENERAL_OPEN_CLAIMS", "GENERAL_POLICIES", "GENERAL_PROV_LOAD", "HEALTH_CARE_MGMT", "HEALTH_CLAIMS_PAID", "HEALTH_MEMBERSHIPS", "HEALTH_PREAUTHS", "HEALTH_PROVIDER_PAY", "INTERMEDIARY_COMM", "JOURNALS", "LIFE_CLAIMS", "LIFE_GROUP_SCHEMES", "LIFE_NEW_BUSINESS", "LIFE_POLICIES", "LIFE_POLICY_LOANS", "LOSS_RATIO", "PAYOUTS", "RECON_EXCEPTIONS", "REFUNDS", "RENEWALS", "RE_CESSIONS", "RE_FAC_OUTWARD", "RE_RECOVERIES", "RE_RISK_PROFILE", "SALES_CONVERSION", "SALES_PIPELINE", "TRIAL_BALANCE", "WRITTEN_PREMIUM"];
}

public sealed class ReportsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantB;
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly string Month = Today.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
    private InsysApiFactory _factory = null!;
    private HttpClient _analyst = null!;
    private Guid _analystId;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        // One role for the class (each test runs this set-up): the catalogue names it, and the analyst holds it once.
        _role = await fixture.Shared("reports-role", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate, CompliancePermissions.ReportExport);
            var analyst = await fixture.Database.UserWithPermissions(Tenant, "reports-analyst");
            await fixture.Database.AssignRole(Tenant, analyst, role);
            return role;
        });
        _analystId = await fixture.Database.UserWithPermissions(Tenant, "reports-analyst");
        _analyst = _factory.ClientFor(Tenant, "reports-analyst");
        await Catalogue("WRITTEN_PREMIUM", true);
        await Catalogue("CLAIMS_INCURRED", false);
        await Catalogue("RENEWALS", false);
        await Catalogue("TRIAL_BALANCE", true);
        await fixture.Database.ExecuteAsOwner("""
            DELETE FROM analytics.fact_written_premium WHERE tenant_id = @t AND product_code LIKE 'RPT-%';
            INSERT INTO analytics.fact_written_premium (tenant_id, refreshed_at, date_key, product_code, channel_code, branch_code, policy_count, written_premium, currency)
            VALUES (@t, now(), @d, 'RPT-A', 'DIRECT', 'ALL', 2, 100.00, 'ZAR'), (@t, now(), @d, 'RPT-A', 'BROKER', 'ALL', 1, 50.50, 'ZAR'),
                   (@t, now(), @d, 'RPT-B', 'DIRECT', 'ALL', 1, 30.00, 'USD');
            """, ("t", Tenant), ("d", Today));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task Catalogue(string code, bool export) => fixture.Database.ExecuteAsOwner("""
        INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
        VALUES (@t, @c, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', @c, @c, ARRAY[@r], @e) ON CONFLICT DO NOTHING
        """, ("t", Tenant), ("c", code), ("r", _role), ("e", export));

    private async Task<Guid> Run(HttpClient client, string code, object? parameters = null)
    {
        var response = await client.Send(HttpMethod.Post, $"/api/v1/reports/{code}/runs", new { parameters }, idempotent: true);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Json()).GetProperty("id").GetGuid();
    }

    private object Months => new { fromMonth = Month, toMonth = Month };

    [Fact]
    public async Task TheList_ShowsTheReportsTheCatalogueGivesYourRoles_WithParametersColumnsAndTotals()
    {
        var reports = (await (await _analyst.GetAsync("/api/v1/reports")).Json()).EnumerateArray().ToDictionary(r => r.GetProperty("code").GetString()!);
        reports.Keys.Order().ShouldBe(["CLAIMS_INCURRED", "RENEWALS", "TRIAL_BALANCE", "WRITTEN_PREMIUM"]);
        var premium = reports["WRITTEN_PREMIUM"];
        (premium.GetProperty("exportAllowed").GetBoolean(), premium.GetProperty("coverage").GetString(), premium.GetProperty("rowCap").GetInt32())
            .ShouldBe((true, "General and Life only", 10_000));
        var from = premium.GetProperty("parameters").EnumerateArray().First();
        (from.GetProperty("name").GetString(), from.GetProperty("kind").GetString(), from.GetProperty("default").GetString()).ShouldBe(("fromMonth", "MONTH", $"{Today.Year}-01"));
        var money = premium.GetProperty("columns").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "writtenPremium");
        (money.GetProperty("kind").GetString(), money.GetProperty("currencyColumn").GetString()).ShouldBe(("MONEY", "currency"));
        reports["CLAIMS_INCURRED"].GetProperty("exportAllowed").GetBoolean().ShouldBeFalse();

        // A user whose roles the catalogue doesn't name sees none of them.
        await fixture.Database.UserWithPermissions(Tenant, "reports-outsider", CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
        var outsider = _factory.ClientFor(Tenant, "reports-outsider");
        (await (await outsider.GetAsync("/api/v1/reports")).Json()).GetArrayLength().ShouldBe(0);
        (await (await outsider.Send(HttpMethod.Post, "/api/v1/reports/WRITTEN_PREMIUM/runs", new { }, idempotent: true)).Code()).ShouldBe("REPORT_NOT_ALLOWED");
    }

    /// <summary>
    /// French plan 3b (Ade, 2 December 2026): a report's name comes from its catalogue row's labels in the request's language, where the tenant has
    /// that language; an English request, or a report with no label in that language, keeps the report's own English name, unchanged.
    /// </summary>
    [Fact]
    public async Task AReportsName_IsInTheRequestsLanguage_FromTheCatalogueLabels_AndEnglishIsUnchanged()
    {
        foreach (var (code, name) in new[] { ("en", "English"), ("fr", "French") })
        {
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO refdata.ref_languages (tenant_id, code, version, effective_from, record_status, created_by, name)
                VALUES (NULL, @c, 1, DATE '2026-01-01', 'ACTIVE', 'seed', @n) ON CONFLICT DO NOTHING
                """, ("c", code), ("n", name));
        }

        await fixture.Database.SeedStatic(Tenant, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE-FR", Today.AddDays(-30), ("tenant", "B"), ("base_currency", "XOF"),
            ("languages", new[] { "en", "fr" }), ("default_language", "en"), ("time_zone", "Africa/Dakar"), ("country", "SN"));
        await fixture.Database.CorrectAsOwnerPastTheGuard("""
            UPDATE reporting.cfg_report_catalogue_and_access_rules SET labels = '{"fr": "Renouvellements et fidélisation"}'::jsonb
             WHERE tenant_id = @t AND report_code = 'RENEWALS'
            """, ("t", Tenant));

        async Task<Dictionary<string, string>> Names(string language)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/reports");
            request.Headers.TryAddWithoutValidation("Accept-Language", language);
            var response = await _analyst.SendAsync(request);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Json()).EnumerateArray().ToDictionary(r => r.GetProperty("code").GetString()!, r => r.GetProperty("name").GetString()!);
        }

        var english = await Names("en");
        english["RENEWALS"].ShouldBe("Renewals and retention");
        var french = await Names("fr");
        french["RENEWALS"].ShouldBe("Renouvellements et fidélisation");
        french["TRIAL_BALANCE"].ShouldBe(english["TRIAL_BALANCE"], "no French label: the report's own English name");
    }

    [Fact]
    public async Task ARun_NeedsAnIdempotencyKey_TotalsMoneyPerCurrency_PagesItsRows_AndIsReadOnlyByWhoRanIt()
    {
        (await (await _analyst.Send(HttpMethod.Post, "/api/v1/reports/WRITTEN_PREMIUM/runs", new { parameters = Months })).Code()).ShouldBe("IDEMPOTENCY_KEY_REQUIRED");
        var key = Guid.CreateVersion7().ToString();
        HttpRequestMessage Keyed()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/reports/WRITTEN_PREMIUM/runs") { Content = System.Net.Http.Json.JsonContent.Create(new { parameters = Months }) };
            request.Headers.Add("Idempotency-Key", key);
            return request;
        }

        var first = await (await _analyst.SendAsync(Keyed())).Json();
        (await (await _analyst.SendAsync(Keyed())).Json()).GetProperty("id").GetGuid().ShouldBe(first.GetProperty("id").GetGuid(), "a retry with the same key is the same run");
        first.GetProperty("rowCount").GetInt64().ShouldBe(3);
        var run = first.GetProperty("id").GetGuid();

        var page = await (await _analyst.GetAsync($"/api/v1/reports/runs/{run}?offset=1&limit=1")).Json();
        (page.GetProperty("offset").GetInt32(), page.GetProperty("limit").GetInt32(), page.GetProperty("rows").GetArrayLength()).ShouldBe((1, 1, 1));
        var totals = page.GetProperty("totals").EnumerateArray().Where(t => t.GetProperty("column").GetString() == "writtenPremium")
            .ToDictionary(t => t.GetProperty("currency").GetString()!, t => t.GetProperty("value").GetDecimal());
        totals.ShouldBe(new Dictionary<string, decimal> { ["USD"] = 30.00m, ["ZAR"] = 150.50m }, "per currency, never summed across, and over all rows, not the page");
        page.GetProperty("totals").EnumerateArray().Single(t => t.GetProperty("column").GetString() == "policies").GetProperty("value").GetDecimal().ShouldBe(4m);
        page.GetProperty("run").GetProperty("parameters").GetProperty("toMonth").GetString().ShouldBe(Month);

        // Your past runs list it; someone else can't read it (404), nor see it among theirs.
        (await (await _analyst.GetAsync("/api/v1/reports/runs?reportCode=WRITTEN_PREMIUM")).Json()).EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ShouldContain(run);
        await fixture.Database.UserWithPermissions(Tenant, "reports-other", CompliancePermissions.ReportRead);
        var other = _factory.ClientFor(Tenant, "reports-other");
        (await other.GetAsync($"/api/v1/reports/runs/{run}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await (await other.GetAsync("/api/v1/reports/runs")).Json()).GetArrayLength().ShouldBe(0);
        (await (await _analyst.GetAsync($"/api/v1/reports/runs/{run}?limit=501")).Code()).ShouldBe("VALIDATION_FAILED");
    }

    [Fact]
    public async Task Parameters_AreCheckedAgainstTheReport_AndDefaultsComeFromTheBusinessDate()
    {
        (await (await _analyst.Send(HttpMethod.Post, "/api/v1/reports/WRITTEN_PREMIUM/runs", new { parameters = new { fromMonth = "2026-13" } }, idempotent: true)).Code())
            .ShouldBe("REPORT_PARAMETER_INVALID");
        (await (await _analyst.Send(HttpMethod.Post, "/api/v1/reports/WRITTEN_PREMIUM/runs", new { parameters = new { colour = "red" } }, idempotent: true)).Code())
            .ShouldBe("REPORT_PARAMETER_INVALID");
        (await _analyst.Send(HttpMethod.Post, "/api/v1/reports/NO_SUCH_REPORT/runs", new { }, idempotent: true)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var run = await Run(_analyst, "WRITTEN_PREMIUM");
        var parameters = (await (await _analyst.GetAsync($"/api/v1/reports/runs/{run}")).Json()).GetProperty("run").GetProperty("parameters");
        (parameters.GetProperty("fromMonth").GetString(), parameters.GetProperty("toMonth").GetString()).ShouldBe(($"{Today.Year}-01", Month));
    }

    [Fact]
    public async Task BranchAndProductScope_AppliesToEveryRun_AndTheLedgerOnlyToAnUnrestrictedCaller_F103()
    {
        // The analyst's own role, which the catalogue names, held by another user with its products limited to RPT-B.
        var scoped = await fixture.Database.UserWithPermissions(Tenant, "reports-scoped");
        await fixture.Database.AssignRole(Tenant, scoped, _role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['RPT-B'] WHERE tenant_id = @t AND user_id = @u", ("t", Tenant), ("u", scoped));
        var client = _factory.ClientFor(Tenant, "reports-scoped");
        var run = await Run(client, "WRITTEN_PREMIUM", Months);
        var rows = (await (await client.GetAsync($"/api/v1/reports/runs/{run}")).Json()).GetProperty("rows").EnumerateArray().ToList();
        rows.Select(r => r[1].GetString()).Distinct().ShouldBe(["RPT-B"]);
        var ledger = await Run(client, "TRIAL_BALANCE");
        (await (await client.GetAsync($"/api/v1/reports/runs/{ledger}")).Json()).GetProperty("run").GetProperty("rowCount").GetInt64().ShouldBe(0);
    }

    [Fact]
    public async Task TheExport_IsTheRunsCsv_Audited_AndOnlyWhereTheCatalogueAllowsIt()
    {
        var run = await Run(_analyst, "WRITTEN_PREMIUM", Months);
        var file = await _analyst.GetAsync($"/api/v1/reports/runs/{run}/export");
        file.StatusCode.ShouldBe(HttpStatusCode.OK);
        file.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        var lines = (await file.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines[0].ShouldBe("Month,Product,Branch,Channel,Policies written,Written premium,Currency");
        lines.Length.ShouldBe(4);

        var claims = await Run(_analyst, "CLAIMS_INCURRED", Months);
        (await (await _analyst.GetAsync($"/api/v1/reports/runs/{claims}/export")).Code()).ShouldBe("REPORT_NOT_ALLOWED");
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(concat_ws('|', target_id, outcome), ',' ORDER BY occurred_at) FROM audit.audit_event
            WHERE tenant_id = @t AND operation = 'ExportReport' AND target_id = ANY(@ids)
            """, ("t", Tenant), ("ids", new[] { run.ToString(), claims.ToString() }))).ShouldBe($"{run}|SUCCESS,{claims}|DENIED");
    }

    [Fact]
    public async Task TheExport_IsAlsoXlsxAndPdf_OfTheSameRun_AuditedWithItsFormat_RPT003()
    {
        var run = await Run(_analyst, "WRITTEN_PREMIUM", Months);
        (await _analyst.GetAsync($"/api/v1/reports/runs/{run}/export?format=Csv")).Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");

        var xlsx = await _analyst.GetAsync($"/api/v1/reports/runs/{run}/export?format=Xlsx");
        xlsx.StatusCode.ShouldBe(HttpStatusCode.OK);
        xlsx.Content.Headers.ContentType!.MediaType.ShouldBe("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        xlsx.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe($"WRITTEN_PREMIUM-{run:N}.xlsx");
        using (var workbook = new ClosedXML.Excel.XLWorkbook(new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync())))
        {
            var sheet = workbook.Worksheet("WRITTEN_PREMIUM");
            var header = sheet.CellsUsed().First(c => c.GetString() == "Month").Address.RowNumber;
            sheet.Row(header).CellsUsed().Select(c => c.GetString()).ShouldBe(["Month", "Product", "Branch", "Channel", "Policies written", "Written premium", "Currency"]);
            var rows = Enumerable.Range(header + 1, 3).Select(r => sheet.Row(r)).ToList();
            rows.Sum(r => r.Cell(6).GetValue<decimal>()).ShouldBe(180.50m, "the amounts are numbers");
            rows.Select(r => r.Cell(7).GetString()).Order().ShouldBe(["USD", "ZAR", "ZAR"]);
            var totals = sheet.CellsUsed().First(c => c.GetString() == "Totals").Address.RowNumber;
            Enumerable.Range(totals + 2, 3).Select(r => sheet.Row(r)).Where(r => r.Cell(1).GetString() == "Written premium")
                .Select(r => (r.Cell(3).GetString(), r.Cell(4).GetValue<decimal>())).ShouldBe([("USD", 30.00m), ("ZAR", 150.50m)]);
        }

        var pdf = await _analyst.GetAsync($"/api/v1/reports/runs/{run}/export?format=Pdf");
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        using (var document = UglyToad.PdfPig.PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync()))
        {
            document.NumberOfPages.ShouldBe(1);
            var text = document.GetPage(1).Text;
            foreach (var expected in new[] { "WRITTEN_PREMIUM", "Written premium", "150.50", "Page 1 of 1" })
            {
                text.ShouldContain(expected);
            }
        }

        (await _analyst.GetAsync($"/api/v1/reports/runs/{run}/export?format=Docx")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var claims = await Run(_analyst, "CLAIMS_INCURRED", Months);
        (await (await _analyst.GetAsync($"/api/v1/reports/runs/{claims}/export?format=Pdf")).Code()).ShouldBe("REPORT_NOT_ALLOWED", "the catalogue governs every format");
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(concat_ws('|', target_id, details->>'format', outcome), ',' ORDER BY occurred_at) FROM audit.audit_event
            WHERE tenant_id = @t AND operation = 'ExportReport' AND target_id = ANY(@ids)
            """, ("t", Tenant), ("ids", new[] { run.ToString(), claims.ToString() }))).ShouldBe($"{run}|CSV|SUCCESS,{run}|XLSX|SUCCESS,{run}|PDF|SUCCESS,{claims}|PDF|DENIED");
    }

    [Fact]
    public async Task ARunAboveTheRowCap_IsRefused_AndNothingIsKept()
    {
        var capped = await fixture.Host(new Dictionary<string, string?> { ["Reports:RowCap"] = "2", ["Identity:PermissionCache:AllowMultipleInstances"] = "true" });
        var client = capped.ClientFor(Tenant, "reports-analyst");
        var before = await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM reporting.report_run WHERE tenant_id = @t", ("t", Tenant));
        var refused = await client.Send(HttpMethod.Post, "/api/v1/reports/WRITTEN_PREMIUM/runs", new { parameters = Months }, idempotent: true);
        (await refused.Code()).ShouldBe("REPORT_TOO_LARGE");
        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM reporting.report_run WHERE tenant_id = @t", ("t", Tenant))).ShouldBe(before);
    }

    [Fact]
    public async Task EveryDeclaredReport_KeepsTheContractsRules_AndRunsWithItsDefaults()
    {
        using var scope = _factory.Services.CreateScope();
        var reports = scope.ServiceProvider.GetServices<IReport>().ToList();
        Should.NotThrow(() => ReportDescriptors.Check(reports.Select(r => r.Descriptor)));
        reports.Select(r => r.Descriptor.Code).Order().ShouldBe(ReportCodes.All);
        foreach (var code in new[] { "CLAIMS_INCURRED", "RENEWALS", "TRIAL_BALANCE" })
        {
            var run = await Run(_analyst, code);
            (await _analyst.GetAsync($"/api/v1/reports/runs/{run}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }
}
