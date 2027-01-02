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
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Insys.BuildingBlocks.Domain;
using Insys.Documents.Domain.Documents;

namespace Insys.Documents.Application;

/// <summary>
/// A template's layout (A-001 design note (i), DOC-005): the platform's own format, held as the template's body (a TEMPLATE_CONTENT document that
/// body_ref names). Page size and margins, a header (the tenant's logo and letterhead, a line of text) and a footer (a line of text, page numbers), then
/// blocks drawn in order: headings, text with merge fields ({field}), label and value rows, tables with a row for each item of a list, the clauses
/// block (the policy version's clauses from the clause library, DOC-007, OQ-235 slice 3) and the signature block, a placeholder until signing (OQ-235
/// slice 4) fills it. Values print in the document's language (OQ-238 item 6, <see cref="DocumentFormat"/>).
/// </summary>
public sealed record TemplateLayout(
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("page")] LayoutPage? Page,
    [property: JsonPropertyName("header")] LayoutHeader? Header,
    [property: JsonPropertyName("footer")] LayoutFooter? Footer,
    [property: JsonPropertyName("blocks")] IReadOnlyList<LayoutBlock> Blocks)
{
    public LayoutPage PageOrDefault => Page ?? LayoutPage.Default;

    public LayoutHeader HeaderOrDefault => Header ?? new LayoutHeader(false, false, null);

    public LayoutFooter FooterOrDefault => Footer ?? new LayoutFooter(null, true);
}

/// <param name="Size">A4 (the default), A5 or LETTER.</param>
/// <param name="Orientation">PORTRAIT (the default) or LANDSCAPE.</param>
/// <param name="MarginsMm">Each margin in millimetres, 5 to 50; 20 when not given.</param>
public sealed record LayoutPage(
    [property: JsonPropertyName("size")] string? Size,
    [property: JsonPropertyName("orientation")] string? Orientation,
    [property: JsonPropertyName("marginsMm")] LayoutMargins? MarginsMm)
{
    public static readonly LayoutPage Default = new("A4", "PORTRAIT", null);

    public LayoutMargins Margins => MarginsMm ?? new LayoutMargins(20, 20, 20, 20);
}

public sealed record LayoutMargins(
    [property: JsonPropertyName("top")] double Top,
    [property: JsonPropertyName("right")] double Right,
    [property: JsonPropertyName("bottom")] double Bottom,
    [property: JsonPropertyName("left")] double Left);

/// <param name="Logo">Draw the tenant's logo (its letterhead setting) at the top left of each page.</param>
/// <param name="Letterhead">Draw the tenant's letterhead lines at the top right of each page.</param>
/// <param name="Text">A line of text under them, with merge fields.</param>
public sealed record LayoutHeader(
    [property: JsonPropertyName("logo")] bool Logo,
    [property: JsonPropertyName("letterhead")] bool Letterhead,
    [property: JsonPropertyName("text")] string? Text);

/// <param name="Text">A line of text at the foot of each page, with merge fields.</param>
/// <param name="PageNumbers">"Page n of m" at the foot of each page (the default).</param>
public sealed record LayoutFooter(
    [property: JsonPropertyName("text")] string? Text,
    [property: JsonPropertyName("pageNumbers")] bool PageNumbers = true);

/// <summary>
/// One block. <see cref="Type"/> is HEADING or TEXT (with <see cref="Text"/>), FIELDS (with <see cref="Rows"/>), TABLE (with <see cref="Source"/>, a
/// list field, and <see cref="Columns"/>, each naming a field of the list's items), CLAUSES (each clause the document's data names, its title and
/// wording; <see cref="EmptyText"/> when there are none) or SIGNATURE. An optional block is drawn only when the data
/// has every field it uses; its fields need not be among the template's merge fields (OQ-238).
/// </summary>
public sealed record LayoutBlock(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("text")] string? Text = null,
    [property: JsonPropertyName("rows")] IReadOnlyList<LayoutFieldRow>? Rows = null,
    [property: JsonPropertyName("source")] string? Source = null,
    [property: JsonPropertyName("columns")] IReadOnlyList<LayoutColumn>? Columns = null,
    [property: JsonPropertyName("emptyText")] string? EmptyText = null,
    [property: JsonPropertyName("label")] string? Label = null,
    [property: JsonPropertyName("optional")] bool Optional = false);

/// <param name="Label">The label, plain text.</param>
/// <param name="Value">The value: text with merge fields, such as "{period_start} to {period_end}".</param>
public sealed record LayoutFieldRow(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("value")] string Value);

/// <param name="Field">A field of each item of the table's list.</param>
/// <param name="Align">LEFT (the default) or RIGHT.</param>
public sealed record LayoutColumn(
    [property: JsonPropertyName("header")] string Header,
    [property: JsonPropertyName("field")] string Field,
    [property: JsonPropertyName("align")] string? Align = null);

/// <summary>The fields a layout uses: those it needs, those only its optional blocks use, and its lists with the item fields each table reads.</summary>
public sealed record LayoutFields(IReadOnlyList<string> Required, IReadOnlyList<string> Optional, IReadOnlyDictionary<string, IReadOnlyList<string>> Lists)
{
    /// <summary>Every field, each list's item fields as list.field, for the merge field dictionary's sensitivity (DOC-004).</summary>
    public IReadOnlyList<string> All =>
    [
        .. Required.Concat(Optional).Concat(Lists.SelectMany(l => l.Value.Select(f => $"{l.Key}.{f}"))).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),
    ];
}

public static class TemplateLayouts
{
    public const string Format = "layout/1";

    /// <summary>How body_ref names a layout: document:{id}, a TEMPLATE_CONTENT document (V0173).</summary>
    public const string BodyRefPrefix = "document:";

    public const string MimeType = "application/json";

    public static readonly IReadOnlyList<string> BlockTypes = ["HEADING", "TEXT", "FIELDS", "TABLE", "CLAUSES", "SIGNATURE"];
    public static readonly IReadOnlyList<string> PageSizes = ["A4", "A5", "LETTER"];

    private const int MostBlocks = 200;
    private const int MostColumns = 12;
    private const int LongestText = 4000;

    private static readonly Regex Field = new(@"\{([a-z][a-z0-9_.]{0,59})\}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex FieldName = new("^[a-z][a-z0-9_.]{0,59}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The body_ref of a layout document.</summary>
    public static string BodyRef(Guid documentId) => $"{BodyRefPrefix}{documentId}";

    /// <summary>The document a body_ref names, or null when it names none (a template from before layouts: the default layout, OQ-238).</summary>
    public static Guid? DocumentOf(string? bodyRef) =>
        bodyRef is not null && bodyRef.StartsWith(BodyRefPrefix, StringComparison.Ordinal) && Guid.TryParse(bodyRef[BodyRefPrefix.Length..], out var id) ? id : null;

    /// <summary>Whether a body_ref is meant to name a layout document (it starts document:), whether or not it names one well.</summary>
    public static bool NamesALayout(string? bodyRef) => bodyRef is not null && bodyRef.StartsWith(BodyRefPrefix, StringComparison.Ordinal);

    /// <summary>The fields a text uses, in order of first use.</summary>
    public static IEnumerable<string> FieldsIn(string? text) =>
        text is null ? [] : Field.Matches(text).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal);

    /// <summary>A layout from JSON, checked; a refusal names each problem with its place (blocks[2].source, say).</summary>
    public static Result<TemplateLayout> Parse(JsonElement json)
    {
        TemplateLayout? layout;
        try
        {
            layout = json.Deserialize<TemplateLayout>(Json);
        }
        catch (JsonException e)
        {
            return Invalid([$"The layout is not in the layout/1 format: {e.Message.Split(" Path:")[0]}{(e.Path is { } path ? $" (at {path})" : "")}"]);
        }

        if (layout is null)
        {
            return Invalid(["The layout is empty."]);
        }

        var errors = Validate(layout);
        return errors.Count > 0 ? Invalid(errors) : layout;
    }

    /// <summary>A stored layout's bytes (UTF-8 JSON), checked.</summary>
    public static Result<TemplateLayout> Parse(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            return Parse(document.RootElement);
        }
        catch (JsonException)
        {
            return Invalid(["The template body is not a layout (not JSON)."]);
        }
    }

    /// <summary>The layout as it is stored: the checked model written back, so what is kept is only what the format reads.</summary>
    public static byte[] Serialize(TemplateLayout layout) => JsonSerializer.SerializeToUtf8Bytes(layout, Json);

    public static JsonElement ToJson(TemplateLayout layout) => JsonSerializer.SerializeToElement(layout, Json);

    public static IReadOnlyList<string> Validate(TemplateLayout layout)
    {
        var errors = new List<string>();
        if (layout.Format != Format)
        {
            errors.Add($"format: must be {Format}.");
        }

        if (layout.Page is { } page)
        {
            if (page.Size is { } size && !PageSizes.Contains(size))
            {
                errors.Add($"page.size: one of {string.Join(", ", PageSizes)}.");
            }

            if (page.Orientation is { } orientation && orientation is not ("PORTRAIT" or "LANDSCAPE"))
            {
                errors.Add("page.orientation: PORTRAIT or LANDSCAPE.");
            }

            if (page.MarginsMm is { } m && new[] { m.Top, m.Right, m.Bottom, m.Left }.Any(v => v is < 5 or > 50))
            {
                errors.Add("page.marginsMm: each margin is 5 to 50 millimetres.");
            }
        }

        Text(errors, "header.text", layout.Header?.Text, 500);
        Text(errors, "footer.text", layout.Footer?.Text, 500);
        if (layout.Blocks is null || layout.Blocks.Count == 0)
        {
            errors.Add("blocks: at least one block.");
            return errors;
        }

        if (layout.Blocks.Count > MostBlocks)
        {
            errors.Add($"blocks: at most {MostBlocks}.");
        }

        for (var i = 0; i < layout.Blocks.Count; i++)
        {
            Block(errors, $"blocks[{i}]", layout.Blocks[i]);
        }

        return errors;
    }

    private static void Block(List<string> errors, string at, LayoutBlock block)
    {
        if (block is null || !BlockTypes.Contains(block.Type))
        {
            errors.Add($"{at}.type: one of {string.Join(", ", BlockTypes)}.");
            return;
        }

        switch (block.Type)
        {
            case "HEADING" or "TEXT":
                if (string.IsNullOrWhiteSpace(block.Text))
                {
                    errors.Add($"{at}.text: a {block.Type} block has text.");
                }

                Text(errors, $"{at}.text", block.Text, LongestText);
                break;
            case "FIELDS":
                if (block.Rows is not { Count: > 0 } rows)
                {
                    errors.Add($"{at}.rows: a FIELDS block has at least one row.");
                    break;
                }

                for (var r = 0; r < rows.Count; r++)
                {
                    if (rows[r] is null || string.IsNullOrWhiteSpace(rows[r].Label) || string.IsNullOrWhiteSpace(rows[r].Value))
                    {
                        errors.Add($"{at}.rows[{r}]: a label and a value.");
                        continue;
                    }

                    Text(errors, $"{at}.rows[{r}].label", rows[r].Label, 200);
                    Text(errors, $"{at}.rows[{r}].value", rows[r].Value, 1000);
                }

                break;
            case "TABLE":
                if (block.Source is null || !FieldName.IsMatch(block.Source))
                {
                    errors.Add($"{at}.source: the list field the rows come from (lower case letters, digits, _ and .).");
                }

                if (block.Columns is not { Count: > 0 } columns || columns.Count > MostColumns)
                {
                    errors.Add($"{at}.columns: 1 to {MostColumns} columns.");
                    break;
                }

                for (var c = 0; c < columns.Count; c++)
                {
                    if (columns[c] is null || string.IsNullOrWhiteSpace(columns[c].Header) || columns[c].Field is null || !FieldName.IsMatch(columns[c].Field))
                    {
                        errors.Add($"{at}.columns[{c}]: a header and the field of each item it shows.");
                    }
                    else if (columns[c].Align is { } align && align is not ("LEFT" or "RIGHT"))
                    {
                        errors.Add($"{at}.columns[{c}].align: LEFT or RIGHT.");
                    }
                }

                Text(errors, $"{at}.emptyText", block.EmptyText, 500);
                break;
            case "CLAUSES":
                Text(errors, $"{at}.emptyText", block.EmptyText, 500);
                break;
            case "SIGNATURE":
                Text(errors, $"{at}.label", block.Label, 200);
                break;
        }
    }

    private static void Text(List<string> errors, string at, string? text, int longest)
    {
        if (text is not null && (text.Length > longest || text.Any(ch => char.IsControl(ch) && ch != '\n')))
        {
            errors.Add($"{at}: at most {longest} characters, without control characters but new lines.");
        }
    }

    /// <summary>The fields a layout uses (each block's, its header's and footer's).</summary>
    public static LayoutFields FieldsOf(TemplateLayout layout)
    {
        var required = new List<string>();
        var optional = new List<string>();
        var lists = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        required.AddRange(FieldsIn(layout.Header?.Text));
        required.AddRange(FieldsIn(layout.Footer?.Text));
        foreach (var block in layout.Blocks)
        {
            var into = block.Optional ? optional : required;
            into.AddRange(BlockScalars(block));
            if (block.Type == "TABLE" && block.Source is { } source)
            {
                into.Add(source);
                lists[source] = [.. (lists.GetValueOrDefault(source) ?? []).Concat(block.Columns?.Select(c => c.Field) ?? []).Distinct(StringComparer.Ordinal)];
            }
        }

        var needed = required.Distinct(StringComparer.Ordinal).ToList();
        return new LayoutFields(needed, [.. optional.Distinct(StringComparer.Ordinal).Except(needed, StringComparer.Ordinal)], lists);
    }

    private static IEnumerable<string> BlockScalars(LayoutBlock block) => block.Type switch
    {
        "HEADING" or "TEXT" => FieldsIn(block.Text),
        "FIELDS" => block.Rows?.SelectMany(r => FieldsIn(r.Value)) ?? [],
        "TABLE" or "CLAUSES" => FieldsIn(block.EmptyText),
        "SIGNATURE" => FieldsIn(block.Label),
        _ => [],
    };

    /// <summary>
    /// The platform's default layout, for a template whose body names no layout (made before layouts; OQ-238): its document type as the heading, then each
    /// merge field with its value, and a list field as a table of its items' fields.
    /// TODO(spec): whether such a template is drawn in this default layout or parks until a layout is approved (OQ-238).
    /// </summary>
    public static TemplateLayout Default(TemplateDefinition template, IReadOnlyDictionary<string, JsonElement> data)
    {
        var blocks = new List<LayoutBlock> { new("HEADING", Humanise(template.DocumentType)) };
        var scalars = template.MergeFields.Where(f => !(data.TryGetValue(f, out var v) && v.ValueKind == JsonValueKind.Array)).ToList();
        if (scalars.Count > 0)
        {
            blocks.Add(new LayoutBlock("FIELDS", Rows: [.. scalars.Select(f => new LayoutFieldRow(Humanise(f), "{" + f + "}"))]));
        }

        foreach (var list in template.MergeFields.Where(f => data.TryGetValue(f, out var v) && v.ValueKind == JsonValueKind.Array))
        {
            var keys = data[list].EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).SelectMany(i => i.EnumerateObject().Select(p => p.Name))
                .Where(k => FieldName.IsMatch(k)).Distinct(StringComparer.Ordinal).Take(MostColumns).ToList();
            blocks.Add(new LayoutBlock("HEADING", Humanise(list)));
            blocks.Add(keys.Count == 0
                ? new LayoutBlock("TEXT", "-")
                : new LayoutBlock("TABLE", Source: list, Columns: [.. keys.Select(k => new LayoutColumn(Humanise(k), k))], EmptyText: "-"));
        }

        return new TemplateLayout(Format, LayoutPage.Default, new LayoutHeader(true, true, null), new LayoutFooter($"{template.TemplateCode} v{template.Version}", true), blocks);
    }

    /// <summary>POLICY_SCHEDULE or policy_number as "Policy schedule", "Policy number".</summary>
    public static string Humanise(string code)
    {
        var words = code.Replace('.', ' ').Replace('_', ' ').Trim().ToLowerInvariant();
        return words.Length == 0 ? code : char.ToUpperInvariant(words[0]) + words[1..];
    }

    private static Error Invalid(IReadOnlyList<string> errors) =>
        Error.Validation(DocumentErrorCodes.TemplateLayoutInvalid, string.Join(" ", errors.Take(20)));
}

/// <summary>A document as it is drawn: the page, header and footer, and its blocks with the merge values in place (a plan for the PDF renderer).</summary>
public sealed record DocumentPlan(string Title, LayoutPage Page, PlannedHeader Header, PlannedFooter Footer, IReadOnlyList<PlannedBlock> Blocks);

public sealed record PlannedHeader(byte[]? Logo, IReadOnlyList<string> Letterhead, string? Text);

/// <param name="PageLabel">"Page {0} of {1}" in the document's language (OQ-238 item 6).</param>
public sealed record PlannedFooter(string? Text, bool PageNumbers, string PageLabel = "Page {0} of {1}");

/// <summary>A clause as a document prints it (DOC-007): its title and its wording, in the document's language, in the version in force on the policy version's date.</summary>
public sealed record PlannedClause(string Code, string Title, string Text);

/// <summary>
/// A block with its values: Text for HEADING and TEXT; Rows (label, value) for FIELDS; Columns, Right and Cells for TABLE; Rows (title, wording) for CLAUSES;
/// Text (a label) for SIGNATURE.
/// </summary>
public sealed record PlannedBlock(string Type, string? Text = null, IReadOnlyList<(string Label, string Value)>? Rows = null, IReadOnlyList<string>? Columns = null,
    IReadOnlyList<bool>? Right = null, IReadOnlyList<IReadOnlyList<string>>? Cells = null);

/// <summary>The tenant's letterhead as a layout draws it: the logo's bytes (only once its scan has cleared it) and its lines.</summary>
public sealed record Letterhead(byte[]? Logo, IReadOnlyList<string> Lines)
{
    public static readonly Letterhead None = new(null, []);
}

/// <summary>Merges data into a layout (DOC-005): every field it needs must be supplied, or the document is not drawn (DOCUMENT_MERGE_FIELD_MISSING, which parks; ADR-022).</summary>
public static class TemplateMerge
{
    /// <summary>The plan, or the missing fields (a list's as list[].field).</summary>
    /// <param name="clauses">The clauses the CLAUSES block prints (DOC-007); null when the document names none, and the block then draws nothing.</param>
    public static Result<DocumentPlan> Plan(TemplateDefinition template, TemplateLayout layout, Letterhead letterhead, IReadOnlyDictionary<string, JsonElement> data,
        IReadOnlyList<PlannedClause>? clauses = null)
    {
        var format = DocumentFormats.For(template.Language);
        var fields = TemplateLayouts.FieldsOf(layout);
        var missing = template.MergeFields.Concat(fields.Required).Distinct(StringComparer.Ordinal).Where(f => !data.ContainsKey(f)).ToList();
        foreach (var block in layout.Blocks.Where(b => !b.Optional && b.Type == "TABLE" && b.Source is not null && data.ContainsKey(b.Source)))
        {
            missing.AddRange(MissingInRows(block, data[block.Source!]));
        }

        if (missing.Count > 0)
        {
            return Error.Validation(DocumentErrorCodes.MergeFieldMissing, $"Template {template.TemplateCode} needs {string.Join(", ", missing.Distinct(StringComparer.Ordinal))}.");
        }

        var blocks = new List<PlannedBlock>();
        foreach (var block in layout.Blocks)
        {
            if (block.Optional && (TemplateLayoutsUses(block).Any(f => !data.ContainsKey(f)) || (block.Type == "TABLE" && MissingInRows(block, data[block.Source!]).Any())))
            {
                continue;
            }

            if (Planned(block, data, format, clauses) is { } planned)
            {
                blocks.Add(planned);
            }
        }

        var header = layout.HeaderOrDefault;
        var footer = layout.FooterOrDefault;
        return new DocumentPlan(TemplateLayouts.Humanise(template.DocumentType), layout.PageOrDefault,
            new PlannedHeader(header.Logo ? letterhead.Logo : null, header.Letterhead ? letterhead.Lines : [], Merge(header.Text, data, format)),
            new PlannedFooter(Merge(footer.Text, data, format), footer.PageNumbers, format.Page), blocks);
    }

    private static IEnumerable<string> TemplateLayoutsUses(LayoutBlock block)
    {
        var fields = TemplateLayouts.FieldsOf(new TemplateLayout(TemplateLayouts.Format, null, null, null, [block with { Optional = false }]));
        return fields.Required;
    }

    private static IEnumerable<string> MissingInRows(LayoutBlock block, JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array)
        {
            return [$"{block.Source} (a list)"];
        }

        var columns = block.Columns ?? [];
        return list.EnumerateArray()
            .SelectMany(row => columns.Where(c => row.ValueKind != JsonValueKind.Object || !row.TryGetProperty(c.Field, out _)).Select(c => $"{block.Source}[].{c.Field}"))
            .Distinct(StringComparer.Ordinal).ToList();
    }

    private static PlannedBlock? Planned(LayoutBlock block, IReadOnlyDictionary<string, JsonElement> data, DocumentFormat format, IReadOnlyList<PlannedClause>? clauses) => block.Type switch
    {
        "HEADING" or "TEXT" => new PlannedBlock(block.Type, Merge(block.Text, data, format)),
        "FIELDS" => new PlannedBlock("FIELDS", Rows: [.. (block.Rows ?? []).Select(r => (r.Label, Merge(r.Value, data, format) ?? ""))]),
        "TABLE" => Table(block, data, format),
        // DOC-007: the policy version's clauses; a document that names none (a Life or Health document, OQ-244 item 10) draws nothing.
        "CLAUSES" => clauses is null ? null
            : clauses.Count == 0 ? (Merge(block.EmptyText, data, format) is { } none ? new PlannedBlock("TEXT", none) : null)
            : new PlannedBlock("CLAUSES", Rows: [.. clauses.Select(c => (c.Title, c.Text))]),
        // TODO(spec): the signature block is filled by signing (DOC-005 second half, OQ-235 slice 4); until then it keeps its space, with its label.
        "SIGNATURE" => new PlannedBlock("SIGNATURE", Merge(block.Label, data, format)),
        _ => null,
    };

    private static PlannedBlock Table(LayoutBlock block, IReadOnlyDictionary<string, JsonElement> data, DocumentFormat format)
    {
        var columns = block.Columns ?? [];
        var rows = data[block.Source!].EnumerateArray().Select(row => (IReadOnlyList<string>)[.. columns.Select(c => format.Value(row.GetProperty(c.Field)))]).ToList();
        if (rows.Count == 0 && Merge(block.EmptyText, data, format) is { } empty)
        {
            return new PlannedBlock("TEXT", empty);
        }

        return new PlannedBlock("TABLE", Columns: [.. columns.Select(c => c.Header)], Right: [.. columns.Select(c => c.Align == "RIGHT")], Cells: rows);
    }

    /// <summary>
    /// A text with each {field} replaced by its value in the document's language (<see cref="DocumentFormat.Value"/>); a field the data hasn't is left as
    /// written (only an optional block's can be).
    /// </summary>
    public static string? Merge(string? text, IReadOnlyDictionary<string, JsonElement> data, DocumentFormat format) =>
        text is null ? null : System.Text.RegularExpressions.Regex.Replace(text, @"\{([a-z][a-z0-9_.]{0,59})\}",
            m => data.TryGetValue(m.Groups[1].Value, out var value) ? format.Value(value) : m.Value, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Whether the layout prints clauses (a CLAUSES block, DOC-007).</summary>
    public static bool PrintsClauses(TemplateLayout layout) => layout.Blocks.Any(b => b.Type == "CLAUSES");

    /// <summary>Two sample clauses for a preview of a layout that prints clauses (DOC-007), otherwise none.</summary>
    public static IReadOnlyList<PlannedClause>? SampleClauses(TemplateLayout layout) =>
        PrintsClauses(layout) ? [.. Enumerable.Range(1, 2).Select(n => new PlannedClause($"[clause {n}]", $"[clause {n} title]", $"[clause {n} wording]"))] : null;

    /// <summary>
    /// Sample data for a preview (DOC-005): each field the layout uses as [field], and each list as two items of [list.field]. Values the administrator
    /// gives are used as they are.
    /// </summary>
    public static IReadOnlyDictionary<string, JsonElement> Sample(TemplateLayout layout, IReadOnlyList<string> mergeFields, IReadOnlyDictionary<string, JsonElement> given)
    {
        var fields = TemplateLayouts.FieldsOf(layout);
        var data = new Dictionary<string, JsonElement>(given, StringComparer.Ordinal);
        foreach (var field in mergeFields.Concat(fields.Required).Concat(fields.Optional).Distinct(StringComparer.Ordinal))
        {
            if (data.ContainsKey(field))
            {
                continue;
            }

            data[field] = fields.Lists.TryGetValue(field, out var items)
                ? JsonSerializer.SerializeToElement(Enumerable.Range(1, 2).Select(n => items.ToDictionary(i => i, i => $"[{field}.{i} {n.ToString(CultureInfo.InvariantCulture)}]")))
                : JsonSerializer.SerializeToElement($"[{field}]");
        }

        return data;
    }
}
