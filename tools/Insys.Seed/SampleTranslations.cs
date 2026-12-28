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
/// The sample data's code names in other languages (French plan 3b, Ade, 2 December 2026): docs/i18n/&lt;language&gt;/sample-data.json, embedded,
/// keyed by static data route and code. A row the file names gets those languages in its labels, beside nothing in English: its label column
/// stays the English, so an English request shows what it showed before. A file entry whose English isn't the row's label (or name) as the
/// seed writes it stops the seed, so a stale translation is never loaded.
/// </summary>
public static class SampleTranslations
{
    private static readonly Lazy<IReadOnlyDictionary<string, (string? English, IReadOnlyDictionary<string, string> Texts)>> Entries = new(Load);

    public static IReadOnlyCollection<string> Keys => [.. Entries.Value.Keys];

    /// <summary>The route and code's translations by language, or none.</summary>
    public static IReadOnlyDictionary<string, string>? For(string route, string code) =>
        Entries.Value.TryGetValue(Key(route, code), out var entry) ? entry.Texts : null;

    /// <summary>Adds the row's translations to <paramref name="body"/>'s labels; checks the English they translate is the row's.</summary>
    public static void AddLabels(string route, string code, IDictionary<string, object> body)
    {
        if (!Entries.Value.TryGetValue(Key(route, code), out var entry))
        {
            return;
        }

        var english = Text(body, "label") ?? Text(body, "name");
        if (!string.Equals(english, entry.English, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"docs/i18n: {Key(route, code)} translates \"{entry.English}\", but the seed writes \"{english}\". Review the translation and update its en.");
        }

        var labels = body.TryGetValue("labels", out var existing) && existing is JsonElement { ValueKind: JsonValueKind.Object } current
            ? current.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (language, text) in entry.Texts)
        {
            labels[language] = text;
        }

        body["labels"] = labels;
    }

    private static string Key(string route, string code) => $"{route}|{code}";

    private static string? Text(IDictionary<string, object> body, string name) =>
        body.TryGetValue(name, out var value) && value is JsonElement { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    private static IReadOnlyDictionary<string, (string?, IReadOnlyDictionary<string, string>)> Load()
    {
        var all = new Dictionary<string, (string?, Dictionary<string, string>)>(StringComparer.Ordinal);
        var assembly = typeof(SampleTranslations).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.StartsWith("i18n/", StringComparison.Ordinal) && n.EndsWith("/sample-data.json", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var document = JsonDocument.Parse(stream);
            var language = document.RootElement.GetProperty("language").GetString()!;
            foreach (var entry in document.RootElement.GetProperty("entries").EnumerateObject())
            {
                var english = entry.Value.GetProperty("en") is { ValueKind: JsonValueKind.String } e ? e.GetString() : null;
                if (all.TryGetValue(entry.Name, out var known) && !string.Equals(known.Item1, english, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"docs/i18n: {entry.Name} translates different English in different languages.");
                }

                var texts = known.Item2 ?? new Dictionary<string, string>(StringComparer.Ordinal);
                texts[language] = entry.Value.GetProperty(language).GetString()!;
                all[entry.Name] = (english, texts);
            }
        }

        return all.ToDictionary(p => p.Key, p => (p.Value.Item1, (IReadOnlyDictionary<string, string>)p.Value.Item2), StringComparer.Ordinal);
    }
}
