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
using System.Security.Cryptography.X509Certificates;
using Insys.BuildingBlocks.Application.Security;
using Insys.BuildingBlocks.Pdf;
using Insys.Documents.Application;
using Microsoft.Extensions.Logging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Insys.Documents.Infrastructure.Templates;

/// <summary>
/// Draws a planned document as a PDF (DOC-005; A-001 design note (i)) with PDFsharp 6.2.4 and the shared Liberation Sans (ADR-029; no MigraDoc): the
/// page and margins, a header on each page (the logo at the left, the letterhead at the right, a line of text under them), the blocks in order (a
/// table's header row again at the top of each page it runs onto, each clause's title and wording), and a footer on each page (a line of text, "Page n
/// of m" in the document's language). Replaces the plain-text
/// stand-in (OQ-056). It logs no content. A signed document type's PDF is signed as it is saved (DOC-005; ADR-029, signing): an invisible PDF signature
/// whose digest the tenant's key signs inside the key service, under the tenant's certificate; the renderer hands over a digest and gets a signature back,
/// and never holds the private key. When the type shows it, the layout's SIGNATURE block says who signed it and when.
/// </summary>
internal sealed class PdfDocumentRenderer(ILogger<PdfDocumentRenderer> logger, IKeyManagementService keys) : IDocumentRenderer
{
    public const string MimeType = "application/pdf";

    private const double MmToPoint = 72 / 25.4;
    private const double Pad = 3;
    private const double LogoHeight = 40;
    private const double LogoWidth = 140;
    private const double SignatureHeight = 60;
    private const int MostLinesInACell = 12;
    private const string Product = "OFTSure UIP";

    private static readonly XColor HeaderFill = XColor.FromArgb(0xE7, 0xE9, 0xEE);
    private static readonly XColor RuleColour = XColor.FromArgb(0xC8, 0xCC, 0xD4);

    public async Task<(byte[] Content, string MimeType)> Render(DocumentPlan plan, DocumentSignature? signature, CancellationToken cancellationToken)
    {
        PdfFonts.Register();
        using var document = new PdfDocument();
        document.Info.Title = plan.Title;
        document.Info.Creator = Product;
        var logo = Logo(plan.Header.Logo);
        var pages = new Pages(document, plan, logo);
        var width = pages.ContentWidth;
        var heading = new XFont(PdfFonts.Family, 14, XFontStyleEx.Bold);
        var body = new XFont(PdfFonts.Family, 10, XFontStyleEx.Regular);
        var bold = new XFont(PdfFonts.Family, 10, XFontStyleEx.Bold);
        var small = new XFont(PdfFonts.Family, 9, XFontStyleEx.Regular);
        var smallBold = new XFont(PdfFonts.Family, 9, XFontStyleEx.Bold);
        foreach (var block in plan.Blocks)
        {
            switch (block.Type)
            {
                case "HEADING":
                    pages.Y += 6;
                    pages.Keep(heading.GetHeight() * 2);
                    pages.Text(PdfText.Wrap(pages.Graphics, block.Text ?? "", heading, width), heading, pages.Left, width);
                    pages.Y += 4;
                    break;
                case "TEXT":
                    pages.Text(PdfText.Wrap(pages.Graphics, block.Text ?? "", body, width), body, pages.Left, width);
                    pages.Y += 6;
                    break;
                case "FIELDS":
                    var labelWidth = Math.Min(width * 0.4, (block.Rows ?? []).Select(r => pages.Graphics.MeasureString(r.Label, bold).Width).DefaultIfEmpty(0).Max() + 2 * Pad);
                    foreach (var (label, value) in block.Rows ?? [])
                    {
                        pages.Row([label, value], [bold, body], [labelWidth, width - labelWidth], [false, false], null, rule: false);
                    }

                    pages.Y += 6;
                    break;
                case "TABLE":
                    var headers = block.Columns ?? [];
                    var right = block.Right ?? [.. headers.Select(_ => false)];
                    var cells = block.Cells ?? [];
                    var widths = Widths(pages.Graphics, headers, cells, smallBold, small, width);
                    void Header() => pages.Row(headers, [.. headers.Select(_ => smallBold)], widths, right, HeaderFill);
                    pages.Keep(smallBold.GetHeight() * 3 + 4 * Pad);
                    Header();
                    pages.OnNewPage = Header;
                    foreach (var row in cells)
                    {
                        pages.Row(row, [.. row.Select(_ => small)], widths, right, null);
                    }

                    pages.OnNewPage = null;
                    pages.Y += 8;
                    break;
                case "CLAUSES":
                    // DOC-007: each clause's title, then its wording, kept together where it fits.
                    foreach (var (title, wording) in block.Rows ?? [])
                    {
                        var lines = PdfText.Wrap(pages.Graphics, wording, body, width);
                        pages.Keep(bold.GetHeight() + Math.Min(lines.Count, 4) * body.GetHeight());
                        pages.Text(PdfText.Wrap(pages.Graphics, title, bold, width), bold, pages.Left, width);
                        pages.Text(lines, body, pages.Left, width);
                        pages.Y += 6;
                    }

                    break;
                case "SIGNATURE":
                    // The block keeps its space, with its label under a line; a signed type that shows it says above the line who signed it and when (DOC-005).
                    pages.Y += 6;
                    pages.Keep(SignatureHeight);
                    pages.Y += SignatureHeight - small.GetHeight() - 4;
                    if (signature?.VisibleText is { Length: > 0 } signedBy)
                    {
                        var lines = PdfText.Wrap(pages.Graphics, signedBy, small, Math.Min(width, 220));
                        var top = pages.Y - 4 - lines.Count * small.GetHeight();
                        for (var i = 0; i < lines.Count; i++)
                        {
                            pages.Graphics.DrawString(lines[i], small, XBrushes.Black, new XRect(pages.Left, top + i * small.GetHeight(), Math.Min(width, 220), small.GetHeight()),
                                XStringFormats.TopLeft);
                        }
                    }

                    pages.Graphics.DrawLine(new XPen(RuleColour, 0.75), pages.Left, pages.Y, pages.Left + Math.Min(width, 220), pages.Y);
                    pages.Y += 2;
                    if (!string.IsNullOrEmpty(block.Text))
                    {
                        pages.Text(PdfText.Wrap(pages.Graphics, block.Text, small, Math.Min(width, 220)), small, pages.Left, Math.Min(width, 220));
                    }

                    pages.Y += 6;
                    break;
            }
        }

        pages.Finish();
        using var stream = new MemoryStream();
        if (signature is null)
        {
            document.Save(stream, false);
            return (stream.ToArray(), MimeType);
        }

        // The certificate is public only (Tenancy refuses one with a private key); the key stays in the key service.
        using var certificate = X509CertificateLoader.LoadCertificate(signature.Certificate);
        var signer = new KeyServicePdfSigner(certificate, (digest, algorithm, ct) => keys.SignDigest(signature.KeyRef, digest,
            algorithm == PdfSignatureAlgorithm.RsaPkcs1Sha256 ? SigningScheme.RsaPkcs1Sha256 : SigningScheme.EcdsaSha256, ct), signature.SigningTime, cancellationToken);
        await KeyServicePdfSigner.Sign(document, signer, new PdfSignatureDetails(signature.Reason, Product), stream);
        return (stream.ToArray(), MimeType);
    }

    /// <summary>The logo as an image, or none when it can't be read as one (the document is then drawn without it).</summary>
    private XImage? Logo(byte[]? bytes)
    {
        if (bytes is null)
        {
            return null;
        }

        try
        {
            return XImage.FromStream(new MemoryStream(bytes, writable: false));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException or IOException)
        {
            logger.LogWarning("The letterhead logo could not be read as an image ({Error}); the document is drawn without it", e.GetType().Name);
            return null;
        }
    }

    /// <summary>Each column's share of the width, in proportion to its header and longest values.</summary>
    private static double[] Widths(XGraphics graphics, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> cells, XFont bold, XFont body, double width)
    {
        var natural = headers.Select((h, i) => Math.Max(24, cells.Select(r => i < r.Count ? r[i] : "").Where(t => t.Length > 0).OrderByDescending(t => t.Length).Take(20)
            .Select(t => graphics.MeasureString(t, body).Width).Append(graphics.MeasureString(h, bold).Width).Max() + 2 * Pad)).ToArray();
        var total = natural.Sum();
        return [.. natural.Select(w => w * width / total)];
    }

    /// <summary>The pages as they are drawn: the header on each, where the next line goes, a new page when it wouldn't fit, and the footers at the end.</summary>
    private sealed class Pages
    {
        private readonly PdfDocument _document;
        private readonly DocumentPlan _plan;
        private readonly XImage? _logo;
        private readonly List<PdfPage> _pages = [];
        private readonly double _width;
        private readonly double _height;
        private readonly LayoutMargins _margins;
        private readonly XFont _headerFont = new(PdfFonts.Family, 8, XFontStyleEx.Regular);
        private readonly XFont _footerFont = new(PdfFonts.Family, 7, XFontStyleEx.Regular);
        private XGraphics? _graphics;

        public Pages(PdfDocument document, DocumentPlan plan, XImage? logo)
        {
            _document = document;
            _plan = plan;
            _logo = logo;
            var (w, h) = plan.Page.Size switch
            {
                "A5" => (419.53, 595.28),
                "LETTER" => (612.0, 792.0),
                _ => (595.28, 841.89),
            };
            (_width, _height) = plan.Page.Orientation == "LANDSCAPE" ? (h, w) : (w, h);
            var m = plan.Page.Margins;
            _margins = new LayoutMargins(m.Top * MmToPoint, m.Right * MmToPoint, m.Bottom * MmToPoint, m.Left * MmToPoint);
        }

        public double Left => _margins.Left;

        public double ContentWidth => _width - _margins.Left - _margins.Right;

        public double Y { get; set; }

        public Action? OnNewPage { get; set; }

        public XGraphics Graphics => _graphics ?? NewPage();

        private double Bottom => _height - _margins.Bottom - _footerFont.GetHeight() * 2 - 6;

        private XGraphics NewPage()
        {
            _graphics?.Dispose();
            var page = _document.AddPage();
            page.Width = XUnit.FromPoint(_width);
            page.Height = XUnit.FromPoint(_height);
            _pages.Add(page);
            _graphics = XGraphics.FromPdfPage(page);
            Y = _margins.Top;
            DrawHeader(_graphics);
            return _graphics;
        }

        /// <summary>The logo at the left, the letterhead lines at the right, then the header's text and a rule.</summary>
        private void DrawHeader(XGraphics graphics)
        {
            var top = Y;
            var used = 0.0;
            if (_logo is not null)
            {
                var scale = Math.Min(LogoHeight / _logo.PointHeight, LogoWidth / _logo.PointWidth);
                var (w, h) = (_logo.PointWidth * scale, _logo.PointHeight * scale);
                graphics.DrawImage(_logo, Left, top, w, h);
                used = h;
            }

            var line = _headerFont.GetHeight();
            for (var i = 0; i < _plan.Header.Letterhead.Count; i++)
            {
                graphics.DrawString(_plan.Header.Letterhead[i], _headerFont, XBrushes.DimGray, new XRect(Left, top + i * line, ContentWidth, line), XStringFormats.TopRight);
            }

            used = Math.Max(used, _plan.Header.Letterhead.Count * line);
            Y = top + used + (used > 0 ? 4 : 0);
            if (!string.IsNullOrEmpty(_plan.Header.Text))
            {
                foreach (var text in PdfText.Wrap(graphics, _plan.Header.Text, _headerFont, ContentWidth))
                {
                    graphics.DrawString(text, _headerFont, XBrushes.DimGray, new XRect(Left, Y, ContentWidth, line), XStringFormats.TopLeft);
                    Y += line;
                }
            }

            if (Y > top)
            {
                Y += 2;
                graphics.DrawLine(new XPen(RuleColour, 0.5), Left, Y, Left + ContentWidth, Y);
                Y += 8;
            }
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

        public void Row(IReadOnlyList<string> values, IReadOnlyList<XFont> fonts, IReadOnlyList<double> widths, IReadOnlyList<bool> right, XColor? fill, bool rule = true)
        {
            var lines = values.Select((v, i) => Cap(PdfText.Wrap(Graphics, v, fonts[i], widths[i] - 2 * Pad), fonts[i], widths[i] - 2 * Pad)).ToList();
            var rowHeight = lines.Select((l, i) => l.Count * fonts[i].GetHeight()).Max() + 2 * Pad;
            Keep(rowHeight);
            var x = Left;
            if (fill is { } colour)
            {
                Graphics.DrawRectangle(new XSolidBrush(colour), Left, Y, widths.Sum(), rowHeight);
            }

            for (var i = 0; i < values.Count; i++)
            {
                var height = fonts[i].GetHeight();
                for (var l = 0; l < lines[i].Count; l++)
                {
                    Graphics.DrawString(lines[i][l], fonts[i], XBrushes.Black, new XRect(x + Pad, Y + Pad + l * height, widths[i] - 2 * Pad, height),
                        right[i] ? XStringFormats.TopRight : XStringFormats.TopLeft);
                }

                x += widths[i];
            }

            Y += rowHeight;
            if (rule)
            {
                Graphics.DrawLine(new XPen(RuleColour, 0.5), Left, Y, Left + widths.Sum(), Y);
            }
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

        /// <summary>Each page's footer: the footer's text at the left, "Page n of m" at the right.</summary>
        public void Finish()
        {
            _ = Graphics;
            _graphics?.Dispose();
            _graphics = null;
            var height = _footerFont.GetHeight();
            for (var i = 0; i < _pages.Count; i++)
            {
                using var graphics = XGraphics.FromPdfPage(_pages[i], XGraphicsPdfPageOptions.Append);
                var area = new XRect(Left, _height - _margins.Bottom - height, ContentWidth, height);
                if (!string.IsNullOrEmpty(_plan.Footer.Text))
                {
                    graphics.DrawString(_plan.Footer.Text, _footerFont, XBrushes.DimGray, area, XStringFormats.TopLeft);
                }

                if (_plan.Footer.PageNumbers)
                {
                    graphics.DrawString(string.Format(CultureInfo.InvariantCulture, _plan.Footer.PageLabel, i + 1, _pages.Count), _footerFont, XBrushes.DimGray, area,
                        XStringFormats.TopRight);
                }
            }
        }
    }
}
