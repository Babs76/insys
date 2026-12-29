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
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.Compliance.Application;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Insys.Compliance.Infrastructure.Reports;

/// <summary>
/// A run's export as PDF (RPT-003), drawn with PDFsharp 6.2.4 (ADR-029; no MigraDoc): the title, tenant, run and business date, the parameters,
/// then the rows under a header row repeated on each page, the totals, and page numbers. A4 portrait when the columns fit, landscape when they
/// don't; a table still too wide is set smaller (down to 6 pt) and then wraps its cells.
/// </summary>
public static class ReportPdf
{
    private const double PortraitWidth = 595.28;
    private const double PortraitHeight = 841.89;
    private const double Margin = 36;
    private const double Pad = 3;
    private const double BodySize = 8;
    private const double SmallestSize = 6;
    private const double FooterHeight = 16;
    private const int MostLinesInACell = 12;
    private const string Product = "OFTSure UIP";

    private static readonly XColor HeaderFill = XColor.FromArgb(0xE7, 0xE9, 0xEE);
    private static readonly XColor RuleColour = XColor.FromArgb(0xC8, 0xCC, 0xD4);

    /// <summary>Whether the columns need landscape, and the size and widths the table is set at.</summary>
    public sealed record Layout(bool Landscape, double FontSize, IReadOnlyList<double> Widths);

    public static byte[] Write(ReportDocument d)
    {
        ReportFonts.Register();
        var cells = d.Rows.Select(r => d.Columns.Select((c, i) => i < r.Count ? ReportCells.Text(c, ReportCells.Typed(c, r[i])) : "").ToArray()).ToList();
        var layout = Plan(d, cells);
        using var document = new PdfDocument();
        document.Info.Title = d.Title;
        document.Info.Creator = Product;
        document.Info.CreationDate = d.RanAt.UtcDateTime;
        var pages = new Pages(document, layout.Landscape);
        var width = pages.Width - 2 * Margin;
        var body = new XFont(ReportFonts.Family, layout.FontSize, XFontStyleEx.Regular);
        var bold = new XFont(ReportFonts.Family, layout.FontSize, XFontStyleEx.Bold);

        // The heading, on the first page.
        var titleFont = new XFont(ReportFonts.Family, 14, XFontStyleEx.Bold);
        var meta = new XFont(ReportFonts.Family, 9, XFontStyleEx.Regular);
        var metaBold = new XFont(ReportFonts.Family, 9, XFontStyleEx.Bold);
        pages.Text(Wrap(pages.Graphics, d.Title, titleFont, width), titleFont, Margin, width);
        pages.Y += 4;
        if (d.Tenant is not null)
        {
            pages.Text(Wrap(pages.Graphics, d.Tenant, meta, width), meta, Margin, width);
        }

        pages.Text([$"{ReportDocument.Labels.Run} {d.RanAtText} · {ReportDocument.Labels.BusinessDate} {d.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} · {d.ReportCode}"],
            meta, Margin, width);
        if (d.Parameters.Count > 0)
        {
            pages.Y += 4;
            pages.Text([ReportDocument.Labels.Parameters], metaBold, Margin, width);
            foreach (var p in d.Parameters)
            {
                pages.Text(Wrap(pages.Graphics, $"{p.Label}: {p.Value}", meta, width), meta, Margin, width);
            }
        }

        if (d.Masked.Count > 0)
        {
            pages.Text(Wrap(pages.Graphics, $"{ReportDocument.Labels.Withheld}: {string.Join(", ", d.Masked.Select(d.LabelOf))}", meta, width), meta, Margin, width);
        }

        pages.Y += 8;

        // The table: the header row again at the top of each page it runs onto.
        var right = d.Columns.Select(ReportCells.IsNumber).ToArray();
        var headers = d.Columns.Select(c => c.Label).ToArray();
        void Header() => pages.Row(headers, bold, layout.Widths, right, HeaderFill);
        Header();
        pages.OnNewPage = Header;
        foreach (var row in cells)
        {
            pages.Row(row, body, layout.Widths, right, null);
        }

        if (cells.Count == 0)
        {
            pages.Text([ReportDocument.Labels.NoRows], body, Margin + Pad, width);
        }

        pages.OnNewPage = null;

        // The totals, per currency for money, as the run gave them.
        if (d.Totals.Count > 0)
        {
            pages.Y += 10;
            string[][] totals = [.. d.Totals.Select(t =>
            {
                var column = d.Columns.FirstOrDefault(x => x.Name == t.Column) ?? new ReportColumn(t.Column, t.Column, ReportColumnKind.Decimal);
                return new[] { column.Label, t.Kind == "COUNT" ? "Count" : "Sum", t.Currency ?? "", ReportCells.TotalText(column, t) };
            })];
            string[] heads = [ReportDocument.Labels.Column, ReportDocument.Labels.Total, ReportDocument.Labels.Currency, ReportDocument.Labels.Value];
            var widths = Enumerable.Range(0, 4).Select(i => totals.Select(t => t[i]).Append(heads[i])
                .Max(text => pages.Graphics.MeasureString(text, bold).Width) + 2 * Pad).ToArray();
            if (widths.Sum() > width)
            {
                widths = [.. widths.Select(w => w * width / widths.Sum())];
            }

            pages.Keep(bold.GetHeight() * 3 + 4 * Pad);
            pages.Text([ReportDocument.Labels.Totals], bold, Margin, width);
            bool[] numeric = [false, false, false, true];
            void TotalsHeader() => pages.Row(heads, bold, widths, numeric, HeaderFill);
            TotalsHeader();
            pages.OnNewPage = TotalsHeader;
            foreach (var t in totals)
            {
                pages.Row(t, body, widths, numeric, null);
            }

            pages.OnNewPage = null;
        }

        pages.Finish(d.ReportCode);
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>
    /// The page and the table's size: each column as wide as its header and longest values at 8 pt; landscape when that is wider than portrait;
    /// smaller type, down to 6 pt, when it is wider than landscape; and narrower columns, which wrap, when even that isn't enough.
    /// </summary>
    public static Layout Plan(ReportDocument d, IReadOnlyList<string[]> cells)
    {
        ReportFonts.Register();
        using var measure = new PdfDocument();
        using var graphics = XGraphics.FromPdfPage(measure.AddPage());
        var body = new XFont(ReportFonts.Family, BodySize, XFontStyleEx.Regular);
        var bold = new XFont(ReportFonts.Family, BodySize, XFontStyleEx.Bold);
        var natural = d.Columns.Select((c, i) =>
        {
            // The longest texts by length stand for the column: measuring all 10,000 rows' cells adds nothing.
            var longest = cells.Select(r => r[i]).Where(t => t.Length > 0).OrderByDescending(t => t.Length).Take(20);
            var widest = longest.Select(t => graphics.MeasureString(t, body).Width).Append(graphics.MeasureString(c.Label, bold).Width).Max();
            return Math.Max(widest + 2 * Pad, 24);
        }).ToList();
        var portrait = PortraitWidth - 2 * Margin;
        var landscape = PortraitHeight - 2 * Margin;
        var total = natural.Sum();
        if (total <= portrait)
        {
            return new Layout(false, BodySize, natural);
        }

        var size = Math.Max(SmallestSize, Math.Min(BodySize, BodySize * landscape / total));
        var scaled = natural.Select(w => w * size / BodySize).ToList();
        var sum = scaled.Sum();
        return new Layout(true, size, sum <= landscape ? scaled : [.. scaled.Select(w => w * landscape / sum)]);
    }

    /// <summary>A text's lines in a width: broken at spaces, and inside a word only when the word alone is wider.</summary>
    public static IReadOnlyList<string> Wrap(XGraphics graphics, string text, XFont font, double width)
    {
        if (!text.Contains('\n', StringComparison.Ordinal) && graphics.MeasureString(text, font).Width <= width)
        {
            return [text];
        }

        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = "";
            foreach (var word in paragraph.Split(' '))
            {
                var candidate = line.Length == 0 ? word : $"{line} {word}";
                if (graphics.MeasureString(candidate, font).Width <= width)
                {
                    line = candidate;
                    continue;
                }

                if (line.Length > 0)
                {
                    lines.Add(line);
                }

                line = word;
                while (line.Length > 1 && graphics.MeasureString(line, font).Width > width)
                {
                    var fits = 1;
                    while (fits < line.Length && graphics.MeasureString(line[..(fits + 1)], font).Width <= width)
                    {
                        fits++;
                    }

                    lines.Add(line[..fits]);
                    line = line[fits..];
                }
            }

            lines.Add(line);
        }

        return lines;
    }

    /// <summary>The pages as they are drawn: where the next line goes, a new page when it wouldn't fit, and the page numbers at the end.</summary>
    private sealed class Pages(PdfDocument document, bool landscape)
    {
        private readonly List<PdfPage> _pages = [];
        private XGraphics? _graphics;

        public double Width { get; } = landscape ? PortraitHeight : PortraitWidth;

        private double Height { get; } = landscape ? PortraitWidth : PortraitHeight;

        public double Y { get; set; }

        public Action? OnNewPage { get; set; }

        public XGraphics Graphics => _graphics ?? NewPage();

        private double Bottom => Height - Margin - FooterHeight;

        private XGraphics NewPage()
        {
            _graphics?.Dispose();
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(Width);
            page.Height = XUnit.FromPoint(Height);
            _pages.Add(page);
            _graphics = XGraphics.FromPdfPage(page);
            Y = Margin;
            return _graphics;
        }

        /// <summary>Starts a new page unless this much fits on this one.</summary>
        public void Keep(double height)
        {
            if (_graphics is null || Y + height > Bottom)
            {
                NewPage();
                OnNewPage?.Invoke();
            }
        }

        public void Text(IReadOnlyList<string> lines, XFont font, double x, double width)
        {
            var height = font.GetHeight();
            foreach (var line in lines)
            {
                Keep(height);
                Graphics.DrawString(line, font, XBrushes.Black, new XRect(x, Y, width, height), XStringFormats.TopLeft);
                Y += height;
            }
        }

        public void Row(IReadOnlyList<string> values, XFont font, IReadOnlyList<double> widths, IReadOnlyList<bool> right, XColor? fill)
        {
            var height = font.GetHeight();
            var lines = values.Select((v, i) => Cap(Wrap(Graphics, v, font, widths[i] - 2 * Pad), font, widths[i] - 2 * Pad)).ToList();
            var rowHeight = lines.Max(l => l.Count) * height + 2 * Pad;
            Keep(rowHeight);
            var x = Margin;
            if (fill is { } colour)
            {
                Graphics.DrawRectangle(new XSolidBrush(colour), Margin, Y, widths.Sum(), rowHeight);
            }

            for (var i = 0; i < values.Count; i++)
            {
                for (var l = 0; l < lines[i].Count; l++)
                {
                    Graphics.DrawString(lines[i][l], font, XBrushes.Black, new XRect(x + Pad, Y + Pad + l * height, widths[i] - 2 * Pad, height),
                        right[i] ? XStringFormats.TopRight : XStringFormats.TopLeft);
                }

                x += widths[i];
            }

            Y += rowHeight;
            Graphics.DrawLine(new XPen(RuleColour, 0.5), Margin, Y, Margin + widths.Sum(), Y);
        }

        /// <summary>At most twelve lines a cell, the last ending in an ellipsis when there was more, so one value can't outgrow a page.</summary>
        private IReadOnlyList<string> Cap(IReadOnlyList<string> lines, XFont font, double width)
        {
            if (lines.Count <= MostLinesInACell)
            {
                return lines;
            }

            var last = lines[MostLinesInACell - 1];
            while (last.Length > 0 && Graphics.MeasureString(last + "…", font).Width > width)
            {
                last = last[..^1];
            }

            return [.. lines.Take(MostLinesInACell - 1), last + "…"];
        }

        /// <summary>Each page's footer: the product and report on the left, "Page n of m" on the right.</summary>
        public void Finish(string reportCode)
        {
            _ = Graphics;
            _graphics?.Dispose();
            _graphics = null;
            var font = new XFont(ReportFonts.Family, 7, XFontStyleEx.Regular);
            for (var i = 0; i < _pages.Count; i++)
            {
                using var graphics = XGraphics.FromPdfPage(_pages[i], XGraphicsPdfPageOptions.Append);
                var area = new XRect(Margin, Height - Margin - font.GetHeight(), Width - 2 * Margin, font.GetHeight());
                graphics.DrawString($"{Product} · {reportCode}", font, XBrushes.DimGray, area, XStringFormats.TopLeft);
                graphics.DrawString(string.Format(CultureInfo.InvariantCulture, ReportDocument.Labels.Page, i + 1, _pages.Count), font, XBrushes.DimGray, area,
                    XStringFormats.TopRight);
            }
        }
    }
}
