/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : IntegrationTests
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
using ClosedXML.Excel;
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.Compliance.Application;
using Insys.Compliance.Infrastructure.Reports;
using UglyToad.PdfPig;

namespace Insys.IntegrationTests;

/// <summary>
/// RPT-003's XLSX and PDF exports (ADR-029), with no database: what a run returns, laid out. The XLSX is read back with ClosedXML (headers, typed
/// cells, totals per currency); the PDF with PdfPig (pages, text, landscape for wide tables).
/// </summary>
public sealed class ReportExportTests
{
    private static readonly ReportDescriptor Premiums = new("PREMIUMS", "Premiums", "Test", "Test",
        [new("toMonth", "To month", ReportParameterKind.Month, true, "this-month"), new("fromMonth", "From month", ReportParameterKind.Month, true, "this-month")],
        [
            new("holder", "Holder", ReportColumnKind.Text, Classification: "PERSONAL"), new("note", "Note", ReportColumnKind.Text),
            new("issuedOn", "Issued on", ReportColumnKind.Date), new("month", "Month", ReportColumnKind.Month),
            new("premium", "Premium", ReportColumnKind.Money, "currency"), new("currency", "Currency", ReportColumnKind.Code),
            new("policies", "Policies", ReportColumnKind.Integer), new("share", "Share", ReportColumnKind.Percent),
        ],
        [new("premium", ReportTotalKind.Sum), new("policies", ReportTotalKind.Sum), new("note", ReportTotalKind.Count)]);

    private static readonly IReadOnlyList<IReadOnlyList<object?>> Rows =
    [
        ["Ann", "=HYPERLINK(\"x\")", new DateOnly(2026, 12, 1), "2026-12", 100.00m, "ZAR", 2L, 0.25m],
        ["Ben", "Second", new DateOnly(2026, 12, 2), "2026-12", 50.50m, "ZAR", 1L, 0.5m],
        ["Cy", null, new DateOnly(2026, 12, 3), "2026-12", 30.00m, "USD", 1L, 1m],
    ];

    private static ReportDocument Document(ReportDescriptor d, IReadOnlyList<IReadOnlyList<object?>> rows, string? title = null)
    {
        var (shown, masked) = ReportShaping.Mask(d, rows);
        var stored = new StoredReportResult(StoredReportResult.Version, new DateTimeOffset(2026, 12, 29, 9, 30, 0, TimeSpan.Zero), new DateOnly(2026, 12, 29),
            new Dictionary<string, string> { ["fromMonth"] = "2026-01", ["toMonth"] = "2026-12" }, [.. d.Columns.Select(c => c.Name)],
            [.. shown.Select(r => (IReadOnlyList<JsonElement>)[.. r.Select(v => JsonSerializer.SerializeToElement(v, JsonSerializerOptions.Web))])],
            ReportShaping.Totals(d, rows), masked);
        return ReportDocument.From(d, stored, d.Code, Guid.CreateVersion7(), title, "Test Insurer Ltd");
    }

    private static IXLWorksheet Sheet(byte[] xlsx) => new XLWorkbook(new MemoryStream(xlsx)).Worksheet(1);

    private static IXLCell Find(IXLWorksheet sheet, string text) => sheet.CellsUsed().First(c => c.GetValue<string>() == text);

    [Fact]
    public void TheXlsx_HasTheTitleParametersAndHeader_AndTypedCells_RPT003()
    {
        var sheet = Sheet(ReportXlsx.Write(Document(Premiums, Rows, "Primes")));
        sheet.Name.ShouldBe("PREMIUMS");
        sheet.Cell(1, 1).GetString().ShouldBe("Primes", "the report's name in the request's language, as GET /reports gives it");
        Find(sheet, "Tenant").CellRight().GetString().ShouldBe("Test Insurer Ltd");
        Find(sheet, "Business date").CellRight().GetDateTime().ShouldBe(new DateTime(2026, 12, 29));
        var from = Find(sheet, "From month");
        from.CellRight().GetString().ShouldBe("2026-01");
        from.Address.RowNumber.ShouldBeGreaterThan(Find(sheet, "To month").Address.RowNumber, "the descriptor's order (to, then from), not the stored one");
        Find(sheet, "Withheld by data classification").CellRight().GetString().ShouldBe("Holder");

        var header = Find(sheet, "Issued on").Address.RowNumber;
        sheet.Row(header).CellsUsed().Select(c => c.GetString()).ShouldBe(["Holder", "Note", "Issued on", "Month", "Premium", "Currency", "Policies", "Share"]);
        var first = sheet.Row(header + 1);
        first.Cell(1).IsEmpty().ShouldBeTrue("a PERSONAL column is masked, as in the run (OQ-206)");
        first.Cell(2).DataType.ShouldBe(XLDataType.Text);
        first.Cell(2).GetString().ShouldBe("=HYPERLINK(\"x\")");
        first.Cell(2).HasFormula.ShouldBeFalse("text that looks like a formula stays text");
        first.Cell(3).DataType.ShouldBe(XLDataType.DateTime);
        first.Cell(3).GetDateTime().ShouldBe(new DateTime(2026, 12, 1));
        first.Cell(3).Style.DateFormat.Format.ShouldBe("yyyy-mm-dd");
        first.Cell(4).GetDateTime().ShouldBe(new DateTime(2026, 12, 1), "a month is its first day, shown yyyy-mm");
        first.Cell(4).Style.DateFormat.Format.ShouldBe("yyyy-mm");
        first.Cell(5).DataType.ShouldBe(XLDataType.Number);
        first.Cell(5).GetValue<decimal>().ShouldBe(100.00m);
        first.Cell(5).Style.NumberFormat.Format.ShouldBe("#,##0.00");
        first.Cell(6).GetString().ShouldBe("ZAR", "the currency column is kept beside the amount");
        first.Cell(7).GetValue<long>().ShouldBe(2);
        first.Cell(8).GetValue<decimal>().ShouldBe(0.25m);
        first.Cell(8).Style.NumberFormat.Format.ShouldBe("0.00%");
        sheet.Row(header + 3).Cell(2).IsEmpty().ShouldBeTrue("a null is an empty cell");
        sheet.SheetView.SplitRow.ShouldBe(header, "the header row stays in view");
    }

    [Fact]
    public void TheXlsx_TotalsMoneyPerCurrency_AsTheRunGaveThem_RPT003()
    {
        var sheet = Sheet(ReportXlsx.Write(Document(Premiums, Rows)));
        sheet.Cell(1, 1).GetString().ShouldBe("Premiums", "the descriptor's name without a catalogue label");
        var heading = Find(sheet, "Totals").Address.RowNumber;
        sheet.Row(heading + 1).CellsUsed().Select(c => c.GetString()).ShouldBe(["Column", "Total", "Currency", "Value"]);
        var totals = Enumerable.Range(heading + 2, 4).Select(r => sheet.Row(r))
            .Select(r => (r.Cell(1).GetString(), r.Cell(2).GetString(), r.Cell(3).GetString(), r.Cell(4).GetValue<decimal>())).ToList();
        totals.ShouldBe([("Premium", "Sum", "USD", 30.00m), ("Premium", "Sum", "ZAR", 150.50m), ("Policies", "Sum", "", 4m), ("Note", "Count", "", 2m)]);
        sheet.Row(heading + 2).Cell(4).DataType.ShouldBe(XLDataType.Number);
        sheet.Row(heading + 6).IsEmpty().ShouldBeTrue();
    }

    [Fact]
    public void ThePdf_HasTheTitleTenantParametersColumnsTotalsAndPageNumber_RPT003()
    {
        using var pdf = PdfDocument.Open(ReportPdf.Write(Document(Premiums, Rows)));
        pdf.NumberOfPages.ShouldBe(1);
        (pdf.Information.Producer ?? "").ShouldContain("PDFsharp 6.2.4", Case.Insensitive, "the frozen MIT version (ADR-029)");
        var page = pdf.GetPage(1);
        page.Width.ShouldBeLessThan(page.Height, "eight columns fit A4 portrait");
        var text = page.Text;
        foreach (var expected in new[] { "Premiums", "Test Insurer Ltd", "Business date 2026-12-29", "From month: 2026-01", "Issued on", "Premium", "100.00", "2026-12-01",
                     "25%", "150.50", "Totals", "Withheld by data classification: Holder", "Page 1 of 1", "OFTSure UIP" })
        {
            text.ShouldContain(expected);
        }

        text.ShouldNotContain("Ann", Case.Sensitive, "a masked value is never written");
    }

    [Fact]
    public void ALongPdf_RunsOntoPages_WithTheHeaderRowAndPageNumbersOnEach_RPT003()
    {
        var rows = Enumerable.Range(1, 200).Select(i => (IReadOnlyList<object?>)[$"P{i}", $"Note {i}", new DateOnly(2026, 12, 1), "2026-12", i * 1.5m, "ZAR", 1L, 0.1m]).ToList();
        using var pdf = PdfDocument.Open(ReportPdf.Write(Document(Premiums, rows)));
        pdf.NumberOfPages.ShouldBeGreaterThan(1);
        foreach (var page in pdf.GetPages())
        {
            page.Text.ShouldContain($"Page {page.Number} of {pdf.NumberOfPages}");
            page.Text.ShouldContain("Issued on");
        }

        string.Concat(pdf.GetPages().Select(p => p.Text)).ShouldContain("Note 200");
    }

    [Fact]
    public void AWidePdf_IsLandscape_AndSetSmaller_RPT003()
    {
        var wide = Premiums with
        {
            Columns = [.. Enumerable.Range(1, 18).Select(i => new ReportColumn($"column{i}", $"A rather long column label {i}", ReportColumnKind.Text))], Totals = []
        };
        List<IReadOnlyList<object?>> rows = [[.. Enumerable.Range(1, 18).Select(i => (object?)$"value {i} with some words that need wrapping")]];
        var document = Document(wide, rows);
        var layout = ReportPdf.Plan(document, [[.. Enumerable.Range(1, 18).Select(i => $"value {i} with some words that need wrapping")]]);
        layout.Landscape.ShouldBeTrue();
        layout.FontSize.ShouldBe(6, "no smaller than 6 pt");
        layout.Widths.Sum().ShouldBe(841.89 - 72, 0.01, "the columns share the landscape width and wrap");
        using var pdf = PdfDocument.Open(ReportPdf.Write(document));
        var page = pdf.GetPage(1);
        page.Width.ShouldBeGreaterThan(page.Height);
        page.Text.ShouldContain("wrapping");
        page.Letters.Max(l => l.BoundingBox.Right).ShouldBeLessThanOrEqualTo(page.Width - 36 + 0.5, "nothing is drawn past the right margin");
        page.GetWords().Count(w => w.Text == "18").ShouldBeGreaterThanOrEqualTo(2, "the last column's header and value are on the page");
    }

    [Fact]
    public void AnEmptyRun_IsStillAPage_WithItsHeaderAndNoRows_RPT003()
    {
        using var pdf = PdfDocument.Open(ReportPdf.Write(Document(Premiums, [])));
        pdf.NumberOfPages.ShouldBe(1);
        pdf.GetPage(1).Text.ShouldContain("No rows.");
        var sheet = Sheet(ReportXlsx.Write(Document(Premiums, [])));
        Find(sheet, "Premium").Address.RowNumber.ShouldBeGreaterThan(1);
    }
}
