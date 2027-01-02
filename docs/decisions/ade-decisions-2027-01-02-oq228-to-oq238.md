# Ade's decisions on OQ-228 to OQ-238 (2 January 2027)

**Approved by Ade on 2 January 2027: every row below, as recommended.** Drafted by the review session from `docs/decisions/open-questions.md` at `3051156`, SRS addendum A-001 (decisions A-1 to A-10) and common insurance practice; Ade approved X1 to X5 first, then every other row, and asked for the correction in OQ-232 item 13.1 to be built first.

How to read this record:

- Each row answers a "needs Ade" item, or a `TODO(spec)` default, in the open question it names. Where a row says **confirm as built**, the merged behaviour stands unchanged.
- **OQ-232 item 13.1 is a correction, built first:** a settlement after a reopen, and the claim screen's remaining limit, are net of what the claim was already paid. As merged, a reopened claim can be settled again up to its full limit.
- Rows marked *(check with Britam)* or *(check the Malawi and Mozambique rules)* are approved as the default; the customer's workshops may refine them, through a new open question.
- Where a row leaves a detail unstated, the back end follows its own proposal in the open question and records the reading as usual.
- Each open question is updated to point here when its slice is built; the open questions themselves are not rewritten by this record.

## Shared decisions (X1 to X5)

| # | Decision | Recommendation | Unblocks |
| --- | --- | --- | --- |
| X1 | Exchange rates for other modules | Finance publishes `IExchangeRates`: the spot rate in force on the business date. Where no rate exists, callers fail closed, as approvals do today. | Approval levels in other currencies (OQ-232 1.5), foreign-currency commission (OQ-233 slice 8) |
| X2 | Email to staff users | Communications gains a staff-user recipient whose address Identity resolves from the user account. | Approval emails (OQ-232 slice 2), staff notices (OQ-235 slice 6), report schedules (OQ-236 slice 3) |
| X3 | Reinsurers and reinsurance brokers | Both become parties, with the roles `REINSURER` and `REINSURANCE_BROKER`. The reinsurer register keeps reinsurance attributes (rating, residency, local registration) and points to the party. Bank accounts and their verification are then Party's, as for everyone else. | Reinsurance slices 6 to 10 (OQ-231) |
| X4 | Files uploaded from portals | PDF, JPEG and PNG only, checked by content as well as declared type, at most 10 MB a file. The tenant names which portal roles may upload to each category. | Provider portal (OQ-234 1.5), portal proof of payment (OQ-233 slice 10) |
| X5 | Numbering of fiscal documents | Invoices, credit notes and receipts are numbered in an unbroken sequence per tenant, document type and year. The counter is taken inside the transaction that issues the document. | Receipts (OQ-233 1.3), fiscalisation (OQ-233 slice 11) |

X5 is an inference, not a verified rule: tax authorities commonly require unbroken invoice numbering, and Malawi's electronic invoicing system has been mandatory since May 2026. The Malawi and Mozambique rules for receipts should be checked before slice 11 is built.

## Co-insurance (OQ-228, OQ-229)

Common market practice is that the lead bills 100%, pays the intermediary's commission on 100%, and pays each follower its share less its share of commission and any lead fee. Approved: build that, configurable per arrangement.

| Item | Question | Recommendation |
| --- | --- | --- |
| 228 slice 2 | Does the lead keep a fee from followers' shares? | Yes, optionally: a lead fee percentage on the arrangement, default 0, deducted from each follower's payable and shown on its statement. *(check with Britam)* |
| 228 slice 2 | On which share is commission paid? | On the billed basis. When leading, commission is paid on 100% and each follower's payable is net of its share of commission. When following, the tenant pays commission on its own share only if the arrangement says so, because the lead normally pays the intermediary. |
| 228 slice 3 | When is a follower's loss notice sent? | Both. At registration (so the follower can reserve) and at payment (with the amount it owes). The tenant can turn either off by not configuring its template. |
| 229 items 1 to 9 | Ceding only the tenant's share | Confirm as built. |

## Reinsurance (OQ-231)

Approved: every formula's terms live on the treaty, with no platform defaults (decision A-3), that reinsurers and brokers become parties (X3), and that reinsurance accounts stay in Reinsurance, posted to Finance, rather than becoming Billing invoices.

| Slice | Question | Recommendation |
| --- | --- | --- |
| 2 | Layers: a new table or columns on the treaty? | A new Tier 1 static data table of layers under the treaty, under maker-checker. A programme has several layers, which columns can't hold. |
| 2 | What is an "occurrence"? | An optional event code on a General claim, from tenant static data of events (name, peril, start and end dates). Claims sharing an event code are one occurrence; a claim with none is its own occurrence. Set at notification or later, with audit. |
| 2 | The net loss definition's options | Flags on each treaty: deduct facultative recoveries, deduct salvage and subrogation, include loss adjustment expenses. Co-insurers' shares are always deducted, since the tenant cedes only its own share (OQ-229). No platform default for the flags (A-3). |
| 3 | Reinstatement terms | Per layer: the number of reinstatements (or unlimited), a rate per reinstatement as a percentage of the layer's premium (each reinstatement may differ), and a flag for pro rata as to time. Pro rata as to amount always applies. |
| 3 | Indexation (SHOULD) | Build the shape now: an index as tenant static data (code, date, value) entered by the tenant, and a franchise percentage per treaty. No external feed until a tenant names one. |
| 4 | Where do reinsurance debit and credit notes live? | In Reinsurance, as its own technical accounts, posted to Finance through versioned posting rules (REI-023). Billing stays for policyholders and intermediaries. |
| 4 | What is subject premium? | Gross net premium income: the tenant's own-share gross written premium on the classes the treaty covers, less returns and less the premium of reinsurance that inures to its benefit. From General and Reinsurance events. |
| 5 | Profit commission terms; portfolio valuation | On the treaty: rate, management expense percentage, and the number of years a deficit is carried forward (or indefinitely). Portfolio entries and withdrawals are valued at percentages of premium and of outstanding claims set on the treaty. Sliding scale: a provisional rate with loss ratio bands. |
| 6 | Reinsurance taxes: a new table or Finance's tax configuration? | Finance's tax configuration, extended with the applicability conditions, so every tax lives in one place. The reinsurer register gains residency and local registration (X3). |
| 7 | How are brokers recorded and linked? Where do outstanding claims come from? | Brokers are parties (X3), linked to each reinsurer they place per treaty participation. Outstanding claims from a Claims contract query now, moving to the reporting read model when OQ-236 slice 2 is built. |
| 8 | Cash call terms; reinsurers as parties | A threshold amount per loss on the tenant's share, in the treaty currency, with payment terms in days, on the treaty. Reinsurers as parties: yes (X3). |
| 9 | How is issue held for facultative placement? | General asks Reinsurance, through a contract query before issue, whether the risk exceeds treaty capacity. If it does, General holds the policy in its own "pending placement" status, and an event from Reinsurance, when the placement is complete or the override approved, releases it. |
| 10 | The reinsurer portal's party link | A portal user is linked to a reinsurer's or a broker's party (X3). A broker's user sees only the treaties of the reinsurers it is linked to. |

## Claims (OQ-232)

The first five rows concern work already merged. Item 13.1 is the correction built first: as built, a settlement after a reopen is checked against the full limit, so a claim can be paid more than its limit in total.

| Item | Question | Recommendation |
| --- | --- | --- |
| 1.5 | Approval amounts in another currency | X1: Finance publishes `IExchangeRates`. Until a rate exists, keep the current fail-closed rule. |
| 1.12 | Approval categories on the payment instruction and on Life claims | Yes for the Claims Framework's payment instruction, which every line uses. Not on Life claims until a Life tenant asks. |
| 4.5 | Must a reopen request give a reason? | Yes: a required reason of at most 500 characters, shown to the checker and kept in the audit trail. |
| 4.6 | Does a reopen by an upheld dispute or appeal need approval too? | No. Confirm as built: the case's decision is already the reason and the authority. |
| 13.1 | Is a reopened claim's remaining limit net of what was already paid? | Yes, and the settlement check should be net too. This is a correction: as built, a claim reopened and settled again can pay up to its full limit a second time. |
| 13.3 | Should Life's claim view show the premium position? | Yes. It shows the arrears a Life benefit may have deducted (OQ-137). |
| Slice 2 | Email to approvers and requesters | Staff recipient as X2. "Approvers" are every user with the authority, scope and function to decide the waiting level. Where a tenant sets a queue address for a role, that address is used instead. Three notification types (approval requested, level decided, approval decided) with default English and French templates. Users may turn the emails off; the inbox always shows the approval. |
| Slice 3 | The requester's window | 30 days by default, as tenant static data. Older approvals leave only the default filter and stay findable. |
| Slice 5 | Total loss | The status lives on General's risk object (the vehicle or item), so it can't be insured again on another policy, and each policy risk shows it. "Underwriting" is a task in the underwriting work queue. An override lifts one named action, never the status itself. |
| Slice 6 | Salvage | Bidders are parties with a `SALVAGE_BUYER` role, recorded by staff. Portal bidding comes later, with a buyer link kind. A compliant bid is at or above the lot's reserve price, from a buyer whose checks are complete, before closing. Taxes from Finance's tax configuration by jurisdiction. |
| Slice 7 | Subrogation | Indicators as Rules expressions on claim facts, as fraud indicators are. The liability share is recorded on the claim's third-party record, with its source (police report, agreement or court) and audit. |
| Slice 8 | The legal register | Legal representatives are parties with a role. Costs are recorded on the matter. A paid fee goes through a claim payment instruction, so it posts to the ledger through Payments, with no separate posting. |
| Slice 9 | Fraud counts across claims | Attributes: claimant, driver, repairer, assessor, police station, vehicle registration, vehicle make and model, bank account and phone number. The police station is a new field on a General claim's incident details, from a tenant list per country. Make and model come from the risk object. |
| Slice 10 | Turnaround and reminders | Every status in the claim's lifecycle is measured, against a target per stage that the tenant sets. Outstanding-document reminders every 7 days, at most 3, then a task to the handler. |
| Slice 11 | Does a proxy take the absent user's approval authority? | Tasks only, by default. A tenant may allow approval authority to pass for named approval types. Even then the maker may never decide their own request (SRS-002), and every use is audited. |

## Receipting, billing and finance (OQ-233)

Every money correction goes by reversal with a second person, as decisions A-2 and A-5 already require. Receipts should name the tenant's own bank account the money reached, because that is what reconciliation needs.

| Item | Question | Recommendation |
| --- | --- | --- |
| 1.3 | Must receipts be numbered without gaps? | Yes, as X5. |
| 1.7 | Collecting bank: the provider, or the tenant's own account? | Both. The payment records the tenant's collections account the money reached, beside the provider. For a gateway it is taken from the provider's configuration; for a bank transfer or recorded payment it is required. |
| 1.9 | Reversing a receipt while its payment stands (a wrong narration, say) | Yes: a reversal receipt and a new receipt for the same payment, by finance supervisors only, approved by a second person. |
| 1.10 | A notice of a reversal; allocations on the notice | Yes, a reversal notice: otherwise the payer holds a receipt that is no longer valid. Allocations don't go on the notice; they appear on the statement. |
| Slice 2 | Overpayment credit: per payer or per account? Where is the switch? Across currencies? | Per payer, across their billing accounts (note (e)), with each credit remembering the account it came from for refunds. The automatic-allocation switch is a Billing tenant setting. A credit never pays an amount due in another currency. |
| Slice 4 | Batch receipt import | Columns: payment date, amount, currency, payer reference (policy, invoice or account number), payer name, bank statement reference, method, collecting account and narration. "Bank reference" is the bank statement's reference. The whole import is approved by a second person, who sees any duplicate reference flagged. A new `RECORDED` method, with no gateway, brings bank money into Payments. |
| Slice 5 | Statements and age analysis | Columns: date, document number, type, description, debit, credit, running balance and currency. Age bands: current, 30, 60, 90, 120 and over 120 days. The back end drafts the rest for batch approval, as for reports. The intermediary reaches Billing from the policy events it already reads. |
| Slice 6 | Pro forma invoices | Offered on a quote, a renewal and an endorsement with additional premium. Signed with the documents' signing (OQ-235 slice 4), so there is one signing mechanism. |
| Slice 7 | Cash and carry | A flag on the product version, so any line can use it. An exception is a new `CASH_AND_CARRY_EXCEPTION` approval type, decided by someone with an underwriting manager's function other than the requester. |
| Slice 8 | Commission extensions | Surtax (A-6): a tenant table per jurisdiction mapping an intermediary's registration type (broker, agent, bancassurance and so on) to a rate. The registration type is a new attribute of the intermediary. Rates as X1. Profit share: incurred claims over earned premium, per channel and premium band, calculated yearly by default. |
| Slice 9 | Finance | The group chart is uploaded by the tenant as static data. Each local account maps to exactly one group account. Variance compares each subledger (debtors, outstanding claims, commission payable) with its control account, per period. Requisitions use the multi-level approvals already built (WFL-006). Each tax and levy carries its own refund rule: pro rata, full or none, default pro rata. |
| Slice 10 | Portal proof of payment | Categories: proof of payment, identity documents, claim documents and correspondence; file rules as X4. An uploaded proof of payment raises a receipting task for finance. |
| Slice 11 | Fiscalisation | Invoices and credit notes are fiscalised. Receipts only where the jurisdiction requires it. A tenant static data table per jurisdiction names which document types need fiscalisation and which connector sends them. *(check the Malawi and Mozambique rules)* |

## General provider portal and repair bidding (OQ-234)

The proposed design note is approved row by row as written. It uses the same portal and Keycloak client as Health providers, a separate `SERVICE_PROVIDER` link keyed on the party and its own role template, and every read is limited on the back end to the provider's own jobs. Of the two ways proposed to key the link, the first is approved: keyed on the party only, so two registers are not mixed in one link kind.

| Item | Question | Recommendation |
| --- | --- | --- |
| 1.1 | The design note | Approve every row as proposed, with the link keyed on `party_id`. |
| 1.2 | Investigators | As proposed: an `INVESTIGATOR` panel type, and an investigation appointment on the claim beside the assessment. |
| 1.3 | The repair job; may a repairer quote unasked? | As proposed. A repairer may quote only on a job it was appointed or invited to, never unasked. |
| 1.4 | How does an accepted invoice reach payment? | As proposed: it drafts a payment instruction to the provider's party, and that instruction's existing `CLAIM_PAYMENT` approval is the one approval. Accepting a quotation is a `REPAIR_AUTHORISATION` approval. An invoice above its accepted quotation is referred for approval with a reason, not refused. |
| 1.5 | Documents from the portal | As X4. |
| 1.6 | VAT on providers' invoices | The invoice carries its net amount, VAT and gross separately, and the payment pays the gross. Rates come from Finance's tax configuration (Malawi VAT is 17.5% from January 2026; Mozambique's IVA is 16%). |
| 2.1 | Which repairers are invited to bid? | Every active panel repairer for the claim's line whose panel location matches the vehicle's subdivision. If none matches, every active repairer on that line's panel. |
| 2.2 | The vehicle's location | A new field on the claim: a subdivision code and an optional address, captured at notification and correctable at assessment. |
| 2.3 | Closing time; no bids | Tenant static data per line, in business hours after the bid opens, default 48. With no bid, the job returns to staff, who extend it or appoint directly. |
| 2.4 | What makes a bid compliant? | As proposed: from an invited repairer active on the panel at closing, before closing, in the claim's currency, above 0 and at most the assessed amount. A tie goes to the earliest bid. |
| 2.5 | What is the reserve revised to? | The selected bid less the excess the assessment applied (GEN-008), since the reserve is what the insurer expects to pay. |
| 2.6 | Changing or withdrawing a bid; seeing others' bids | A bid may be changed or withdrawn until closing. Bids are sealed: no bidder sees another's. |
| 3 | Specialisations and service levels (SHOULD) | Specialisations: vehicle type, use (private or commercial) and location. Service levels: time to accept a job, time to quote, time to complete, and invoice against quotation. |

## Documents, reports and dashboards (OQ-230, OQ-235 to OQ-238)

Most of what is built here should be confirmed as built. Two rows need a change. A cancellation notice should tell the customer why, in words. A document's amounts and dates should follow its language, because NFR-022 requires Portuguese with formats that follow the language.

### Documents (OQ-235, OQ-237, OQ-238)

| Item | Question | Recommendation |
| --- | --- | --- |
| 235 slice 1, items 2 and 3 | Where the logo lives; rewriting the sample templates | Confirm as built (OQ-238 items 1 and 2). |
| 235 slice 2 | When the key facts statement, discharge voucher and payment voucher are produced | Key facts statement at quote, and again at issue if the terms changed, for every line. Discharge voucher when a settlement is approved. Payment voucher when a claim payment is released. |
| 235 slice 2 | Their merge fields | Drafted by the back end and approved in one batch, as reports' columns are. |
| 235 slice 2 | Must a signed discharge voucher come back before payment? | Yes for General claims, configurable per line. It is uploaded through the portal or scanned by staff. |
| 235 slice 2 | Are they digitally signed? | Not by default; the tenant chooses per document type. |
| 235 slice 3 | The clause library: General only or every line? | Every line, in Documents, as design note (i) allows, with General's unused table retired. |
| 235 slice 3 | Referral special conditions as library codes | Yes, library codes only. The library includes a manuscript clause whose wording the referral's decider writes, so nothing is lost. |
| 235 slice 3 | Can a clause change the premium? | A clause carries no premium of its own. Rating rules may read which clauses a policy has, so an endorsement's rating can change the premium. |
| 235 slice 3 | Which documents print clauses? | The schedule, the certificate and the policy wording. |
| 235 slice 4 | Signing | No document type signed by default; the pro forma always (BIL-010). The certificate is the tenant's own, as note (i) says. A visible signature block is on by default for signed types and can be turned off. First check whether PDFsharp 6.2.4 can sign with a key held outside the process; if not, choose another MIT library and record it before building. |
| 235 slice 5 | Does "cancellation" include a Life lapse and a Health termination? | Yes, with the same `CANCELLATION_NOTICE` type and a template per line. |
| 235 slice 5 | An assessor's or adjuster's appointment | Tell both the claimant (who will inspect, and when) and the assessor or adjuster. An adjuster's appointment is recorded on the claim in the same way as an assessor's. |
| 235 slice 5 | Further claim stages notified | Assessment reported, reopened, payment made and documents outstanding, for General and Life. |
| 235 slice 6 | Notices to staff | Staff recipient as X2. Events: a claim assigned or reassigned to the handler, a task past its due date, and a document received on their claim. Always in the inbox; by email too, which each user can turn off. |
| 237 items 1 to 3, 5 to 8 | The General cancellation notice | Confirm as built. |
| 237 item 4 | Is the reason merged? | Yes: add a customer wording column (per language) to the cancellation reasons, merged as `reason`, as the non-renewal notice does. |
| 238 items 1 to 5, 7 to 9 | PDF documents from layouts | Confirm as built. |
| 238 item 6 | Amounts and dates as sent, "Page n of m" in English | Change: format amounts, dates and page numbers by the document's language, as the console does (D-36). NFR-022 needs this for Portuguese. |

### Reports (OQ-230, OQ-236)

| Item | Question | Recommendation |
| --- | --- | --- |
| 230 items 1 to 9 and 11 | Report batch 1 readings | Confirm as built. |
| 230 item 10 | No Sales role template | Add `SALES_OFFICER` and `SALES_MANAGER` role templates holding the Sales functions and reports, in the next Sales change. |
| 236 slice 1 | Batch 2: now, or with step 11? | Now, as a step 4 batch. Columns drafted by the back end and approved in one batch. |
| 236 slice 2 | Batch 3's columns | Drafted and approved in one batch (note (f)). |
| 236 slice 2 | "Company", "underwriting year", "region", "location", "section" | Company is the tenant's legal entity; business units are organisation nodes. Underwriting year is the policy's inception year in direct reports and the treaty year in reinsurance reports, labelled as such. Region is the organisation node; location is the risk's address. Section is left out until package products (GEN-023) exist. |
| 236 slice 2 | Do read model rows carry branch and product for scope? | Yes, as proposed, so nobody sees rows outside their scope. |
| 236 slice 3 | Schedules | One run per recipient, under their own roles and scope. An email saying the report is ready, with a link to the run in the console and no attachment. A new function to manage schedules, with no second person, since it only reaches people who already have access. Weekly on Monday; monthly, quarterly and yearly on the first business day after the period. Runs kept 90 days. An empty run is still sent, saying it has no rows. |
| 236 slice 4 | Dashboards | KPI tile, bar, line and table. KPIs come only from report totals, so each figure has one definition. Cached for 15 minutes, with a refresh. One dashboard per role; a user with several roles sees one tab per role; no personal arrangement yet. Default KPIs drafted by the back end for batch approval. For operational risk, show the indicators the platform already has (parked and dead-lettered deliveries, payments with an unknown outcome, fraud cases, items past their service level). A risk and incident register waits for a tenant's specification. |
| 236 slice 5 | The data extract | Analytics' facts and dimensions, as CSV in UTF-8 with a manifest and checksums; a columnar format later, once its library is checked. Delivered to the tenant's own storage location or by secure file transfer. Daily and incremental, with a full extract weekly. Personal data pseudonymised by default; included only under the tenant's data processing agreement, switched on under maker-checker. Configured by the tenant's administrator, and every run audited. |
