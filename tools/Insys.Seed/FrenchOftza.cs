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
/// The Preview's french-oftza (French plan step 5; Ade, 2 December 2026): OFTZA's languages become English and French only, English still the default
/// (Afrikaans, isiZulu and isiXhosa removed for now: no translations exist), and its report names get their French. Through the API as people would,
/// a maker and a different checker for each change:
/// <list type="bullet">
/// <item>French in the platform's language register (refdata.ref_languages, tier 3, global), if it isn't there: the platform's steward and checker;</item>
/// <item>a new version of OFTZA's locale defaults from today (or, when the version in force started today, from tomorrow), with languages en and fr and default en, everything else as it is: drafted by the first
/// administrator, approved by the second (tier 1, so TENANT_ADMIN needs STATIC_DATA_T1 authority in force);</item>
/// <item>a new version, from today or tomorrow likewise, of each report catalogue row in force without its French name (docs/i18n/fr/sample-data.json), the rest unchanged:
/// drafted by one compliance officer, approved by another (tier 2, so COMPLIANCE_OFFICER needs STATIC_DATA_T2 authority in force).</item>
/// </list>
/// The General code lists' French (also in sample-data.json) isn't applied here: the seed's loader users made those rows. Nothing else changes.
/// It refuses unless the API's environment is Preview and the tenant is OFTZA, and stops before any change when an approver's authority isn't in
/// force. A second run changes nothing. It prints codes and counts only, never a user's details or a credential.
/// </summary>
public sealed partial class OftzaSeed
{
    public static readonly string[] FrenchLanguages = ["en", "fr"];

    private const string LanguagesRoute = "static-data/static/languages/global";   // where the platform writes a global row, as the seed does
    private const string LanguagesReadRoute = "static-data/static/languages";     // where it reads them
    private const string LocaleRoute = "tenancy/static/locale-defaults";
    private const string FrenchKeyScope = TenantCode + ":french-oftza";

    public async Task<int> FrenchOftza(string environment, string complianceMaker, string complianceChecker, TextWriter output, TextWriter error)
    {
        if (!string.Equals(environment, PreviewEnvironment, StringComparison.Ordinal))
        {
            error.WriteLine($"french-oftza: refused: the API's environment is '{environment}', not {PreviewEnvironment}; nothing was changed.");
            return AccessRefused;
        }

        if (string.Equals(complianceMaker, complianceChecker, StringComparison.Ordinal))
        {
            error.WriteLine("french-oftza: refused: the catalogue's maker and checker must be different users; nothing was changed.");
            return AccessRefused;
        }

        try
        {
            if (await FindTenant(context.PlatformMaker, TenantCode) is not { } tenant)
            {
                error.WriteLine($"french-oftza: refused: no tenant {TenantCode} here; nothing was changed.");
                return AccessRefused;
            }

            TenantId = tenant;
            var admin = context.Tenant(TenantId, FirstAdministrator);
            var secondAdmin = context.Tenant(TenantId, SecondAdministrator);
            var me = await admin.Send(HttpMethod.Get, "/api/v1/identity/me");
            if (!string.Equals(me.GetProperty("tenant").GetProperty("tenantCode").GetString(), TenantCode, StringComparison.Ordinal))
            {
                error.WriteLine($"french-oftza: refused: {FirstAdministrator} isn't {TenantCode}'s; nothing was changed.");
                return AccessRefused;
            }

            var today = me.GetProperty("tenant").GetProperty("businessDate").GetString()!;
            var compliance = context.Tenant(TenantId, complianceMaker);
            var checker = context.Tenant(TenantId, complianceChecker);

            // What is there now.
            var registered = (await InForceCodes(context.PlatformMaker, LanguagesReadRoute)).Contains("fr");
            var locale = await Newest(admin, LocaleRoute, "LOCALE");   // the newest approved version: one starting tomorrow counts as done
            var languages = locale.GetProperty("languages").EnumerateArray().Select(l => l.GetString()!).ToList();
            var defaultLanguage = locale.GetProperty("defaultLanguage").GetString();
            var localeChange = !languages.Order(StringComparer.Ordinal).SequenceEqual(FrenchLanguages) || defaultLanguage != "en";
            var names = new Dictionary<string, (string Name, bool Export, string[] Roles, Dictionary<string, string>? Labels, string From)>(StringComparer.Ordinal);
            foreach (var code in (await CatalogueLabelsInForce(compliance)).Keys)
            {
                var newest = await Newest(compliance, ReportCatalogueRoute, code);
                names[code] = (newest.GetProperty("name").GetString()!, newest.GetProperty("exportAllowed").GetBoolean(),
                    [.. newest.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!)],
                    newest.TryGetProperty("labels", out var l) && l.ValueKind == JsonValueKind.Object
                        ? l.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal)
                        : null,
                    newest.GetProperty("effectiveFrom").GetString()!);
            }
            var unnamed = names.Where(n => SampleTranslations.For(ReportCatalogueRoute, n.Key)?.GetValueOrDefault("fr") is { } fr
                                           && n.Value.Labels?.GetValueOrDefault("fr") != fr).Select(n => n.Key).Order(StringComparer.Ordinal).ToList();
            output.WriteLine($"french-oftza: {TenantCode}: French in the register {(registered ? "yes" : "no")}; languages now {string.Join(", ", languages)} "
                + $"(default {defaultLanguage}), to become {string.Join(", ", FrenchLanguages)} (default en): {(localeChange ? "a change" : "no change")}; "
                + $"report names to give French {unnamed.Count} of {names.Count}");
            if (registered && !localeChange && unnamed.Count == 0)
            {
                output.WriteLine("french-oftza: nothing to change; nothing was changed.");
                return AccessDone;
            }

            var authority = await AuthorityInForce(admin);
            var lacking = new List<string>();
            if (localeChange && !authority.Contains(("TENANT_ADMIN", "STATIC_DATA_T1")))
            {
                lacking.Add("TENANT_ADMIN has no STATIC_DATA_T1 authority in force (to approve the locale defaults)");
            }

            if (unnamed.Count > 0 && !authority.Contains(("COMPLIANCE_OFFICER", "STATIC_DATA_T2")))
            {
                lacking.Add("COMPLIANCE_OFFICER has no STATIC_DATA_T2 authority in force (to approve the catalogue rows)");
            }

            if (lacking.Count > 0)
            {
                error.WriteLine($"french-oftza: stopped before any change: {string.Join("; ", lacking)}.");
                return AccessRefused;
            }

            if (!registered)
            {
                await Static(context.PlatformMaker, context.PlatformChecker, LanguagesRoute, "fr", new { name = "French" }, FrenchKeyScope);
                output.WriteLine("french-oftza: French added to the platform's language register");
            }

            var localeFrom = NextStart(locale.GetProperty("effectiveFrom").GetString()!, today);
            if (localeChange)
            {
                await Static(admin, secondAdmin, LocaleRoute, "LOCALE", new
                {
                    tenant = TenantCode, baseCurrency = locale.GetProperty("baseCurrency").GetString(), languages = FrenchLanguages, defaultLanguage = "en",
                    timeZone = locale.GetProperty("timeZone").GetString(), country = locale.GetProperty("country").GetString(), effectiveFrom = localeFrom,
                }, FrenchKeyScope, newVersion: true, reason: "OFTZA in English and French only, English the default (Ade, 2 December 2026)");
                output.WriteLine($"french-oftza: locale defaults now {string.Join(", ", FrenchLanguages)} (default en), from {localeFrom}, approved by {SecondAdministrator}");
            }

            foreach (var code in unnamed)
            {
                var row = names[code];
                var labels = new Dictionary<string, string>(row.Labels ?? new Dictionary<string, string>(), StringComparer.Ordinal)
                {
                    ["fr"] = SampleTranslations.For(ReportCatalogueRoute, code)!["fr"],
                };
                await Static(compliance, checker, ReportCatalogueRoute, code,
                    new { reportCode = code, name = row.Name, exportAllowed = row.Export, roles = row.Roles, labels, effectiveFrom = NextStart(row.From, today) },
                    FrenchKeyScope, newVersion: true, reason: "The report names in French (Ade, 2 December 2026)");
            }

            if (unnamed.Count > 0)
            {
                output.WriteLine($"french-oftza: report names given French {unnamed.Count}, from {string.Join(" or ", unnamed.Select(c => NextStart(names[c].From, today)).Distinct().Order(StringComparer.Ordinal))}, approved by a second compliance officer");
            }

            // Read back: each change's newest approved version, in force now or from the day it starts.
            var after = await Newest(admin, LocaleRoute, "LOCALE");
            var languagesAfter = after.GetProperty("languages").EnumerateArray().Select(l => l.GetString()!).Order(StringComparer.Ordinal).ToList();
            var problems = new List<string>();
            if (!(await InForceCodes(context.PlatformMaker, LanguagesReadRoute)).Contains("fr"))
            {
                problems.Add("French isn't in the register");
            }

            if (!languagesAfter.SequenceEqual(FrenchLanguages) || after.GetProperty("defaultLanguage").GetString() != "en")
            {
                problems.Add($"the locale defaults read {string.Join(", ", languagesAfter)} (default {after.GetProperty("defaultLanguage").GetString()})");
            }

            foreach (var code in unnamed)
            {
                var row = await Newest(compliance, ReportCatalogueRoute, code);
                if (!row.TryGetProperty("labels", out var l) || l.ValueKind != JsonValueKind.Object || !l.TryGetProperty("fr", out _))
                {
                    problems.Add($"{code} has no French name");
                }
            }
            if (problems.Count > 0)
            {
                error.WriteLine($"french-oftza: changed but not in force: {string.Join("; ", problems)}");
                return AccessRefused;
            }

            output.WriteLine($"french-oftza: {TenantCode} is in English and French (default English); every report name has its French; nothing else changed.");
            return AccessDone;
        }
        catch (Exception e) when (e is SeedRefusedException or SeedPendingTimeoutException or HttpRequestException or TaskCanceledException or JsonException
                                      or InvalidOperationException or KeyNotFoundException)
        {
            error.WriteLine($"french-oftza: stopped: {e.Message}");   // the API's refusal (its code and title), never a token
            return AccessUnread;
        }
    }

    /// <summary>A new version starts today when the one in force started before today; otherwise the day after it started, as one can't start on the same day.</summary>
    private static string NextStart(string inForceFrom, string today) =>
        string.CompareOrdinal(inForceFrom, today) < 0 ? today
            : DateOnly.ParseExact(inForceFrom, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture).AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The row's newest approved version (in force now, or from the day it starts).</summary>
    private static async Task<JsonElement> Newest(Persona reader, string route, string code)
    {
        var versions = await reader.Send(HttpMethod.Get, $"/api/v1/{route}/{Uri.EscapeDataString(code)}/versions");
        return versions.EnumerateArray().Where(v => v.GetProperty("recordStatus").GetString() is "APPROVED" or "ACTIVE" or "PUBLISHED" or "EFFECTIVE")
            .OrderByDescending(v => v.GetProperty("version").GetInt32()).First();
    }

    private static async Task<Dictionary<string, (string Name, bool Export, string[] Roles, Dictionary<string, string>? Labels, string From)>> CatalogueLabelsInForce(Persona reader)
    {
        var rows = new Dictionary<string, (string, bool, string[], Dictionary<string, string>?, string)>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await reader.Send(HttpMethod.Get, $"/api/v1/{ReportCatalogueRoute}?limit=200" + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            foreach (var row in page.GetProperty("items").EnumerateArray())
            {
                var labels = row.TryGetProperty("labels", out var l) && l.ValueKind == JsonValueKind.Object
                    ? l.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal)
                    : null;
                rows[row.GetProperty("code").GetString()!] = (row.GetProperty("name").GetString()!, row.GetProperty("exportAllowed").GetBoolean(),
                    [.. row.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!)], labels, row.GetProperty("effectiveFrom").GetString()!);
            }

            cursor = page.TryGetProperty("nextCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
        }
        while (cursor is not null);

        return rows;
    }
}
