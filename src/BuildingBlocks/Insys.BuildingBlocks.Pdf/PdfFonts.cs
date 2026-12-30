/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Pdf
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
using PdfSharp.Fonts;

namespace Insys.BuildingBlocks.Pdf;

/// <summary>
/// PDFsharp's font resolver for every PDF the platform draws (ADR-029): report exports (Compliance, RPT-003) and generated documents (Documents, DOC-005).
/// PDFsharp 6 finds no fonts of its own on Linux, so every face resolves to Liberation Sans 2.1.5 (SIL OFL 1.1, Fonts/OFL.txt), embedded in this
/// assembly. PDFsharp takes one resolver for the process, set once, before its first use, so the modules share this one building block.
/// </summary>
public sealed class PdfFonts : IFontResolver
{
    public const string Family = "Liberation Sans";
    private const string Regular = "LiberationSans-Regular";
    private const string Bold = "LiberationSans-Bold";

    private static readonly PdfFonts Instance = new();
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, byte[]> Faces = new(StringComparer.Ordinal);
    private static bool _registered;

    private PdfFonts()
    {
    }

    /// <summary>Sets this resolver as PDFsharp's, once; refuses to run on another's, which wouldn't have these faces.</summary>
    public static void Register()
    {
        lock (Gate)
        {
            if (_registered)
            {
                return;
            }

            if (GlobalFontSettings.FontResolver is { } other && !ReferenceEquals(other, Instance))
            {
                throw new InvalidOperationException("PDFsharp already has another font resolver; the platform's PDFs need theirs (PdfFonts).");
            }

            GlobalFontSettings.FontResolver = Instance;
            _registered = true;
        }
    }

    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new(bold ? Bold : Regular, false, italic);

    public byte[] GetFont(string faceName)
    {
        lock (Gate)
        {
            if (!Faces.TryGetValue(faceName, out var bytes))
            {
                var resource = $"Insys.BuildingBlocks.Pdf.{(faceName == Bold ? Bold : Regular)}.ttf";
                using var stream = typeof(PdfFonts).Assembly.GetManifestResourceStream(resource)
                    ?? throw new InvalidOperationException($"The embedded font {resource} is missing.");
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                Faces[faceName] = bytes = copy.ToArray();
            }

            return bytes;
        }
    }
}
