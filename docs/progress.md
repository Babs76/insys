# Build progress

| Phase | Scope | Status |
|---|---|---|
| 0 Foundation | Solution, building blocks, migration runner, compose, tests, CI | Done, accepted |
| 0 review items 1–8 | CI on postgres:18, partitions, inboxes, module roles, permissions, global static data, maker-checker, error codes | Done, accepted |
| 1 Platform | Tenancy, Identity, Audit, Static Data and generator | Done, accepted |
| 1 review items 1–6 | Repository move, V0007 to V0009, access aggregates, cache guard, OpenAPI split, Tier 2 setting, outbox lag | Done, accepted |
| 2 Shared services | Party, Product Factory, Rating, Rules, Workflow, Documents | Done, accepted with conditions (CI green: 979e207) |
| 2 review items 1–6 | CI fix, maker-checker gaps (V0013), schema gaps (V0012, ADR-010), SLA calendars, rating step order, expression limits | Done (CI green: 51bc94d) |
| 3 Money | Billing, Payments, Finance, Claims Framework | Done (CI green: 7f86c0e) |
| 4 First domain | General (OQ-001) | Done, accepted with follow-ups (CI green: 8f2eda7) |
| 4 review items 1–5 | Approval subjects, payee details, inclusive periods, quote decline, arithmetic, cover start | Done, accepted |
| 5 Other domains | Payee bank accounts (ADR-013), product columns, Health defaults (ADR-012), Life and Health | Done, accepted with follow-ups |
| 5 review items 1–5 | Bank account verification in Workflow, skipped tests, underwriting authority, Health concurrency, OQ-061 | Done, accepted |
| 6 Enterprise | Distribution, Reinsurance, Compliance, Analytics, Integration; General auto-renewal and the exposure snapshot job | Done, accepted (CI green: 413564b) |
| 7 Hardening | Security suite, OpenAPI review, performance smoke tests, README and runbooks | Done, accepted (CI green: 3f1092c) |
| 8 Workstream A | Platform ADRs (016 to 020), functional coverage verified | Done, accepted (checkpoint A) |
| 8 Workstream B | Languages: tenant languages, labels, localised ProblemDetails, documents, preferred language; CI split into three jobs | Done, accepted |
| 8 CI and startup | Shared test hosts, template databases, router warm-up gate with 503 NOT_READY, development signing key allow-list | Done (CI green: b6a9978) |
| 8 Workstream C | Source file headers on 913 files, SourceHeaderTests and CI check, ADR-021 | Done, accepted |
| 8 Workstream D | DEW KMS envelope encryption, OBS document storage, Keycloak realm and compose service | Done, accepted |
| 8 Wave 0 batch 1 (front end) | GAP-002, 003, 005, 006, 007, 008, 019, 020, 021, 025, 030 and per-record history; contract changes in `docs/api/contract-changes.md` | Done, merged (`844b668`) |
| 8 Wave 0 batch 2 (front end) | GAP-031 (schema IDs), 034 (readiness; ADR-022 proposed), 022, 023, 024, 027, 029, 032, 033 and request 24 | Done, merged (`bcc8ebc`) |
| 8 Wave 0 batch 3 | ADR-022 revision 2; Cloud Eye alarms; party search log access (OQ-073); F009, F023, F055 built; F103, F005, F062 proposals (OQ-074 to OQ-076) | **Merged, `8351b83`** (23 Oct 2026) |
| 8 Wave 0 batch 4 | ADR-022 built (parking, order per record, escalation per tenant, attempt timeout) with GAP-038 payouts; F103 interim control; GAP-039 pools and 503; OQ-073 retention job; F009 skips recorded and alerted; GAP-035 documented, GAP-037 purposes; ADR-023 and ADR-024 proposed | **Merged, `5ae047e`** (23 Oct 2026) |
| 8 Wave 0 batch 5 | ADR-022 for Billing, Reinsurance, Documents and Analytics; GAP-036 payment lookups and `paymentId` at creation; GAP-037 known values; ADR-024 operator tenant refused; ADR-023 revision 2 built (endpoint keys, signed callbacks); parked-delivery alarms in Cloud Eye | **Merged, `e8f9dc5`** (24 Oct 2026) |
| 8 Wave 0 batch 6 | GAP-044 business dates in the tenant's time zone (ADR-025); GAP-043 free cover bands; held claim payment releases; Reinsurance endorsement parks; GAP-040 Life and Health lists, fraud cases by claim; GAP-042 job schedule; test-only daily job runner; OQ-079 raised | **Merged, `4b0e97c`** (24 Oct 2026) |
| 8 Wave 0 batch 7 | Free cover fails safe, with a band check; tenant time zone required at registration, listed on /health, and in /identity/me with the business date; OQ-079 decided and built (Life lump-sum initial reserve); addenda for onboarding readiness and Keycloak user creation, for sign-off | **Merged, `7614b84`** (24 Oct 2026) |
| 8 Wave 0b batch 1 | F103 access scopes enforced in General, Life, Health, Claims Framework, Billing and Workflow approvals; interim control lifted; OQ-080 (Health product scope) and OQ-081 (account and approval scope rules) raised | **Merged, `19a9bb2`** (24 Oct 2026) |
| 8 Wave 0b batch 2 | F005 channel permissions: channel from the token's client, transaction and product rows by role, approval requirement, channel recorded; Health plan-to-product addendum for sign-off (OQ-080) | **Merged, `376ac3d`** (24 Oct 2026) |
| 8 Wave 0b batch 3 | Claim payouts scoped by claim; commission payouts behind `commission_payout.read`; F062 zone limits (referral), endorsement approval note, alert, aggregate claims limits; onboarding readiness §5 (channels) and the external-user access addendum, for sign-off; OQ-082 closed; Health products signed off | **Merged, `cd2d78d`** (24 Oct 2026) |
| 8 Wave 0b batch 4 | Health plans linked to Product Factory products (OQ-080); Health payment runs and remittances scoped by their claims; F062 alert on at 80% with per-limit levels, alert and aggregate refusal tested end to end; three addenda signed off, external-user additions recorded | **Merged, `537f4cb`** (24 Oct 2026) |
| 8 Wave 0b batch 5 | External-user access (links, portal gate with channel and MFA, relationship scope, portal views, party-match review) for General, Life, Health and Party; Billing follows an assigned Health product; /health lists every plan product problem; old callback route removed; arrears open on the first run (request 46); Compliance idempotency and ETags (GAP-048); report run list and export (GAP-047); dashboard figures proposed (GAP-046) | **Merged** (`0f66f05`, 24 Oct 2026) |
| 8 Wave 0b batch 6 | External-user remainder (portal documents, invoices, statements; member Life and Health claims; party-match resolution; portal Keycloak clients); arrears past the last bucket park; dashboard figures (GAP-046); onboarding readiness (TEN-008); Keycloak user provisioning; tenant users limited to configuration while Onboarding; smoke-run attestation; ADR-017 amendment 1 | **Merged** (`f97ed95`, 25 Oct 2026) |
| 8 Wave 1 batch 1 | Requests 48–50 (GAP-050 Health productCode, GAP-052 x-permission declarations, GAP-051 aggregation alerts), completing Wave 0b; Communications addendum for sign-off | **Merged** (`8c007e7`, 25 Oct 2026) |
| 8 Wave 1 batch 2 | Communications (F021, F031, F078, F095–F102): notifications, channels as stubs, preferences and consent, triggers, delivery callbacks, portal; function catalogue proposal (ADR-026) for sign-off | **Merged** (`2562160`, 25 Oct 2026) |
| 8 Wave 1 batch 3 | Function catalogue (ADR-026): dynamic menus and function-based access; Communications follow-ups (proof of consent, claim communications list); Payments callback idempotency; CI split plan | **Merged** (`5583285`, 25 Oct 2026) |
| 8 Wave 1 batch 4 | CI integration split into two shards; OQ-098 conditions and OQ-099; business dates (Analytics by the tenant's business date, a fixed test clock, the 23:30 UTC boundary test) | **Merged** (`9cc94c3`, 25 Oct 2026) |
| 9 Wave 2 batch 1 | Release tasks (Analytics rebuild once per tenant), month pattern and figure code enum, Keycloak addresses per environment; approval endings D-1 to D-5; front-end requests BR-006 and BR-007; Wave 2 cases addendum signed off | **Merged** (`77d377a`, 25 Oct 2026; CI run 40205730406) |
| 9 Wave 2 batch 2 | D-5 extended (refused grants never log-only); OQ-112 (payment release limits retired); OQ-111 role templates in code and tested; BR-001, 002, 004, 005, 010 built; Wave 2 cases (Workflow cases, portal, notices, claim reopen and partial approval, redress paid and posted) | **Merged** (`ea84183`, 26 Oct 2026; CI run 40380406037) |
| 9 Wave 2 batch 3 | BR-013 (two first administrators), BR-018 (Provisioned means usable), the 20 privileged flags, `LEGAL_HOLD_RELEASE`, BR-019, front-end requests BR-011, 012, 014, 015, 020, 022; proposals BR-016, BR-021, record-scoped history | **Handed back for review on `wave2-3`** (27 Oct 2026) |
| 9 Wave 2 batch 4 | Legal holds (D-34); concurrency sweep over General, claims, billing, distribution, Life and Health (BR-031, 057, 064, 071); BR-073 defect; static data import approved as one change (BR-016); BR-084, 085, 088; BR-087 shipped alone | **Merged, `ef5a85c`** |
| 9 Wave 2 batch 5 | Phases 1 to 3 requests (BR-021, 023 to 030, 032 to 039); OQ-122 claim party roles; BR-091 and portal privacy shipped alone | **Merged, `99ac395`** |
| 9 Wave 2 batch 6 | BR-095, BR-092 (group A, `80d9a3f`); referral authority and routing; frequencies, loading and instalments; BR-093 loss codes; phase 4 money requests (BR-041, 043 to 056, 058, 059); BR-094 shipped alone | **Merged, `c2a5870`** (29 Oct 2026) |
| 9 Wave 2 batch 7 | The front end's Life and Health requests: BR-062, 063, 065 to 070, 072, 074 to 081, 086; month-end billing defect | **Merged, `67576bc`** (29 Oct 2026) |
| 10 Wave 3 batch 1 | Due diligence addendum signed off; F001 identity verification; staff duplicate check (OQ-127); BR-089, 090, 096, 097, 101; fixed test clocks with dated CI runs; ledger partitions for open periods; cession months in business time | **Merged, `7eeed73`** (29 Oct 2026) |
| 10 BR-103 | Life counts arrears as of Billing's detection date, not the processing date (found by the front end's Phase 8 run) | Branch `br-103` |
| 11 Wave 4 batch 4.3c | B-001 broker of record change: the INTERMEDIARY endorsement with the appointment letter and a second person's approval, the move at its effective date, and the pro-rata commission split (V0101) | Branch `wave4-3c` |
| 11 Wave 4 batch 4.3b | Retention cases and offers (a declined renewal, a lapse risk, a cancellation asked for; offers within authority and uses; a discount on the renewal), the owner's Workflow task, and the renewal figures in Analytics (F026, F027; V0100) | Branch `wave4-3b` |
| 11 Wave 4 batch 4.3a | Renewal acceptance (AUTOMATIC, ON_ACCEPTANCE, ON_PAYMENT; worse terms need acceptance; a lapse at the end) by staff, member and broker; insurer non-renewal with its reason, approval, notice and a late notice's pro-rata extension (F022, F025, OQ-130, OQ-132; V0099) | Branch `wave4-3a` |
| 11 GAP-113 (due diligence review) | What ends a periodic review (OQ-138): a review mode per risk class (PERSON by default, or AUTOMATIC), the review completed by a person through Party with a fresh screening, the Workflow task closed only by Party, an identifier's optional expiry date that blocks a review while expired, the reviewer a contributor, readiness (V0098) | Branch `gap113-dd-review` |
| 11 Wave 4 batch 4.2 | Claim decision rights on every decline with the appeal route (OQ-101, OQ-102); renewal review (eligibility, risk and claims, re-rating with the claims factor, referral), offered terms with addition 2's notice, renewal on them; Health scheme renewal notice (V0096) | Branch `wave4-2` |
| 11 Wave 4 batch 4.1 | Grace for General instalments with notices and cancellation for non-payment, Health contribution grace with held claims, suspension and a termination task, short-period refunds (F006, F007; V0095) | Branch `wave4-1` |
| 10 Wave 3 batch 4 | Group A: the clinical read audited with its purpose (HLT-008), refused sensitive reads audited as denied, and a guard that no query records an audit; BR-105 part 1: code lists name their value column, checked against the database; reviewed allowance list for undeclared code fields; Health service types for eligibility (V0094) | Branch `wave3-4` |
| 10 Wave 3 batch 3 | The API descriptions: the committed documents, signed-in only outside development and test; B-005 on the backlog | Branch `wave3-3` |
| 10 Wave 3 batch 2 | Due diligence: KYC requirement sets (F002), screening, hit review, enhanced due diligence and FIC reports (F003), risk classes and reviews (F077), the gates with held payouts (OQ-123), readiness | Branch `wave3-2` |
| 10 Waves 3 to 6 | Later batches are recorded in `docs/reports/`. Wave 6 was finished by 1 November 2026, with five functions deferred (F063, F079, F089–F091); the current position is in `docs/traceability/functional-coverage.md` | Done (UTC+14 sweep at `91cb494`: 605 of 607, both failures passed on rerun) |
| INSYS Preview | One Hetzner CPX42 in fsn1 with k3s and the chart (`docs/plans/insys-preview.md`), at 2.31.133.22. The API reads Keycloak in the cluster (7cb08d0); staging certificates on both hosts after Traefik got the TLS-ALPN-01 challenge (a119091, `upgrade` 41855917495); the console with the banner (d0460bf) | `rotate-passwords` failed before the seed (41929744851); fixed in e0ee1b4; `rotate-passwords` 41937659695 waits for Ade. Then the accounts, the console's upgrade, production certificates, the restore rehearsal and the walk-through. See the handover |
| Nigeria blockers | Appeal routes as static data, with the preferred lines (V0126). Reactivating a tenant that names the simulator is refused where it is refused | Appeal routes done; retention defaults, time zone default and age of majority not started |
| Wave 7 batch 7.1 | AI Assist's foundations: the Assist module, settings with jurisdiction and legal basis, feature and functions, the model port with the test stub only, minimiser, number verifier, runs, metering and caps, Phase 1's gate | Merged 2 November 2026 |
| Wave 7 batch 7.2 | AI-2: refusal and premium explanations from structured fields only (D-15), amounts with their currency, no transaction across the model call (AIA-072), cache, feedback, the plain facts as fallback; the error catalogue's wording for 69 of 260 codes | Merged 15 November 2026 (`c4bad66`) |
| Wave 7 batch 7.3 | Calculations follow the reader's product scope (AIA-003, `06ecae1`; branch scope not applied until OQ-168, `d79b978`). The Claude adapter behind the SDK guard; prompt templates and prices as configuration (AIA-074, D-5); runs record the model that answered, where inference ran as the route reports it, and their cost; the AI-2 evaluation set (105 cases from the sample tenant) and its runner, with the `assist-eval` workflow | Merged (`e333d72`, region fix `4596850`); the evaluation run against Claude waits for `ASSIST_CLAUDE_API_KEY` in `assist-eval` |
| Wave 7 batch 7.6 | AI-3's starter packs in Assist's own versioned tables (D-18), the overlay lifecycle with review evidence and a hash-bound approval (§5.3), the fallback's tenant approval (D-19), explicit and interim marks (D-20), two new privileged functions | Merged (`a90b443`), with the questionnaire and the deterministic pack-only assembly (AIA-090) |
| Scope batch 1 | F103 sweep fixes, batch 1: a scope source for every approval type or a declared reason it has none (fail closed, OQ-176); product versions by product (OQ-173, V0135); decisions by `approval.approve`'s scope; scoped writes in Payments, reconciliation exceptions (OQ-170), General assessments and recoveries, claim registration, Health staff claims and premium calculations | Branch `scope-batch-1` |
| Wave 7 batch 7.7 | The SETUP change set (AIA-086, D-11): the completeness check (AIA-085), one import batch per table through BR-016, one Tier 1 approval bound to a hash of every batch, applied in dependency order and resumable, drafts discarded if not approved; the activation guard and readiness check (option C, D-12) | Merged (`83b8770`), with the starter packs' format correction (`starter-pack-format`) |
| Setup layers (OQ-181, OQ-182) | The wizard's packs merge field by field (a null is "no change"), layered base, lines, country, then the tenant's own approved overlay filling only empty values; NG and ZA corrected for it; the case templates' wording proposed for compliance; APPROVER without grants | Merged (`5183c86`) |
| Abandoning a SETUP set (OQ-180) | An approved set that can't finish applying is abandoned under a new privileged function, asked and approved by different people, onboarding only; what is in force stays and is listed; go-live waits for a new set | Merged (`a463386`, with templates v3) |
| Premium coverage (Ade, 17 November) | Sample rating configuration on `OFT-HOME` (a percentage loading, a discount and a loading schedule, monthly bounds; no tax), and the evaluation set rates it with each schedule: 66 premiums, every line type but `FACTOR` and `TAX` | Merged (`073391f`); the final rerun, 44062786569, waits for Ade |
| Wave 7 batch 7.4 | D-16 decided (§5.5). The malware scan (AIA-010): the scanner port and ClamAV adapter, failing closed; uploads quarantined until clean (V0138, 409 `DOCUMENT_QUARANTINED`); the scan job; ClamAV in the chart, the smoke test and compose. AI-1: intake and extraction, the identifier check, the audited confirmation, runs (V0139), the job acting for the user (AIA-017), INSYS's checks on the output, the Draft through Product Factory's commands (OQ-184 (a)) | Approved by Ade with conditions (17 November): the uploader confirms, only Found values reach the Draft, the development scanner, the contract list, ClamAV recorded, the scan runbook, OQ-184 decided. Merging on green CI and smoke |
| Scope batch 2 | The read sweep's Health accumulators: `GET /health/memberships/{id}/accumulators` reads within the membership's scope (F103) | Merged (`8436e5d`) |
| Scope batch 3 | The read sweep's policy export: each module's export rows filtered by the reader's scope in its query (F103) | Merged (`8436e5d`) |
| Scope batch 4 | Workflow processes, tasks and case notes, and documents attached to a record, follow the record's scope, stored when they start (V0140, backfilled) and filtered in the query (OQ-169) | Merged (`6952baa`) |
| Contract batch | The generated error list with wording, catalogue meanings as refusal titles, the portal document's scan status, the stand-in model for live runs (BR-147) | Merged (`1b56337`) |
| Scope batch 5 | The read sweep's paging rows (renewals, Health payment runs, legal holds filled to a full page), the portal's Health claim list scoped as its single read, and refunds on an account with no schedules for unrestricted readers only (F103, OQ-081) | Merged (`906aad7`) |
| AI-1 follow-up | Ade's decisions on 7.5: the §9.2 amendments recorded; OQ-190 (b) built (Product Factory's submission refuses an AI-1 draft until its review is complete, `PRODUCT_AI_REVIEW_INCOMPLETE`); the provenance report's function under `PRODUCTS` in the product manager's, compliance officer's and auditor's templates; OQ-191 (a) steps for Ade in `docs/runbooks/ai1-evaluation-data.md` | Merged (`1d94858`) |
| Wave 7 batch 7.5 | AI-1's review (AIA-019: accept, edit with the person's value and why, reject; version fields written to the Draft as the user), the provenance report for the approver (AIA-020, OQ-190), simulation cases as Rating test case lines (AIA-018), the evaluation set's format and scoring with every §4.3 measure WAITING for D-7 (Life funeral, OQ-191). V0146 | Branch `wave7-5` |
| Usability batch | The front end's four requests: role labels, a party filter on General claims, the coverage code list, and a capped, cached count of decidable approvals; V0143 indexes claims by party | Branch `usability-batch` |
| Seed batch | The sample tenant parks and fails on nothing: every platform notice by email, a stub email provider, General certificates and their document categories, `MONTHLY` back-dated; a consumer for an unentitled feature parks as `FEATURE_NOT_ENTITLED`; missing configuration on delivery parks instead of failing (document categories and merge fields, Life grace, commission plans, return mappings, Health plan options), with the runbook for replaying older dead letters | Branch `seed-batch` |
| Availability batch | LQNEWA: a refusal to run a JOB function is read from the database, never the cache, and a global publication retries the parked deliveries of every tenant | Branch `availability-batch` (on the seed batch) |
| Release batch | A platform-wide row releases only the parks it can resolve (an entitlement: its tenant's parks of the functions needing its feature), marked 500 at a time | Branch `release-batch` (on the availability batch) |
| Directory batch | Row-level security on `tenant.tenant` (V0142): a tenant's session sees only its own row, the platform operator's session every row, marked explicitly | Branch `directory-rls` (on the release batch) |
| Seed dates | The seed's dates are the tenant's business date, not the machine's UTC date: the three seed jobs at `955665b` failed across midnight UTC | Branch `seed-business-date` |
| Status guard | V0144: an approved static data row's status moves only forward (OQ-185 (b)) | Branch `status-guard` |
| Wave 7 batch 7.8 | AI-3 tailoring and document mapping (OQ-186 to OQ-188): documents on a setup, AI passes by a job acting for the user, deterministic checks, the unmapped list; evaluation set WAITING for the tenant sample documents; a new pass keeps decided values; CI fails a migration numbered at or below main's | Merged (`2c72e47`) |
| Review-gap batch | Ade's decisions on the AI-1 follow-up: the submission hold for every AI-1 draft, its review under `ASSIST_PRODUCT_DRAFT_REVIEW` with no feature; a role holding the draft run must hold the review (`ASSIST_RUN_NEEDS_REVIEW`, Identity's one rule); the compliance officer's `PRODUCTS` view-only, tested; OQ-191 as two private repositories; the Preview plan's memory sizing, reboot first and a reading during the seed (prepared only) | Branch `review-gap` |
| CI: dated end-to-end shards | OQ-129: each clock in four shards by test method, balanced from measured times; 7 to 14 minutes a shard (run 44602526513); limit 30 minutes | Branch `e2e-shards` |
| Batch 6 (Workstream F) | Options (a) and (c) (Ade, 20 November 2026): the deployment smoke test seeds the tenant and its two administrators through Keycloak (`--only administrators`), then the first administrator signs in through the realm and reads; the whole seed in its own manual workflow (`full-seed.yml`), measured at 7,199 s (run 44699166104), and the Preview plan's downtime and seed-time memory reading updated from it; OQ-164's beta check of the sample Life premiums (all monthly instalments; the arrears now one missed instalment); OQ-163 kept at (a); the Workstream F plan's stale "Next" corrected (cases of every family and every notice's template were already done) | Branch `seed-smoke` |
| Batch 1 | Row 31 (an invited user disabled revokes the invitation), OQ-165 (portal channels in readiness), OQ-183 (abandoned SETUP batches end Rejected); rows 32 to 34 wait on Ade (OQ-193 to OQ-195) | Merged (`07d4cc4`) |
| BR-100 | OQ-196 decided (Ade, 20 November): each case screen its own reads, a list and a case under its own function, no ADR-026 change; 14 operations. Then option (B), by the case's line: a `CLAIM` link records its claim's line (V0148, `IClaimLineSource` in General, Life and Health), the `CASE_TIMELINES` job fills in existing links, an unknown line is Health (fail closed); the claim screens read General and Life claims, `HEALTH_CLAIM_APPEALS` Health ones. Follow-up (Ade, 20 November): each job run carries on after the last case id, so every blank link is reached across runs, and logs the count still blank | Merged (`6cf2a00`); follow-up on branch `claim-line-cursor` |
| OQ-196 receipt | `POST /workflow/cases`: a caller who can't read the case they just opened (Health-linked without `medical_claim.read`, or out of scope) gets 201 with `CaseOpenedReceipt` (id, caseNumber, status, `readable: false`; no ETag) instead of 404; readers keep the `CaseView` and ETag; a same-key retry replays the receipt. Approved by Ade, 21 November 2026 | Branch `oq196-receipt` |
| Security-management fixes (points 2 to 4) | The seed gives LEGAL_HOLD_RELEASE authority only to COMPLIANCE_OFFICER (Ade, 25 October 2026), never the tenant administrator; four sample legal hold reasons (LITIGATION, REG_INQUIRY, INVESTIGATION, DISPUTE: a code is at most 15 characters, so REGULATORY_INQUIRY can't be one); the data protection officer's template gains PARTY_SEARCH_PARTIES (Ade, 20 November 2026). Segregation of duties (point 1) waits on Ade's decision | Branch `security-fixes` |
| Segregation of duties (SRS-002, OQ-197) | The OFTZA seed's three BLOCK rules; a role grant refused at submission when the role would hold both functions of a rule in force (422 ROLE_SEGREGATION_OF_DUTIES); tests | Built on `sod-seed`, approved by Ade (20 November 2026), merged; template copy after beta (OQ-198) |
| Segregation of duties: the baseline and the action-time check (SRS-002, OQ-197) | The three rules a platform baseline in every tenant (`SegregationOfDutiesBaseline`), protected from a tenant's retirement or weakening (422 SEGREGATION_BASELINE_PROTECTED); a user holding both sides refused the release or verify side at the function check, audited (403 SEGREGATION_OF_DUTIES_BLOCKED); the grant check across users; the access-review listing `GET /identity/access-reviews/segregation-conflicts` and review items flagged; tests | Built on `sod-baseline`; the listing's operation added to `IDENTITY_ACCESS_REVIEWS` waits for Ade's approval before merge |
| First administrators: a grant not applied ends NotApplied (OQ-099 follow-up, Ade, 21 November 2026) | After `0bd03b5` (no first-administrator role with both sides of a baseline rule): a granted tenant administrator request whose grant can't be applied ends `NotApplied` with `notAppliedReason`, the checker and the time, instead of `PendingApproval` for ever; Identity consumes `integration.DeliveryParked`; the parked item names the request and the approval; V0149 (the status, the reason column and its check; `prerequisite_item` to 120); a `NotApplied` request doesn't block a new one; tests | Branch `first-admin-not-applied`, approved to merge on green |
| Due diligence split signed off (Ade, 21 November 2026) | The evidence and deciding split of the role templates (Wave 3 batch 2, item 11) recorded as signed off in `role-templates.md` (its generator, `RoleTemplateAddendum`, keeps the paragraph); the `RoleTemplates.cs` comment cites it. Tests only, no behaviour change: six `DueDiligenceTests` prove the reading of `due-diligence.md` §4.3 with a user holding the General underwriter template: a clean party at STANDARD or SIMPLIFIED clears on the evidence alone; a hit, an ENHANCED party, a BLOCKED party and an EXPIRED party under PERSON review never clear without the compliance function. OQ-199 (the recorder of a check can't decide its hit) raised, after beta | Branch `dd-split-signoff` |
| Keycloak login theme (BR-168, approved by Ade, 22 November 2026) | The console's theme `insys`, synced from `98c53f2` (exactly the four approved files and hashes, `insys.sha256`), named by the realm file and the Preview's values; the Preview action checks Keycloak 26.7.5 and restarts Keycloak on any revert. Built so: `tools/sync-keycloak-theme.sh` copies `keycloak-theme/insys` at one console commit into the chart's `files/keycloak-theme/`; the chart renders its ConfigMap (binaryData), the read-only mount at `/opt/keycloak/themes/insys` and a checksum annotation only when the files exist, and `keycloak.loginTheme` for a new realm; `deploy/keycloak/realm-login-theme.sh` sets it on an existing realm (called by `chart()`); the Preview's new `keycloak-theme` and `keycloak-theme-revert` actions change Keycloak only, with a browser check of sign-in, two-factor setup and a one-time code as a temporary Keycloak-only user. Chart tests in CI; smoke proves the mount, the chart's adoption and its removal. No API change. Nothing run on the Preview | Branch `keycloak-theme` |
| Dead-end sweep (Ade, 24 November 2026) | Read-only: 110 stateful aggregates, 467 states, 542 transitions, 38 approval types, 23 background states; gaps by pattern, for Ade to decide on (`docs/reports/2026-11-24-dead-end-sweep.md`) | Report only; no code changed |
| Money group (Ade, 24 November 2026) | DE-007 (dead-letter discard releases what it held; money discards need a second person), DE-008 (failed payouts: PAYMENT_FAILED exception; refund, redress, statement and remittance retries with a typed reference and PAYOUT_RETRY), DE-009 (recovery invoices credited), DE-010 (CREDIT_NOTE approval, OQ-058), DE-011 (nil and negative statements, clawback invoice, OQ-062), DE-031 (exceptions cursor); V0150 to V0154 | Branch `money-group` |
| Upgrade check (Ade, 26 November 2026) | On each existing tenant, every approval type with no role holding both the authority and the function to decide it; the upgrade stops if the list isn't empty. `tools/Insys.Seed --upgrade-check true` reads ListTenants and each tenant's readiness (`APPROVAL_AUTHORITY`, unchanged), exit 0, 1 (listed) or 3 (unread); ACTIVE, SUSPENDED and ONBOARDING past `SHARED_OPERATIONAL_SETUP`, not TERMINATED or the operator tenant (OQ-205). The Preview's `upgrade` runs it after `chart` (the new version is serving by then, so "stops" means the run fails), and a confirm-guarded `upgrade-check` action runs it alone. The rebuild plan's section 8: OFTZA's five rows for the types new since `ca1bf2b`, and who can approve them (Ade decides, 8.3). Tests: `UpgradeCheckTests`, `UpgradeCheckReportTests`, `deploy/helm/tests/preview-upgrade-check.sh` in CI. No API, error code or function change | Branch `upgrade-check` |
| Reports framework (Ade, 28 November 2026) | One contract for every report (`GET /reports`, runs with `Idempotency-Key`, paged results with totals per currency, past runs, audited CSV export); modules declare `IReport`, the tenant catalogue grants each to roles; row cap refusal `REPORT_TOO_LARGE`; F103 scope on every run; PERSONAL columns masked (OQ-206); reports 7, 18, 20 and 26 wired from existing data. Role template grants of `REPORTS`, `REPORTS_RUN`, `REPORTS_EXPORT` decided by Ade on 29 November (OQ-206 (a)) and built in `reports-role-templates` (`be8169e`) | Merged (`13e8ca8`; CI 46246184199 and smoke 46246186560 on `7a673ed`, the same tree) |
| Beta reports (Ade, 28 November 2026) | Through the framework: 1 Life policy register (`LIFE_POLICIES`), 5 General policy register (`GENERAL_POLICIES`), 21 arrears ageing (`ARREARS_AGEING`), 28 commission by broker (`BROKER_COMMISSION`, one row per entitlement: earned, due date, status, claw-backs, statement, recovery owed), 10 claims register over every line (`CLAIMS_REGISTER`, the policy reference for the beta, OQ-206 (d)). The export documents its CSV body; the AI-2 set gains R-REPORT_PARAMETER_INVALID and R-REPORT_TOO_LARGE. OFTZA's catalogue grants all nine reports (`reports-role-templates`) | Merged (`13e8ca8`, PRs #10 to #15) |
| Report batches (Ade's night plan, 30 November 2026) | Through the framework, each in OFTZA's catalogue: Life 2, 3, 4, 12; General 6, 8, 13 and 11's General part; claims framework 17 (fraud cases, compliance and audit only); Health 9, 14, 15, 16, 30 (counts and amounts only); Billing and Payments 22, 23, 24, 25; Finance 27; Reinsurance 19, 29; Analytics 31 (loss ratio, General and Life only). 11 combined isn't built: the claims register holds no status (OQ-209). Names a module can't read: OQ-208 | Life merged (`6a6ddfd`); the rest stacked on PRs #18 to #22 |
| Post-beta proposals (Ade, 1 December 2026) | Report 11 over every line: proposal in OQ-209, waiting for Ade's four answers. The role template drift feature: `docs/specs/addenda/role-template-drift.md` (OQ-207). Making the repository private: `docs/plans/private-repository.md`. French: `docs/reports/2026-12-01-french-inventory.md`. Proposals only; nothing built. Ade, 1 December 2026: report 11 after the beta; the drift feature and the private repository (now with option 4, a self-hosted CI runner) after 11 December | PR #25 |
| French before the beta (Ade, 2 December 2026) | One `fr` for every country; English the default and unchanged; French only where a tenant enables it. Step 1, the sign-in page: the realm offers en and fr (en by default), and the `console-locale` scope puts the chosen language in the four console clients' ID tokens only (OQ-014: the token rule is the access token's); `realm-locale.sh` and the `keycloak-locale` action for the Preview, for Ade's approval. Then step 2 (the preference restricted to the tenant's languages, Keycloak's `locale` kept in step), 3a to 3c (labels: the menu and the demo journeys first), the glossary (`docs/i18n/fr/glossary.json`) and step 5 (OFTZA) | Step 1 in review |
| French 3a: the menu's labels (Ade, 2 December 2026) | `docs/i18n/fr/function-catalogue.json`: 154 AI-drafted French labels (`draft-ai`), every domain and sub-domain and the functions of Home, Inbox (Workflow), Reports and General's quote, policy and claim, merged into the generated function catalogue beside the unchanged English; a stale translation fails generation. `FrenchMenuTests` | In review |
| French 3c: every menu label and error title (Ade, 2 December 2026) | `docs/i18n/fr/function-catalogue.json` now covers all 839 catalogue labels (14 domains, 81 sub-domains, 744 functions); `docs/i18n/fr/error-messages.json` 295 error titles (103 worded, 192 their kind's generic title), generated into `R__error_message_translations.sql`. All `draft-ai`. Disputes & Appeals is now "Litiges et appels", keeping "recours" for recoveries | In review |
| French step 2: the preferred language (Ade, 2 December 2026) | `PUT /identity/me/preferred-language` accepts only the tenant's own languages (not just the register), and a change raises `iam.UserPreferredLanguageChanged`; Identity sets the Keycloak user's `locale` to it, or removes it when cleared, keeping `tenant_id` and the other attributes. `KeycloakProvisioningTests`, `LocalisationTests`, `MeTests` | In review |
| The demo accounts see Reports (Ade, 30 November 2026) | `reports-access` gives `DEMO_MAKER` and `DEMO_CHECKER` the report functions (the administrators' import) and widens each catalogue row in force to them by a new version (the compliance officers), every report, the fraud cases too (OQ-211, decided 1 December 2026); it prints who holds each demo role and their Reports menu. The seed's catalogue lists them. Test: the reports-access integration test | Branch `reports-demo` |
| OFTZA's roles against the templates (Ade, 29 November 2026) | `roles-diff` (read only), `roles-sync` (the approved 191 missing functions, one import by the two administrators) and `roles-prune` (DE-058: the eight data-subject request functions ended on the seven roles holding them beyond their templates, each its own change by the two administrators). OQ-207: template changes don't reach an existing tenant's roles | `roles-diff` and `roles-sync` merged and run; `roles-prune` on its branch |
| Beta requests 1 (Ade, 4 December 2026) | The front end's open requests, beta-relevant first: BR-139 (policyholder name and party number on General policies; no name filter, as a name search is Party's logged search), BR-130 (currency on the preauthorisation list), BR-164 and BR-165 (Life premium frequency on proposals and portal policies), BR-163 (a Health membership's arrears). Tests: `GeneralListsTests` (BR139), `HealthPreauthorisationListTests`, `LifeProposalListTests`, `PortalListTests` (BR-165), `HealthMembershipArrearsTests`. No migration. |
| BR-138 (Ade, 4 December 2026) | Names for approval types: `GET /workflow/approval-types`, each type's label in the request's language (English in code, French draft-ai from `i18n/fr/approval-types.json` beside it, embedded). Tests: `ApprovalTypeNamesTests` (every declared type named, no stale translation, French for a French tenant, English otherwise, refused without `approval.read`). | Done; merge on green |
| BR-156 (Ade, 4 December 2026) | Whether the signed-in user can approve each approval, and the code approving would refuse with: `myDecision` on the approvals list and read, from `ApprovalDecision.ApproveRefusal` (which `CanApprove` and so `decidable=true` now use). Test: `WorkflowTests.AnApproval_SaysWhetherTheSignedInUserCanApproveIt_AndWhyNot_AsApprovingWould_BR156` (each code matches what approving answers). | Done; merge on green after BR-138 |
| BR-137 labels (Ade, 4 December 2026) | Every portal screen labelled for the public in English and French (`FunctionCatalogueSeed.PortalScreens`, `fr/function-catalogue.json`, `R__function_catalogue.sql` regenerated). Test: `FunctionCatalogueTests.PortalScreens_AreAllLabelledForThePublic_BR137`. The attention read is planned for batch 3. | Done; merge on green |
| DE-053 General (Ade, 4 December 2026) | A `status` filter on General's quote, policy and claim lists, so the front end can give each state a tab (`GeneralListsTests.QuotesPoliciesAndClaims_FilterByStatus_WithinScope_AndAnUnknownStatusIsABadRequest_DE053`). DE-053's other lists follow. |
| BR-162 (Ade, 4 December 2026) | Each history entry named in words: `eventLabel` and `operationLabel` on `AuditEventView`, in the request's language, and `eventType`'s known values (`AuditEntryNamesTests`, `RecordHistoryTests`). French names for operations are still to draft. |
| DE-035 and DE-029 (Ade, 4 December 2026) | Work lists: endorsements across policies by status (`GeneralListEndorsements`), and claim payment instructions across claims by status and hold (`ClaimsSearchInstructions`), in the caller's scope (`GeneralListsTests`). |
| DE-053 rest (Ade, 4 December 2026) | `status` on processes, users, access reviews, data-subject requests, GL exports, tax returns and fraud cases (`StatusFilterTests`). |
| BR-134 (Ade, 4 December 2026) | A client reports a failed screen with codes only (`POST /identity/me/client-errors`), logged with its tenant and user and rate limited per user (`ClientErrorTests`). |
| BR-133 (Ade, 4 December 2026) | One rule for every CSV export (`CsvCell`): a cell that would run as a formula in a spreadsheet is written as text, an amount stays a number. Applied to the party and policy exports, GL exports, tax returns and bordereaux, and shared by the compliance CSVs (`CsvCellTests`, `ReadScopeTests`). |
| BR-135 and BR-148 (Ade, 4 December 2026) | A tenant's `sample` mark on its summary and detail (`TenancyTests`); the premium Explain under the premium calculations screen (`FunctionCatalogueTests`). The refusal Explain is OQ-212, for Ade. |
| BR-172 (Ade, 4 December 2026) | A legal form is offered only from the organisation rows (`x-code-list-filter`, `OpenApiContractTests`); the console filters role types, identifier types and subdivisions by the record (frontend-requests row 211). Relationship kinds: OQ-213. |
| DE-023 and DE-024 (Ade, 4 December 2026) | An approval names its outcome the record would not take, a grant or an ending, while the delivery waits (`parkedOutcome`, from Integration's `IParkedApprovalOutcomes`; `ApprovalEndingsMoneyTests`). Discard: OQ-214. |
| DE-057 awaiting a run (Ade, 4 December 2026) | The payment run screen reads the claims approved for payment that wait for a run: a count and amount per currency, and whether the caller covers them all (`HealthAwaitingRunTests`). |
| DE-054 General recoveries (Ade, 4 December 2026) | Recoveries across claims, by status or claim, within the caller's scope (`GeneralListsTests`). |
| DE-065 renewed by (Ade, 4 December 2026) | The policy that renewed another, by `renewalOfId` on the policies list (`GeneralListsTests`). |
| DE-018, DE-048 ended versions (Ade, 4 December 2026) | A static data table's retired versions, and a configuration table's withdrawn ones, listed on request by the pending list (`StaticDataTests`). |
| DE-054 bank statement lines (Ade, 4 December 2026) | Imported bank statement lines, matched or not, by match status, account and statement date (`MoneyFlowTests`). |
| DE-054 evidence requests (Ade, 4 December 2026) | Evidence requests across claims, outstanding or received, by type, domain and claim, within the caller's scope (`GeneralListsTests`). |
| DE-054 group members (Ade, 4 December 2026) | Group members across schemes, by evidence status and whether current, within the caller's scope (`LifeGroupMemberListTests`). |
| DE-057 awaiting reinstatement, lapsed chronic (Ade, 4 December 2026) | A membership suspended for arrears since paid is marked and listed for staff to decide on reinstatement (`HealthMembershipArrearsTests`); approved chronic registrations past their validTo are listed (`HealthChronicListTests`). |
| DE-033, DE-034 document work lists (5 December 2026) | Documents past retention with no legal hold, and uploads that failed their scan five times, listed by reason within the caller's scope (`DocumentWorkListTests`); a disposal job and a rescan wait on OQ-215. |
| DE-041 provider's chronic requests (5 December 2026) | A provider lists and reads the chronic registrations it requested, never another's, with no clinical detail (`HealthProviderChronicTests`). |
| DE-062 payments held for due diligence (5 December 2026) | `PaymentsList` filters by `heldReason`; the held refund is listed until its payee is cleared, and an unknown reason gives 422 (`DueDiligenceTests`). |
| DE-060 merged parties (5 December 2026) | The party search finds a merged party only with status Merged, with its survivor (`SharedServicesTests`). |
| DE-061 FIC reports due (5 December 2026) | A true sanctions match is on the `reportsDue` list until its FIC report is recorded (`DueDiligenceTests`). |
| DE-040 product draft runs (5 December 2026) | A user lists their own AI-1 runs, newest first, by status and product, and never a colleague's (`AssistProductDraftTests`). Notification on finish: OQ-216. |
| DE-052 notice source types (5 December 2026) | Every source type a module queues a notice with is declared on the notifications list (`NotificationSourceTypeRuleTests`). Failed-notice follow-up: OQ-217. |
| DE-051 replayable dead letters (5 December 2026) | A failed webhook delivery reads `replayable: false` and its replay is refused; a ledger dead letter reads true until replayed (`DeadLetterReplayTests`). |
| DE-068 exception filters (5 December 2026) | A failed payout's exception is listed by its payment (`FailedPayoutTests`); a period's posting exceptions by accounting date, and an exception with no stored event reads without error (`FinancePostingExceptionListTests`). |
| DE-066 cession read, recovery domain (5 December 2026) | A cession reads by its id, superseded or not, and 404/403 as usual (`ReinsuranceCessionReadTests`); a commission recovery names its policy's domain (`EnterpriseProcessTests`, B-009). |
| DE-067 Health links (5 December 2026) | A recovery is found by its number, a statement line names its claim's id (null when not on our records) and a remittance's offset names its recovery and both claims by id (`HealthProcessTests`, HLT-002, HLT-009, F028 to F030). A complex case's source kind is OQ-220. DE-069's migration batch list is OQ-219, not built. |
| DE-022 redress links (5 December 2026) | No change needed: a redress's approval is listed by its reference, and the redress names its payment (`MoneyRetryHealthAndRedressTests`, DE-022). |
| DE-017 import batch route (5 December 2026) | An import batch keeps whether it was global (V0163) and names its table's route, so its lines open from the list; an older batch of a table with both kinds of row has none (`StaticDataTests`, DE-017). |
| DE-013 provider preauthorisations (5 December 2026) | A provider lists its own preauthorisations, each as its read gives it; another provider lists none of them, and a member's portal is refused (`HealthProcessTests`, external user access). |
| DE-070 rule set read (5 December 2026) | Not built: a rule set is the rules in force at evaluation, not a record; OQ-221 asks Ade what its page shows. |
| Microsoft.Bcl.Cryptography 10.0.16 (21 December 2026) | Advisory GHSA-jhxf-6qff-p2jg (high) now covers every 10.0.x release before 10.0.16, so the restore failed with NU1903 as an error, main included. Pinned to 10.0.16 (MIT, 8 December 2026) in `Directory.Packages.props` and referenced by BuildingBlocks.Api. Build clean; architecture tests 958 of 958. |
| YamlDotNet 18.1.2 (22 December 2026) | Advisory GHSA-r5w3-c3gf-w53h (high) covers every YamlDotNet release before 18.1.2, so the restore failed with NU1903 as an error from 22 December, main included. It comes through HuaweiCloud.SDK.Core (13.3.1, also in its newest, 3.1.216), which reads an optional regions file with it. Pinned to 18.1.2 (MIT, 20 December 2026) in `Directory.Packages.props` and referenced by BuildingBlocks.Cloud. A check against the SDK with a regions file showed the same behaviour on 13.3.1 and 18.1.2. Build clean; architecture 958/958; Huawei and DEW tests 3 passed, 2 skipped (they need a real cloud). |
| SRS addendum A-001 recorded (28 December 2026) | Ade signed off A-001 (OFTSure UIP extensions) on 27 December and merged the addendum (`1455e41`). Its 112 requirements (90 MUST, 22 SHOULD; new prefixes SAL and RPT) are in `docs/specs/requirements.json` as objects with `"source": "A-001"`, level and epic; decisions A-1 to A-10 are ADR-028; CLAUDE.md ranks signed-off addenda with the SRS. Nothing is built yet: planning the build is the next step. |
| A-001 Sales, slice 1 (28 December 2026) | Design note (b), slice 1 (SAL-001 to SAL-004): the Sales module (`sales` schema, `insys_sales` role, V0164); prospects of parties holding the PROSPECT role, opportunities through the tenant's pipeline stages with days in each stage by the business date, assignment to sales officers and teams, lost reasons; five tenant static data tables; events through `sales.outbox_event`; OQ-224 records the defaults. | Merged `ff52311` (CI 52305236722) |
| A-001 Sales, slice 2 (28 December 2026) | Design note (b), slice 2 (SAL-002, SAL-005): links from an opportunity to General quotes and Life proposals, checked through new General and Life contract queries, moving it to QUOTATION; won from `GeneralPolicyIssued`, `LifePolicyIssued` and `GeneralRenewalRenewed`; each `GeneralRenewalOpened` opens one unassigned opportunity; consumers deduplicated through `sales.inbox_message`, under `SALES_EVENT_PROCESSING`, parking on `SALES_STAGE_NOT_IN_FORCE` (ADR-022); V0165; OQ-225 records the defaults. | Merged `d0b00da` (CI 52341113313) |
| A-001 Sales, slice 3 (29 December 2026) | Design note (b), slice 3 (SAL-006, SAL-007): tenders for open opportunities with closing dates, reminder dates (due from their date until the tender closes or has an outcome; not sent yet) and outcome; targets by branch, business unit, class, sales officer and period, without overlap, compared with actual production from `sales.production_entry`, Sales' own insert-only read model of General and Life policy events (RPT-002); a Product Factory contract for a product's class; V0166; OQ-226 records the defaults. The pipeline report waits for reports batch 1. | Merged `f5120ce` (CI 52466076651) |
| A-001 Sales, slice 4 (29 December 2026) | Design note (b), slice 4 (SAL-009, SAL-010, SAL-012): segments of customers by party kind, value band, country and the products and business units held, with cross-sell lists, over `sales.customer_holding`, Sales' own read model of General and Life policy events (RPT-002); campaigns, seasonal greetings and birthday greetings that send a marketing notification type through Communications from the `SALES_CAMPAIGN_JOBS` job, once per member a day, only with marketing consent (checked by Sales and again by Communications); leads, opportunities, quotes and policies credited to campaigns; Party (`IPartySegments`) and Communications (`IMarketingNotificationTypes`) contracts; V0167; OQ-227 records the defaults. SAL-011 waits for INT-008; SAL-008 for reports approval. | Merged `59ad5c9` (CI 52489300913) |
| Reports batch 1 (29 December 2026) | RPT-001, `docs/specs/reports-batch-1.md` (approved by Ade, 29 December 2026): ten single-module reports, each declared by its module and run by the reports framework: Claims `CLAIM_RESERVE_MOVES`; General `GENERAL_CLAIM_TAT`, `GENERAL_CLAIM_STATUS`, `GENERAL_PROV_LOAD`; Reinsurance `RE_RISK_PROFILE`, `RE_FAC_OUTWARD` (reading `reinsurance.cession` only); Payments `CASH_MOVEMENTS`; Distribution `INTERMEDIARY_COMM`; Sales `SALES_PIPELINE`, `SALES_CONVERSION` (product scope only); money per currency; the sample tenant's catalogue lists them, export allowed, with French draft-ai names; two codes shortened to the 20-character limit; no migration; OQ-230 records the readings. | Merged `ad819c9` (CI 52574322455, smoke 52574327471) |
| A-001 reports batch 1 approved (29 December 2026) | Ade approved reports batch 1 as drafted, with every recommendation: ten single-module reports (`docs/specs/reports-batch-1.md`), and PDFsharp 6.2.4 frozen for PDF with ClosedXML for XLSX (ADR-029). Recorded; not built yet. | Recorded |
| RPT-003 report exports (29 December 2026) | Report runs export as XLSX (ClosedXML 0.105.1) and PDF (PDFsharp 6.2.4, frozen; our own A4 table, landscape and wrapping for wide reports, page numbers) beside CSV, the default, through `format` on `ReportsExport`; same catalogue rule and audit (now with the format). Liberation Sans (OFL 1.1) embedded for PDFsharp on Linux; SixLabors.Fonts held at 1.0.1 (Apache-2.0) and System.Security.Cryptography.Pkcs at 10.0.16 (advisories). The freeze is `ReportExportPackageRuleTests`; ADR-029 lists every package and licence. Tests: `ReportExportTests`, `ReportsTests`. | Merged `b48202d` (CI 52543314828, smoke 52543320268) |
| A-001 co-insurance, slice 1 (29 December 2026) | Design note (c), slice 1 (GEN-009, GEN-010 recording, GEN-014): a General quote records the co-insurance arrangement it is offered on (the tenant's role and share, each co-insurer, a party with the CO_INSURER role, with its role and share; shares total 100%, no follower above the lead); the policy starts with it, a renewal keeps it, and after issue a share changes only by an approved, effective-dated CO_INSURANCE endorsement; figures at 100% and at the tenant's share (`ownShare`), rating unchanged at 100%; a policy without an arrangement is 100% own share and unchanged; `IGeneralCoInsurance` and the arrangement on `GeneralPolicyIssued` and `GeneralPolicyEndorsed` for later slices; V0168; OQ-228 records the defaults and the slice plan. | Merged `8b8a938` (CI 52527388291) |
| A-001 co-insurance, slice 4 (29 December 2026) | Design note (c), slice 4 (GEN-012): Reinsurance cedes only the tenant's share of a co-insured General policy's sum insured and premium, read from the arrangement on `GeneralPolicyIssued` and `GeneralPolicyEndorsed` and worked out by General's `ShareOf`, under treaties and facultative arrangements; an endorsement that changes the share re-cedes from its effective date as a new cession superseding the old, which is never changed; a policy without an arrangement cedes as before (GEN-014); no migration and no contract shape change; OQ-229 records the defaults. Tests: `CoInsuranceCessionTests` (Reinsurance unit), `GeneralCoInsuranceTests` (GEN-012, GEN-014). | Merged `f19af2a` (CI 52566775281) |
| A-001 co-insurance, slice 2 (2 January 2027) | Design note (c), slice 2 (GEN-010, decision A-1), as Ade decided on 2 January 2027: the arrangement gains a lead fee (a per cent of each follower's share of premium, default 0, leading only) and, when following, whether the tenant pays commission on its own share (default no); Billing bills 100% when the tenant leads and its own share when it follows (issue, endorsement, cover extension, cancellation refund); Distribution's commission follows the billed basis and, following, is accrued only if the arrangement says so; leading, each follower's payable (its share of premium less its share of commission less the lead fee) is recorded in Billing as insert-only entries from invoices, credit notes, commission accruals and clawbacks, published as `CoInsurerPayableRecorded` and listed by `BillingListCoInsurerPayables`, for the statements of slice 5; V0178; OQ-242 records the defaults. Tests: `CoInsurerPayableTests` (Billing unit), `CoInsuranceTests` (General unit), `GeneralCoInsuranceTests` (GEN-010, GEN-014). | Branch `coinsurance-lead-fee`, not merged |
| A-001 reinsurance, slice 1 (29 December 2026) | Design note (h) step 6, slice 1 (REI-004): a treaty version's participants are checked when drafted (each reinsurer once, shares above 0 and at most 100 to four decimals, totalling exactly 100%; maker-checker as tier 1 static data); each cession and recovery is recorded with each participant's part (`reinsurance.cession_participant`, `reinsurance.recovery_participant`, insert-only, RLS forced, V0169), split by the largest remainder so the parts total the whole; a facultative cession goes wholly to its reinsurer; a proportional recovery is split as its cession; a treaty whose participants don't total 100% is parked as configuration; existing cessions and recoveries keep no parts and a one-reinsurer treaty cedes as before; `participants` on the cession and recovery views; no new error code; OQ-231 records the defaults and the plan for slices 2 to 11 (XL layers to the reinsurer portal). Tests: `ParticipantTests` (Reinsurance unit), `ReinsuranceParticipantTests`. | Merged `fba8cb2` (CI 52594156184, smoke 52594161550) |
| A-001 claims extensions, slice 1 (29 December 2026) | Design notes (g) and (h) step 7, slice 1 (WFL-006, CLM-007, WFL-007 in part): an approval needs the levels the tenant's bands say (`workflow.cfg_approval_levels`, tier 1 static data, by approval type, category and amount from, in the base currency), fixed when it is requested, one with no band so existing types are unchanged; each level decided by a different person from the maker and earlier levels, within authority; pending until the last level approves, a rejection at any level ending it; each level's decision its own insert-only row (`workflow.approval_level`, RLS forced, V0170); `requiredLevels`, `approvedLevels`, `category` and `levels` on the approval views and my requests; claims approval categories (`claims.ref_claim_approval_categories`, three global rows) and an optional `approvalCategory` on General's settlement; an amount not in the base currency takes the most levels of its bands until Finance offers a rates contract (TODO(spec)); no new error code; OQ-232 records the defaults and the plan for slices 2 to 13 (email, the requester's window, reopening, total loss, salvage, subrogation, the legal register and the rest of E04). Tests: `ApprovalLevelTests` (Workflow unit), `MultiLevelApprovalTests`, `ApprovalEndingsClaimsTests.ASettlementsApprovalCategory_…`. | Merged `44f2eba` (CI 52620128544, smoke 52620132941) |
| A-001 claims extensions, slices 4 and 13 (29 December 2026) | CLM-011: reopening a closed or declined General claim asks for a second person's approval (`CLAIM_REOPEN`, business ref `GENERAL_CLAIM_REOPEN`), as Finance's period reopen does; the claim stays closed or declined while it waits (`reopen.pending`; `general.claim.reopen_requested_by`, `reopen_requested_at`, `reopen_approval_id`, V0171), a second request is 409 `INVALID_STATE_TRANSITION`, the requester never decides it, a grant reopens it, any other ending clears the request, a grant it won't take parks (D-5); an upheld dispute or appeal still reopens at once and withdraws a waiting reopen (TODO(spec)); the claims manager's template approves it and the sample seed gives it authority. CLM-013: `figures` on `GeneralGetClaim`: the policy's premium position from Billing's `IPolicyArrears`, and the coverage limit, aggregate, remaining aggregate and remaining limit by the settlement's own code. Life has no reopen command and no limits, so it is unchanged (OQ-232 items). No new error code. Tests: `GeneralTests` (`ReopeningAClosedClaim_…_CLM011`, `AnUpheldDispute_…`, `TheClaimsCoverageLimit_…_CLM013`), `ApprovalEndingsClaimsTests` (`CLAIM_REOPEN` rows and `ReopeningAClosedClaim_…_CLM011_CLM013`). | Merged `461fb0a` (CI 52642154954, smoke 52642159160) |
| A-001 General provider portal and repair bidding, plan (30 December 2026) | Design note (h) step 8 (E05: CLM-014, CLM-015): OQ-234, the slice plan and a proposed design note in the style of note (d). Nothing built: the provider portal's identity and access (link kind, role template, who signs in, what they see) is decided for Health providers only (external-user access), and General's service providers are parties on panels, so every row needs Ade. Branch `provider-portal`, not merged. | Plan; needs Ade |
| A-001 receipting, slice 1 (30 December 2026) | Design notes (e) and (h) step 9, slice 1 (BIL-005, BIL-012, PAY-006): every payment received becomes a numbered receipt (`billing.receipt`, prefix from the `RECEIPT` numbering scheme, `RCT-` by default) dated the business date, with its narration (new optional `narration` on a received payment), collecting bank (the payment's provider), payer and allocations with cover dates (`billing.receipt_allocation`); the payer is notified (`RECEIPT_NOTICE`); a date other than the business date is refused; a reversed payment's receipt is reversed by a reversal receipt of its own, the original never changed (both tables insert-only for `insys_billing` and guarded by a trigger, RLS forced; V0172); `GET /billing/receipts` and `/{id}` on the new `BILLING_RECEIPTS` screen. PAY-006: reversing a payment asks for a `PAYMENT_REVERSAL` approval and the payment is reversed only when a second person grants it (`payment.payment.reversal_requested_by`, `reversal_requested_at`, `reversal_reason`, `reversal_approval_id`; V0172); the finance manager's template approves it, the sample seed gives it authority. No new error code. OQ-233 records the defaults and the plan for slices 2 to 11. Tests: `ReceiptTests` (Billing unit), `PaymentTests` (`ReversingAPayment_…_PAY006` and two more), `PaymentPersistenceTests`, `ApprovalEndingsMoneyTests` (`PAYMENT_REVERSAL` rows), `GeneralProcessTests.GeneralQuoteToCash_WithItsCompensations`. | Merged `791e530` (CI 52668263863, smoke 52668266890) |
| A-001 documents, and dashboards and cross-module reports, plans (30 December 2026) | Design note (h) steps 10 (E10: DOC-005 to DOC-008, WFL-007) and 11 (E08: RPT-001, RPT-002, RPT-004 to RPT-006): OQ-235, the slice plan and a proposed design note for step 10 in the style of note (d) (template format, where bodies live, signing with a key in the key service, the clause library and clauses on a policy), and OQ-236, the slice plan for step 11 under note (f). Nothing built: today's renderer is plain text, nothing signs, the General clause table is unused, and no report is scheduled, configurable as a dashboard or extracted. Only step 10's General cancellation notice needs no decision. Branch `docs-plan-steps10-11`, not merged. | Plan; needs Ade |
| A-001 documents, DOC-008 cancellation notice (30 December 2026) | OQ-235 slice 5 item 1 (DOC-008, General only): a General policy cancelled by a person, for any reason, tells its policyholder through the new `CANCELLATION_NOTICE` notification type (policy number, product, effective date, refund amount and currency; source `GENERAL_POLICY`), requested through General's outbox in the cancellation's transaction (domain event `GeneralPolicyCancellationNoticeDue`); the grace job's cancellation for non-payment keeps `NON_PAYMENT_CANCELLATION` and is not told twice; a redelivered request queues nothing (Communications' inbox and request key). The sample seed configures the type by email. No migration, no new error code. Life lapse and Health termination wait for Ade (OQ-235 slice 5 item 1). OQ-237 records the defaults. Tests: `GeneralTests` (`ACancellationForAnyReasonButNonPayment_TellsThePolicyholder_TheEffectiveDateAndRefund_DOC008`, `ACancellationForNonPayment_IsToldOnlyByItsOwnNotice_DOC008`), `GeneralProcessTests` (`APolicyCancelledForAnyReasonButNonPayment_TellsThePolicyholder_Once_EvenWhenRedelivered_DOC008`, and the F006 test now checks no cancellation notice). | Merged `81259ce` (CI 52684232293, smoke 52684235599) |
| A-001 documents, PDF templates, step 10 slice 1 (30 December 2026) | Design note (i), OQ-235 slice 1 (DOC-005 first half, DOC-002): every generated document is a PDF drawn with PDFsharp 6.2.4 from its template's layout (`layout/1`: page, header with the tenant's logo and letterhead, footer with page numbers, headings, text and label rows with merge fields, tables with a row per list item, clauses and signature placeholders); layouts saved as `TEMPLATE_CONTENT` documents named by a new template version's `body_ref`, approved under maker-checker (Tier 1), checked on submission (fields declared, DOC-004); a preview with sample data; the tenant's letterhead a Documents setting (`document.cfg_letterhead_settings`, Ade); General's coverages and Life's benefits sent as lists; the plain-text stand-in gone; reports' font and PDFsharp moved to `Insys.BuildingBlocks.Pdf`; the seed rewrites the sample templates (Ade). V0173; OQ-238 holds the defaults | Merged `0b63390` (CI 52807056342, smoke 52807061179) |
| A-001 claims extensions, correction of slices 4 and 13 (2 January 2027) | OQ-232 item 13.1 (Ade, 2 January 2027; CLM-011, CLM-013, GEN-008): a General claim's settlement after a reopen, and the claim screen's remaining limit, are net of what the claim was already paid: the gross of its settlements whose payment completed (`general.claim.settled_to_date`, V0174 provisional, backfilled from the current settlement of claims already paid). A further settlement is capped at what remains of the coverage limit (partial, with a `PARTIAL` reason), refused with `NOTHING_TO_SETTLE` when nothing remains, and the aggregate counts the claim's own earlier payment (`AGGREGATE_LIMIT_EXCEEDED`). No shape change, no new error code. Tests: `GeneralTests.AReopenedClaimsNewSettlement_IsNetOfWhatItWasAlreadyPaid_CLM011_CLM013`, `AClaimNeverReopened_IsSettledAgainstItsFullLimit_AsBefore_CLM013`, `GeneralProcessTests.GeneralClaimToSettlement_WithItsCompensations` (settled, closed, reopened with approval, refused over the 5 000 remaining, then settled at it). | Branch `claims-reopen-net-limit`, not merged |
| A-001 Sales role templates (2 January 2027) | OQ-230 item 10 (Ade, 2 January 2027; SAL-001 to SAL-012, A-001 design note (b)): `SALES_OFFICER` holds Sales less `RoleTemplates.SalesManagerOnly` (reassigning, targets, segments and campaigns, whose screens it reads) and what a prospect needs of Party; `SALES_MANAGER` holds all of Sales, Sales configuration under maker-checker (`STATIC_DATA_T1`, `STATIC_DATA_T2`), the Inbox and the reports framework. The platform steward covers `CONFIG_SALES`. The sample tenant seeds both roles (French AI-draft labels) and personas, gives `SALES_MANAGER` the Sales reports and Sales configuration authority. No migration, no new function or error code. Readings: OQ-245. Tests: `SalesRoleTemplateTests` (each template's exact functions, an officer refused the manager's functions, the Sales reports listed to the manager and not the officer, a manager refused their own configuration change and another approving it), `RoleTemplateTests` (addendum regenerated), `OftzaSeedTests` (the roles' French labels). | Branch `sales-role-templates`, not merged |
| X1, Finance's exchange rates for other modules (2 January 2027) | Ade's decision X1: Finance publishes `IExchangeRates` (Contracts), the `SPOT` rate in force on a business date from `finance.ref_exchange_rates_and_rate_types` (the latest rate date on or before the day among the versions in force, a tenant's row before the platform's on a tie, direct rates only, unrounded conversion), on Finance's own role under RLS; Workflow's approval levels compare an amount in another currency in the base currency at that rate, failing closed to the most levels without one (OQ-232 item 1.5, note (g)). No migration; OQ-239 holds the readings | Branch `finance-exchange-rates`, not merged |
| X2, a staff-user recipient for notifications (2 January 2027) | Ade's decisions of 2 January 2027, X2 (WFL-007): `NotificationRequested` can name a staff user (`recipientUserId`, `NotificationRequested.ToUser`); Identity publishes `IUserEmailAddresses` (an active person's email and preferred language, in the tenant, under row-level security); Communications emails the address Identity resolves when it sends, in the account's language with the tenant's template, never keeping or logging it; with no address the notice waits (`USER_EMAIL_NOT_AVAILABLE`) rather than parking, so a record's other notices aren't held; a staff notice isn't logged as the claim's correspondence. The users' opt-out is left for OQ-232 slice 2. V0176; OQ-240 holds the readings | Branch `communications-staff-recipient`, not merged |
| X5 unbroken numbering of fiscal documents (2 January 2027) | Ade's decisions record of 2 January 2027, row X5 and OQ-233 item 1.3: invoices, credit notes and receipts (a reversal receipt is a receipt) are numbered from a counter per tenant, document type and year (`billing.document_number_counter`, RLS forced, a trigger lets it only go up by one and never be removed; V0177), taken with `INSERT … ON CONFLICT DO UPDATE … RETURNING` in the transaction that issues the document, and only once nothing can refuse it, so a refusal or a rollback leaves no gap and concurrent issues never share a number. Format `INV-2027-000123`: the scheme's prefix (or `INV`, `CRN`, `RCT`), the issue year and the counter in the scheme's `sequence_length` digits (6 by default). Documents already issued keep their ID-based numbers; other references stay ID-based. No API shape change, no new error code. OQ-241 records the readings. Tests: `DocumentNumberingTests` (1, 2, 3 with no gap; a rollback leaves no gap; parallel transactions get distinct consecutive numbers; a new year starts at 1; tenants apart under RLS; old numbers kept and the counter guarded), `BillingTests` and `ReceiptTests` (a refusal takes no number), `BillingPersistenceTests`, `PaymentPersistenceTests` (receipt and reversal numbers). | Branch `billing-unbroken-numbering`, not merged |
| A-001 claims extensions, a reopen's reason (2 January 2027) | OQ-232 item 4.5 (Ade, 2 January 2027; CLM-011): a General claim's reopen request gives a required reason of at most 500 characters (`GeneralClaimReopen` body `{ reason }`; 422 `VALIDATION_FAILED` otherwise), shown to the checker as the `CLAIM_REOPEN` approval's reason ("Reopen claim {number}: {reason}") and kept in the request's audit entry. No migration, no new error code; OQ-246 holds the readings. Tests: `GeneralTests.ReopeningAClosedClaim_NeedsASecondPersonsApprovalAndAReason_AndTheClaimStaysClosedWhileItWaits_CLM011`, `ApprovalEndingsClaimsTests.AReopenRequest_NeedsAReasonOfAtMost500Characters_ShownToTheChecker_AndKeptInTheAuditTrail_CLM011`. | Branch `claims-approval-emails`, not merged |
| A-001 claims extensions, slice 2: approval emails (2 January 2027) | OQ-232 slice 2 (Ade's decisions record of 2 January 2027, row Slice 2; WFL-007; X2): Workflow publishes `ApprovalOpened` and `ApprovalLevelDecided` and, from its own approval events, asks Communications for three staff notices: `APPROVAL_REQUESTED` to every user who could decide the waiting level (active staff holding `WORKFLOW_APPROVE`, each checked by the inbox's own rules in a read-only scope of their own, so never the requester), `APPROVAL_LEVEL_DECIDED` and `APPROVAL_DECIDED` to the requester. A role's queue address (`communication.cfg_staff_queue_addresses`, tier 1) is emailed instead of its users (a notice to a queue role, the address read when sending; `STAFF_QUEUE_ADDRESS_NOT_IN_FORCE` while none). Each user may turn each approval email off (`communication.staff_email_preference`, `GET`/`PUT /communications/my-email-preferences`, functions in My work); the inbox always shows the approval. Default English and French templates in the sample seed. An approval email the tenant hasn't configured to send (type, provider, template) is not queued and parks nothing. V0184; no new error code; OQ-246 holds the readings. Tests: `ApprovalEmailTests` (six), `ApprovalLevelTests` (the level event). | Branch `claims-approval-emails`, not merged |
| A-001 claims extensions, slice 3: the requester's window (2 January 2027) | OQ-232 slice 3 (Ade's decisions record of 2 January 2027, row Slice 3; WFL-007): my requests' default list holds what waits (`Requested`, `NotApplied`) and what was decided within the tenant's window of its `decidedAt`, 30 days by default (`workflow.cfg_requester_window`, tier 2 static data, 1 to 3650 days); older approvals stay findable by status, with `includeOlder=true` and by ID. V0184; no new error code; OQ-246 holds the readings. Tests: `MyRequestsWindowTests` (the 30-day default and what stays findable; the tenant's own window, another tenant's never applying). | Branch `claims-approval-emails`, not merged |
| BIL-006 overpayments as credit on the payer, receipting slice 2 (2 January 2027) | OQ-233 slice 2 as Ade decided on 2 January 2027 (A-001 design note (e), decision A-2): once Payments has allocated a received payment that pays an invoice or an account, the excess is handed to Billing (`payment.PaymentOverpaid`, `payment.payment.credited_amount`) and held as a credit on the account's payer, remembering that account (`billing.payer_credit`), in the payment's currency; every movement is an insert-only numbered row (`billing.payer_credit_movement`, RLS forced, a trigger refuses change). Allocated on request to any of the payer's invoices in the same currency, or automatically to the oldest amount due when the tenant's Tier 1 setting `billing.cfg_credit_settings` is on (when a credit is taken and when an invoice is issued); refunded through the existing `REFUND` approval and payout, held on the credit meanwhile and returned if unpaid; a reversed payment reverses the credit's allocations and the credit, or parks if part is refunded. No new posting. V0182; new error code `PAYER_CREDIT_EXCEEDED`; readings in OQ-247. Branch `billing-overpayment-credit`, not merged. |
| A-001 reinsurance, slice 2 (2 January 2027) | Design note (h) step 6, OQ-231 slice 2 (REI-005, REI-006, REI-009, REI-010), as Ade's decisions record of 2 January 2027 sets it: treaty layers as tier 1 static data under the treaty version (`reinsurance.cfg_treaty_layers`, maker-checker); the net loss flags on the treaty (deduct facultative, deduct salvage and subrogation, include loss adjustment expenses; no default, A-3); the occurrence as the General claim's event code from the catastrophe event register (which gains `name`), set at notification or later with audit (`GeneralSetClaimEvent`, `GeneralClaimEventChanged`); Reinsurance keeps each claim's loss from events only (`reinsurance.xl_claim`) and each occurrence's recovery per layer (`reinsurance.layer_recovery`), recalculated on payment, event change and salvage, with the aggregate deductible and limit in loss-date order, the increase identified as a recovery with its layer parts (`reinsurance.recovery_layer`, insert-only), over-recovery shown; a treaty without its flags or layers parks; remaining capacity per layer (`ReinsuranceGetTreatyLayers`); V0179; no new error code; OQ-243 records the readings. Tests: `ExcessOfLossTests` (Reinsurance unit), the General event test, `ReinsuranceExcessOfLossTests`. | Branch `rei-layers`, not merged |
| A-001 reinsurance, slice 3 (2 January 2027) | Design note (h) step 6, OQ-231 slice 3 (REI-007, REI-008, REI-009), as Ade's decisions record of 2 January 2027 sets it, on branch `rei-reinstatements` (V0183), not merged: each layer's reinstatement terms (the number or unlimited, a rate per reinstatement of the layer's premium, pro rata as to time) and premium, with no default (A-3: a layer without them parks its treaty); the layer's cover restored up to the number of reinstatements, so capacity is the limit times one plus the reinstatements, at most the aggregate limit; the reinstatement premium due when a recovery uses the cover, at each reinstatement's rate, pro rata as to amount and, when flagged, as to time from the loss date to the period's end, recorded insert-only (`reinsurance.reinstatement_premium`) and raised as `ReinstatementPremiumDue` for slice 4's technical accounts to bill and post; the stability clause (index code and franchise on the treaty) adjusting retention and limit by the ratio of the tenant's index at the occurrence's last payment date to its value on the period's first day, only beyond the franchise (`reinsurance.cfg_treaty_index_values`, tier 1); a missing index value parks (`TREATY_INDEX_VALUE_MISSING`). Readings OQ-248. |
| A-001 reinsurance, slice 4 (2 January 2027) | Design note (h) step 6, OQ-231 slice 4 (REI-011, REI-012, REI-016, REI-023), as Ade's decisions record of 2 January 2027 sets it, on branch `rei-technical-accounts` (V0185), not merged: technical accounts per treaty, participant and period in Reinsurance, with insert-only lines (ceded premium, deposit and adjustment premium, reinstatement premium split by share, recoveries, over-recoveries returned) from Reinsurance's own events and commands; each layer's minimum and deposit premium with its instalments, charged to the participants and adjusted after the treaty period on subject premium (own-share gross written premium on the treaty's classes, less returns and inuring facultative premium, from General and Reinsurance events), no default (A-3); a close requested by one person and approved by another into a debit or credit note numbered without gaps (X5's pattern), posted to Finance through five new transaction types, a closed account corrected only by its reversal. Readings in OQ-249. |
| A-001 documents, clause library, step 10 slice 3, and documents by language (2 January 2027) | OQ-235 slice 3 and OQ-238 item 6, as Ade decided on 2 January 2027 (DOC-007, NFR-022): the clause library in Documents (`document.cfg_clause_library`, Tier 1 under maker-checker; code, title, wording per language, products, mandatory products, manuscript), read through `IClauseLibrary`; General's unused clause table dropped; a General quote's clauses chosen by the underwriter, mandatory ones added by themselves, a referral's decision naming library codes only (a manuscript clause with its decider's audited wording); carried to the policy, changed only by endorsement, effective-dated; rating inputs say which clauses a quote has; the `CLAUSES` block prints them in the wording in force on the version's date, on the schedule, certificate and policy wording (`POLICY_WORDING`, when assigned); amounts, dates, Yes/No and "Page n of m" in the document's language (French beside English, a file per further language). Life and Health not wired. V0180; OQ-244 holds the readings | Branch `documents-clauses`, not merged |
| BR-137 attention read (21 December 2026) | `GET /identity/me/attention`: what a portal user should act on, each module answering from its own portal read under that read's permission, screen and record scope (`IPortalAttention`, `ActingUser.Check`): renewals to answer, invoices to pay, cases awaiting them. Tests: `CaseTests.APortalMember_RaisesAndSeesOnlyTheirOwnCases_AndAppealsADecision_Cases5` (a case awaiting the member, not another member, none for staff), `GeneralProcessTests` F022 (an invitation until answered) and external-user access (a member's and a broker's invoices to pay). Notices to acknowledge: OQ-222. |
| Batch drafts, January 2027 (2 January 2027) | Ade's decisions record of 2 January 2027 (OQ-233 slice 5, OQ-235 slice 2, OQ-236 slices 1, 2 and 4): `docs/specs/addenda/batch-drafts-2027-01.md` drafts report batch 2 (targets against actual, receipt register, receipt allocation, non-proportional claim allocations and three operational reports), the key facts statement, discharge voucher and payment voucher merge fields with their sensitivity, statements and age analysis, the default dashboard KPIs per role, and report batch 3's nine cross-module reports; each row names its source, and rows needing new data say so | Drafted, awaiting Ade's batch approval; docs only |
| Build all of A-001 (2 January 2027) | Ade's decision (`docs/decisions/ade-decisions-2027-01-02-build-all-a001.md`): all of A-001 is built as approved, with NFR-022 (Portuguese) and the shared part of INT-009 (fiscalisation); the standing rule that no customer or prospect name appears anywhere in the repository, also in `CLAUDE.md`. | Docs only |
| NFR-022 Portuguese, as French is (2 January 2027) | Ade's decision of 2 January 2027 (build all of A-001, NFR-022 included), on branch `portuguese-nfr022`, not merged: `docs/i18n/pt/` (function catalogue, 879 labels; error titles, 323; glossary, 108 terms; the sign-in theme's words for the console), the approval type and history event names, and the document formats, each beside its French and marked `draft-ai` (European Portuguese, code `pt`); `R__function_catalogue.sql` and `R__error_message_translations.sql` regenerated; the realm offers `pt`. No numbered migration, no API shape change, seed unchanged. Tests named NFR022 (`PortugueseTests`, the staff notice, document formats, realm and sign-in messages). Readings in OQ-251. | Built, not merged |

## Phase 1 review items

1. **Repository move:** the repository is now in `~/Development`. A clean build and the full test suite pass there, no conflict copies remain, and CI fails on any `* 2.*` file.
2. **V0007:**
   - `sdm.change_request.status` is widened, and PENDING_APPROVAL is back.
   - Privileged access grants get a requester, status and decision, with approver ≠ requester.
   - `iam.access_review_item` is added.

   The PrivilegedAccessGrant and AccessReview aggregates are built, with tests.
3. **Permission cache:** ADR-006 records that it is per instance. A startup guard (an advisory lock) refuses a second instance until `Identity:PermissionCache:AllowMultipleInstances` is set.
4. **OpenAPI documents:** split into core, static-data and platform-operator. Each has its own snapshot in `docs/api`, and every endpoint is in exactly one.
5. **Tier 2 maker-checker:** a per-tenant setting (V0008), on by default and audited. Tier 1 is always on.
6. **Outbox relay lag:** reported on `/health` and `/health/ready` through `integration.outbox_lag` (V0009). Degraded after `Outbox:Lag:Warning` (1 minute); Unhealthy and not ready after `Outbox:Lag:Failure` (5 minutes).

## Phase 8 Workstream B: languages (OQ-068, `docs/specs/addenda/localisation.md`)

- **Tenant languages:** Tenancy serves `ILanguageSettings` from `cfg_locale_defaults.languages`. The first language is the default, and a tenant without locale defaults gets English.
- **Request language:** `ExecutionScopeMiddleware` resolves it, only for a member of the tenant.
  - It honours `Accept-Language` (quality, primary subtag) when the tenant supports the language, else uses the tenant default.
  - The fallback chain is the request language, the tenant default, then English.
  - Every `/api` response carries `Content-Language`.
- **Static data:** reads return `displayLabel` and `displayLabelLanguage`, taken from `labels`, else from the table's `label` column. Writes refuse `labels` that are not `{code: text}`.
- **ProblemDetails:** titles, and details where translated, come from the UI label bundles keyed by `message_key`, through Integration's `IMessageCatalogue`. The `code` never changes.
- **Documents:** General, Life and Health generation picks the template in the party's language, then the tenant default, then English (`DocumentLanguages`). The language is recorded on the generation request. `GeneralPolicyEndorsed` and `GeneralRenewalInvited` now carry the policyholder.
- **Party:** `PUT /api/v1/party/parties/{id}/preferred-language`, checked against the language register (Static Data's `ILanguageRegister`).
- **Tests:** `LanguageChainTests` (4) and `LocalisationTests` (8).
- **CI:** three parallel jobs, each limited to 30 minutes: unit and architecture; integration; sweeps and end to end.

## Phase 7: what exists (hardening)

- **§27.4 security suite** (integration tests, on the non-owner roles):
  - `EndpointSecuritySweepTests` calls every API endpoint (more than 1,000 calls) without a token (401), without a tenant (403), without its permission (403) and with another tenant's token (403).
  - Every changing endpoint is refused to a user holding every read permission (privilege escalation).
  - Every platform endpoint is refused from a tenant, even with its permission.
- **Cross-tenant data:** `CrossTenantSuiteTests`.
  - Another tenant's records give 404 on reads, empty lists and searches, and 404 or 422 on changes, and are left unchanged.
  - The permission and rating caches are kept per tenant.
  - An event consumer acts only in its envelope's tenant.
- **Row-level security:** `EveryTenantTable_HasRowLevelSecurityEnabledAndForced_WithATenantPolicy_TEN004` checks every table with `tenant_id`, except the platform-global ones.
- **OpenAPI review:** `OpenApiReviewTests` checks that every operation:
  - is named, summarised, tagged and permissioned;
  - documents its success with a schema;
  - documents 401, 403, 429 and 500, plus 404, 409 and 422 where they apply, as ProblemDetails;
  - declares If-Match with 412 and 428.

  To get there: `StandardProblems` on the v1 group, `RequireIfMatch()`, `.Produces<T>` on every module endpoint, and named records in place of anonymous bodies.
- **Performance smoke tests** against NFR-002 and NFR-003 (`Latency`, `INSYS_LATENCY_LOG`). They cover rating, payment callback and allocation, and adjudication against the benefit accumulators, run one at a time and 8 at a time. These are not load tests.
- **Fixes:**
  - `References.Of`: references from the random end of a UUIDv7, not its timestamp (OQ-058).
  - Replaying a `webhook:` dead letter is refused (OQ-066).
- **Documentation:**
  - the system `README.md`;
  - `docs/runbooks/`: deployment, monitoring, dead letters and webhooks, tenants and access, money operations, static data, security incidents, backup and recovery;
  - the still-open questions with their proposals, at the top of `docs/decisions/open-questions.md`, including the new OQ-067.

## Phase 6: what exists (enterprise)

The defaults of OQ-062 to OQ-066 were accepted to build (ADR-014, ADR-015, V0021), pending business sign-off.
- **Distribution** (`commission`, DST-001 to DST-004): intermediaries, permissions and plans as static data, with a lifecycle guard on the register; General quotes and Life proposals refused through a suspended or unpermitted intermediary; commission accrued on invoices at the plan version in force, payable when the invoice is paid, clawed back on cancellation or lapse; monthly statements approved in Workflow and paid to the intermediary's verified account.
- **Reinsurance** (`reinsurance`, REI-001 to REI-003): quota share and surplus cessions (or facultative), recalculated on endorsement; proportional and excess of loss recoveries on settled claims, billed through the reinsurer adapter and settled; bordereaux per treaty and period.
- **Compliance** (`reporting`): regulatory returns prepared on a closed period from the ledger and the projections, reviewed, approved by another compliance officer, submitted through the regulator adapter; report runs under the catalogue's roles.
- **Analytics** (`analytics`): written premium and claims incurred projections from events, rebuilt from Analytics' own event log.
- **Integration**: partner webhooks (signed, retried by policy, dead-lettered), stub reinsurer and regulator adapters logging to `external_call_log`.
- **General:** renewal invitations and auto-renewal (GEN-004), and the daily exposure snapshot.
- **Finance** posts commission, ceded premium and reinsurance recoveries.

**Processes (end to end):** `EnterpriseProcessTests`.

## Phase 5 review: what changed

1. **Bank account verification (ADR-013) through Workflow:** adding or changing an account requests a BANK_ACCOUNT_VERIFICATION approval (subject: party, account and hash only; `bank_account.verify` required of the checker). The account is ACTIVE only on ApprovalGranted, REJECTED on ApprovalRejected; a further change withdraws the pending approval (new Workflow state Withdrawn) and requests a new one. The separate verify endpoint is gone.
2. **Skipped tests:** the three Phase 0 process placeholders are deleted; the eight OQ-051/052 Life tests remain skipped.
3. **Life underwriting:** one underwriter decides alone when the decision matches the rule outcome and is within their authority matrix (`rules.cfg_authority_matrices`); overrides and decisions above authority go to a second person in Workflow. All are audited.
4. **Health concurrency (ADR-012):** membership then accumulators locked by id; one payment run per claim enforced in the database (V0020); server-side retry of adjudication on conflicts (`Commands:ConflictRetry:MaxAttempts`, 3).
5. **OQ-061 from existing static data (V0020):** Life claim authority by claim type, alteration authority roles, the Health employer share, eligibility response mapping, product eligibility rule sets, edit rules with history, conditional preauthorisations, remittance advice documents; arrears on reinstatement and member reimbursement made configurable.

## Phase 5: what exists (Life and Health)

**Before Phase 5 (the Phase 4 follow-ups):**
- **Payee bank accounts (ADR-013, V0018):** `party.bank_account`, encrypted, superseded on change and audited. Settlements, payment instructions, refunds and payouts reference the account by id; Payments decrypts it only when sending. A changed account fails the payment and needs a fresh approval.
- **Product settings as columns (V0018):** family, class and cover start; labels hold display text only.
- **Health defaults (ADR-012, V0019):** benefit category mappings and tariff modifiers (new static tables), tariff schedules on contracts, networks and plans, benefit year, cost-share kinds and cap bases, limits per plan, code lists on exclusions and waiting periods, and the accumulator's reservation.

**Life** (`life`, §9, LIF-001 to LIF-008):
- **Proposals:** capture on a product version on sale, ages from Party, nominations within the product's rule; PremiumCalculated quotes them (spread over covers, OQ-052); RuleDecisionRecorded records eligibility; submission needs ELIGIBLE.
- **Underwriting cases:** opened on submission with the rule set version (LIF-002); evidence requested, received or waived; the decision and its terms are approved by a second person in Workflow.
- **Policies:** issued on the accepted terms (exclusions carried; loadings and postponements refused, OQ-052); beneficiaries changed by date; alterations checked against state; missed premiums from Billing start grace; the daily job lapses after grace with enough missed payments; reinstatement within the window, with evidence; termination after it; benefits close on settled claims.
- **Loans** within the product's share of the cash value; repayment and offset against a claim.
- **Claims:** notified, registered through the Claims Framework after the LIF-008 checks (status, insured life, benefit, coded exclusions, claimant), assessed, approved by a second person with payees and shares, paid per payee by the Claims Framework, settled when paid.
- **Group schemes:** members by category (eligibility rule, salary multiple), free cover limits by size band, evidence above them.
- **Skipped (OQ-051/052):** automatic underwriting outcomes, loaded premiums, surrender, paid-up and maturity values, loan interest, cash value valuation, group rating — eight skipped tests name them.

**Health** (`health`, §11, HLT-001 to HLT-009):
- **Schemes and memberships:** sponsor schemes; enrolment by category and plan, waiting periods fixed at enrolment; dependants within age limits; plan changes, suspension, reinstatement and termination; contributions billed monthly (Billing).
- **Eligibility enquiries** recorded (partitioned table).
- **Preauthorisation:** request, clinical review, approval within the available benefit (reserved), rejection, modification, cancellation and expiry (released).
- **Claims:** submission (fraud indicators may open a case), validation, adjudication by `AdjudicationEngine` (ADR-012), pending lines reviewed, approval, reversal.
- **Accumulators:** member and family pools, used, reserved, deductible met, co-payments taken.
- **Utilisation and fraud cases,** and **provider payment runs:** cut-off, calculation into remittances to providers' verified accounts, approval in Workflow, release to Payments, reconciliation; Finance posts claims paid.

**Processes (end to end):** `LifeProcessTests` ("Life proposal to policy", "Missed premium to lapse", a death claim to settlement) and `HealthProcessTests` ("Health care to provider payment"), with their compensations.

## Phase 4 review: what changed

1. **Phase 2 conditions,** each with its tests (all passing):
   - **OQ-038:** `MakerCheckerTests.PrivilegedRole_IsPendingAndGivesNoPermission_UntilASecondPersonApproves_OQ038`; `UserAccountTests.PrivilegedAssignment_IsPending_UntilASecondPersonApproves_SRS002` and `RejectedPrivilegedAssignment_NeverApplies`.
   - **OQ-046:** `MakerCheckerTests.SwitchingTier2Off_NeedsASecondPersonsApproval_OQ046`; `StaticDataChangeTests.SwitchingTier2Off_WaitsForASecondPerson_OQ046` and `RejectedSwitchOff_LeavesTier2On`.
   - **V0012:** `SchemaGapTests.StatusColumns_HoldTheirLongestState`, `LossAssessment_HasItsFiguresFromReportedOnwards`, `AccountingPeriods_AllowOneOpenPeriodPerDate` and `DeprecatedStatusColumns_AreNullable_ADR010`.
   - **Balanced journals:** `PostedFinancialRecordsTests.BalancedJournal_IsAccepted`, `UnbalancedJournal_IsRefusedAtCommit`, `OneSidedJournal_IsRefusedAtCommit` and `JournalMixingCurrencies_IsRefusedAtCommit`.
   - **No UPDATE or DELETE on posted tables:** `PostedFinancialRecordsTests.ModuleRoles_HoldNoUpdateOrDelete_OnPostedTables_IncludingPartitions_DBA009`, `ModuleRole_CannotChangePostedRecords_FIN002` and `EvenTheOwner_CannotChangeAPostedJournal_TheTriggerRefuses`.
2. **Regression tests against the real schema, independent of General:**
   - **Billing:** `BillingPersistenceTests` covers credit notes and their adjustments.
   - **Payments:** `PaymentPersistenceTests` covers reversals, with reversing allocation rows, and no re-allocation. Allocating a payment that has not succeeded is now refused.
3. **Approvals bound to their subject (ADR-009, V0017):**
   - **Hashes:** Workflow keeps the requester's subject hash and returns it with the decision.
   - **Settlement standing in for the payment approval:** a General settlement approval covers payee, bank-details hash, amount, currency and reserve type, and stands in for the payment instruction's approval.
   - **New payee or bank details:** after a failed payment they need a new approval before release.
   - **Payout batches:** keep their own release approval.
   - **Tests:** `ClaimsTests` (four new) and the claim process test.
4. **OQ-059:**
   - inclusive policy periods, with boundary tests (first day, last day, leap year);
   - Referred → Declined with GeneralQuoteDeclined;
   - bounded arithmetic in the expression language (ADR-008), tested by `ExpressionArithmeticTests`;
   - cover starting on first payment (a product setting; InvoiceSettled starts cover);
   - short-period refunds still refused;
   - proportional allocation flagged under OQ-052.
5. **Built in Phase 6 (ADR-015):** auto-renewal and the exposure snapshot job.

## Phase 4: what exists (General)

**General** (`general`, §10, GEN-001 to GEN-008):
- **RiskObject:** attributes validated against the type's attribute schema version (GEN-005); a valuation basis whenever a value is set.
- **GeneralQuote:**
  - versioned with the same number;
  - risks and coverages within the product's coverages and limits (§7.2);
  - rated only from Rating's recorded calculation (PremiumCalculated, PRD-008);
  - referral to an underwriter and the decision;
  - issued for the product's validity period, and accepted only within it (GEN-001).
- **GeneralProposal:** declarations on an accepted quote; converted when the policy is issued.
- **GeneralPolicy:**
  - issued from the accepted quote version, with several risk objects (GEN-002);
  - coverage premiums that sum to the policy premium;
  - in force from its start;
  - renewal (rule-driven; a re-rated renewal is a new quote), cancellation with a pro rata refund, reinstatement and expiry (GEN-004).
- **GeneralEndorsement:**
  - effective within the period (GEN-003);
  - rated through Rating, with the premium change by the type's method;
  - approved by a second person in Workflow before the policy changes;
  - its document is attached.
- **GeneralClaim:**
  - first notification, then registration with cover validation (GEN-006), the number allocated by the Claims Framework (CLM-005), and fraud indicators evaluated;
  - assessor appointment;
  - a settlement with the excess and limits applied (GEN-008), approved by a second person within authority (SRS-002);
  - decline with a rationale (CLM-003);
  - settled on ClaimPaymentCompleted; closed; reopened.
- **LossAssessment:** an assessor on an approved panel (GEN-007), panel repairers' estimates, a report with the excess the coverage's schedule applies, acceptance or further work.
- **RecoveryCase:** demand, salvage and its disposal, a recovery recorded as a claim financial movement (CLM-004), write-off, closure.
- **Jobs:** periods start and end; quotes expire.
- **API:** `/general`, 47 endpoints.

**Other modules:**
- **Billing** consumes GeneralPolicyIssued (account and schedule, first invoice), GeneralPolicyEndorsed (schedule amended) and GeneralPolicyCancelled (schedule stopped, refund credited).
- **Documents** consumes GeneralPolicyIssued (schedule and certificate) and GeneralPolicyEndorsed (the endorsement type's documents), with the product's templates.
- **Claims Framework:**
  - `IClaimRegistry`: the claim number and fraud evaluation at registration;
  - consumes GeneralClaimApproved (an instruction that reuses the settlement's approval, released within the reserve) and RecoveryRecorded (a recovery movement).
- **Product Factory:** `ISellableProducts`: the product versions on sale, their limits and templates.

**Database:** V0016 (OQ-059). Two new tables, `general.quote_risk` and `general.quote_coverage`.

**Phase 3 defects found and fixed by the Phase 4 process tests:**
- a credit note's adjustment was inserted before the credit note (`fk_adjustment_credit_note_id`);
- a payment reversal pointed its allocations to a row that did not exist (`fk_payment_allocation_reversed_by_id`); reversals now write reversing allocation rows.

**Tests:**
- **Unit tests:** General, with every lifecycle checked against domain-model.json.
- **End to end:** "General quote to cash" and "General claim to settlement", with their compensations: document generation dead-lettered and regenerated by replay; a payment reversed and the invoice reopened; a settlement approval rejected; a payout failed and re-released to corrected details. Also an endorsement and a cancellation.
- **Tenant isolation:** General's API and its module role.

## Phase 3: what exists

**Finance** (`finance`):
- **Journal:** PostBusinessEvent and ReverseJournal. Debits equal credits in one currency; every line stores its posting rule code and version, its base amount and FX rate.
- **AccountingPeriod:** Future → Open → Soft close → Closed. Reopening a soft-closed period waits for a second person's approval in Workflow.
- **PostingRuleResolver:** exactly one rule in force on the accounting date whose condition holds.
- **PostingException:** an event that cannot be posted is kept with its payload and can be retried, optionally on another date (FIN-007).
- **Policies:** these events are posted: InvoiceIssued, CreditNoteIssued, PaymentReceived, PaymentSucceeded (refunds), PaymentReversed, ClaimReserveChanged, ClaimPaymentCompleted and ClaimRecoveryRecorded.
- **API:** `/finance`: journals, reversal, periods, trial balance, posting exceptions.

**Billing** (`billing`):
- **BillingAccount:** schedules and instalments (BIL-001), arrears by ageing bucket.
- **Invoice:** issue, allocate, reverse an allocation, overdue. A credit note is a separate document (BIL-004).
- **RefundRequest:** approved by a second person before any payment (SRS-002).
- **Jobs:** a billing job issues due invoices and ages accounts.
- **API:** `/billing`.

**Payments** (`payment`):
- **Payment:**
  - one per idempotency key (PAY-001);
  - every status change kept in an insert-only history (PAY-002);
  - signed provider callbacks;
  - Unknown outcomes go to a reconciliation exception and a person, never to success (PAY-005);
  - allocation never above the amount received;
  - reversal with its allocations.
- **PayoutBatch:** approved by someone other than its builder before release.
- **ReconciliationException and bank statement matching** (PAY-003).
- **Provider:** the `SIMULATOR` provider (OQ-058).
- **API:** `/payments`.

**Claims Framework** (`claims`):
- **ClaimRegistration:** one claim number per domain claim (CLM-005), evidence, communications, fraud indicators.
- **ClaimFinancials:** reserves, payments and recoveries as insert-only movements; a reserve never goes below zero (CLM-004).
- **ClaimPaymentInstruction:** within the approved amount; released only after Workflow approval; a retry is a new payment attempt.
- **API:** `/claims`.

**Database:**
- **V0014:**
  - deferred balance triggers on journals;
  - insert-only posted tables, with revoked grants and triggers;
  - reversal checks;
  - reopen request columns.
- **V0015:** CHECKs on the money lifecycles, plus the columns the aggregates need: payment business reference and batch, instruction reference and attempt, refund and batch makers and checkers, invoice allocated amount, and posting exception payload.
- **Decisions:** ADR-011; OQ-057 and OQ-058.

**Tests:**
- **Unit tests:** Finance, Billing, Payments and Claims Framework, including lifecycles checked against domain-model.json.
- **Database tests:** an unbalanced, one-sided or mixed-currency journal is refused at commit; module roles hold no UPDATE or DELETE on posted tables; even the owner is refused by the trigger; a journal is reversed at most once.
- **Mapping test:** every column a DbContext maps exists in the schema.
- **API flow tests:**
  - premium billed, collected, confirmed by a signed callback, allocated and posted with the posting rule version in force on the accounting date;
  - an Unknown outcome never treated as succeeded until a person resolves it;
  - a refund and its payout batch, each needing a second person;
  - a claim payment released only after approval, paid, and drawn from the reserve.

## Phase 2 review: what changed

1. **CI:** 5b7ee26 failed 3 of 509 tests. The OpenAPI contract tests timed out after HttpClient's default 100 seconds while the 1 400-path static data document was built on the GitHub runner. The tests now allow 10 minutes; 979e207 is green.
2. **Maker-checker (SRS-002), V0013:**
   - **Privileged roles:** a privileged role assignment is pending until a second person approves it in Workflow (OQ-038).
   - **Tier 2 switch-off:** switching Tier 2 maker-checker off is a Tier 1 change, approved the same way (OQ-046).
   - **Tests:** one person alone cannot complete either.
3. **V0012:**
   - status columns widened to varchar(30), with CHECKs from domain-model.json;
   - the loss assessment lifecycle;
   - `finance.accounting_period`, with one OPEN period per date. Its aggregate, including reopening with approval, comes in Phase 3;
   - the duplicate `status` columns are deprecated (ADR-010).
4. **SLA timers:** they run on business calendars, with public holidays (OQ-049).
5. **Rating and rules:**
   - the rating step order is configurable per product version (`STEP_*` parameters);
   - the cases so far are marked as engineering cases (`docs/rating/test-cases.md`);
   - OQ-051 and OQ-052 stay open for underwriting and actuarial decisions.
6. **Expressions:** limits of 4 000 characters, 32 levels of nesting and 10 000 evaluation steps, plus a seeded fuzz test. Two crash paths were fixed (a truncated list; a malformed or oversized number).

## Phase 2: what exists

**Building blocks**
- **Expression language (ADR-008):** governed conditions for rules and workflow guards. A missing variable is an error.
- **`ApprovalRequested` (ADR-009):** how any module asks Workflow for an approval.
- **Static data:** the generator can map read-only endpoints for tables an aggregate manages.
- **Tests:** `DrainOutbox` now relays until nothing is left, so chains of events complete.

**Modules**
- **Workflow:**
  - **Approval:** maker-checker plus authority by role, type and amount (SRS-002, WFL-004), with expiry, using V0010.
  - **ProcessInstance:** versioned definitions (WFL-001) and transition guards. The owning module's validation is called and fails closed (WFL-002). Tasks can be assigned, reassigned and escalated, with SLA timers (WFL-003). State is stored, so processes survive restarts (WFL-005).
  - Case notes, and a background job for expiry and timers.
- **Static Data approvals moved to Workflow:** the same approve and reject paths are now decided as Workflow approvals (Phase 0 item 7).
  - The generic approve and reject routes also need the table's own `SD_{module}_APPROVE` function for a static data change (ADR-026; Ade, 14 November 2026).
- **Rules:** EvaluateRuleSet for eligibility and underwriting. Each decision is recorded in `rules.decision_log` with its rule set version and inputs (LIF-002).
- **Rating:**
  - The reference engine (ADR-007). Each calculation is recorded with its breakdown, product version and rating version (PRD-008).
  - Dry-run simulation through `IPremiumSimulator`.
  - A configuration cache, dropped on ProductVersionPublished.
- **Product Factory:**
  - ProductDefinition's RegisterProduct.
  - The ProductVersion lifecycle: Draft → Validated → Submitted → Approved → Published → Effective → Withdrawn or Retired.
  - Validation against the coverage library and benefit dependencies (PRD-004, PRD-009), and simulation of the rating test cases (PRD-005).
  - Approval through Workflow (PRD-006), immutability after publication (PRD-002), new versions (PRD-003), effective dates (PRD-007).
  - Revalidation when product static data changes.
- **Party:**
  - Individuals and organisations (PTY-001); addresses, contact points, encrypted identifiers that are unique per type and country, relationships, and many roles (PTY-002).
  - Death, merge with history (PTY-004), and anonymisation.
  - ConsentLedger (PTY-005). Events carry no personal data.
- **Documents:**
  - Generation from template versions, with the template and product versions recorded (DOC-002), and upload.
  - Tenant-scoped storage (DOC-001); storage, rendering and delivery are stubs (OQ-056).
  - Delivery, legal holds, and disposal after retention.
  - Audited access to sensitive documents (DOC-003), with role checks for highly sensitive ones (DOC-004). Uses V0011.

**New migrations:**
- V0010: approval lifecycle columns.
- V0011: document status.

**Decisions:** ADR-007, ADR-008 and ADR-009; OQ-047 to OQ-056.

**End to end:** the "Product publication" process passes with its three compensations:
- validation errors keep Draft;
- a failed simulation case blocks submission;
- a rejected approval returns the version to Draft.

**Tests (21 Oct 2026):** 509 in total: 504 passed, 5 skipped (the end-to-end processes of later phases), 0 failed.

## Phase 1: what exists

**Phase 0 review items**
1. **CI:** the workflow runs on postgres:18 through Testcontainers. GitHub Actions is blocked on the account (see `open-questions.md`, OQ-021), so the same steps run locally on a clean clone.
2. **Partitions:** V0003 partitions are checked for forced RLS. A partition queried directly as a module role returns only the tenant's rows. The Audit module's job keeps partitions 3 months ahead and warns below 2 (ADR-005).
3. **Inboxes:** V0004 gives every module schema an `inbox_message`. Idempotency keys stay in `integration`.
4. **Roles:** one role and connection per module (ADR-001), with tests that a module role cannot write another module's schema.
5. **Permissions:** tokens carry sub and tenant_id only. Permissions are resolved per request from IAM, cached for 30 seconds, and evicted on change. A revoked role is denied on the next request.
6. **Global static data:** written only on the platform administrator connection, only from `/global` endpoints, and only by the operator tenant. Tests cover the API and the database.
7. **Maker-checker:** Tier 1 maker-checker through `sdm.change_request`, with the checker different from the maker (ADR-003).
8. **Error codes:** the catalogue is seeded from the `[ErrorCode]` constants by a generated repeatable migration.

**Modules**
- **Tenancy:** the Tenant aggregate, with its onboarding case (11 steps in load order) and status history. Commands: register, complete onboarding step, activate, suspend, reactivate, terminate, change isolation profile. Operator-only endpoints. Publishes `TenantSuspended`.
- **Identity:** the UserAccount aggregate, with role assignments and sessions. Commands: provision, assign role, revoke role, lock, unlock, disable. Enforces MFA for privileged roles and segregation-of-duties rules from static data. Provides the per-request principal resolver and its cache. PrivilegedAccessGrant and AccessReview wait on OQ-027.
- **Audit:** records every module's audit events and denied requests, offers audit queries, and runs the partition job and health check.
- **Static Data:** StaticDataChange (`sdm.change_request`) and ImportBatch, consumers for the owning modules' events, approve and reject for all tables, and change request and import queries.
- **All 22 modules** now exist with their own DbContext, role and generated static data. 18 of them have no aggregates yet.

**Static data:** `tools/Insys.StaticData.Generator` generates all 252 tables: entity, input with validation from the CHECK constraints, EF mapping, and endpoints. Each table supports:
- list and get as at a date, and versions;
- create draft, edit draft (maker only), submit, activate, deprecate, retire;
- all-or-nothing import;
- `/global` variants for scopes G and GT.

**New migrations:**
- V0004: inboxes in every module schema, plus `tenant` and `analytics` outboxes.
- V0005: partition functions.
- V0006: tenant register concurrency columns.
- `R__error_code_catalogue.sql`: the generated error code seed.

## Phase 0: what exists

**Solution** `Insys.slnx`: .NET 10 (SDK 10.0.203), nullable on, warnings as errors, central package versions in `Directory.Packages.props` (each package checked on nuget.org for version and an OSI licence).

**Building blocks** (`src/BuildingBlocks`)
- Domain: `Entity`, `AggregateRoot` (domain events, `RowVersion`), `ValueObject`, `IDomainEvent`, `Result` and `Error` with `ErrorKind`, `ErrorCodes`, `Guard`, `StateMachine` (`INVALID_STATE_TRANSITION`), `Money`, `CurrencyCode`, `RoundingRule`, `ConfigurationVersionRef`, `MakerChecker`.
- Contracts: `IIntegrationEvent`, `[IntegrationEvent("{context}.{Name}")]`, `EventEnvelope` (§23.2 metadata).
- Application: commands and queries, our own `Dispatcher` (no MediatR), FluentValidation pipeline, `ExecutionScope` (tenant and actor, set once, only from the principal or a service identity), `IClock`, `IEventBus`, `IIntegrationEventHandler`, `IDomainEventMapper`, `IDeadLetterSink`, `IAuditTrail`, `IFieldProtector`, `IIdempotencyStore`, `IStaticDataResolver` (interface only; Phase 1).
- Infrastructure: `ModuleDbContext` (own schema, snake-case columns, tenant query filter, row_version, audit columns, outbox write in SaveChanges), `TenantTransactionInterceptor` (`set_config('app.tenant_id', …, true)` first in every transaction), transactional command and read-only query pipeline, audit writer (in-transaction on success, separate transaction on failure), outbox relay with per-tenant polling, back-off and dead letters, in-process event bus, inbox, PostgreSQL idempotency store, AES-256-GCM field protector, health check.
- Api: ProblemDetails with stable `code`, exception mapping (including PostgreSQL errors to 409), JWT bearer (OIDC authority or a development key), permission policies (`RequirePermission`), tenant requirement as the fallback policy, `Idempotency-Key` filter, ETag and If-Match helpers, cursor pagination, per-tenant rate limiting, URL versioning `/api/v1`, OpenAPI document with bearer security and `x-permission`.

**Host** `src/Host/Insys.Api`: composition root, OpenTelemetry (OTLP when configured), `/health/live`, `/health/ready`, `/openapi/v1.json`. The OpenAPI document is generated at build time and committed as `docs/api/openapi-v1.json`.

**Sample module** Integration › DeadLetter (tenant-scoped, the Phase 0 sample endpoint): commands `DeadLetterMessage`, `ReplayMessage`, `DiscardMessage`; states Dead-lettered → Replayed or Discarded; INT-006 operator check; audit on replay and discard. Endpoints:
- `GET /api/v1/integration/dead-letters` (cursor, limit, status, source)
- `GET /api/v1/integration/dead-letters/{id}` (ETag)
- `POST /api/v1/integration/dead-letters/{id}/replay` (If-Match)
- `POST /api/v1/integration/dead-letters/{id}/discard` (If-Match)

**Database**
- `tools/Insys.DbMigrator`: forward-only runner with SHA-256 checksums, advisory lock and an out-of-order guard (DBA-017); optional grants for a non-owner app role.
- `db/migrations/V0003__monthly_partitions_2026_2027.sql`: monthly partitions with RLS (OQ-003).
- `db/roles/app_role_grants.sql`: local, test and CI grants (OQ-004).
- `docker-compose.yml`: PostgreSQL 18.

**Tests**: building blocks unit tests, Integration module unit tests, architecture tests, integration tests (migrations, RLS as the non-owner role, outbox, relay, inbox, dead letters, idempotency, API tenant isolation, OpenAPI contract), and end-to-end placeholders for the six processes (skipped until their phases).

**CI** `.github/workflows/ci.yml`: restore, build with `-warnaserror`, test with Testcontainers `postgres:18`, and a check that the OpenAPI document is committed.

## How to run

```bash
docker compose up -d postgres
INSYS_ROLE_PASSWORD=insys_local dotnet run --project tools/Insys.DbMigrator -- \
  --connection "Host=localhost;Port=55433;Database=insys;Username=insys_owner;Password=insys_owner_local" --roles db/roles \
  --bootstrap-operator 0199f000-0000-7000-8000-000000000001 --admin-subject <your IdP subject>
dotnet run --project src/Host/Insys.Api
dotnet run --project tools/Insys.StaticData.Generator          # regenerate static data code after V0002 or catalogue changes
dotnet test                                    # integration tests use Testcontainers postgres:18
INSYS_TEST_PG="Host=…;Username=postgres;Database=postgres" dotnet test   # or an existing server, without Docker
INSYS_UPDATE_OPENAPI=1 dotnet test             # accept intended API contract changes (docs/api/openapi-*.json)
INSYS_UPDATE_SNAPSHOTS=1 dotnet test           # regenerate the error code seed after adding [ErrorCode] constants
```
