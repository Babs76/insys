/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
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
/// The Preview's roles-diff (Ade, 29 November 2026), read only through the API: OFTZA's roles are copies of the role templates made when it was seeded
/// (24 November 2026), and templates changed after (ceec8a4, the dead-end sweep's role-template group). For each OFTZA role with a template, the
/// functions its template holds now that the role lacks, and the functions the role holds that its template no longer has. The second list is
/// only listed, never removed. The functions are chosen as the seed chooses them (Roles(), AdministratorFunctions()): TENANT_ADMIN every function of
/// its template, every other role those the tenant can hold now. Codes only; a privileged function is marked *.
/// </summary>
public sealed partial class OftzaSeed
{
    /// <summary>Each OFTZA role with a template: what to add and what is only listed. Null when OFTZA isn't found.</summary>
    public async Task<IReadOnlyList<(string Role, IReadOnlyList<string> Missing, IReadOnlyList<string> Extra, IReadOnlySet<string> Privileged)>?> RoleDifferences()
    {
        var tenant = await FindTenant(context.PlatformMaker, TenantCode);
        if (tenant is null)
        {
            return null;
        }

        TenantId = tenant.Value;
        var admin = context.Tenant(TenantId, FirstAdministrator);
        var held = await RoleFunctionsInForce(admin);
        var roles = await InForceCodes(admin, "identity/static/roles-and-permission-sets");
        var result = new List<(string, IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlySet<string>)>();
        foreach (var summary in (await context.PlatformMaker.Send(HttpMethod.Get, "/api/v1/identity/role-templates")).EnumerateArray())
        {
            var template = await context.PlatformMaker.Send(HttpMethod.Get, $"/api/v1/identity/role-templates/{summary.GetProperty("code").GetString()}?tenantId={TenantId}");
            if (template.GetProperty("actorType").GetString() == "PLATFORM")
            {
                continue;
            }

            var code = template.GetProperty("code").GetString()!;
            var role = code[..Math.Min(code.Length, 30)];   // as Roles() names it
            if (!roles.Contains(role) && role != "TENANT_ADMIN")
            {
                continue;   // a template OFTZA has no role for
            }

            var functions = template.GetProperty("functions").EnumerateArray()
                .Where(f => role == "TENANT_ADMIN" || !f.TryGetProperty("available", out var a) || a.ValueKind != JsonValueKind.False).ToList();
            var wanted = functions.Select(f => f.GetProperty("code").GetString()!).ToHashSet(StringComparer.Ordinal);
            var privileged = functions.Where(f => f.GetProperty("privileged").GetBoolean()).Select(f => f.GetProperty("code").GetString()!).ToHashSet(StringComparer.Ordinal);
            var has = held.TryGetValue(role, out var h) ? h : [];
            var allTemplate = template.GetProperty("functions").EnumerateArray().Select(f => f.GetProperty("code").GetString()!).ToHashSet(StringComparer.Ordinal);
            result.Add((role, [.. wanted.Where(f => !has.Contains(f)).Order(StringComparer.Ordinal)],
                [.. has.Where(f => !allTemplate.Contains(f)).Order(StringComparer.Ordinal)], privileged));
        }

        return [.. result.OrderBy(r => r.Item1, StringComparer.Ordinal)];
    }

    /// <summary>Read only: one line per OFTZA role with a template, then a total. 0 when read, 3 when it couldn't be.</summary>
    public async Task<int> RolesDiff(TextWriter output, TextWriter error)
    {
        try
        {
            var differences = await RoleDifferences();
            if (differences is null)
            {
                error.WriteLine($"roles-diff: unread: no tenant {TenantCode}");
                return AccessUnread;
            }

            foreach (var (role, missing, extra, privileged) in differences)
            {
                output.WriteLine($"roles-diff: {role}: lacks {missing.Count}{List(missing.Select(f => privileged.Contains(f) ? f + "*" : f))}; "
                    + $"holds {extra.Count} its template no longer has{List(extra)}");
            }

            output.WriteLine($"roles-diff: {TenantCode}: {differences.Count} roles with a template, {differences.Sum(d => d.Missing.Count)} functions to add, "
                + $"{differences.Sum(d => d.Extra.Count)} held beyond the template (listed only, never removed); * privileged");
            return AccessDone;
        }
        catch (Exception e) when (e is SeedRefusedException or HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            error.WriteLine($"roles-diff: unread: {e.Message}");
            return AccessUnread;
        }
    }

    /// <summary>
    /// The Preview's roles-sync (Ade, 29 November 2026, approving roles-diff run 46310569261's list of 191): every function OFTZA's roles lack against
    /// their templates now, added in one import drafted by the first administrator and approved by the second (role function assignments are tier 1).
    /// It adds only; a function a role holds beyond its template stays. It refuses unless the environment is Preview, the count to add is the one
    /// approved (so a list that changed since is shown again first), and none of them is privileged (an assignment of a privileged role needs its own
    /// approval, IAM-004); and it stops before any change when TENANT_ADMIN's STATIC_DATA_T1 authority isn't in force. Read back after.
    /// </summary>
    public async Task<int> RolesSync(string environment, int expected, TextWriter output, TextWriter error)
    {
        if (!string.Equals(environment, PreviewEnvironment, StringComparison.Ordinal))
        {
            error.WriteLine($"roles-sync: refused: the API's environment is '{environment}', not {PreviewEnvironment}; nothing was changed.");
            return AccessRefused;
        }

        try
        {
            var differences = await RoleDifferences();
            if (differences is null)
            {
                error.WriteLine($"roles-sync: refused: no tenant {TenantCode} here; nothing was changed.");
                return AccessRefused;
            }

            var missing = differences.SelectMany(d => d.Missing.Select(f => (d.Role, Function: f, Privileged: d.Privileged.Contains(f))))
                .OrderBy(m => $"{m.Role}:{m.Function}", StringComparer.Ordinal).ToList();
            output.WriteLine($"roles-sync: {TenantCode}: functions to add {missing.Count} across {missing.Select(m => m.Role).Distinct().Count()} roles (approved: {expected})");
            if (missing.Count == 0)
            {
                output.WriteLine("roles-sync: nothing to add; nothing was changed.");
                return AccessDone;
            }

            if (missing.Count != expected)
            {
                error.WriteLine($"roles-sync: refused: {missing.Count} functions to add, not the {expected} approved; run roles-diff and have the list approved again. Nothing was changed.");
                return AccessRefused;
            }

            if (missing.Where(m => m.Privileged).Select(m => $"{m.Role}:{m.Function}").ToList() is { Count: > 0 } privileged)
            {
                error.WriteLine($"roles-sync: refused: privileged functions to add ({string.Join(", ", privileged)}); not added this way. Nothing was changed.");
                return AccessRefused;
            }

            var admin = context.Tenant(TenantId, FirstAdministrator);
            if (!(await AuthorityInForce(admin)).Contains(("TENANT_ADMIN", "STATIC_DATA_T1")))
            {
                error.WriteLine("roles-sync: stopped before any change: TENANT_ADMIN has no STATIC_DATA_T1 authority in force (to approve the role functions).");
                return AccessRefused;
            }

            (_maker, _checker) = (admin, context.Tenant(TenantId, SecondAdministrator));
            await Import(RoleFunctionRoute, $"{missing[0].Role}:{missing[0].Function}", missing.Select(m => (object)new
            {
                roleCode = m.Role, functionCode = m.Function, code = $"{m.Role}:{m.Function}", changeReason = "Role functions from the role templates now (roles-diff run 46310569261)",
            }).ToList(), TenantCode + ":roles-sync");
            output.WriteLine($"roles-sync: functions added {missing.Count}, drafted by {FirstAdministrator}, approved by {SecondAdministrator}");

            var after = (await RoleDifferences())!;
            if (after.Where(d => d.Missing.Count > 0).Select(d => $"{d.Role} ({string.Join(", ", d.Missing)})").ToList() is { Count: > 0 } still)
            {
                error.WriteLine($"roles-sync: added but not in force: {string.Join("; ", still)}");
                return AccessRefused;
            }

            output.WriteLine($"roles-sync: every OFTZA role holds its template's functions; {after.Sum(d => d.Extra.Count)} held beyond the template, left as they are.");
            return AccessDone;
        }
        catch (Exception e) when (e is SeedRefusedException or SeedPendingTimeoutException or HttpRequestException or TaskCanceledException or JsonException
                                      or InvalidOperationException or KeyNotFoundException)
        {
            error.WriteLine($"roles-sync: stopped: {e.Message}");
            return AccessUnread;
        }
    }

    /// <summary>The data-subject request functions DE-058 made the data protection officer's alone.</summary>
    public static readonly string[] DataSubjectRequestFunctions =
    [
        "PARTY_APPROVE_DATA_SUBJECT_REQUEST", "PARTY_COMPLETE_DATA_SUBJECT_CORRECTION", "PARTY_CONFIRM_DATA_SUBJECT_IDENTITY", "PARTY_DATA_SUBJECT_REQUESTS",
        "PARTY_EXECUTE_DATA_SUBJECT_DELETION", "PARTY_EXPORT_DATA_SUBJECT_REQUEST", "PARTY_RECEIVE_DATA_SUBJECT_REQUEST", "PARTY_REFUSE_DATA_SUBJECT_REQUEST",
    ];

    /// <summary>The roles roles-diff run 46310569261 found holding them beyond their templates.</summary>
    public static readonly string[] DataSubjectRequestHolders =
    [
        "CLAIMS_HANDLER", "CLAIMS_MANAGER", "CUSTOMER_SERVICE_AGENT", "GENERAL_UNDERWRITER", "HEALTH_CLAIMS_ASSESSOR", "HEALTH_MEMBERSHIP_ADMINISTRATO", "LIFE_UNDERWRITER",
    ];

    /// <summary>
    /// The Preview's roles-prune (Ade, 29 November 2026, DE-058): the eight data-subject request functions taken from the seven roles that hold them
    /// beyond their templates, and from nothing else. Each is ended by a new version of its role function assignment that runs to the next business
    /// day (a version ends after it starts), each its own change drafted by the first administrator and approved by the second (an import makes only
/// new codes); the role holds it through
    /// that day and not after. It lists the rows first, and refuses unless the environment is Preview, the rows are exactly the approved count, each
    /// is one its role's template no longer has, and the data protection officer holds all eight (after roles-sync); it stops before any change
    /// without TENANT_ADMIN's STATIC_DATA_T1 authority.
    /// </summary>
    public async Task<int> RolesPrune(string environment, int expected, TextWriter output, TextWriter error)
    {
        if (!string.Equals(environment, PreviewEnvironment, StringComparison.Ordinal))
        {
            error.WriteLine($"roles-prune: refused: the API's environment is '{environment}', not {PreviewEnvironment}; nothing was changed.");
            return AccessRefused;
        }

        try
        {
            var differences = await RoleDifferences();
            if (differences is null)
            {
                error.WriteLine($"roles-prune: refused: no tenant {TenantCode} here; nothing was changed.");
                return AccessRefused;
            }

            var rows = differences.Where(d => DataSubjectRequestHolders.Contains(d.Role, StringComparer.Ordinal))
                .SelectMany(d => d.Extra.Where(f => DataSubjectRequestFunctions.Contains(f, StringComparer.Ordinal)).Select(f => $"{d.Role}:{f}"))
                .Order(StringComparer.Ordinal).ToList();
            output.WriteLine($"roles-prune: {TenantCode}: data-subject request functions to end {rows.Count} (approved: {expected}){List(rows)}");
            if (rows.Count == 0)
            {
                output.WriteLine("roles-prune: nothing to end; nothing was changed.");
                return AccessDone;
            }

            if (rows.Count != expected)
            {
                error.WriteLine($"roles-prune: refused: {rows.Count} rows to end, not the {expected} approved; run roles-diff and have the list approved again. Nothing was changed.");
                return AccessRefused;
            }

            var admin = context.Tenant(TenantId, FirstAdministrator);
            var held = await RoleFunctionsInForce(admin);
            if (!held.TryGetValue("DATA_PROTECTION_OFFICER", out var dpo) || DataSubjectRequestFunctions.Any(f => !dpo.Contains(f)))
            {
                error.WriteLine("roles-prune: refused: the data protection officer doesn't hold all eight data-subject request functions yet (run roles-sync first); nothing was changed.");
                return AccessRefused;
            }

            if (!(await AuthorityInForce(admin)).Contains(("TENANT_ADMIN", "STATIC_DATA_T1")))
            {
                error.WriteLine("roles-prune: stopped before any change: TENANT_ADMIN has no STATIC_DATA_T1 authority in force (to approve the change).");
                return AccessRefused;
            }

            var today = DateOnly.Parse((await admin.Send(HttpMethod.Get, "/api/v1/identity/me")).GetProperty("tenant").GetProperty("businessDate").GetString()!,
                System.Globalization.CultureInfo.InvariantCulture);
            // One new version per row: an import makes only new codes (STATIC_IMPORT_REJECTED: "change existing codes through a new version"), so each
            // row is its own change, drafted by the first administrator and approved by the second.
            var second = context.Tenant(TenantId, SecondAdministrator);
            foreach (var r in rows)
            {
                var colon = r.IndexOf(':', StringComparison.Ordinal);
                await Static(admin, second, RoleFunctionRoute, r, new
                {
                    roleCode = r[..colon], functionCode = r[(colon + 1)..],
                    effectiveFrom = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    effectiveTo = today.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                }, TenantCode + ":roles-prune", newVersion: true, reason: "DE-058: data-subject requests are the data protection officer's alone");
            }

            // Read back: every row now ends on the next business day.
            var ending = await RoleFunctionEnds(admin);
            var notEnding = rows.Where(r => !ending.TryGetValue(r, out var to) || to != today.AddDays(1)).ToList();
            if (notEnding.Count > 0)
            {
                error.WriteLine($"roles-prune: approved but not ending on {today.AddDays(1):yyyy-MM-dd}: {string.Join(", ", notEnding)}");
                return AccessRefused;
            }

            output.WriteLine($"roles-prune: rows ended {rows.Count}, drafted by {FirstAdministrator}, approved by {SecondAdministrator}: in force through {today:yyyy-MM-dd}, not from {today.AddDays(1):yyyy-MM-dd}");
            return AccessDone;
        }
        catch (Exception e) when (e is SeedRefusedException or SeedPendingTimeoutException or HttpRequestException or TaskCanceledException or JsonException
                                      or InvalidOperationException or KeyNotFoundException)
        {
            error.WriteLine($"roles-prune: stopped: {e.Message}");
            return AccessUnread;
        }
    }

    /// <summary>Each role function assignment in force today and its end date, by code.</summary>
    private static async Task<Dictionary<string, DateOnly?>> RoleFunctionEnds(Persona reader)
    {
        var ends = new Dictionary<string, DateOnly?>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await reader.Send(HttpMethod.Get, "/api/v1/identity/static/role-function-assignments?limit=200" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            foreach (var row in page.GetProperty("items").EnumerateArray())
            {
                ends[row.GetProperty("code").GetString()!] = row.TryGetProperty("effectiveTo", out var to) && to.ValueKind == JsonValueKind.String
                    ? DateOnly.Parse(to.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : null;
            }

            cursor = page.TryGetProperty("nextCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
        }
        while (cursor is not null);

        return ends;
    }

    /// <summary>Each role's functions in force today, from its role function assignments.</summary>
    private static async Task<Dictionary<string, HashSet<string>>> RoleFunctionsInForce(Persona reader)
    {
        var held = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await reader.Send(HttpMethod.Get, "/api/v1/identity/static/role-function-assignments?limit=200" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            foreach (var row in page.GetProperty("items").EnumerateArray())
            {
                var role = row.GetProperty("roleCode").GetString()!;
                if (!held.TryGetValue(role, out var set))
                {
                    held[role] = set = new HashSet<string>(StringComparer.Ordinal);
                }

                set.Add(row.GetProperty("functionCode").GetString()!);
            }

            cursor = page.TryGetProperty("nextCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
        }
        while (cursor is not null);

        return held;
    }
}
