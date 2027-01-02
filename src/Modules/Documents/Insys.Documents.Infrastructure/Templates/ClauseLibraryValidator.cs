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
using System.Text.Json;
using System.Text.RegularExpressions;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Documents.Infrastructure.StaticData;

namespace Insys.Documents.Infrastructure.Templates;

/// <summary>
/// A clause of the library (DOC-007; A-001 design note (i)): its wording per language, each a title and a text (a manuscript clause has a title only,
/// its wording written by a referral's decider); at least one product; mandatory only for its own products, and never a manuscript clause.
/// </summary>
internal sealed partial class ClauseLibraryValidator : IStaticRecordValidator
{
    public const int LongestText = 8000;

    public string Schema => "document";

    public string Table => "cfg_clause_library";

    public string Rules =>
        "wordings is a JSON object by language code (en, fr), each {\"title\": at most 100 characters, \"text\": at most 8000 characters}; a manuscript clause has a "
        + "title and no text, its wording written by the referral's decider. products names at least one product; mandatoryProducts only among products, and a "
        + "manuscript clause is never mandatory. A clause carries no premium of its own.";

    [GeneratedRegex("^[a-z]{2}$")]
    private static partial Regex Language();

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record)
    {
        var errors = new Dictionary<string, string[]>();
        if (record is not ClauseLibrary clause)
        {
            return errors;
        }

        if (Wordings(clause) is { } wordings)
        {
            errors["wordings"] = [wordings];
        }

        if (clause.Products is null || clause.Products.Length == 0 || clause.Products.Any(p => string.IsNullOrWhiteSpace(p) || p.Length > 15))
        {
            errors["products"] = ["At least one product code, each at most 15 characters."];
        }

        if (clause.MandatoryProducts is { Length: > 0 } mandatory)
        {
            if (clause.Manuscript)
            {
                errors["mandatoryProducts"] = ["A manuscript clause is never mandatory: its wording is written for one quote."];
            }
            else if (mandatory.Except(clause.Products ?? [], StringComparer.Ordinal).Any())
            {
                errors["mandatoryProducts"] = ["Only products the clause applies to (products)."];
            }
        }

        return errors;
    }

    private static string? Wordings(ClauseLibrary clause)
    {
        var shape = clause.Manuscript
            ? "A JSON object by language code, each {\"title\": \"...\"} of at most 100 characters; a manuscript clause has no text."
            : $"A JSON object by language code, each {{\"title\": \"...\", \"text\": \"...\"}}: a title of at most 100 characters and a text of at most {LongestText}.";
        if (clause.Wordings.ValueKind != JsonValueKind.Object || !clause.Wordings.EnumerateObject().Any())
        {
            return shape;
        }

        foreach (var language in clause.Wordings.EnumerateObject())
        {
            var entry = language.Value;
            if (!Language().IsMatch(language.Name) || entry.ValueKind != JsonValueKind.Object || entry.EnumerateObject().Any(p => p.Name is not ("title" or "text"))
                || !entry.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String || Bad(title.GetString(), 100, required: true))
            {
                return shape;
            }

            var hasText = entry.TryGetProperty("text", out var text);
            if (clause.Manuscript ? hasText : !hasText || text.ValueKind != JsonValueKind.String || Bad(text.GetString(), LongestText, required: true, lines: true))
            {
                return shape;
            }
        }

        return null;
    }

    private static bool Bad(string? value, int longest, bool required, bool lines = false) =>
        (required && string.IsNullOrWhiteSpace(value)) || (value?.Length ?? 0) > longest || (value ?? "").Any(ch => char.IsControl(ch) && !(lines && ch == '\n'));
}
