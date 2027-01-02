/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Documents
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
using System.Globalization;
using System.Text.Json;
using Insys.Documents.Contracts;

namespace Insys.Documents.Application;

/// <summary>
/// The clauses a document prints (DOC-007; A-001 design note (i)): the owning module's data names them as <c>clauses</c>, a list of
/// <c>{"code": "CL-TRACKER"}</c> (a manuscript clause with its <c>wording</c>, the referral decider's), and <c>clauses_date</c>, the policy version's date
/// (yyyy-MM-dd). A layout's CLAUSES block prints each in the library version in force on that date, in the template's language.
/// </summary>
public static class ClauseData
{
    public const string Field = "clauses";
    public const string DateField = "clauses_date";

    /// <summary>The data's clause references, as a list for <see cref="Field"/>.</summary>
    public static List<Dictionary<string, object?>> References(IEnumerable<(string Code, string? Wording)> clauses) =>
        [.. clauses.Select(c => c.Wording is null ? new Dictionary<string, object?> { ["code"] = c.Code } : new Dictionary<string, object?> { ["code"] = c.Code, ["wording"] = c.Wording })];

    /// <summary>
    /// The clauses to print, or none when the layout prints no clauses or the data names none (null: the block draws nothing). Missing is the clause code
    /// with no version in force on the date, or code:language when its version has no wording in the template's language: the document is not drawn.
    /// </summary>
    public static async Task<(IReadOnlyList<PlannedClause>? Clauses, string? Missing)> Resolve(IClauseLibrary library, TemplateDefinition template, TemplateLayout layout,
        IReadOnlyDictionary<string, JsonElement> data, DateOnly today, CancellationToken cancellationToken)
    {
        if (!TemplateMerge.PrintsClauses(layout) || !data.TryGetValue(Field, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return (null, null);
        }

        var day = data.TryGetValue(DateField, out var date) && date.ValueKind == JsonValueKind.String
                  && DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)
            ? on
            : today;
        var named = list.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object && i.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
            .Select(i => (Code: i.GetProperty("code").GetString()!, Wording: i.TryGetProperty("wording", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null))
            .ToList();
        var inForce = (await library.InForce([.. named.Select(n => n.Code).Distinct(StringComparer.Ordinal)], day, cancellationToken))
            .ToDictionary(c => c.ClauseCode, StringComparer.Ordinal);
        var printed = new List<PlannedClause>();
        foreach (var (code, wording) in named)
        {
            if (!inForce.TryGetValue(code, out var clause))
            {
                return (null, code);
            }

            // TODO(spec): a clause without wording in the document's language parks the document rather than printing another language (OQ-244 item 2).
            if (!clause.Wordings.TryGetValue(template.Language, out var text) || (!clause.Manuscript && text.Text is null) || (clause.Manuscript && string.IsNullOrWhiteSpace(wording)))
            {
                return (null, $"{code}:{template.Language}");
            }

            printed.Add(new PlannedClause(code, text.Title, clause.Manuscript ? wording! : text.Text!));
        }

        return (printed, null);
    }
}
