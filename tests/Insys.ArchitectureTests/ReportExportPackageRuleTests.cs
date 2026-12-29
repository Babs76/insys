/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : ArchitectureTests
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
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Insys.Testing;

namespace Insys.ArchitectureTests;

/// <summary>
/// ADR-029 (Ade, 29 December 2026): PDFsharp is frozen at 6.2.4, its last MIT version; 6.5.0 and later are AGPL-3.0-only and must never be taken.
/// MigraDoc isn't used. SixLabors.Fonts, which ClosedXML brings, stays below 2.0.0, where its licence stops being OSI-approved. These tests read
/// the pin, every project's package references and what the restore resolved, so neither a pin change nor a transitive rise gets past them.
/// </summary>
public sealed class ReportExportPackageRuleTests
{
    private const string FrozenPdfSharp = "6.2.4";

    private static readonly string[] Tops = ["src", "tests", "tools"];

    private static bool IsPdfLibrary(string id) =>
        id.StartsWith("PDFsharp", StringComparison.OrdinalIgnoreCase) || id.StartsWith("PdfSharp", StringComparison.OrdinalIgnoreCase)
        || id.Contains("MigraDoc", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> Files(string pattern) =>
        Tops.SelectMany(top => Directory.EnumerateFiles(Path.Combine(RepositoryPaths.Root, top), pattern, SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    [Fact]
    public void PdfSharp_IsPinnedAt624_TheLastMitVersion_AndNoMigraDocIsPinned_ADR029()
    {
        var pins = XDocument.Load(Path.Combine(RepositoryPaths.Root, "Directory.Packages.props")).Descendants("PackageVersion")
            .Select(p => (Id: (string?)p.Attribute("Include") ?? "", Version: (string?)p.Attribute("Version") ?? "")).ToList();
        pins.Where(p => IsPdfLibrary(p.Id)).ShouldBe([("PDFsharp", FrozenPdfSharp)], "PDFsharp exactly 6.2.4, not a range; no MigraDoc and no other PDFsharp package");
        var fonts = pins.Single(p => p.Id == "SixLabors.Fonts");
        Version.Parse(fonts.Version).Major.ShouldBeLessThan(2, "SixLabors.Fonts 2.0.0 and later aren't under an OSI-approved licence");
    }

    [Fact]
    public void NoProject_OverridesThePin_OrReferencesAnotherPdfLibraryVersion_ADR029()
    {
        var found = Files("*.csproj").Concat(Files("*.props")).Concat(Files("*.targets"))
            .SelectMany(f => XDocument.Load(f).Descendants().Where(e => e.Name.LocalName is "PackageReference" or "PackageVersion" or "PackageDownload")
                .Where(e => IsPdfLibrary((string?)e.Attribute("Include") ?? (string?)e.Attribute("Update") ?? "")
                    && (e.Attribute("Version") is not null || e.Attribute("VersionOverride") is not null
                        || !string.Equals((string?)e.Attribute("Include"), "PDFsharp", StringComparison.Ordinal)))
                .Select(e => $"{Path.GetRelativePath(RepositoryPaths.Root, f)}: {e}"))
            .ToList();
        found.ShouldBeEmpty("PDFsharp is referenced by its id alone, at the central pin; no MigraDoc");
    }

    /// <summary>What the restore resolved for the host, which carries every module: PDFsharp 6.2.4 and no MigraDoc, whatever asked for them.</summary>
    [Fact]
    public void TheRestore_ResolvesPdfSharp624_NoMigraDoc_AndSixLaborsFontsBelow2_ADR029()
    {
        var assets = Path.Combine(RepositoryPaths.Root, "src", "Host", "Insys.Api", "obj", "project.assets.json");
        File.Exists(assets).ShouldBeTrue("the host is restored before the tests run");
        using var json = JsonDocument.Parse(File.ReadAllText(assets));
        var libraries = json.RootElement.GetProperty("libraries").EnumerateObject().Select(l => l.Name.Split('/')).Select(p => (Id: p[0], Version: p[1])).ToList();
        libraries.Where(l => IsPdfLibrary(l.Id)).ShouldBe([("PDFsharp", FrozenPdfSharp)]);
        libraries.Where(l => l.Id == "SixLabors.Fonts").ShouldAllBe(l => Version.Parse(l.Version).Major < 2);
    }

    /// <summary>The assemblies the tests run with: PdfSharp.dll is 6.2.4's, and no MigraDoc assembly is there.</summary>
    [Fact]
    public void TheBuiltOutput_CarriesPdfSharp624_AndNoMigraDoc_ADR029()
    {
        var pdfSharp = Path.Combine(AppContext.BaseDirectory, "PdfSharp.dll");
        File.Exists(pdfSharp).ShouldBeTrue();
        AssemblyName.GetAssemblyName(pdfSharp).Version.ShouldBe(new Version(6, 2, 4, 0));
        Directory.GetFiles(AppContext.BaseDirectory, "*MigraDoc*.dll").ShouldBeEmpty();
        AssemblyName.GetAssemblyName(Path.Combine(AppContext.BaseDirectory, "SixLabors.Fonts.dll")).Version!.Major.ShouldBeLessThan(2);
    }
}
