# Reports batch 1: single-module reports (A-001 design note (f))

- **Status:** **Approved (Ade, 29 December 2026)**, as drafted, with every recommendation below. PDF library: PDFsharp 6.2.4 (ADR-029).
- **Source:** A-001 §16 and design note (f) in [`addenda/a001-design-notes.md`](addenda/a001-design-notes.md); RPT-003 (export).

## Where the 31 §16 reports stand
| Class | Reports | Count |
|---|---|---|
| Batch 1: one module holds the data today | Claims turnaround, reserve movements, provider workload, claims status register, treaty risk profile, facultative outward register, payments and receipts combined, commission per intermediary, sales pipeline, sales conversion | 10 |
| Waits for a later step | Salvage register (E04), job distribution (E04/E05), five reinsurance reports on layers, MDP and placements (E01), four receipting reports (E06), sales targets (E03; its data is now in Sales slice 3) | 12 |
| Cross-module, after the read models | Outstanding claims by company and more, claims paid by underwriting year, claims paid with recoveries, premium ceded by class and region, reinsurance claims per treaty, outstanding claims with reinsurance splits, two debtors reports, gross premium written by class and location | 9 |

The reports join the existing reports framework (`GET /reports`, `POST /reports/{code}/runs`). Who may run and export each one comes from the tenant's report catalogue.

## Batch 1
| Code | Module | Report | What it shows |
|---|---|---|---|
| `CLAIM_RESERVE_MOVES` | Claims | Reserve movement register | Every reserve, payment and recovery movement in a period, with the outstanding after each |
| `GENERAL_CLAIM_TAT` | General | Claims turnaround by status | Per status: claims that entered it, how many are still in it, average and longest days |
| `GENERAL_CLAIM_STATUS` | General | Claims status register with history | One row per status change of a General claim |
| `GENERAL_PROVIDER_LOAD` | General | Service provider workload | Per assessor or repairer: open and completed jobs, oldest open, open amount |
| `RE_RISK_PROFILE` | Reinsurance | Treaty risk profile | Ceded risks per treaty in bands of sum insured or premium, gross and ceded |
| `RE_FAC_OUTWARD` | Reinsurance | Facultative outward premium register | Each facultative cession: arrangement, reinsurer, share, premium |
| `CASH_MOVEMENTS` | Payments | Payments and receipts combined | Money in and out in a period, by method and status |
| `INTERMEDIARY_COMMISSION` | Distribution | Commission per intermediary | Accrued, payable, paid, clawed back and recovery owed, per intermediary |
| `SALES_PIPELINE` | Sales | Pipeline | Opportunities at a stage kind, with days in stage and expected premium |
| `SALES_CONVERSION` | Sales | Conversion | Per product, team or owner: created, quoted, won, lost, conversion and win rates |

## Columns
Money is always an amount with its currency column, totalled per currency. Each module applies the caller's branch and product scope, as today's reports do.

| Code | Parameters (default) | Columns | Totals | Source tables |
|---|---|---|---|---|
| `CLAIM_RESERVE_MOVES` | movedFrom (month start), movedTo (today), line, movementType, reserveType, product | claimNumber, line, product, branch, movedOn, movementType, reserveType, currency, reserveChange, paid, recovered, premiumOffset, netPaid, outstandingAfter | count; sum of reserveChange, paid, recovered | `claims.claim_financial_movement`, `claims.claim_register` |
| `GENERAL_CLAIM_TAT` | notifiedFrom (year start), notifiedTo (today), product | status, product, branch, claims, stillIn, averageDays, longestDays | sum of claims | `general.claim_status_history`, `general.claim` |
| `GENERAL_CLAIM_STATUS` | changedFrom (month start), changedTo (today), status, product | claimNumber, product, branch, lossDate, notifiedOn, currentStatus, fromStatus, toStatus, changedOn, daysInPrevious, decisionOutcome | count | `general.claim`, `general.claim_status_history` |
| `GENERAL_PROVIDER_LOAD` | kind (assessor or repairer), completedFrom (month start), completedTo (today), product | provider, kind, open, completed, oldestOpenDays, currency, openAmount | sum of open, completed, openAmount | `general.loss_assessment`, `general.repair_estimate`, `general.claim` |
| `RE_RISK_PROFILE` | treaty, asAt (today), bandBy (sum insured or premium), bands | treaty, currency, band, bandFrom, bandTo, risks, grossSumInsured, grossPremium, cededSumInsured, cededPremium | sum of risks and the four amounts | `reinsurance.cession` |
| `RE_FAC_OUTWARD` | periodFrom (year start), periodTo (today), reinsurer, product | arrangement, policyNumber, reinsurer, share, product, periodStart, periodEnd, currency, grossSumInsured, grossPremium, cededSumInsured, facPremium, calculatedOn | count; sum of cededSumInsured, facPremium | `reinsurance.cession`, `reinsurance.mst_facultative_arrangements` |
| `CASH_MOVEMENTS` | from (month start), to (today), direction, status, method | paymentRef, direction, purpose, businessRefType, method, provider, status, initiatedOn, valueDate, currency, received, paidOut | count; sum of received, paidOut | `payment.payment` |
| `INTERMEDIARY_COMMISSION` | dueFrom (year start), dueTo (today), intermediary | intermediary, name, currency, accrued, payable, paid, clawedBack, recoveryOwed | count; sum of each amount | `commission.commission_entitlement`, `commission.clawback`, `commission.commission_recovery`, `commission.mst_intermediary_register` |
| `SALES_PIPELINE` | stageKind (open), product, team | opportunity, product, stage, stageKind, owner, team, createdOn, stageEnteredOn, daysInStage, currency, expectedPremium, lostReason | count; sum of expectedPremium | `sales.opportunity`, `sales.opportunity_stage_entry` |
| `SALES_CONVERSION` | createdFrom (year start), createdTo (today), groupBy (product, team or owner) | groupValue, currency, created, reachedQuotation, won, lost, open, conversionRate, winRate, expectedPremiumWon | sum of the counts and expectedPremiumWon | `sales.opportunity`, `sales.opportunity_stage_entry` |

**Limits in today's data, carried into these reports:**
- Claims that existed before the status history began have one history row, their status at that time.
- A movement is dated by when it was made, not by its business date: the table holds no business date.
- Providers show by party id, as `GENERAL_ASSESSMENTS` does (OQ-208).
- Reinsurance cessions from before gross amounts were recorded show zero gross.
- A facultative arrangement has one reinsurer and no commission until E01 adds them.
- In `CASH_MOVEMENTS`, "receipts" are payments in, not the numbered receipts E06 adds.

## Decisions (approved as recommended)
| # | Question | Decision |
|---|---|---|
| 1 | Is a claim "stage" (turnaround) its status, or does it wait for CLM-010's stages in E04? Life and Health too? | Status, General first; Life and Health in a later batch |
| 2 | A first notification has no claim number: show it, or leave it out of the status register? | Show it, number blank |
| 3 | Reserve movements: date by when recorded, or add a business date by migration? Include Health? | Date as recorded for now; Health later |
| 4 | Providers by party id until OQ-208 settles names? | Yes |
| 5 | Treaty risk profile bands: tenant settings or a parameter? Per currency? A risk is a policy? | A parameter, per currency, one risk per policy |
| 6 | Facultative register without commission, one reinsurer per arrangement, before E01? | Yes, extended in E01 |
| 7 | "Commission receivable": payable to intermediaries, recoveries they owe, or reinsurance commission? | The first two, as drafted |
| 8 | Payments and receipts: each payment, or a summary by day and method? | Each payment; a summary later if wanted |
| 9 | Sales reports: which roles run them; scope by product only? | Sales and operations roles; product scope only |
| 10 | Conversion: wait for slice 2, so quotation and won come from quotes and policies? | Build now; slice 2 (merged) makes it automatic |
| 11 | Add the batch 1 rows to the sample tenant's report catalogue, export allowed? | Yes |
| 12 | PDF library | PDFsharp 6.2.4, frozen, as a recorded exception (ADR-029); ClosedXML for XLSX |
