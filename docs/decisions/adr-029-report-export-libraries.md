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

## Signing generated documents (DOC-005, second half; OQ-235 slice 4; 2 January 2027)
Ade's decisions record of 2 January 2027 (`ade-decisions-2027-01-02-oq228-to-oq238.md`, Documents, "235 slice 4") asks first whether PDFsharp 6.2.4 can sign with a key held outside the process, and design note (i) whether DEW KMS and OpenBao both sign with a key kept inside them. Checked on 2 January 2027, before building.

### PDFsharp 6.2.4 signs through a signer of our own: no new package
Read from the restored package itself (`pdfsharp/6.2.4/lib/net10.0`: the public types of `PdfSharp.dll`, `PdfSharp.System.dll` and `PdfSharp.Cryptography.dll`, loaded by reflection, and their XML documentation):
- `PdfSharp.Pdf.Signatures.IDigitalSigner` (in `PdfSharp.System.dll`): `string CertificateName`, `Task<int> GetSignatureSizeAsync()` and `Task<byte[]> GetSignatureAsync(Stream stream)`. The stream is the document's signed byte ranges; the signer returns the whole signature container that goes in the signature's `/Contents`.
- `DigitalSignatureHandler.ForDocument(PdfDocument, IDigitalSigner, DigitalSignatureOptions)` (in `PdfSharp.dll`) adds the signature field and, on `SaveAsync`, reserves the placeholder, computes the `/ByteRange` and asks the signer. The options are reason, location, contact, app name, page and rectangle; an empty rectangle gives an invisible signature (`/Rect [0 0 0 0]`). It writes `/SubFilter /adbe.pkcs7.detached`.
- `PdfSharpDefaultSigner` (in `PdfSharp.Cryptography.dll`) is the package's own `IDigitalSigner`: it takes an `X509Certificate2` **with its private key**, so it can't be used with a key that stays in the key service.

So the platform implements `IDigitalSigner` itself (`Insys.BuildingBlocks.Pdf`, `KeyServicePdfSigner`): it hashes the byte ranges (SHA-256), writes the CMS signed attributes (content type, signing time, message digest, and the signing certificate v2 of RFC 5035), and sends **only the SHA-256 digest of those attributes** to the key service. The signature that comes back is checked against the certificate before it is used, then the CMS `SignedData` (detached, with the certificate) is written with `System.Formats.Asn1`, which is part of .NET. The private key never enters the process. A prototype built this way, RSA-2048 and ECDSA P-256, verified with .NET's `SignedCms.CheckSignature` and with poppler's `pdfsig` ("Signature is Valid"). **No new package**, and no other library is needed: PDFsharp stays frozen at 6.2.4, and only `PdfSharp.dll` and `PdfSharp.System.dll` (the interface) are used; `PdfSharp.Cryptography.dll` is not.
- One behaviour to know: PDFsharp's `RangedStream` is read only after `Position = 0`; its `Position` getter and `CanSeek` throw, so it is read with plain `Read` calls.

### The key services sign a digest with a key that never leaves them
| Key service | Signs a digest | The private key stays inside | Source |
|---|---|---|---|
| OpenBao Transit | Yes: `POST /v1/{mount}/sign/{name}/sha2-256` with `prehashed: true`; `signature_algorithm: pkcs1v15` for RSA; `marshaling_algorithm: asn1` (DER) for ECDSA. The public key is `GET /v1/{mount}/keys/{name}` (`keys.{version}.public_key`, PEM). Key types `rsa-2048`, `rsa-3072`, `rsa-4096`, `ecdsa-p256`, `ecdsa-p384`, `ecdsa-p521`, `ed25519` sign and verify | Yes: a key is created non-exportable (`exportable: false` is the default), and `GET /v1/transit/export/signing-key/{name}` answers "private key material is not exportable" | OpenBao's documentation, `website/content/docs/secrets/transit/index.mdx` in `github.com/openbao/openbao` (raw.githubusercontent.com; openbao.org is not reachable from this environment), and a run against `quay.io/openbao/openbao:2.6.5`, the image the integration tests pin: an RSA-2048 and an ECDSA P-256 signature of a SHA-256 digest, both verified with `openssl dgst -verify` against the returned public key, and the export refused |
| Huawei Cloud DEW KMS | Yes: `POST /v1.0/{project_id}/kms/sign` with `key_id`, `message` (Base64), `message_type: DIGEST` and `signing_algorithm` (`RSASSA_PKCS1_V1_5_SHA_256`, `RSASSA_PSS_SHA_256`, `ECDSA_SHA_256` and others); the public key is `POST /v1.0/{project_id}/kms/get-publickey`. Keys are created with `key_usage: SIGN_VERIFY` and `key_spec` `RSA_2048`, `RSA_3072`, `RSA_4096`, `EC_P256`, `EC_P384` and others | Yes: the KMS API has no operation that returns a customer master key's private key (the SDK's only `get-privatekey` is for access points, not keys) | Huawei's .NET SDK the platform already uses (`HuaweiCloud.SDK.Kms` 3.1.213, Apache-2.0, ADR-018): its request paths and models (`SignRequestBody` with `MessageTypeEnum.DIGEST` and `SigningAlgorithmEnum`, `ShowPublicKeyResponse.PublicKey`, `CreateKeyRequestBody.KeyUsageEnum.SIGN_VERIFY`), read from the restored assembly. Huawei's documentation site is not reachable from this environment. **Not yet run against the real service:** as for data keys, the real-cloud test runs only with credentials (ADR-018) |

### Decision
- Documents signs generated PDFs with PDFsharp 6.2.4's `IDigitalSigner` and a signer of our own, with the key in the key service (`IKeyManagementService.SignDigest`, ADR-018): the local key in development and CI, OpenBao Transit and DEW KMS in deployments.
- The signature is PKCS #7 detached (`adbe.pkcs7.detached`), SHA-256, RSA PKCS #1 v1.5 or ECDSA, chosen from the certificate's key. PAdES timestamps (a timestamp authority) are not added: the decisions record asks for neither; recorded in OQ-250.
- No package is added, and the PDFsharp freeze is unchanged.

### As built (branch `documents-signing`, 2 January 2027)
- `Insys.BuildingBlocks.Pdf.KeyServicePdfSigner` is the `IDigitalSigner`; Documents' `PdfDocumentRenderer` uses it for a signed type, with `IKeyManagementService.SignDigest` (ADR-018) and the tenant's certificate in force (Tenancy, `tenant.signing_credential`). The signature field is invisible; the visible line is drawn in the layout's `SIGNATURE` block.
- `IKeyManagementService` gains `SigningPublicKey` and `SignDigest`, for the local key (development and CI: an in-memory key per reference), OpenBao Transit and DEW KMS. `OpenBaoTransitTests` signs against the pinned OpenBao image; DEW's is tested with its API faked, as its data key calls are.
- **Still no new package,** and `PdfSharp.Cryptography.dll` is not used. `ReportExportPackageRuleTests` is unchanged.
