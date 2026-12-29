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
using ClosedXML.Excel;
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.Compliance.Application;

namespace Insys.Compliance.Infrastructure.Reports;

/// <summary>
/// A run's export as XLSX (RPT-003, ClosedXML, ADR-029): one sheet with the title, tenant and run, the parameters, a header row, the rows as
/// typed cells (dates as dates, amounts as numbers beside their currency column) and the totals, per currency for money, as the run gave them.
/// Text is written as text, never as a formula.
/// </summary>
public static class ReportXlsx
{
    private const string MoneyFormat = "#,##0.00";
    private const string IntegerFormat = "#,##0";
    private const string DecimalFormat = "#,##0.##########";
    private const string PercentFormat = "0.00%";
    private const string DateFormat = "yyyy-mm-dd";
    private const string MonthFormat = "yyyy-mm";

    public static byte[] Write(ReportDocument d)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(d.ReportCode);
        var row = 1;
        sheet.Cell(row, 1).Value = d.Title;
        sheet.Cell(row, 1).Style.Font.SetBold().Font.SetFontSize(14);
        row++;
        if (d.Tenant is not null)
        {
            Pair(sheet, row++, ReportDocument.Labels.Tenant, d.Tenant);
        }

        Pair(sheet, row++, ReportDocument.Labels.Run, d.RanAtText);
        sheet.Cell(row, 1).Value = ReportDocument.Labels.BusinessDate;
        sheet.Cell(row, 1).Style.Font.SetBold();
        sheet.Cell(row, 2).Value = d.BusinessDate.ToDateTime(TimeOnly.MinValue);
        sheet.Cell(row, 2).Style.DateFormat.Format = DateFormat;
        sheet.Cell(row, 2).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
        row++;
        if (d.Parameters.Count > 0)
        {
            sheet.Cell(row++, 1).SetValue(ReportDocument.Labels.Parameters).Style.Font.SetBold();
            foreach (var p in d.Parameters)
            {
                sheet.Cell(row, 1).Value = p.Label;
                sheet.Cell(row++, 2).Value = p.Value;
            }
        }

        if (d.Masked.Count > 0)
        {
            Pair(sheet, row++, ReportDocument.Labels.Withheld, string.Join(", ", d.Masked.Select(d.LabelOf)));
        }

        row++;
        var header = row;
        for (var c = 0; c < d.Columns.Count; c++)
        {
            var cell = sheet.Cell(header, c + 1);
            cell.Value = d.Columns[c].Label;
            cell.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#E7E9EE")).Border.SetBottomBorder(XLBorderStyleValues.Thin);
            if (ReportCells.IsNumber(d.Columns[c]))
            {
                cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
            }
        }

        foreach (var values in d.Rows)
        {
            row++;
            for (var c = 0; c < d.Columns.Count && c < values.Count; c++)
            {
                Typed(sheet.Cell(row, c + 1), ReportCells.Typed(d.Columns[c], values[c]));
            }
        }

        var last = row;
        // Format each column once, over its rows, rather than cell by cell.
        for (var c = 0; c < d.Columns.Count && d.Rows.Count > 0; c++)
        {
            if (Format(d.Columns[c].Kind) is { } format)
            {
                var range = sheet.Range(header + 1, c + 1, last, c + 1);
                if (d.Columns[c].Kind is ReportColumnKind.Date or ReportColumnKind.Month)
                {
                    range.Style.DateFormat.Format = format;
                }
                else
                {
                    range.Style.NumberFormat.Format = format;
                }
            }
        }

        if (d.Rows.Count > 0)
        {
            sheet.Range(header, 1, last, d.Columns.Count).SetAutoFilter();
        }

        sheet.SheetView.FreezeRows(header);
        if (d.Totals.Count > 0)
        {
            row = last + 2;
            sheet.Cell(row++, 1).SetValue(ReportDocument.Labels.Totals).Style.Font.SetBold();
            string[] heads = [ReportDocument.Labels.Column, ReportDocument.Labels.Total, ReportDocument.Labels.Currency, ReportDocument.Labels.Value];
            for (var c = 0; c < heads.Length; c++)
            {
                sheet.Cell(row, c + 1).SetValue(heads[c]).Style.Font.SetBold().Border.SetBottomBorder(XLBorderStyleValues.Thin);
            }

            foreach (var t in d.Totals)
            {
                row++;
                var column = d.Columns.FirstOrDefault(x => x.Name == t.Column) ?? new ReportColumn(t.Column, t.Column, ReportColumnKind.Decimal);
                sheet.Cell(row, 1).Value = column.Label;
                sheet.Cell(row, 2).Value = t.Kind == "COUNT" ? "Count" : "Sum";
                sheet.Cell(row, 3).Value = t.Currency ?? "";
                var value = sheet.Cell(row, 4);
                value.Value = t.Value;
                value.Style.NumberFormat.Format = t.Kind == "COUNT" ? IntegerFormat : Format(column.Kind) ?? DecimalFormat;
            }
        }

        Widths(sheet, d);
        workbook.Properties.Title = d.Title;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Pair(IXLWorksheet sheet, int row, string label, string value)
    {
        sheet.Cell(row, 1).SetValue(label).Style.Font.SetBold();
        sheet.Cell(row, 2).Value = value;
    }

    private static void Typed(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null:
                return;
            case long l:
                cell.Value = l;
                return;
            case decimal m:
                cell.Value = m;
                return;
            case DateOnly date:
                cell.Value = date.ToDateTime(TimeOnly.MinValue);
                return;
            default:
                // SetValue of a string is always text: a value that looks like a formula stays text (BR-133's concern for CSV).
                cell.Value = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
                return;
        }
    }

    private static string? Format(ReportColumnKind kind) => kind switch
    {
        ReportColumnKind.Money => MoneyFormat,
        ReportColumnKind.Integer => IntegerFormat,
        ReportColumnKind.Decimal => DecimalFormat,
        ReportColumnKind.Percent => PercentFormat,
        ReportColumnKind.Date => DateFormat,
        ReportColumnKind.Month => MonthFormat,
        _ => null,
    };

    /// <summary>Column widths from the longest text among the header and the first rows, without measuring fonts (fast for 10,000 rows).</summary>
    private static void Widths(IXLWorksheet sheet, ReportDocument d)
    {
        for (var c = 0; c < d.Columns.Count; c++)
        {
            var longest = d.Rows.Take(500).Select(r => c < r.Count ? ReportCells.Text(d.Columns[c], ReportCells.Typed(d.Columns[c], r[c])).Length : 0)
                .Append(d.Columns[c].Label.Length + 3).Max();
            sheet.Column(c + 1).Width = Math.Clamp(longest + 2, 10, 60);
        }
    }
}
