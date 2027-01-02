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
using System.Text.RegularExpressions;

namespace Insys.Documents.Application;

/// <summary>
/// How a generated document prints its values in its language (OQ-238 item 6, Ade, 2 January 2027; NFR-022), as the console does (D-36): an amount's
/// digits grouped by thousands with the language's separators and the decimals it was sent with, a business date with the language's month names, Yes
/// and No, and "Page n of m". The formats are data, not culture data from the runtime (the platform runs with invariant globalization): English is
/// below, and each other language is a file, <c>i18n/&lt;language&gt;/document-formats.json</c>, so adding one needs no code. A language with no file prints
/// as English.
/// </summary>
/// <param name="Page">"Page {0} of {1}": the page and the page count.</param>
/// <param name="SignedBy">"Digitally signed by {0} on {1}": a signed document's visible signature block (DOC-005), the signer and the business date.</param>
public sealed partial record DocumentFormat(string Language, string DecimalSeparator, string GroupSeparator, string DatePattern, IReadOnlyList<string> Months,
    IReadOnlyList<string> MonthsAbbreviated, string Yes, string No, string Page, string SignedBy)
{
    private NumberFormatInfo? _numbers;
    private DateTimeFormatInfo? _dates;

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex BusinessDate();

    private NumberFormatInfo Numbers => _numbers ??= new NumberFormatInfo
    {
        NumberDecimalSeparator = DecimalSeparator, NumberGroupSeparator = GroupSeparator, NumberGroupSizes = [3], NegativeSign = "-", NumberNegativePattern = 1,
    };

    private DateTimeFormatInfo Dates => _dates ??= DateFormat();

    private DateTimeFormatInfo DateFormat()
    {
        var format = (DateTimeFormatInfo)CultureInfo.InvariantCulture.DateTimeFormat.Clone();
        string[] months = [.. Months, ""];
        string[] abbreviated = [.. MonthsAbbreviated, ""];
        format.MonthNames = months;
        format.MonthGenitiveNames = months;
        format.AbbreviatedMonthNames = abbreviated;
        format.AbbreviatedMonthGenitiveNames = abbreviated;
        return format;
    }

    /// <summary>A number with its digits grouped and the decimals it was sent with: 250000.00 is "250,000.00" in English, "250 000,00" in French.</summary>
    public string Number(decimal value) => value.ToString("N" + value.Scale.ToString(CultureInfo.InvariantCulture), Numbers);

    /// <summary>A business date, a calendar date: "25 Oct 2026" in English, "25 oct. 2026" in French.</summary>
    public string Date(DateOnly date) => date.ToString(DatePattern, Dates);

    public string PageOf(int page, int pages) => string.Format(CultureInfo.InvariantCulture, Page, page, pages);

    /// <summary>A signed document's visible block (DOC-005): who signed it, as its certificate names them, and the business date it was signed on.</summary>
    public string SignedByOn(string signer, DateOnly date) => string.Format(CultureInfo.InvariantCulture, SignedBy, signer, Date(date));

    /// <summary>
    /// A merge value as text: a number as <see cref="Number"/>, a string that is a business date (yyyy-MM-dd) as <see cref="Date"/>, any other string as it
    /// is, true and false as Yes and No, null as empty. TODO(spec): a date and time, or a number sent as a string, is printed as sent (OQ-244 item 9).
    /// </summary>
    public string Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() is { } text && BusinessDate().IsMatch(text)
                                && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? Date(date)
            : value.GetString() ?? "",
        JsonValueKind.Number => value.TryGetDecimal(out var number) ? Number(number) : value.GetRawText(),
        JsonValueKind.True => Yes,
        JsonValueKind.False => No,
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        _ => value.GetRawText(),
    };
}

public static class DocumentFormats
{
    public static readonly DocumentFormat English = new("en", ".", ",", "d MMM yyyy",
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"],
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"], "Yes", "No", "Page {0} of {1}",
        "Digitally signed by {0} on {1}");

    private static readonly Lazy<IReadOnlyDictionary<string, DocumentFormat>> Files = new(Load);

    /// <summary>The languages with a format file, English aside.</summary>
    public static IReadOnlyCollection<string> Languages => [.. Files.Value.Keys];

    /// <summary>The document language's formats (its code, "fr"; a regional tag, "fr-CI", reads its language's), or English's when it has none.</summary>
    public static DocumentFormat For(string? language)
    {
        var code = (language ?? "").Split('-')[0].ToLowerInvariant();
        return Files.Value.GetValueOrDefault(code) ?? English;
    }

    private static Dictionary<string, DocumentFormat> Load()
    {
        var formats = new Dictionary<string, DocumentFormat>(StringComparer.Ordinal);
        var assembly = typeof(DocumentFormats).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(n => n.Replace('\\', '/') is var name && name.StartsWith("i18n/", StringComparison.Ordinal) && name.EndsWith("/document-formats.json", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var file = JsonDocument.Parse(stream);
            var root = file.RootElement;
            string Text(string name) => root.GetProperty(name).GetString() ?? throw new InvalidOperationException($"{resource}: {name} is missing.");
            IReadOnlyList<string> Twelve(string name)
            {
                var names = root.GetProperty(name).EnumerateArray().Select(e => e.GetString() ?? "").ToList();
                return names.Count == 12 && names.All(n => n.Length > 0) ? names : throw new InvalidOperationException($"{resource}: {name} has twelve months.");
            }

            var language = Text("language");
            formats[language] = new DocumentFormat(language, Text("decimalSeparator"), Text("groupSeparator"), Text("datePattern"), Twelve("months"), Twelve("monthsAbbreviated"),
                Text("yes"), Text("no"), Text("page"), Text("signedBy"));
        }

        return formats;
    }
}
