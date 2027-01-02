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
using Insys.BuildingBlocks.Api.Functions;
using Insys.Identity.Api;
using Insys.Seed;
using Insys.Testing;

namespace Insys.IntegrationTests;

/// <summary>
/// OQ-230 item 10 (Ade, 2 January 2027): the SALES_OFFICER and SALES_MANAGER role templates, split as OQ-245 reads A-001 design note (b). The officer
/// works prospects, opportunities and tenders (SAL-001 to SAL-004, SAL-006) and reads targets, segments and campaigns; the manager also reassigns
/// (SAL-003), sets targets (SAL-007), defines segments and runs campaigns (SAL-009, SAL-010), keeps Sales configuration under maker-checker (SRS-002)
/// and runs the Sales reports (SAL-008). Each test that calls the API has a tenant of its own.
/// </summary>
public sealed class SalesRoleTemplateTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly string[] OfficerSales =
    [
        "SALES_CAMPAIGNS", "SALES_MARK_OPPORTUNITY_LOST", "SALES_OPPORTUNITIES", "SALES_OPPORTUNITY_CREATE", "SALES_OPPORTUNITY_QUOTE_LINK",
        "SALES_OPPORTUNITY_STAGE_UPDATE", "SALES_PROSPECTS", "SALES_PROSPECT_CREATE", "SALES_SEGMENTS", "SALES_TARGETS", "SALES_TENDERS", "SALES_TENDER_CREATE",
        "SALES_TENDER_OUTCOME_UPDATE", "SALES_TENDER_SCHEDULE_UPDATE",
    ];

    private static readonly string[] ManagerOnlySales =
    [
        "SALES_CAMPAIGN_CANCEL", "SALES_CAMPAIGN_CREATE", "SALES_CAMPAIGN_LAUNCH", "SALES_OPPORTUNITY_ASSIGN", "SALES_PROSPECT_ASSIGN", "SALES_SEGMENT_CREATE",
        "SALES_SEGMENT_UPDATE", "SALES_TARGET_CREATE", "SALES_TARGET_UPDATE",
    ];

    private static readonly string[] ProspectParties =
    [
        "PARTIES", "PARTY_ADD_ADDRESS", "PARTY_ADD_CONTACT_POINT", "PARTY_ASSIGN_ROLE", "PARTY_CONSENTS", "PARTY_GRANT_CONSENT", "PARTY_REGISTER_PARTY",
        "PARTY_SEARCH_PARTIES", "PARTY_UPDATE_INDIVIDUAL", "PARTY_UPDATE_ORGANISATION", "PARTY_WITHDRAW_CONSENT",
    ];

    private static readonly string[] Inbox = ["WORKFLOW_APPROVALS", "WORKFLOW_APPROVE", "WORKFLOW_REJECT"];

    private static readonly string[] Reports = ["REPORTS", "REPORTS_EXPORT", "REPORTS_RUN"];

    private static IReadOnlyList<FunctionDeclaration> Expand(string code) =>
        RoleTemplates.Expand(RoleTemplates.All.Single(t => t.Code == code), FunctionRegistry.All());

    /// <summary>A template's functions less every staff template's own work (DE-025, DE-044).</summary>
    private static string[] Own(string code) =>
        [.. Expand(code).Where(f => f.ProcessArea != ProcessAreas.MyWork).Select(f => f.Code).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task EachSalesTemplate_HoldsExactlyItsFunctions_SAL001_SAL003_SAL007_SAL008_SAL010_OQ230()
    {
        await fixture.Host();
        var catalogue = FunctionRegistry.All();
        var sales = catalogue.Where(f => f.Function.SubDomain == "SALES" && f.Function.Kind != FunctionKind.Job).Select(f => f.Function.Code).ToHashSet(StringComparer.Ordinal);
        sales.SetEquals([.. OfficerSales, .. ManagerOnlySales]).ShouldBeTrue("every human Sales function is the officer's or the manager's alone");
        RoleTemplates.SalesManagerOnly.Order(StringComparer.Ordinal).ShouldBe(ManagerOnlySales);

        Own("SALES_OFFICER").ShouldBe([.. OfficerSales.Concat(ProspectParties).Order(StringComparer.Ordinal)]);
        var configSales = catalogue.Where(f => f.Function.SubDomain == "CONFIG_SALES" && f.Function.Kind != FunctionKind.Job).Select(f => f.Function.Code);
        configSales.ShouldBe(["SD_SALES_APPROVE", "SD_SALES_MAINTAIN", "SD_SALES_VIEW"], ignoreOrder: true);
        Own("SALES_MANAGER").ShouldBe([.. OfficerSales.Concat(ManagerOnlySales).Concat(ProspectParties).Concat(configSales).Concat(Inbox).Concat(Reports)
            .Append(RoleTemplates.ChangeRequestsScreen).Order(StringComparer.Ordinal)]);

        // Nothing either holds is privileged, so assigning either role needs no PRIVILEGED_ROLE approval; Sales raises no Workflow approval of its own.
        var privileged = RoleTemplates.PrivilegedCodes(catalogue);
        Expand("SALES_MANAGER").Concat(Expand("SALES_OFFICER")).Where(f => privileged.Contains(f.Code)).ShouldBeEmpty();
        RoleTemplates.All.Single(t => t.Code == "SALES_MANAGER").Approves.ShouldBe(["STATIC_DATA_T1", "STATIC_DATA_T2"]);
        RoleTemplates.All.Single(t => t.Code == "SALES_OFFICER").Approves.ShouldBeNull();
    }

    [Fact]
    public async Task ASalesOfficer_CannotReassignSetTargetsDefineSegmentsOrRunCampaigns_TheManagersFunctions_SAL003_SAL007_SAL009_SAL010()
    {
        var factory = await fixture.Host();
        var (tenant, suffix) = await NewTenant();
        await fixture.Database.UserWithFunctions(tenant, $"officer-{suffix}", [.. Expand("SALES_OFFICER").Select(f => f.Code)]);
        await fixture.Database.UserWithFunctions(tenant, $"manager-{suffix}", [.. Expand("SALES_MANAGER").Select(f => f.Code)]);
        var officer = factory.ClientFor(tenant, $"officer-{suffix}");
        var manager = factory.ClientFor(tenant, $"manager-{suffix}");
        var id = Guid.CreateVersion7();
        var owner = new { ownerUserId = Guid.CreateVersion7() };
        (string Route, object? Body)[] managerOnly =
        [
            ($"/api/v1/sales/prospects/{id}/assign", owner), ($"/api/v1/sales/opportunities/{id}/assign", owner), ("/api/v1/sales/targets", new { }),
            ($"/api/v1/sales/targets/{id}/amount", new { }), ("/api/v1/sales/segments", new { }), ($"/api/v1/sales/segments/{id}/criteria", new { }),
            ("/api/v1/sales/campaigns", new { }), ($"/api/v1/sales/campaigns/{id}/launch", null), ($"/api/v1/sales/campaigns/{id}/cancel", null),
        ];
        foreach (var (route, body) in managerOnly)
        {
            var refused = await officer.Send(HttpMethod.Post, route, body, idempotent: true, ifMatch: "\"1\"");
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{route}: {await refused.Content.ReadAsStringAsync()}");
            var allowed = await manager.Send(HttpMethod.Post, route, body, idempotent: true, ifMatch: "\"1\"");
            allowed.StatusCode.ShouldNotBe(HttpStatusCode.Forbidden, $"{route}: {await allowed.Content.ReadAsStringAsync()}");
        }

        // The officer still reads what it doesn't change.
        foreach (var route in new[] { "/api/v1/sales/prospects", "/api/v1/sales/opportunities", "/api/v1/sales/tenders", "/api/v1/sales/targets", "/api/v1/sales/segments", "/api/v1/sales/campaigns" })
        {
            var read = await officer.GetAsync(route);
            read.StatusCode.ShouldBe(HttpStatusCode.OK, $"{route}: {await read.Content.ReadAsStringAsync()}");
        }

        // Nor does it maintain Sales configuration.
        var team = await officer.Send(HttpMethod.Post, Teams, new { code = "NO_TEAM", teamCode = "NO_TEAM", name = "Not the officer's", changeReason = "Test" }, idempotent: true);
        team.StatusCode.ShouldBe(HttpStatusCode.Forbidden, await team.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TheSalesReports_AreTheSalesManagers_InTheSampleCatalogue_AndListedToIt_NotToTheOfficer_SAL008_RPT001()
    {
        foreach (var code in new[] { "SALES_PIPELINE", "SALES_CONVERSION" })
        {
            var entry = OftzaSeed.ReportCatalogue.Single(r => r.Code == code);
            entry.Roles.ShouldContain("SALES_MANAGER", code);
            entry.Roles.ShouldNotContain("SALES_OFFICER", code);
            entry.Roles.ShouldContain("OPERATIONS_ANALYST", $"{code}: the operations roles keep it (decision 9)");
        }

        var factory = await fixture.Host();
        var (tenant, suffix) = await NewTenant();
        var db = fixture.Database;
        foreach (var template in new[] { "SALES_MANAGER", "SALES_OFFICER" })
        {
            await db.ExecuteAsOwner("""
                INSERT INTO iam.cfg_roles_and_permission_sets (tenant_id, code, version, effective_from, record_status, created_by, change_reason, role_code)
                VALUES (@t, @role, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'test seed', @role);
                INSERT INTO iam.cfg_role_function_assignments (tenant_id, code, version, effective_from, record_status, created_by, change_reason, role_code, function_code)
                SELECT @t, @role || ':' || f, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'test seed', @role, f FROM unnest(@functions::text[]) AS f;
                """, ("t", tenant), ("role", template), ("functions", Expand(template).Select(f => f.Code).ToArray()));
            await db.AssignRole(tenant, await db.UserWithPermissions(tenant, $"{template.ToLowerInvariant()}-{suffix}"), template);
        }

        foreach (var (code, name, export, roles) in OftzaSeed.ReportCatalogue.Where(r => r.Code.StartsWith("SALES_", StringComparison.Ordinal)))
        {
            await db.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                VALUES (@t, @c, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', @c, @n, @r, @e)
                """, ("t", tenant), ("c", code), ("n", name), ("r", roles), ("e", export));
        }

        var listed = await factory.ClientFor(tenant, $"sales_manager-{suffix}").GetAsync("/api/v1/reports");
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, await listed.Content.ReadAsStringAsync());
        (await listed.Json()).EnumerateArray().Select(r => r.GetProperty("code").GetString()).Order(StringComparer.Ordinal).ShouldBe(["SALES_CONVERSION", "SALES_PIPELINE"]);
        var run = await factory.ClientFor(tenant, $"sales_manager-{suffix}").Send(HttpMethod.Post, "/api/v1/reports/SALES_PIPELINE/runs", new { parameters = new { } }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());

        var officer = await factory.ClientFor(tenant, $"sales_officer-{suffix}").GetAsync("/api/v1/reports");
        officer.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "the officer holds no reports function");
        Expand("SALES_OFFICER").Select(f => f.Code).ShouldNotContain("REPORTS");
    }

    [Fact]
    public async Task ASalesManager_CannotApproveTheirOwnSalesConfigurationChange_AnotherSalesManagerCan_SRS002_SDM003()
    {
        var factory = await fixture.Host();
        var (tenant, suffix) = await NewTenant();
        var db = fixture.Database;
        var functions = Expand("SALES_MANAGER").Select(f => f.Code).ToArray();
        var maker = await db.UserWithFunctions(tenant, $"maker-{suffix}", functions);
        var checker = await db.UserWithFunctions(tenant, $"checker-{suffix}", functions);
        var approver = await db.RoleWithPermissions(tenant);
        foreach (var user in new[] { maker, checker })
        {
            await db.AssignRole(tenant, user, approver);
        }

        foreach (var type in new[] { "STATIC_DATA_T1", "STATIC_DATA_T2" })
        {
            await db.SeedStatic(tenant, "workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", $"AUTH-{type}-{suffix}", TestClock.Today.AddYears(-1),
                ("role_code", approver), ("transaction_type", type), ("limit_value", 100_000_000m), ("delegation_allowed", false));
        }

        var makerClient = factory.ClientFor(tenant, $"maker-{suffix}");
        var created = await makerClient.Send(HttpMethod.Post, Teams, new { code = "NORTH", teamCode = "NORTH", name = "North", changeReason = "Test team" }, idempotent: true);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var submitted = await makerClient.Send(HttpMethod.Post, $"{Teams}/NORTH/versions/1/submit", ifMatch: created.ETag());
        submitted.StatusCode.ShouldBe(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        await factory.DrainOutbox();

        var own = await makerClient.Send(HttpMethod.Post, $"{Teams}/NORTH/versions/1/approve");
        own.StatusCode.ShouldBe(HttpStatusCode.Forbidden, await own.Content.ReadAsStringAsync());
        (await own.Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");

        var approved = await factory.ClientFor(tenant, $"checker-{suffix}").Send(HttpMethod.Post, $"{Teams}/NORTH/versions/1/approve");
        approved.StatusCode.ShouldBe(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
        await factory.DrainOutbox();
        (await (await makerClient.GetAsync($"{Teams}/NORTH/versions")).Json())[0].GetProperty("recordStatus").GetString().ShouldBe("APPROVED");
    }

    private const string Teams = "/api/v1/sales/static/sales-teams";

    private async Task<(Guid Tenant, string Suffix)> NewTenant()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(tenant, "SR" + suffix.ToUpperInvariant());
        return (tenant, suffix);
    }
}
