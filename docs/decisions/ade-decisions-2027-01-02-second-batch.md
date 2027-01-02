# Ade's decisions, second batch: batch drafts and OQ-239 to OQ-251 (2 January 2027)

**Approved by Ade on 2 January 2027: every row below, as recommended, including changes C1 to C10.** Drafted by the review session from `docs/specs/addenda/batch-drafts-2027-01.md` at `77c2236` and from OQ-239 to OQ-251 (OQ-249 to OQ-251 on branch `batch-rei4-pt-sign-docs`). It follows the first record, `docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`.

How to read this record:

- Rows numbered like `1.24` or `5.8` are the batch drafts' rows. Where a row says **Approve**, the draft stands as written; where it says **confirm**, the open question's built reading stands.
- **C1 is a correction, built first:** salvage and subrogation recoveries count at the tenant's own share in the excess of loss net loss, as the paid amount does.
- Where a row leaves a detail unstated, the back end follows its own proposal and records the reading as usual.
- The batch drafts file is marked approved with a pointer here when its rows are built.

## The ten changes (C1 to C10)

| # | Where | Change |
| --- | --- | --- |
| C1 | OQ-243 items 3 and 8 | Salvage and subrogation recoveries count at the tenant's own share, as the paid amount does. As built they count at 100%, which understates a co-insured claim's net loss. |
| C2 | OQ-243 item 3, OQ-249 item 3 | Add a treaty flag "deduct inuring proportional reinsurance". When set, quota share and surplus recoveries come off the net loss and their premium off the subject premium. As built, only facultative inures. |
| C3 | Draft 5.8 | Don't label followed co-insurance as "facultative". Show direct and co-insurance (following) as two kinds, and add facultative when inward business exists. |
| C4 | OQ-242 item 7 | Co-insurance entries must post to Finance, with their transaction types and posting rules, no later than co-insurance slice 5. |
| C5 | OQ-246 item 2.1 | The requester is also emailed when an approval expires or is withdrawn, not only when it is decided. |
| C6 | OQ-245 item 4, draft 4.33 | The Sales officer runs the pipeline report for their own opportunities, with the new owner parameter, so the "My open pipeline" tile works. |
| C7 | OQ-245 | Launching a campaign, which sends marketing messages to customers, needs a second person. |
| C8 | OQ-248 item 10 | Each treaty states its indexation clause type: franchise (index the whole amount once the franchise is passed, as built) or severe inflation (index only the part beyond the franchise). No platform default, under decision A-3. |
| C9 | OQ-250 items 6 and 7 | Loading, approving and withdrawing a tenant's signing credential are privileged functions. Platform operators get a task 30 days before a certificate expires. |
| C10 | Drafts 1.28, 3.19 | Overpayment credit is now built, so the unallocated receipts report and the credit line on statements join this batch rather than waiting. |

## New data

Approved: every item the drafts mark as new data is added, because each one is needed for a document or report already approved. Those items are: the policy number kept by Billing (1.24), the product's name in Product Factory's contract (2.3), the premium's tax on the quote (2.15), the bank's name on a bank account (2.27), a refund's paid date (3.17), the intermediary on issue events (3.26), an owner parameter on the pipeline report (4.33), each cession's treaty on its event (5.5) and each risk's location and sum insured on issue events (5.9).

## Report batches 2 and 3

Approve as drafted, with C3 and C10. Batch 2 is seven single-module reports: sales targets against actual, the receipt register, receipt allocation, excess of loss claim allocations, and three operational reports (parked deliveries, dead letters, tasks past due). Batch 3 is the nine cross-module reports, read from Analytics' event-fed read model.

| Draft rows | Subject | Decision |
| --- | --- | --- |
| 1.1 to 1.23 | Batch 2's reports, columns, readings, roles and scope | Approve. A reversal receipt shows negative, so totals are net. The free-text narration is masked for callers without the personal data read. |
| 1.24 | Policy number in Billing | Add it (new data), kept from the issue events. |
| 1.25, 1.29 | The tenant's collections account on a payment | Record it, as decided in the first batch (OQ-233 item 1.7). Then add it as a column and build "daily sales by bank". |
| 1.26, 1.27 | Payments before V0172 and claims settled before V0179 are left out | Approve. No tenant has live data yet. |
| 1.28 | Unallocated receipts | Join this batch now (C10). |
| 1.30 to 1.33 | Reports waiting for later slices | Approve the deferral. |
| 5.1 to 5.3 | Outstanding claims; claims paid by underwriting year; claims paid with recoveries | Approve. Health is left out of 5.1 until its claim events carry the product. |
| 5.4 | Premium ceded by class, branch and region | Approve one branch column, with region as a level of the organisation hierarchy. |
| 5.5 | Claims per treaty | Approve, with each cession's treaty added to its event (new data). |
| 5.6 | Outstanding claims with reinsurance splits | Approve the proportional split (the ceded share of sum insured applied to the outstanding). Excess of loss shows only recoveries already identified, never an estimate. |
| 5.7 | Debtors per intermediary | Approve building it in Billing (statements row 3.4). |
| 5.8 | Debtors split direct and facultative | Change (C3): direct and co-insurance (following), with facultative added once inward business exists. |
| 5.9 | Gross premium written by class and location | Approve, with each risk's location and sum insured added to the issue events (new data). |
| 5.10 to 5.12 | Roles, rebuild, currency | Approve. Each row stays in its own currency. A base-currency option using X1's rates can come later. |

## Documents slice 2: key facts statement and vouchers

Approve the merge fields as drafted, adding the four pieces of new data. No field is classed highly sensitive: smoker status, cause of death and diagnoses are left out on purpose, and bank accounts show only their last four digits.

| Draft rows | Subject | Decision |
| --- | --- | --- |
| 2.1 to 2.14, 2.16 | Key facts statement: quote, product, proposer, period, premium, coverages, limits, clauses, exclusions, intermediary, co-insurers; re-issued at issue only when terms changed | Approve. |
| 2.3 | Product name | Add it to Product Factory's contract (new data). |
| 2.15 | Tax on the premium | Add it (new data). General keeps the premium's breakdown (net, each tax and levy) from the rating result. A customer should see what the premium includes before buying. |
| 2.17 | Health has no quote | Approve the key facts statement at enrolment, with member number, plan, option, start date and contribution. |
| 2.18 to 2.26, 2.28 to 2.30 | Discharge voucher, including what was already paid after a reopen | Approve. |
| 2.27 | Bank name on the voucher | Add the bank code to Party's bank account contract (new data). |
| 2.31 to 2.38 | Payment voucher | Approve. |
| 2.39, 2.40 | Staff names and the payment reference | Approve leaving both out: a payee's voucher needn't name staff, and the payment reference doesn't exist yet at release. |
| 2.41 | Voucher number | Approve using the payment instruction's reference. Vouchers aren't fiscal documents, so X5's unbroken numbering doesn't apply. |
| 2.42, 2.43 | Recipients, language and category | Approve. |

## Statements, age analysis and dashboards

Approve as drafted, with C6 and C10 and the new data below. The statements are per account, per customer (full history), per policy and the intermediary's debtors statement, with the age analysis per customer and per intermediary. The dashboards give each role a handful of tiles, each drawn from one report total.

| Draft rows | Subject | Decision |
| --- | --- | --- |
| 3.1 to 3.16, 3.18 | Which statements, header fields, which documents appear | Approve. Co-insurer payables stay off the payer's statement; they go on the co-insurer statement. |
| 3.17 | A refund's paid date | Record the real paid date from Payments' completion event (new data), rather than the record's last change. |
| 3.19 | Overpayment credit | Add the credit line and an "unallocated" figure now (C10). |
| 3.20 to 3.25 | Opening and running balance, periods, age bands, what is outstanding | Approve. Age bands count days past the invoice's due date. |
| 3.26 | The intermediary on an invoice | Approve: the intermediary on the policy when the invoice was issued. Add the intermediary to the issue events (new data), reading the existing distribution query until then. |
| 3.27, 3.28 | Who sees statements; scope | Approve, including members' and brokers' own statements in the portals. |
| 4.1 to 4.32, 4.34 to 4.47 | Default tiles per role | Approve. Auditors, administrators, platform roles and portal users get no dashboard by default. |
| 4.33 | Sales officer's "My open pipeline" | Approve with C6: the owner parameter, and the officer may run the report for their own opportunities. |
| 4.48 to 4.52 | Operational risk indicators | Approve the five tiles. A risk and incident register still waits for a tenant's specification. |

## Open questions OQ-239 to OQ-251

Confirm every reading as built, except where a change from C1 to C9 applies. The readings are careful and conservative throughout: no rate or sum is guessed, and missing configuration parks rather than proceeding.

| Question | Subject | Decision |
| --- | --- | --- |
| OQ-239 | Exchange rates (X1) | Confirm 1 to 7. Only rates someone approved are used (no inverse or cross rates). A checker's authority limit stays in the approval's own currency. |
| OQ-240 | Staff recipients (X2) | Confirm 1 to 8. A missing address waits rather than parks. The opt-out is now built for approval emails (OQ-246 item 5); extend it to the other staff notices when they are built. |
| OQ-241 | Unbroken numbering (X5) | Confirm 1 to 8: calendar-year sequences such as `INV-2027-000123`, documents already issued keep their numbers, and a reversal receipt takes the next receipt number. |
| OQ-242 | Co-insurance billing and payables | Confirm 1 to 3, 5, 6, 8 and 9: the lead fee is on the follower's share of net premium, and followers are paid through the co-insurer statement. Item 4 confirmed: the version in effect on the invoice's due date. Item 7: change (C4). |
| OQ-243 | Excess of loss layers and the net loss | Confirm 1, 2, 4 to 7 and 9 to 12. Items 3 and 8: change (C1, C2). |
| OQ-244 | Clause library and document formats | Confirm 1 to 11. Free-text special conditions are now refused, and the console must follow that change. |
| OQ-245 | Sales role templates | Confirm 1 to 3, 5, 6 and 8. Item 4: change (C6). Campaign launches: change (C7). |
| OQ-246 | Approval emails, the window, the reopen reason | Confirm, except C5: the requester also hears when an approval expires or is withdrawn. |
| OQ-247 | Overpayment credit | Confirm 1 to 12. Allocating a credit needs no second person, since no money leaves; refunding one is a money action approved by a second person. |
| OQ-248 | Reinstatements and indexation | Confirm 1 to 7, 9, 11 and 12. Item 10: change (C8). Layers without reinstatement terms park until restated, which affects no live tenant. |
| OQ-249 | Technical accounts, deposit premium and adjustment | Confirm 1, 2 and 4 to 12: account close by maker-checker, unbroken note numbers, postings through Finance. Item 3: change (C2). |
| OQ-250 | Signing documents | Confirm 1 to 5 and 8 to 12. Items 6 and 7: change (C9). No timestamp authority yet: add one once a tenant needs signatures to verify after the certificate expires. Test DEW KMS signing against the real service before production. |
| OQ-251 | Portuguese | Confirm 1 to 9: the European norm, no Portuguese in the sample tenant, and the sign-in theme's Portuguese coming from the console. The texts stay AI drafts until a native reviewer checks them. |
