/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Testing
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

namespace Insys.Testing;

/// <summary>
/// The function catalogue's translations (French plan, Ade, 2 December 2026): docs/i18n/&lt;language&gt;/function-catalogue.json, one entry per
/// "domain:", "sub-domain:" or "function:" code, each with the English it translates, its text and its review status. English stays the
/// generator's own. A translation is used only while its English is the code's English now: when that changes, generating fails until the
/// entry is reviewed again, so a stale translation never reaches a menu. An entry for a code the catalogue doesn't have fails too.
/// </summary>
public sealed class CatalogueTranslations
{
    private readonly SortedDictionary<string, Dictionary<string, (string English, string Text)>> _byLanguage;
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    private CatalogueTranslations(SortedDictionary<string, Dictionary<string, (string, string)>> byLanguage) => _byLanguage = byLanguage;

    public static string Directory => Path.Combine(RepositoryPaths.Root, "docs", "i18n");

    public static CatalogueTranslations Load()
    {
        var byLanguage = new SortedDictionary<string, Dictionary<string, (string, string)>>(StringComparer.Ordinal);
        if (System.IO.Directory.Exists(Directory))
        {
            foreach (var file in System.IO.Directory.GetFiles(Directory, "function-catalogue.json", SearchOption.AllDirectories))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                var language = document.RootElement.GetProperty("language").GetString()!;
                if (language == "en" || language.Length != 2 || !language.All(char.IsAsciiLetterLower))
                {
                    throw new InvalidOperationException($"{file}: language must be a two-letter code other than en.");
                }

                byLanguage[language] = document.RootElement.GetProperty("entries").EnumerateObject().ToDictionary(e => e.Name,
                    e => (e.Value.GetProperty("en").GetString()!, e.Value.GetProperty(language).GetString()!), StringComparer.Ordinal);
            }
        }

        return new CatalogueTranslations(byLanguage);
    }

    /// <summary>The labels of one code: English first, then each language that translates this same English.</summary>
    public IReadOnlyDictionary<string, string> Labels(string key, string english)
    {
        _used.Add(key);
        var labels = new Dictionary<string, string> { ["en"] = english };
        foreach (var (language, entries) in _byLanguage)
        {
            if (!entries.TryGetValue(key, out var entry))
            {
                continue;
            }

            if (!string.Equals(entry.English, english, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"docs/i18n/{language}/function-catalogue.json: {key} translates \"{entry.English}\", but its English is now \"{english}\". Review the translation and update its en.");
            }

            labels[language] = entry.Text;
        }

        return labels;
    }

    /// <summary>Every entry names a code the catalogue has.</summary>
    public void ThrowIfUnused()
    {
        var unknown = _byLanguage.SelectMany(l => l.Value.Keys.Where(k => !_used.Contains(k)).Select(k => $"{l.Key}: {k}")).ToList();
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException($"Translations for codes the function catalogue doesn't have: {string.Join(", ", unknown)}");
        }
    }
}
