# ADR-029: Report export libraries (RPT-003)

- **Status:** **Accepted (Ade, 29 December 2026)**, with reports batch 1 ([`docs/specs/reports-batch-1.md`](../specs/reports-batch-1.md), decision 12).
- **Requirement:** RPT-003, reports exported to PDF and XLSX.

## Context
Reports export to CSV today. RPT-003 adds PDF and XLSX. The package rule (CLAUDE.md) is OSI-approved licences only, at the current version. Checked on nuget.org on 29 December 2026, from each package's licence expression:

| Package | Use | Version | Licence |
|---|---|---|---|
| ClosedXML | XLSX | 0.105.1 (current) | MIT |
| DocumentFormat.OpenXml | XLSX (ClosedXML's dependency) | 3.5.1 (current) | MIT |
| PDFsharp | PDF | 6.2.4 (the last MIT version) | MIT |
| PDFsharp | PDF | 6.5.0 and 6.5.1 (current) | AGPL-3.0-only |
| SkiaSharp | PDF drawing | 4.159.0 (current) | MIT |
| QuestPDF | PDF | 2026.9.2 | its own licence file, no OSI expression |

AGPL is OSI-approved but copyleft, which does not fit the platform's proprietary code.

## Decision
- **XLSX:** ClosedXML 0.105.1 (MIT), kept current.
- **PDF:** PDFsharp **6.2.4** (MIT), **pinned and frozen**. This is a recorded exception to the "current version" rule: the versions after it are AGPL-3.0-only and must not be taken.
  - The pin is exact (`6.2.4`, not a range), and dependency updates must not raise it.
  - MigraDoc is not used unless its 6.2.x MIT version is checked and recorded here first.
  - Security fixes in later PDFsharp versions are watched. If 6.2.4 needs one, the choice is reopened (SkiaSharp with our own page layout is the alternative).

## Consequences
- The exception is listed here and nowhere else may widen it. Any other package still follows the current-version rule.
- PDF layout is ours: a simple tabular page (title, parameters, columns, totals, page numbers) drawn with PDFsharp.

## As built (branch `reports-export`, 29 December 2026)
Every package the export brings, with its licence expression rechecked on nuget.org (registration API) on 29 December 2026. Versions are pinned in `Directory.Packages.props`; Compliance.Infrastructure references the ones it pins.

| Package | Version resolved | Licence | How it comes |
|---|---|---|---|
| ClosedXML | 0.105.1 | MIT | Direct |
| DocumentFormat.OpenXml, DocumentFormat.OpenXml.Framework | 3.5.1 | MIT | ClosedXML asks for [3.1.1, 4.0.0); referenced directly at the central 3.5.1, as Assist does |
| ClosedXML.Parser | 2.0.0 | MIT | ClosedXML |
| ExcelNumberFormat | 1.1.0 | MIT | ClosedXML |
| RBush.Signed | 4.0.0 | MIT | ClosedXML |
| SixLabors.Fonts | 1.0.1 | Apache-2.0 | ClosedXML asks for [1.0.0, 3.0.0). **Pinned at 1.0.1, held below 2.0.0:** from 2.0.0 the package has no licence expression (the Six Labors Split License, not OSI-approved). A second recorded exception to the current-version rule |
| PDFsharp | 6.2.4 | MIT | Direct, **frozen** (above). 6.5.0 and 6.5.1 are AGPL-3.0-only (rechecked); so are 7.0.0-preview-2 and -3 |
| Microsoft.Extensions.Logging.Abstractions | 10.0.13 (the platform's) | MIT | PDFsharp asks for 8.0.3 or later |
| System.Security.Cryptography.Pkcs | 10.0.16 | MIT | PDFsharp asks for 8.0.1, which carries advisories GHSA-2fmv-rv2c-59x7 and GHSA-846f-f764-76mx and fails the restore; 10.0.16 is the current 10.0 release, without them. Referenced directly. Managed only (its `runtimes/win` copy is a managed Windows build) |

- **No native dependency:** the PDFsharp package used is the managed Core build (`lib/net10.0`, no `runtimes/` natives); ClosedXML and its dependencies are managed. `dotnet publish src/Host/Insys.Api -c Release` (the API image's own command; the Dockerfile copies the whole tree and has no special restore) carries only managed assemblies.
- **MigraDoc is not referenced.** PDFsharp 6.2.4 itself ships PdfSharp.BarCodes, Charting, Cryptography, Quality, Shared, Snippets, System and WPFonts assemblies in the same MIT package; only `PdfSharp` and its font interfaces are used.
- **Font:** PDFsharp 6 finds no fonts on Linux, so a resolver (`ReportFonts`) serves Liberation Sans 2.1.5 Regular and Bold, unmodified, embedded in Compliance.Infrastructure (`Reports/Fonts`), under the **SIL Open Font License 1.1** (`Reports/Fonts/OFL.txt`, with its copyright lines). No font was in the repository before. The fonts PDFsharp's own WPFonts assembly carries are not used.
- **The freeze is a test:** `ReportExportPackageRuleTests` (architecture tests) fails if `Directory.Packages.props` pins PDFsharp at anything but exactly 6.2.4, pins any MigraDoc or other PDFsharp package, or pins SixLabors.Fonts at 2.0.0 or later; if any project, props or targets file gives PDFsharp a version or `VersionOverride`, or references MigraDoc; if the host's restore resolves PDFsharp other than 6.2.4, any MigraDoc, or SixLabors.Fonts 2.0.0 or later; and if the built `PdfSharp.dll` isn't assembly version 6.2.4.0.


## As built for documents (branch `documents-pdf-templates`, 30 December 2026)
A-001 design note (i) (Ade, 30 December 2026) draws every generated document as a PDF with the same library (DOC-005). No new package.
- **Shared building block:** PDFsharp's font resolver and the fonts moved from Compliance.Infrastructure (`Reports/Fonts`, `ReportFonts`) to `src/BuildingBlocks/Insys.BuildingBlocks.Pdf` (`Fonts/`, `PdfFonts`), with the shared text wrapping (`PdfText`). PDFsharp takes one font resolver for the process, so the two modules can't each set their own. Compliance.Infrastructure and Documents.Infrastructure reference the building block; neither references the other. The fonts are the same files, unmodified, with `OFL.txt` beside them.
- **Packages:** unchanged. The building block references `PDFsharp` and `System.Security.Cryptography.Pkcs` by id at the central pins (6.2.4, frozen; 10.0.16), as Compliance does; `ReportExportPackageRuleTests` covers its project file as every other.
- **MigraDoc is still not used:** text flow is our own (`PdfText.Wrap`), as for reports. Checking MigraDoc 6.2.x stays a precondition of using it.
