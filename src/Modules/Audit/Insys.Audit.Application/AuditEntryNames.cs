/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Audit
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
using System.Text;
using System.Text.Json;

namespace Insys.Audit.Application;

/// <summary>
/// Names for a history entry's event type and operation (BR-162), in the request's language. An event type is named from the list below; an
/// operation is the name of the command, event policy or audited step that wrote the entry, so it is named from its own words ("IssuePolicy"
/// reads "Issue policy"), as no fixed list can hold the operations composed at run time. Other languages come from i18n/ beside this file
/// (draft-ai until reviewed; docs/i18n/README.md); a name with no translation falls back along the request's chain to English.
/// </summary>
public static class AuditEntryNames
{
    /// <summary>Every event type INSYS writes, with its English name. A test keeps the code's event types in this list.</summary>
    public static readonly IReadOnlyDictionary<string, string> EventTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ACCESS"] = "Access",
        ["ACCESS_REVIEW"] = "Access review",
        ["APPROVAL"] = "Approval",
        ["ASSIST"] = "AI Assist",
        ["BILLING"] = "Billing",
        ["CASE"] = "Case",
        ["CHANNEL"] = "Channel",
        ["CLAIMS"] = "Claims",
        ["COMMISSION"] = "Commission",
        ["COMMUNICATION"] = "Communication",
        ["COMPLIANCE"] = "Compliance",
        ["DEAD_LETTER"] = "Undelivered event",
        ["DOCUMENT"] = "Document",
        ["FINANCE"] = "Finance",
        ["GENERAL"] = "General insurance",
        ["HEALTH"] = "Health insurance",
        ["IDENTITY"] = "Identity",
        ["INTEGRATION"] = "Integration",
        ["LIFE"] = "Life insurance",
        ["PARTY"] = "Party",
        ["PAYMENT"] = "Payment",
        ["PRIVILEGED_ACCESS"] = "Privileged access",
        ["PRODUCT"] = "Product",
        ["RATING"] = "Rating",
        ["RECORD_CHANGED"] = "Record changed",
        ["REINSURANCE"] = "Reinsurance",
        ["RULES"] = "Rules",
        ["SALES"] = "Sales",
        ["STATIC_DATA"] = "Configuration",
        ["STATIC_DATA_GOVERNANCE"] = "Configuration governance",
        ["TENANT"] = "Tenant",
        ["WORKFLOW"] = "Workflow",
    };

    /// <summary>The names in each other language, keyed by language, then kind ("eventTypes" or "operations"), then code.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string En, string Text)>>> Translations = Load();

    public static string EventLabel(string eventType, IReadOnlyList<string> languages) =>
        Translated("eventTypes", eventType, languages) ?? EventTypes.GetValueOrDefault(eventType) ?? Words(eventType);

    public static string OperationLabel(string operation, IReadOnlyList<string> languages) =>
        Translated("operations", operation, languages) ?? Words(operation);

    /// <summary>A code's own words in sentence case: IssuePolicy, ISSUE_POLICY and RecordAMLCheck read "Issue policy" and "Record AML check".</summary>
    public static string Words(string code)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        for (var i = 0; i < code.Length; i++)
        {
            var c = code[i];
            if (c is '_' or ' ' or '-' or '.')
            {
                Flush();
                continue;
            }

            var previous = i > 0 ? code[i - 1] : ' ';
            var startsWord = current.Length > 0
                && ((char.IsUpper(c) && (char.IsLower(previous) || char.IsDigit(previous) || (i + 1 < code.Length && char.IsLower(code[i + 1]) && char.IsUpper(previous))))
                    || (char.IsDigit(c) && char.IsLetter(previous)));
            if (startsWord)
            {
                Flush();
            }

            current.Append(c);
        }

        Flush();
        var allCaps = code.All(c => !char.IsLower(c));
        var shaped = words.Select((w, i) =>
        {
            var acronym = !allCaps && w.Length > 1 && w.All(c => !char.IsLower(c));
            var lower = acronym ? w : w.ToLowerInvariant();
            lower = Proper.GetValueOrDefault(lower, lower);
            return i == 0 ? char.ToUpperInvariant(lower[0]) + lower[1..] : lower;
        });
        return string.Join(' ', shaped);

        void Flush()
        {
            if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }
    }

    /// <summary>Words a code spells in mixed case that read as names or initialisms.</summary>
    private static readonly Dictionary<string, string> Proper = new(StringComparer.Ordinal)
    {
        ["ai"] = "AI", ["gl"] = "GL", ["fic"] = "FIC", ["kyc"] = "KYC", ["aml"] = "AML", ["keycloak"] = "Keycloak",
    };

    private static string? Translated(string kind, string code, IReadOnlyList<string> languages)
    {
        foreach (var language in languages)
        {
            if (language == "en")
            {
                return null;
            }

            if (Translations.TryGetValue(language, out var kinds) && kinds.TryGetValue(kind, out var names) && names.TryGetValue(code, out var name)
                && !string.IsNullOrEmpty(name.Text))
            {
                return name.Text;
            }
        }

        return null;
    }

    private static Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string, string)>>> Load()
    {
        var all = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string, string)>>>(StringComparer.Ordinal);
        var assembly = typeof(AuditEntryNames).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("i18n/", StringComparison.Ordinal) && n.EndsWith("/audit-entry-names.json", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var file = JsonDocument.Parse(stream);
            var language = file.RootElement.GetProperty("language").GetString()!;
            all[language] = new[] { "eventTypes", "operations" }.ToDictionary(kind => kind, kind =>
                (IReadOnlyDictionary<string, (string, string)>)(file.RootElement.TryGetProperty(kind, out var entries)
                    ? entries.EnumerateObject().ToDictionary(e => e.Name, e => (e.Value.GetProperty("en").GetString() ?? "", e.Value.GetProperty(language).GetString() ?? ""),
                        StringComparer.Ordinal)
                    : new Dictionary<string, (string, string)>(StringComparer.Ordinal)), StringComparer.Ordinal);
        }

        return all;
    }
}
