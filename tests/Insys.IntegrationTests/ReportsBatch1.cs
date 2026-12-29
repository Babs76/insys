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

/// <summary>Shared plumbing for the reports batch 1 tests (Ade, 29 December 2026; RPT-001): a reader with the report roles, a run, its rows and totals.</summary>
internal static class ReportsBatch1
{
    /// <summary>A role that may read and run reports, a user holding it, and catalogue rows for the codes naming the role.</summary>
    public static async Task<string> Reader(DatabaseFixture fixture, Guid tenant, string user, params string[] codes)
    {
        var role = await fixture.Database.RoleWithPermissions(tenant, CompliancePermissions.ReportRead, CompliancePermissions.ReportCreate);
        await fixture.Database.AssignRole(tenant, await fixture.Database.UserWithPermissions(tenant, user), role);
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO reporting.cfg_report_catalogue_and_access_rules (tenant_id, code, version, effective_from, record_status, created_by, report_code, name, roles, export_allowed)
            SELECT @t, c, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', c, c, ARRAY[@r], true FROM unnest(@codes) c
            ON CONFLICT DO NOTHING;
            """, ("t", tenant), ("r", role), ("codes", codes));
        return role;
    }

    /// <summary>Another user holding the role, limited to the products or branches given (F103).</summary>
    public static async Task Scoped(DatabaseFixture fixture, Guid tenant, string user, string role, string[]? products, string[]? branches)
    {
        var id = await fixture.Database.UserWithPermissions(tenant, user);
        await fixture.Database.AssignRole(tenant, id, role);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = @p, scope_branches = @b WHERE tenant_id = @t AND user_id = @u",
            ("t", tenant), ("u", id), ("p", (object?)products ?? DBNull.Value), ("b", (object?)branches ?? DBNull.Value));
    }

    public static async Task<JsonElement> Run(InsysApiFactory factory, Guid tenant, string user, string code, object parameters)
    {
        var client = factory.ClientFor(tenant, user);
        var run = await client.Send(HttpMethod.Post, $"/api/v1/reports/{code}/runs", new { parameters }, idempotent: true);
        run.StatusCode.ShouldBe(HttpStatusCode.Created, await run.Content.ReadAsStringAsync());
        return await (await client.GetAsync($"/api/v1/reports/runs/{(await run.Json()).GetProperty("id").GetGuid()}?limit=500")).Json();
    }

    /// <summary>The rows whose first column starts with the prefix, each as its values joined by |, a null as -.</summary>
    public static List<string> Rows(JsonElement result, string prefix, int column = 0) =>
        [.. result.GetProperty("rows").EnumerateArray().Where(r => r[column].GetString()?.StartsWith(prefix, StringComparison.Ordinal) == true)
            .Select(r => string.Join('|', r.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Null ? "-" : v.ToString())))];

    /// <summary>A sum total, per currency (an empty key for a column that isn't money).</summary>
    public static Dictionary<string, decimal> Sum(JsonElement result, string column) =>
        result.GetProperty("totals").EnumerateArray().Where(t => t.GetProperty("column").GetString() == column && t.GetProperty("kind").GetString() == "SUM")
            .ToDictionary(t => t.GetProperty("currency").ValueKind == JsonValueKind.Null ? "" : t.GetProperty("currency").GetString()!, t => t.GetProperty("value").GetDecimal());

    public static decimal Count(JsonElement result, string column) =>
        result.GetProperty("totals").EnumerateArray().Single(t => t.GetProperty("column").GetString() == column && t.GetProperty("kind").GetString() == "COUNT")
            .GetProperty("value").GetDecimal();
}
