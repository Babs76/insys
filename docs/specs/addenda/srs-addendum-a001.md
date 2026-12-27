# SRS addendum A-001: OFTSure UIP extensions (SRS v1.1)

**Signed off (Ade, 27 December 2026), every recommendation in §15 accepted as written.**

## 0. Purpose and standing

This addendum extends the SRS (*Unified Insurance Platform*, v1.0, 117 requirements) with capabilities a General insurer needs that the SRS doesn't specify: co-insurance, non-proportional reinsurance and treaty accounting, claims extensions, receipting, intermediary profit share, sales and pipeline management, reporting and IFRS 17 data, further integrations, Portuguese, and platform hardening.

- Once signed off, these requirements **rank with the SRS** (precedence level 1 in the back end's CLAUDE.md). They are added to `docs/specs/requirements.json` with `"source": "A-001"`.
- Requirement IDs continue each SRS prefix. Two new prefixes are added: **SAL** (sales and business development) and **RPT** (reporting and analytics).
- **MUST** and **SHOULD** mean what they mean in the SRS. Every number given is a tenant-configurable default, never a constant in code.
- This repository is public: requirements are written as product capabilities and name no customer, tender or country project.
- The "Epic" column maps each requirement to OpenFactor's internal delivery epics (E01 to E14).

## 1. Product name

| ID | Requirement | Level | Epic |
|---|---|---|---|
| SRS-004 | The product is named **OFTSure UIP** (Unified Insurance Platform) in every user-visible text: screens, portals, sign-in pages, notices, documents, error titles and API document titles. Code namespaces, project and repository names are unchanged. | MUST | — |

## 2. Co-insurance (General)

| ID | Requirement | Level | Epic |
|---|---|---|---|
| GEN-009 | A policy MUST record co-insurance: the lead insurer and each follower with its share, the tenant's own role (lead or follower) and share. Shares total 100%, and no follower's share exceeds the lead's. | MUST | E02 |
| GEN-010 | Premium, sum insured and limits MUST be recorded at 100% and at the tenant's share. Rating is at 100%. Billing and commission follow the policy's co-insurance accounting model (bill 100% and pay followers their shares, or bill the tenant's share only; see decision A-1). | MUST | E02 |
| GEN-011 | Claims on a co-insured policy MUST record reserves, settlement and recoveries at 100% with each co-insurer's share; co-insurers' shares of paid claims are recoverable and invoiced, and a loss notification goes to each co-insurer from a template. | MUST | E02 |
| GEN-012 | Reinsurance MUST cede only the tenant's share of a co-insured risk. | MUST | E02 |
| GEN-013 | The system MUST produce co-insurer statements per co-insurer and period (premium, commission, claims, balance). | MUST | E02 |
| GEN-014 | Existing policies MUST default to a 100% own share, so their figures and behaviour are unchanged. | MUST | E02 |

## 3. Reinsurance

| ID | Requirement | Level | Epic |
|---|---|---|---|
| REI-004 | A treaty's share MUST be split across its participating reinsurers by percentage (total 100%); cessions, recoveries, statements and payments are calculated per participant. | MUST | E01 |
| REI-005 | Excess-of-loss programmes MUST support several layers, each with its retention and limit per occurrence; a recovery is allocated layer by layer. | MUST | E01 |
| REI-006 | A layer MUST support an annual aggregate limit and an aggregate deductible; recoveries stop at the aggregate. | MUST | E01 |
| REI-007 | A layer SHOULD support an indexation (stability) clause adjusting retention and limit by an index under the treaty's formula. | SHOULD | E01 |
| REI-008 | Reinstatements MUST be supported: the number allowed and the reinstatement premium rate per layer; reinstatement premium is calculated automatically when a recovery erodes the layer, pro rata as to amount and, where the treaty says so, as to time. | MUST | E01 |
| REI-009 | Remaining capacity per layer, after recoveries and reinstatements, MUST be calculated and shown. | MUST | E01 |
| REI-010 | The loss subject to excess of loss MUST be net of facultative recoveries, co-insurers' shares, and salvage and subrogation recoveries, as the treaty's net loss definition sets; it is recalculated when any of these change. | MUST | E01 |
| REI-011 | Minimum and deposit premium (MDP) MUST be held per layer with its instalment schedule, invoiced to participants, and tracked paid against due. | MUST | E01 |
| REI-012 | At the end of the treaty year the adjustment premium MUST be calculated (adjustable rate on subject premium, less MDP paid) and invoiced or credited. | MUST | E01 |
| REI-013 | Profit commission MUST be calculated per treaty terms (rate, management expense percentage, deficit carried forward), including clean-cut treaties with premium and loss portfolio entries and withdrawals. | MUST | E01 |
| REI-014 | Sliding-scale commission SHOULD be supported. | SHOULD | E01 |
| REI-015 | Reinsurance taxes MUST be configurable by jurisdiction and applicability (for example withholding or non-resident tax on premium; VAT on premium and commission for locally registered reinsurers) and posted to their configured accounts. | MUST | E01 |
| REI-016 | Treaty statements (accounts) MUST be produced per treaty, participant or broker, and period (monthly, quarterly, half-yearly, yearly): premium, commission, taxes, claims paid, outstanding claims, cash calls, portfolio movements and the net balance payable or receivable. | MUST | E01 |
| REI-017 | Cash calls on large losses MUST be raised per treaty terms and invoiced to participants. | MUST | E01 |
| REI-018 | Receipts from and payments to reinsurers MUST support one receipt across several recoveries or debit notes (by selection or file upload), partial payments, and facultative premium payments to participants' verified bank accounts. | MUST | E01 |
| REI-019 | Facultative outward placements MUST record participants, shares, premium and commission; a risk above treaty capacity is held as pending placement and referred for approval before issue; participants are notified of the placement and of losses from templates. | MUST | E01 |
| REI-020 | A manual override of an automatic cession MUST be referred for second-person approval with a reason. | MUST | E01 |
| REI-021 | A reinsurer portal MUST let a participant (or its broker) see its own treaties' and placements' statements, accounts, recoveries and loss notices, and nothing else; sign-in requires MFA. | MUST | E01 |
| REI-022 | Recovery and demand letters to reinsurers SHOULD be generated per recovery type from templates. | SHOULD | E01 |
| REI-023 | Every new reinsurance transaction MUST post to the ledger through versioned posting rules; no reinsurance invoice exists without its posting. | MUST | E01 |

## 4. Claims

| ID | Requirement | Level | Epic |
|---|---|---|---|
| GEN-015 | A claim MUST be classified as partial or total loss from its assessment or settlement. | MUST | E04 |
| GEN-016 | A total loss MUST set a total-loss status on the insured item that blocks endorsements, renewals and new claims on it (an override needs approval) and notifies underwriting. | MUST | E04 |
| GEN-017 | A write-off declaration MUST start salvage processing for the item. | MUST | E04 |
| GEN-018 | Salvage MUST support tendering: publishing a lot, recording bids, selecting the buyer (highest compliant bid, or an approved override) and recording the sale. | MUST | E04 |
| GEN-019 | A salvage sale MUST raise an invoice (debit note) to the buyer with taxes and due date, be receipted, and post to the ledger. | MUST | E04 |
| GEN-020 | Subrogation: configurable indicators MUST flag claims with a liable third party; the potential recovery is calculated from the claim amount and liability share and recalculated when the claim changes; the demand letter is generated from a template. | MUST | E04 |
| CLM-006 | A legal register MUST record suits and summons linked to a claim (or to no policy), court dates, legal representatives (several per appearance), appeals linked to the earlier matter, status, outcome and costs, with deadlines on business calendars. | MUST | E04 |
| CLM-007 | Claims approvals MUST support multiple levels by amount (WFL-006) and approval categories such as repair authorisation, cash in lieu and total-loss discharge. | MUST | E04 |
| CLM-008 | Service providers SHOULD carry specialisations (for example vehicle type, use, location) for automatic allocation, and service levels monitored against them. | SHOULD | E04 |
| CLM-009 | Fraud indicators MUST be able to count across claims by an attribute (for example police station, claimant, repairer, vehicle model) over a period. | MUST | E04 |
| CLM-010 | Claims turnaround MUST be measured per stage, and reminders for outstanding documents sent at a configurable interval. | MUST | E04 |
| CLM-011 | Reopening a closed claim MUST need a second person's approval. | MUST | E04 |
| CLM-012 | Users SHOULD be able to delegate their tasks during absence (proxy) and see a personal diary. | SHOULD | E04 |
| CLM-013 | The claim screen SHOULD show the policy's premium position and the remaining limit and aggregate. | SHOULD | E04 |
| CLM-014 | General service providers (repairers, assessors, investigators) MUST use the provider portal: they see only their own jobs, and submit quotations and invoices with documents that update the payment instruction, subject to approval. | MUST | E05 |
| CLM-015 | Repair jobs MUST support bidding: panel repairers are notified after assessment with the vehicle's location, bid until a configurable closing time (late bids refused), the lowest compliant bid is selected automatically (an override needs approval), the repairer is appointed and the reserve revised. | MUST | E05 |

## 5. Billing, receipting and payments

| ID | Requirement | Level | Epic |
|---|---|---|---|
| BIL-005 | Every payment received MUST produce a numbered receipt showing its narration, collecting bank and allocations (including cover dates), and the payer is notified. | MUST | E06 |
| BIL-006 | An overpayment MUST be held as a credit on the payer, then allocated to the same payer's other accounts or refunded with approval (decision A-2). | MUST | E06 |
| BIL-007 | A credit note MUST be allocatable to another account of the same payer. | MUST | E06 |
| BIL-008 | Receipts MUST be importable in batch from a spreadsheet template; a duplicate bank reference raises a warning that needs confirmation. | MUST | E06 |
| BIL-009 | The system MUST produce statements per policy, per customer (full history), and debtors per intermediary, and age analysis per customer and intermediary. | MUST | E06 |
| BIL-010 | A pro forma invoice MUST be available for transactions awaiting payment, released after a manager's approval and digitally signed. | MUST | E06 |
| BIL-011 | Cash-and-carry products MUST start cover only on payment; an exception needs approval. | MUST | E06 |
| BIL-012 | A receipt's date MUST be the tenant's business date; back-dating is refused, and corrections are made by reversal and re-receipt. | MUST | E06 |
| PAY-006 | Reversing a payment MUST need a second person's approval. | MUST | E06 |
| PAY-007 | A tenant SHOULD be able to require approval of payouts in an external system (for example its ERP) before release. | SHOULD | E12 |

## 6. Distribution and commission

| ID | Requirement | Level | Epic |
|---|---|---|---|
| DST-005 | Commission MUST support a tax on commission (surtax) by intermediary registration, conversion of foreign-currency commission at the policy's underwriting rate, payable batches selected by intermediary type, intermediary and currency, and an option to make commission payable on unpaid premium. | MUST | E06 |
| DST-006 | Intermediary profit share MUST be configurable (rate on premium by channel and premium band, loss-ratio threshold, frequency) and paid like commission. | MUST | E06 |

## 7. Finance and accounting

| ID | Requirement | Level | Epic |
|---|---|---|---|
| FIN-008 | Accounting periods SHOULD soft-close automatically on a configured date. | SHOULD | E06 |
| FIN-009 | The chart of accounts MUST map to a group chart of accounts, with a cross-referenced trial balance. | MUST | E06 |
| FIN-010 | Variance reports between the subledger and reports SHOULD be available. | SHOULD | E06 |
| FIN-011 | Payment requisitions SHOULD carry notes between finance and claims, default the department from where they are raised, and support configurable verification and authorisation stages. | SHOULD | E06 |
| FIN-012 | Cancellation refunds MUST refund taxes and levies pro rata per each tax's or levy's rule. | MUST | E06 |
| FIN-013 | Unearned premium reserve and earned premium MUST be calculated per policy and period (pro rata by days by default) and posted or reported. | MUST | E07 |
| FIN-014 | IFRS 17 data extracts (contract groups, premiums, claims, reinsurance, expenses) MUST be produced in configurable layouts. | MUST | E07 |

## 8. Sales and business development (new prefix)

| ID | Requirement | Level | Epic |
|---|---|---|---|
| SAL-001 | Prospects MUST be kept apart from customers (a party role), with source and channel. | MUST | E03 |
| SAL-002 | Opportunities MUST move through configurable pipeline stages to quotation and policy, recording days in each stage. | MUST | E03 |
| SAL-003 | Prospects and opportunities MUST be assigned and reassigned to sales officers and teams. | MUST | E03 |
| SAL-004 | Lost opportunities MUST record a reason. | MUST | E03 |
| SAL-005 | Renewals due MUST enter the pipeline automatically, listed by sales officer. | MUST | E03 |
| SAL-006 | Tenders and bids MUST be recorded with closing dates, reminders and outcome. | MUST | E03 |
| SAL-007 | Targets and budgets MUST be set by branch, business unit, class, sales officer and period, and compared with actual production. | MUST | E03 |
| SAL-008 | Pipeline reports and dashboards MUST be available. | MUST | E03 |
| SAL-009 | Customer segmentation (type, value band, location) and cross-sell lists (for example customers with one product) SHOULD be available. | SHOULD | E03 |
| SAL-010 | Campaigns SHOULD target a segment, send consent-checked messages, and attribute leads, quotes and policies to the campaign. | SHOULD | E03 |
| SAL-011 | Loyalty information and survey integration SHOULD be supported. | SHOULD | E12 |
| SAL-012 | Seasonal greetings and birthday messages SHOULD be sent, only with marketing consent. | SHOULD | E03 |

## 9. Workflow

| ID | Requirement | Level | Epic |
|---|---|---|---|
| WFL-006 | An approval type MAY require several levels by amount band; each level is decided by a different person from the maker and earlier levels, within authority. The default is one level, so existing approval types are unchanged. | MUST | E04 |
| WFL-007 | Requesters MUST see their own requests and outcomes for a configurable number of days, and approvers and requesters are notified by email as well as in the inbox. | MUST | E10 |
| WFL-008 | Tenants SHOULD be able to configure schedules for bulk processing jobs. | SHOULD | E11 |

## 10. Documents and communications

| ID | Requirement | Level | Epic |
|---|---|---|---|
| DOC-005 | Documents MUST be rendered as PDF from layouted templates, and selected document types digitally signed (keys held in the key service). | MUST | E10 |
| DOC-006 | Templates MUST be configurable for, at least: key facts statement, certificates, schedules, discharge and payment vouchers, salvage release letters, estimate revision slips, recovery and demand letters, and statements. | MUST | E10 |
| DOC-007 | A clause library MUST allow clauses to be selected per policy and printed on its documents. | MUST | E10 |
| DOC-008 | Notification triggers MUST include: cancellation, appointment of adjusters and assessors, further claim stages, outstanding documents, approval requests and outcomes, receipts, and internal notices to handlers. | MUST | E10 |
| DOC-009 | Customers and providers MUST be able to upload proof of payment and other documents in the portals; each document category has an allowlist of file types. | MUST | E06 |

## 11. Reporting and analytics (new prefix)

| ID | Requirement | Level | Epic |
|---|---|---|---|
| RPT-001 | The report catalogue MUST include the reports listed in §16. | MUST | E08 |
| RPT-002 | Reports combining modules MUST read a reporting read model fed by events, never another module's schema. | MUST | E08 |
| RPT-003 | Reports MUST export to PDF and XLSX as well as CSV. | MUST | E08 |
| RPT-004 | Reports MUST be schedulable (daily, weekly, monthly, quarterly, yearly) with distribution to named roles. | MUST | E08 |
| RPT-005 | Dashboards MUST be configurable per role with charts and KPIs (including claims, recoveries, receipts and operational risk). | MUST | E08 |
| RPT-006 | A scheduled data extract MUST feed an external data warehouse or BI tool. Group consolidation across tenants happens there, never inside the platform. | MUST | E08 |
| RPT-007 | Regulatory return definitions MUST be addable for further jurisdictions, with new metrics where a return needs them. | MUST | E09 |
| RPT-008 | ESG data capture and reporting SHOULD be provided to a tenant's specification. | SHOULD | E14 |

## 12. Underwriting, product, party and access

| ID | Requirement | Level | Epic |
|---|---|---|---|
| GEN-021 | A fleet schedule MUST be uploadable onto one policy and rated per item. | MUST | E11 |
| GEN-022 | Duplicate risks MUST be detected on key attributes (for example registration and chassis number) against cover in force, with a recorded override. | MUST | E11 |
| GEN-023 | Package products MUST have sections, each with its own coverages and rating. | MUST | E11 |
| GEN-024 | A product's maximum term MUST be enforced at quotation, and an effective date before the business date refused unless authorised. | MUST | E11 |
| GEN-025 | Customers SHOULD be able to obtain quotations in the customer portal for products configured for self-service. | SHOULD | E11 |
| PRD-011 | Cession rules MUST be able to select treaties by risk category within a product. | MUST | E11 |
| PTY-006 | Custom attributes (typed, validated, with a versioned schema) MUST be configurable on parties, policies and claims, as they are on insured items. | MUST | E11 |
| PTY-007 | Screening MUST be available as a due-diligence gate at renewal. | MUST | E11 |
| PTY-008 | Bulk data SHOULD be uploadable from spreadsheets through the existing all-or-nothing imports. | SHOULD | E11 |
| IAM-008 | Access reviews SHOULD be schedulable (for example quarterly, for all users or privileged users only). | SHOULD | E11 |

## 13. Integrations

| ID | Requirement | Level | Epic |
|---|---|---|---|
| INT-008 | Connectors MUST be built behind the existing ports, each when a tenant names its counterparty: ERP (postings, payments, approvals), document management system, tax authority e-invoicing, banks (host-to-host), mobile money, screening provider, identity registry, vehicle registry, motor certificate database, email, SMS and WhatsApp gateways. | MUST | E12 |
| INT-009 | Where a jurisdiction requires it, an invoice MUST be final only after the tax authority validates it; the fiscal reference appears on the invoice and its documents (decision A-8). | MUST | E12 |
| INT-010 | Motor certificates MUST be issued and cancelled in the certificate database from policy events, and issue blocked while verification fails. | MUST | E12 |

## 14. Non-functional

| ID | Requirement | Level | Epic |
|---|---|---|---|
| NFR-016 | The API MUST be able to run as several instances: caches invalidated across instances, daily jobs run once, and rate limiting shared. | MUST | E13 |
| NFR-017 | The platform MUST sustain at least 200 concurrent users at agreed volumes within the latency targets, proven by a load test before go-live. | MUST | E13 |
| NFR-018 | CI MUST run static and dynamic security testing, automated dependency updates and image scanning; an independent penetration test runs before go-live and yearly. | MUST | E13 |
| NFR-019 | The gateway MUST apply rate-limit policies per tenant and per user. | MUST | E13 |
| NFR-020 | The gateway SHOULD send a Permissions-Policy header, and X-XSS-Protection SHOULD be configurable. | SHOULD | E13 |
| NFR-021 | Calls to payment providers MUST be made outside the database transaction, with an exactly-once effect. | MUST | E12 |
| NFR-022 | Portuguese MUST be supported as French is: screens, portals, error titles, notices, documents and sign-in, with formats following the language. | MUST | — |
| NFR-023 | Input-validation failures SHOULD be logged centrally, and unexpected infrastructure changes alerted. | SHOULD | E13 |
| NFR-024 | High-volume screens (for example receipting) SHOULD offer keyboard-first rapid entry. | SHOULD | E11 |

## 15. Decisions (signed off as recommended, 27 December 2026)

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

Not in this addendum (offered as alternatives): risk-based adaptive authentication beyond federation with the tenant's identity provider; user-built screens and forms; an ad hoc report builder (provided through the tenant's BI tool on the extract); BI dashboards on mobile; AI anomaly detection for fraud (roadmap).

## 16. Reports to add (RPT-001)

**Claims:**
- claims turnaround by stage;
- reserve movement register;
- salvage register and balances;
- service provider workload;
- job distribution;
- claims status register with history;
- outstanding claims by company, branch, class, intermediary and insured;
- claims paid by underwriting year and date of loss (with filters);
- claims paid with reinsurance recoveries.

**Reinsurance:**
- treaty risk profile (bands of sum insured and premium);
- facultative outward premium register;
- premium ceded by class, section, branch and region;
- claims incurred, outstanding and facultative claims per treaty, by date of loss and underwriting year;
- outstanding claims with reinsurance splits;
- non-proportional claim allocations;
- excess-of-loss premium movement against MDP;
- MDP statements;
- facultative summary statement;
- pending facultative placements.

**Finance:**
- daily sales by bank;
- receipt register with narration;
- receipt allocation;
- unallocated receipts;
- payments and receipts combined;
- debtors statement per intermediary;
- debtors split direct and facultative;
- commission receivable per intermediary;
- gross premium written by class, business unit or channel, and location.

**Sales:** pipeline, conversion, and targets against actual.

## 17. Sign-off

Signed off by Ade (Kazeem Ademola Babalola), product owner, on 27 December 2026: approved as recommended.

On sign-off, the back end adds this addendum to `docs/specs/addenda/`, adds each requirement to `docs/specs/requirements.json` with `"source": "A-001"`, records decisions A-1 to A-10 in `docs/decisions/`, and amends the CLAUDE.md sources of truth so that signed-off SRS addenda rank with the SRS.
