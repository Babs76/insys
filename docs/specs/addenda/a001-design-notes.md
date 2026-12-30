# A-001 design notes (a) to (i)

**Approved by Ade on 28 December 2026, every note and default as written.** They say how the back end builds SRS addendum A-001 ([`srs-addendum-a001.md`](srs-addendum-a001.md); decisions A-1 to A-10 in ADR-028). They were drafted from the addendum alone, because the message that first set out notes (a) to (h) didn't reach the back end. Nothing here is built yet.

## (a) Product rename to OFTSure UIP (SRS-004)
Every user-visible "INSYS" becomes "OFTSure UIP" in one release. Every code name stays.

| What | Changes | Stays |
|---|---|---|
| API document titles | "INSYS Core API" becomes "OFTSure UIP API", and likewise the static data and platform operator documents | Paths, operation ids, schema names |
| Error messages and titles | Messages that name the product, in English and French | Error codes |
| Notices and documents | Default template text that names the product | Template codes; a tenant's own wording |
| Sign-in pages | The Keycloak theme's product name | Realm, client ids, roles |
| Code | Nothing | `Insys.*` namespaces, projects, the `insys` repository, database schemas, `INSYS_*` environment variables |

- **First step:** an inventory of every user-visible occurrence, recorded in the repository. A test then refuses "INSYS" in user-visible strings.
- **Front end:** the console shows its own product name. The back end records the change in `docs/handover-backend.md`, and the console makes its own change.
- **Already done:** the source file header reads OFTSure UIP (`4a0320d`). Applied migrations keep INSYS (ADR-021).
- **Decided:** documents already issued stay as issued. Only new documents carry the new name.

## (b) Sales module (SAL-001 to SAL-012)
Sales is a new module, `src/Modules/Sales`, with its own `sales` schema and database role. It talks to other modules only through their contracts (ADR-001).

| Record | Holds | Requirement |
|---|---|---|
| Prospect | A party with a PROSPECT role in Party, plus source and channel | SAL-001 |
| Opportunity | Prospect or customer, product, expected premium and currency, stage, owner, days in each stage, lost reason | SAL-002 to SAL-004 |
| Pipeline stage | Tenant static data: the stages in order, and which stages mean quotation, won and lost | SAL-002 |
| Tender | Closing date, reminders, outcome, linked opportunity | SAL-006 |
| Target | Branch, business unit, class, sales officer, period and amount | SAL-007 |
| Campaign | Segment, message, consent purpose, attributed leads, quotes and policies | SAL-009, SAL-010, SAL-012 |

- A prospect is a party. Party keeps the person or organisation, so a won prospect becomes a customer without copying data. Sales never reads Party's tables.
- An opportunity reaches "quotation" when General, Life or Health raises a quote for it, and "won" when that quote becomes a policy. Sales learns both from events.
- Renewals due enter the pipeline from General's renewal events (SAL-005), assigned to the policy's sales officer.
- Messages (SAL-010, SAL-012) go through Communications, which checks marketing consent.
- Actual production for targets (SAL-007) comes from policy events into a Sales read model, never from another module's schema (RPT-002).

**Slices,** each merged with its contract and tests:
1. Prospects and opportunities: stages, assignment, lost reasons, days in stage.
2. Links to quotes and policies, and renewals into the pipeline.
3. Tenders, targets and the pipeline report.
4. Segmentation, cross-sell lists, campaigns and greetings (the SHOULDs).

SAL-011 (loyalty and surveys) waits for a tenant to name its counterparty (INT-008).

## (c) Co-insurance on General policies (GEN-009 to GEN-014)
A General policy gains a co-insurance arrangement:
- the lead;
- each follower and its share;
- the tenant's own role and share.

Figures are held at 100% and at the tenant's share. A policy without an arrangement is 100% own share, so existing policies don't change (GEN-014).
- **Where it lives:** on the General policy, by a new numbered migration. Co-insurers are parties with a CO_INSURER role.
- **Checks:** shares total 100%, and no follower's share exceeds the lead's (GEN-009).
- **Accounting (A-1):** when the tenant leads, it bills 100% and pays each follower its share. When it follows, it bills its own share only.
- **Other modules:** Billing, Distribution and Reinsurance read the shares from General's contract. Reinsurance cedes only the tenant's share (GEN-012).
- **Claims (GEN-011):** reserves, settlement and recoveries are kept at 100%, with each co-insurer's share. Followers' shares of paid claims become receivables, invoiced, and each co-insurer gets a loss notice from a template.
- **Statements (GEN-013):** per co-insurer and period, from a read model fed by events.
- **Decided:** a share changes only by endorsement, effective-dated.

## (d) Reinsurer portal: identity and access (REI-021)
The reinsurer portal follows the three portals already built.

| Item | Decided |
|---|---|
| Audience and external kind | REINSURER, returned by `/identity/me` as the other portals' kinds are |
| Keycloak client | `reinsurer-portal`, with MFA required at sign-in (REI-021) |
| Role template | `REINSURER`, "Reinsurer (portal)", with the `REINSURER_PORTAL` functions |
| Who signs in | A user linked to a reinsurer party, or to a reinsurance broker acting for named reinsurers |
| What they see | Only their own treaties' and placements' statements, accounts, recoveries and loss notices |
| Menus | From the function catalogue (ADR-026) |

- Every read is limited, on the back end, to the participant's own share. A request on any other client is refused, as for the other portals.
- The front end adds a portal app, whose bundle carries no staff module.
- **Decided:** a reinsurance broker sees, in one sign-in, the treaties of every reinsurer it is linked to.

## (e) Receipting, overpayments and fiscalisation (BIL-005 to BIL-012, INT-009)
Every payment received becomes a numbered receipt, dated the tenant's business date. A receipt is never back-dated: a wrong one is reversed and receipted again (A-5, BIL-012).
- **Receipt (BIL-005):** number, narration, collecting bank, and its allocations with cover dates. The payer is notified through Communications.
- **Overpayment (A-2, BIL-006):** the excess becomes a credit on the payer.
  - It is allocated on request, or to the payer's oldest amount due if the tenant turns that on.
  - A refund needs approval and goes through Payments.
- **Credit notes (BIL-007):** can be allocated to another account of the same payer only.
- **Batch import (BIL-008):** from a spreadsheet template, all or nothing. A bank reference already used raises a warning that someone must confirm.
- **Pro forma (BIL-010):** released after a manager's approval, and signed with a key held in the key service.
- **Fiscalisation (A-8, INT-009):** where the jurisdiction requires it, an invoice waits as "pending fiscalisation". Its documents are issued only once the tax authority validates it.
  - A failure parks and retries (ADR-022).
  - The fiscal reference prints on the invoice.
  - The connector is built when a tenant names its tax authority (INT-008).
- **Decided:** a credit never expires. It stays until it is allocated or refunded.

## (f) Reports (RPT-001 to RPT-006)
The A-001 §16 reports join the existing reports framework (`GET /reports`, `POST /reports/{code}/runs`).
- **Single-module reports first,** each declared by its module.
- **Cross-module reports (RPT-002)** come after, in Analytics, from a read model fed by events.
- **Exports (RPT-003):** PDF and XLSX join CSV. Each library is checked under the package rules (current version, OSI licence) and recorded first.
- **Schedules (RPT-004):** daily to yearly, sent to named roles through Communications.
- **Dashboards (RPT-005):** per role, built from the same report definitions.
- **Extract (RPT-006, A-9):** a scheduled extract per tenant. Group consolidation happens outside the platform.
- **Decided:** each report's columns are drafted from the data its module holds, and approved by Ade in batches.

## (g) Multi-level approvals (WFL-006, CLM-007, A-4)
An approval type can need several levels by amount band, configured per tenant. The default is one level, so existing approval types don't change.
- Each level is decided by a different person from the maker and from every earlier level, within that person's authority (SRS-002).
- The approval stays pending until the last level approves. A rejection at any level ends it. The requester sees each level's outcome (WFL-007).
- Claims approvals carry a category, such as repair authorisation, cash in lieu or total-loss discharge, so bands can differ by category (CLM-007).
- Approvers and requesters are told by email as well as in the inbox (WFL-007).
- **Decided:** an amount in another currency is compared in the tenant's base currency, at the business date's rate.

## (h) Build order
1. Rename to OFTSure UIP (a).
2. These notes recorded.
3. Sales, in four slices (b) (E03).
4. Single-module reports, with PDF and XLSX export (f) (E08).
5. Co-insurance (c) (E02).
6. Reinsurance extensions and the reinsurer portal (d) (E01).
7. Claims extensions, with multi-level approvals (g) (E04).
8. General provider portal and repair bidding (E05).
9. Receipting, overpayments and fiscalisation (e) (E06).
10. Documents: PDF templates, signing and the clause library (E10).
11. Configurable dashboards and cross-module reports (f) (E08).

- **Dates:** each step gets a target date once it is sized, and the console is told the same day.
- **Merging:** each step merges only with its tests, on green CI of its exact head, and is recorded for the front end in `docs/handover-backend.md`.
- **Not ordered yet:**
  - IFRS 17 (E07);
  - regulatory returns (E09);
  - connectors (E12);
  - hardening (E13);
  - Portuguese (NFR-022);
  - ESG (E14).

## (i) Documents: templates, signing and clauses (DOC-005 to DOC-007; step 10)
**Approved by Ade on 30 December 2026, as proposed in OQ-235.** The questions OQ-235 lists against each slice are still open, except where it marks one as needing no decision.

| Item | Decided |
|---|---|
| Template format | A layout of our own, held as the template's body: page size and margins, header and footer, the tenant's logo, text blocks with merge fields, tables with repeating rows, a clauses block and a signature block. Drawn with PDFsharp 6.2.4, so no new package. MigraDoc 6.2.x may be used for text flow only once it is checked and recorded in ADR-029. |
| Where bodies live | In Documents, as a document in a new internal category, referenced by `body_ref`. A change is a new template version, approved under maker-checker as Tier 1 static data (SDM-003). |
| Merge data | Each owning module sends its data in the event Documents consumes, as today, now with lists for repeating rows. A missing field still parks. Medical and identity data appear only on document types whose category is classified for them (DOC-004). |
| Output | Every generated document is a PDF, and the plain-text stand-in goes. Documents already generated stay as they are. Reports' font moves to a shared place. |
| Signing | A document type is marked "signed" in tenant static data. Documents signs the PDF (an invisible PDF signature) with an asymmetric key held in the key service, one per tenant, which never leaves it. The certificate is the tenant's, issued for that key by a certificate authority the tenant chooses, and loaded by the platform operator. While no key or certificate is in force, a signed document type parks instead of issuing unsigned. Whether DEW KMS and OpenBao both sign with a key kept inside them is checked first. |
| Clause library | In Documents, so Life and Health can use it, with General's table retired; or kept in General if DOC-007 is for General only (OQ-235 slice 3, item 1). A clause has a code, title, wording per language (versioned), the products it applies to, and whether it is mandatory for a product. |
| Clauses on a policy | Chosen on the quote by the underwriter, or by a referral's decision (which then names library codes, not free text); carried to the policy version; changed only by endorsement, effective-dated. Mandatory clauses are added by themselves. Printed in the clauses block of the policy's documents, in the wording version in force on the policy version's date. |
| Who configures | The tenant's document administrators, through Documents' static data, as today. |
