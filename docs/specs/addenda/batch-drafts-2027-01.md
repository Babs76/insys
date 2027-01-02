# Batch drafts, January 2027: report batches 2 and 3, documents slice 2, statements and dashboards

- **Status:** **Draft, awaiting Ade's batch approval.** Nothing here is built.
- **Authority:** Ade's decisions record of 2 January 2027 (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`), where several rows say "drafted by the back end and approved in one batch": OQ-236 slices 1, 2 and 4, OQ-235 slice 2 and OQ-233 slice 5.
- **Model:** reports batch 1 (`docs/specs/reports-batch-1.md`, approved 29 December 2026): each row states its columns, parameters with defaults, totals and the tables or events it reads, then the limits of today's data.
- **How to approve:** each row has a number (for example `2.4`). Approve, change or drop each one. A row marked **new data** needs a field or query that no module holds today, and says which.

Rules for every report here, as in batch 1:
- Money is always an amount with its currency column, and totalled per currency.
- A report code is at most 20 characters (OQ-230 item 1).
- The tenant's report catalogue names the roles that may run and export each report. The "Roles" column is what the sample tenant's catalogue would grant.
- Each module applies the caller's branch and product scope (F103), as the scope column says.
- Parties show by party id, and staff users by user id, as batch 1 does (OQ-208, OQ-230 item 11).
- Parameters default relative to the tenant's business date.

## 1. Report batch 2: single-module reports now ready (OQ-236 slice 1; RPT-001)

OQ-236 slice 1 names three reports: sales targets against actual, the receipt register with narration, and receipt allocation. Since then, the excess of loss layers (OQ-243) have made a fourth §16 report single-module: non-proportional claim allocations. Rows 1.5 to 1.7 are not in §16. Section 4 needs them for the operational risk indicators, because a KPI comes only from a report total.

### Reports

| # | Code | Module | Report | What it shows |
|---|---|---|---|---|
| 1.1 | `SALES_TARGETS` | Sales | Targets against actual | Each target in force, with actual production to the business date, the variance and the per cent achieved |
| 1.2 | `RECEIPT_REGISTER` | Billing | Receipt register with narration | Every receipt and reversal receipt issued in a period |
| 1.3 | `RECEIPT_ALLOCATION` | Billing | Receipt allocation | Each receipt's allocations to invoices, with cover dates |
| 1.4 | `RE_XL_CLAIM_ALLOC` | Reinsurance | Non-proportional claim allocations | For each excess of loss occurrence and layer, each claim's net loss and the recoveries identified on it |
| 1.5 | `PARKED_DELIVERIES` | Integration | Parked and dead-lettered deliveries | Deliveries a module hasn't applied, by consumer, prerequisite and status |
| 1.6 | `DEAD_LETTERS` | Integration | Dead-lettered messages | Messages that failed and wait for a person |
| 1.7 | `TASKS_PAST_DUE` | Workflow | Tasks past their service level | Open tasks whose due time has passed |

### Columns

| # | Code | Parameters (default) | Columns | Totals | Sort | Source |
|---|---|---|---|---|---|---|
| 1.8 | `SALES_TARGETS` | activeOn (today), businessUnit, branch, classCode, salesOfficer | target (id), branch, businessUnit, classCode, salesOfficer (user id), periodStart, periodEnd, daysLeft, currency, target, actual, variance, achievedPercent | count; sum of target, actual, variance | periodStart, branch, businessUnit, classCode, salesOfficer | `sales.target`; actual as `TargetActuals` counts it from `sales.production_entry` |
| 1.9 | `RECEIPT_REGISTER` | receiptFrom (month start), receiptTo (today), kind (both), method, collectingBank, product | receiptNumber, kind, receiptDate, valueDate, paymentRef, purpose, method, collectingBank, payer (party id), accountNumber, narration, currency, amount, reversesReceipt, reversalReason | count; sum of amount | receiptDate, receiptNumber | `billing.receipt`, `billing.billing_account` (account number) |
| 1.10 | `RECEIPT_ALLOCATION` | receiptFrom (month start), receiptTo (today), sourceDomain, product | receiptNumber, kind, receiptDate, invoiceNumber, sourceDomain, policy (id), coverFrom, coverTo, currency, allocated | count; sum of allocated | receiptDate, receiptNumber, invoiceNumber | `billing.receipt_allocation`, `billing.receipt` |
| 1.11 | `RE_XL_CLAIM_ALLOC` | treaty, lossFrom (year start), lossTo (today), event | treaty, treatyVersion, layerNo, occurrence, event, firstLossDate, claimNumber, lossDate, currency, claimNetLoss, occurrenceNetLoss, layerLoss, layerRecoverable, identifiedOnClaim, overRecovered | count of claims; sum of claimNetLoss, identifiedOnClaim | treaty, layerNo, firstLossDate, occurrence, claimNumber | `reinsurance.layer_recovery` (and its `basis` for each claim's net loss), `reinsurance.recovery_layer`, `reinsurance.recovery`, `reinsurance.xl_claim` |
| 1.12 | `PARKED_DELIVERIES` | status (PARKED, WAITING, FAILING, DEAD_LETTERED; default all four), consumer, parkedFrom | consumer, eventType, status, prerequisiteCode, prerequisiteItem, parkedOn, attempts, escalationLevel, nextAttemptAt | count | status, parkedOn | `integration.parked_delivery` |
| 1.13 | `DEAD_LETTERS` | resolution (open by default), source, failedFrom | source, messageId, firstFailedOn, attempts, resolution | count | firstFailedOn | `integration.dead_letter_message` |
| 1.14 | `TASKS_PAST_DUE` | queue, taskType, overdueBy (0 days) | taskType, queue, assignee (user id), status, slaCode, dueAt, daysOverdue | count | dueAt | `workflow.task` (open tasks with `due_at` before now) |

### Readings, roles and scope

| # | Row | Proposed |
|---|---|---|
| 1.15 | Targets: which targets | Targets whose period includes `activeOn`. Actual counts only production in the target's own currency, at the branch or any node below it, as Sales' own target screen does (OQ-226 items 3 and 5). `daysLeft` is period end less the business date, never below 0. |
| 1.16 | Targets: roles and scope | `SALES_OFFICER`, `SALES_MANAGER` (approved, OQ-230 item 10) and the operations roles. Not limited by the caller's scope, as Sales' targets aren't (OQ-226 item 6). |
| 1.17 | Receipt register: sign | A reversal receipt's amount shows negative, so the total is the net received. `reversesReceipt` is the number of the receipt it reverses. |
| 1.18 | Receipt register: narration | The narration is free text a person typed. Proposed: the column is classed `PERSONAL`, so it is masked for a caller without the personal data read (OQ-206), as the receipt notice never merges it (OQ-233 item 1.10). |
| 1.19 | Receipt allocation: sign | A reversal receipt's allocations show negative, as in 1.17. |
| 1.20 | Receipt reports: roles and scope | Finance roles (`FINANCE_OFFICER`, `FINANCE_MANAGER`) and `AUDITOR`. Scope as the receipts screen (OQ-233 item 1.11): by the receipt's product and node; a receipt with neither only for callers without a scope limit. |
| 1.21 | Claim allocations: what a row is | One row per claim in each occurrence and layer, from the recalculation's `basis`. `identifiedOnClaim` is the recovery parts identified on that claim for that layer. An increase is identified on the claim whose change caused it (OQ-243 item 7), so one claim may carry an occurrence's whole recovery and the others none. `overRecovered` is identified less recoverable, when above 0. |
| 1.22 | Claim allocations: roles and scope | `REINSURANCE_OFFICER`, finance roles and `AUDITOR`. For callers without a scope limit, as the other reinsurance reports (OQ-230 item 8). |
| 1.23 | Operational reports (1.5 to 1.7): roles and scope | Parked deliveries and dead letters: `INTEGRATION_ADMINISTRATOR`, `OPERATIONS_ANALYST`. The payload is never a column, because it may hold personal data. Tasks past due: `CLAIMS_MANAGER`, `OPERATIONS_ANALYST` and the tenant's managers, within each task's stored record scope (OQ-169). |

### Limits in today's data

| # | Limit |
|---|---|
| 1.24 | Billing holds no policy number, only the policy's id (`policy_ref`). Receipt allocation shows the id. **New data:** a policy number kept by Billing from the issue events, which carry it. Section 3 needs the same. |
| 1.25 | The collecting bank is the payment's provider. The tenant's collections account (OQ-233 item 1.7, decided) isn't recorded yet, so it isn't a column. |
| 1.26 | Payments received before V0172 have no receipt, so they are in neither receipt report. |
| 1.27 | Claims settled before V0179 are in no occurrence, so they are not in the claim allocations report (OQ-243 item 10). |

### Not in this batch

| # | Report | Why |
|---|---|---|
| 1.28 | Unallocated receipts | Waits for overpayments as credit (OQ-233 slice 2). |
| 1.29 | Daily sales by bank | Waits for the collections account on the payment (OQ-233 item 1.7). |
| 1.30 | Salvage register, job distribution | Wait for E04 and E05 (OQ-232 slice 6, OQ-234). |
| 1.31 | Excess of loss premium against MDP, MDP statements, facultative summary statement, pending facultative placements | Wait for reinsurance slices 3, 4 and 9 (OQ-231). |
| 1.32 | Co-insurer payables (`billing.co_insurer_payable`) | No §16 report names them. They are read by the co-insurer statement (GEN-013, co-insurance slice 5), not by a report. |
| 1.33 | The clause library | No §16 report names it. Clauses print on documents (section 2). |

For Ade: approve, change or drop each row.

## 2. Documents slice 2 merge fields (OQ-235 slice 2; DOC-006)

When each document is made is decided (the record's Documents rows): the key facts statement at quote, and again at issue if the terms changed, for every line; the discharge voucher when a settlement is approved; the payment voucher when a claim payment is released. A signed discharge voucher comes back before payment for General claims, configurable per line. None is digitally signed by default.

The tenant's name, address and logo come from the letterhead (design note (i)). Fixed wording, such as a cooling-off period, a complaints address or a discharge clause, is the tenant's template text, not a merge field.

**Sensitivity** is the merge field dictionary's class (`document.ref_merge_field_dictionary.sensitivity`, DOC-004): PUBLIC, INTERNAL, CONFIDENTIAL, PERSONAL or HIGHLY_SENSITIVE. No field below is HIGHLY_SENSITIVE, so none of the three document types needs a HIGHLY_SENSITIVE category. Fields that would be, such as a Life insured's smoker status, a cause of death or a diagnosis, are left out on purpose.

### 2A. Key facts statement (`KEY_FACTS`)

| # | Field | Source | Sensitivity |
|---|---|---|---|
| 2.1 | `quote_number`, `quote_version` | `general.quote`; Life: `life.proposal.proposal_number` | CONFIDENTIAL |
| 2.2 | `product_code`, `product_version` | the quote or proposal | PUBLIC |
| 2.3 | `product_name` | **New data:** Product Factory's contract (`SellableProduct`) carries no name. Needs the product's name in it. | PUBLIC |
| 2.4 | `proposer_name` | Party's `IPartyDirectory.DisplayName` of `proposer_party_id` (Life: `applicant_party_id`) | PERSONAL |
| 2.5 | `quote_date`, `valid_until` | the business date the quote was issued (`GeneralQuoteIssued`); `general.quote.valid_until` | CONFIDENTIAL |
| 2.6 | `period_start`, `period_end` | `general.quote`. Life: none; `term_years` per cover instead (2.9) | CONFIDENTIAL |
| 2.7 | `annual_premium`, `currency` | `general.quote.premium`; Life: `life.proposal.quoted_premium` | CONFIDENTIAL |
| 2.8 | `premium_frequency`, `instalment`, `loading_pct` | `general.quote.premium_frequency`, premium over `premium_periods`, `premium_loading_pct`; Life: `life.proposal.frequency` | CONFIDENTIAL |
| 2.9 | `coverages` (rows): `coverage_code`, `sum_insured`, `excess` | General: `general.quote_coverage` (code, sum insured), excess from the coverage's `excess_schedule_code` in `product.cfg_limit_and_deductible_schedules` (`SellableProduct.Limits`). Life: `life.proposal_cover` (benefit, sum assured, term, premium) | CONFIDENTIAL |
| 2.10 | `limits` (rows): `coverage_code`, `limit_type`, `amount` or `percentage` | `SellableProduct.Limits` of the quoted version (LIMIT, SUBLIMIT, DEDUCTIBLE, EXCESS, AGGREGATE) | PUBLIC |
| 2.11 | `clauses` | the quote's clauses (`general.quote.clauses`, OQ-244), printed by the layout's CLAUSES block | PUBLIC |
| 2.12 | `exclusions` (rows): `code`, `name` | `product.cfg_exclusion_library`, for exclusions the product names | PUBLIC |
| 2.13 | `intermediary_code` | `general.quote.intermediary_code`, `life.proposal.intermediary_code` | INTERNAL |
| 2.14 | `co_insurance` (rows): `co_insurer_name`, `share_pct`, `role` | the quote's arrangement (`general.quote.co_insurance`), names from Party | CONFIDENTIAL |
| 2.15 | Tax on the premium | **New data:** the quote holds one premium. The tax is in Rating's result lines (`rating.rating_result_line`) but no contract returns it to General. Left out until one does. | CONFIDENTIAL |
| 2.16 | When at issue | At issue, only when the policy's premium, frequency, sum insured, coverages, excesses or clauses differ from the accepted quote version. General compares them, as it holds both. The same fields, from `GeneralPolicyIssued` and Life's `LifePolicyIssued`, with `policy_number` added. | — |
| 2.17 | Health | Health has no quote. Proposed: at enrolment (`HealthMemberEnrolled`), with member number, plan, option, start date and contribution. **Needs Ade**, since the record says "at quote". | CONFIDENTIAL |

### 2B. Discharge voucher (`DISCHARGE_VOUCHER`)

Produced on `general.GeneralClaimApproved`, and for Life on `life.LifeClaimApproved`.

| # | Field | Source | Sensitivity |
|---|---|---|---|
| 2.18 | `claim_number` | the event | CONFIDENTIAL |
| 2.19 | `policy_number` | General: `general.policy` through the claim's `policy_id`; Life: `life.policy` | CONFIDENTIAL |
| 2.20 | `loss_date`, `cause_code`, `peril_code` | `general.claim`. Life: the claim's `EventDate` and claim type | CONFIDENTIAL |
| 2.21 | `risk_description` | the claim's risk object (`general.risk_object`: object type and the attributes its schema marks for display, such as a vehicle registration) | PERSONAL |
| 2.22 | `assessed_amount`, `excess_applied` | `general.loss_assessment` (GEN-008). None on a Life voucher | CONFIDENTIAL |
| 2.23 | `settlement_gross`, `premium_offset`, `amount_payable`, `currency` | the event: `Amount` is what is paid, `PremiumOffset` the arrears deducted (OQ-137), gross = both. Life: `LoanOffset` in place of the premium offset | CONFIDENTIAL |
| 2.24 | `settled_to_date` | `general.claim.settled_to_date` (V0174), so a voucher after a reopen shows what was already paid (OQ-232 item 13.1) | CONFIDENTIAL |
| 2.25 | `payee_name` | Party's `DisplayName` of the payee. Life: one row per payee (`Payees`), each with its amount | PERSONAL |
| 2.26 | `bank_account_last4` | Party's `IBankAccounts.Get(...).Last4`. Never the full number | PERSONAL |
| 2.27 | `bank_name` | **New data:** `BankAccountRef` carries no bank code. Needs it in Party's contract. | PERSONAL |
| 2.28 | `approved_on` | the business date of the event | INTERNAL |
| 2.29 | `reserve_type` | the event | INTERNAL |
| 2.30 | Signature lines | the layout's signature block for the claimant and a witness. Not merge fields. | — |

### 2C. Payment voucher (`PAYMENT_VOUCHER`)

Produced on `claims.ClaimPaymentInstructed` (an approved instruction released), for General and Life. Health pays providers through payment runs, which already have the remittance advice.

| # | Field | Source | Sensitivity |
|---|---|---|---|
| 2.31 | `instruction_ref`, `attempt` | `claims.claim_payment_instruction` | INTERNAL |
| 2.32 | `claim_number`, `line` | the event (`ClaimNumber`, `Domain`) | CONFIDENTIAL |
| 2.33 | `policy_number` | the claim register's `policy_ref`, numbered by General or Life through their contract | CONFIDENTIAL |
| 2.34 | `payee_name` | Party's `DisplayName` of `PayeePartyId` | PERSONAL |
| 2.35 | `bank_account_last4` | Party's `IBankAccounts.Get(BankAccountId).Last4` | PERSONAL |
| 2.36 | `amount`, `premium_offset`, `currency` | the event's `Amount` (what is paid) and the instruction's `premium_offset` | CONFIDENTIAL |
| 2.37 | `reserve_type` | `claims.claim_payment_instruction.reserve_type` | INTERNAL |
| 2.38 | `released_on` | the business date of the event | INTERNAL |
| 2.39 | `released_by`, `approved_by` | **New data for names:** only user ids are held (`released_by`, the approval's checker). Proposed: leave them out. A voucher to the payee needn't name staff. | INTERNAL |
| 2.40 | `payment_ref` | Not available at release: Payments makes the payment when it batches it. Left out. | INTERNAL |
| 2.41 | Voucher number | **New data:** no numbering scheme covers vouchers. Proposed: the instruction reference is the voucher's reference, with no new sequence. | INTERNAL |

### 2D. Whom each is for

| # | Row | Proposed |
|---|---|---|
| 2.42 | Recipient and language | Key facts: the proposer. Discharge voucher: the payee. Payment voucher: the payee. Language by the recipient's chain (localisation §5). |
| 2.43 | Document categories | One category each, classified CONFIDENTIAL, with the tenant's retention rule. |

For Ade: approve, change or drop each row.

## 3. Statements and age analysis (OQ-233 slice 5; BIL-009)

Fixed by the record: the columns (date, document number, type, description, debit, credit, running balance, currency) and the age bands (current, 30, 60, 90, 120 and over 120 days). The rest is below. Statements run through the reports framework, with PDF and XLSX, and can also be a Documents template (DOC-006).

### Which statements

| # | Statement | Proposed |
|---|---|---|
| 3.1 | Per billing account (`STATEMENT_ACCOUNT`) | One account, one currency (`billing.billing_account.currency`). |
| 3.2 | Per customer, full history (`STATEMENT_CUSTOMER`) | Every account of the payer (`payer_party_id`), one section per currency, from the first document. |
| 3.3 | Per policy (`STATEMENT_POLICY`) | Documents whose `policy_ref` is the policy. A receipt shows only the part allocated to the policy's invoices. |
| 3.4 | Intermediary's debtors statement (`DEBTORS_INTERMEDIARY`) | For an intermediary: its clients' open invoices, with the age bands. Built in Billing once Billing knows each policy's intermediary (3.17), so it is not a cross-module report in batch 3. |
| 3.5 | Age analysis per customer (`AGE_CUSTOMER`) and per intermediary (`AGE_INTERMEDIARY`) | One row per payer or intermediary and currency, with the outstanding in each band. |

### Header fields

| # | Field | Source |
|---|---|---|
| 3.6 | Statement date | the business date it is run on |
| 3.7 | Period from and to | parameters (3.13) |
| 3.8 | Payer name, party number | Party's `Labels` |
| 3.9 | Account numbers | `billing.billing_account.account_number` |
| 3.10 | Policy number and product (policy statement) | `product_code` from the invoices; the number is **new data** (row 1.24) |
| 3.11 | Opening balance, total debits, total credits, closing balance, amount overdue | worked out from the lines (3.14, 3.15) |
| 3.12 | Age band totals | as 3.19 |

### Which documents appear

| # | Document | Side | Date | Description |
|---|---|---|---|---|
| 3.13 | Invoice (`billing.invoice`, INVOICE), including recovery and clawback invoices | debit | `issue_date` | its first line's description (`billing.invoice_line`), with the cover dates |
| 3.14 | Credit note (`billing.invoice`, CREDIT_NOTE) | credit | `issue_date` | "Credit note for" the invoice it credits (`reverses_invoice_id`) |
| 3.15 | Receipt (`billing.receipt`, RECEIPT) | credit | `receipt_date` | the narration |
| 3.16 | Reversal receipt (`billing.receipt`, REVERSAL) | debit | `receipt_date` | the reversal reason |
| 3.17 | Refund paid (`billing.refund_request`, PAID) | debit | **New data:** the request has no paid date, only `updated_at`. Proposed: the business date of `updated_at` until a paid date is added. | its reason code's wording |
| 3.18 | Co-insurer payables (`billing.co_insurer_payable`) | not shown | — | They are what the tenant owes a follower, not the payer's account. They go on the co-insurer statement (GEN-013, co-insurance slice 5). |
| 3.19 | Overpayment credit | later | — | Added with OQ-233 slice 2, as a credit line and an "unallocated" figure. |

### Balance and period rules

| # | Row | Proposed |
|---|---|---|
| 3.20 | Opening balance | Debits less credits dated before the period's start. The customer statement starts at the first document, so it opens at 0. |
| 3.21 | Running balance | After each line, in date order, then document number. One running balance per currency. |
| 3.22 | Period default | Account and policy statements: month start to today. Customer statement: full history. |
| 3.23 | Documents before migration | A premium brought from before migration (B-013) is an invoice and appears. Balances brought over with no document don't appear. |
| 3.24 | Age bands | By days past the invoice's due date on the as-at date: current (not yet due), 30 (1 to 30 days), 60 (31 to 60), 90 (61 to 90), 120 (91 to 120), over 120. |
| 3.25 | What is outstanding | An invoice's total, less what is allocated to it (`allocated_amount`), less its credit notes. |
| 3.26 | Intermediary | The intermediary on the policy when the invoice was issued. A broker of record change (`GeneralPolicyIntermediaryChanged`) moves later invoices only. **New data:** the issue events don't carry the intermediary. The record says it reaches Billing from the policy events it reads, so `GeneralPolicyIssued` and `LifePolicyIssued` need an `IntermediaryCode`. (`IPolicyDistribution.For` already returns it, as Analytics and Distribution read it, and could serve until then.) |
| 3.27 | Who sees them | Finance roles, `CUSTOMER_SERVICE_AGENT` (account, customer and policy statements), `DISTRIBUTION_ADMINISTRATOR` (intermediary statements), `AUDITOR`. In the portals: a member sees their own customer statement, and a broker its own debtors statement and its clients' statements, by the portal's relationship scope. |
| 3.28 | Scope | A line is within scope by its invoice's product and node, as receipts (OQ-233 item 1.11). A statement leaves out lines outside the caller's scope and says so in its header. |

For Ade: approve, change or drop each row.

## 4. Default dashboard KPIs per role (OQ-236 slice 4; RPT-005)

Decided: KPI tiles, bars, lines and tables. A KPI comes only from a report total. Cached for 15 minutes. One dashboard per role. Each tile below names a report and the total it shows, with fixed parameters. A tile shows one figure per currency. A user sees a tile only if the tenant's catalogue grants them its report. Reports marked (B2) are in section 1, and (S) in section 3.

| # | Role template | Tile | Report | Total | Parameters |
|---|---|---|---|---|---|
| 4.1 | `CLAIMS_HANDLER` | Open General claims | `GENERAL_OPEN_CLAIMS` | count of claimNumber | — |
| 4.2 | `CLAIMS_HANDLER` | Assessments outstanding | `GENERAL_ASSESSMENTS` | count; sum of assessed | — |
| 4.3 | `CLAIMS_HANDLER` | My tasks past due | `TASKS_PAST_DUE` (B2) | count | assignee: the user |
| 4.4 | `CLAIMS_MANAGER` | Claims registered this month | `CLAIMS_REGISTER` | count of claimNumber | month to date |
| 4.5 | `CLAIMS_MANAGER` | Paid this month | `CLAIM_RESERVE_MOVES` | sum of paid | month to date |
| 4.6 | `CLAIMS_MANAGER` | Reserve change this month | `CLAIM_RESERVE_MOVES` | sum of reserveChange | month to date |
| 4.7 | `CLAIMS_MANAGER` | Recovered this month (salvage and third party) | `CLAIM_RESERVE_MOVES` | sum of recovered | month to date |
| 4.8 | `CLAIMS_MANAGER` | Reinsurance recoverable | `RE_RECOVERIES` | sum of recoverable; sum of settled | year to date |
| 4.9 | `CLAIMS_MANAGER` | Claims in each status (bar) | `GENERAL_CLAIM_TAT` | sum of claims, by status | year to date |
| 4.10 | `CLAIMS_MANAGER` | Fraud cases | `FRAUD_CASES` | count of caseNumber | status OPENED, and INVESTIGATING (two figures: the status parameter takes one value) |
| 4.11 | `CLAIMS_MANAGER` | Provider open jobs | `GENERAL_PROV_LOAD` | sum of open; sum of openAmount | — |
| 4.12 | `HEALTH_CLAIMS_ASSESSOR` | Claims paid this month | `HEALTH_CLAIMS_PAID` | sum of claims; sum of paid | month to date |
| 4.13 | `HEALTH_CLAIMS_ASSESSOR` | Pre-authorisations | `HEALTH_PREAUTHS` | sum of preauthorisations; sum of authorised | month to date |
| 4.14 | `HEALTH_MEMBERSHIP_ADMINISTRATOR` | Memberships | `HEALTH_MEMBERSHIPS` | sum of memberships | — |
| 4.15 | `GENERAL_UNDERWRITER` | General policies in force | `GENERAL_POLICIES` | count; sum of annualPremium | — |
| 4.16 | `GENERAL_UNDERWRITER` | Quote conversion | `GENERAL_CONVERSION` | count of quoteNumber; count of policyNumber | year to date |
| 4.17 | `GENERAL_UNDERWRITER` | Sum insured by zone (bar) | `GENERAL_ACCUMULATION` | sum of sumInsured | — |
| 4.18 | `LIFE_UNDERWRITER` | Life policies | `LIFE_POLICIES` | count of policyNumber | — |
| 4.19 | `LIFE_UNDERWRITER` | New business pipeline | `LIFE_NEW_BUSINESS` | count; sum of quotedPremium | — |
| 4.20 | `FINANCE_OFFICER` | Received this month | `RECEIPT_REGISTER` (B2) | count; sum of amount | month to date |
| 4.21 | `FINANCE_OFFICER` | Collections this month | `COLLECTIONS` | sum of payments; sum of amount | month to date |
| 4.22 | `FINANCE_OFFICER` | Payments with an unknown outcome | `CASH_MOVEMENTS` | count of paymentRef | status UNKNOWN, year to date |
| 4.23 | `FINANCE_OFFICER` | Reconciliation exceptions | `RECON_EXCEPTIONS` | count; sum of amount | — |
| 4.24 | `FINANCE_OFFICER` | Arrears | `ARREARS_AGEING` | count; sum of amountOverdue | status OPEN |
| 4.25 | `FINANCE_MANAGER` | All of 4.20 to 4.24 | as above | as above | as above |
| 4.26 | `FINANCE_MANAGER` | Paid out this month | `PAYOUTS` | count; sum of amount | month to date |
| 4.27 | `FINANCE_MANAGER` | Refunds waiting | `REFUNDS` | count; sum of amount | status REQUESTED |
| 4.28 | `FINANCE_MANAGER` | Age analysis (bar) | `AGE_CUSTOMER` (S) | sum of each band | today |
| 4.29 | `DISTRIBUTION_ADMINISTRATOR` | Commission payable and paid | `INTERMEDIARY_COMM` | sum of payable; sum of paid; sum of recoveryOwed | year to date |
| 4.30 | `REINSURANCE_OFFICER` | Premium ceded | `RE_CESSIONS` | sum of cededPremium | year to date |
| 4.31 | `REINSURANCE_OFFICER` | Recoveries | `RE_RECOVERIES` | sum of recoverable; sum of settled | year to date |
| 4.32 | `REINSURANCE_OFFICER` | Excess of loss identified | `RE_XL_CLAIM_ALLOC` (B2) | sum of identifiedOnClaim | year to date |
| 4.33 | `SALES_OFFICER` | My open pipeline | `SALES_PIPELINE` | count; sum of expectedPremium | stage kind OPEN, owner: the user (**new data:** the pipeline report has no owner parameter; needs one) |
| 4.34 | `SALES_OFFICER` | My targets | `SALES_TARGETS` (B2) | sum of target; sum of actual | salesOfficer: the user |
| 4.35 | `SALES_MANAGER` | Pipeline | `SALES_PIPELINE` | count; sum of expectedPremium | stage kind OPEN |
| 4.36 | `SALES_MANAGER` | Won this year | `SALES_CONVERSION` | sum of won; sum of expectedPremiumWon | year to date |
| 4.37 | `SALES_MANAGER` | Targets against actual | `SALES_TARGETS` (B2) | sum of target; sum of actual; sum of variance | today |
| 4.38 | `OPERATIONS_ANALYST` | Written premium (line) | `WRITTEN_PREMIUM` | sum of writtenPremium, by month | year to date |
| 4.39 | `OPERATIONS_ANALYST` | Claims incurred (line) | `CLAIMS_INCURRED` | sum of incurred, by month | year to date |
| 4.40 | `OPERATIONS_ANALYST` | Loss ratio | `LOSS_RATIO` | sum of incurred; sum of writtenPremium | year to date |
| 4.41 | `OPERATIONS_ANALYST` | Renewals | `RENEWALS` | sum of due; sum of renewed; sum of lapsed | year to date |
| 4.42 | `CUSTOMER_SERVICE_AGENT` | My tasks past due | `TASKS_PAST_DUE` (B2) | count | assignee: the user |
| 4.43 | `COMPLIANCE_OFFICER` | Fraud cases | `FRAUD_CASES` | count | status OPENED, and INVESTIGATING (two figures) |
| 4.44 | `AUDITOR`, `HEALTH_AUDITOR` | None by default | — | — | They read reports; a dashboard adds nothing they need. |
| 4.45 | `TENANT_ADMIN`, `PRODUCT_MANAGER`, `LINE_CONFIGURATION_MANAGER`, `DATA_PROTECTION_OFFICER` | None by default | — | — | Their work is configuration and requests, shown in the inbox. |
| 4.46 | `PLATFORM_ADMIN`, `PLATFORM_STATIC_DATA_STEWARD` | None | — | — | The operator tenant holds no business data (ADR-024). |
| 4.47 | `BROKER`, `MEMBER`, `PROVIDER` | None | — | — | External users get no figures today. The portals' attention read covers what they must act on. |

### Operational risk indicators

The record names four indicators the platform already has. Each is a tile, on `OPERATIONS_ANALYST`'s dashboard and `INTEGRATION_ADMINISTRATOR`'s (rows 4.48 to 4.51 only for the latter), from a report total.

| # | Indicator | Report | Total | Parameters |
|---|---|---|---|---|
| 4.48 | Parked and dead-lettered deliveries | `PARKED_DELIVERIES` (B2) | count | status PARKED, WAITING, FAILING, DEAD_LETTERED |
| 4.49 | Dead-lettered messages | `DEAD_LETTERS` (B2) | count | open |
| 4.50 | Payments with an unknown outcome | `CASH_MOVEMENTS` | count of paymentRef | status UNKNOWN |
| 4.51 | Fraud cases | `FRAUD_CASES` | count | status OPENED, and INVESTIGATING (two figures) |
| 4.52 | Items past their service level | `TASKS_PAST_DUE` (B2) | count | — |

A risk and incident register waits for a tenant's specification (the record).

For Ade: approve, change or drop each row.

## 5. Report batch 3: the cross-module reports (OQ-236 slice 2; RPT-002)

The list is concrete: the nine cross-module §16 reports. Each reads Analytics' read model, fed by events (RPT-002), never another module's schema. The record's definitions apply:
- **Company** is the tenant's legal entity (`tenant.tenant.legal_name`), one value per tenant. Business units are organisation nodes.
- **Underwriting year** is the policy's inception year in direct reports, and the treaty year in reinsurance reports. Each column is labelled as such.
- **Region** is the organisation node. **Location** is the risk's address (`general.risk_object.subdivision`, `postal_code`).
- **Section** is left out until package products (GEN-023) exist.
- **Class** is the product's class in the product taxonomy, as Sales reads it (`IProductClasses`).
- Each read model row carries branch (organisation node) and product, so the caller's scope applies.

Analytics today reads the channel and branch of a policy through each line's `IPolicyDistribution`, which also returns the intermediary. That query serves the intermediary and branch columns below.

This section drafts all nine, but more briefly than section 1. Each report lists the event fields it needs that no event carries today (**new data**). Columns can be settled in detail when slice 2 is built.

| # | Code | Report | Parameters (default) | Columns | Totals | Events read | New data |
|---|---|---|---|---|---|---|---|
| 5.1 | `OUTSTANDING_CLAIMS` | Outstanding claims by company, branch, class, intermediary and insured | asAt (today), groupBy (branch, class, intermediary or insured), line | company, groupValue, currency, claims, outstanding, of which indemnity, of which expense | sum of claims, outstanding | `ClaimNumberAllocated`, `ClaimReserveChanged` (outstanding by reserve type), the policy issue events (product, node, policyholder) | None for General and Life. Health claims carry no product on their events (as Analytics notes today), so Health is left out. |
| 5.2 | `CLAIMS_PAID_UY` | Claims paid by underwriting year and date of loss | paidFrom (year start), paidTo (today), underwritingYear, lossFrom, lossTo, product, branch | underwritingYear (inception), lossYear, lossMonth, product, branch, currency, claims, paid | sum of claims, paid | `ClaimPaymentCompleted`, `GeneralClaimSettled` (loss date), `LifeClaimRegistered` (event date), policy issue events (period start, inception date) | None. |
| 5.3 | `CLAIMS_PAID_RECOV` | Claims paid with reinsurance recoveries | paidFrom (year start), paidTo (today), product, treaty | claimNumber, product, branch, currency, paid, recoverable, recovered, net | sum of paid, recoverable, recovered, net | `ClaimPaymentCompleted`, `RecoveryBilled`, `RecoverySettled` | None. |
| 5.4 | `RE_PREMIUM_CEDED` | Premium ceded by class, branch and region | periodFrom (year start), periodTo (today), treaty, groupBy (class, branch) | treaty, underwritingYear (treaty), class, branch, currency, grossPremium, cededPremium | sum of both | `CessionCalculated` (policy ref, premium change), joined in the read model to the policy's product and node from issue events | "Region" and "branch" are both the organisation node; proposed: one column, branch, with a region level from the node hierarchy. Needs Ade if a region is a separate level. |
| 5.5 | `RE_TREATY_CLAIMS` | Claims incurred, outstanding and facultative claims per treaty, by date of loss and underwriting year | treaty, underwritingYear (treaty), lossFrom, lossTo | treaty, underwritingYear, lossYear, currency, claims, incurred, paid, outstanding, facultativeRecoverable | sums | `ClaimReserveChanged`, `ClaimPaymentCompleted`, `RecoveryBilled` | **New data:** which treaty covers a claim is Reinsurance's. The read model needs it on an event, for example the treaty of each cession on `CessionCalculated` applied to the claim's policy. |
| 5.6 | `RE_OUTSTANDING_SPLIT` | Outstanding claims with reinsurance splits | asAt (today), treaty, product | claimNumber, product, currency, outstanding, treatyShare, facultativeShare, netRetained | sums | as 5.1, plus `CessionCalculated` | **Needs a rule:** a reinsurer's share of an outstanding claim isn't calculated anywhere today. Proposed: the policy's ceded share of sum insured (ceded over gross) applied to the outstanding, for proportional treaties only. Excess of loss shares aren't split until paid. |
| 5.7 | Debtors per intermediary | — | — | — | — | — | Built in Billing as the intermediary's debtors statement (row 3.4), not here. |
| 5.8 | `DEBTORS_SPLIT` | Debtors split direct and facultative | asAt (today), product, branch | kind (direct or facultative), product, branch, currency, invoices, outstanding, and the age bands of 3.24 | sums | `InvoiceIssued`, `CreditNoteIssued`, `InvoiceSettled`, `InvoiceOverdue` | **Needs Ade:** no record marks a policy as facultative business. Inward facultative reinsurance isn't built. Proposed: "facultative" means a co-insured policy the tenant follows (its share billed), until inward business exists. |
| 5.9 | `GWP_BY_CLASS` | Gross premium written by class, business unit or channel, and location | writtenFrom (year start), writtenTo (today), groupBy (class, business unit, channel), location level (subdivision or none) | groupValue, location, currency, policies, writtenPremium | sums | the issue, endorsement and cancellation events Analytics already projects | **New data:** the risk's subdivision isn't on `GeneralPolicyIssued`. It needs each risk's subdivision (and sum insured) on the event. A policy with several risks in different places splits its premium by risk. |

| # | Row | Proposed |
|---|---|---|
| 5.10 | Roles | Operations roles, finance roles, `REINSURANCE_OFFICER` for 5.4 to 5.6, `COMPLIANCE_OFFICER` and `AUDITOR`. |
| 5.11 | Rebuild | Each fact is rebuilt from `analytics.event_log` (OQ-065). Events from before a field was added have none, so those rows show the field blank. |
| 5.12 | Currency | Each row is in its own currency. No report converts: the read model assumes none (Analytics' existing `TODO(spec)`). |

For Ade: approve, change or drop each row.

## What could not be drafted, for lack of data

- **Product name** on the key facts statement (2.3): not in Product Factory's contract.
- **Tax on a quote** (2.15): in Rating's result lines, not returned to General.
- **Bank name** on the discharge voucher (2.27): not in Party's bank account contract.
- **Voucher numbers** (2.41): no numbering scheme for vouchers.
- **Policy number in Billing** (1.24, 3.10): Billing holds only the policy's id.
- **Intermediary on the issue events** (3.26): the events don't carry it.
- **A refund's paid date** (3.17): not recorded.
- **Owner parameter on the pipeline report** (4.33): not offered today.
- **Treaty per claim, reinsurers' shares of outstanding, facultative business, the risk's location** (5.5, 5.6, 5.8, 5.9): need a rule or event fields, as each row says.
- **The Health key facts statement** (2.17): Health has no quote.
