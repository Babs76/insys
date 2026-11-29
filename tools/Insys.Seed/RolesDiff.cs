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
