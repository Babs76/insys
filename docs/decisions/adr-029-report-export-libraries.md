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
