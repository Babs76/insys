/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : INSYS
 * COMPONENT     : Seed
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
using System.Text.Json;

namespace Insys.Seed;

/// <summary>
/// The Preview's reports-access (Ade, 29 November 2026): OFTZA was seeded before its report catalogue and the report functions in its role templates
/// (OQ-206 (a)), and a tenant's roles are copies of the templates made when it was seeded. This adds only what OFTZA lacks, through the API as a person
/// would, a maker and a different checker for each change:
/// <list type="bullet">
/// <item>each role's report functions, as its template now holds them (REPORTS, REPORTS_RUN, REPORTS_EXPORT): one import by the first administrator,
/// approved by the second (role function assignments are tier 1, so the tenant administrator needs STATIC_DATA_T1 authority in force);</item>
/// <item>each row of <see cref="OftzaSeed.ReportCatalogue"/>: drafted by one compliance officer, approved by another (the catalogue is tier 2, so the
/// compliance officer needs STATIC_DATA_T2 authority in force);</item>
/// <item>each row of <see cref="UpgradeAuthority"/> OFTZA lacks, the approval authority for the types new since its seeding: drafted by the first
/// administrator, approved by the second (the delegation table is tier 1).</item>
/// </list>
/// It refuses unless the API's environment, as the caller read it from the deployment, is Preview and the tenant is OFTZA, and stops before any change
/// when an approver's authority isn't in force. It prints codes and counts only, never a user's details or a credential.
/// </summary>
public sealed partial class OftzaSeed
{
    public const string PreviewEnvironment = "Preview";
    public const int AccessDone = 0, AccessRefused = 1, AccessUnread = 3;

    /// <summary>The roles the reports framework's functions were added to (OQ-206 (a)).</summary>
    public static readonly string[] ReportRoles = ["OPERATIONS_ANALYST", "FINANCE_MANAGER", "COMPLIANCE_OFFICER", "AUDITOR"];

    public static readonly string[] ReportFunctions = ["REPORTS", "REPORTS_RUN", "REPORTS_EXPORT"];

    /// <summary>
    /// The approval authority OFTZA lacks for the types new since it was seeded (the upgrade check of upgrade run 46268296711; Ade, 29 November 2026):
    /// the same codes and values as the seed's (OftzaSeed.cs), so a later reset makes the same rows; delegation never allowed.
    /// </summary>
    public static readonly IReadOnlyList<(string Type, string Role, decimal Limit, string? Currency)> UpgradeAuthority =
    [
        ("PAYOUT_RETRY", "FINANCE_MANAGER", 5_000_000m, "ZAR"), ("COMMISSION_CLAWBACK_INVOICE", "FINANCE_MANAGER", 5_000_000m, "ZAR"),
        ("CREDIT_NOTE", "FINANCE_MANAGER", 250_000m, "ZAR"), ("DEAD_LETTER_DISCARD", "FINANCE_MANAGER", 1m, "ZAR"),
        ("DISCLOSURE_SETTING_CHANGE", "COMPLIANCE_OFFICER", 0m, null), ("PARTY_MATCH_RESOLUTION", "DATA_PROTECTION_OFFICER", 0m, null),
    ];

    private const string RoleFunctionRoute = "identity/static/role-function-assignments";
    private const string AuthorityRoute = "workflow/static/delegation-and-approval-authority";
    private const string AccessKeyScope = TenantCode + ":reports-access";

    /// <param name="environment">The API's ASPNETCORE_ENVIRONMENT, as the Preview's action read it from the deployment.</param>
    /// <param name="complianceMaker">The compliance officer who drafts the catalogue rows.</param>
    /// <param name="complianceChecker">Another compliance officer, who approves them.</param>
    public async Task<int> ReportsAccess(string environment, string complianceMaker, string complianceChecker, TextWriter output, TextWriter error)
    {
        if (!string.Equals(environment, PreviewEnvironment, StringComparison.Ordinal))
        {
            error.WriteLine($"reports-access: refused: the API's environment is '{environment}', not {PreviewEnvironment}; nothing was changed.");
            return AccessRefused;
        }

        if (string.Equals(complianceMaker, complianceChecker, StringComparison.Ordinal))
        {
            error.WriteLine("reports-access: refused: the catalogue's maker and checker must be different users; nothing was changed.");
            return AccessRefused;
        }

        try
        {
            var tenant = await FindTenant(context.PlatformMaker, TenantCode);
            if (tenant is null)
            {
                error.WriteLine($"reports-access: refused: no tenant {TenantCode} here; nothing was changed.");
                return AccessRefused;
            }

            TenantId = tenant.Value;
            var admin = context.Tenant(TenantId, FirstAdministrator);
            if (!string.Equals((await admin.Send(HttpMethod.Get, "/api/v1/identity/me")).GetProperty("tenant").GetProperty("tenantCode").GetString(), TenantCode, StringComparison.Ordinal))
            {
                error.WriteLine($"reports-access: refused: {FirstAdministrator} isn't {TenantCode}'s; nothing was changed.");
                return AccessRefused;
            }

            // What the templates hold now, against what OFTZA's roles hold.
            var held = await InForceCodes(admin, RoleFunctionRoute);
            var missingFunctions = new List<(string Role, string Function)>();
            foreach (var role in ReportRoles)
            {
                var template = await context.PlatformMaker.Send(HttpMethod.Get, $"/api/v1/identity/role-templates/{role}?tenantId={TenantId}");
                foreach (var function in template.GetProperty("functions").EnumerateArray()
                             .Where(f => !f.TryGetProperty("available", out var a) || a.ValueKind != JsonValueKind.False)
                             .Select(f => f.GetProperty("code").GetString()!).Where(f => ReportFunctions.Contains(f, StringComparer.Ordinal)))
                {
                    if (!held.Contains($"{role}:{function}"))
                    {
                        missingFunctions.Add((role, function));
                    }
                }
            }

            missingFunctions = [.. missingFunctions.OrderBy(m => $"{m.Role}:{m.Function}", StringComparer.Ordinal)];   // a fixed order in the report
            var compliance = context.Tenant(TenantId, complianceMaker);
            var catalogue = await InForceCodes(compliance, ReportCatalogueRoute);
            var missingReports = ReportCatalogue.Where(r => !catalogue.Contains(r.Code)).ToList();
            var authority = await AuthorityInForce(admin);
            var missingAuthority = UpgradeAuthority.Where(a => !authority.Contains((a.Role, a.Type))).ToList();
            output.WriteLine($"reports-access: {TenantCode}: role functions to add {missingFunctions.Count}{List(missingFunctions.Select(m => $"{m.Role}:{m.Function}"))}; "
                + $"catalogue rows to add {missingReports.Count}{List(missingReports.Select(r => r.Code))}; "
                + $"approval authority to add {missingAuthority.Count}{List(missingAuthority.Select(a => $"{a.Type}:{a.Role}"))}");
            if (missingFunctions.Count == 0 && missingReports.Count == 0 && missingAuthority.Count == 0)
            {
                output.WriteLine("reports-access: nothing to add; nothing was changed.");
                return AccessDone;
            }

            // Each approver's authority in force, before any change: a change no one can approve would wait for ever (WFL-004).
            var lacking = new List<string>();
            if ((missingFunctions.Count > 0 || missingAuthority.Count > 0) && !authority.Contains(("TENANT_ADMIN", "STATIC_DATA_T1")))
            {
                lacking.Add("TENANT_ADMIN has no STATIC_DATA_T1 authority in force (to approve the role functions and the approval authority)");
            }

            if (missingReports.Count > 0 && !authority.Contains(("COMPLIANCE_OFFICER", "STATIC_DATA_T2")))
            {
                lacking.Add("COMPLIANCE_OFFICER has no STATIC_DATA_T2 authority in force (to approve the catalogue rows)");
            }

            if (lacking.Count > 0)
            {
                var holders = authority.Where(a => a.Type is "STATIC_DATA_T1" or "STATIC_DATA_T2").Select(a => $"{a.Role} {a.Type}").Order(StringComparer.Ordinal).ToList();
                error.WriteLine($"reports-access: stopped before any change: {string.Join("; ", lacking)}. "
                    + $"Authority in force for static data: {(holders.Count == 0 ? "none" : string.Join(", ", holders))}.");
                return AccessRefused;
            }

            if (missingFunctions.Count > 0)
            {
                (_maker, _checker) = (admin, context.Tenant(TenantId, SecondAdministrator));
                var first = $"{missingFunctions[0].Role}:{missingFunctions[0].Function}";
                await Import(RoleFunctionRoute, first, missingFunctions.Select(m => (object)new
                {
                    roleCode = m.Role, functionCode = m.Function, code = $"{m.Role}:{m.Function}", changeReason = "Report functions from the role templates (OQ-206 (a))",
                }).ToList(), AccessKeyScope);
                output.WriteLine($"reports-access: role functions added {missingFunctions.Count}, approved by {SecondAdministrator}");
            }

            // The approval authority: tier 1, drafted by the first administrator and approved by the second, as the seed does.
            var secondAdmin = context.Tenant(TenantId, SecondAdministrator);
            foreach (var (type, role, limit, currency) in missingAuthority)
            {
                await Static(admin, secondAdmin, AuthorityRoute, $"AUTH-{type}-{role}",
                    currency is null
                        ? new { roleCode = role, transactionType = type, limitValue = limit, delegationAllowed = false }
                        : (object)new { roleCode = role, transactionType = type, limitValue = limit, delegationAllowed = false, currency },
                    AccessKeyScope);
            }

            if (missingAuthority.Count > 0)
            {
                output.WriteLine($"reports-access: approval authority added {missingAuthority.Count}, approved by {SecondAdministrator}");
            }

            var checker = context.Tenant(TenantId, complianceChecker);
            foreach (var (code, name, export, roles) in missingReports)
            {
                await Static(compliance, checker, ReportCatalogueRoute, code, new { reportCode = code, name, exportAllowed = export, roles }, AccessKeyScope);
            }

            if (missingReports.Count > 0)
            {
                output.WriteLine($"reports-access: catalogue rows added {missingReports.Count}, approved by a second compliance officer");
            }

            // Read back: every role's report functions and every catalogue row in force now.
            var heldAfter = await InForceCodes(admin, RoleFunctionRoute);
            var catalogueAfter = await InForceCodes(compliance, ReportCatalogueRoute);
            var authorityAfter = await AuthorityInForce(admin);
            var notInForce = missingFunctions.Select(m => $"{m.Role}:{m.Function}").Where(c => !heldAfter.Contains(c))
                .Concat(missingReports.Select(r => r.Code).Where(c => !catalogueAfter.Contains(c)))
                .Concat(missingAuthority.Where(a => !authorityAfter.Contains((a.Role, a.Type))).Select(a => $"{a.Type}:{a.Role}")).ToList();
            if (notInForce.Count > 0)
            {
                error.WriteLine($"reports-access: added but not in force: {string.Join(", ", notInForce)}");
                return AccessRefused;
            }

            output.WriteLine("reports-access: every report function, catalogue row and approval authority row is in force.");
            return AccessDone;
        }
        catch (Exception e) when (e is SeedRefusedException or SeedPendingTimeoutException or HttpRequestException or TaskCanceledException or JsonException
                                      or InvalidOperationException or KeyNotFoundException)
        {
            error.WriteLine($"reports-access: stopped: {e.Message}");   // the API's refusal (its code and title), never a token
            return AccessUnread;
        }
    }

    /// <summary>The Preview's accounts verify reads the Reports menu as: the first of each role's pair (PreviewAccounts).</summary>
    public static readonly (string Role, string User)[] ReportMenuUsers =
        [("OPERATIONS_ANALYST", "ops01"), ("FINANCE_MANAGER", "finmgr01"), ("COMPLIANCE_OFFICER", "compl01"), ("AUDITOR", "audit01")];

    /// <summary>
    /// Read only, for verify after reports-access: as each role's account, its menu holds the Reports screen (REPORTS), and GET /reports lists exactly the
    /// catalogue's reports for that role. One line per role, codes and counts only. 0 when every role sees its reports, 1 when one doesn't, 3 unread.
    /// </summary>
    public async Task<int> ReportsMenu(IReadOnlyList<(string Role, string User)> users, TextWriter output, TextWriter error)
    {
        try
        {
            var tenant = await FindTenant(context.PlatformMaker, TenantCode);
            if (tenant is null)
            {
                error.WriteLine($"reports-menu: unread: no tenant {TenantCode}");
                return AccessUnread;
            }

            var all = true;
            foreach (var (role, user) in users)
            {
                var persona = context.Tenant(tenant.Value, user);
                var menu = await persona.Send(HttpMethod.Get, "/api/v1/identity/me/menu");
                var screen = menu.GetProperty("domains").EnumerateArray().SelectMany(d => d.GetProperty("subDomains").EnumerateArray())
                    .SelectMany(d => d.GetProperty("screens").EnumerateArray()).Any(x => x.GetProperty("functionCode").GetString() == "REPORTS");
                List<string> listed;
                try
                {
                    listed = [.. (await persona.Send(HttpMethod.Get, "/api/v1/reports")).EnumerateArray().Select(r => r.GetProperty("code").GetString()!).Order(StringComparer.Ordinal)];
                }
                catch (SeedRefusedException refused) when (refused.Message.Contains("FUNCTION_NOT_GRANTED", StringComparison.Ordinal))
                {
                    // The role doesn't hold REPORTS yet (verify run 46297316330, before reports-access): this role fails, the others are still read.
                    all = false;
                    output.WriteLine($"reports-menu: {role}: FAIL: Reports in the menu {(screen ? "yes" : "no")}; GET /reports refused: the role doesn't hold REPORTS");
                    continue;
                }

                var expected = ReportCatalogue.Where(r => r.Roles.Contains(role, StringComparer.Ordinal)).Select(r => r.Code).Order(StringComparer.Ordinal).ToList();
                var ok = screen && listed.SequenceEqual(expected, StringComparer.Ordinal);
                all &= ok;
                output.WriteLine($"reports-menu: {role}: {(ok ? "PASS" : "FAIL")}: Reports in the menu {(screen ? "yes" : "no")}; reports listed {listed.Count} of {expected.Count}"
                    + (listed.SequenceEqual(expected, StringComparer.Ordinal) ? "" : $" (listed {string.Join(", ", listed)}; expected {string.Join(", ", expected)})"));
            }

            return all ? AccessDone : AccessRefused;
        }
        catch (Exception e) when (e is SeedRefusedException or HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            error.WriteLine($"reports-menu: unread: {e.Message}");
            return AccessUnread;
        }
    }

    private static string List(IEnumerable<string> codes)
    {
        var all = codes.ToList();
        return all.Count == 0 ? "" : $" ({string.Join(", ", all)})";
    }

    /// <summary>The codes of an entity's rows in force today, every page.</summary>
    private static async Task<HashSet<string>> InForceCodes(Persona reader, string route)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await reader.Send(HttpMethod.Get, $"/api/v1/{route}?limit=200" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            foreach (var row in page.GetProperty("items").EnumerateArray())
            {
                codes.Add(row.GetProperty("code").GetString()!);
            }

            cursor = page.TryGetProperty("nextCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
        }
        while (cursor is not null);

        return codes;
    }

    /// <summary>Each role and approval type with authority in force today.</summary>
    private static async Task<HashSet<(string Role, string Type)>> AuthorityInForce(Persona reader)
    {
        var pairs = new HashSet<(string, string)>();
        string? cursor = null;
        do
        {
            var page = await reader.Send(HttpMethod.Get, $"/api/v1/{AuthorityRoute}?limit=200" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            foreach (var row in page.GetProperty("items").EnumerateArray())
            {
                pairs.Add((row.GetProperty("roleCode").GetString()!, row.GetProperty("transactionType").GetString()!));
            }

            cursor = page.TryGetProperty("nextCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
        }
        while (cursor is not null);

        return pairs;
    }

    private static async Task<Guid?> FindTenant(Persona platform, string code)
    {
        string? cursor = null;
        do
        {
            var page = await platform.Send(HttpMethod.Get, "/api/v1/tenancy/tenants?limit=100" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            foreach (var tenant in page.GetProperty("items").EnumerateArray())
            {
                if (string.Equals(tenant.GetProperty("tenantCode").GetString(), code, StringComparison.Ordinal))
                {
                    return tenant.GetProperty("id").GetGuid();
                }
            }

            cursor = page.TryGetProperty("nextCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
        }
        while (cursor is not null);

        return null;
    }
}
