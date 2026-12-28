# ADR-028: SRS addendum A-001 and its decisions

- **Status:** **Signed off (Ade, 27 December 2026)**, every recommendation accepted as written. Recorded here; nothing in it is built yet.
- **Source:** [`docs/specs/addenda/srs-addendum-a001.md`](../specs/addenda/srs-addendum-a001.md) (OFTSure UIP extensions, SRS v1.1), §15 and §17.
- **Requirements:** the addendum's 112 requirements, in `docs/specs/requirements.json` with `"source": "A-001"`.

## Decision
**Signed-off SRS addenda rank with the SRS.** A signed-off addendum in `docs/specs/addenda/srs-addendum-*.md` is precedence level 1 in the back end's CLAUDE.md, with the SRS and `requirements.json`. Its requirement IDs continue the SRS prefixes, and A-001 adds two: SAL (sales and business development) and RPT (reporting and analytics). Every number an addendum gives is a tenant-configurable default, never a constant in code.

**A-001's decisions:**

| No | Question | Decision |
|---|---|---|
| A-1 | Co-insurance accounting: bill 100% and pay followers, or bill own share only? | Configurable per policy: bill 100% when the tenant leads, its own share when it follows. |
| A-2 | Overpayments | Hold as a credit on the payer; allocate on request (or automatically to the oldest amount due of the same payer, if the tenant chooses); refund only with approval. |
| A-3 | Reinstatement, MDP, adjustment and profit commission formulas | Taken from each treaty's terms; no platform defaults. |
| A-4 | Multi-level approval thresholds | Tenant-configurable per approval type; default one level. |
| A-5 | Receipt back-dating | Refused; corrections by reversal and re-receipt. |
| A-6 | Commission surtax | Rate and applicability per jurisdiction and intermediary registration; no platform default. |
| A-7 | Unearned premium method | Pro rata by days (1/365) by default; other methods by configuration later. |
| A-8 | Invoice fiscalisation | An invoice waits as "pending fiscalisation" and its documents are issued only after validation; failures are parked and retried. |
| A-9 | Group consolidation | Outside the platform, from each tenant's scheduled extract (RPT-006), to keep tenant isolation. |
| A-10 | ESG scope | Awaits a tenant's specification; until then only the data extract applies. |

**Not in A-001** (offered as alternatives): risk-based adaptive authentication beyond federation with the tenant's identity provider; user-built screens and forms; an ad hoc report builder (provided through the tenant's BI tool on the extract); BI dashboards on mobile; AI anomaly detection for fraud (roadmap).

## Consequences
- Each A-001 requirement is planned and built like an SRS requirement, with its tests named after it. Where it leaves a rule unstated, the gap goes in `docs/decisions/open-questions.md` and the code is marked `// TODO(spec):`, as for the SRS.
- A-8 and ADR-022 agree: a fiscalisation failure parks and retries, as missing configuration does.
- A-9 keeps ADR-001's tenant isolation: no query reads across tenants.
- **The product is OFTSure UIP (SRS-004; Ade, 28 December 2026).** The source file header's `PRODUCT` line reads `OFTSure UIP` (`tools/source-header.txt`). Versioned migrations up to V0163 keep `PRODUCT : INSYS`, because an applied migration is never edited, headers included (ADR-021): `tools/source-headers.py` and `SourceHeaderTests` expect the former line on exactly those files. Repeatable scripts (`R__*.sql`) take the new header and are re-run once for it. Code namespaces, project names and the repository name stay `Insys.*` and `insys`.
