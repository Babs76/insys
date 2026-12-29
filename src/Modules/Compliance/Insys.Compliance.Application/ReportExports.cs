/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Compliance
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
using Insys.BuildingBlocks.Contracts.Reports;

namespace Insys.Compliance.Application;

/// <summary>The format of a report run's export (RPT-003): CSV, the default, as before; XLSX and PDF (ADR-029).</summary>
public enum ReportExportFormat
{
    Csv,
    Xlsx,
    Pdf,
}

public static class ReportExportFormats
{
    public const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string PdfType = "application/pdf";
}

/// <summary>
/// A run's result as an XLSX or PDF export lays it out: what the run already returns (its rows masked as run, its totals), with the
/// descriptor's labels and kinds, the report's name in the request's language, the tenant's name and when it ran. Nothing more is read.
/// </summary>
/// <param name="Columns">The run's columns in order, each with its descriptor's label and kind (TEXT for a column the descriptor no longer has).</param>
/// <param name="Parameters">The run's parameters, labelled from the descriptor, in its order.</param>
public sealed record ReportDocument(string Title, string ReportCode, Guid RunId, string? Tenant, DateTimeOffset RanAt, DateOnly BusinessDate,
    IReadOnlyList<ReportDocumentParameter> Parameters, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<JsonElement>> Rows,
    IReadOnlyList<ReportTotalValue> Totals, IReadOnlyList<string> Masked)
{
    /// <summary>The fixed labels of an export. English, as the CSV's are: only the report's name follows the request's language (French plan 3b).</summary>
    public static class Labels
    {
        public const string Tenant = "Tenant";
        public const string Run = "Run";
        public const string BusinessDate = "Business date";
        public const string Parameters = "Parameters";
        public const string Totals = "Totals";
        public const string Column = "Column";
        public const string Total = "Total";
        public const string Currency = "Currency";
        public const string Value = "Value";
        public const string Withheld = "Withheld by data classification";
        public const string NoRows = "No rows.";
        public const string Page = "Page {0} of {1}";
    }

    public static ReportDocument From(ReportDescriptor? d, StoredReportResult result, string reportCode, Guid runId, string? title, string? tenant)
    {
        var columns = result.Columns.Select(name => d?.Columns.FirstOrDefault(c => c.Name == name) ?? new ReportColumn(name, name, ReportColumnKind.Text)).ToList();
        var parameters = result.Parameters
            .OrderBy(p => d?.Parameters.ToList().FindIndex(x => x.Name == p.Key) is { } i and >= 0 ? i : int.MaxValue).ThenBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new ReportDocumentParameter(d?.Parameters.FirstOrDefault(x => x.Name == p.Key)?.Label ?? p.Key, p.Value)).ToList();
        return new ReportDocument(title ?? d?.Name ?? reportCode, reportCode, runId, tenant, result.RanAt, result.BusinessDate, parameters, columns, result.Rows,
            result.Totals, result.Masked);
    }

    /// <summary>A column's label, by its name; the name itself when the run has no such column.</summary>
    public string LabelOf(string column) => Columns.FirstOrDefault(c => c.Name == column)?.Label ?? column;

    /// <summary>When the run ran, in UTC, as the export shows it.</summary>
    public string RanAtText => RanAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
}

public sealed record ReportDocumentParameter(string Label, string Value);

/// <summary>A run's stored values read back by their column's kind, so an export writes dates as dates and amounts as numbers.</summary>
public static class ReportCells
{
    /// <summary>
    /// The value as its kind: long (INTEGER), decimal (DECIMAL, MONEY, PERCENT), DateOnly (DATE, and MONTH as its first day), string otherwise,
    /// or null. A value that doesn't read as its kind is kept as text, never dropped.
    /// </summary>
    public static object? Typed(ReportColumn column, JsonElement value)
    {
        var inv = CultureInfo.InvariantCulture;
        switch (value.ValueKind)
        {
            case JsonValueKind.Null or JsonValueKind.Undefined:
                return null;
            case JsonValueKind.Number when column.Kind == ReportColumnKind.Integer && value.TryGetInt64(out var whole):
                return whole;
            case JsonValueKind.Number when column.Kind is ReportColumnKind.Integer or ReportColumnKind.Decimal or ReportColumnKind.Money or ReportColumnKind.Percent
                                          && value.TryGetDecimal(out var number):
                return number;
            case JsonValueKind.String when column.Kind == ReportColumnKind.Date
                                          && DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", inv, DateTimeStyles.None, out var date):
                return date;
            case JsonValueKind.String when column.Kind == ReportColumnKind.Month
                                          && DateOnly.TryParseExact(value.GetString() + "-01", "yyyy-MM-dd", inv, DateTimeStyles.None, out var month):
                return month;
            case JsonValueKind.String:
                return value.GetString();
            case JsonValueKind.True:
                return "true";
            case JsonValueKind.False:
                return "false";
            default:
                return value.GetRawText();
        }
    }

    /// <summary>The value as text for a page: numbers with thousands separators, money to two places, percent as %, dates yyyy-MM-dd, months yyyy-MM.</summary>
    public static string Text(ReportColumn column, object? typed)
    {
        var inv = CultureInfo.InvariantCulture;
        return typed switch
        {
            null => "",
            long l => l.ToString("#,##0", inv),
            decimal m when column.Kind == ReportColumnKind.Money => m.ToString("#,##0.00", inv),
            decimal p when column.Kind == ReportColumnKind.Percent => (p * 100).ToString("#,##0.##", inv) + "%",
            decimal m when column.Kind == ReportColumnKind.Integer => m.ToString("#,##0.##", inv),
            decimal m => m.ToString("#,##0.##########", inv),
            DateOnly d when column.Kind == ReportColumnKind.Month => d.ToString("yyyy-MM", inv),
            DateOnly d => d.ToString("yyyy-MM-dd", inv),
            _ => Convert.ToString(typed, inv) ?? "",
        };
    }

    /// <summary>Whether a column's values are numbers, shown aligned right.</summary>
    public static bool IsNumber(ReportColumn column) => column.Kind is ReportColumnKind.Integer or ReportColumnKind.Decimal or ReportColumnKind.Money or ReportColumnKind.Percent;

    /// <summary>A total's value as text: a count as a whole number, a sum as its column's values are.</summary>
    public static string TotalText(ReportColumn column, ReportTotalValue total) => total.Kind == "COUNT"
        ? total.Value.ToString("#,##0", CultureInfo.InvariantCulture)
        : Text(column, total.Value);
}

/// <summary>Writes a run's export as XLSX (ClosedXML) or PDF (PDFsharp 6.2.4), in Compliance.Infrastructure (ADR-029). Never logs content.</summary>
public interface IReportDocumentWriter
{
    byte[] Xlsx(ReportDocument document);

    byte[] Pdf(ReportDocument document);
}
