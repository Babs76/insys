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
using Insys.BuildingBlocks.Application.Context;
using Insys.Compliance.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// Report 10, the claims register over every line (Ade, 28 November 2026), through the reports framework: claim number, line, policy,
/// product, branch and the date registered in the tenant's time zone; the line, product and date filters; branch and product scope (F103).
/// </summary>
public sealed class ClaimsRegisterReportTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private static readonly DateTimeOffset LateEvening = new(2026, 3, 31, 23, 30, 0, TimeSpan.Zero);
    private InsysApiFactory _factory = null!;
    private string _role = "";

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _role = await fixture.Shared("claims-register-report-role", async () =>
        {
            var role = await fixture.Database.RoleWithPermissions(Tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
            await fixture.Database.AssignRole(Tenant, await fixture.Database.UserWithPermissions(Tenant, "claims-report-reader"), role);
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
                VALUES (@t, 'CLAIMS_REGISTER', 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'CLAIMS_REGISTER', 'Claims register', ARRAY[@r], false);
                INSERT INTO claims.claim_register (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, domain, domain_claim_id,
                                                   policy_ref, registered_at, product_code, org_node_code)
                SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', number, line, gen_random_uuid(), policy, at, product, 'RPT-CR-N'
                FROM (VALUES ('RPT-CR-1', 'GENERAL', @p1::uuid, TIMESTAMPTZ '2026-03-01 10:00:00Z', 'RPT-CR-G'),
                             ('RPT-CR-2', 'LIFE', gen_random_uuid(), @late, 'RPT-CR-L'),
                             ('RPT-CR-3', 'HEALTH', gen_random_uuid(), TIMESTAMPTZ '2026-05-01 10:00:00Z', 'RPT-CR-H')) AS c (number, line, policy, at, product);
                """, ("t", Tenant), ("r", role), ("p1", Policy), ("late", LateEvening));
            return role;
        });
    }

    private static readonly Guid Policy = Guid.Parse("0193a1c2-0000-7000-8000-00000000c001");

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<System.Text.Json.JsonElement> Result(HttpClient client, object parameters)
    {
        var run = await client.Send(HttpMethod.Post, "/api/v1/reports/CLAIMS_REGISTER/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    private static List<System.Text.Json.JsonElement> Rows(System.Text.Json.JsonElement result) =>
        [.. result.GetProperty("rows").EnumerateArray().Where(r => r[0].GetString()!.StartsWith("RPT-CR-", StringComparison.Ordinal))];

    [Fact]
    public async Task EveryLine_IsListed_InRegistrationOrder_WithTheDateRegisteredInTheTenantsTimeZone()
    {
        var reader = _factory.ClientFor(Tenant, "claims-report-reader");
        var rows = Rows(await Result(reader, new { }));
        rows.Select(r => $"{r[0]}|{r[1]}|{r[3]}|{r[4]}").ShouldBe(["RPT-CR-1|GENERAL|RPT-CR-G|RPT-CR-N", "RPT-CR-2|LIFE|RPT-CR-L|RPT-CR-N", "RPT-CR-3|HEALTH|RPT-CR-H|RPT-CR-N"]);
        rows[0][2].GetString().ShouldBe(Policy.ToString());
        rows[0][5].GetString().ShouldBe("2026-03-01");
        var zone = _factory.Services.GetRequiredService<TenantTimeZones>().For(Tenant);
        rows[1][5].GetString().ShouldBe(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(LateEvening, zone).DateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            "the business date of the registration, not the UTC date");
    }

    [Fact]
    public async Task TheLine_Product_AndDateFilters_NarrowTheRegister()
    {
        var reader = _factory.ClientFor(Tenant, "claims-report-reader");
        Rows(await Result(reader, new { line = "HEALTH" })).Select(r => r[0].GetString()).ShouldBe(["RPT-CR-3"]);
        Rows(await Result(reader, new { product = "RPT-CR-G" })).Select(r => r[0].GetString()).ShouldBe(["RPT-CR-1"]);
        Rows(await Result(reader, new { registeredFrom = "2026-03-01", registeredTo = "2026-03-01" })).Select(r => r[0].GetString()).ShouldBe(["RPT-CR-1"]);
    }

    [Fact]
    public async Task AScopedReader_SeesOnlyTheirProducts_F103()
    {
        var scoped = await fixture.Database.UserWithPermissions(Tenant, "claims-report-scoped");
        await fixture.Database.AssignRole(Tenant, scoped, _role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['RPT-CR-L'] WHERE tenant_id = @t AND user_id = @u", ("t", Tenant), ("u", scoped));
        Rows(await Result(_factory.ClientFor(Tenant, "claims-report-scoped"), new { })).Select(r => r[0].GetString()).ShouldBe(["RPT-CR-2"]);
    }
}
