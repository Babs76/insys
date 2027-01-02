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
using System.Text;
using System.Text.Json;

namespace Insys.Testing;

/// <summary>
/// The error titles in other languages (French plan 3c, Ade, 2 December 2026): docs/i18n/&lt;language&gt;/error-messages.json, one entry per
/// error code, with the English it translates (the catalogue's meaning, or null for a code shown with its kind's generic title) and its text.
/// Generates db/migrations/R__error_message_translations.sql: global rows of channel.ref_ui_label_and_translation_bundles keyed by each code's
/// message key, which ProblemLocalisation reads for a request in that language where the tenant has it. English is untouched. An entry whose
/// English isn't the code's meaning now, or for a code that doesn't exist, fails generation, so a stale title never reaches a user. A row
/// that changed gets a new version from the day the script runs; one no longer in the file is closed (SDM-002).
/// </summary>
public static class ErrorMessageTranslations
{
    private const string FirstDay = "DATE '2026-12-02'";

    public static string FilePath => Path.Combine(RepositoryPaths.Migrations, "R__error_message_translations.sql");

    public static string Generate()
    {
        var codes = ErrorCodeSeed.Entries().ToDictionary(e => e.Code, StringComparer.Ordinal);
        var rows = new List<(string Code, string Key, string Language, string Text)>();
        var directory = Path.Combine(RepositoryPaths.Root, "docs", "i18n");
        foreach (var file in Directory.Exists(directory) ? Directory.GetFiles(directory, "error-messages.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray() : [])
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var language = document.RootElement.GetProperty("language").GetString()!;
            foreach (var entry in document.RootElement.GetProperty("entries").EnumerateObject())
            {
                if (!codes.TryGetValue(entry.Name, out var code))
                {
                    throw new InvalidOperationException($"docs/i18n/{language}/error-messages.json: {entry.Name} isn't an error code.");
                }

                var english = entry.Value.GetProperty("en") is { ValueKind: JsonValueKind.String } e ? e.GetString() : null;
                if (!string.Equals(english, code.Means, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"docs/i18n/{language}/error-messages.json: {entry.Name} translates \"{english}\", but the code's meaning is now \"{code.Means}\". Review the translation and update its en.");
                }

                rows.Add(($"{code.MessageKey}:{language}", code.MessageKey, language, entry.Value.GetProperty(language).GetString()!));
            }
        }

        var s = new StringBuilder(SourceHeader.Render("Migrations"));
        s.Append($"""
            -- =====================================================================
            -- GENERATED from docs/i18n/<language>/error-messages.json; do not edit.
            -- Regenerate with: INSYS_UPDATE_SNAPSHOTS=1 dotnet test --project tests/Insys.IntegrationTests --filter "FullyQualifiedName~.ErrorCodeCatalogueTests."
            -- Repeatable script: the migration runner re-runs it when its content changes.
            -- Global ACTIVE rows of channel.ref_ui_label_and_translation_bundles, one per error code and language. A new code is added as version 1
            -- from 2 December 2026; a text that changed gets a new version from today and the old one is closed; a code no longer translated is
            -- closed (SDM-002). English titles are untouched.
            -- =====================================================================
            DROP TABLE IF EXISTS pg_temp.release_error_translations;
            CREATE TEMP TABLE release_error_translations (code varchar(120), label_key varchar(120), language varchar(80), text varchar(500));

            """);
        if (rows.Count > 0)
        {
            s.Append("INSERT INTO release_error_translations (code, label_key, language, text) VALUES\n");
            s.Append(string.Join(",\n", rows.OrderBy(r => r.Code, StringComparer.Ordinal)
                .Select(r => $"  ({Text(r.Code)}, {Text(r.Key)}, {Text(r.Language)}, {Text(r.Text)})")));
            s.Append(";\n");
        }

        s.Append($"""
            UPDATE channel.ref_ui_label_and_translation_bundles c
               SET effective_to = CASE WHEN c.effective_from < current_date THEN current_date END,
                   record_status = CASE WHEN c.effective_from < current_date THEN c.record_status ELSE 'RETIRED' END
             WHERE c.tenant_id IS NULL AND c.record_source = 'insys-core-translations' AND c.record_status = 'ACTIVE' AND c.effective_to IS NULL
               AND NOT EXISTS (SELECT 1 FROM release_error_translations r WHERE r.code = c.code
                               AND ROW(r.label_key, r.language, r.text) IS NOT DISTINCT FROM ROW(c.label_key, c.language, c.text));
            INSERT INTO channel.ref_ui_label_and_translation_bundles (tenant_id, code, version, effective_from, record_status, record_source, record_class,
                                 created_by, approved_at, approved_by, change_reason, label_key, language, text)
            SELECT NULL, r.code, COALESCE(v.latest, 0) + 1, CASE WHEN v.latest IS NULL THEN {FirstDay} ELSE current_date END, 'ACTIVE', 'insys-core-translations',
                   'PUBLIC', 'migration', now(), 'migration', 'Generated from docs/i18n (French plan 3c; NFR-022; AI draft for review)', r.label_key, r.language, r.text
              FROM release_error_translations r
              LEFT JOIN (SELECT code, max(version) AS latest FROM channel.ref_ui_label_and_translation_bundles WHERE tenant_id IS NULL GROUP BY code) v ON v.code = r.code
             WHERE NOT EXISTS (SELECT 1 FROM channel.ref_ui_label_and_translation_bundles c WHERE c.tenant_id IS NULL AND c.code = r.code
                               AND c.record_status = 'ACTIVE' AND c.effective_to IS NULL);
            DROP TABLE pg_temp.release_error_translations;

            """);
        return s.ToString();
    }

    private static string Text(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
