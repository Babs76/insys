# Open questions and decisions

Gaps and conflicts found while building, with the sources involved and the resolution used until someone decides. Precedence when sources disagree: SRS requirement text, then the SQL migrations, then `domain-model.json`, then the HTML specs (PROMPT §1). Structural decisions are in the ADRs in this folder.

Status: **Open** means a decision is needed; **Resolved** means decided (by review or ADR); **Resolved (proposal)** means the code follows the proposal shown and can change if it is rejected.

## Still open at the end of Phase 7

Each item below needs a decision. The code follows the proposal shown until one is made, and each is marked `TODO(spec)` where it applies.

| ID | Decision needed | Proposal the code follows | Suggested owner |
|---|---|---|---|
| OQ-010 | Outbox retry limit and back-off | 10 attempts, 5 s doubling | Architecture |
| OQ-011 | Idempotency key retention | 24 hours | Architecture |
| OQ-012 | Page size limits | 50 by default, 200 at most | Architecture |
| OQ-013 | API rate limits | 1,200 requests a minute per tenant | Architecture, with tenants' volumes |
| OQ-016 | Whose calendar date "today" is | UTC; the tenant's `time_zone` is not yet used | Business |
| OQ-020 | Field protection key custody | DEW KMS envelope encryption decided (ADR-018), to build in Phase 8 Workstream D; rotating the lookup hash key is still open | Security |
| OQ-023 | Database server time zone | Every server runs in UTC (DBA-013) | Operations |
| OQ-025 | Impact analysis and simulation before Tier 1 activation | None; test changes in a non-production tenant | Product |
| OQ-030 | Data migration for an isolation profile change | A migration reference is required and recorded; no migration is built | Architecture |
| OQ-035 | Static data composite business keys | The client sends `code` | Data governance |
| OQ-036 | Published to Effective for generic configuration items | Both treated as in force; product versions are moved by their job | Data governance |
| OQ-037 | Identity provider to `idp_code` mapping | Match on `external_subject`; a subject in two IdPs is refused | Security |
| OQ-041 | Early revocation of a privileged access grant | Not reachable; revoke roles or disable the user | Security |
| OQ-042 | Access reviews of service accounts | That scope is refused | Security |
| OQ-043 | What a privileged access grant permits | Recorded and expired only; it confers no permissions | Security |
| OQ-049 | Escalation targets and the AMOUNT_ABOVE and MANUAL triggers | The target role is the queue; those triggers are unused | Operations |
| OQ-051 | How a rule set decides | The most severe outcome wins; eligibility is not assumed | Underwriting |
| OQ-052 | Rating algorithm details | ADR-007, with the step order configurable; actuarial test cases needed | Actuarial |
| OQ-054 | Party dormancy, retention, merge of roles, duplicate matching | Not built; anonymise is a permissioned command | Business, Compliance |
| OQ-058 | Gap-free numbering, allocation rules, premium tax, provider outbox, Unknown timeout | ID-based references, oldest-due first, tax 0, Unknown after 24 h | Finance, Architecture |
| OQ-059 | General: short-period refunds, reinstatement rules, valuation | Refused or as stated in OQ-059 | Underwriting |
| OQ-060 | Health: edit rules (item 10), member claims (item 11) | ADR-012; item 11 configurable (`member_claim_basis`) | Business, Actuarial |
| OQ-061 | Life and Health: utilisation measures, reversal recoveries, cover-changing alterations, loan disbursement, scheme renewal term, monthly frequency code, member contributions | Not built, or refused | Business |
| OQ-062 | Commission: tax, overrides (negative and nil statements decided 24 Nov 2026) | ADR-014; zero tax | Distribution, Finance |
| OQ-063 | Reinsurance: stop loss, PML, Health cessions, ceded premium decrease, bordereaux as documents | ADR-015 | Reinsurance |
| OQ-064 | Compliance: metric formulas, returns as documents | ADR-015; a metric is the sum of its measure | Compliance |
| OQ-065 | Analytics: Health projections, currencies in keys, claim cause codes | ADR-015 | Business intelligence |
| OQ-066 | Integration: secret store and transport, resending a failed webhook, exposure currency | ADR-015; a failed webhook is discarded only | Architecture |
| OQ-067 | The first administrator of a new tenant | Built as proposed (Wave 0, GAP-019): two platform administrators; the `TENANT_ADMIN` permission list is agreed per tenant, since no requirement fixes it | Security, Operations |
| OQ-068 | Languages: which tenant language is the default, the form of `labels`, where API messages are translated, how documents choose a language | The first of `cfg_locale_defaults.languages` is the default; `labels` maps language code to text; translations live in the UI label bundles keyed by `message_key`; documents use the party's language, then the tenant default, then English (addendum) | Business, Compliance |
| OQ-069 | How many database connections the API may open per instance, and whether to put a pooler in front of RDS | Three instances assumed; option A (about 116 per instance, RDS 16 GB) or B (about 232, RDS 32 GB), both at 45% of `max_connections`; PgBouncer only if load testing needs it | Architecture, Operations |

Also pending business sign-off, though built as accepted: ADR-012 (Health adjudication), ADR-014 (commission) and ADR-015 (reinsurance, reporting, analytics and integration).

## All questions

| ID | Phase | Topic | Status |
|---|---|---|---|
| OQ-001 | 4 | First domain to build | Resolved: General first (22 Oct 2026) |
| OQ-002 | 0 | Shared platform tables in the integration schema | Resolved: inbox per module schema (V0004), idempotency keys stay in integration (review item 3) |
| OQ-003 | 0 | Partitions before January 2027 do not exist | Resolved (V0003, with RLS checked by tests) |
| OQ-004 | 0 | One application role versus one role per module | Resolved: one role per module (ADR-001) |
| OQ-005 | 0 | Creating partitions ahead of need | Resolved: Audit module job (ADR-005) |
| OQ-006 | 0 | Error code catalogue has no seed rows | Resolved: seeded from code (review item 8) |
| OQ-007 | 0 | Permission operations for replay and discard | Resolved (proposal) |
| OQ-008 | 0 | `MessageDeadLettered` event | Resolved (proposal) |
| OQ-009 | 0 | Outbox has no failure columns | Resolved (proposal) |
| OQ-010 | 0 | Retry limit and back-off | Open |
| OQ-011 | 0 | Idempotency key retention | Open |
| OQ-012 | 0 | Page size limits | Open |
| OQ-013 | 0 | API rate limits | Open |
| OQ-014 | 0 | Identity provider claims | Resolved: sub and tenant_id only; permissions from IAM per request (review item 5) |
| OQ-015 | 0 | Auditing authorisation denials | Resolved: denied requests are audited (ADR-004) |
| OQ-016 | 0 | Time zone for business dates | Open |
| OQ-017 | 0 | Event type names | Resolved (proposal) |
| OQ-018 | 0 | Missing If-Match | Resolved (proposal) |
| OQ-019 | 0 | Replay delivers before commit | Resolved (proposal) |
| OQ-020 | 0 | Field protection key custody | Partly resolved: DEW KMS (ADR-018); hash key rotation open |
| OQ-021 | 0 | Test server version | Resolved: CI-equivalent runs on postgres:18 |
| OQ-022 | 1 | The tenant register has no row_version | Resolved (proposal): V0006 |
| OQ-023 | 1 | Server time zone and partition bounds | Open |
| OQ-024 | 1 | Tier 2 maker-checker switch per tenant | Resolved: per-tenant setting, default on, audited (V0008) |
| OQ-025 | 1 | Impact analysis and simulation before Tier 1 activation | Open |
| OQ-026 | 1 | Bulk import endpoint path | Resolved (proposal) |
| OQ-027 | 1 | PrivilegedAccessGrant and AccessReview aggregates | Resolved: V0007 and both aggregates built |
| OQ-028 | 1 | Events for rejection and retirement of static data changes | Resolved (proposal) |
| OQ-029 | 1 | Tenant onboarding steps | Resolved (proposal) |
| OQ-030 | 1 | Approved data migration for an isolation profile change | Open |
| OQ-031 | 1 | Bootstrapping the platform operator | Resolved (proposal) |
| OQ-032 | 1 | Permission cache across several API instances | Resolved: ADR-006, single-instance guard |
| OQ-033 | 1 | `sdm.change_request.status` is too short for PENDING_APPROVAL | Resolved: widened in V0007 |
| OQ-034 | 1 | The API role needs more than INSERT on idempotency keys | Resolved (proposal) |
| OQ-035 | 1 | Static data business keys | Open |
| OQ-036 | 1 | Configuration items: Published to Effective | Open |
| OQ-037 | 1 | Identity provider to idp_code mapping | Open |
| OQ-038 | 1 | Maker-checker for privileged user administration | Resolved: pending assignments approved in Workflow (V0013) |
| OQ-039 | 1 | Repository inside iCloud Drive | Resolved: moved; CI refuses conflict copies |
| OQ-040 | 1 | The privileged access grant table had no concurrency columns | Resolved (proposal): V0007 |
| OQ-041 | 1 | REVOKED status for privileged access grants | Open |
| OQ-042 | 1 | Access reviews of service accounts | Open |
| OQ-043 | 1 | What a privileged access grant permits | Open |
| OQ-044 | 1 | When access review revocations take effect | Resolved (proposal) |
| OQ-045 | 1 | Who decides access review items | Resolved (proposal) |
| OQ-046 | 1 | Maker-checker for the Tier 2 setting itself | Resolved: switch-off approved in Workflow (V0013) |
| OQ-047 | 2 | `workflow.approval` could not hold a pending approval | Resolved: V0010 |
| OQ-048 | 2 | Process state and SLA timer encoding | Resolved (proposal) |
| OQ-049 | 2 | SLA business calendars and escalation targets | Calendars resolved; escalation targets open |
| OQ-050 | 2 | Approval authority for static data changes | Resolved (proposal): ADR-009 |
| OQ-051 | 2 | Rule set outcomes and scope | Open: underwriting decision pending |
| OQ-052 | 2 | Rating algorithm details | Open: actuarial decision pending; step order configurable |
| OQ-053 | 2 | Product versions kept in a static data table | Resolved: ADR-010, V0012 |
| OQ-054 | 2 | Party lifecycle triggers, retention and merge | Open |
| OQ-055 | 2 | Consent withdrawal records | Resolved (proposal) |
| OQ-056 | 2 | Document state, storage, rendering and retention | Resolved (proposal): V0011; stubs |
| OQ-057 | 3 | Journal reversal and posted-record immutability | Resolved (proposal): V0014, ADR-011 |
| OQ-058 | 3 | Money gaps: numbering, tolerances, taxes, providers, timeouts | Open |
| OQ-059 | 4 | General domain: schema gaps (V0016) and unspecified rules | Partly resolved by the Phase 4 review (V0017) |
| OQ-060 | 5 | Health adjudication rules the specs do not define (tariffs, networks, co-payments) | Resolved (proposal): ADR-012, pending business sign-off; item 11 a configurable business decision |
| OQ-061 | 5 | Life and Health: smaller gaps found while building | Resolved by the Phase 5 review, item 5, from existing static data; two business decisions configurable |
| OQ-062 | 6 | Commission: plan assignment, basis, clawback, tax and payee not defined | Resolved (proposal): ADR-014, accepted to build 23 Oct 2026, pending business sign-off |
| OQ-063 | 6 | Reinsurance: treaty arithmetic, recovery basis and bordereau output not defined | Resolved (proposal): ADR-015, accepted to build 23 Oct 2026, pending business sign-off |
| OQ-064 | 6 | Compliance: return content and approval, report runs not defined | Resolved (proposal): ADR-015, accepted to build 23 Oct 2026, pending business sign-off |
| OQ-065 | 6 | Analytics: projection dimensions and the event history to rebuild from | Resolved (proposal): ADR-015, accepted to build 23 Oct 2026, pending business sign-off |
| OQ-066 | 6 | Integration, General renewal and exposure snapshot: smaller gaps | Resolved (proposal): ADR-015, accepted to build 23 Oct 2026, pending business sign-off |
| OQ-067 | 7 | The first administrator of a new tenant | Resolved (proposal, built in Wave 0): pending business sign-off |
| OQ-068 | 8 | Languages: tenant default, labels, message catalogue, document language | Resolved (proposal): `docs/specs/addenda/localisation.md`, pending business sign-off |
| OQ-069 | 8 | Database connection capacity: 23 pools per API instance against the RDS limit | Starting assumption: 3 instances, about 116 each, RDS 16 GB; revisit after load testing |
| OQ-070 | 8 | Document content purposes: free text or a code list | Open: free text today |
| OQ-071 | 8 | A rules dry run that records no decision | Open: proposal for the product configuration wave |
| OQ-072 | 8 | How long a parked event delivery may wait before it is escalated, and who owns the escalation | Decided 23 Oct 2026: per tenant; money consumers 4 business hours then 1 business day, others 1 then 3 business days; never dropped (ADR-022 decision 6) |
| OQ-073 | 8 | Retention of the party search access log | Decided 23 Oct 2026: Security class; full for 12 months, then minimised; deleted after 5 years; legal hold overrides |
| OQ-074 | 8 | Product and organisation scopes on permissions (F103, SRS-003) | Resolved 23 Oct 2026: `docs/specs/addenda/access-scopes.md` signed off; scoped role assignments refused until enforcement is merged |
| OQ-075 | 8 | Channel transaction permissions (F005) | Resolved 23 Oct 2026: `docs/specs/addenda/channel-permissions.md` signed off |
| OQ-076 | 8 | Aggregation and risk limits (F062) | Resolved 23 Oct 2026: `docs/specs/addenda/aggregation-limits.md` signed off |
| OQ-077 | 8 | How a payment provider authenticates its callbacks (GAP-035) | Resolved 23 Oct 2026: ADR-023 revision 2 |
| OQ-078 | 8 | Business use of the operator tenant | Resolved: ADR-024 |
| OQ-079 | 8 | A Life death claim's reserve at registration | Resolved 24 Oct 2026: initial reserve from the sum assured, built |
| OQ-080 | 8 | What a product scope means for Health records (F103) | Resolved: `docs/specs/addenda/health-plan-products.md` built and merged (`537f4cb`) |
| OQ-081 | 8 | Scope rules for shared billing accounts and approvals (F103) | Resolved 24 Oct 2026: confirmed, with account figures from in-scope schedules only; built |
| OQ-082 | 8 | Choices the channel addendum leaves open (F005) | Resolved 24 Oct 2026: confirmed as built |

---

### OQ-001 First domain to build
- **Sources:** PROMPT settings `FIRST_DOMAIN: ASK`; SRS §30.
- **Resolved (22 October 2026):** asked before Phase 4. General is built first; Life and Health follow in Phase 5.

### OQ-002 Shared platform tables in the integration schema
- **Resolved by the Phase 0 review, item 3:**
  - V0004 creates `<schema>.inbox_message` in every module schema. The inbox insert runs in the consumer's transaction, in the consumer's own schema.
  - Idempotency keys stay in `integration.idempotency_key`, owned by the API building block (role `insys_api`).

### OQ-003 Partitions before January 2027 do not exist
- **Resolved:** V0003 creates 2026–2027 partitions. Each has RLS enabled and forced, with the tenant policy. A test queries a partition directly as a module role and sees only its own tenant.

### OQ-004 One application role versus one role per module
- **Resolved:** ADR-001.

### OQ-005 Creating partitions ahead of need
- **Resolved:** ADR-005. Partitions are kept 3 months ahead, with a health warning below 2 months.

### OQ-006 Error code catalogue has no seed rows
- **Resolved by the Phase 0 review, item 8.** The `[ErrorCode]` constants in code are the single source:
  - `db/migrations/R__error_code_catalogue.sql` is generated from them. It is a repeatable script that the runner re-applies when it changes.
  - Tests check that the file matches the code and that the database matches the file.
  - Existing rows are never changed. A changed status for an existing code needs a new version (SDM-002).
  - The seed runs as the owner and assumes a superuser or BYPASSRLS owner, because global rows are platform data.

### OQ-007 Permission operations for replay and discard
- **Sources:** `iam.ref_permission_catalogue.operation` is READ, CREATE, UPDATE, APPROVE or DELETE.
- **Proposal:** replay and discard use `dead_letter.update`.

### OQ-008 `MessageDeadLettered` event
- **Proposal:** not raised; nothing consumes it (PROMPT §5).

### OQ-009 Outbox has no failure columns
- **Proposal:** back-off is computed from `updated_at` and `publish_attempts`. Rows at the limit stay unpublished and are dead-lettered. `first_failed_at` uses `created_at`.

### OQ-010 Retry limit and back-off
- **Proposal:** `Outbox:MaxAttempts` 10 and `Outbox:BaseBackoff` 5 seconds, doubling each time.

### OQ-011 Idempotency key retention
- **Proposal:** 24 hours.
- **Risk:** a crash between commit and completion leaves the key IN_PROGRESS until it expires. Retries are then refused rather than run twice, so the failure is safe.

### OQ-012 Page size limits
- **Proposal:** 50 by default, 200 maximum.

### OQ-013 API rate limits
- **Proposal:** 1,200 requests a minute per tenant.

### OQ-014 Identity provider claims
- **Resolved by the Phase 0 review, item 5.** Access tokens carry `sub` and `tenant_id` only.
- **How permissions are resolved:** `IPrincipalResolver` (the Identity module) finds the user by `external_subject` on every request. It takes the permissions from that user's effective role assignments and the role versions in force today.
- **Caching:** results are cached for 30 seconds per tenant and subject.
- **Eviction:** after a role, lock or disable change commits, and again when `RoleAssigned`, `RoleRevoked`, `UserDisabled` or `TenantSuspended` arrives.
- **Tests:** a revoked role and a disabled user are denied on the next request with the same token. A `permission` claim in a token is ignored.
- **The rule's wording (Ade, 2 December 2026, French plan):** "tokens carry only `sub` and `tenant_id`" means the **access token**, the one the API accepts. The ID token is the console's own: the API refuses it by audience (`Authentication:Audience` is `insys-core-api`), so nothing in it reaches authorisation. The four console clients' ID tokens carry `locale`, the language chosen on the sign-in page (the realm's `console-locale` scope, ID token only). The access token is unchanged; it also carries Keycloak's own `auth_time` and `amr` from the `basic` scope, as before.

### OQ-015 Auditing authorisation denials
- **Resolved:** a 403 is written to `audit.audit_event` with outcome DENIED, through `IAuditSink` (ADR-004).

### OQ-016 Time zone for business dates
- **Gap:** whose calendar date "today" is.
- **Current state:** `IClock.UtcToday`. The tenant's `cfg_locale_defaults.time_zone` exists as static data, but the resolver doesn't use it yet.

### OQ-017 Event type names
- **Proposal:** `{contextId}.{EventName}`.

### OQ-018 Missing If-Match
- **Proposal:** a missing If-Match returns 428; an unreadable or weak ETag returns 412.

### OQ-019 Replay delivers before commit
- **Proposal:** delivery first, then commit. Consumers are idempotent, so a repeated delivery is harmless.

### OQ-020 Field protection key custody
- **Open:** keys are read from configuration until a KMS or HSM is chosen (SRS §30).
- **Phase 8 decision (ADR-018):** Huawei Cloud DEW KMS in af-south-1, with envelope encryption: data keys are encrypted by a KMS master key, and each value keeps its key ID. The local provider stays for development and CI. **Still open:** rotating `HashKey`, which means recomputing every `_hash` column.

### OQ-021 Test server version
- **Resolved:** the full suite runs on Testcontainers `postgres:18`. GitHub Actions is blocked on the account, so CI-equivalent runs are local for now.

### OQ-022 The tenant register has no row_version
- **Sources:** DBA-011 says mutable rows use optimistic concurrency; V0001 gives `tenant.tenant` no `row_version`.
- **Proposal:** V0006 adds `row_version`, `updated_at` and `updated_by`.

### OQ-023 Server time zone and partition bounds
- **Gap:** V0003 created its partition bounds in the server's time zone. V0005 creates new ones in UTC. On a server not running in UTC, the boundary between the two would overlap.
- **Proposal:** run every database server in UTC (DBA-013). Local and CI servers do.

### OQ-024 Tier 2 maker-checker switch per tenant
- **Resolved by the Phase 1 review, item 5:** `sdm.tenant_governance_setting` (V0008) holds the switch: one row per tenant, `tier2_maker_checker` on by default.
- **API:** `GET /api/v1/static-data/settings` and `PUT /api/v1/static-data/settings/tier2-maker-checker` (If-Match). Every change is audited with before and after values.
- **Effect:** when the switch is off, a Tier 2 change is approved on submission with no checker, as Tier 3 is. Tier 1 cannot be switched off.

### OQ-025 Impact analysis and simulation before Tier 1 activation
- **Sources:** SDM-010, SDM-011.
- **Gap:** there are no products, policies or simulations to analyse until Phases 2 to 4.
- **Current state:** activation does not check impact.

### OQ-026 Bulk import endpoint path
- **Sources:** PROMPT §7 names `POST /api/v1/static-data/imports`. With ADR-001, only the owning module can write its rows.
- **Proposal:**
  - Imports are `POST /api/v1/{module}/static/{entity}/imports` (and `/global/imports`): all or nothing, every rejected line reported.
  - The Static Data module records the batches, which are listed at `GET /api/v1/static-data/imports`.
  - Imported rows are drafts that then go through approval (SDM-018).

### OQ-027 PrivilegedAccessGrant and AccessReview aggregates
- **Resolved by the Phase 1 review, item 2:** V0007 adds the grant's requester, status, decision and nullable approver (approver ≠ requester), and the `iam.access_review_item` table.
- **Built as in domain-model.json:**
  - PrivilegedAccessGrant: RequestAccess, ApproveAccess, RejectAccess, ExpireAccess. Time-limited, with the purpose recorded and the approver different from the requester (TEN-007). An expiry job records the "Window ends" transition.
  - AccessReview: StartReview, ConfirmAccess, RevokeAccess, CompleteReview. Every item is decided before completion, and revoked roles end when the review completes (IAM-005).

### OQ-028 Events for rejection and retirement of static data changes
- **Gap:** the model lists the RejectChange and RetireCode commands without events.
- **Proposal:** `sdm.StaticDataChangeRejected` is added; without it the version could not return to draft. Retirement publishes nothing, so the change request stays DEPRECATED.

### OQ-029 Tenant onboarding steps
- **Proposal:** the eleven steps of the static data specification's tenant load sequence (§8), completed in order with the proposed command `CompleteOnboardingStep`. Activation requires all of them (TEN-008).

### OQ-030 Approved data migration for an isolation profile change
- **Gap:** the model says such a change "requires an approved data migration", but no migration approval exists yet.
- **Current state:** the command requires a migration reference, which is recorded in the status history.

### OQ-031 Bootstrapping the platform operator
- **Proposal:** `db/bootstrap/operator.sql`, run through `--bootstrap-operator`. It creates the operator tenant, the first administrator and the PLATFORM_ADMIN role, outside maker-checker because no checker exists yet.
- **Note:** a second administrator must be provisioned before any static data can be approved.

### OQ-032 Permission cache across several API instances
- **Resolved:** ADR-006. A revocation is immediate on one instance and takes up to the cache lifetime on others. A startup guard refuses a second instance until evictions are distributed.

### OQ-033 `sdm.change_request.status` is too short for PENDING_APPROVAL
- **Resolved:** V0007 widens the column to varchar(20), and the stored value is PENDING_APPROVAL as in the specification.

### OQ-034 The API role needs more than INSERT on idempotency keys
- **Sources:** review item 4 grants "INSERT on integration.idempotency_key".
- **Proposal:** SELECT, INSERT, UPDATE and DELETE on that table only. Replaying, completing and releasing a key need all four.

### OQ-035 Static data business keys
- **Sources:** V0002 says "for composite natural keys, the service composes it from the key fields", but the catalogue doesn't identify the key fields.
- **Current state:** the client sends `code`.

### OQ-036 Configuration items: Published to Effective
- **Gap:** nothing yet moves a Published configuration item to Effective on its effective date. The resolver treats both as in force.
- **Phase 2:** product versions now do: the Product Factory job makes a Published version Effective on its effective date. Generic configuration items are still open.

### OQ-037 Identity provider to idp_code mapping
- **Gap:** users are matched by `external_subject` only. A subject present in two identity providers is refused until a mapping from token issuer to `idp_code` exists (SRS §30).

### OQ-038 Maker-checker for privileged user administration
- **Sources:** SRS-002.
- **Gap:** role assignment is not yet maker-checker.
- **Resolved (Phase 2 review, item 2a):**
  - **Which roles are privileged:** a role in any authentication policy's `mfa_required_roles`, or one holding a permission that such a role holds. Copying a privileged role's permissions into a new role does not avoid the approval.
  - **Pending until approved:** assigning a privileged role creates a pending assignment (V0013: `status`, `approved_by`, `decided_at`) and a Workflow approval of type `PRIVILEGED_ROLE`. The assignment gives no permission until ApprovalGranted.
  - **The checker:** never the requesting administrator (also a database CHECK), and must hold `PRIVILEGED_ROLE` authority (ADR-009).
  - **Bootstrap:** the first platform administrator is the one assignment made without a second person (OQ-031).

### OQ-039 Repository inside iCloud Drive
- **Resolved:** the repository moved to `~/Development`. A clean build and the full test suite pass there, and no conflict copies remain.
- **Guard:** CI fails when any file matches `* 2.*` (or a directory matches `* 2`).

### OQ-040 The privileged access grant table had no concurrency columns
- **Gap:** with V0007 a grant changes after insert (approve, reject, expire), but the table had no `row_version`, `updated_at` or `updated_by`, which DBA-011 requires for mutable rows.
- **Resolution (proposal):** V0007 adds them, as V0006 did for the tenant register.

### OQ-041 REVOKED status for privileged access grants
- **Gap:** the V0007 CHECK allows REVOKED (review item 2), but domain-model.json has no transition or command that reaches it.
- **Current state:** not reachable. Add a RevokeAccess transition to the model if early revocation of a grant is wanted.

### OQ-042 Access reviews of service accounts
- **Gap:** the Service accounts scope (catalogue `iam.cfg_access_review_schedules`) has nothing to snapshot, because service accounts (IAM-004) are not modelled as users yet.
- **Current state:** StartReview refuses that scope.

### OQ-043 What a privileged access grant permits
- **Gap:** the grant records who, why and when (TEN-007), but no table says which permissions it confers.
- **Current state:** the grant is managed and expired but does not yet change the resolved permissions. Decide whether a grant names a role, or is a fixed "support access" role.

### OQ-044 When access review revocations take effect
- **Proposal:** revocations take effect when the review completes, through Identity consuming its own `AccessReviewCompleted`. The model lists only this event for AccessReview. All the revocations of one review are applied in one inbox transaction, so a review is never half applied; this is one event reaction changing several UserAccount aggregates.

### OQ-045 Who decides access review items
- **Proposal:** only the assigned reviewer (`access_review.reviewer_id`) confirms, revokes and completes. The schema implies this but does not state it.

### OQ-046 Maker-checker for the Tier 2 setting itself
- **Gap:** switching Tier 2 maker-checker off is audited but needs no second person. SRS-002 lists sensitive operations; whether this setting is one is not stated.
- **Proposal:** once Workflow Approval exists (Phase 2), route the switch-off through it.
- **Resolved (Phase 2 review, item 2b):**
  - Switching Tier 2 maker-checker off is a Tier 1 change. It is held as pending (V0013) and asks Workflow for a `STATIC_DATA_T1` approval from a second person.
  - Switching it on takes effect at once, and cancels a pending switch-off.

### OQ-047 `workflow.approval` could not hold a pending approval
- **Sources:** V0001 made `checker_id`, `decision` and `decided_at` NOT NULL, so only decided approvals could be stored. domain-model.json gives Approval the states Requested, Approved, Rejected and Expired.
- **Resolved (user decision):** V0010, the same approach as V0007, adds:
  - `status`, `requested_at`, `expires_at`, `currency` and `decision_reason`;
  - the concurrency columns;
  - a CHECK that a decided approval has a checker and a decision time.

### OQ-048 Process state and SLA timer encoding
- **Gap:** `process_instance.state` (varchar(30)) holds both the definition state and the process status (Running, Suspended, Completed, Cancelled), and the model gives no separate column. `timer.timer_type` (varchar(20)) cannot reference the task it times.
- **Proposal:**
  - The state is the definition state while Running. Otherwise it is prefixed `SUSPENDED:`, `COMPLETED:` or `CANCELLED:`. Definition states are therefore limited to 20 characters.
  - An SLA timer has type `SLA` and shares its task's id.

### OQ-049 SLA business calendars and escalation targets
- **Calendars resolved (Phase 2 review, item 4):** an SLA runs on its business calendar (`workflow.ref_business_calendars`):
  - working days and hours, in the calendar's time zone;
  - the public holidays of its holiday calendar (`refdata.ref_public_holiday_calendars`, through Static Data's `IHolidayCalendar`), with "Next Monday if Sunday" observed;
  - whole days in an SLA duration are working days;
  - an SLA whose calendar is not in force runs on the clock, and a warning is logged.
- **Still open:**
  - Escalation rules name a `target_role`, and tasks have a `queue_code`. The role code is used as the queue, and must be at most 20 characters.
  - Rules with triggers `AMOUNT_ABOVE` and `MANUAL` are not used yet.

### OQ-050 Approval authority for static data changes
- **Gap:** WFL-004 says authority covers every approval. But `workflow.cfg_delegation_and_approval_authority` is itself Tier 1 static data, so its first rows could never be approved.
- **Proposal (ADR-009):** static data approvals are governed by `static_data.approve`, with maker and checker different (SDM-003), until the tenant has authority configured for `STATIC_DATA_T{n}`. From then on that authority applies.

### OQ-051 Rule set outcomes and scope
- **Gaps:** the catalogue defines rule rows with a condition and an outcome, but not how a set of them decides.
- **Status:** open, pending a decision by underwriting (Phase 2 review, item 5). The code follows the proposal below until then.
- **Proposal:**
  - The most severe outcome among the rules that fire is the decision: INELIGIBLE > REFER > ELIGIBLE, and DECLINE > REFER > ACCEPT.
  - Eligibility is not assumed: when no eligibility rule fires, the outcome is INELIGIBLE. Underwriting defaults to ACCEPT.
  - Acceptance and referral rules apply to their product, else to every product of their domain, else (with neither) to every product: `product_code` and `domain`, added by V0102 (BR-113, GAP-117, 30 October 2026). Until then they had no scope, and a Life rule failed every General renewal review. Their `threshold` is available to the condition as `threshold`.
  - A rule whose input is missing refers the decision to a person, listed among the fired rules as `RULE (no input name)` (BR-113). An input of the wrong kind still fails the evaluation.
  - Decline conditions apply when their product is empty or matches.
  - The decision log's `ruleset_code` is the eligibility rule set code, or `UW:{product}` for underwriting.

### OQ-052 Rating algorithm details
- **Status:** open, pending actuarial decisions (Phase 2 review, item 5).
- **Proposal:** ADR-007.
- **Step order is configurable per product version:** premium parameters `STEP_FACTORS`, `STEP_PERCENT`, `STEP_ADJUSTMENTS`, `STEP_FEES` and `STEP_BOUNDS` give each step's position. Tables (with the exposure) always come first, rounding and tax last.
- **Test cases:** the cases written so far are engineering cases. Actuary-supplied cases are still needed (`docs/rating/test-cases.md`).
- **Still to confirm:**
  - the step order and the cap rule;
  - PERCENT parameters as loadings;
  - test case inputs that carry `currency` and `frequency`;
  - the `"{code} v{n}"` product version reference;
  - levies on commission, which are refused.
- **Preloading:** the rating cache is not preloaded on publication, because a product version does not list its currencies. It is dropped, and the next calculation loads it.
- **Premium allocation to coverages (from OQ-059, Phase 4 review):** rating gives one premium per policy. General spreads it over the coverages in proportion to their sums insured, with any rounding difference on the largest. This stays until the rating algorithm gives a premium per coverage.

### OQ-053 Product versions kept in a static data table
- **Resolved (Phase 2 review, item 3d):** ADR-010. `record_status` is the single lifecycle; V0012 makes the duplicate `status` columns nullable and deprecated, and nothing writes them.
- **Sources:** domain-model.json maps ProductVersion to `product.cfg_product_definitions_and_versions` (static).
- **Proposal:**
  - **Lifecycle:** the ProductVersion aggregate owns the rows. The generator maps only the read endpoints for this table, and the ProductVersion lifecycle replaces the generic static lifecycle.
  - **The `status` column** duplicates `record_status`. It is kept equal until approval; after that `sdm.guard_static_version` allows only `record_status` and `effective_to` to change (SDM-002), so `status` keeps the state the version was published in.
  - **Family and class** have no column; they are kept in `labels`. ReclassifyProduct is not built: its effect on published versions, which are immutable, is not defined.
  - **Superseded versions:** on approval, the version being replaced is closed at the new version's effective date, as static data approvals do.
  - **Approval settings:** from `cfg_product_approval_workflow_settings`, `simulation_required` is used and defaults to true. Approver roles and minimum approvers are not used: one checker with PRODUCT_PUBLICATION authority approves.
  - **Simulation:** a run with no test cases does not count as passed. Runs go stale when the configuration changes.

### OQ-054 Party lifecycle triggers, retention and merge
- **Gaps:**
  - **Dormancy:** "No activity" and "New activity" (Active ↔ Dormant) are not defined, so nothing makes a party dormant.
  - **Retention:** no retention period is defined for parties. AnonymiseParty is a permissioned command for a Deceased or Dormant party, and since D-34 (27 October 2026) it checks the retention of the party's records first: see OQ-120.
  - **Merge:** the merged party points to the survivor and keeps a history snapshot without identifier numbers. Moving its roles and relationships to the survivor is not specified.
  - **Duplicate candidates:** `party.duplicate_candidate` and the matching rules are not used yet.
  - **Death claims:** consuming `LifeClaimRegistered` comes with the Life domain.

- **Decided (Ade, 31 October 2026):** a party with no policy, membership, claim or case in force or open is dormant; its retention period counts from the last one ending. Built:
  - The daily job looks at up to 1,000 parties per tenant, those looked at longest ago first, in both directions. The look doesn't move the party's `rowVersion`; a change of status does.
  - Cases are now records of a party (`CASE`, 7 years, working default, compliance to confirm), so an open case also blocks anonymisation. OQ-120's "not covered" no longer includes them.
  - **Open quotes and proposals count as activity (Ade, 1 November 2026),** though they don't keep a party's data, so they don't block anonymisation by themselves. An accepted quote ends when its policy is issued.
  - A party with nothing at all is dormant too, and counts from its registration, under the `POLICY` period (confirmed, 1 November 2026).
  - A payment doesn't count towards dormancy, and keeps its own period from its own outcome.
  - A dormant party's death is recorded through Active, as the lifecycle in the domain model has no direct step.

### OQ-055 Consent withdrawal records
- **Gap:** the ledger is append-only, but `consent_record` has `withdrawn_at`.
- **Proposal:** a withdrawal is a new record with `granted = false` and `withdrawn_at` set; earlier records are never changed. The latest record per purpose is the current consent.

### OQ-056 Document state, storage, rendering and retention
- **Gap:** `document.document` had no column for the Document states.
- **Resolved:** V0011 adds `status` (GENERATED, DELIVERED, DISPOSED) and `disposed_at`, with CHECKs that a disposed document has a disposal time and no legal hold.
- **Stubs until decided:**
  - storage on the local file system, one folder per tenant (`Documents:Storage:Root`);
  - a plain-text renderer that lists the template's merge fields;
  - a delivery stub that records a provider reference without sending.
- **Retention:** the date is set only for schedules triggered at CREATION. Policy end and claim closure set it when those events exist (Phase 4/5). A document without a retention date is never disposed of, and every disposal method deletes the content.
- **Not yet:**
  - the legal hold reason's authority role is not checked;
  - consumers for LifePolicyIssued, InvoiceIssued and the other generation events come with their modules.

### OQ-057 Journal reversal and posted-record immutability
- **Gap:** domain-model.json gives Journal the transition `Posted → Reversed`, but FIN-002 says a posted journal is never overwritten. `fk_journal_reverses_journal_id` also required a reversal to share the original's accounting date, so a journal in a closed period could not be reversed.
- **Resolved (proposal), V0014 and ADR-011:**
  - **Status stays POSTED:** a reversal is a new journal that references the original. The original is never changed (status always POSTED), and "reversed" means a later journal reverses it.
  - **Reversal date:** a reversal posts on its own accounting date, in an open period, with the original's rule versions.
  - **Constraints:** the foreign key is replaced by a trigger, which checks that the original exists and is reversed at most once.
  - **Balance and immutability:** both are enforced in the database. Deferred triggers check the balance at commit. Revoked grants and triggers refuse UPDATE and DELETE.

### OQ-058 Money gaps found in Phase 3
Each item is built as stated and marked `TODO(spec)` in code.
- **Numbering:**
  - **Claim, invoice, payment and journal numbers** are the scheme's prefix plus an ID-based suffix. Sequences with check digits and reset rules (`sequence_length`, `reset_rule`, `check_digit`) need a gap-free counter per tenant, which is not specified.
  - **Invoices, credit notes and receipts: decided by Ade on 2 January 2027 (X5, `docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`):** an unbroken sequence per tenant, document type and year, taken in the issuing transaction. Built on branch `billing-unbroken-numbering` (V0177); readings in OQ-241. Claim, payment and journal numbers stay ID-based.
  - **Claim registration** is unique per domain and domain claim (V0015), and a repeat returns the same number (CLM-005).
  - **Phase 7 fix:** the ID-based suffix was taken from the start of a UUIDv7, which is its timestamp, so records created in the same millisecond could get the same reference (found by the adjudication smoke test as 409s on membership numbers). `References.Of` now takes the suffix from the random end of the ID, for every reference built this way (Health and Life numbers, General policies and quotes, claim registration, billing accounts and invoices). 5,000 IDs give 5,000 distinct references (`ReferencesTests`).
- **Allocation:**
  - `billing.cfg_allocation_rules` (tolerance, overpayment handling) is not applied. A payment is allocated oldest-due first, never above the amount received. Anything left over stays unallocated on the payment.
  - The payments matching tolerance uses the lowest tolerance in force.
- **Premium tax:** taxes on invoices are not specified, so invoices carry tax 0.
- **Credit notes:**
  - Those whose reason needs approval: **Resolved by Ade's decision of 24 November 2026 (DE-010), as built.** The credit note is asked for, not issued: it waits as a credit note request (`billing.credit_note_request`, V0150) for a `CREDIT_NOTE` approval, decided by a second person within their authority's amount limits (FINANCE_MANAGER; Workflow enforces requester ≠ checker and the limits). The invoice isn't frozen while it waits: allocations go on. When granted, the credit note is issued for what the invoice still asks for, never more than was asked; if nothing is outstanding by then (paid or credited meanwhile), the request lapses and nothing is credited, since a credit then would be money owed back to the payer, which is a refund's. Rejected, expired or withdrawn, the request is cleared and nothing is credited. At request time it may ask for at most what the invoice then asks for. Reasons that don't need approval are issued at once, as before.
  - System credit notes record `approved_by` as the nil UUID.
- **Providers:**
  - **No real integrations:** none are specified. The `SIMULATOR` provider stands in for development and tests: an amount ending in .13 is rejected, .99 gets no answer (Unknown), and otherwise the payment is pending until an HMAC-signed callback.
  - **Provider called inside the transaction:** the provider is called within the payment's transaction, so a crash after sending and before commit leaves the payment Initiated. The idempotency key goes to the provider, which must deduplicate. An outbox for provider calls is the proper fix.
- **Payment timeouts:**
  - **Unknown after 24 hours:** a pending payment with no answer becomes Unknown after `Payments:Jobs:UnknownAfter` (default 24 hours, not specified). Unknown goes to a reconciliation exception and a person, never to success (PAY-005).
  - **Unmatched statement lines** become reconciliation exceptions too.
- **Payouts:** a payout with no PAY method in force for its currency was skipped and logged. **Resolved (ADR-022 decision 7, GAP-038):** it is parked, alerted and escalated on the money schedule, and retried when a payout method is published.
- **Transaction types:** Finance maps events to its own codes, for example PREMIUM_DUE, PAYMENT_RECEIVED and CLAIM_PAID (`TransactionTypes`). `finance.ref_transaction_types` is not yet checked against them.
- **Schedules:** open-ended premium schedules generate instalments one year ahead; how far ahead is not specified.
- **Claim payment above the remaining reserve:** a reserve can be lowered after a payment is released. If the payment then exceeds the remaining reserve when it completes, it is not recorded as a movement; it needs an exception queue.

### OQ-059 General domain: schema gaps and unspecified rules (Phase 4)
**Phase 4 review decisions (V0017):**
- **Policy period:** `period_end` is inclusive, with cover to the end of that day. Pro rata uses days from the effective date to the end date, both included, over the period's days. A renewal starts the day after the end and lasts the same whole months (or days). Tests cover the first day, the last day and a leap year.
- **Declined referral:** a referred quote can be declined with a reason. Referred → Declined is terminal, and the event is GeneralQuoteDeclined (domain-model.json updated).
- **Validation rules:** the expression language has bounded arithmetic, `year()` and `today()` (ADR-008). The catalogue's sample `year <= current_year + 1` works.
- **Cover start:** a product version sets `coverStartsOn`, ISSUE or FIRST_PAYMENT. With FIRST_PAYMENT the policy stays Issued, and nothing is covered, until Billing's InvoiceSettled for its first invoice. Cover then starts from that day.
- **Short-period refunds:** still refused until scales are configured.
- **Premium allocation:** proportional allocation stays, flagged under OQ-052.
- **Done in Phase 6 (ADR-015):** auto-renewal and renewal invitations (GEN-004), and the exposure snapshot job.

**Before the Phase 4 review:**

**Schema gaps, resolved by V0016:**
- **Quote versions:**
  - **Conflict:** V0001 has both `uq_quote_1 (quote_number, quote_version)` and `uq_quote_quote_number (quote_number)`. The second allows only one version. domain-model.json says "changes create a new version".
  - **Resolved:** the SQL contradicts itself, so V0016 drops the single-column constraint. A new version keeps the quote number.
  - **Draft quotes:** a draft is not rated yet, so its premium and rating request are nullable until it is rated (a CHECK).
- **Quoted risks and coverages:** QuotedRisk and QuotedCoverage have no tables, so V0016 adds `general.quote_risk` and `general.quote_coverage`. Both are insert-only, with RLS.
- **Claim number:** V0001 makes `general.claim.claim_number` NOT NULL, but the process allocates it at RegisterClaim, after the first notification. It is now null only while the claim is FIRST_NOTIFICATION (a CHECK).
- **Missing columns:** V0016 adds them for:
  - the settlement (amount, payee, reserve type, requester, approval);
  - the decision and its rationale (CLM-003, also a CHECK);
  - endorsement rating and approval;
  - cancellation history for reinstatement (one cancellation in effect at a time);
  - proposal declarations;
  - referral decisions;
  - how the policy is billed;
  - the repair estimate's loss assessment.
- **Status CHECKs:** added for quote, policy, proposal, referral, risk object and repair estimate.

**Rules not specified, built as stated and marked `TODO(spec)`:**
- **Rating:**
  - **Premium frequency:** the rating result is taken as the annual premium. `PremiumCalculated` carries no frequency.
  - **Coverage premiums:** rating gives one premium. It is spread over the coverages in proportion to their sums insured, with any rounding difference on the largest, so the policy premium equals the sum of the coverage premiums.
- **Instalments:** monthly and other instalments are the annual premium divided by the periods, rounded half up. The total may differ from the annual premium by a few cents.
- **Refund scale:** short-period refunds have no scale configured, so cancellations and endorsements with SHORT_PERIOD are refused.
- **Reinstatement:** permitted before the period ends. The product rules that permit it are not specified.
- **Reinstated billing:** a reinstated policy's schedule is not restarted by Billing, because no consumer of GeneralPolicyReinstated is specified.
- **Quote validity:** counts from issue (`cfg_quote_validity_periods`). With none configured, a quote is not issued.
- **Assessor panels:** the product's line is its `class` label, else its family. Panel parties are matched by party ID.
- **Settlement:**
  - the assessed amount less the excess, capped at the coverage's sum insured and its limits and sublimits;
  - valuation rules beyond that are not specified;
  - Workflow's approval authority is used (ADR-009), so `general.cfg_settlement_authority_limits` duplicates it and is not read.
- **Cancellation refund in Billing:**
  - credited against the policy's invoices, latest first, with the cancellation reason as the adjustment reason (else CANCELLATION);
  - a refund above what was invoiced is left for a refund request.
- **Documents at issue:** the policy schedule and certificate are generated, as the process names them; they are not configured. Endorsement documents come from the endorsement type's `documents` list.
- **Not run yet:**
  - **Renewal jobs:** auto-renewal and renewal invitations (`cfg_renewal_rules`).
  - **ProductVersionPublished:** "Refresh product availability". Availability is read live through `ISellableProducts`, so there is nothing to refresh.
  - **Exposure snapshot:** refreshed daily since Phase 6 (ADR-015).
  - **Commission and reinsurance:** built in Phase 6 (ADR-014, ADR-015).
- **Numbering:** quote and policy numbers are a prefix and an ID-based suffix, as in OQ-058.

### OQ-060 Health adjudication rules the specs do not define (Phase 5)
**Defined by the specs, and to be built as stated:**
- plans and options (benefit schedule, network);
- benefit schedules (limit, frequency, co-payment rule);
- co-payment rules (percent or amount, network status, cap);
- general and condition waiting periods, with exception categories;
- limit definitions (annual, lifetime or per event; per member or per family);
- provider register, contracts (provider, network, dates), tariff schedules (code, price, modifiers, dates) and network definitions (providers, plans);
- network restriction rules (not covered, co-payment, or covered at tariff);
- preauthorisation-required lists and validity periods;
- adjudication edit rules (condition, outcome, reason) and adjustment reasons;
- utilisation, high-cost and repeat-service rules;
- payment run calendars;
- fraud indicators;
- dependant types and age limits.

**Not defined, so claims cannot be adjudicated without inventing rules:**
1. **Benefit category of a claim line:** a line has a tariff code and a diagnosis. Nothing maps a tariff, procedure or service code to a benefit category. Without the category there is no limit, co-payment, waiting period or accumulator to apply.
2. **Which tariff applies:** `cfg_tariff_schedules` has no provider, contract, network or plan. With several contracts and networks, the price for a given provider and member is not determined. Contracts point to a terms document only.
3. **Tariff modifiers:** what a modifier such as AFTER_HOURS does to the price (a factor or an amount) is not defined.
4. **Allowed amount:**
   - is it the lesser of claimed and tariff?
   - what is the out-of-network price under "Covered at tariff", and under "Co-payment" (which tariff)?
   - is the member liable for the difference over tariff (the OVER_TARIFF wording suggests so)?
5. **Co-payment:**
   - the order of tariff, co-payment and limit;
   - whether the cap is per line, per claim, per event or per year;
   - "deductible" appears in the table name, but no deductible rule (annual, accumulating) is defined.
6. **Limits:**
   - is the benefit period a calendar year or the membership year?
   - how is a "per family" limit shared between the principal and dependants?
   - which limit applies when both the benefit schedule and `cfg_limit_definitions` set one?
7. **Exclusions:** `product.cfg_exclusion_library` has wording only. No diagnosis or procedure codes say what a claim line is excluded for.
8. **Condition-specific waiting periods:** no diagnosis codes say what a condition is.
9. **Preauthorisation:**
   - how a claim is matched to its preauthorisation (member, provider, procedure, dates within validity, amount tolerance);
   - what happens to a claim needing preauthorisation without one;
   - how much is reserved on the accumulator, and in which category.
10. **Edit rules:** the sample condition ("same member, provider, tariff and service date within 30 days") needs claim history, which the condition language cannot read. Which history facts edit rules may use is not defined.
11. **Member reimbursement claims (HLT-006):** whether they are priced at tariff and paid to the member, and with which co-payment.
12. **Schema gap (fixable):** `health.benefit_accumulator` has `used_amount` but no `reserved_amount`, though "used plus reserved never exceeds the limit". A migration will add it.

**Proposal while waiting:** build Health except adjudication, as the specs define:
- schemes, membership and dependants;
- eligibility enquiries;
- the benefit accumulator (reserve, consume, release, with optimistic locking);
- preauthorisation (clinical review, expiry) and claim submission and validation;
- utilisation and fraud cases;
- provider payment runs.

Adjudication, and the steps of "Health care to provider payment" that need it, wait for answers to items 1 to 9.

**Resolved (proposal, Phase 4 follow-ups item 3):** items 1 to 9 and 12 take the product owner's defaults, recorded in ADR-012 as proposed, pending business sign-off, each configurable (V0019: two new static tables and new columns). Worked examples per step are in `AdjudicationWorkedExamples`, labelled as engineering cases pending actuarial confirmation. Items 10 (edit rules read the line's own facts only; duplicates pend) and 11 (member reimbursement claims pend for a person, and are not paid by provider runs) stay open.

**Phase 5 review, item 5:**
- **Item 10, resolved:** edit rules may read the person's claim history within the rule's `window_days` (V0020), which supports EDIT-DUP-30 (ADR-012).
- **Item 11, kept open as a business decision, now configurable:** the plan's `member_claim_basis` (V0020). The default, REFERENCE_TARIFF, prices member claims at the reference tariff and pays the principal member's verified account through payment runs; exceptions pend. PEND sends them all to a person.

### OQ-061 Life and Health: smaller gaps found while building (Phase 5)
Each is built as shown and marked `TODO(spec)` in code; none changes an amount the specs define.
- **Life**
  - **Eligibility rule set per product:** the proposal accepts the outcome of any eligibility rule set evaluated for it and records its code and version (LIF-002); nothing links a product to the rule set it must pass.
  - **Authority by role:** underwriting decisions and claims are approved in Workflow within the delegation limits for LIFE_UNDERWRITING and LIFE_CLAIM; `life.cfg_claims_authority_limits` (by claim type) and the alteration types' authority roles are not applied.
  - **Alterations:** only alterations without cover or premium changes are applied (the servicing intermediary); others need re-rating (OQ-052) or re-underwriting.
  - **Arrears on reinstatement:** whether arrears from before the lapse must be paid is not specified; billing resumes from the reinstatement date.
  - **Missed premiums** are counted as invoiced instalments past their due date whose invoice is unpaid (Billing's IPolicyArrears). PaymentAllocated carries no policy, so a payment in grace is seen through InvoiceSettled.
  - **Loan disbursement** has no payment flow; **group scheme renewal** moves the renewal date by a year.
  - **Commission clawback and reinsurance cession:** built in Phase 6 (ADR-014, ADR-015).
- **Health**
  - **Eligibility response codes:** outcomes are recorded as ELIGIBLE, NOT_ELIGIBLE and NOT_FOUND; their mapping to the tenant's response codes is not specified.
  - **Contributions:** billed monthly to the payer named at enrolment, for scheme members (rate × members); the employer share split and individual members' contributions are not specified.
  - **Conditionally approved authorisations** have no transitions in domain-model.json, so they are not matched to claims.
  - **Utilisation rules** have free-text measures and are not evaluated; reviews open on high-cost thresholds and by people.
  - **Remittance advice documents** are not generated yet; **claim reversal recoveries** are raised as an event only.

**Resolved by the Phase 5 review, item 5 (22 October 2026), from existing static data:**
- **Life claim authority:** Workflow approves Life claims within `life.cfg_claims_authority_limits` for the claim's type, by the checker's roles (an `IApprovalAuthoritySource` for LIFE_CLAIM), instead of the delegation table. Maker and checker still differ.
- **Alteration authority:** an alteration is applied only by a user holding the alteration type's `authority_role` (`LIFE_AUTHORITY_MISSING` otherwise).
- **Health contribution split:** `employer_share` on the contribution rule. The employer's part per member (rounded to cents) is billed to the scheme sponsor's party (`mst_sponsor_register.party`) on its own schedule (source domain HEALTH_ER); the rest to the payer. A share without a sponsor party refuses the enrolment.
- **Eligibility responses:** each internal outcome (ELIGIBLE, NOT_ELIGIBLE, NOT_FOUND, WAITING_PERIOD) maps to the tenant's response code through `ref_eligibility_response_codes.outcome` (V0020); an outcome without a code refuses the enquiry. WAITING_PERIOD is a covered person in a general waiting period.
- **Product eligibility rule set:** `eligibility_ruleset_code` on product versions (V0020). A proposal records eligibility only from that rule set; a product version without one accepts none.
- **Edit rules with claim history:** see OQ-060 item 10.
- **Preauthorisation:** a conditional approval reserves benefit, can be matched to a claim (Utilised), expires or is cancelled, and becomes Approved when its conditions are met (ConfirmConditionsMet; domain-model.json updated).
- **Remittance advice:** Documents generates one per remittance on ProviderPaymentRunReleased, from the template of the remittance advice format in force (first by sort order, then code); Health attaches the document to the remittance. Releasing a run needs a format in force.

**Kept open as business decisions, now configurable:**
- **Arrears on reinstatement:** the product version's `reinstatement_arrears` (V0020): NONE (default) reinstates without them; REQUIRED refuses reinstatement while instalments are overdue (Billing's arrears).
- **Member reimbursement:** see OQ-060 item 11.

**Still open:** utilisation rule measures, claim reversal recoveries, alterations that change cover or premium (OQ-052), loan disbursement, group scheme renewal term, the monthly billing frequency code and individual members' contributions.

### OQ-062 Commission: what the specs do not define (Phase 6)
**Accepted to build (23 October 2026), pending business sign-off:** ADR-014. Deviations: commission is payable when the invoice is paid in full (not on each PaymentAllocated); a paid entitlement is not clawed back (domain-model.json gives Paid no transition). Still open: tax on commission, overriding commission.

**Decided (Ade, 24 November 2026): nil and negative statements, and a failed statement payout (DE-008). Built in V0152:**
- **Nil.** A statement approved with a net of exactly zero is `ClosedNil`: no payout. Its payable entitlements are paid (settled by it) and what it took of B-009 recoveries and carried amounts is absorbed at once.
- **Negative.** A statement approved with a negative net is `CarriedForward` on the business date of the grant (`carriedOn`), carrying the negative net as a positive `carriedAmount`. Its payable entitlements are settled by it (Paid) and its clawbacks stay recovered on it, so neither is counted again. Each later statement of the intermediary in the currency takes what its commission covers of the carried statements, oldest first, as its opening line (`openingAmount`, before B-009 recoveries), and never goes below zero for it; the rest stays carried with its own `carriedOn`. What a later statement takes is held while it waits (`carryOnStatementId`), released if it is rejected or prepared again, and absorbed (`carrySettledAmount`) once it is paid or closed. All of it absorbed, the carried statement is `SettledByCarryForward`, a state of its own (chosen over a settled marker on `CarriedForward`, so a status filter tells what is still owed).
- **Invoice.** `POST /distribution/statements/{id}/invoice-clawback` (function DISTRIBUTION_INVOICE_STATEMENT_CLAWBACK, permission `commission_statement.update`) with the statement's `reference` (intermediary/period, e.g. `BRK-1/2026-10`) typed and a reason asks for COMMISSION_CLAWBACK_INVOICE (FINANCE_MANAGER) for `carriedAmount − carrySettledAmount`. Allowed only when the intermediary is `TERMINATED` in the register, or the amount has been carried for at least N days; not while a later statement awaiting approval or payment takes part of it (409 `STATEMENT_CARRY_ON_STATEMENT`). Granted, the statement is `Invoiced` (`invoicedOn`, `invoicedAmount`), no later statement takes it, and `commission.CommissionClawbackInvoiceRequested` asks Billing to invoice the intermediary's party (source domain `DIST_CLAW`, ten characters because `premium_schedule.source_domain` is varchar(10); the statement's ID as the reference), as Health's recoveries are. Rejected, expired or withdrawn, it stays carried. While the invoice waits, no new statement takes the amount.
- **N.** `clawback_invoice_after_days` on `commission.cfg_broker_change_settings`, default 90 with no row or no value. That table is already the tenant's commission setting (Tier 1, maker-checker, FIN owner), so the setting needs no new table, endpoints, functions or role changes; its entity keeps the name "Broker change settings" and its comment says it holds both.
- **Lists.** `GET /distribution/statements?status=CarriedForward` lists the carried statements; `invoiceDue=true` only those carried for at least N days with nothing awaiting approval. `carriedDays` gives the age to the business date.
- **Failed payout (DE-008).** `PaymentFailed` for a statement's commission payout makes it `PaymentFailed` with `failedPaymentRef`. `POST /distribution/statements/{id}/retry-payout` (DISTRIBUTION_RETRY_STATEMENT_PAYOUT) with that `paymentRef` typed asks for PAYOUT_RETRY for the net amount; granted, the statement is `Approved` again with the next `payoutAttempt` and raises `PayoutRequested` (purpose COMMISSION, not gated, as the first payout); rejected, it stays `PaymentFailed`.
- **Earlier data.** V0152 moves statements already Approved with a net of zero or less to `ClosedNil` or `CarriedForward` (carried on their last update date) and pays their payable entitlements.
- **Still open (TODO(spec)):** the collection method for an intermediary's party with no open billing account (the invoice parks until one exists); a terminated intermediary's statements in `invoiceDue` (it lists by age only); Finance posts Billing's `DIST_CLAW` invoices as premium due unless it skips them as it does `HEALTH_REC`.

**Defined:** intermediaries (register, hierarchy, product permissions), commission plans (code, basis PREMIUM / POLICY_COUNT / FIXED, rate, a free-text clawback rule), statement templates; entitlements record the plan version and source transaction (DST-002, DST-003); statements are approved before payment (DST-004); accrual on InvoiceIssued, payable on PaymentAllocated, clawback on GeneralPolicyCancelled and LifePolicyLapsed.

**Not defined, and the proposal (configurable, pending business sign-off):**
1. **Which plan applies.** Nothing links a plan to an intermediary or product. *Proposal:* a `plan_code` column on `cfg_intermediary_product_permissions` (intermediary × product → plan), via a migration.
2. **Whose commission an invoice earns.** InvoiceIssued carries the policy but not its intermediary. *Proposal:* General and Life expose a public query (the policy's intermediary code, product, line); Health memberships earn none.
3. **Basis.** *Proposal:* PREMIUM = the invoice's net amount (excluding tax) × rate %; FIXED = the rate as an amount per invoice; POLICY_COUNT = the rate as an amount on a policy's first invoice only. Rounded half away from zero to cents. The plan version in force on the invoice's issue date applies.
4. **When it is payable.** *Proposal:* when the invoice is fully paid (InvoiceSettled), not on each partial allocation.
5. **Clawback rule** (free text). *Proposal:* codes NONE or UNEARNED (default). UNEARNED claws back, in full, each entitlement on the policy whose invoice falls due on or after the cancellation or lapse date, whether accrued, payable or paid; a paid one is recovered on the next statement as a negative line.
6. **Statement tax.** `commission_statement.tax_amount` has no rule. *Proposal:* 0 until a tax rule is configured (TODO).
7. **Payee.** The register has no party or bank account. *Proposal:* a `party_id` column on `mst_intermediary_register`; statements are paid to that party's verified account (ADR-013) through Payments, after a second person approves the statement in Workflow (COMMISSION_STATEMENT, within delegation authority).
8. **Overriding commission** on the hierarchy has no rate. *Proposal:* not calculated (TODO).
9. **Intermediary lifecycle.** The intermediary is Tier 1 static data. *Proposal:* Appoint, Grant, Suspend, Reinstate and Terminate are register and permission changes through static data maker-checker; Distribution checks transitions (Appointed ↔ Suspended, either → Terminated), raises IntermediarySuspended when a suspension takes effect, and General and Life refuse new business through a suspended intermediary or one without a current permission for the product (DST-001).

### OQ-063 Reinsurance: what the specs do not define (Phase 6)
**Accepted to build (23 October 2026), pending business sign-off:** ADR-015. Still open: stop loss, probable maximum loss, Health cessions, a transaction type for a decrease in ceded premium, bordereaux as documents.

**Defined:** reinsurers, treaties (type QUOTA_SHARE / SURPLUS / EXCESS_OF_LOSS / STOP_LOSS, retention as text, capacity, period, participants), cession rules (treaty, products, allocation basis), facultative arrangements, bordereau layouts; cessions are reproducible (REI-002) and linked (REI-001); recoveries are traceable and reconcilable (REI-003); one bordereau per treaty and period.

**Not defined, and the proposal:**
1. **Treaty arithmetic.** *Proposal:*
   - QUOTA_SHARE: `retention` is the retained percent ("30"); ceded sum insured = sum insured × (100 − retention) %, at most `capacity`.
   - SURPLUS: `retention` is an amount; ceded sum insured = min(max(sum insured − retention, 0), capacity).
   - Ceded premium = premium × ceded sum insured / sum insured (allocation basis SUM_INSURED); PREMIUM basis applies the same share to premium directly; PROBABLE_MAXIMUM_LOSS is not supported (no PML data).
   - EXCESS_OF_LOSS: no cession; per claim, recoverable = min(max(paid − retention, 0), capacity).
   - STOP_LOSS: not supported (aggregate loss ratio not defined).
   - Facultative arrangements: when a policy's risk reference matches, the arrangement's share is ceded instead of the treaty.
2. **Sum insured and policy on events.** GeneralPolicyIssued has no sum insured and GeneralClaimSettled no policy. *Proposal:* add them (optional fields, compatible).
3. **Recovery.** *Proposal:* proportional treaties recover paid × ceded share of the latest cession for the claim's policy; Health claims are not ceded until a treaty names Health products.
4. **Billing and settling recoveries.** *Proposal:* BillRecovery posts the recoverable to Finance and sends it through a reinsurer adapter (stub); SettleRecovery records the amount received; the difference stays visible for reconciliation.
5. **Bordereau output.** *Proposal:* a CSV of the layout's fields over the cessions (or recoveries) in the period, stored as a document; SendBordereau goes through the reinsurer adapter (stub); AgreeBordereau records the reinsurer's agreement.
6. **Finance.** *Proposal:* new transaction types for ceded premium and reinsurance recoverable, posted through PostBusinessEvent like the others; their posting rules are static data.

### OQ-064 Compliance and reporting: what the specs do not define (Phase 6)
**Accepted to build (23 October 2026), pending business sign-off:** ADR-015. Still open: metric formulas (a metric is the sum of its source measure), returns and report results as documents.

1. **Return content.** `field_mapping` (jsonb) has no defined form. *Proposal:* `{"field": "account:<code>"}` takes the account's period balance from Finance's trial balance; `"metric:<code>"` takes an analytics projection total. The return is generated as a document.
2. **When.** *Proposal:* PrepareReturn on a final AccountingPeriodClosed for each return definition whose frequency ends with that period (monthly every month, quarterly at quarter end, annual at year end).
3. **Approval.** *Proposal:* ReviewReturn and ApproveReturn need the compliance permissions; the approver differs from the reviewer and the preparer. SubmitReturn goes through a regulator adapter (stub); its answer moves the return to Accepted or Rejected; a rejected return is corrected back to Prepared.
4. **Report runs.** *Proposal:* the catalogue's roles decide who may run a report; a run stores its result as a document; export only where `export_allowed`.

### OQ-065 Analytics: what the specs do not define (Phase 6)
**Accepted to build (23 October 2026), pending business sign-off:** ADR-015. Still open: Health projections, currencies in the projection keys, cause codes on claim events.

1. **Dimensions.** `fact_written_premium` has channel and branch; no event carries either. *Proposal:* channel = INTERMEDIARY when the policy has an intermediary, otherwise DIRECT; branch = ALL until branches exist.
2. **Measures.** *Proposal:* written premium = annual premium at issue, plus endorsement deltas, less cancellation refunds, by the transaction date; claims incurred = paid plus the change in outstanding reserve, by month and cause code (UNKNOWN when none).
3. **Rebuild.** Inboxes do not keep payloads, so there is nothing to rebuild from. *Proposal:* Analytics keeps its own log of the events it consumes (a new table), and a rebuild clears the facts and replays that log.

### OQ-066 Integration, General renewal and exposure: smaller gaps (Phase 6)
**Accepted to build (23 October 2026), pending business sign-off:** ADR-015. Still open: the production secret store and transport, replaying a failed webhook (Failed has no transition in domain-model.json), the exposure snapshot's currency.

**Phase 7:** replaying a `webhook:` dead letter used to deserialise the webhook body as an event envelope and publish it, which delivered nothing useful. It is now refused (409 `INVALID_STATE_TRANSITION`), and such a dead letter can only be discarded. *Proposal:* a replay of a failed webhook makes its delivery Pending again with its attempts reset (a new transition, Failed → Pending on ReplayMessage); the one-delivery-per-subscription-and-event constraint stays.

1. **Webhooks.** *Proposal:* deliver the subscribed event types to the endpoint, signed with HMAC-SHA256 using the key named by `signing_key_ref` (resolved by a secret store stub); retry by the subscription's retry and dead-letter policy (exponential or fixed back-off); when retries are exhausted the delivery is Failed and dead-lettered.
2. **Partner adapters.** Interfaces with stub implementations (reinsurer, regulator, general ledger), each call recorded in `integration.external_call_log`.
3. **Renewal job (GEN-004).** *Proposal:* `notice_days` before the period end, a renewal invitation document (`invitation_template`); at the period end, an `auto_renew` policy without `re_rating` is renewed (RenewPolicy); one that needs re-rating gets an invitation only.
4. **Exposure snapshot.** *Proposal:* a daily job sums the sum insured of in-force policies' risk objects by `risk_zone` (UNKNOWN when empty) and covered peril, as at the day.

### OQ-067 The first administrator of a new tenant (Phase 7)
- **Sources:** TEN-008 and OQ-029 (onboarding step ORGANISATION_AND_ACCESS); OQ-031 (the operator bootstrap).
- **Gap:** ProvisionUser and AssignRole act in the caller's own tenant, and a new tenant has no users, so nothing in the API can create its first administrator. The operator bootstrap covers only the operator tenant. Found while writing the tenants runbook.
- **Current state:** not built. The runbook says an owner inserts the first administrator as `operator.sql` does, as a recorded change.
- **Proposal:** a platform command, `ProvisionTenantAdministrator`, for the platform operator only, allowed while the tenant is Onboarding. It creates the tenant's first user and a TENANT_ADMIN role assignment, approved by a second platform administrator in Workflow (SRS-002), and completes the ORGANISATION_AND_ACCESS step.
- **Built (Wave 0, GAP-019, pending business sign-off):** `POST /api/v1/identity/tenant-administrators` and V0026. Choices made in building it:
  - Roles are tenant-scoped static data, so a new tenant has no `TENANT_ADMIN` role. The request carries the role's permissions, and the approval creates the role definition in force with them. No requirement fixes the list.
  - The tenant must have no users yet.
  - On approval, the new tenant's rows are written in the inbox transaction with row-level security switched to that tenant for that block only (`ModuleDbContext.WithinTenant`, operator callers only, in Identity and Tenancy).
  - `assigned_by` is the new user itself, as in the operator bootstrap, because the schema requires a user of the same tenant. The requester is on the request, and the checker is `approved_by`.
  - The administrator acts once the tenant is Active, like all its users.
  - Keycloak: the user is created in Keycloak first, by a Keycloak administrator, with `tenant_id`; the request names its `sub`. INSYS does not call the Keycloak admin API.

### OQ-068 Languages and localisation (Phase 8, Workstream B)
- **Sources:** SRS §1.3. Static data: `tenant.cfg_locale_defaults.languages`, `refdata.ref_languages`, `channel.ref_ui_label_and_translation_bundles`, `labels` on every static data table, and template and assignment languages. Also `party.individual.preferred_language`.
- **Gap:** no requirement says which language is a tenant's default, what `labels` holds, where API message texts are translated, or how a document's language is chosen.
- **Proposal (built, pending business sign-off):** `docs/specs/addenda/localisation.md`.
  - The first configured language is the default.
  - `Accept-Language` is honoured when the tenant supports the language. Otherwise the tenant default applies, then English.
  - `labels` is `{language: text}`, and reads return `displayLabel` and `displayLabelLanguage`.
  - ProblemDetails titles (and details, where translated) come from the UI label bundles keyed by the error code's `message_key`, and the code stays unchanged.
  - Responses carry `Content-Language`.
  - Documents are in the party's language, then the tenant default, then English.
  - `PUT /api/v1/party/parties/{id}/preferred-language` sets an individual's preferred language.

### OQ-069 Database connection capacity (Phase 8, 23 October 2026)
- **Sources:** ADR-001 (one database role per module), ADR-006 (one API instance until permission evictions are shared), ADR-016 (RDS for PostgreSQL in af-south-1) and ADR-020 (load testing before go-live).
- **What the code does:**
  - Each API instance opens one Npgsql pool per module role, plus one for `insys_api`. That is **23 pools** (`db/roles/module_roles.csv`), and each is built from `ConnectionStrings:<module>` or the shared template.
  - Npgsql's default `Maximum Pool Size` is 100, so one instance can open up to **2,300 connections**. Normal traffic opens far fewer: a request uses one or two modules' pools, and connections idle out after 300 s.
  - The tests use 10 per pool.
- **RDS limit:** Huawei's RDS for PostgreSQL FAQ gives the default `max_connections` as min((memory − shared_buffers) / 16 MB, 5,000).

  | Memory | Default `max_connections` |
  |---|---|
  | 8 GB | 384 |
  | 16 GB | 768 |
  | 32 GB | 1,536 |
  | 64 GB | 3,072 |

  A few of these are reserved for the superuser and RDS's own agents. RDS for PostgreSQL has **no managed database proxy**; Huawei documents client-driver read/write splitting instead.
- **Worst case against the limit:**

  | API instances | Default pools (100 each) | Proposed pools (below) |
  |---|---|---|
  | 1 (today, ADR-006) | 2,300 | about 230 |
  | 2 | 4,600 | about 460 |
  | 4 | 9,200 | about 920 |

  The migration runner and the background jobs share these pools; the jobs run in the same process.
- **Proposal, to be confirmed by load testing (ADR-020):**
  1. Set `Maximum Pool Size` explicitly in each module's connection string:
     - 20 for the hot paths: `insys_api`, `insys_iam`, `insys_payment`, `insys_billing`, `insys_rating`, `insys_health`, `insys_general` and `insys_integration`;
     - 5 for the rest.

     That is about 230 per instance. Keep `Connection Idle Lifetime` at 300 s or less.
  2. **Size RDS for 2× the planned peak.** A 32 GB instance (1,536) holds four instances with the proposed pools and leaves headroom for replicas, maintenance and the migration runner.
  3. **Add PgBouncer** (transaction pooling, on CCE) only if load testing needs more instances or smaller RDS.
     - It works with this design: the tenant is set with `set_config(..., true)`, which lasts only for the transaction.
     - Npgsql needs `No Reset On Close=true`, and prepared statements must stay off or use PgBouncer 1.21's prepared-statement support.
  4. **Alert** when connections pass 80% of `max_connections`, using RDS metrics in Cloud Eye.
- **Starting assumption (23 October 2026, pending load testing): three API instances.** There are two options for the hosting decision. Sizes are `Maximum Pool Size` per module role, set in each role's connection string.

  | Roles | Option A: about 120 per instance | Option B: about 230 per instance |
  |---|---|---|
  | Hot: `insys_api`, `insys_iam`, `insys_payment`, `insys_billing`, `insys_rating`, `insys_health`, `insys_general`, `insys_integration` (8) | 8 each = 64 | 15 each = 120 |
  | Medium: `insys_party`, `insys_product`, `insys_claims`, `insys_life`, `insys_finance`, `insys_workflow`, `insys_document` (7) | 4 each = 28 | 8 each = 56 |
  | Low: `insys_sdm`, `insys_rules`, `insys_commission`, `insys_reinsurance`, `insys_reporting`, `insys_analytics`, `insys_tenant`, `insys_audit` (8) | 3 each = 24 | 7 each = 56 |
  | **Per instance** | **116** | **232** |
  | **Three instances** | **348** | **696** |
  | RDS class and default `max_connections` | 16 GB, 768 | 32 GB, 1,536 |
  | Share of the limit used | 45% | 45% |

  - Both leave the same share of the limit free, for a fourth instance during a rolling deployment, the migration runner, RDS agents and read replicas.
  - **Option A** is cheaper. Under a burst, requests wait for a pooled connection; Npgsql waits up to its 15-second `Timeout`, then fails with an error. Load testing must check the hot pools under peak.
  - **Option B** doubles every pool and the RDS class, at higher cost.
  - Either option needs ADR-006's single-instance guard lifted first: permission evictions must be shared between instances.
- **Starting assumption, recorded 23 October 2026: option A.** Three API instances, about 116 connections per instance (the option A pool sizes), on the RDS 16 GB class (768 connections). To be revisited after load testing (ADR-020).
- **Sources:**
  - [Maximum number of connections, RDS for PostgreSQL FAQ](https://support.huaweicloud.com/intl/en-us/rds-pg_faq/rds_faq_0055.html)
  - [Read/write splitting for RDS for PostgreSQL](https://support.huaweicloud.com/intl/en-us/rds-pg_faq/rds_faq_0017.html)
- **Built (Wave 0, GAP-039, 23 October 2026):**
  - The option A pool sizes are the defaults (`DatabasePools`, 116 per instance).
  - A startup guard checks them against `Database:MaxConnections` (less `Database:Reserve`, divided by `Database:Instances`).
  - A busy pool or database answers 503 `DATABASE_BUSY`.
  - The arithmetic is in `docs/runbooks/deployment.md`.

### OQ-070 Document content purposes (Phase 8 Wave 0, front-end request 14, GAP-026)
- **Sources:** DOC-001, DOC-003 (access to sensitive documents is auditable), DOC-004.
- **Gap:** reading a sensitive document's content needs a `purpose`, which the access log records. No requirement and no static data table lists the allowed purposes, so it is free text (at most 60 characters). The front end asks for an enumeration.
- **Current state:** free text. The OpenAPI says so.
- **Proposal (pending business sign-off):** a tenant static data list of document access purposes, which `ReadDocumentContent` validates against. Its codes are a business decision, so none are invented here.

### OQ-071 A rules dry run (Phase 8 Wave 0, front-end request 16, GAP-028)
- **Sources:** PRD-005 (simulation and test cases before publication), CLM-003 and LIF-002 (decisions traceable).
- **Gap:** every rule evaluation records a decision. Rating has `simulate`, which records nothing; Rules has no equivalent, so testing a rule set leaves recorded decisions.
- **Current state:** recording every evaluation is intended for decisions made in business processes.
- **Proposal:** `POST /api/v1/rules/decisions/simulate`, which evaluates without recording, for authoring and product simulation. It belongs with the product configuration work, not Wave 0, because the front end can already test through recorded evaluations.

### OQ-072 Escalating a parked event delivery (Phase 8 Wave 0, ADR-022)
- **Sources:** INT-006 (controlled retry, monitoring and recovery); WFL (tasks and SLAs).
- **Gap:** ADR-022 parks a delivery whose tenant configuration is missing, instead of dead-lettering it. Nothing sets how long it may stay parked before someone must act, or who that is. `integration.cfg_retry_and_dead_letter_policies` governs retries (attempts, back-off, delays), not parking.
- **Proposal (pending business sign-off):** escalate after 1 business day by the tenant's business calendar, overridable per tenant, with a Workflow task in the tenant's operations queue.
- **Decided (23 October 2026, Ade):** configured per tenant, with these defaults. Every park alerts platform operations at once and is listed per tenant. Money consumers: a Workflow task to the tenant's configuration-owner role after 4 business hours, then the tenant administrator and the platform operator after 1 business day. Other consumers: after 1 business day, then 3. Business hours come from the tenant's calendar in `workflow.ref_business_calendars`, else Monday to Friday 08:00 to 17:00 in the tenant's time zone. A parked event is never dropped or dead-lettered automatically: discarding one is manual, needs a reason and is audited. **Closed:** ADR-022 decision 6.

### OQ-073 Retention of the party search access log (Phase 8 Wave 0, GAP-022)
- **Sources:** PTY-003, PTY-005 (authorised purposes, privacy); IAM-006 (audit); OQ-054 (party retention, open).
- **What exists:**
  - Static data has `audit.cfg_audit_retention_policies`: a period per event class (`Security`, `Financial`, `Operational`) and jurisdiction. Its values are tenant configuration, and none are defined.
  - `document.cfg_retention_schedules` covers documents only.
  - Nothing enforces audit retention yet.
- **Gap:** `party.party_search_log` records who searched for parties, with which filters. Neither the SRS nor static data gives it a period or says which retention class it belongs to.
- **Current state:**
  - Kept indefinitely, and nothing is deleted.
  - Readable only through `GET /api/v1/party/search-log`, which needs `audit_event.read` (the audit roles).
  - Insert-only for the Party module's database role.
- **Options:**
  - (a) Treat it as a `Security` audit record, retained by that class's period for the tenant's jurisdiction.
  - (b) Give it a retention period of its own in static data.

  Either is a business decision. It belongs with OQ-054's party retention.
- **Decided (23 October 2026, Ade):** the `Security` class, configured per tenant in `audit.cfg_audit_retention_policies`. Full entries are kept for 12 months. After that the plain-text name filter is removed, keeping who, when, the filter types, the identifier hash and the result count. Entries are deleted 5 years after the search date, and a legal hold overrides deletion. **Basis:** aligned with the FICA s23 and LTIA PPR rule 16.4(b) five-year minimums, and POPIA s14 minimisation; compliance to confirm before go-live. Built as the party search log retention job (`SearchLogRetentionJob`, daily; V0030 holds and the owner-run minimise and purge functions; `POST /api/v1/party/search-log/holds`). General retention, OQ-054, is still open. **Closed.**

### OQ-074 Product and organisation scopes on permissions (Phase 8 Wave 0, F103)
- **Sources:** SRS-003; `tenant.mst_organisation_structure`; `scope_products` and `scope_branches` on roles and role assignments.
- **Gap:**
  - No transactional record carries a branch or organisation.
  - The specifications do not say how a record gets one, whether a scope covers the nodes below it, how scopes apply to reads, or what a transaction category is.
  - Product scopes are stored and shown on `/identity/me`, but not enforced: a product-scoped role gives its permissions for every product.
- **Proposal (pending business sign-off):** `docs/specs/addenda/access-scopes.md`. Not built until approved, because it changes every domain module's repositories and adds a column to each scoped record.
- **Resolved (23 October 2026):** `docs/specs/addenda/access-scopes.md` is signed off, and its build is planned (Wave 0b). Until enforcement is merged, role assignments with product or organisation scopes are refused (`SCOPES_NOT_ENFORCED`), existing ones are listed for review, and `/identity/me` marks scopes as not enforced. **Closed.**

### OQ-075 Channel transaction permissions (Phase 8 Wave 0, F005)
- **Sources:** static data `channel.cfg_channel_definitions` and `channel.cfg_channel_transaction_permissions`; domain model (a Life proposal's product on its channel).
- **Gap:** no code reads either table. The specifications do not say how a request's channel is known (a channel in the body cannot be trusted), what a `transaction_type` is, or what `requires_approval` means where a command has no approval flow.
- **Proposal (pending business sign-off):** `docs/specs/addenda/channel-permissions.md`. The channel comes from the token's OAuth client, which needs a new `client_ids` field. Transaction types are permission codes. It is enforced on domain commands. Not built until approved.
- **Resolved (23 October 2026):** `docs/specs/addenda/channel-permissions.md` is signed off, and its build is planned (Wave 0b). **Closed.**

### OQ-076 Aggregation and risk limits (Phase 8 Wave 0, F062)
- **Sources:** static data `general.cfg_aggregation_zones_and_limits` and `general.cfg_aggregate_limit_definitions`; GEN-008; the exposure snapshot (ADR-015).
- **Gap:** no code reads either table. Undefined:
  - whether exceeding a zone limit blocks, refers or only alerts;
  - from what level to alert;
  - how claims aggregates reinstate.
- **Proposal (pending business sign-off):** `docs/specs/addenda/aggregation-limits.md`:
  - quotes over a zone limit are referred to an underwriter;
  - endorsements over it need approval;
  - an alert level is set once it is chosen;
  - settlement stops at the claims aggregate, with reinstatement as proposed there.

  Not built until approved.
- **Resolved (23 October 2026):** `docs/specs/addenda/aggregation-limits.md` is signed off, and its build is planned (Wave 0b). The alert level (`Aggregation:AlertAt`) and the automatic reinstatement rule stay unset until they are chosen. **Closed.**

### OQ-077 How a payment provider authenticates its callbacks (Phase 8 Wave 0, F5 finding 2, GAP-035)
- **Sources:** PAY-003, PAY-005, TEN-002; ADR-017 (confidential clients for service integrations).
- **Gap:** the callback endpoint needs a user's bearer token as well as the body's HMAC signature. A provider cannot hold a user token, the signing secret is one per provider for every tenant, and nothing stops a replay. The specifications do not say how a provider authenticates.
- **Proposal (pending sign-off):** ADR-023. OAuth 2.0 client credentials, one Keycloak client per tenant and provider, whose service account is an IAM service identity holding only `payment_callback.create`; the signature stays mandatory, keyed per tenant and provider from the secret store, over a timestamp checked to 5 minutes; a WAF allow-list as defence in depth. Not built until approved.
- **Resolved (23 October 2026):** approved with a change, and ADR-023 is revised (revision 2). The main mechanism is a callback address per tenant and provider holding an unguessable endpoint key, mapped server side to the tenant and provider. The tenant is set only from that key plus a valid HMAC signature keyed to that tenant and provider. The signature covers a timestamp (tolerance window) and the callback's ID (repeats refused). There is no user bearer token. Client credentials are an optional extra. Keys and secrets are rotatable, encrypted (DEW) and never logged. The firewall allow-list stays as a second layer. **Closed.**

### OQ-078 Business use of the operator tenant (Phase 8 Wave 0, F5 finding 3)
- **Sources:** TEN-001, TEN-002, TEN-007; ADR-003, ADR-017.
- **Gap:** nothing stops a user of the operator tenant with business permissions from creating parties, policies, claims or payments there. The specifications do not say whether the operator tenant may hold business data.
- **Proposal (pending sign-off):** ADR-024. Business modules refuse the operator tenant with 403 `OPERATOR_TENANT_NOT_BUSINESS`, reads as well as changes, through one endpoint filter per business module checked by a sweep test; Tenancy, Identity, Static data, Audit, Integration and Workflow stay open to it. Not built until approved.
- **Resolved (23 October 2026):** ADR-024 is signed off. It is built in Wave 0 batch 5 and merged only after the front end's live tests have moved to a business tenant. **Closed.**

### OQ-079 Setting a Life death claim's reserve at registration (Phase 8 Wave 0)
- **Sources:**
  - CLM-004 (reserves as financial movements);
  - GEN-006 lists reserves among General claim steps;
  - LIF-006 and LIF-008 (Life claims);
  - the database specification ("running reserve = sum of movements").
- **What the code does:**
  - a Life claim's payment instruction is released only within the claim's Claims Framework reserve (`RESERVE_BELOW_ZERO`);
  - nothing sets that reserve: a person sets it through `/claims/claims/{claimNumber}/reserves`.
- **Gap:** the specifications do not say whether a Life death claim's reserve should be set automatically at registration from the sum assured (or the benefit's amount), or set by an assessor.
- **Options:**
  1. **Automatic at registration:** the reserve is set from the death benefit's sum assured on the policy, by benefit, with a reserve type from static data.
  2. **Automatic at assessment:** set from the assessed amount.
  3. **Manual, as today:** documented as a step before payment. A refused release is now held with its reason and a task to the claims role, so it no longer stops silently.
- **Not built** until decided.
- **Resolved (24 October 2026, decided by Ade):**
  - **The rule:** a Life lump-sum claim (death, and disability where the benefit is a fixed sum) gets its initial reserve automatically at registration, equal to the sum assured of each claimed cover. The assessor adjusts it with a reason, under the existing Claims Framework reserve rules.
  - **Built:**
    - lump sum means the benefit type's `payout_type` is `LUMP_SUM` in `life.ref_life_benefit_types`;
    - the claimed covers are the insured life's benefits of that type in force on the event date;
    - the reserve type is `Life:Claims:InitialReserveType`, `INDEMNITY` by default;
    - the reserve is set through the Claims Framework at registration, once (a repeat registration leaves it);
    - every reserve move now needs a reason (`ClaimsMoveReserve`), which the audit trail records.
  - **Note:** the Claims Framework has no reserve authority limit today: the authority rules apply when a payment is approved and released, not when a reserve moves. Any reserve limit by role is a requirement to add.
  - **Closed.**

### OQ-080 What a product scope means for Health records (Phase 8 Wave 0b, F103)
- **Sources:**
  - SRS-003 (access by product and organisation);
  - `docs/specs/addenda/access-scopes.md` §1: "memberships and medical claims (Health, by the scheme's product)".
- **What the code and schema have:**
  - a Health scheme (`health.scheme`) has a sponsor and no product;
  - a membership has a plan and option (`health.cfg_plan_definitions`), not a Product Factory product. Health never calls the Product Factory's sellable products.
- **Gap:** "the scheme's product" does not exist, so a product scope (`scope_products`, which holds Product Factory product codes) has nothing to match on a Health record.
- **Options:**
  1. **A plan is the product for Health:** a product scope lists plan codes, matched against the membership's plan (and a medical claim's or preauthorisation's membership).
  2. **Link plans to products:** a `product_code` on `health.cfg_plan_definitions`, and scope by that product.
  3. **Health is organisation-scoped only:** a grant restricted to products never covers a Health record.
- **Built meanwhile (fail safe):** Health records are scoped by organisation node. A grant restricted to products does not cover them, because a record with no product is outside any product scope. A grant with no product scope is unaffected.
- **Decision (24 October 2026, Ade):** keep the fail-safe for now. An addendum linking each Health plan to a Product Factory product of domain Health is proposed for sign-off (`docs/specs/addenda/health-plan-products.md`, on the next batch's branch). Not built until signed off.
- **Signed off (24 October 2026, Ade):** `docs/specs/addenda/health-plan-products.md`. Planned in Wave 0b after F062. The fail-safe stays until it is merged; then this question is closed.
- **Built (Wave 0b batch 4):**
  - plan options name their product, and enrolment needs it on sale;
  - memberships and what follows them carry it;
  - plans without one stay fail-safe and are listed on `/health`.

  **Closed** (merged, `537f4cb`, 24 October 2026).

### OQ-081 Two scope rules the access-scopes addendum leaves open (Phase 8 Wave 0b, F103)
- **Source:** `docs/specs/addenda/access-scopes.md` §1 and §4.
- **1. Billing accounts.**
  - **The addendum:** it scopes "billing accounts and invoices for a policy" by the policy's product.
  - **The gap:** an account belongs to a payer and can bill several policies, of different products and nodes.
  - **Built:**
    - an invoice is scoped by its own policy's product and node;
    - an account, and its refunds, are in scope when **any** of its schedules is;
    - the account's invoice list shows only the invoices in scope;
    - a schedule created by hand has no product or node, so it is outside every restricted scope.
  - **Alternatives:**
    - in scope only when **all** of its schedules are;
    - accounts not scoped, like parties.
- **2. Approvals.**
  - **The addendum:** "a checker must have the permission in scope for the record".
  - **The gap:** it does not say which permission.
  - **Built:**
    - the checker's scope for the approval permission they use (`approval.read` to see it, `approval.approve` to decide it) must cover the record's product and node;
    - Workflow records them when the approval is requested, from the module that owns the record.
  - **Alternative:** the scope of the record's own permission, for example `claim_payment.release` for a payment instruction.
- **Confirm or change.** Either change is local to Billing's repository or Workflow's decision.
- **Resolved (24 October 2026, decided by Ade):**
  - **Approvals:** confirmed as built. A checker must be in scope for the approval they decide.
  - **Billing accounts:** confirmed, with a condition: a user never sees another branch's or product's figures through a shared account.
  - **Built for the condition:**
    - a caller who covers only part of an account sees only its schedules in scope;
    - the account-level arrears are left out, and the view says `partlyInScope`;
    - the account's invoice list shows only invoices in scope;
    - account-wide operations need the whole account in scope (ageing, closing, issuing due invoices, refunds, new schedules), else 403 `OUT_OF_SCOPE`;
    - a refund is seen only by a caller covering the whole account;
    - payments against an invoice, an account or a refund are shown only when the caller covers all of that record (`IBusinessRecordScopes`).
  - **Tested** with one account billing policies in two branches.
  - **Closed.**


### OQ-082 Choices the channel addendum leaves open (Phase 8 Wave 0b, F005)
- **Source:** `docs/specs/addenda/channel-permissions.md` §3.
- **Built as follows; confirm or change:**
  1. **Several roles:** the caller's roles combine. A transaction and product are allowed when **any** of the roles has an allowed row. A row with `allowed = false` grants nothing but does not override another role's allowed row.
  2. **Approval with several roles:** a product needs approval only when every allowed row covering it requires approval. One row allowing it without approval is enough.
  3. **An empty `product_code`** on a row means every product the channel enables.
  4. **Health records** have no product (OQ-080). On a channel that limits products, a Health command is refused with `CHANNEL_NOT_ALLOWED`. On a channel that enables every product, with a row for every product, it is allowed.
  5. **Life proposals:** where the tenant has channels, the request's own channel is recorded, and the `channelCode` in the body is ignored. The body field stays for tenants without channels.
- **Not cached:** the channel tables are read on each channel-scoped command, in one small query. A cache like the permission cache (ADR-006) can follow if load needs it.
- **Resolved (24 October 2026, Ade):** confirmed as built:
  - roles combine;
  - approval is required only when every allowed row requires it;
  - Health is refused on product-limited channels until OQ-080 is built;
  - Life proposals record the token's channel.

  **Closed.**

### OQ-083 Regulatory return submission deadlines (Phase 8 Wave 0b, GAP-046)
- **Source:** `docs/specs/addenda/dashboard-figures.md`, decision 4.
- **The gap:** neither the SRS nor `reporting.cfg_regulatory_return_definitions` says by when each return must be submitted to its regulator, so no return can be shown as due or overdue.
- **Decided (24 October 2026, Ade):** the deadline becomes tenant configuration on each return definition, set by compliance. No deadline is invented in code, seed data or tests other than as test data.
- **Open:** the actual deadline of each return the tenants file (for example the Prudential Authority's quarterly and annual returns), and whether a deadline counts calendar or business days after the period end.

### OQ-084 What a member sees of a Health membership's claims (Phase 8 Wave 0b, external-user access)
- **Source:** `docs/specs/addenda/external-user-access.md` §2: Health records are in scope for "the principal member or a dependant of the membership, or the patient on a preauthorisation or medical claim".
- **Built:** a member sees the medical claims where they are the patient; the principal also sees every claim of the membership; a dependant does not see the principal's or another dependant's claims. The view leaves out diagnosis codes.
- **Why:** medical data is the most sensitive personal information (POPIA section 26); an adult dependant's claims are not obviously the principal's to see, but the principal is responsible for the membership and its statements.
- **Confirm or change:** for example, a dependant aged 18 or over hidden from the principal, or the principal seeing only claim totals.

### OQ-085 Which role reviews aggregation alerts (Phase 8 Wave 1, GAP-051)
- **Source:** front-end request 49 (GAP-051), and your direction of 24 October 2026: "open a Workflow task for the underwriting role".
- **The gap:** no underwriting role is defined in the specifications, the static data catalogue or the role seed. Roles are each tenant's own, and General's referrals are decided by permission, not routed to a role.
- **Built:** the role is a platform setting, `General:Aggregation:AlertRole`, set to `UNDERWRITING`. Its tasks go to that queue. Empty, alerts are recorded and listed, but no task is opened.
- **Confirm:** the role code, and whether each tenant sets its own, for example as a column on `general.cfg_aggregation_zones_and_limits` or a tenant setting.
- **Decided (25 October 2026, Ade):** `UNDERWRITING` is the default, and each tenant can change it. **Closed** (the tenant setting is built with Communications).

### OQ-086 Which claim statuses notify the claimant (Phase 8 Wave 1, F101, F031)
- **Source:** `docs/specs/addenda/communications.md` §6.3. F101 is "Not specified" in the coverage list, and the SRS has no notification requirements.
- **Proposed:**
  - Life: Registered, Approved, Declined, Settled.
  - General: Registered, Approved, Declined, Settled, Closed.
  - Health (the member): Adjudicated, Reversed, and preauthorisation approved or rejected.
  - Amounts appear only on settlement, and for Health only as a total.
- **Confirm or change.**
- **Decided (25 October 2026, Ade):** as proposed. **Open for compliance:** whether a decline notice must give the reasons and the policyholder's rights under the Policyholder Protection Rules.

### OQ-087 Opting out, and POPIA section 69 choices (Phase 8 Wave 1, F078)
- **Source:** `communications.md` §4 and §7. The section 69 summary there is for compliance to confirm.
- **Proposed:** service notices cannot be opted out of entirely (one channel stays). Marketing needs consent from every party, so the section 69(3) customer exception is not used.
- **Confirm:**
  - both choices;
  - that the "prescribed manner and form" for a consent request is Form 4 of the POPIA Regulations, 2018;
  - whether the Consumer Protection Act section 11 and ECTA section 45 add anything.
- **Decided (25 October 2026, Ade):** as proposed. **Open for compliance:** Form 4, CPA section 11 and ECTA section 45.

### OQ-088 Messaging providers and push devices (Phase 8 Wave 1, F095–F098)
- **Source:** `communications.md` §3. SRS §20.2 names "Email, SMS, approved messaging providers" but no provider. Push (F097) and WhatsApp (F098) have no basis in the specifications.
- **Built in Wave 1:** each channel behind an adapter, with stubs.
- **Open:** the providers for each tenant, and whether a portal mobile app will exist to register devices for push.
- **Decided (25 October 2026, Ade):** stubs only for now. Providers are chosen later. Push stays stubbed until a portal app exists.

### OQ-089 Reminder schedules (Phase 8 Wave 1, F099, F100)
- **Source:** `communications.md` §6.1–6.2.
- **The gap:**
  - Arrears buckets give the reminder and final-notice actions, but nothing gives a reminder before the due date.
  - `general.cfg_renewal_rules` has one `notice_days` and no reminders between invitation and renewal.
  - Health and Life scheme renewals have no template or recipient.
- **Open:** whether pre-due reminders are wanted, and their days; renewal reminder days (proposed: `reminder_days` on the renewal rule); scheme renewal notices.
- **Decided (25 October 2026, Ade):** `reminder_days` on the General renewal rules, empty by default. No pre-due premium reminders in Wave 1. Scheme renewals wait until they are specified. **Closed.**

### OQ-090 One list of channel codes (Phase 8 Wave 1)
- **Source:** the Wave 1 research.
- **The gap:** channel codes differ across tables:
  - `document.cfg_delivery_channel_settings`: `EMAIL`, `SMS`, `POST`, `PORTAL`;
  - `life.cfg_notification_lead_times`: `EMAIL`, `SMS`, `POST`;
  - `health.cfg_remittance_advice_formats`: `EMAIL`, `PORTAL`, `FILE`;
  - `claims.claim_communication.channel`: free text.
- **Proposed:** a shared `communication.ref_channels`, aligned module by module when each is next changed.
- **Decided (25 October 2026, Ade):** agreed. **Closed.**

### OQ-091 Feature codes for function entitlements (function catalogue, ADR-026)
- **Source:** `docs/specs/addenda/function-catalogue.md` §2. `tenant.cfg_feature_entitlements.feature` has no seeded codes, so no function can name one yet.
- **Proposed:** every function starts with no required feature until the features are agreed.
- **Open:** the list of features, and which functions each one gates.
- **Decided (25 October 2026, Ade):** LIFE, GENERAL, HEALTH, REINSURANCE, BROKER_PORTAL, PROVIDER_PORTAL, CUSTOMER_PORTAL; a function with none is base platform. **Closed.**

### OQ-092 The menu's domains and sub-domains (function catalogue, ADR-026)
- **Source:** function-catalogue §6.
- **Proposed:** the areas and capabilities of the platform function list (`docs/traceability/functional-coverage.md`), plus a Configuration domain for static data and a Platform domain for the operator. The source list of 103 functions is not in the repository.
- **Open:** confirm the taxonomy and its labels.
- **Decided (25 October 2026, Ade):** the 12 domains and 54 sub-domains of `docs/specs/INSYS_NAVIGATION.md`, with process areas from the same file, plus Configuration; portal sub-domains under PORTALS. **Closed.**

### OQ-093 Static data functions per table or per sub-module (function catalogue, ADR-026)
- **Source:** function-catalogue §8.
- **Proposed:** per table (view, maintain, approve): about 880 functions, with per-table grants.
- **Alternative:** per catalogue sub-module: about 60, but with coarser grants.
- **Decided (25 October 2026, Ade):** per catalogue sub-module. **Closed.**

### OQ-094 How marketing is requested, and replies that stop it (Phase 8 Wave 1, communications)
- **Source:** the Wave 1 API review.
- **Built:** marketing can be requested only through `communication.NotificationRequested` from a module; there is no campaign operation. A STOP reply or an unsubscribe link has no inbound path; opting out is through preferences or Party's consent ledger.
- **Open:**
  - whether tenants run marketing campaigns in INSYS, and how they target them;
  - how replies such as SMS STOP are received, which depends on the providers (OQ-088);
  - what `{opt_out_contact}` is per tenant.

### OQ-095 Static data functions by catalogue module, not sub-module (function catalogue, ADR-026)
- **Source:** building the catalogue (Wave 1 batch 3).
- **The gap:** decision 4 says per catalogue sub-module, expected to be about 60. The catalogue has 251 sub-modules for 263 tables, so per sub-module is almost per table (about 750 functions). The "about 60" was the number of catalogue modules.
- **Built:** view, maintain and approve per catalogue module: the 58 modules that have tables, 174 functions, in one Configuration sub-domain per INSYS module (23).
- **Open:** confirm per module, or switch to per sub-module.
- **Decided (25 October 2026, Ade):** per catalogue module (174 functions). **Closed.**

### OQ-096 A role with only one of static_data.create and static_data.update (function catalogue §7)
- **Source:** the before-and-after test.
- **The gap:** a static data module's maintain function needs both permissions, so a role holding only one is given neither when converted. Every other permission is granted on its own by some function, so nothing else is lost.
- **Built:** least privilege: such a role loses that permission. No role the platform seeds has only one.
- **Open:** keep that, or give such roles the maintain function, which adds the other permission.
- **Decided (25 October 2026, Ade):** least privilege: such a role loses the permission it held alone. **Closed.**

### OQ-097 The code for a privileged role and a user without MFA (function catalogue §4)
- **Source:** function-catalogue §4 names `MFA_ENROLMENT_REQUIRED` (422).
- **The gap:** assigning a privileged role to a user without MFA is already refused with `MFA_REQUIRED` (409, IAM-003). Two codes for one rule would split the front end's handling.
- **Built:** a role holding a privileged function is privileged, and the existing `MFA_REQUIRED` (409) applies.
- **Open:** keep `MFA_REQUIRED`, or rename it to `MFA_ENROLMENT_REQUIRED` (422) for both cases (breaking).
- **Decided (25 October 2026, Ade):** `MFA_REQUIRED` (409) for both cases. **Closed.**

### OQ-098 Which background work a tenant can switch off (function catalogue §2)
- **Built:** JOB functions for the Life, General, Health, Reinsurance, Communications, Analytics, Distribution and Compliance event consumers, and for the Life, General, Health, Billing and Payments daily jobs, notification sending and webhook delivery (15 in all).
- **Not switchable:** what keeps the platform consistent or lawful: the outbox relay, parking, Finance postings, Billing and Payments consumers, Claims Framework, Party, Documents, Product Factory and Rating consumers, privileged access expiry, search log retention, key rotation and partition maintenance.
- **Open:** confirm the list.
- **Decided (25 October 2026, Ade):** the list is confirmed, with two conditions:
  - switching off a tenant's Billing or Payments daily job is a privileged function;
  - while any JOB function is off for a tenant, it shows in the operations view and in `/health` detail.
- **Built (Wave 1 batch 4):** the privileged function `TENANT_SWITCH_OFF_MONEY_JOBS`, checked when a version switching either job off is submitted; `JOB_FUNCTIONS_OFF` in the Integration operations figures; the `job-functions` check in `/health` detail. **Closed.**

### OQ-099 The first tenant administrator's request names permissions (function catalogue §7)
- **Built:** the request still names permissions, so the API is unchanged. They are converted to the functions that need only them, and a permission no such function grants is refused (422 `VALIDATION_FAILED` on `permissions`).
- **Open:** whether the request should name functions instead (breaking).
- **Decided (25 October 2026, Ade):** the request names functions instead of permissions (breaking, in `contract-changes.md`); nothing consumes the API yet.
- **Built (Wave 1 batch 4):** `functions` on the request (V0054 renames the column and converts requests already made); each must be a staff function in force. **Closed.**
- **Approved by Ade, 21 November 2026, merged `0bd03b5` (the front end's live run at `ca1bf2b`, branch `first-admin-sod`):** the request's functions become the new tenant's `TENANT_ADMIN` role, which the role-grant check never saw, so a request with both sides of a platform baseline segregation-of-duties rule made a tenant whose first administrators were refused every release and verify. The back end's rule for the request stays as it was (each function a staff function in force that the tenant can hold) and now also refuses both sides of a baseline rule in one role (SRS-002, OQ-197): 422 `ROLE_SEGREGATION_OF_DUTIES` on `functions` when asked for, naming the pair and the rule, and a request already made with both is not applied when approved (nothing is created). The money sides go to separate preparer and approver roles, as the OFTZA seed does and as INSYS's `TENANT_ADMIN` template already does (it holds neither side). The front end's D-44 ("every staff function", its live-run choice) must leave one side of each baseline rule out.
- **Follow-up, decided by Ade, 21 November 2026 (approved to merge on green; branch `first-admin-not-applied`, V0149):** a granted request whose grant can't be applied no longer stays `PendingApproval` for ever. It ends in a final state, **`NotApplied`**, with `notAppliedReason` in plain text and no personal data ("The tenant already has users.", "The tenant's TENANT_ADMIN role is no longer in force.", "A username is already taken in the tenant.", or the segregation message for each broken baseline rule), `decidedBy` the approval's checker and `decidedAt`. The parking path is kept: the delivery parks as `APPROVAL_NOT_APPLIED` with the item `TENANT_ADMINISTRATOR:{requestId}:{approvalId}`, Workflow still marks the approval `NotApplied` and opens the requester's follow-up, and Identity, consuming the same `integration.DeliveryParked`, ends the request. Identity recomputes the reason with the check the approval policy uses (`TenantAdministratorGrant.NotAppliedReason`), so the two stay in step. A `NotApplied` request no longer blocks a new one for the tenant. `integration.parked_delivery.prerequisite_item` grows from 80 to 120 characters to hold the two IDs.

### OQ-100 Function and menu labels (function catalogue §3)
- **Built:** English labels: domains and sub-domains from `INSYS_NAVIGATION.md`, functions made from their codes ("Life policies"). The menu returns a translation key and the label in the request's language.
- **Open:** the wording of function labels, and their translations.
- **Decided (25 October 2026, Ade):** generated English labels stay for now. The business reviews the wording before go-live, and translations need professional review (Workstream B). **Open: a pre-go-live item.**

### OQ-101 Which regime Health cases follow (Wave 2 cases, `addenda/cases.md` §6)
- **The gap:** a medical scheme settles disputes through its own rules and the Council for Medical Schemes (Medical Schemes Act s29(1)(j), s47, s48, s50); a health insurance product under the Insurance Acts follows the PPR and the NFO.
- **Open:** whether INSYS Health serves medical schemes, health insurance products, or both, which decides the Health claim appeal path (F032).
- **Decided (25 October 2026, Ade; the cases addendum signed off):** both, by configuration. Each case type names its appeal route; insurer tenants use the PPR and the NFO, medical-scheme tenants the CMS. **Closed.**

### OQ-102 Partial approval of a claim (F010)
- **Built:** a settlement below the claimed amount, with a rationale. **Open:** whether a partial approval is its own outcome.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** a partial approval is its own claim outcome (settled below the claimed amount, with a required reason), and the declined part sends `CLAIM_DECISION_RIGHTS`. **Closed.**

### OQ-103 Reopening Life and Health claims (F013)
- **Built:** General only. **Proposed:** Life and Health gain a reopen for reassessment after an upheld dispute or appeal (`addenda/cases.md` §2). **Open:** confirm, and their states.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** yes: Life and Health claims gain a reopen, for upheld disputes. **Closed.**

### OQ-104 Redress payments (PPR 18.8.3)
- **Open:** whether compensation and goodwill payments decided on a complaint are paid through INSYS (Payments, maker-checker) or only recorded.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** redress is paid through Payments, with maker-checker. **Closed.**

### OQ-105 Complaint reporting to the Authority (PPR 18.11)
- **Open:** the prescribed format and frequency; not verified. The report of `addenda/cases.md` §8 gives the 18.8.3 data per category.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** stays open, for compliance. **Open.**

### OQ-106 How long case records are kept
- **Open:** Rule 18 states no period; FAIS requires complaint records for at least 5 years. For compliance to set, with POPIA s14.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** 5 years after closure, configurable; a legal hold overrides it. For compliance to confirm. **Closed for the build.**

### OQ-107 Complaints taken by staff for a caller
- **Open:** whether a complaint staff record from a call or visit needs the complainant's confirmation before it counts.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** no confirmation step: the acknowledgement to the complainant is the confirmation. **Closed.**

### OQ-108 What a broker sees of its clients' cases
- **Proposed:** cases it raised, and those on records it brokers that staff mark shareable. **Open:** confirm.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** a broker sees only the cases it raised, unless staff mark a case shared with the broker. **Closed.**

### OQ-109 Privileged case functions
- **Proposed:** deciding an appeal and recording redress. **Open:** confirm.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** privileged: `CASE_DECIDE` on an appeal, `CASE_RECORD_REDRESS`, and `CASE_REOPEN` of a closed complaint. **Closed.**

### OQ-110 Onboarding readiness for cases
- **Open:** whether the case configuration (`addenda/cases.md` §10) is part of ORGANISATION_AND_ACCESS or a new step.
- **Decided (25 October 2026, Ade; the cases addendum signed off):** the case checks join `SHARED_OPERATIONAL_SETUP`; no new onboarding step. **Closed.**

### OQ-111 Default roles for static data maintenance (front-end request 54)
- **Built:** static data is maintained through `SD_{MODULE}_VIEW`, `_MAINTAIN` and `_APPROVE` functions granted to roles; scope decides who (tenant, platform, or both), tier decides approval. INSYS seeds no role beyond the first tenant administrator.
- **Proposed:** role templates per business area (product, underwriting, claims, finance, distribution, platform administration) with the static data modules each maintains, loaded by the OFTZA seed (Workstream F) and offered to new tenants. **Open:** confirm the templates.
- **Decided (25 October 2026, Ade):** draft default role templates (tenant administrator, underwriter, claims handler, finance officer and the others the catalogue supports) as optional starting points tenants copy and adjust; send them for sign-off; do not seed yet.
- **Drafted (Wave 2 batch 1):** `docs/specs/addenda/role-templates.md`, 20 templates generated from the catalogue, with suggested segregation-of-duties rules. **Open: for sign-off.**
- **Not signed off (25 October 2026, Ade):** revise so every template passes the SoD rules, review the privileged flag, move privileged work out of everyday templates, split the platform administrator and make terminating a tenant privileged; propose who reads Health clinical data and the search log.
- **Revised (Wave 2 batch 2):** the templates are defined in code (`tests/Insys.Testing/RoleTemplates.cs`) and `role-templates.md` is generated from them; `RoleTemplateTests` checks every template against every SoD rule and the privileged list. New: data protection officer, integration administrator, platform static data steward, and a Health auditor (proposed). `TERMINATE_TENANT` is flagged privileged. **Open, for sign-off:** the revised templates; the other 20 proposed privileged functions (flagging them makes roles holding them a `PRIVILEGED_ROLE` approval); the auditor question (a separate Health auditor is proposed).
- **Decided (25 October 2026, Ade):**
  - The 20 proposed privileged functions: approved; switched on in the same batch as the fix for front-end request BR-013 (a new tenant needs at least two administrators), not before, or every new tenant is stuck.
  - `HEALTH_AUDITOR`: approved as proposed; `AUDITOR` excludes medical information and the party search log.
  - The templates are signed off once two fixes are made: (1) the party search log only for audit roles. **Made:** only the audit roles (`AUDITOR`, `HEALTH_AUDITOR`, `COMPLIANCE_OFFICER`, `DATA_PROTECTION_OFFICER`) hold a function needing `audit_event.read`, tested; the search log is held by the compliance officer, the data protection officer and the Health auditor; the tenant and platform administrators no longer read the audit trail. (2) A second person for releasing a legal hold. **Proposed:** a new approval type `LEGAL_HOLD_RELEASE` rather than a segregation-of-duties rule (`role-templates.md`). **Decided (25 October 2026, Ade):** the tenant and platform administrators do not keep the audit trail; only the audit roles hold audit-read functions. `LEGAL_HOLD_RELEASE` is approved as a new approval type with the compliance officer as checker; the hold stays in force until approved; built in Wave 2 batch 3 with the BR-013 fix and the privileged flags, with its rows in the approval endings table. `AUDIT_RECORD_HISTORY` stays with the audit roles: `GetRecordHistory` was confirmed to check only `audit_event.read`, not that the caller may read the record. A record-scoped history read is proposed in `addenda/wave2-3-proposals.md` §1. **Open: that proposal.**
  - Deferred: OFT Insurance South Africa's templates and authority bands (Workstream F), tenants hiding templates, Keycloak step-up before the portals launch.
- **Decided (24 November 2026, Ade), from the console's dead-end register; built on branch `role-templates-de`** (`RoleTemplates.cs`, tested in `RoleTemplateTests`; `role-templates.md` regenerated; no migration, no API shape change):
  - **Inbox for approvers (DE-001, DE-006, DE-044):** `WORKFLOW_APPROVALS`, `WORKFLOW_APPROVE`, `WORKFLOW_REJECT` for the Life and General underwriters, product manager, finance officer, distribution administrator, reinsurance officer, integration administrator, Health claims assessor and data protection officer. Tested: every template that approves a non-static-data type holds them. The finance officer's inbox decides none of its own batches: only the finance manager approves `PAYOUT_RELEASE`, and Workflow refuses the maker as checker (SRS-002).
  - **Change requests (DE-015):** a rule in `RoleTemplates.Expand`: a template holding any `SD_*_MAINTAIN` or `SD_*_APPROVE` function also holds `STATIC_DATA_CHANGE_REQUESTS` (tested for every template).
  - **Approval types no template could approve (DE-002):** `GENERAL_NON_RENEWAL` to the General underwriter; `PARTY_MATCH_RESOLUTION` to the data protection officer (with `PARTY_DECIDE_MATCH`, below; the first build gave it `PARTY_RESOLVE_MATCH` for `party.update`); `PROVIDER_CREDIT_NOTE` and `PROVIDER_RECOVERY_WRITE_OFF` to the finance manager; `PROVIDER_RECOVERY_FINDING` to the Health claims assessor, with the `HEALTH_RECOVERIES` screen the approval opens on. `DUE_DILIGENCE_ENHANCED` stays in no template: onboarding readiness's `APPROVAL_AUTHORITY` already lists it while the gates are on and no role in force holds authority for it with `due_diligence.approve_enhanced` (`OnboardingReadinessTests.AnApprovalTypeTheTenantCanRaise_WithNoRoleToDecideIt_IsListed_DueDiligenceOn`).
  - **General renewals and retention (DE-003):** the `GENERAL_RENEWALS` sub-domain to the General underwriter.
  - **Provider quality review (DE-004):** `HEALTH_RECORD_PROVIDER_QUALITY_REVIEW` and `HEALTH_PROVIDER_PERFORMANCE` to the Health claims assessor.
  - **Static data (DE-005):** `CONFIG_PARTY` and `CONFIG_AUDIT` to the compliance officer; `CONFIG_CLAIMS_FRAMEWORK` to the claims manager, with `STATIC_DATA_T1` and `STATIC_DATA_T2`; `CONFIG_COMMUNICATIONS`, `CONFIG_DOCUMENTS` and `CONFIG_ANALYTICS` to the tenant administrator.
  - **Privileged functions in no template (DE-014):** unchanged; granted one by one to named people (said in the addendum).
  - **Checkers' screens (DE-021, DE-019):** the finance manager reads `COMMISSION_STATEMENTS`, `CLAIM_PAYMENT_INSTRUCTIONS` and `SERVICE_COMPLAINTS` (where `CASE_REDRESS` opens); the compliance officer reads `DOCUMENTS`, where a document's holds show. Reading record holds (`GET /documents/legal-holds`, `/{id}`) needed the privileged `legal_hold.manage`; decided below.
  - **Parked deliveries (DE-028):** a tenant with no parking setting of its own escalates them first to `INTEGRATION_ADMINISTRATOR` (`Parking:DefaultEscalationRole`), who lists them; a tenant's stored setting stays. Only parked deliveries move: F009's configuration review tasks keep `TENANT_ADMIN` as their default owner (`Parking:DefaultConfigurationOwnerRole`, read through `IConfigurationOwner`), and a tenant's own setting names the role for both. The second escalation still goes to `TENANT_ADMIN` (OQ-072).
  - **Data-subject requests (DE-058):** the eight `PARTY_*DATA_SUBJECT*` functions to the data protection officer only; excluded from the seven operational templates that held them through `PARTIES`.
  - **Not in this change:** "My tasks" (DE-025, group B; the operation does not exist yet) and Finance seeing Health claims awaiting a run (DE-057, group C; a new read without medical detail).
  - **Decided (25 November 2026, Ade), built on the same branch:**
    - **Party matches:** a narrower permission, `party.resolve_match`, granted by `PARTY_DECIDE_MATCH`, is the `PARTY_MATCH_RESOLUTION` checker's (the approval's `requiredPermission`, and readiness's `APPROVAL_AUTHORITY` requires it through `MatchResolutionApprovalConditions`). The data protection officer holds it instead of `PARTY_RESOLVE_MATCH`, so it edits no party (tested: it decides a match and is refused a party edit). Proposing a resolution still needs `party.update`, as before.
    - **Seed:** the finance officer's CLAIM_PAYMENT and REFUND authority rows are gone; CLAIM_PAYMENT is the claims manager's and the finance manager's (ZAR 100,000), REFUND the finance manager's (ZAR 25,000), as the templates say.
    - **Record legal holds:** `DOCUMENTS_RECORD_HOLDS`, a read-only screen (`legal_hold.read`), for the compliance officer and the data protection officer; V0155 gives it to every tenant role that grants `DOCUMENTS_PLACE_LEGAL_HOLD`, which no longer reads them. **Closed.**
    - **Second parking escalation:** stays with `TENANT_ADMIN` (OQ-072), who now holds `INTEGRATION_PARKED_DELIVERIES`, the list only (its actions need `dead_letter.update` and their own functions).
    - **Provider statements:** no change. `HEALTH_RECORD_PROVIDER_QUALITY_REVIEW` grants `health_provider.update`, but every route checks its own function first (ADR-026 §2), so the assessor can't call the statement routes (`HEALTH_SUBMIT_PROVIDER_STATEMENT`, `HEALTH_IMPORT_PROVIDER_STATEMENT`, `HEALTH_RESOLVE_STATEMENT_LINE`). Those routes only record a provider's statement, match its lines against paid and reversed claims, and resolve an exception line with a reason. They change no claim, payment, remittance or recovery, and raise no event.
  - **OFTZA seed:** authority rows for the new approvals (`GENERAL_NON_RENEWAL`, `PARTY_MATCH_RESOLUTION` at 0; `PROVIDER_CREDIT_NOTE`, `PROVIDER_RECOVERY_WRITE_OFF`, `PROVIDER_RECOVERY_FINDING` at ZAR 250,000; `STATIC_DATA_T1`/`T2` for the claims manager at 1), the samples' values for similar types.
### OQ-112 Authority bands (front-end request 55)
- **Built:** `workflow.cfg_delegation_and_approval_authority` per role and approval type; `rules.cfg_authority_matrices` (underwriting alone) and `life.cfg_claims_authority_limits` (Life claims alone). The sample OFTZA values in `frontend-integration-guide.md` §3 are samples.
- **Open:**
  - the real bands, for the business to set (the samples are for the seed and demonstrations);
  - limits have no currency: needed per currency for a multi-currency tenant?
  - `delegation_allowed` is not used: is delegation of authority wanted, and how (to whom, for how long)?
  - `payment.cfg_payment_release_limits` (with `second_approver_above`) is not read: keep payment release on the Workflow table, or use it for a second approver above an amount?
- **Decided (25 October 2026, Ade):** authority limits carry a currency (the tenant's base currency by default); wire in or retire `payment.cfg_payment_release_limits` (propose which); delegation stays for later; OFTZA values stay samples for the business to confirm.
- **Built (Wave 2 batch 1):** `currency` on `workflow.cfg_delegation_and_approval_authority` (V0056); a limit counts only for approvals in its currency, and one without a currency is in the tenant's base currency.
- **Proposed: retire `payment.cfg_payment_release_limits`.** Payout release is a Workflow approval (`PAYOUT_RELEASE`), whose limits are the authority rows, now with a currency. The table's `second_approver_above` (a second checker above an amount) has no counterpart in the approval model, which has one checker; if two checkers above an amount are wanted, they belong in the Workflow authority model for every approval type, not in one Payments table. Retiring it removes its generated endpoints (a migration and a contract change after sign-off). **Open: confirm.**
- **Decided (25 October 2026, Ade):** retire the payment-release limits table through a forward migration. **Built (Wave 2 batch 2):** V0059 drops `payment.cfg_payment_release_limits`; its static data endpoints are gone. Delegation stays for later; the OFTZA values remain samples. **Open:** only delegation (later) and the real bands (the business).

### OQ-113 The rejection reason on the record
- **Built:** the checker's reason is kept on the Workflow approval only; the owning modules do not keep it (Static Data passes it on in its event but does not store it).
- **Open:** whether records show the latest rejection's reason themselves (a settlement request, a statement, a version), or the front end reads it from the approval.
- **Decided (25 October 2026, Ade):** yes; each record shows its latest rejection (who, when, the reason) itself.
- **Built (Wave 2 batch 1):** every record an approval is about shows `latestRejection {ending, approvalType, by, at, reason}` in its view, from Workflow's approval history; expiry and withdrawal count. **Closed.**

### OQ-114 Staff in-app notifications (front-end request 62, BR-003)
- **The gap:** the SRS has no notification requirements, and F101 is "Not specified". Communications sends email, SMS, push and WhatsApp to customers; nothing notifies staff inside the console.
- **Built:** the Workflow Inbox (tasks and approvals assigned to a user or their queues) is how staff learn of work, and the requester follow-up task (D-4) tells a maker their approval ended.
- **Open:** whether staff get in-app notifications, for which events, and whether they are read, dismissed or expire. Planned in a wave once specified.

### OQ-115 Case notices to a broker (Wave 2 cases, `addenda/cases.md` §7)
- **The gap:** a case a broker raised on a client's behalf should send the broker its notices too, but an intermediary has no party to send to: `commission.mst_intermediary_register` has no party, and Distribution has no public query for one.
- **Built:** the complainant gets every case notice; a provider gets its own disputes' notices. The broker gets none (`TODO(spec)` in Communications).
- **Proposed:** a Distribution public query `IIntermediaries.PartyOf(tenant, intermediaryCode, day)`, so no schema change, if intermediaries are parties; otherwise a `party_id` on the intermediary register. **Open.**

### OQ-116 Reasons in a Health claim's decision rights notice (OQ-102, HLT-008)
- **The gap:** PPR 17.6.3 says a repudiation notice gives reasons; HLT-008 keeps medical information to minimum necessary access. The Health `CLAIM_DECISION_RIGHTS` notice carries no reason and no amount but the total paid.
- **Open:** whether a Health partial approval's notice may carry its reason, for compliance to confirm.

- **Settled for declines (Ade, 29 October 2026):** any decision that declines all or part of a claim, Health included, sends `CLAIM_DECISION_RIGHTS` with the decline reason's customer wording. That is configured text, never the claim's reason text, lines or diagnoses, so HLT-008 holds. **Closed.**
### OQ-117 The representations period and time-bar (PPR 17.6.3)
- **The gap:** `CLAIM_DECISION_RIGHTS` should state the right to make representations within a period (at least 90 days) and any time-bar; nothing configures them, so the tenant's template wording carries them and `{representations_deadline}` is not offered on it.
- **Open:** whether these become tenant configuration (a period per claim domain), so the notice states a computed date.

### OQ-118 What remains of the case links (Wave 2 cases)
- **Built:** a link to an invoice, billing account or remittance is checked with its module and places the case in that record's product and branch (F103); portal users may link their own policies, invoices and remittances.
- **Not built:** checking a policy, claim or membership link (their modules have no record-scope query yet), so such a case is tenant-wide; a member disputing their own claim or membership from the portal; a case raised from an event (for example a claim decline), which the parking for missing timelines already allows for.
- **Proposed:** Wave 2 batch 3, after BR-013: record-scope and portal-relation queries in General, Life and Health, and a dispute raised from a claim decline if wanted. **Open: confirm.**

### OQ-119 A tenant's administrators (front-end requests BR-013 and BR-018)
- **The gap (BR-013, defect):** a new tenant's only administrator holds a privileged role, which no one else in the tenant can approve for a second person, and every static data change needs a second person too; with the approved privileged flags the tenant could configure nothing.
- **Decided (25–26 October 2026, Ade):**
  - The first-administrator request names two people. A platform administrator never approves anything inside the tenant.
  - Onboarding readiness requires at least two active administrators before activation. **"Active administrator" means:** an active TENANT_ADMIN assignment, the identity linked, and at least one successful authenticated request (the user's first request signs them in and sets `last_login_at`).
  - A platform operator may request an additional administrator for an existing tenant, approved by a second platform administrator, never inside the tenant.
  - BR-018: a request is Provisioned only once each administrator's Keycloak identity is linked. Until then it reads AwaitingIdentity, IdentityParked (the creation waits on Keycloak and is retried) or IdentityFailed (dead-lettered, or refused for good, for example a username conflict, with the reason); after the cause is fixed an operator's retry returns it to AwaitingIdentity. A user whose identity is not linked yet is refused with IDENTITY_NOT_LINKED (retryable, Retry-After), not FORBIDDEN; an unknown subject is not cached; linking evicts the user's cached permissions.
- **Built (Wave 2 batch 3):** V0062 (`iam.tenant_administrator_person`, the request's `kind`); `POST /identity/tenant-administrators` (two administrators), `POST …/additional`, `POST …/{id}/retry-identity`; the `FIRST_ADMINISTRATOR` readiness check counts active administrators.
- **Found while building the end-to-end test (26 October 2026), for confirmation:** two administrators were not enough on their own. Workflow refuses a checker with no authority row for the approval type (WFL-004, `APPROVAL_AUTHORITY_MISSING`), a new tenant has none, and adding one is itself a Tier 1 change that needs authority. **Built:** when the first administrators are provisioned, Workflow puts in force the tenant administrator's authority as `role-templates.md` lists it (`PRIVILEGED_ROLE`, `EXTERNAL_SUBJECT_LINK`, `STATIC_DATA_T1`, `STATIC_DATA_T2`, for `TENANT_ADMIN`), approved by the same two platform administrators' approval, as the role and its grants are (SDM-003). It is done only when the tenant has no authority row for the role. **Open: Ade to confirm.** Otherwise **closed.**

### OQ-120 When a party's retention has ended (front-end request D-34)
- **The gap (D-34, before go-live):** AnonymiseParty moved a Deceased or Dormant party to Anonymised ("Retention ended") without checking anything. The specification gives no retention period for policies, claims or payments themselves. Document retention schedules cover documents and audit retention covers audit events.
- **Design accepted (27 October 2026, Ade):**
  - Fail closed when no retention period is configured.
  - Records of parties merged into this one count.
  - The refusal is 409 `PARTY_ANONYMISATION_BLOCKED`, with `blocks` documented in `contract-changes.md`.
- **Working default (27 October 2026, Ade), for compliance to confirm before go-live. It is not a requirement:**
  - **The rule:** a party may be anonymised only when every linked policy, claim and payment has passed 7 years from the business date on which it reached its final status (from its status history), and no legal hold applies.
  - **Basis:** FICA s23 (at least 5 years from the end of the relationship or transaction) and Companies Act s24(1) (7 years for company records, including accounting records).
  - **Per-tenant configuration:** `party.cfg_record_retention_policies` (V0064; CFG, scope GT, Tier 1). It has one row per record kind: `POLICY` (policies and memberships), `CLAIM` and `PAYMENT`. The platform's rows hold the default, 7 years each, and a tenant's own rows replace them. Where several jurisdictions apply, the longest period wins.
- **Built (Wave 2 batch 3):**
  - **Final statuses:**
    - Life policy: TERMINATED, SURRENDERED, CLAIMED or MATURED. A lapsed policy can be reinstated, so it is open.
    - General policy: CANCELLED, EXPIRED or RENEWED.
    - Health membership: TERMINATED.
    - Life and General claims: CLOSED or DECLINED. A reopened claim is open again.
    - Health claim: PAID, REJECTED or REVERSED.
    - Payment: SUCCEEDED, FAILED or REVERSED.
  - **Status history:**
    - V0064 adds a status history for Life and General policies and claims, Health memberships and medical claims. A trigger writes it on every insert and status change, and it is insert-only. Payments already had one.
    - Records that existed before V0064 get one row: their current status, dated by their last change.
    - The date used is the business date, in the tenant's time zone, of the latest entry into the record's current final status.
  - **Audit evidence:** the audit evidence about the party is kept for the longest audit class (`audit.cfg_audit_retention_policies`) from its latest event, as D-34 asked. An event's class is not recorded.
  - **Legal holds:** a hold in force on a document of the party or of any of these records blocks. So would a hold scoped to the party or the record. Placing those is proposed for the next batch (`addenda/wave2-3-proposals.md` §4).
- **Not covered:** proposals and quotes, billing accounts, cases, communications and identity links name a party but were not in D-34. They do not block.
- **Erasure for a living party** stays with the Wave 6 data-subject requests. This command is only for a party that is deceased or dormant.
- **Open:**
  - Compliance to confirm the 7 years and the final statuses before go-live.
  - Whether audit evidence should keep blocking once the record periods are confirmed.

### OQ-121 Party code fields with no named list (BR-026, 28 October 2026)
- **The gap:** BR-026 names each Party code field's static data table in the contract (`x-code-list`). Five fields have no list in the catalogue to name:
  - **Title and gender:** they belong in `party.ref_personal_attribute_code_lists`, but the catalogue gives a list code only for marital status (`MARITAL_STATUS`). The contract names the table without a list (`x-code-list-filter`) for these two.
  - **Address type, consent capture channel and an organisation's industry code:** no table holds them. They are checked only for length; the contract declares nothing for them. Industry codes might be `general.ref_industry_classification_codes` (General's), but Party does not use it.
- **Working position:** none of the five is checked against a list, as before BR-026.
- **Open, for the business:**
  - the list codes for title and gender;
  - whether address type and capture channel are fixed lists (enums) or static data;
  - which classification an organisation's industry code uses.

### OQ-122 A General claim party's role has no list (BR-036, 28 October 2026)
- **The gap:** BR-036 declares the values or the code table of every General and claims code field the front end listed (its GAP-034). A claim party's `role` (`GeneralAddClaimParty`, `ClaimPartyView`) is checked only for length. The specification names no list for it, and INSYS itself writes none.
- **Working position:** the role is free text, as before. Tests use `CLAIMANT` and `WITNESS`.
- **Open, for the business:** whether claim party roles are a fixed list (an enum) or come from `party.ref_party_role_types` (its `GENERAL` domain roles), which would then also be checked.
- **Decided (28 October 2026, Ade):** a tenant-maintained static data table (CFG, tenant scope), seeded with a starter list for the claims team to confirm; the field names that table. **Built (Wave 2 batch 5):** V0075 adds `general.cfg_claim_party_roles` (`code`, `label`), seeded as drafts in each existing tenant: `CLAIMANT`, `INSURED`, `THIRD_PARTY`, `DRIVER`, `WITNESS`, `ASSESSOR`, `REPAIRER`, `LEGAL_REP` (a role is at most 15 characters, so "legal representative" is the label) and `PAYEE`. `GeneralAddClaimParty` accepts only a role in force (422 `GENERAL_CODE_NOT_IN_FORCE`), and the field declares `x-code-list`. **Open, for the claims team:** confirm or change the starter list. A tenant created after V0075 starts with no roles, so it adds or imports them during onboarding.

### OQ-123 to OQ-128 Customer due diligence (Wave 3, `addenda/due-diligence.md`, 29 October 2026)
- **The gap:** KYC, CDD with sanctions and PEP screening, and customer risk classification (F002, F003, F077) are not in the SRS. Identity verification (F001) has only a hand-recorded reference.
- **Proposed:** the addendum. It puts due diligence in Party, uses provider adapters with stubs, reviews hits in Workflow, and gates steps by configuration.
- **Open, for Ade (addendum §8):**
  - **OQ-123:** the gates, by domain and step.
  - **OQ-124:** the risk classes and review intervals.
  - **OQ-125:** when to re-screen.
  - **OQ-126:** who approves enhanced due diligence.
  - **OQ-127:** how staff are told of a duplicate.
  - **OQ-128:** how long due diligence records are kept.
- **Decided (29 October 2026, Ade):** the addendum is signed off.
  - **OQ-123:** the defaults stand; the Life issue gate is on by default for LIFE tenants, and readiness flags it if it is switched off.
  - **OQ-124:** 5, 3 and 1 years, tenant-configurable.
  - **OQ-125:** re-screen on list updates, before each payout, and monthly in full as a fallback.
  - **OQ-126:** `PARTY_APPROVE_ENHANCED_DD`, privileged.
  - **OQ-127:** a 409 with the candidates, and an override with a reason.
  - **OQ-128:** 7 years after the last policy, claim or payment ends; a legal hold overrides it.
  - Adverse media screening is off by default (POPIA special personal information, for compliance to confirm).

### OQ-129 The dated end-to-end jobs run slow on the 30th clock (CI, 29 October 2026)
- **Seen:** on 29 October, the CI job running the process flows on the 30th clock failed or ran long on three runs on two branches, while main had passed it three times that morning. Batch 2's first run timed out one request after 100 seconds in `TheLedger_IsFoundAndExplained` (GET `/openapi/core.json`), on the 30th and the 31st. BR-103's first run was cancelled at the job's 30-minute limit with no test reporting. Reruns on the same heads passed. A diagnostic run then passed every date, the 30th fastest (14 minutes).
- **Ruled out:**
  - **Batch 2:** main plus a small fix (BR-103) also stalled.
  - **Month-end work:** the stall logs show the same pattern on every date. The slow tests are CPU-bound in the test process with no database session active, no lock and no wait. Business dates 1 March and 1 April passed; 30 January also passed in the diagnostic run.
  - **The two clocks:** only the callback endpoints' cut-over compared a time the application wrote with the database's `now()`, on a path these tests do not take. It now uses the application's clock (V0093), as does partition maintenance; guard tests keep it so (`TimeSourceTests`, `RecordTimeSourceTests`).
  - **The OpenAPI document:** it builds in under half a second on both branches when the machine is not busy.
  - **A hang on a developer machine:** both branches pass the 30th clock locally on 2 CPUs (10 and 12 minutes).
- **What the logs do show:** CI runners have 2 cores. Each end-to-end test starts its own host, and a host takes 47 to 124 seconds to build its router on a runner. While several build at once, the thread pool stays busy (8 or 9 of 13 threads) with nothing in the database. A request that needs CPU then waits, and the API description document, built on request, is the largest. The stall logging stays on the dated jobs (`stall-<date>` artifacts). The 30-minute limit is not raised.
- **Open:** confirm which in-process work starves the request, then reduce it (hosts shared within a class, the router built once per process, or the OpenAPI document cached). The document endpoint is anonymous and builds the document on every request; cache it, or serve the committed document, before production (proposed, for Ade).
- **Seen again, 19 November 2026:** CI run 44472764697 on `7e57baf` (the usability batch) cancelled `end-to-end on 30th (life-health-enterprise)` at the job's 45-minute limit, with no test reporting. Every other job passed. The same job passed in 28 minutes on run 44474163140, started 11 minutes later from the same base. Its stall artifact wasn't read: this cloud session's network doesn't allow the artifact storage host. The branch's next head ran CI in full again.
- **Seen again, 19 November 2026, with the stall summary in the job log:** CI run 44591627831 attempt 1 on `35acb8b` (`review-gap`) cancelled `end-to-end on 28th (life-health-enterprise)` at 45 minutes. Its Stall summary step reported 30 tests past the watchdog's threshold (101 reports), the longest at 230 seconds. In nearly every report 6 or 7 threads were busy, no work item was queued and the database had no active session; one report showed a billing connection idle in a transaction while a General inbox insert waited on the client, with nothing blocked. **Reading (inference, not proven):** the runner is starved, not stuck: too much in-process work at once for a job that runs three classes in parallel, each test building its own host.
- **Measured before the change** (job times through the API, five CI runs: 44565750592, 44559384130, 44551900726, 44543495573, 44535135853): the ten dated jobs took 20 to 42 minutes each, all passing; `general` 20 to 38, `life-health-enterprise` 22 to 42. The test step is all but about 2.5 minutes of each (restore and build). The logs carried no per-test times.
- **Decided (Ade, 19 November 2026): split the dated jobs into shards that each finish well inside the limit.** Built on `e2e-shards`:
  - **The split:** each clock runs as four shards by test method, not two by class: General alone has 32 tests in sequence. `tools/end-to-end-shards.py` places the 74 dated methods heaviest first on the lightest shard, from `tests/Insys.EndToEndTests/method-timings.json` (each method's longest time across a run's 20 jobs). So each shard takes a share of every dated class. A shard check fails the job unless every end-to-end class is named dated or not dated, and every dated method is in exactly one shard. Each job prints its methods' times into its log (`e2e-time` lines), from which `--measure` rewrites the timings.
  - **The first sharded run** (44602526513 on `7d2a350`, weighed by an estimate of 60 seconds a method): all 20 shards passed in 7 to 14 minutes. The whole run took 45 minutes from start to end, against 39 to 72 before, and 480 runner minutes against 536 (run 44565750592).
  - **Rebalanced** from that run's measured times (74 methods, 6,238 seconds of tests per clock): each shard weighs 1,540 to 1,588 test-seconds. The tests of different classes in a shard run in parallel, so a shard takes less than its weight.
  - **Timeout:** each dated job's limit is now 30 minutes, from 45. The longest shard took 14 minutes, so 30 is more than twice that, and a stalled shard is cut off sooner, with its Stall summary still printed.
  - **The rule (Ade, 19 November 2026):** a stalled job is not rerun to get past it, except on the same head inside the same run.
- **Status:** the dated jobs are inside the limit with room. Still open: which in-process work starves a host (the router built per host, B-005). The sweeps-and-end-to-end jobs (25 to 34 minutes) aren't changed here. **22 November 2026 (Ade, option c):** the Life, Health and Enterprise group had reached 36 to 42 minutes of 45 (runs 44920405075 and 44916260638, the second stopped at the limit with every test passed), so the sweeps-and-end-to-end jobs are four groups by class: General alone, Health alone, Life with Enterprise, and the two light classes with the sweeps. Still above Ade's "well under 20" for the General group if it stays near 25 minutes; splitting it further would mean sharding by method, as the dated jobs do.

### OQ-130 to OQ-136 Renewals and retention (Wave 4, `addenda/renewals-and-retention.md`, 29 October 2026)
**Decided (Ade, 29 October 2026): every recommendation accepted** (the addendum's header gives each decision and the three additions). OQ-130 (a), AUTOMATIC default, the worse-terms threshold a tenant setting; OQ-131 (a), factor 1.0; OQ-132 31 days and (b); OQ-133 (a), no platform default; OQ-134 to OQ-136 (a).
- **OQ-130:** which products renew by invitation and which automatically (per product: automatic, on acceptance, on payment), and when worse terms need acceptance.
- **OQ-131:** how claims history affects renewal terms (a claims factor table and referral rules).
- **OQ-132:** non-renewal notice periods, and what happens when a non-renewal is decided too late for its notice.
- **OQ-133:** the source of the short-period refund scale (OQ-059's open point).
- **OQ-134 to OQ-136 (B-001):** whether a broker of record change needs a second person; commission across the effective date; who sees a future-dated change.

### OQ-137 Posting a claim's premium offset (Wave 4 batch 4.1, 29 October 2026)
- **The gap:** with a tenant's `deduct_arrears_from_claims`, a General claim in grace is paid less the policy's arrears, and Billing settles them from it. Finance posts the net claim payment (ClaimPaymentCompleted) but not the offset: claims payable against premium receivable. The claim's financials record the net payment.
- **Decided (Ade, 29 October 2026): post gross.**
  - **Postings:** the claim payment is recorded gross (claims paid = gross); the bank pays the net; a non-cash premium receipt for the deducted arrears clears the premium receivable. Each goes through posting rules: `CLAIM_PAID` at the gross, `PREMIUM_OFFSET` for the deduction. The tenant configures the accounts; finance to confirm them.
  - **Records:** the claim's financial records show gross, deduction and net. Reinsurance recoveries and claims figures use the gross. Commission treats the deducted premium as collected.
  - **Notice:** the customer's settlement notice shows gross, deduction and net.
  - **Setting:** the deduction stays off by default until a tenant configures it. **Closed; built in Wave 4 batch 4.1.**

### OQ-138 What ends a periodic due diligence review (GAP-113, 30 October 2026)
- **The gap:** the due diligence addendum (§4.3) said an expired party is not cleared but not what ends its review. As built, any fresh screening (the monthly automatic re-screen included) cleared it, and the system closed the review task; completing the task did nothing.
- **Decided (Ade, 30 October 2026):**
  - each customer risk class has a review mode, `PERSON` (default) or `AUTOMATIC`. `PERSON`: only a person with the review function ends the review, through Party, with a fresh screening as part of it; `AUTOMATIC`: a fresh screening ends it, with the system requester recorded as the reviewer;
  - the Workflow review task cannot be completed directly; it closes when the party clears;
  - the review does not redo identity or address checks; an identifier may record its document's expiry date, and a review cannot complete while the identity check's document has expired with no newer one of its kind on file (`DD_IDENTITY_DOCUMENT_EXPIRED`);
  - the reviewer counts as a contributor (cannot give that party's enhanced approval);
  - `next_review_on` counts from the day the review completes;
  - readiness: with the gates on, a role holds the review function.
- Recorded in the due diligence addendum. **Closed; built in its own batch after Wave 4 batch 4.2.**

### OQ-139 to OQ-146 Providers and care management (Wave 5a addendum, 30 October 2026)
**Decided (Ade, 30 October 2026), in `docs/specs/addenda/providers-and-care.md` §8. Every recommendation accepted, with three additions.**
- **OQ-139:** (a) deducted from later runs, invoiced by exception; 90 days before it goes to a person, tenant-set. Settles OQ-061's open point. **Addition:** only with a basis: an offset flag on the provider agreement, true by default for a medical scheme (Medical Schemes Act s 59(3)) and false otherwise. Without it, the recovery is invoiced. **Compliance still to confirm** applicability and any time limit.
- **OQ-140:** (a) a Health aggregate, using Workflow for tasks and approvals, changing the plan. Disputes stay Workflow cases.
- **OQ-141:** the addendum's measures; providers see nothing at first.
- **OQ-142:** a fixed INSYS CSV layout, plus manual entry.
- **OQ-143:** the case manager and holders of the clinical function only, every read audited. **Addition:** reassigning ends the previous case manager's access, tested.
- **OQ-144:** recorded only in this wave.
- **OQ-145:** a person decides each. **Addition:** never dropped; a write-off needs a second person and a reason.
- **OQ-146:** held from offsets until the dispute ends.

### OQ-147 to OQ-153, OQ-161 Benefit programmes (Wave 5b addendum, 31 October 2026)
**Decided (Ade, 31 October 2026), in `docs/specs/addenda/benefit-programmes.md` §8. Every recommendation accepted.**
- **OQ-147:** INSYS fields on the existing claim API. **Addition:** a switch adapter before go-live (B-012).
- **OQ-148:** record only, checked against the provider register for a pharmacist already in it. Compliance to confirm.
- **OQ-149:** paid at the plan's non-formulary co-payment, per plan, defaulting to rejected.
- **OQ-150:** a person with the clinical function decides each chronic registration.
- **OQ-151:** a per-plan percentage of days' supply, default 10%.
- **OQ-152:** the member pays above the reference price; generics are not required.
- **OQ-153:** a tenant-loaded list, with an import.
- **OQ-161:** the principal member does not see an adult dependant's medicines, chronic conditions or diagnoses; a minor's records stay visible to the principal member. **Compliance to confirm.**

### OQ-054, OQ-058, OQ-154 to OQ-160 Finance and compliance (Wave 6 addendum, 31 October 2026)
**Decided (Ade, 31 October 2026), in `docs/specs/addenda/finance-and-compliance.md` §8. Every recommendation accepted.**
- **OQ-054:** a tenant-set period per record type, from the relationship's end; compliance to give the defaults; anonymising stays a person's act.
- **OQ-058 (tax):** from the existing rates, by product and date.
- **OQ-154:** an exposure limit alerts only.
- **OQ-155:** payables stop at payouts and a report of what is due. F054 stays partial on purpose.
- **OQ-156:** VAT per product through the tax rate records; finance to confirm each.
- **OQ-157:** quote, inception, renewal and claim decision; compliance to confirm wording and points.  A missing text at one of these blocks readiness for each country a product is sold in; other points warn (Ade, 31 October 2026).
  - **Decided (Ade, 25 November 2026; DE-039):** a notice (its type and jurisdiction) counts as acknowledged once its text in force in any one of its languages is acknowledged, in that text's version; a new version in force needs a new acknowledgement. The language acknowledged is recorded. A refusal and an acknowledgement's `outstanding` name each notice in the party's preferred language if a text is in force in it, else the tenant's default if one is, else the only language it is in force in; with several and none of those, no language is chosen (`language` and `textVersion` null) and `availableLanguages` lists those in force, so the person chooses.
- **OQ-158:** parties and policies. **Addition:** open claims and outstanding premiums later (B-013).
- **OQ-159:** 30 days by default; compliance to confirm.
- **OQ-160:** investigators and holders of a fraud function only, every read audited.

### 5a.3 decisions (Ade, 31 October 2026)
All eight in `docs/reports/2026-10-30-wave5a-batch3.md` accepted as recommended, including the credit note posting (debit `1300`).

### OQ-162 Disposed test hosts stay in memory (UTC+14 sweep, 1 November 2026)
- **Seen:** a full integration run in one process failed 2 of 607: a Postgres connection timeout in `WorkflowTests…BR096`, and a 30-second consumer timeout that left no approval in `ApprovalEndingsHoldTests…SEARCH_LOG_HOLD`. Router builds climbed from 63 to about 1,100 seconds across the run. Not a date bug: both passed in that zone straight afterwards.
- **Cause:** a disposed host is never freed. 14 hosts in a row all stayed alive; the heap went from 330 MB to 1.7 GB and builds from 11 to 15 seconds. Heap dumps show what holds them: EF Core's static `ServiceProviderCache`, ASP.NET's rate limiter timers (never stopped, and holding the middleware), and Npgsql's static metrics reporters.
- **Decided:** full local runs use `tools/full-sweep.sh`, a process per CI shard: 607 of 607 in UTC+14, in 28 minutes against 101. No retries or longer timeouts. Freeing the hosts themselves would need reflection into private framework fields, so it was tried and dropped.
- **Still open:** the retention stays. Production has one host, so it doesn't build up there. It may be part of OQ-129's stalls on CI, which isn't shown.

### OQ-163 to OQ-165 From the front end's requests BR-140, BR-144 and BR-145 (14 November 2026)
Checked in code at `e20d29a`. Ade, 14 November: BR-144 accepted as specified, with its open question recorded; BR-145 an open question for Ade and the actuary, with a proposal for the contract; BR-140's readiness check proposed, not built.

**OQ-163: does a partly paid Life claim recover anything from reinsurance? (BR-144) Open.**
- **Today:** a recovery is raised only on the paid loss, as ADR-015 and OQ-063 say ("what was paid × the ceded share"). General settles on its payment (`ClaimPaymentCompleted` → `GeneralClaim.SettleClaim` → `GeneralClaimSettled`). Life raises `LifeClaimSettled` only when the paid total reaches the approved amount (`LifeClaim.RecordPayment`), and Reinsurance recovers only on `GeneralClaimSettled` and `LifeClaimSettled`.
- **So** a Life claim paid in parts (several payees, or a payment held then released) recovers nothing until its last payment, and then recovers on the whole. Nothing in the SRS (REI-001, REI-003), the domain model or ADR-015 says whether each payment should recover its own share.
- **Options:** (a) keep it: one recovery when the claim is fully paid; (b) a recovery per payment, on what that payment paid. (b) needs Reinsurance to consume each payment (a new event or `ClaimPaymentCompleted` with the claim's cession), and the bordereau to show several recoveries per claim.
- **Recommended:** (a) until a treaty asks for (b): it matches the specifications, and recoveries are billed periodically anyway. For Ade, with finance.
- **Ade, 19 November 2026: keep (a) for now.** The question is forwarded to finance and reinsurance; it stays open for their answer.

**OQ-164: the basis of a rated premium: annual, or per instalment? (BR-145) Open, for Ade and the actuary.**
- **Today:** the rating engine has no basis of its own. It reads the frequency only to choose the premium bounds (`RatingEngine`, `RatingStep.Bounds`; ADR-007 step 6), so `MONTHLY` and `ANNUAL` give the same figure. The two lines read that figure differently:
  - **General** takes it as **annual** (`QuotePricing.Frequency = "ANNUAL"`), and Billing splits it into instalments with the product's instalment loading (V0079). Ade's decision of 28 October 2026 (`docs/reports/2026-10-28-wave2-batch6.md`).
  - **Life** takes it as **one instalment** at the proposal's frequency (`LifeProposal.QuotedPremium`: "the premium per instalment at Frequency, from Rating"), billed as it is; Reinsurance annualises it by the number of instalments.
- **So** the same product configuration means 3,050 a year in General and 3,050 a month in Life. A test case's expected premium (`OFT-GD1001-1-T1`, `MONTHLY`, 3,050) passes whatever its frequency, and neither the test case nor the result says which basis it is on. Nothing in the SRS (LIF-005, BIL-001, PRD-008), the domain model or OQ-052 settles it.
- **Questions:** is a rated premium always annual, with modal factors (a loading per frequency) applied after rating, for Life too? Or is the basis set per product?

**Proposal for the contract (BR-145, not built):**
1. **A basis per product version:** `premium_basis`, `ANNUAL` or `PER_INSTALMENT`, in the product's rating configuration, defaulting to today's behaviour per line (General `ANNUAL`, Life and Health `PER_INSTALMENT`), so nothing in force changes. A new numbered migration and a static data field.
2. **The rating result states it:** `premiumBasis` and the `frequency` used, on the calculation view, `PremiumCalculated` and the product's simulation (`SimulatedPremium`), so the console labels "per year" or "per month".
3. **A test case states it:** the test case library gains `premiumBasis`; a case whose basis differs from its product's is refused at validation, and its frequency is then meaningful: under `PER_INSTALMENT`, the expected premium is the instalment.
4. **Later, if the actuary wants modal factors:** a per-frequency factor applied by Rating under `ANNUAL`, replacing General's billing-side instalment loading, with its own test cases.

Recommended: 1 to 3, after the actuary answers OQ-052 and this question; 4 only if they ask. The OpenAPI change is additive (two read-only fields, one optional input).

**The beta check (Ade, 19 November 2026; batch 6, branch `seed-smoke`).** Ade asked that the OFTZA seed's Life premiums make sense as monthly instalments, and that none is an annual figure read as monthly.
- **The sample rates** (`tools/Insys.Seed/OftzaSeed.cs`): premium = sum assured × the age band's rate × 1, plus a policy fee of 50. Funeral 0.002 (18 to 40) and 0.005 (41 to 65); term 0.0004 and 0.0012. Every sample Life policy is rated and billed `MONTHLY`, and every holder is 41 to 65 next birthday (born 1960 + n).
- **The sample Life policies, pinned by `OftzaSeedTests`:**

| Product | Frequency | Instalment | Sum assured | Policies | A year | Of the sum assured a year |
|---|---|---|---|---|---|---|
| `OFT-FUNERAL` | Monthly | 200 | 30,000 | 3 | 2,400 | 8% |
| `OFT-TERM` | Monthly | 1,250 | 1,000,000 | 3 | 15,000 | 1.5% |
| `OFT-TERM` | Monthly | 650 | 500,000 | 4 (backdated, in arrears) | 7,800 | 1.56% |
| `OFT-TERM`, migrated | Monthly | 150 (the source system's) | 500,000 | 2 | 1,800 | 0.36% |

- **Judgement, not actuarial:** as monthly instalments these are plausible for invented sample rates for people aged 53 to 64 next birthday, and read as annual they would be implausibly low (a funeral cover of 30,000 for 200 a year, a term cover of 1,000,000 for 1,250 a year). So no sample Life premium is an annual figure read as monthly.
- **One fix:** the sample arrears were a fixed overdue premium of 100 against instalments of 650. Each is now the policy's own instalment, read from its schedule (`OftzaSeedLines.Instalment`), and the seed test checks none is 100.
- **Left as it is:** the two migrated policies keep their source premium of 150, as a migrated policy keeps what the source system charged (B-013). It is lower than the product's own rate for the same cover.
- **Recommendation, unchanged:** (b), a basis per product version (proposal items 1 to 3), after the actuary answers OQ-052, with modal factors (item 4) only if the actuary asks. **(b) waits for the actuary.**

**OQ-165: readiness should name portal roles that no portal channel covers (BR-140). Decided (Ade, 19 November 2026): yes; built in batch 1.** As built: for each portal feature the tenant is entitled to (`CUSTOMER_PORTAL`, `BROKER_PORTAL`, `PROVIDER_PORTAL`), `CHANNELS` needs a channel in force with that audience, and an allowed row for each channel-scoped function of each role granting that audience's functions (`IPortalRoles`). `IStaffRoles` leaves out roles whose every function is a portal function. No portal function is channel-scoped today (only two payment commands are), so in practice the check is the portal's channel; the per-role rows apply once one is. Test: `OnboardingReadinessTests.APortalTheTenantHas_NeedsAChannelOfItsAudience_AndEachPortalRolesRows_OQ165`.
- **Today:** readiness `CHANNELS` (`Insys.Integration.Infrastructure/Channels/ChannelReadiness.cs`) checks only staff roles on the back-office channel, through `IStaffRoles.InForce`. A role held only by external users isn't a staff role there, and a portal role nobody holds yet is counted as staff. So a tenant can be activated with portals enabled and no portal channel, and every portal call is refused `CHANNEL_NOT_ENABLED` (what BR-140 saw on the sample tenant).
- **Proposed Identity contract** (in `Insys.Identity.Contracts`), from the function catalogue's audiences:
  ```csharp
  /// <summary>Roles in force that grant portal functions, with those functions by audience (CUSTOMER, BROKER, PROVIDER), for onboarding readiness.</summary>
  public interface IPortalRoles
  {
      Task<IReadOnlyList<(string RoleCode, string Audience, IReadOnlyList<string> Functions)>> InForce(Guid tenantId, DateOnly day, CancellationToken cancellationToken);
  }
  ```
  A role whose functions span audiences appears once per audience. Read from `iam.cfg_role_function_assignments` joined to `iam.ref_function_catalogue.audiences`, as `StaffRoles` reads its roles.
- **Readiness then adds**, for each tenant feature `CUSTOMER_PORTAL`, `BROKER_PORTAL` or `PROVIDER_PORTAL` that is enabled: a channel in force with that audience, and for each portal role of the audience an allowed row on it for each of its channel-scoped functions. Missing rows named `ROLE: function (AUDIENCE channel)`, as today's are. `IStaffRoles` leaves out roles whose functions are all portal functions, so the two checks don't overlap.
- **Tests:** readiness lists a portal role with no channel, then a channel without its rows, then clears; a staff-only tenant (no portal features) is unaffected. No OpenAPI change: readiness's `missing` list is free text.
- **Size (Est):** about a day. Waits on Ade's go-ahead.

### OQ-166 and OQ-167 From batch 7.2, AI-2's explanations (15 November 2026)
**OQ-166: which records' state does a refusal explanation read (AIA-039)? Decided (Ade, 15 November): the proposal, four record types to start with.**
- **Today (7.2):** a refusal is explained from its code, the error catalogue's wording and the names of the fields in error. The record the refusal was about (`recordType`, `recordId`) is kept for the basis and the audit, and isn't read.
- **AIA-039 asks** for the record's state as the user may read it. That needs a read hook per record type, in each module's Contracts, returning only allowed structured fields (D-15), checked against the user's permission and scope (AIA-003, AIA-035).
- **Proposed:** start with the record types behind the refusals staff meet most: an approval (its type, status, amount with currency, and whether the caller made it), a billing account (status, arrears bucket, days overdue), a payout batch (status, total, whether the caller built it), and a static data change (table, tier, status, whether the caller made it). Each about half a day with its tests, in a batch of its own after 7.3. Health records stay out (AIA-038).

**OQ-167: who writes and reviews the rest of the error catalogue's wording (AIA-031)? Decided (Ade, 15 November): the proposal; the wording review goes with BR-009 (go-live register row 21).**
- **Today (7.2):** `[ErrorCode]` carries `Means` and `Remedy`, written for 69 of 260 codes: the 39 platform codes, approvals (9), users and roles (14) and static data (7). A code without wording is shown as the plain refusal, with no model call. The wording lives beside each code, the single source of the catalogue; it isn't yet in `integration.ref_error_code_catalogue`, so the console can't show it by itself.
- **Proposed:** the remaining 191 module codes written in two passes (the codes staff meet in daily work first, from the seed's flows), each checked against the code that raises it, then reviewed by the business with the BR-009 wording review (go-live register row 21). Publishing the wording in the catalogue table is a migration and a regenerated `R__error_code_catalogue.sql`; worth doing if the console should show the remedy without an explanation.

### OQ-168 to OQ-177 From the read-scope sweep (15 November 2026)
Raised by the read-scope sweep (`docs/reviews/read-scope-sweep.md`, at `06ecae1`), where `addenda/access-scopes.md` didn't settle which records are scoped or how. **All decided by Ade, 15 November.**

**OQ-168: do premium calculations and rule decisions take a branch? Decided: they take their subject's branch (the quote, proposal, renewal or underwriting case). Until that's built, product only.**
- Today a calculation stores its product and no node; a rule decision stores neither (an underwriting rule set's code names its product). Treating the missing node as out of scope refused every branch-limited reader, so calculations are judged by product only (`AccessScope.WithoutOrgNodes`).

**OQ-169: are documents and holds attached to a record its child records (§1)? Decided: yes. Unattached documents keep classification only.**
- Today holds follow their record (`ILegalHoldTargets`); documents check only classification and purpose.

**OQ-170: are rule decisions, fraud cases, reconciliation exceptions and Finance journals scoped? Decided: the first three through the record they reference. Finance journals aren't scoped.**

**OQ-171: are Reinsurance records scoped? Decided: cessions and recoveries by product. Bordereaux aren't scoped.**

**OQ-172: what does a scoped reader see of tenant-wide records? Decided: reference records are visible. Totals across products (projection totals, compliance returns, report runs, aggregation alerts) are for unrestricted readers only.**
- Covers General risk objects and Health schemes (reference records) and Health provider measures, reviews and statements where they total several products.

**OQ-173: does a product scope apply in ProductFactory? Decided: changes and approvals of products are scoped. Reading product definitions isn't.**
- Product definitions have no node, so the check is by product only.

**OQ-174: are commission entitlements, recoveries and statements scoped? Decided: they are payouts, not scoped (the 24 October addition).**

**OQ-175: does a portal user's product or branch scope apply on top of the relationship? Decided: no. Portal users are scoped by relationship only, the same on every portal route.**
- Today some portal routes also apply the assignment's scope (memberships, a single claim, referrals, invoices) and some don't.

**OQ-176: is a record with neither product nor branch visible to every scoped reader? Decided: no, fail closed. Cases and approvals get a scope source from their subject.**
- Today cases with no product or node, approvals of types with no `IApprovalScopeSource`, and payments whose reference no source covers are visible to, and decidable by, every holder of the permission.

**OQ-177: Health provider recoveries and credit notes refuse a restricted reader with 403. Decided: follow §4, 404 for one record and filtering for lists.**

**OQ-178: in what order are a SETUP change set's tables applied (AIA-086, "in dependency order")? Decided (Ade, 16 November): from the references. Each table goes after the tables of the set it refers to; where nothing orders them, reference data, then master data, then configuration, then by name.**
- Built: `docs/specs/static-data-references.json` maps each catalogue `Ref` type to its table, and the generator emits `StaticDataReferences.g.cs`, failing on an unmapped type. The base and motor packs broke the interim order three times: a reserve type names a posting rule, a notification template its type, and a case type its process. Their full set now applies in the derived order (`AssistSetupSubmissionTests`).
- Below, as first recorded:
- The catalogue's `Ref` fields name domain types (`Ref Account`, `Ref Channel`), not tables, so configuration that refers to other configuration (a notification template to its type, a posting rule to an account) isn't ordered by its references.
- No check at submission or activation reads another table today, so the order decides only what a tenant part-way through the set holds, and never whether a batch is refused. A check that does read another table must come with a table-level order.
- To decide: a mapping from each `Ref` type to its table, kept with the catalogue, from which the order is computed.

**OQ-179: the draft starter packs can't be loaded as they stand (found by 7.7's completeness check). Decided (Ade, 16 November): correct their format, filling in no regulated value. Done for `base.json` and the motor line, listed in `docs/specs/starter-packs/format-corrections-2026-11-16.md`. The country overlays wait on OQ-181.**
- In `base.json` with `line-general-motor.json`, with every value accepted, 16 of the 27 tables have rows the import refuses (checked 16 November, before any database check, which runs only once the fields pass). Some rows hold several records (codes `MONTHLY, ANNUAL`, `CASE_*`, `PR-*`, `(per provider)`), with each record's values under a key of its code. Some leave out fields the table requires (`workflow.cfg_case_types` has no `case_type_code`, `link_types`, `requires_category` or `appeal_route`). Some name fields the table doesn't have (`finance.cfg_posting_rules.transaction_types`).
- `rules.cfg_authority_matrices` `AM` is regulated and empty, so it is Missing even with every overlay approved.
- Until the packs hold one row per record with the table's own column names, a setup from them stops at `ASSIST_SETUP_NOT_READY`. The check lists each row and field. The batch's tests use a small sample pack that loads.

**OQ-180: how does a SETUP change set that can't finish applying end? Decided (Ade, 17 November): it may be abandoned.**
- Under `STATIC_DATA_SETUP_ABANDON`, which is privileged and in no role template.
- Asked with a reason by one person and approved (or declined) by a different one; every step is audited.
- Only while the tenant is onboarding.
- The batches applied stay applied and are listed on the abandoned set; the rest are discarded.
- Readiness runs again, and activation stays blocked until a new set completes.
- Built on branch `setup-abandon` (V0137).
- As first recorded:
- Once approved, a set's batches go in force one by one. A batch whose stored lines no longer match what was approved is refused (its delivery parks, `APPROVAL_NOT_APPLIED`), so the set stays `APPLYING`, and the activation guard and readiness block go-live.
- Nothing in INSYS changes a submitted batch's lines, so this needs an outside change (a direct database edit), but then there is no way out.
- To decide: whether, and by whom, the rest of such a set is abandoned (what is already in force stays, as posted static data is never undone), and which function allows it. It's a permission, so it isn't built.

**OQ-181: how does an overlay give a value an earlier or later layer leaves empty? Decided (Ade, 16 November): merge field by field, where a null means "no change". The layers are base, lines, then country, then the tenant's own approved overlay, which fills only values still empty and never replaces a regulated value from a platform-approved version.**
- Built on branch `setup-layers` (`SetupAssembly`), with the NG and ZA overlays corrected for it.
- Interpretation: a tenant's own version still in draft fills as a platform draft does, never with a regulated value. That is how 7.6 used a tenant's draft, and it keeps "whoever ran a setup with it can't approve it".
- As first recorded:
- **Merge or replace.** The country overlays (`ng.json`, `za.json`) are written to merge their fields into the base row; for example, the calendar row gives only `holiday_calendar` and `time_zone`. The assembly (7.6) replaces the whole row instead, so as written they drop the base row's other fields. Either (a) overlays hold complete rows, a format correction, or (b) the assembly merges fields, a change to 7.6.
- **A line's empty regulated value.** The layers are base, then country, then lines. While the platform's version of a line is approved, a tenant's own version of it isn't used (7.6, "newest approved for every tenant, else the tenant's own"). So a regulated value that the platform line leaves empty, such as the motor line's `rules.cfg_authority_matrices` `AM`, can't be given by any tenant overlay, and every setup with that line stops at Missing.
- 7.7's full-set test therefore uses the fallback route (D-19): the platform approves only the base, and the tenant's own motor version, approved by its compliance officer, gives `AM`.
- To decide: whether a tenant's own approved overlay may give the values a platform layer leaves empty, and in which layer.

**OQ-182: the case notification templates' wording and the APPROVER role's grants (from the format correction). Decided (Ade, 16 November):**
- **Templates:** proposed wording, using only the merge fields the types offer, is in each template's note, marked for compliance review. The body stays null, and so Missing, until compliance reviews it.
- **APPROVER:** the pack keeps no grants. The tenant administrator grants its functions during onboarding.
- As first recorded:
- `CASE_ACKNOWLEDGED_EN`, `CASE_UPDATE_EN` and `CASE_DECISION_EN` use `{subject}` in their body, which these types don't offer, so the import refuses them. It's wording, so it wasn't changed.
- The base's `APPROVER` role loads with no grants. Its list of permission codes is in the row's note. Which functions it gets (ADR-026) is a permissions decision.

**OQ-183: should a static data change request go from Approved to Rejected when its SETUP change set is abandoned? Decided (Ade, 19 November 2026): yes; built in batch 1.** As built: a new transition `Approved -AbandonSetup-> Rejected`, only for a SETUP set's batch approved but not in force; a batch in force is untouched. It is recorded as an addition to domain-model.json's StaticDataChange lifecycle in the lifecycle test, as the other signed-off additions are. V0144's forward-only guard applies to locked static data rows, not to `sdm.change_request`, so it isn't affected. Tests: `StaticDataChangeTests` (two), and `AssistSetupSubmissionTests`' abandon test now expects both batches `REJECTED`.
- When a set is abandoned (OQ-180), a batch whose approval its module refused (the batch it was stuck on) has its drafts discarded. But its change request stays `APPROVED`, because the domain model's StaticDataChange lifecycle has no transition from Approved to Rejected.
- Pending batches are rejected as usual.
- To decide: whether to add "Approved → Rejected: the set was abandoned before it was in force" to the domain model, so the record says what happened.


**OQ-184: what does AI-1 write to its Draft version? Decided (Ade, 17 November): (a), as built.** The Draft gets only the version's own fields, and only Found values of them; the rest stay cited proposals. AIA-021 is unchanged.
- **The gap:** AIA-012 lists the values AI-1 proposes: covers or benefits, eligibility ages, waiting periods, sums assured or limits, excesses, premium frequencies, rate tables. AIA-017 says the Draft version is created "through the same Product Factory API a person uses", and AIA-021 that the AI may change no record "other than the run's own Draft".
- **What the version holds:** a Product Factory version itself holds only its name, its coverages (codes), its effective date, when cover starts, its eligibility rule set and whether arrears are paid before reinstatement (`PUT …/versions/{n}`). Every other value AIA-012 names is static data keyed by the product or its version, in Rating (`rating.cfg_rating_tables`, `cfg_premium_parameters`, `cfg_premium_bounds`, `cfg_rating_test_case_library`), Product Factory (`cfg_product_availability_rules`) and the lines (for example `life.cfg_modal_factors`, `general.cfg_renewal_rules`, `health.cfg_plans_and_options`). Those are written through Static Data's own API, each with its approval.
- **(a), built:**
  - AI-1 writes only the version's own fields, through Product Factory's commands as the user.
  - Every other value is a cited proposal in the run (`draft_item`), with its flag and, for a rate table, the cell-for-cell check. The configurator accepts, edits or rejects it, then enters it through Static Data as now.
  - The field list (AIA-012) is generated from both: the version's fields, and the product-keyed tables of the line.
  - It keeps AIA-021 as written.
- **(b):** as (a), but AI-1 also makes static data drafts for those tables, as the user, so each still needs its own approval. More of the configurator's typing saved. It is a wider write surface, and it changes AIA-021, so it's a change to the specification.
- **Recommended: (a) for 7.4, with (b) to reconsider after 7.5's evaluation.** (b) adds to (a) and replaces nothing.

**OQ-185: the database lets an issued product version's status move backwards (recorded 18 November 2026, seed batch). Decided (Ade, 19 November 2026): (b).** The forward-only guard, as a new migration, on every configuration table, with tests that every move INSYS makes still works and a backward move is refused. This came up checking whether a General policy can reach an unpublished product version (the sweep's A5).
- **Through INSYS, it can't:**
  - A quote takes its version from the versions on sale (`Products.OnSale`: published or effective, in the sale window).
  - A migrated policy is refused unless its version is published (`PolicyMigration`: "isn't a published product version").
  - A version moves only forward: Published to Effective, Withdrawn or Retired (`ProductVersion.Lifecycle`).
  - `Products.Issued` finds all four of those states, whatever the sale window. So `GENERAL_PRODUCT_NOT_AVAILABLE` on an endorsement means data written outside INSYS, which is why it stays a failure (dead-lettered for a person) rather than a park for configuration.
- **The gap:** `sdm.guard_static_version` keeps an approved row's fields immutable but lets `record_status` change to any value. A direct update could set a published version back to `DRAFT`, and every policy on it would then fail on endorsement and claims.
- **Proposal, not built:** the guard refuses a status change on a locked row unless it moves forward in the lifecycle (to `EFFECTIVE`, `WITHDRAWN`, `RETIRED` or `DEPRECATED`), with a test. This is a migration (a new version of the function), so it is for Ade to decide.
- **Options (19 November 2026, for Ade):**
  - (a) Leave it. Only module roles and the owner can write these tables, and INSYS never moves a status backwards. The gap is a direct update by a person or a defect.
  - (b) A new version of `sdm.guard_static_version` that allows, on a locked row, only the forward moves of the two lifecycles, with a test per move, both ways. Reference: Approved to Active, Active to Deprecated or Retired, Deprecated to Retired. Configuration: Approved to Published, Published to Effective, Published or Effective to Withdrawn, Published, Effective or Withdrawn to Retired. An unchanged status stays allowed.
  - (c) As (b), and also audit every status change made outside INSYS.
- **Checked for (b):** INSYS makes only those moves on a locked row: activation, deprecation and retirement in `StaticDataService`, Product Factory through `ProductVersion.Lifecycle`. Both rejection paths, including an abandoned SETUP set (OQ-180), return only pending rows to draft, and a pending row isn't locked. So (b) refuses nothing INSYS does today.
- **Recommendation: (b).** One function covers every static table. A deliberate correction is still possible: as the owner, with the trigger disabled for the change, which is visible.

**OQ-186: may AI-3 map a tenant's documents onto rows the interim reading calls regulated? (7.8, recorded 19 November 2026.) Decided (Ade, 19 November 2026): (a), the recommendation, with a person's approval before anything takes effect.** A mapped value is a cited proposal on the run until the reviewer accepts it, and the SETUP change set's second-person approval (AIA-086) still applies before it is in force. AIA-083 maps the tenant's chart of accounts, approval matrix and role list. AIA-082 says a regulated value with no approved overlay is never filled by the AI. Under D-20's interim reading, a row with no explicit mark is regulated when its class is FINANCE or COMPLIANCE. Every chart of accounts row (`finance.mst_chart_of_accounts`) and every approval authority row (`workflow.cfg_delegation_and_approval_authority`) in the base pack is class FINANCE with no explicit mark, so the AI could map none of AIA-083's first two examples.
- **Options:**
  - (a) Mapped values are the tenant's own facts, cited to its document, not regulated values. "Regulated" means what the law sets: tax, disclosure texts, retention, AML settings (§5A.1). The three AIA-083 tables are mappable whatever their class; every other regulated row stays overlay-only.
  - (b) Mapping only onto rows a pack marks explicitly as mappable, a third mark beside D-20's two. No pack row has it yet, so nothing is mapped until a reviewer adds it.
  - (c) Keep the interim reading: no mapping onto FINANCE or COMPLIANCE rows, so only the role list is mapped.
- **Recommendation: (a).** It matches §5A.1's definition, and keeps AIA-087: every number copied from a cited cell, and a limit only with its currency.

**OQ-187: what may tailoring change, and from what? (7.8, recorded 19 November 2026.) Decided (Ade, 19 November 2026): (a), the recommendation, with a person's approval before anything takes effect.** A tailored value is a proposal until the reviewer accepts it. AIA-082 says the AI "chooses and tailors only values a pack marks as tailorable", and AIA-084 that a Tailored value is "cited to the answer". Neither says which fields of a tailorable row may change, or which answer may change them. No pack row has an explicit `tailorable` mark yet (D-20), so nothing is tailored today.
- **Options:**
  - (a) The mark names what may change: `tailorable` carries the row's columns and the questionnaire answers that may set them, for example `{ "columns": ["zone"], "from": ["timeZone"] }`. The AI chooses only among the values those answers hold, and the verifier checks that each tailored value equals one of them (AIA-087).
  - (b) A plain true or false mark: the AI may change any non-key column of the row, citing any answer. The verifier can then check only that a value appears in some answer.
- **Recommendation: (a).** Each tailored value can be checked deterministically against its answer. (b) leaves the AI to decide which column an answer means.

**OQ-188: what does a mapped role list or chart of accounts produce? (7.8, recorded 19 November 2026.) Decided (Ade, 19 November 2026): the recommendations, with a person's approval before anything takes effect.**
- **Roles:** a role in `iam.cfg_roles_and_permission_sets` carries permissions. A document's role titles say nothing reliable about permissions.
  - Recommendation: a role title maps onto one of INSYS's role templates, chosen by the AI and cited to the title. The role takes the template's permissions only; the AI never chooses a permission. A title with no fitting template is listed as unmapped.
- **Accounts:** the base pack's chart is one placeholder account, `ACC-1100`, and every posting rule posts to it.
  - Recommendation: mapped accounts are added beside the pack's rows, which stay until the reviewer rejects them. Pointing posting rules at the tenant's accounts isn't in AIA-083's list, so it stays the configurator's work, listed as unmapped.
- **Unmapped (AIA-083):** each source line the AI didn't map, by document, page and text, and each mapped value the verifier dropped, with why.

**OQ-189: the minimiser masks account codes such as `GL-4100` in AI-3's documents, so they can't be mapped as written (batch 7.8, recorded 19 November 2026). Decided (Ade, 19 November 2026): (a), with the AI-3 evaluation reporting how many accounts end up unmapped because the privacy filter masked them, as its own figure (`ACCOUNTS_UNMAPPED_BY_PRIVACY_MASK`), so it can be revisited with the tenant samples.** The minimiser (AIA-051), the backstop D-16 keeps behind the identifier check, masks a token of letters, an optional hyphen and digits as a reference number, as policy and claim numbers are (`GL-4100` becomes `[REFERENCE]`). A mapped value's words must be in its quote as sent, so an account whose general ledger code is written that way is dropped (`NOT_IN_QUOTE`) and listed as unmapped. Codes of digits, or with a space (`GL 4100`), pass.
- **Options:** (a) leave it: such a column is the configurator's to fill, listed as unmapped; (b) for AI-3's documents only, not mask a code in a column the tenant's chart names as a code; (c) let the tenant say a document's codes are not personal data, as part of its confirmation (D-16).
- **Recommendation: (a) for now.** The minimiser protects personal data that the identifier check misses; narrowing it needs the security review that 7.4's had. The evaluation on the tenant sample documents will show how often it happens.

**OQ-190: how the provenance report reaches the approver, and whether submission waits on the review (7.5, recorded 19 November 2026). Decided (Ade, 19 November 2026): (b), built.** AIA-020 says the report is "attached to the version and shown to the approver at submission", and §8.1 step 5 that "Interpreted values cannot be left unreviewed". SRS §9.2 says existing modules gain read hooks only, with no behaviour change. Product Factory's submission and Workflow's approval know nothing of Assist, so either requirement needs one of them to change.
- **Built in 7.5:** the report by version, `GET /assist/product-drafts/provenance/{productCode}/{productVersion}`, for the approver's screen, under its own function `ASSIST_PRODUCT_DRAFT_PROVENANCE`. Its summary says whether the review is complete: no Interpreted value undecided, and no version field differing from its decision.
- **Not built:**
  - attaching the report to the approval in Workflow;
  - Product Factory's submission waiting until the review is complete.
- **Options:**
  - (a) As built: the console shows the report beside the approval, and the approver judges an incomplete review. Nothing in the core changes.
  - (b) Product Factory's submission asks an optional check, declared in its Contracts and implemented by Assist, and refuses a version AI-1 drafted while its review is incomplete. With no implementation registered (AI Assist off), behaviour is unchanged. A narrow exception to §9.2.
  - (c) As (b), and Workflow's approval also records the report's hash, so the approver decides on exactly the report they saw.
- **Recommendation: (b).** §8.1 step 5 is a rule, not advice, and (b) enforces it only where AI-1 drafted the version.
- **Built (b):** `IProductSubmissionCheck` in Product Factory's Contracts, asked by its submission for approval; Assist's `ProductDraftSubmissionCheck` refuses a version AI-1 drafted with `PRODUCT_AI_REVIEW_INCOMPLETE` (422) while an Interpreted value (version field, rate table, rule or simulation case) is undecided or a version field differs from its decision. Recorded in the addendum's §9.2 as the second narrow exception.
- **Closed (Ade, 19 November 2026):** the hold applies to every version AI-1 drafted, whether or not the tenant has AI Assist today. Reading a run and deciding its values moved to a new function, `ASSIST_PRODUCT_DRAFT_REVIEW` (an action under Product Factory's `PRODUCTS` screen, no feature, in the product manager's template), so a review can always be finished, also after AI Assist is turned off. Starting a run stays `ASSIST_PRODUCT_DRAFT_RUN`'s, under `AI_ASSIST`. Tested: a version drafted with AI Assist on, then the entitlement ended, is refused until its review is finished without AI Assist, then submits.
- **The run needs the review (Ade, 19 November 2026):** `ASSIST_PRODUCT_DRAFT_REVIEW` stays in the product manager's template as built, and a role granted `ASSIST_PRODUCT_DRAFT_RUN` must also hold it. Identity's one rule, `FunctionRequirements` (the catalogue has no "requires" field), applied wherever a role's functions are set:
  - a grant of `iam.cfg_role_function_assignments` submitted, alone or as a line of an import: `ASSIST_PRODUCT_DRAFT_RUN` only while the role holds the review, in force or on its way, for as long as the grant runs (`FunctionRequirementGuard`, a set guard);
  - the review ended by a version with an end date, or deprecated, withdrawn or retired, while the role keeps the run: refused (the set guard, and a new removal guard that static data runs before deprecating or retiring a code);
  - the first administrators' functions (`ProvisionTenantAdministrators`);
  - the role templates: no template holds the run without the review (tested).
  - Refused with 422 `ASSIST_RUN_NEEDS_REVIEW`. The SETUP import of `iam.cfg_roles_and_permission_sets` grants no functions (OQ-192), so it needs no check.
  - **Left open:** the run's grant can be submitted while the review's is still awaiting approval. If the review is then rejected and the run approved, the role holds the run alone. Its holder can start a run but not read it, which widens nothing; a new submission of either is checked again.
- **The report's function:** under Product Factory's `PRODUCTS` screen, with no feature, in the product manager's, compliance officer's and auditor's templates (Ade, 19 November 2026).

**OQ-191: where AI-1's real evaluation set is kept (7.5, recorded 19 November 2026). Decided (Ade, 19 November 2026): (a).** D-7's documents come from an insurer, with written permission, and this repository is public. So neither the documents nor the expert's expected values can be committed. `docs/evaluation/ai1-evaluation-set.json` holds only the format and an invented case, and the evaluation tool reports every §4.3 measure as WAITING.
- **Options:**
  - (a) A private repository or storage bucket that only the evaluation job can read, with the set's path given to the job.
  - (b) Kept by Ade, and attached to each manually started run, then deleted with the run.
- **Recommendation: (a),** so each run uses the same set, and its access is recorded. Reading the documents in the job is built once this is decided.
- **Decided (a), changed by Ade on 19 November 2026 to two private repositories:**
  - `Babs76/insys-ai1-eval` holds the set (D-7's documents and the expert's expected values), read with a read-only deploy key whose private half is the `assist-eval` Environment's secret `AI1_EVAL_DEPLOY_KEY`.
  - `Babs76/insys-ai1-eval-results` takes each run's per-case review file under `reviews/<run id>`, on its own commit, written with its own deploy key with write access, secret `AI1_EVAL_RESULTS_KEY`.
  - Both secrets are in the `assist-eval` Environment only. The job can't change the set, and can write only results. The steps are Ade's: `docs/runbooks/ai1-evaluation-data.md`.
- **Hold:** nothing from D-7 goes anywhere until Ade confirms the insurer's permission covers processing by Anthropic in the US region.
- **The per-case review file:** never an artifact, never in any log. Whether the domain expert gets read access to the results repository, or Ade sends the file, is Ade's decision for later.
- **Not built:** the job's read of the private set and its write of the review file.

**OQ-192: how a mapped role gets its template's functions (batch 7.8, recorded 19 November 2026). Decided (Ade, 19 November 2026): (a), the role is created by the SETUP change set and its functions are assigned afterwards through Identity.** OQ-188 (decided) maps a role title onto a role template and never onto permissions, so the mapped row of `iam.cfg_roles_and_permission_sets` is the template's code with the title as its label. But a role's grants are its role-function assignments (ADR-026), which no pack holds today, and the SETUP change set doesn't create them, as it doesn't for a pack's own roles (base.json's `APPROVER` note).
- **Options:** (a) as now: the role is created, and its functions are assigned afterwards through Identity, from the template, by the tenant administrator; (b) the SETUP change set also carries the template's role-function assignments for each mapped role, as their own batch.
- **Recommendation: (a) for 7.8, and (b) with the packs' own role assignments, when the packs carry them.** (b) touches who may grant what (segregation of duties, privileged functions), which is Identity's to check.

**Batch 7.8: what a new AI pass does to decided values, and four choices made while building (Ade, 19 November 2026, decided).**
- **A new pass replaces only undecided values** (Ade chose this over refusing a pass while decisions exist). A value a person accepted or rejected stays as decided, from the pass that made it, with its audit; the new pass's proposal for that row isn't recorded. Undecided values from the last pass are replaced or, if the new pass doesn't propose them again, taken out of the draft (mapped) or returned to the pack's value (tailored).
- AI-3's values have two decisions, ACCEPTED and REJECTED (SRS §8.3, AIA-084, AIA-085, as 7.6 built the wizard). Editing a value is AI-1's (§8.1, step 5), so there is no edited AI-3 value to keep.
- **Accepted as built:**
  - mapped rows' codes are `ACC-<account code>` and `AUTH-<transaction type>-<role>`, and a role's code is its template's;
  - a pass tailors at most one column of a row, so its citation names one answer;
  - a new pass replaces the last one's results, as above;
  - the checker's columns for the three tables, now pinned to `docs/specs/static-data-catalogue.json` and the generated import fields by `SetupMappingTargetTests`. The tables are static data, so they are in the catalogue rather than `docs/specs/database-tables.json`.

### OQ-193 to OQ-196 From batch 1 (19 November 2026): items that need Ade's decision before they are built
**OQ-193: cancelling a Life policy (register row 32). For Ade and the business (PPR).** The row asks for cancellation in the cooling-off period with the premium refunded, and termination at the policyholder's request for a policy without cash value, each with its reason code, the schedule stopped, notices and audit, and a refund through Billing. It also says the business must confirm the cooling-off period and refund rules. Nothing in INSYS holds them: the only trace is the `COOLING_OFF` notice text sample in `channel.cfg_disclosure_and_notice_texts`; no static data table has a cooling-off period, and neither the SRS nor the domain model has a Life cancelled state.
- **To decide before building:**
  1. The cooling-off period: a number of days per product version (a new field, so a migration), or one per tenant, or per country.
  2. From when it runs: issue date, delivery of the policy document, or the start of cover.
  3. The refund inside it: every premium paid, or less any claim paid or cost of cover.
  4. Termination at the policyholder's request outside it: refund of nothing, of the unexpired part of the paid period, or per product.
  5. The new states: one `Cancelled` (cooling-off) and one `Terminated` (request), or one state with the reason code.
  6. Whether either needs a second person (maker-checker), as money leaves.
  7. Commission and reinsurance: clawback of commission paid, and the cession ended, as General's cancellation does (REI-003)?
- **Proposed once decided (Est 3 to 4 days):** commands `CancelInCoolingOff` and `TerminateAtRequest` on the Life policy, with reason codes from `life.ref_termination_reason_codes`; Billing's schedule stopped and a refund request through its existing path; the notice and audit; commission and reinsurance by event, as for General.

**OQ-194: the facts a Life rule decision reads (register row 33). For Ade.** The row asks that, for an eligibility or underwriting decision on a proposal or case, Rules read the facts from the subject, not from the request. Today `POST /rules/decisions` takes `inputs`, and the console, the seed and the tests send them (for example `age_next`, `sum_assured`). A rule set's conditions name their variables freely, so there is no agreed list of facts Life can supply.
- **To decide:** the fact vocabulary Life supplies for `LIFE_PROPOSAL` and `LIFE_UNDERWRITING_CASE`, and its names. Candidates from what Life holds: `age_next` (age next birthday on the business date), `sum_assured`, `product_code`, `frequency`, `term_years`, `smoker` and the disclosed medical answers. Medical answers are special category data: they would stay in Rules' decision record, which holds inputs today, and never in an event or log.
- **Proposed once decided (Est 2 to 3 days):** Life's Contracts gain `ILifeRuleFacts.For(subjectType, subjectId)`; for these two subject types `POST /rules/decisions` refuses caller `inputs` (or ignores them; to decide) and evaluates the facts Life gives; readiness names a rule set in force that reads a variable outside the vocabulary. A breaking change for the console and the seed, announced in contract changes.

**OQ-195: the fourth segregation rule (register row 34). For Ade.** The row says INSYS checks segregation per role, not across a user's roles. That's no longer so: since ADR-026 a user's assignment is refused when the new role's functions and those the user already holds through any role meet a `BLOCK` rule (`UserAccount.AssignRole`, `SEGREGATION_OF_DUTIES`). But the rules are pairs of functions in the tenant's own `iam.cfg_segregation_of_duties_conflict_rules`, and tenant roles aren't linked to the templates they were made from, so "no user holds `LINE_CONFIGURATION_MANAGER` together with `GENERAL_UNDERWRITER`…" has to be written as function pairs.
- **To decide:** which functions stand for each side. The proposal: each line's configuration maintain and approve functions (`SD_*_MAINTAIN` and `SD_*_APPROVE` of `CONFIG_LIFE`, `CONFIG_GENERAL` and `CONFIG_HEALTH`) against each template's deciding functions (underwriting decisions, claim assessment and decisions). That is several dozen pairs.
- **And where they live:** (a) in `RoleTemplates.SodRules`, so templates and the addendum carry them, and in the starter packs' segregation rows, so a tenant starts with them; or (b) only in the starter packs.
- **Size once decided (Est about 1 day):** the pairs, the template test (no template breaks them) and an assignment test.

**OQ-196: a case screen's function on the case reads (BR-100 / GAP-101, front-end request 182). For Ade: it changes ADR-026's sign-off decision 3.** The registry already lets one endpoint require any one of several functions (`RequiredFunctionMetadata(params string[] Codes)`), but only for functions of different audiences: "only portal functions share an operation, one per audience (sign-off decision 3)" (`FunctionRegistry.Declare`). The case reads (`GET /workflow/cases`, `/{id}`, its messages and documents) are declared only under `SERVICE_COMPLAINTS`, so a role holding only `SERVICE_DISPUTES` or `SERVICE_ENQUIRIES` doesn't get them.
- **Sized:** about half a day to a day.
  - The registry allows staff functions to share an endpoint when they are screens of one family (the case screens), under a list in code.
  - The case reads are declared under each case screen.
  - The catalogue, `x-function` and the OpenAPI list every function.
- **Risk:** `x-function` becomes a list on those operations, which the front end's coverage tools read as one value. The permission check is the existing any-of. No migration.
- **To decide:** amend sign-off decision 3 for the case screens (recommended), or give each family its own read endpoints (more endpoints, no ADR change).
- **Decided (Ade, 20 November 2026): each family its own read endpoints; no change to ADR-026. Built** (branch `br100-case-reads`): for each case screen other than complaints, a list and a case under that screen's function alone, limited to its cases (`CaseScreens`, `CaseEndpoints.ScreenReads`; contract changes, "BR-100"). The complaints screen keeps the unfiltered reads. Test: `CaseTests.EachCaseScreen_ReadsOnlyItsOwnCases_UnderItsOwnFunction_AndIsRefusedTheOthers_BR100`.
  - **The gap found after the build:** a `CLAIM` link carried no line, so a Health claim appeal linking only its medical claim (`cases.md` §2) was under `CLAIM_APPEALS`, not `HEALTH_CLAIM_APPEALS`, and was not hidden from staff without `medical_claim.read`, against `cases.md` §9 ("readable only by those who may read Health claims").
  - **Decided (Ade, 20 November 2026): option (B), by the case's line. Built** (branch `br100-case-reads`, V0148):
    1. A `CLAIM` link records its claim's line (`workflow.case_link.claim_line`: `GENERAL`, `LIFE` or `HEALTH`) when it is added, from the claim modules' public query `ClaimsFramework.Contracts.IClaimLineSource`, which General, Life and Health each implement for their own claims (whether the module holds the claim ID; nothing else is read).
    2. Existing links are filled in by the `CASE_TIMELINES` job through the same query (`CaseTimelineJobs.ResolveClaimLines`, one case per transaction, up to 500 cases a run), as Workflow can't join other schemas (ADR-001).
    3. A line that can't be worked out (no module holds the claim, a query fails, the link predates the job's run) is null, and the case is treated as Health: hidden from staff without `medical_claim.read`, and under the Health screens. Fail closed.
    4. The screens: `CLAIM_DISPUTES` disputes linked to a General or Life claim; `CLAIM_APPEALS` appeals linked to a General or Life claim; `HEALTH_CLAIM_APPEALS` appeals linked to a Health claim or one whose line isn't known, or with a `MEMBERSHIP`, `PROVIDER`, `REMITTANCE` or `PAYMENT_RUN` link, or raised by a provider; `PROVIDER_DISPUTES` unchanged (a `PROVIDER`, `REMITTANCE` or `PAYMENT_RUN` link, or raised by a provider). `CaseAccess.IsHealth` and the staff read filter treat a `CLAIM` link with line `HEALTH` or null as Health.
    - Tests: `CaseTests.AHealthClaimAppeal_LinkingOnlyItsClaim_IsHiddenWithoutMedicalClaimRead_Cases9`, `AGeneralClaimAppeal_RecordsItsLine_AndIsUnderClaimAppeals_NotHealthClaimAppeals_OQ196`, `AClaimAppeal_WhoseLineIsUnknown_FailsClosed_AsHealth_OQ196`, `TheCaseTimelinesJob_FillsInTheLineOfExistingClaimLinks_OQ196`.
  - **Still unspecified (TODO(spec)), for confirmation:**
    - A dispute linked only to a Health claim (no provider link, not raised by a provider) is under no claim or Health screen: only `SERVICE_DISPUTES` (and the complaints screen's reads), with `medical_claim.read`. The decision names no Health screen for claim disputes; `cases.md` §9 has none either.
    - ~~Opening a case answers with the case as its reader sees it, so staff without `medical_claim.read` who open a case linking a Health claim (or one whose line isn't known) get 404 although the case is opened, as already for the other Health links. The OFTZA seed's provider dispute, opened by the customer service agent, is such a case.~~ Decided and built: the receipt, below.
  - **The 404 after opening a case the caller can't read: decided (Ade, 21 November 2026), and built** (branch `oq196-receipt`). The problem: `POST /workflow/cases` opened the case, then read it back as the caller, so staff without `medical_claim.read` who opened a Health-linked case (`cases.md` §2 names the Health links; §9 makes such cases readable only with `medical_claim.read`; §11 lists the create) got 404 although the case was opened; the idempotency filter keeps any answer below 500, so a retry with a new key opened a second case.
    - **Ade approved, 21 November 2026:** when the caller can't read the case they just opened, answer `201 Created` with `Location: /api/v1/workflow/cases/{id}` and a receipt carrying only the case's id, its reference and its status, with no ETag and nothing else of the case; `readable: false` tells it apart from a `CaseView`. A caller who can read the case keeps the full `CaseView` and its ETag, unchanged.
    - **As built:** `CaseOpenedReceipt` (OpenAPI schema `WorkflowCaseOpenedReceipt`, the module prefix every Workflow schema has): `{ "id": "<uuid>", "caseNumber": "<string>", "status": "<CaseStatus>", "readable": false }`. `caseNumber` and `status` are `CaseView`'s own names and types (`WorkflowCaseStatus`). The endpoint still reads the case with `GetCase` as the caller; only when that is NotFound does it answer the receipt, built from what the command committed (`OpenCase` now returns `OpenedCase(Id, CaseNumber, Status)`), so there is no new read path that skips the caller's visibility. A case outside the caller's scope (F103), also 404 to them, gets the receipt too. `CaseView` is unchanged: it carries no `readable` field. A retry with the same `Idempotency-Key` replays the same 201 receipt through the idempotency filter. The 201 is documented as `oneOf` `WorkflowCaseView` or `WorkflowCaseOpenedReceipt` (`ProducesAlternative`, a new building block in `BuildingBlocks.Api`), and the operation's description says when each comes back. The OFTZA seed's provider dispute now expects the receipt (its 404 catch is gone).
    - Tests: `CaseTests.OpeningACaseTheCallerCannotRead_Answers201WithOnlyItsReceipt_AndNoETag_OQ196`, `ARetryOfAnOpeningAnsweredWithAReceipt_ReplaysTheSameReceipt_AndOpensOneCase_OQ196`, `OpeningACaseTheCallerCanRead_StillAnswersTheCaseViewWithItsETag_OQ196`; `OftzaSeedTests`.
  - The case's documents, from the Documents module, and the case actions are unchanged; BR-100 named the reads.

**OQ-197: segregation of duties, the baseline and what is still open (SRS-002; the front end's capture, 20 November 2026). Decided by Ade, 20 November 2026; built on `sod-seed` and `sod-baseline`.** Built on branch `sod-seed`, approved for merge: the OFTZA seed puts the role-templates addendum's three BLOCK rules in force (`SOD_CLAIM_PAYMENT`, `SOD_PAYOUT_BATCH`, `SOD_PAYEE_ACCOUNT`) before any role or user, and a role's function grant is refused at submission, alone or as a line of an import, when the role would then hold both functions of a BLOCK rule in force (422 `ROLE_SEGREGATION_OF_DUTIES`, `RoleSegregationGuard`).
- **What the checks were driven by on `sod-seed`:** only the tenant's rows in `iam.cfg_segregation_of_duties_conflict_rules`. With none in force (every tenant until now, OFTZA included), nothing is refused. The assignment check (`UserAccount.AssignRole`, 409 `SEGREGATION_OF_DUTIES`) already used them; before this branch, a role's grants weren't checked at all, even with a rule in force. On `sod-baseline` the platform baseline is added (below).
- **What the SRS says:** SRS-002 is titled "Segregation of duties", but its text asks only for "configurable maker-checker controls for sensitive operations" (product publication, underwriting overrides, claim approval, payment release, financial adjustments, privileged user administration). No SRS text names conflicting function pairs or asks for a baseline every tenant gets. The three pairs come from the role-templates addendum (`RoleTemplates.SodRules`); the baseline is Ade's decision below.
- **Known gap in the grant check, as it was on `sod-seed`:** `RoleSegregationGuard` compared only the role's own grants, so a grant adding one side to role X when a user holding X already held the other side through role Y wasn't caught. Closed on `sod-baseline` (below), together with the action-time check.
- **Ade's decisions (20 November 2026), not yet built:**
  1. **A platform baseline:** the three rules are a baseline every tenant has, which no tenant can retire or weaken; a tenant may add its own. Before enforcing them on an existing tenant, INSYS reports which users already hold both sides.
  2. **Blocked on the release or verify side only:** a user holding both sides is refused only the release or verify function's actions (`CLAIMS_RELEASE_INSTRUCTION`, `PAYMENTS_RELEASE_BATCH`, `PARTY_BANK_ACCOUNT_VERIFY`), not the draft, build or add side. Such users are listed, so that they come up in an access review.
  3. **The action-time check is the priority item, ahead of beta.** It closes the gap above.
- **Built on branch `sod-baseline` (20 November 2026), Ade's decisions 1 to 3 and the listing:**
  - **The baseline, one source:** `SegregationOfDutiesBaseline` (Identity's domain) holds the three rules, with codes `SOD_CLAIM_PAYMENT`, `SOD_PAYOUT_BATCH` and `SOD_PAYEE_ACCOUNT`; `RoleTemplates.SodRules` is made from it, and `OftzaSeedTests` pins the seed's rows to it. Wherever rules are read (assigning a role, a role's grant, the action-time check, the listing), the baseline is combined with the tenant's rows. A tenant's row on a baseline pair, in either order or as WARN, adds nothing: the baseline decides, in its own order.
  - **The baseline is protected:** `SegregationBaselineGuard` (an `IStaticChangeGuard` and `IStaticRemovalGuard`) refuses a row on a baseline pair submitted as WARN or with an end date, a new version moving a baseline row to another pair, and deprecating or retiring one: 422 `SEGREGATION_BASELINE_PROTECTED`. A tenant's rules on other pairs are its own, WARN included.
  - **The action-time check:** `PrincipalResolver` reads the tenant's BLOCK rules in force with the user's functions, from all their role assignments in effect. Of each BLOCK rule whose two sides the user holds, function B is taken out of the usable functions, with its permissions unless another usable function gives them, and its refusal becomes 403 `SEGREGATION_OF_DUTIES_BLOCKED`. The function check (`FunctionChecks`) refuses it at every operation carrying it and audits the refusal (`ACCESS` / `SegregationOfDutiesRefused`, IAM-006). `PARTY_BANK_ACCOUNT_VERIFY` has no operation of its own, so Workflow's decision on an approval naming `bank_account.verify` gives the same refusal and audit. The menu leaves the refused function out. Function A still works.
  - **TODO(spec): which side of a tenant's own rule is refused.** For the baseline, the release or verify side (Ade). For a tenant's own rule, the side refused is function B of its row, so **the order of a tenant row's pair decides which side is blocked**. SRS-002 doesn't say; a tenant that wants the other side refused swaps the pair.
  - **The grant check across users:** `RoleSegregationGuard` also refuses a grant giving role X one side when a user holding X (an assignment active or waiting for approval, whose period meets the grant's) already holds the other side through another role: 422 `ROLE_SEGREGATION_OF_DUTIES`, naming the other role.
  - **Not re-checked at approval or activation:** the static data flow has guards at submission (`IStaticChangeGuard`, `IStaticSetGuard`, `IStaticSubmissionGuard`) and at deprecation and retirement (`IStaticRemovalGuard`) only. Activation and the approval's outcome run no module rule, and adding one would be a new building block (with the import's activation as well), so it isn't built. The action-time check closes the gap: a user who ends up holding both sides that way is refused the release or verify side.
  - **The listing for access review:** `GET /identity/access-reviews/segregation-conflicts` (`IdentityListSegregationConflicts`), read only, under `access_review.read`: each user holding both sides of a BLOCK rule in force today, the rule, its two functions, the one refused, whether it is the baseline, and the roles giving each side. **It reuses the existing screen function `IDENTITY_ACCESS_REVIEWS`: no new function code, role or template, but the screen now covers one more read operation, so whoever holds it sees the listing. Ade, 20 November 2026: acceptable under `IDENTITY_ACCESS_REVIEWS`, provided only the tenant administrator, the auditors, the Health auditor and the compliance officer hold it among the seeded roles and templates.** The holders are TENANT_ADMIN and AUDITOR (its `*` screens) in a business tenant, and PLATFORM_ADMIN in the operator tenant (the function's audiences are staff and platform); the Health auditor and the compliance officer don't hold it. PLATFORM_ADMIN is outside Ade's list, so it went back to Ade before merge.
  - **Access review items are flagged:** each item carries `segregationConflicts`, the rules in force today whose two sides its user holds with the item's role giving one.
  - **Before enforcing on an existing tenant:** the listing is the report of who will be refused (decision 1). Every tenant is enforced from the deploy that carries this branch, so read it on each existing tenant before that deploy (the handover says so). The OFTZA seed holds no such user (`OftzaSeedTests`).
- **First administrators (OQ-099, proposed 21 November 2026, held for Ade):** the same baseline check on a new tenant's `TENANT_ADMIN` functions, when asked for and when approved.
- **Still open, proposals (after beta, Ade 20 November 2026):**
  - **A tenant's own rule names the side to refuse** (Ade, 20 November 2026: proposal). Today the order of the row's pair decides it: function B is refused (TODO(spec)). Proposed: the rule row says which of its two functions is refused to a user holding both, so the order no longer carries meaning. It needs a new column on `iam.cfg_segregation_of_duties_conflict_rules`, so a numbered migration; the baseline's three rules keep the release or verify side.
  - The same check again at approval and activation (above): a module rule at activation would be a new static data building block.
  - A privileged assignment checked again when it is decided.
  - Release of a claim payment instruction or a payout batch refused when the person releasing drafted or built it (`MAKER_CHECKER_SAME_PERSON`); approval already refuses them. Outside SRS-002's text, as is anything beyond Ade's decisions.

**OQ-198: copying a role template into a tenant's own role (BR-088; the front end's capture, 20 November 2026). Decided by Ade, 20 November 2026: build it after beta.** The role-templates addendum says a tenant copies a template into its own role, but there is no API for it: only `GET /identity/role-templates` and `GET /identity/role-templates/{code}` (which, with `?tenantId=`, shows the functions the tenant can't hold).
- **Proposed:** `POST /identity/role-templates/{code}/copy` with `roleCode`, labels, `changeReason` and functions to leave out, and an `Idempotency-Key`. It creates the tenant's role (`iam.cfg_roles_and_permission_sets`) and its function grants (`iam.cfg_role_function_assignments`) under one approval. It refuses functions the tenant can't hold (`FunctionHolding`), and a copy that breaks a segregation-of-duties rule in force (OQ-197).
- **Today's workaround:** create the role (`POST /identity/static/roles-and-permission-sets`, one approval), then import its grants (`POST /identity/static/role-function-assignments/imports`, one more approval): two approvals.

**OQ-199: a per-record rule that the person who recorded a due diligence check can't decide a hit raised from it, even holding both functions (`PARTY_RUN_DUE_DILIGENCE_CHECK` and `PARTY_REVIEW_SCREENING_HIT`). Proposed for after beta (Ade, 21 November 2026); not built.** TODO(spec): neither FICA nor `docs/specs/addenda/due-diligence.md` requires it.
- **What exists today:**
  - The role templates split evidence from deciding (`role-templates.md`, signed off by Ade, 21 November 2026): the underwriters and the membership administrator record checks; only the compliance officer reviews hits. A tenant's own role may still hold both functions: no segregation-of-duties rule (baseline or template) pairs them.
  - Maker-checker on the enhanced approval (`DUE_DILIGENCE_ENHANCED`, OQ-126): the requester can't approve it.
  - BR-109 (`EnhancedApprovalContributors`): nobody who recorded a check or reviewed a hit since the party was last cleared, or completed its current periodic review (OQ-138), may give its enhanced approval.
- **What the code does on hit review (checked 21 November 2026):** nothing stops the recorder deciding the hit. `ReviewScreeningHit` (`src/Modules/Party/Insys.Party.Application/DueDiligence.cs`) needs only `due_diligence.review_hit` on the route; `DueDiligence.ReviewHit` (`src/Modules/Party/Insys.Party.Domain/Parties/DueDiligence.cs`) checks only that the hit exists and is open. A hit doesn't record who ran the screening that raised it beyond its check (`due_diligence_check.checked_by`), and the reviewer isn't compared with it.
- **Proposed:** refuse a hit's review by the person whose check raised it (the screening's `checked_by`; a screening run by the platform or a job has no person and stays open to any reviewer), with its own error code, audited. A new rule in the Party domain, no migration.

### OQ-200 Money group: what failed payouts, credited recoveries and discarded dead letters do at their edges (24 November 2026)
- **Status:** accepted for beta as built (Ade, 25 November 2026). Each stays marked `TODO(spec)` in the code. The Finance posting of clawback invoices is must-fix before go-live (go-live register row 41, FIN-001, FIN-005).
- **Health recovery, invoice fully credited (DE-009):** treated as the invoice being withdrawn, not the debt forgiven. What the invoice had collected is settled; the credited amount stays owed; the recovery returns to Open for review (write-off with a second person, or reverse, as before). Alternative: a full credit forgives the debt.
- **Health recovery, partial credit:** the balance falls by the credit and stays credited, with no Health write-off. Confirm the credited part is forgiven.
- **Health recovery, re-invoicing:** an Open recovery whose invoice was fully credited can't be invoiced again (409): Billing schedules one invoice per recovery.
- **Health recovery, reversal after a withdrawn invoice:** repays the offsets taken, not what the invoice had collected.
- **Cancelling a failed payout:** a refund can be cancelled (its money kept as credit); a remittance or case redress can't (no rule given).
- **Retry account:** a remittance or redress retry with no account named pays the previous account again; Payments or the payout fails it if that account is no longer active. A refund retry checks the account's payability at request.
- **Late success:** a payment that succeeds while its retry waits for approval leaves the request; a later grant parks as APPROVAL_NOT_APPLIED, a rejection clears it.
- **Finance postings:** a commission clawback invoice (DIST_CLAW) is not posted, as a Health recovery invoice isn't; should it post to a commission receivable? A credit note on a Health recovery invoice posts PREMIUM_CREDITED, though the invoice itself posted nothing.
- **Clawback invoice to an intermediary with no billing account:** parks (CollectionMethodNotInForce): no setting names an intermediary's collection method. The `invoiceDue` list filter lists by age only, not a terminated intermediary's statements early.
- **Credit note approved with nothing outstanding:** the request lapses and nothing is credited (money owed back is a refund's job).
- **Dead letters made by the ledger** (`ledger:<consumer>`): judged money or not by their event type's module prefix (a `payment.*` event is money).

### OQ-202 My work: which queues a person serves, and the step after an approval (25 November 2026)
- **Status:** open, for Ade. Built as stated in `docs/specs/addenda/my-work.md` (DE-025, DE-044, DE-045); the number may move at merge.
- **Configured queues name no role.** A queue from `workflow.cfg_task_types_and_work_queues` (and `DEFAULT`) reaches a person only when its code is a role code, or the process is in the `WorkServers` table (a function that does what the task asks). Proposed: a `serving_role` (or function) column on the queue row, a static data change.
- **Queue codes of the new steps** are the role templates' names (CLAIMS_MANAGER, FINANCE_MANAGER, FINANCE_OFFICER, LIFE_UNDERWRITER, GENERAL_UNDERWRITER); a tenant's own roles see them through the serving function instead.
- **Closing a "build a payout batch" task** happens when a batch takes the payout; if that batch's release is later rejected and the payout returns to waiting, no new task opens.
- **Ordering:** a next step whose record moves on by itself before Workflow processes the grant (a redirected claim payment released at once) can leave its task open; a person completes it ("done").
- **Informational outcome:** "closes when opened" is the console calling complete when the requester opens it; no read endpoint changes state.

### OQ-204 Static data: discarding a draft its maker left untouched (DE-016; 25 November 2026)
- **Ade's rule (25 November 2026):** anyone holding the table's maintain function may discard a draft that has been untouched for N days. N is a tenant setting, default 7. Discarding someone else's draft needs a reason and is audited. Built on branch `stale-draft-discard` (V0159); the number may move at merge.
- **Status:** decided (Ade, 25 November 2026), except whether reading a draft counts as touching it, the maintain function as built, and a draft a rejection returned. Those are open, built as described.
- **The clock (decided, Ade, 25 November 2026):** 24-hour periods from the last change, by the server clock (IClock), not calendar days in the tenant's time zone. The draft becomes discardable by others at `max(created_at, edited_at) + N × 24 hours`.
- **Telling the maker (decided, Ade, 25 November 2026):** the maker is told who discarded the draft, when and why: `sdm.StaticDataDraftDiscarded` through the owning module's outbox, which Workflow turns into an informational STATIC_DRAFT_DISCARDED task assigned to the maker (the APPROVAL_OUTCOME mechanism, DE-044; there is no other notice path). Only when the discarder isn't the maker; a seeded draft (no user as maker) tells nobody.
- **A second person (decided, Ade, 25 November 2026):** none. One maintainer discards, with a reason, audited (DiscardStaleDraft: reason, makerId, daysUntouched, staleDraftDiscardDays).
- **Bounds on N (decided, Ade, 25 November 2026):** at least 1 (CHECK in V0159, 422 below). No upper bound was given: `TODO(spec)`, any integer is accepted.
- **The global tables (decided, Ade, 25 November 2026):** the platform operator's global drafts use the operator tenant's own setting, as Tier 2 maker-checker for global changes is the operator tenant's.
- **Which time counts as "touched" (decided in part, Ade, 25 November 2026):** `edited_at` on every static table is accepted. It only adds fields, and it ships with the front end's next repin. V0159 adds it to every static table that `sdm.guard_static_version` guards, set when the maker edits the draft, so creation and edits count. Nothing else changes a draft that may be discarded, because submitting moves it out of draft. Still open: confirm that reading it, or opening it in the console, does not count.
- **The maintain function (open, as built):** the route already requires `SD_<module>_MAINTAIN` (the table's catalogue module's maintain function) with the `static_data.update` permission; the function, not the permission, is what decides, so the maintain function of another module (which also grants `static_data.update`) is refused with 403 FUNCTION_NOT_GRANTED.
- **Changing N (decided, Ade, 25 November 2026, option (c)):** `STATIC_DATA_CHANGE_STALE_DRAFT_DAYS` is not privileged. It goes to every template holding the static data governance settings screen (`STATIC_DATA_GOVERNANCE`) that may act: TENANT_ADMIN and PLATFORM_STATIC_DATA_STEWARD. AUDITOR holds the screen read-only, so it gets no action. `PUT /static-data/settings/stale-draft-discard-days`, with `governance_setting.update`, is audited, needs If-Match and takes effect at once, with no approval.
- **Refusal before N days (decided, Ade, 25 November 2026):** keep the new 409 `STATIC_DRAFT_NOT_STALE` with `discardableFrom`. It replaces 403 `STATIC_MAKER_ONLY` for a maintainer who isn't the maker. It is noted for the front end in `docs/api/contract-changes.md`.
- **A draft a rejection returned (open, unchanged from DE-016):** still discarded by nobody; edited and resubmitted by its maker.

### OQ-201 A broker records its client's disclosure acknowledgement (DE-039, 25 November 2026)
- **Question:** may a broker record that its client acknowledged a mandatory disclosure (F060, OQ-157), and what must it record? Market conduct rules on presenting disclosures differ, so compliance confirms it per market. TODO(spec): marked `// TODO(spec): OQ-201` on the broker path (`BrokerAcknowledgeDisclosure` in `src/Modules/Integration/Insys.Integration.Application/Disclosures.cs`).
- **Ade's decision for beta (25 November 2026):** yes, for the broker's own clients only (BR-091: by the broker portal's client rule, `Party.Contracts.IBrokerClients`; another party is not found), switchable per tenant to customer-only.
- **Recorded fields** (`channel.disclosure_acknowledgement`, V0160): the text version and language acknowledged (as every acknowledgement), the broker's channel (`channel_code`: the request's channel, else `INTERMEDIARY`), the broker's own code (`intermediary_code`), the recording user (`recorded_by`), and how the notice was presented (`presentation_method`: IN_PERSON, PHONE, EMAIL or OTHER; `presentation_detail`, required with OTHER, at most 200 characters). Audited (`BrokerAcknowledgeDisclosure`). The customer sees it in the member portal (`GET /portal/disclosure-acknowledgements`: recordedBy BROKER, the method and the date).
- **Per-tenant switch:** `channel.disclosure_setting.broker_acknowledgement_allowed` (V0160; no row means allowed), read and changed through `GET`/`PUT /integration/disclosure-setting` (permission `disclosure_setting.update`, If-Match, audited). Switched off, the broker's action is refused with `DISCLOSURE_BROKER_NOT_ALLOWED` (403) and its screen shows the notice read-only (`brokerAcknowledgementAllowed` false); staff can still record one. A small Integration setting, as `integration.parking_setting`, rather than a column on `channel.cfg_channel_definitions`: that is generated static data, versioned per channel, while this is one tenant-wide switch.
- **Status:** decided for beta (Ade, 25 and 26 November 2026). Still open: compliance's confirmation per market (the `TODO(spec)` stays), and the reference types below that no module can check.
- **The record a broker names (decided, Ade, 26 November 2026):** it must exist and belong to that client (the party), or the acknowledgement is refused. A record of another party is `NOT_FOUND` (404), the same as one that doesn't exist, as BR-091 has it and as the catalogue's `NOT_FOUND` says ("wasn't found, or you aren't allowed to see it"); the catalogue's 422 `*_NOT_FOUND` codes are for configuration a request names, not a record the caller may not see. Checked by the owning module through the new public query interface `Integration.Contracts.IDisclosureRecordParties`, on its own role (no cross-schema read), after the client rule (`IBrokerClients`):
  - `GENERAL_QUOTE`: the quote's proposer (General). Named by the gate at QUOTE and ISSUE.
  - `GENERAL_RENEWAL`: the holder of the renewal's policy (General). Named at RENEWAL.
  - `LIFE_PROPOSAL`: the proposal's applicant (Life). Named at ISSUE.
  - No record at all (both fields empty) is accepted, as the Health enrolment's gate names none.
  - **Any other type is refused** with `VALIDATION_FAILED` (422), `TODO(spec): OQ-201`: no module can check it for the client (for example `GENERAL_POLICY`, `LIFE_POLICY`, a claim). A type without its ID, or an ID without its type, is refused the same way.
- **The member sees the broker's `presentationDetail` (decided, Ade, 26 November 2026):** kept as built. The broker portal tells the broker, where they type it, that the customer will see it (the front end's job, noted in `docs/api/contract-changes.md`); the OpenAPI description of the field says the same.
- **Changing the switch goes through a second person (decided, Ade, 26 November 2026):** `PUT /integration/disclosure-setting` records the change as pending and raises `BuildingBlocks.Contracts.Approvals.ApprovalRequested` through Integration's outbox, in the same transaction: approval type **`DISCLOSURE_SETTING_CHANGE`**, business reference type **`DISCLOSURE_SETTING`** (the setting's row; screen `INTEGRATION_DISCLOSURE_SETTING`; unscoped). It answers 202 with the setting and its `pendingChange`. Workflow's maker-checker rule refuses the requester as checker. The `ApprovalGranted` handler (`DisclosureSettingPolicies`) applies it; rejection, expiry and withdrawal clear the pending change and leave the value as it was. While one waits, another is refused with `INVALID_STATE_TRANSITION` (409; the existing code, as a dead letter's second discard request). The request (`RequestChangeDisclosureSetting`) and the outcome (`ChangeDisclosureSetting` when granted, `ChangeDisclosureSettingNotApproved` with the ending) are audited. V0160 adds the pending columns.
- **Who holds the switch (decided, Ade, 26 November 2026):** `CHANGE_DISCLOSURE_SETTING` is the compliance officer's only (`COMPLIANCE_OFFICER` Extra; `OPERATIONS_ANALYST` and `INTEGRATION_ADMINISTRATOR`, which cover `INTEGRATION_OPERATIONS`, exclude it), tested by `RoleTemplateTests`. `COMPLIANCE_OFFICER` also approves `DISCLOSURE_SETTING_CHANGE`; Workflow's authority rows still decide. The read screen `INTEGRATION_DISCLOSURE_SETTING` is unchanged where it was (`OPERATIONS_ANALYST`, `INTEGRATION_ADMINISTRATOR`, `AUDITOR`) and comes to `COMPLIANCE_OFFICER` with the action.
- **Seed and readiness (decided, Ade, 26 November 2026):** any tenant can raise `DISCLOSURE_SETTING_CHANGE`, so the OFTZA seed gives `COMPLIANCE_OFFICER` authority for it with no amount, and it is in `OftzaSeed.DemoApprovalTypes`; readiness's `APPROVAL_AUTHORITY` passes on a fresh seed.
- **Merged parties follow the merge (decided, Ade, 26 November 2026):** a record naming a party that was merged into the client counts as the client's. The owning module answers with the party the record names (`IDisclosureRecordParties.PartyOf`, replacing `BelongsTo`), and Integration follows Party's merges through `Party.Contracts.IPartyDirectory.MergedInto`, to the end of a chain (a survivor can itself be merged, PTY-004: A into B into C is C's). General and Life keep no copy of merges, so no local copy is used. A record naming a party merged into another party is still `NOT_FOUND` (404). Only the record's party is followed forward; a client that was itself merged is the broker portal's rule (`IBrokerClients`), unchanged.
- **`isDefault` changes only when a change is granted (decided, Ade, 26 November 2026):** never at the request. A first request still creates the tenant's row (it carries the pending change and the row version), but the row stays the default (`channel.disclosure_setting.is_default`, V0161) until a grant applies; a first request rejected, expired or withdrawn leaves `isDefault` true and the GET as before, but for its row version. If-Match stays optional while it is the default. V0161 takes an existing row whose value is false as granted; one whose value is true as the default (the row can't tell whether a true was granted, and the value is the same either way).
- **A request for the value already in force is refused (decided, Ade, 26 November 2026):** `VALIDATION_FAILED` (422), the catalogue's existing code ("a value isn't in the form, range or state the action allows"), so no new code and no change to the AI-2 set. Nothing changes: no pending change, no approval, no audit (the codebase doesn't audit refusals). A change waiting is checked first (409 `INVALID_STATE_TRANSITION`).

### OQ-203 Dead-end groups D, F and C: approval subject reads, discards and refusals at their edges (25 November 2026)
- **Status:** decided (Ade, 26 November 2026), and built as below. Renumbered from OQ-201, which the disclosure broker question took. DE-015 and DE-016 went to main separately; their open points are in OQ-204.
- **Discarding a line of an import (DE-016):** refused; the import's lines stay together (BR-016). The refusal now names the import's own discard.
- **An import never submitted is discarded as a whole (decided, Ade, 26 November 2026):** under the rules of a draft (OQ-204, reused as built: `stale_draft_discard_days` on the governance settings, 24-hour periods from the last change, at least 1, the operator tenant's setting for the global tables, `STATIC_DATA_CHANGE_STALE_DRAFT_DAYS` to change it). `POST …/{table}/imports/{batchId}/discard` (and `/global`), `StaticDataService.DiscardImport`:
  - **"Never submitted"** in the code: every line of the batch (`import_batch_id`) is still `DRAFT` and has no change request. Submitting moves every line to pending approval under one change request (`SubmitImport`), and a rejection returns them to draft with the change request kept, so a line with a change request means the import was submitted. `sdm.import_batch.status` is `COMMITTED` throughout (V0067 keeps an import's state on its lines), so it can't tell; a `REJECTED` import saved no lines (404).
  - **Its maker** discards it at any time, with no body (audited `DiscardImport`, one entry per line with what it held). **Anyone else** holding the table's maintain function (the route's function, as for a draft) discards it once no line has been touched (created, or last edited by its maker) for N days, with a reason of at most 500 characters (`422 VALIDATION_FAILED` without one), audited `DiscardStaleImport` with the reason, the maker, the days untouched and N; sooner, the existing `409 STATIC_DRAFT_NOT_STALE` with `discardableFrom`. Submitted, or returned by a rejection (as a draft a rejection returned, OQ-204, `TODO(spec)`), `409 INVALID_STATE_TRANSITION`.
  - Every line is deleted in one transaction. `sdm.StaticDataImportDiscarded` (new event) goes through the owning module's outbox in the same transaction: Static Data marks the import `DISCARDED` (`ImportStatus.Discarded`; `GET /static-data/imports?status=DISCARDED`), and when someone else discarded it Workflow tells the maker by one informational `STATIC_DRAFT_DISCARDED` task about the import (new reference type `STATIC_DATA_IMPORT`, its batchId), naming the table, the import's batchNumber, the lines, who discarded it, when and why.
  - No error code is new, so the AI-2 set is unchanged. No migration: `sdm.import_batch.status` has no CHECK.
- **Cancelling an export belongs to its requester, whichever export function they used (decided, Ade, 26 November 2026; no new function):** the export functions are `PARTY_REQUEST_EXPORT` (`PartyRequestExport`) and `PARTY_REQUEST_POLICY_EXPORT` (`PartyRequestPolicyExport`); no other function asks for a bulk export (`PARTY_EXPORT_DATA_SUBJECT_REQUEST` reads an access request, not a job). The catalogue gave an operation one staff function (`FunctionRegistry.Declare` refused a second of the same audience); it now lets functions share an operation when each declares it shared (`FunctionMap.Action(…, shared: […])`), and the caller needs any one of them, as for an operation the portals share. `PartyCancelExport` is shared by both export functions (`x-function` lists both); both already need `party_bulk_job.create`, so no function's permissions changed. The handler still refuses anyone but the requester (`403 FORBIDDEN`).
- **Refusing an export (confirmed, Ade, 26 November 2026):** a second person with `party_bulk_job.approve` (`PARTY_APPROVE_EXPORT`); the requester cancels instead; both audited (`RefusePartyExport`, `CancelPartyExport`). Checked as built: the requester holding `PARTY_APPROVE_EXPORT` is refused `409 MAKER_CHECKER_SAME_PERSON`; one without it `403 FUNCTION_NOT_GRANTED`.
- **Each read by ID has exactly its record's existing guard (decided, Ade, 26 November 2026):** compared for permission, function, tenant, scope and record rules with the existing read of the same record:

  | Read by ID | Existing read | Permission, function | Scope before | Scope after |
  |---|---|---|---|---|
  | `PartyGetBankAccount`, `PartyListBankAccountsPendingVerification` | `PartyListBankAccounts` (a party's accounts) | `bank_account.read`, `PARTY_BANK_ACCOUNTS` | tenant; no product scope (parties have none, PTY-003); no number | unchanged: identical |
  | `PartyGetSearchLogHold` | `PartyListSearchLogHolds` | `audit_event.read`, `PARTY_SEARCH_LOG` (the Health auditor's, HLT-008; the audit trail's `AUDIT_TRAIL` alone is refused) | tenant; unscoped | unchanged: identical |
  | `ProductGetVersionById` | `ProductGetVersion`, `ProductListVersions` | `product.read`, `PRODUCTS` | tenant; product definitions are not product-scoped (F103 §1), neither read applies one | unchanged: identical |
  | `FinanceGetPeriodById` | `FinanceGetPeriod`, `FinanceListPeriods` | `period.read`, `FINANCE_PERIODS` | tenant; unscoped | unchanged: identical |
  | `DocumentsGetDocumentHold` | `DocumentsGet` (the document, with its holds) | `document.read`, `DOCUMENTS` | tenant; the document's product and organisation scope (F103 batch 4), through the same repository read | unchanged: identical (the earlier note that it had no product scope was wrong) |
  | `WorkflowGetRedress` | `WorkflowGetCaseRedress` | `case.read`, `SERVICE_COMPLAINTS` | tenant; the case's scope and Health link (404) | unchanged: identical (it calls the same handler) |
  | `IdentityGetRoleAssignment` | `GetUser` (the user's assignments, with the user's name) | `user.read`; was `IDENTITY_ROLE_ASSIGNMENTS`, whose list shows only scoped assignments and no display name | tenant; unscoped | **now `IDENTITY_USERS`**, GetUser's |
  | `IdentityGetSubjectLinkById` | `IdentityGetSubjectLink`, `GetUser`'s `externalSubjectLink` | `user.read`, `IDENTITY_USERS` | tenant; any link of the user | **record rule:** only the link the user's reads show (pending or in effect, else the latest); an earlier one is `404 SUBJECT_LINK_NOT_FOUND` |

  Without access a record is `404` (another tenant, or outside the caller's scope), as the existing reads give. Without the record's function both the read by ID and the existing read give `403 FUNCTION_NOT_GRANTED`, the function check before any read (ADR-026 §2): the catalogue's meaning, not a not-found. No refusal carries what the record holds; the handlers' not-found messages name nothing, and nothing is logged. Tested: `ApprovalEndings*Tests.ItsRecordById_IsNotFoundWithoutAccess_AsItsExistingRead_OQ203_F103` (per approval type), `PartyDeadEndTests.TheAccountsWaitingForVerification_AreListedUnderThePartysListGuard_OQ203_HLT008`, `ReadScopeTests.ADocumentsLegalHoldById_FollowsItsDocumentsScope_OutsideItIsNotFound_OQ203_F103`, `MoneyRetryHealthAndRedressTests.ARedressById_AnswersEveryCallerWithoutAccess_AsItsCasesRedressRead_OQ203_HLT008_F103`.
  - **The `PRIVILEGED_ROLE` approval's screen (decided, Ade, 26 November 2026):** it names `IDENTITY_USERS`, the screen of the read that opens its record, instead of `IDENTITY_ROLE_ASSIGNMENTS` (BR-005). Older subject links answering 404 is accepted (a decided approval keeps its own details), as is 403 `FUNCTION_NOT_GRANTED` for a caller without the function: 404 is for a record outside the caller's access, which is what is built. The task view's `subjectOperation` and `subjectPath`, and an import's DISCARDED status with `STATIC_DATA_IMPORT`, are accepted contract additions.
- **A discarded draft's link (decided, Ade, 26 November 2026):** it opens its table's page of versions not in force (`List{Table}Pending`, `/api/v1/{module}/static/{entity}[/global]/pending`), where a maker finds their drafts; each table has its own operation, so the reference type is declared opened by its record (`ApprovalKinds.OpensByRecord`, replacing `OpensNothing`, which is removed), and the task carries the link: `WorkflowMyTaskView.subjectOperation` and `subjectPath` (every task gets them, from the declared read for other types). The maker's task names the draft and who discarded it in its notice (`draftDiscarded`: the table as `schema.table` and its entity code, the record key `{code}@{version}` as a change request's, `discardedBy`, when and why; no personal data). The task view has no title or description field; the notice is what the task view has.

### OQ-205 The upgrade check: which tenants, and what it doesn't see (26 November 2026)
- **Ade's rule (26 November 2026):** "Build the upgrade check. On an existing tenant, it lists every approval type with no role holding both the authority and the function to decide it. The upgrade stops if the list isn't empty." Built as `tools/Insys.Seed --upgrade-check true` over the existing readiness check `APPROVAL_AUTHORITY` (no new rule, endpoint or code), run by the Preview's `upgrade` after `chart` and by the `upgrade-check` action (`docs/plans/preview-rebuild-beta.md`, section 8).
- **When it runs (decided, Ade, 26 November 2026: approved for the Preview's sample data; for live tenants, go-live register row 42's maintenance window):** after the new version is serving, as only its code knows the new types. "Stops" is the run failing with the list, and the plan's next steps waiting until it is empty. No clean way was found to check before the new API serves: the new code reads the tenant's data in the new schema, which the chart's migrations make.
- **Which tenants (built so; open for Ade):** ACTIVE and SUSPENDED (a suspended tenant is reactivated with what it had, without onboarding again, so an undecidable type would wait after reactivation). ONBOARDING only once its `SHARED_OPERATIONAL_SETUP` step is completed: before that, completing the step runs the same check and refuses it. TERMINATED is skipped.
- **The operator tenant (skipped; open):** readiness treats every approval type with no feature as raisable in any tenant, the operator tenant included, so its `APPROVAL_AUTHORITY` would list the business types (`PAYOUT_RETRY`, `CREDIT_NOTE` and the others) that ADR-024's refusal of business modules there means it never raises. The check skips it by the `--operator-tenant` id. Whether readiness itself should leave business types out for the operator tenant is open, and not changed here. `TODO(spec)`.
- **What the rule doesn't see (open):** it is per role, as Ade worded it: a role in force with the authority and the function clears a type even when no active user holds the role (for example OFTZA's `OFTZA_SEED_LOADER`, which holds `STATIC_DATA_T1` and `STATIC_DATA_T2` authority with its users disabled at the seed's end). Whether the check should also need an active holder is Ade's decision; it would change readiness for every tenant, so it is not built.

### OQ-206 The reports framework: who holds the report functions, who may see personal columns, and the row cap (29 November 2026)
- **Built (Ade, 28 November 2026):** one contract for every report (`GET /reports`, `POST /reports/{code}/runs`, `GET /reports/runs`, `GET /reports/runs/{id}`, `GET /reports/runs/{id}/export`), three functions (`REPORTS`, `REPORTS_RUN`, `REPORTS_EXPORT`, sub-domain Analytics), and per-report access from the tenant's report catalogue (`reporting.cfg_report_catalogue_and_access_rules`: the roles that may run it, and whether it may be exported).
- **Decided (a), Ade, 29 November 2026: as proposed** (`reports-role-templates`, PR #9, merged after the framework). Before the decision: Placed in Analytics, they would have joined the Operations analyst (all three) and the Auditor (`REPORTS`, as every staff screen). A role template change goes in its own pull request, so the framework holds them out of every template (`RoleTemplates.ReportsPendingTemplates`); a tenant can grant them to its own roles meanwhile. The proposal is on its own branch, unmerged.
- **Decided (b), Ade, 29 November 2026: PERSONAL columns stay masked for the beta; who may see them is decided after 11 December.** Before the decision: A report column carries a data classification; PERSONAL values are masked (null, and the column named in `masked`) in every run for now, and HIGHLY_SENSITIVE columns can't be declared (Health reports carry counts and amounts only). A permission to unmask them would need a function whose operations require it (ADR-026), so it waits for a decision on which roles, and whether reading them is audited per run. None of reports 7, 18, 20 and 26 has a personal column.
- **Decided (c), Ade, 29 November 2026: the row cap is 10,000.** `Reports:RowCap`: above it a run is refused with `REPORT_TOO_LARGE` (422, `details.rowCap`) and nothing is kept.
- **Built so, for review:** a run's rows are read only by who ran it (anyone else gets 404); the past-runs list is the caller's own; the export follows the catalogue at the time of download, needs `REPORTS_EXPORT`, and every download is audited (refused ones as DENIED); a report with no product or branch (the trial balance) gives its rows only to a caller unrestricted by branch and product (F103), none to anyone narrower.
- **Decided (d), Ade, 29 November 2026: for the beta, the register shows the policy reference. After the beta, the policy number is stored at registration: a new column, set by the three lines' registrations, with a migration.** Before the decision: Ade's definition lists "policy". The Claims framework's register holds only the policy's reference (`policy_ref`, the owning line's policy id); the policy number belongs to Life, General or Health, and a report reads only its own module's schema. `CLAIMS_REGISTER` shows the reference (TODO(spec)). Showing the number needs the lines to give it to the register at registration (a new column and the three registrations), or a lookup through each line's contracts per row; either is a change for Ade to choose.
- **Built so, for review (report 10):** Health claims are in the all-lines register with only what the register holds (number, line, policy reference, product, branch, date registered): no claim detail, amount or diagnosis.


### OQ-207 Role template changes don't reach an existing tenant's roles (29 November 2026; for after 11 December)
- **What happened:** a tenant's roles are copies of the role templates made when it was set up (the seed's `Roles()`, a tenant administrator's own roles), and a later template change reaches only tenants made after it. On the Preview, OFTZA was seeded on 24 November; by 29 November its 23 roles with a template lacked 191 functions their templates held (`roles-diff` run 46310569261), among them `PARTY_DECIDE_MATCH`, so the upgrade check of run 46268296711 still listed `PARTY_MATCH_RESOLUTION` once its authority was in force; and seven roles held the eight data-subject request functions their templates no longer give (DE-058).
- **On the Preview, now:** `roles-diff` (read only) and `roles-sync` (the approved count, one import, maker and checker), Preview only. They are operator tooling for the sample tenant, not a product feature.
- **Open for Ade, after 11 December: production needs a tenant administrator feature** that shows each role's differences from the current templates (what the template adds, what the role holds beyond it) and applies a chosen set with maker-checker, as any role change is. Questions for then: whether a template change is announced to tenants; whether removals are offered as well as additions, and with what approval; how a tenant's own changes to a templated role are kept apart from the template's; and whether the upgrade check should name the role function a type's checker lacks, not only the type. Report only; nothing is built for it now.
- **Proposed (1 December 2026):** `docs/specs/addenda/role-template-drift.md`: a differences read per role, applying a chosen set through the existing Tier 1 import and end-dated versions (no new approval type), deviations kept on purpose, a template revision per role, a My work item when a template changes, and an upgrade check naming the function. Five questions for Ade there; nothing built.
- **Decided, Ade, 1 December 2026: after 11 December.**

### OQ-208 Names a module's report can't read: the Life underwriter and the scheme's employer (30 November 2026)
- **Built so, for the beta:** a report reads only its own module's schema (ADR-001). Report 2 (`LIFE_NEW_BUSINESS`) shows each underwriting case's underwriter by user id, as Life holds it; the name is Identity's. Report 4 (`LIFE_GROUP_SCHEMES`) leaves out the employer, a party whose name Party holds (`TODO(spec)` in Life's `Reports.cs`).
- **Also (General batch):** report 13 (`GENERAL_ASSESSMENTS`) shows each assessment's assessor by party id, for the same reason; the assessor's name is Party's.
- **Open for Ade:** show the names through each module's contracts per row (a lookup at run time), or keep them as they are. The same question as OQ-206 (d) for the claims register's policy number.

### OQ-209 Report 11 combined (open claims ageing over every line) can't be built from the claims framework's data (30 November 2026)
- **What's missing:** the claims register (`claims.claim_register`) holds each claim's number, line, policy reference, product, branch and date registered, but not its status: a claim's status is its line's (`life.claim`, `general.claim`, Health's). A report reads only its own module's schema (ADR-001), so the framework can't tell which claims are open.
- **Built instead:** General's part (`GENERAL_OPEN_CLAIMS`). Life and Health claims have their own statuses for the same report in their modules when wanted.
- **Open for Ade:** (a) the lines give the register each claim's status as it changes (an event per status change, a register column), or (b) a per-row lookup through each line's contracts at run time. The same choice as OQ-206 (d) and OQ-208.
- **Proposed (1 December 2026): (a), as Ade chose for the policy number in OQ-206 (d).** The register gets an open or closed status and the date it last changed (a migration), set by events the lines already publish where they exist:
  - **Life:** `LifeClaimRegistered` and `LifeClaimApproved` mean open; `LifeClaimDeclined` and `LifeClaimSettled` mean closed. Life's `Closed` status follows `Declined` or `Settled`, so it needs no new event.
  - **General:** `GeneralClaimRegistered` and `GeneralClaimApproved` mean open; `GeneralClaimDeclined`, `GeneralClaimSettled` and `GeneralClaimClosed` mean closed. `Reopened` has no event, so General would publish a new `GeneralClaimReopened`, a contract change.
  - **Health:** `MedicalClaimSubmitted` and `MedicalClaimAdjudicated` mean open; `MedicalClaimSettled` and `MedicalClaimRejected` mean closed. `MedicalClaimReversed` needs a rule.
  - **The report:** `CLAIMS_OPEN_AGEING` over every line, by age band from the date registered, counts and claim numbers only, no amounts or medical detail.
- **Decided, Ade, 1 December 2026: after the beta.** The rest of this entry stays as the proposal for then.
- **What it needs from Ade, so it isn't built:**
  - (i) now or after the beta, as (d) was;
  - (ii) what open means: a settled General claim not yet closed counts as closed here, and a reversed Health claim is undecided;
  - (iii) the new `GeneralClaimReopened` event;
  - (iv) how existing claims get their status: a one-off read of each line's claims, which would cross schemas in a migration, or a replay of the lines' events.

### OQ-210 Approving a static row's next version depends on the order of two updates (30 November 2026)
- **What happened:** approving a later version of a static row closes the version in force (its `effective_to` becomes the new version's start) and approves the new one in one save. The table's no-overlap constraint (`<table>_nolap`, over APPROVED, PUBLISHED and EFFECTIVE rows) is checked row by row, not at commit, and EF Core orders the two updates by primary key. Rows the API makes have time-ordered ids (`Guid.CreateVersion7`), so the older version is updated first and the approval goes through. roles-prune's integration test first gave its version 1 rows random ids: the new version was updated first, overlapped the open-ended version 1 (23P01 on `cfg_role_function_assignments_nolap`), and IAM's `StaticDataApprovalHandler` failed on every retry. The test now gives them time-ordered ids from before the run, as the API does.
- **The risk that remains:** any row with a version made outside the API (a direct load, a restore with new ids) can't take a next version through approval. Neither the Preview nor the seed makes rows that way, as far as I know.
- **Open for Ade:** whether to make the constraints `DEFERRABLE INITIALLY DEFERRED` (a new migration for every static table), or to save the closing of the old version before the approval of the new one in `StaticDataService`. No change has been made.
- **Decided, Ade, 1 December 2026: don't rely on ids being time-ordered.** `StaticDataService.ApplyApproval` now saves the version in force's new end date in its own statement, then approves the next version, in the same transaction. The order is the versions' own: the one superseded first. Test: `StaticDataTests.ANextVersion_IsApproved_WhateverItsPredecessorsId_OQ210` gives version 1 an id that sorts after any time-ordered one.

### OQ-211 The demo roles and the fraud cases report (30 November 2026)
- **Built so:** Ade asked that the demo accounts see Reports (30 November 2026). `DEMO_MAKER` and `DEMO_CHECKER` hold the report functions and are on every catalogue row but `FRAUD_CASES`, which stays the compliance officer's and the auditor's only (report 17, not exported).
- **Open for Ade:** whether the demo roles also see the fraud cases. They hold almost every staff function already, the fraud investigation functions among them, so adding them would be one more catalogue version through `reports-access`.
- **Decided, Ade, 1 December 2026: yes.** The seed's catalogue lists the demo roles on `FRAUD_CASES`, and `reports-access` widens OFTZA's row by a new version, as for the others.

### OQ-212 Where the refusal Explain sits in the menu (BR-148; 4 December 2026)
- **What happens:** `ASSIST_EXPLAIN_REFUSAL` is an action of AI Assist's settings screen (`ASSIST_SETTINGS_MANAGE`), and the menu shows an action only under a screen its user holds (ADR-026 §3). So only the settings managers are offered Explain on a refusal, though anyone granted it can call it. A refusal can be shown on almost any staff screen.
- **Built so far:** the premium Explain moved under `RATING_CALCULATIONS` (BR-148), where a premium is read. The refusal Explain is unchanged.
- **Open for Ade:** (a) put it under Rules' decisions screen (`RULE_DECISIONS`), so only users who hold that screen are offered it; or (b) allow an action that belongs to no single screen, listed once in the menu for every holder, as the front end asked. (b) changes ADR-026's rule that every action has a screen (`FunctionCatalogueTests.EveryScreenAndAction_RequiresAPermission_AndEveryActionHasAScreen_ADR026`) and adds a field to `MenuView`.

### OQ-213 Which party a relationship type's party kinds describe (BR-172; 4 December 2026)
- **The gap:** `party.ref_relationship_types.party_kinds` takes `IND_IND`, `IND_ORG` or `ORG_ORG` (V0002). There is no `ORG_IND`, so the specification doesn't say whether `IND_ORG` means the relationship's own party is the individual, or either way round.
- **Working position:** the back end checks only that the relationship type is in force, not the kinds, and the console offers every type.
- **Open, for the business:** whether `IND_ORG` is directional (and if so, which way), or symmetric. Once settled, the back end can refuse a type whose kinds don't fit the two parties, and the front end can narrow the list.
### OQ-214 What discarding a not-applied approval's delivery does to the approval (DE-023; 4 December 2026)
- **What happens:** a granted approval its record would not take is `NotApplied`, and its delivery is parked (`APPROVAL_NOT_APPLIED`). If a person discards that delivery (ADR-022 decision 6), the record will never take the grant, but the approval stays `NotApplied` and the requester's follow-up task stays open. The same holds for an ending (`APPROVAL_ENDING_NOT_APPLIED`): the approval reads `Rejected`, `Expired` or `Withdrawn`, and the record keeps waiting.
- **Built so far (DE-023, DE-024):** the approval views name the parked delivery while it is open (`parkedOutcome`), and none once it is discarded or applied. The requester can ask again: a new approval closes the follow-up (my-work addendum §4).
- **Open, for Ade:** whether a discard should (a) leave the approval as it is (today), (b) close the requester's follow-up task with a note that it was discarded, or (c) end the approval in a new final state. (c) adds a state the domain model doesn't have.

### OQ-215 Documents past retention, and uploads that failed their scan: who acts, and how (DE-033, DE-034; 5 December 2026)
- **What happens:** a document past its retention date waits until someone disposes of it (`DocumentsDispose`); no job does. An upload the scanner failed on five times stays PENDING in quarantine, and the scan job no longer tries it; nothing rescans or releases it.
- **Built (DE-033, DE-034):** both are listed (`DocumentsListNeedingAction`, `reason=RETENTION_ENDED` or `SCAN_FAILED`), within the caller's scope.
- **Open, for Ade:** (1) whether a job disposes of documents past retention by itself (DOC-004 says they are disposed of; the spec names no actor), or a person always does; (2) whether a quarantined upload may be rescanned (its attempts reset, so the job tries again), and by whom. Releasing it unscanned is not proposed: AIA-010 releases content only when clean.

### OQ-216 Who is told when a product draft run finishes (DE-040; 5 December 2026)
- **What happens:** nothing tells anyone when an AI-1 run ends (DRAFTED, REFUSED or FAILED). Only the requester can read a run (security review of 7.4), but its drafted values are reviewed under ASSIST_PRODUCT_DRAFT_REVIEW (the product manager's template).
- **Built (DE-040):** the requester's own runs are listed (`AssistListProductDrafts`), newest first, so a run is found again without its address.
- **Open, for Ade:** whether a finished run raises a task for the requester alone, or for the product manager's queue as well. The second would show a run's existence to people who cannot read it.

### OQ-217 Who is told of a failed notice, and whether it can be resent (DE-052; 5 December 2026)
- **What happens:** a notice that fails or is undeliverable publishes `communication.NotificationFailed`, which nothing consumes, and the model has no resend step. Staff see such notices only on the Failed and Undeliverable tabs.
- **Built (DE-052):** the notifications list declares its source types in the contract (all eleven, the Health ones included), so the console's filter offers every one.
- **Open, for Ade:** (1) whether a failed service notice raises a task, and for which role; (2) whether staff may resend one. A resend would be a new notice for the same source, with its own consent check, or a retry of the same notice. The communications addendum names neither.

### OQ-218 Which period a posting exception belongs to (DE-068; 5 December 2026)
- **What happens:** report 27 (JOURNALS, Ade, 28 November 2026) counts posting exceptions by the month they were raised (`created_at`). `FinanceListPostingExceptions?periodCode=` (DE-068) lists those whose event was to be posted on a day in the period (its accounting date). The two differ for an event refused late, for example into a period already closed.
- **Built:** the list uses the accounting date, the period the posting belonged to; the report is unchanged.
- **Open, for Ade:** whether the report should use the accounting date too, so the two agree.

### OQ-219 A list of migration batches (DE-069; 5 December 2026)
- **What happens:** a migration batch is only a code stamped on the records each import writes, in six modules. Nothing registers a batch, and the codes have no index, so a list of batches would scan every imported table.
- **Built:** nothing; the console types the batch code.
- **Open, for Ade:** either a batch register that each import writes (one row per batch: module, code, started, finished, counts), or partial indexes on the batch codes through a new migration and a totals read across the modules. The first is cleaner; both need a migration.

### OQ-220 What a complex case's source names (DE-067; 5 December 2026)
- **What happens:** a complex case is opened from a membership, a utilisation case or a high-cost claim (`openedFrom`), with an optional `sourceId`. The API checks neither the id nor its kind. The high-cost rule itself opens a utilisation case, not a complex case, so nothing says what a HIGH_COST case's source is: a claim, a claim line or the utilisation case. For MEMBERSHIP the source would be the membership, which the case already names.
- **Built:** nothing new; the view returns `openedFrom` and `sourceId` as stored.
- **Open, for Ade:** what each origin's source is, so the API can check it on opening and the view can name its kind.

### OQ-221 What a rule decision's rule set page shows (DE-070; 5 December 2026)
- **What happens:** a rule decision (`RulesGetDecision`) names `rulesetCode` and `rulesetVersion`. There is no rule set record to open. An eligibility rule set is the rows of `rules.cfg_eligibility_rule_sets` sharing a `ruleset_code`; an underwriting one (`UW:{product}`) is the product's acceptance and referral rules and decline conditions in force. Its version is the highest version among those rules on the day (`RuleSetDefinition.Version`). The decision keeps only the codes of the rules that fired, not which rules and versions were evaluated, nor which table a fired rule came from. Each rule's versions are already readable through its table (`…/rules/static/{table}/{code}/versions`).
- **Built:** nothing; the console keeps the rule set as text.
- **Open, for Ade:** either (a) the decision records each rule it evaluated (table, code, version), so its page can list them and open each rule's version, or (b) the decision names its kind (eligibility or underwriting) and its fired rules' tables only, and the console opens each fired rule. (a) needs a migration; (b) is a contract addition only, but a rule set's other rules stay unseen.

### OQ-222 What "notices to acknowledge" means for a portal user's attention (BR-137; 21 December 2026)
- **What happens:** BR-137 asks for one read of what a portal user should act on: renewals due, invoices due, notices to acknowledge and cases awaiting them. The first, second and fourth map to states INSYS keeps (a renewal offered on acceptance and not answered; an invoice issued, part paid or overdue; a case AwaitingComplainant). Notices don't: a notification (`PortalCommunicationsListNotifications`) has delivery states only, no read or acknowledged state, and a disclosure is acknowledged when a step shows it (`IntegrationAcknowledgeDisclosure`), with no record of disclosures a party still owes.
- **Built:** `GET /identity/me/attention` with the other three kinds; no notices kind.
- **Open, for Ade:** either (a) unread notifications: a notification gains a read state the portal sets when the member opens it (a migration), and the kind lists those not read; (b) disclosures still to acknowledge: a disclosure the tenant requires of a party (which notice types, and when) is recorded as owed until acknowledged; or (c) leave notices out of the attention read.
- Related: should a broker's attention list its clients' invoices to pay (as its invoice list shows them), or only a member's? It mirrors the list for now.


### OQ-223 The code fields BR-105 can't declare from the code alone (BR-105; 24 December 2026)
- **What happens:** BR-105 has each code field name its code list, values or pattern, or carry a reviewed reason in `docs/api/code-field-allowances.tsv`. Batches 1 to 23 declared every field whose source the code already fixes: a table it is checked against, a database check, or the only values the module writes. About 90 rows are left "to declare". For each of them, the code doesn't settle the answer.
- **Open, for Ade:**
  1. **Business reference types** (`businessRefType` in Documents, Payments, Finance, Integration and ProblemDetails, about 12 rows). Each module checks only the length, so any record type is accepted. Should each one list the types INSYS writes as `x-known-values` (Documents already has such a list for its query parameter), or be recorded as open?
  2. **Static data types' own coded columns** (about 30 rows, for example `HealthProviderTypesAndSpecialties.regulatorCode` and `IdentityFunctionCatalogue.subDomainCode`). These types are generated (`*.g.cs`), and the generator emits no `CodeList`. Should the generator gain a map from column to code list, or should these rows be recorded as allowances?
  3. **Fields whose table is unclear or isn't checked.** Each needs a decision or a code change before it can be declared:
     - Life `evidenceType`: no table lists underwriting evidence types.
     - Health fraud `outcomeCode`: never checked against `health.ref_investigation_outcome_codes`. Should concluding a case check it?
     - Health `tariffCode`: a tariff code, or a formulary code on a pharmacy line.
     - Workflow `processCode`: configured definitions, plus processes defined in code.
     - Workflow `taskType`: an array column of `workflow.cfg_task_types_and_work_queues`.
     - Party `industryCode`: `general.ref_industry_classification_codes` is in General's schema, and Party checks only the length.
     - `rulesetCode`: see OQ-221.
     - Analytics branch and channel codes: these include `ALL`.
     - These are open-ended (each module, provider or event names its own): Communications `sourceType`, `failureCode`, Audit `targetType` and event types.
- **Until then:** these rows stay "to declare" in the allowance file, and the contract doesn't change for them.

### OQ-224 Sales slice 1: rules SAL-001 to SAL-004 leave open (A-001 design note (b); 28 December 2026)
- **What happens:** slice 1 of the Sales module (prospects and opportunities) is built from SAL-001 to SAL-004 and note (b). Where they are silent, the code follows the smallest safe default below, each marked `TODO(spec)`.
- **Built, as proposed:**
  1. **One prospect per party.** A second prospect for a party is refused with `SALES_PROSPECT_EXISTS` (409). A prospect needs the party to hold the PROSPECT role in Party today (`SALES_PROSPECT_ROLE_MISSING`). The role is a platform-global role type (`party.ref_party_role_types`), which a platform operator adds; Party then gives it with its existing `POST /party/parties/{id}/roles`, which needs a domain (LIFE, GENERAL or HEALTH) and a context. Which domain and context a prospect's role carries isn't decided.
  2. **An opportunity is for a product on sale today** (`SALES_PRODUCT_NOT_ON_SALE`), for any party that exists, prospect or customer. Product scope (F103) applies to opportunities; an opportunity has no organisation node, so a grant limited to nodes covers none.
  3. **Won and lost are final.** An open opportunity moves to any other stage in force, forward or back. Once at a WON or LOST stage its stage no longer changes (`SALES_OPPORTUNITY_CLOSED`), but it can still be reassigned. In this slice a person moves it to QUOTATION or WON; slice 2 moves it from quote and policy events. Days in the final stage keep counting to today.
  4. **An owner is any active user holding a role today.** It isn't checked that the owner holds a Sales function. When no owner is given, the caller owns the record. A team is a code of `sales.cfg_sales_teams`; team membership isn't modelled.
  5. **Source, channel, team, stages and lost reasons are tenant static data** (`sales.cfg_*`, maintained under `SD_SALES_*`). No values are seeded, and no role template holds the Sales functions yet.
     - **Since 2 January 2027:** the `SALES_OFFICER` and `SALES_MANAGER` templates hold them (OQ-230 item 10, branch `sales-role-templates`; OQ-245).
- **Open, for Ade:** confirm or change items 1 to 5; in particular the PROSPECT role's domain and context (item 1), and whether a won or lost opportunity can be reopened (item 3).

### OQ-225 Sales slice 2: links, outcomes and renewals SAL-002 and SAL-005 leave open (A-001 design note (b); 28 December 2026)
- **What happens:** slice 2 of the Sales module links opportunities to quotes and proposals, wins them from the policies' events, and puts renewals due into the pipeline. Where SAL-002, SAL-005 and note (b) are silent, the code follows the defaults below, each marked `TODO(spec)`.
- **Built, as proposed:**
  1. **Health has nothing to link.** Health keeps no quote or proposal and raises no event for one: a membership is enrolled directly (`health.HealthMemberEnrolled`). Linking a `HEALTH` record is refused (`VALIDATION_FAILED`), and no Health event wins an opportunity.
  2. **A link is to the opportunity's own party and product** (`SALES_QUOTE_MISMATCH`): a General quote's proposer, or a Life proposal's applicant, and its product code. A quote or proposal in any status may be linked. A record links to one opportunity only, and a General quote by any of its versions, which share its number (`SALES_QUOTE_LINKED`). An opportunity may hold several links. The first moves it from an OPEN stage to the first QUOTATION stage in force; at a QUOTATION stage it stays. With no QUOTATION stage in force, only the link is recorded. A won or lost opportunity takes no link.
  3. **"Became a policy", read from the producing code:**
     - General: `GeneralPolicyIssued`, for a policy issued from a quote whose number is linked (Sales reads the policy's quote through `IGeneralSalesRecords`). `GeneralQuoteAccepted` and `GeneralProposalAccepted` come before the policy is issued. `GeneralProposalConverted` is raised only when the quote had a proposal, and a policy can be issued from an accepted quote without one.
     - Life: `LifePolicyIssued`, which names its proposal. `LifeProposalAccepted` comes before the policy is issued (DE-045).
     - A renewal's opportunity is won on `GeneralRenewalRenewed`.
     - The policy's party isn't checked again when winning.
  4. **A renewal's opportunity has no owner.** Note (b) assigns it to "the policy's sales officer", but no record holds one: a General policy has an intermediary code and a channel only. So `GeneralRenewalOpened` opens one opportunity per renewal, for the policyholder and the product, at the first OPEN stage, with no owner and no team (`owner_user_id` became nullable in V0165), and a person assigns it. Its expected premium is the renewing policy's current annual premium.
  5. **Missing pipeline stages park the delivery** (ADR-022, `SALES_STAGE_NOT_IN_FORCE`): `WON` when a policy should win an opportunity, `OPEN` when a renewal should enter the pipeline. A tenant with no pipeline stage in force at all is taken not to use Sales: its renewals are logged and don't enter the pipeline, rather than parking and escalating for ever. They don't enter it later either, once a pipeline is configured. A policy event wins nothing there anyway, as no opportunity is linked.
- **Not built:** losing an opportunity from events (a quote declined or expired, a proposal declined or withdrawn, a renewal declined, not renewed or lapsed), because a lost opportunity needs a lost reason in force (SAL-004) and nothing maps these events to one.
- **Open, for Ade:**
  - Who owns a renewal's opportunity (item 4): for example a tenant default sales officer or team per product or channel, the account manager of the policy's intermediary, or a sales officer recorded on the policy (a General migration).
  - Whether a renewal offer (`GeneralRenewalOffered`) updates the expected premium.
  - Whether events lose opportunities, and with which lost reason.
  - What a Health opportunity links to, and what wins it (item 1).
  - Confirm items 2, 3 and 5.

### OQ-226 Sales slice 3: tenders and targets SAL-006 and SAL-007 leave open (A-001 design note (b); 29 December 2026)
- **What happens:** slice 3 of the Sales module records tenders and sets targets compared with actual production. Where SAL-006, SAL-007 and note (b) are silent, the code follows the defaults below, each marked `TODO(spec)`. The pipeline report (SALES_PIPELINE) isn't built: its columns wait for reports batch 1.
- **Built, as proposed:**
  1. **Reminders are dates; nothing sends them yet.** No module offers a reminder or notification to a staff user through its contract: Communications notifies parties only (`NotificationRequested` names a recipient party, and its types are customer notices), and Workflow offers no task or reminder that another module can create. So a tender holds the business dates its reminders fall due on (at most 20, each from today to the closing date). A reminder is due from its date until the closing date passes or an outcome is recorded; the tender view shows `reminderDue` and `nextReminderOn`, and `GET /sales/tenders?reminderDue=true` lists the open tenders with a reminder due. Rescheduling replaces the reminders. Sending them (to whom, by which channel) is open.
  2. **A tender is for an open opportunity, and its outcome is a fixed list:** `WON`, `LOST`, `WITHDRAWN` (the tenant withdrew or didn't bid) or `CANCELLED` (the issuer cancelled), recorded on the business date, at any time, and final. An opportunity may have several tenders. The closing date is today or later. The outcome doesn't move the opportunity: it is won when its policy is issued (OQ-225), and a lost opportunity needs a lost reason in force (SAL-004). A tender keeps the issuer's reference when given, and the opportunity's party and product (for F103 product scope).
  3. **Branch:** a `BRANCH` node of the tenant's organisation structure in force (`tenant.mst_organisation_structure`, through Tenancy's `IOrganisationStructure`). Production counts for a branch when the policy's organisation node (`OrgNodeCode` on its issue event) is the branch or a node below it, by today's structure. A policy without a node counts only for targets without a branch.
  4. **Business unit and class:** no record names a business unit, so a business unit is the line of business, `LIFE`, `GENERAL` or `HEALTH` (the product taxonomy's `line`, and the module the policy event comes from). A class is a class or family code of the product taxonomy in force (`product.ref_product_taxonomy`, through Product Factory's new `IProductClasses`); a product's class is its class code, or its family code where it has none, as `SellableProduct.Line` reads it.
  5. **Actual production** is written premium, as Analytics counts it (OQ-065), in Sales' own insert-only read model (`sales.production_entry`, RPT-002): `GeneralPolicyIssued` (its annual premium, renewals included), `GeneralPolicyEndorsed` (the premium change), `GeneralPolicyCancelled` (less the refund) and `LifePolicyIssued` (the instalment times the instalments a year, parking on `BILLING_FREQUENCY_NOT_IN_FORCE`), each on the business date of its event. Health isn't counted: Analytics doesn't count it either, as its events carry no premium for a year. The sales officer is the owner of the opportunity the policy's quote or proposal is linked to, when the event is processed; a renewal, or a policy no opportunity led to, has none. Only production in the target's own currency counts: nothing is converted. A change to a policy whose issue wasn't recorded is skipped.
  6. **A target** is an amount above zero in a currency for a period (both dates included), by branch, business unit, class and sales officer, each optional: an empty dimension covers every value. Two targets for the same dimensions don't overlap in time, whatever their currency (`SALES_TARGET_OVERLAPS`). A sales officer is an active user holding a role, as an owner is (OQ-224 item 4). Only the amount changes, in the target's currency, audited. Targets aren't limited by product or organisation scope (F103): a target has no product, and a branch target isn't checked against the reader's nodes.
- **Open, for Ade:**
  - Who is reminded of a tender, and how (item 1): for example the opportunity's owner by email, or a Workflow task.
  - The tender outcomes, and whether an outcome moves the opportunity (item 2).
  - What a business unit is (item 4), and whether classes are classes only, not families.
  - Whether production is written premium, renewals included, and what counts for Health (item 5); whether other currencies are converted, and at which rate.
  - Whether a renewal's production goes to a sales officer (OQ-225 item 4).
  - Whether targets are limited by the reader's scope (item 6), and whether a target can be withdrawn.

### OQ-227 Sales slice 4: segments, campaigns and greetings SAL-009, SAL-010 and SAL-012 leave open (A-001 design note (b); 29 December 2026)
- **What happens:** slice 4 of the Sales module defines segments and cross-sell lists, and sends campaigns and greetings through Communications with marketing consent. Where SAL-009, SAL-010, SAL-012 and note (b) are silent, the code follows the defaults below, each marked `TODO(spec)`. SAL-011 (loyalty and surveys) waits for INT-008, and the pipeline report (SAL-008) for reports approval.
- **Built, as proposed:**
  1. **Who a segment selects:** customers, the parties holding a policy in force, from Sales' own read model `sales.customer_holding` (RPT-002). It is fed by `GeneralPolicyIssued`, `GeneralPolicyEndorsed` (new annual premium, and policyholder when the event names one), `GeneralPolicyCancelled`, `GeneralPolicyLapsedUnpaid`, `GeneralPolicyReinstated`, `GeneralCoverExtended`, `LifePolicyIssued` (instalment times instalments a year, parking on `BILLING_FREQUENCY_NOT_IN_FORCE`), `LifePolicyLapsed` and `LifePolicyReinstated`. A policy is held from issue to its period or term end, unless cancelled or lapsed. Prospects with no policy aren't in segments. Health memberships aren't held (their events carry no annual premium, as for production in OQ-226 item 5); a Life policy ended by a claim, surrender or maturity has no event and stays held to its term end; a merged party's holdings aren't moved to the survivor (the merged party is left out of segments); policies issued before the read model existed aren't held. A segment is a rule, worked out when read or sent, never a stored list; it isn't limited by the reader's product or organisation scope (F103), as targets aren't (OQ-226 item 6).
  2. **Value band:** no band is defined anywhere, so a segment carries its own: a range of annual premium in force (`valueFrom` to `valueTo`, both included, either optional) in one currency (`valueCurrency`). Nothing is converted from other currencies. Named, tenant-configured bands (for example a static data list) can replace it once asked for.
  3. **Type and location:** type is Party's party kind, `INDIVIDUAL` or `ORGANISATION`. Location is the country, as Party's `CountryOf` reads it (the latest open-ended address, else nationality), through Party's new `IPartySegments`; finer locations (region, city) aren't offered. Cross-sell criteria: the fewest and most distinct products held (`minProducts`, default 1; `maxProducts: 1` is "customers with one product"), a business unit held and a business unit not held.
  4. **Greetings:** no season or date is defined, so there is no season list. A seasonal greeting is a campaign of kind `SEASONAL_GREETING` sent once on the date the tenant gives it; a birthday greeting (`BIRTHDAY_GREETING`) runs from a start to an end date and is sent each day to the members whose birthday it is (29 February on 28 February in a common year). Party answers only whose birthday a day is: Sales never holds a birth date, name or contact detail. The wording is the notification type's templates in Communications.
  5. **Sending:** a campaign names a `MARKETING` notification type of Communications in force (through Communications' new `IMarketingNotificationTypes`) and keeps its consent purpose; launching checks the type still needs that purpose. The daily job `SALES_CAMPAIGN_JOBS` (hourly by default; a tenant can turn the function off) sends to each member once per day, in batches of 200 a transaction: Sales checks Party's consent for the purpose and records the member as `REQUESTED` or `NO_CONSENT` (insert-only `sales.campaign_recipient`), and asks Communications (`NotificationRequested`, source `SALES_CAMPAIGN`, merge value `campaign_name` only), which checks consent again when it queues and sends. A message or seasonal greeting whose date the job missed is sent late, on its next run; a birthday on a day the job didn't run is not sent. A message or seasonal greeting completes once its members are all sent; a birthday greeting on its last day, or on the next run after it. Members who join a segment later the same day are sent on the next run.
  6. **Lifecycle:** a campaign is a draft, then launched (its start date not past), then completed; a draft or launched campaign may be cancelled, and what it sent stays sent. Launching and cancelling are audited, and need no second person's approval.
  7. **Attribution:** a lead (prospect) and an opportunity are credited to a campaign when recorded with its `campaignId`, only for a launched or completed campaign; nothing is inferred from a message having been sent. An opportunity's linked quotes and proposals are its quotes, and a policy issued from one is credited to the campaign through its production entry, with its written premium (endorsements and cancellations included).
- **Open, for Ade:**
  - Whether segments cover prospects as well as customers, and Health members (item 1).
  - Named value bands as tenant static data, and in which currency (item 2).
  - Whether location means a region or city as well as country (item 3).
  - The seasons and greeting dates, if a tenant wants a fixed list (item 4).
  - Whether a late message should still go, and whether a missed birthday is sent late (item 5).
  - Whether launching a campaign needs a second person's approval (item 6).
  - Whether a lead or policy is credited to a campaign that messaged the party, without a `campaignId` (item 7).

### OQ-228 Co-insurance slice 1: the arrangement on the policy GEN-009, GEN-010 and GEN-014 leave open, and the plan for the other slices (A-001 design note (c); 29 December 2026)
- **What happens:** slice 1 of co-insurance records the arrangement on General quotes and policies, and the figures at 100% and at the tenant's share. Where GEN-009, GEN-010, GEN-014 and note (c) are silent, the code follows the defaults below, each marked `TODO(spec)`. Decided by note (c) and built: co-insurers are parties with the `CO_INSURER` role (new in Party's `PartyRoleCodes`, checked through `IPartyDirectory.HoldsRole`); the shares total exactly 100% and no follower's share exceeds the lead's; a policy without an arrangement is 100% own share; after issue a share changes only by endorsement, effective-dated.
- **Built, as proposed:**
  1. **Where it is first captured:** on the quote. Every General policy but a migrated one is issued from an accepted quote version (`IssuePolicy`), and the quote is where its terms are offered and rated, so the arrangement is stated on `GeneralCreateQuote` and the policy starts with it from its period start. Nothing on `GeneralIssuePolicy` changes. Each quote version states its own, as it states its risks: a version made with `fromQuoteId` doesn't inherit the previous one's. The broker portal's quote takes none.
  2. **Scale:** shares are per cent with four decimals, `numeric(7,4)`, as every per cent General stores (instalment loading, adjustment); a share with more decimals is refused (`GENERAL_COINSURANCE_INVALID`).
  3. **Rounding:** an amount at a share is rounded to the cent, half away from zero (`ShareOf`, in the domain and in the contract). Each figure (annual premium, sum insured, each coverage's sum insured and premium) is rounded on its own, so the coverages' shares may differ from the premium's share by a cent.
  4. **The role check:** each co-insurer must hold `CO_INSURER` on the day the arrangement is recorded (the quote's creation, the endorsement's draft), in any domain and context; it isn't checked again at issue, at approval or on the effective date. A co-insurer may be any party, including the proposer.
  5. **Renewal:** a renewal keeps the arrangement in effect on the expiring policy's last day, from its own start, whether renewed without re-rating or through a renewal quote.
  6. **The endorsement:** the type code is `CO_INSURANCE`, which a tenant configures in `general.cfg_endorsement_types` like any type, through its own operation (`GeneralDraftCoInsuranceEndorsement`; the generic draft refuses the type). It states the new arrangement in full; it changes neither cover nor premium, so it is rated at once with no premium change; it is approved by a second person as any endorsement (SRS-002). Applied, it adds a version from its effective date; of two versions from the same day, the later one is in effect. An endorsement may add an arrangement to a policy that had none. One that returns a policy to 100% own share isn't offered: an arrangement always names at least one co-insurer.
  7. **"Limits" (GEN-010):** read as each coverage's sum insured, the policy's own limit for it. The product's limit and deductible schedules are product terms, not policy figures, and don't change. `ownShare` gives the annual premium, the sum insured of the risks not detached, and each coverage's sum insured and premium at the share in effect on the business date (before the period starts, the first version's).
  8. **Migration:** a policy brought from a source system (OQ-158) is 100% own share; migrating co-insured policies is left for later.
  9. **The lead:** exactly one lead, the tenant or one co-insurer; a follower's share equal to the lead's is allowed; every share is above 0 and below 100%.
  10. **Until the later slices,** every module acts on the 100% figures as before: Billing bills the full annual premium even when the tenant follows, Distribution's commission is on it, Reinsurance cedes it, and claims carry no shares. The arrangement is on `GeneralPolicyIssued` and `GeneralPolicyEndorsed` (null for 100% own share) and in `IGeneralCoInsurance`, for those slices to read.
- **Proposed plan for the other slices:**
  - **Slice 2, billing and commission (A-1, GEN-010):** the accounting model is the tenant's role: leading, Billing bills 100% and General's share contract gives each follower's share to pay; following, Billing bills the tenant's share only. Billing reads the arrangement from the issue and endorsement events (and `IGeneralCoInsurance` for a re-bill), from each version's effective date. Followers' shares become payables to the co-insurer parties, through Payments. Distribution's commission follows the billed basis. Needs Ade: whether the lead keeps a fee from followers' shares, and on which share commission is paid. **Decided** by Ade on 2 January 2027 (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, Co-insurance): a lead fee percentage on the arrangement, default 0, deducted from each follower's payable; commission on the billed basis, and when following only if the arrangement says so. **Built** on branch `coinsurance-lead-fee` (V0178); its readings are OQ-242.
  - **Slice 3, claims (GEN-011):** reserves, settlement and recoveries stay at 100% with each co-insurer's share by the version in effect on the loss date; followers' shares of paid claims become receivables invoiced to them (Billing); a loss notice goes to each co-insurer from a Communications template. Needs Ade: whether a follower's notice is sent on registration, on payment, or both.
  - **Slice 4, reinsurance (GEN-012):** Reinsurance cedes only the tenant's share of the sum insured and premium (`ShareOf`), re-ceding from an endorsement's effective date when the share changes. Built: OQ-229 records its defaults.
  - **Slice 5, statements (GEN-013):** a read model per co-insurer and period fed by the events of slices 2 and 3 (premium, commission, claims, balance), with a report and export.
  - **Later:** migrating co-insured policies (item 8), and whether portals show the arrangement.
- **Open, for Ade:**
  - Whether the arrangement is also set or changed on the policy at issue, not only on the quote (item 1), and whether a new quote version should keep the previous one's.
  - The scale and rounding of shares (items 2 and 3).
  - Whether the CO_INSURER role is checked again at issue and on the effective date (item 4).
  - Whether a renewal keeps the arrangement or is stated afresh (item 5).
  - Whether an endorsement can return a policy to 100% own share (item 6).
  - What "limits" covers beyond each coverage's sum insured (item 7).
  - Whether a follower's share may equal the lead's (item 9).
  - The billing and commission questions of slice 2 and the notice question of slice 3.

### OQ-229 Co-insurance slice 4: ceding only the tenant's share, what GEN-012 leaves open (A-001 design note (c); OQ-228 slice plan; 29 December 2026)
- **What happens:** GEN-012 says Reinsurance cedes only the tenant's share of a co-insured risk. Reinsurance reads the arrangement only from `GeneralPolicyIssued` and `GeneralPolicyEndorsed` (`coInsurance`, null for 100% own share), never General's schema. The risk a treaty or facultative arrangement applies to is the tenant's share of the policy's sum insured and annual premium, by General's `GeneralCoInsurance.ShareOf` (`CoInsuredRisks.OwnShare`); the treaty arithmetic is unchanged (OQ-063 item 1). A policy without an arrangement cedes exactly as before (GEN-014). No migration, no contract shape change, no new error code. Where GEN-012 and note (c) are silent, the code follows the defaults below, each marked `TODO(spec)`.
- **Built, as proposed:**
  1. **Retention and capacity:** apply to the tenant's share, as to any risk the tenant writes: a surplus treaty's retention amount is compared with the tenant's share of the sum insured, and a capacity caps what is ceded of that share. A quota share cedes the same percentage either way. So a co-insured risk whose share is within a surplus retention cedes nothing under it.
  2. **Facultative:** an arrangement for the policy number cedes its share of the tenant's share, not of 100%.
  3. **Rounding:** the tenant's share of the sum insured and of the annual premium are each rounded to the cent, half away from zero, as General's `ShareOf` (OQ-228 item 3); the treaty's ceded share (six decimals) and the ceded amounts (cents) are then rounded as for any cession.
  4. **Which arrangement:** the one the event carries: at issue (and renewal), the version in effect on the period start; on an endorsement, the version in effect on its effective date. A back-dated endorsement effective before a later share change re-cedes on the share of its own date, as it already re-cedes on the sum insured of its own date.
  5. **Re-ceding:** as for every endorsement, each cession in effect is recalculated under the treaty or arrangement in force on the effective date, as a new cession superseding the old one, which is never changed (REI-002). A cession covers the policy period and has no effective date of its own, so the ceded premium change on `CessionCalculated` is the full annual difference, not pro rata from the effective date. Finance posts an increase as `PREMIUM_CEDED`; a decrease (a smaller share) posts nothing until a return of ceded premium has a transaction type (the existing OQ-063 TODO). Nothing posted is updated (FIN-002, FIN-003).
  6. **New cessions on a share change:** only cessions in effect are recalculated, as for a sum insured change: a larger share that would now exceed a surplus retention, on a policy that ceded nothing under it, doesn't start a new cession.
  7. **Recoveries:** until claims carry each co-insurer's share (GEN-011, slice 3), a co-insured policy's settled claims are at 100%, so a proportional recovery is the cession's ceded share of the full amount paid, and an excess of loss recovery is on the full amount.
  8. **What a cession records:** its gross sum insured and premium are the tenant's share it was calculated on, so it stays reproducible from what it records (REI-002) and bordereaux show the tenant's share; the 100% figures and the share are General's (policy view, `IGeneralCoInsurance`).
  9. **Lead or follower:** the tenant cedes its own share in either role.
- **Open, for Ade:**
  - Whether retention and capacity apply to the tenant's share or to 100% (item 1), and whether a facultative share is of the tenant's share (item 2).
  - The rounding (item 3).
  - Whether a back-dated endorsement should re-cede on the share in effect now (item 4).
  - Whether a re-cession's premium change is pro rata from the effective date, and how a decrease is returned (item 5).
  - Whether a share change starts a cession under a treaty the policy didn't cede to (item 6).
  - How recoveries take the share once claims carry it (item 7, with slice 3).
  - Whether a cession should also record the share and the 100% figures (item 8).
### OQ-230 Reports batch 1: what the approved columns leave open (RPT-001; `docs/specs/reports-batch-1.md`; 29 December 2026)
- **What happens:** the ten batch 1 reports are built as approved (decisions 1 to 12). Where the spec is silent or conflicts with the schema, the code follows the readings below, each marked `TODO(spec)` where it is a guess.
- **Built, as proposed:**
  1. **Two codes are shortened.** A report code is at most 20 characters (the reports framework, Ade, 28 November 2026; `report_code varchar(20)` in `reporting.cfg_report_catalogue_and_access_rules` and `reporting.report_run`), and the schema ranks above the spec. `GENERAL_PROVIDER_LOAD` (21) is `GENERAL_PROV_LOAD`, and `INTERMEDIARY_COMMISSION` (23) is `INTERMEDIARY_COMM`. Keeping the spec's codes needs a migration widening both columns and the framework's rule.
  2. **Provider workload (`GENERAL_PROV_LOAD`):** an assessor's job is open until accepted (ASSIGNED, IN_PROGRESS, REPORTED, as `GENERAL_ASSESSMENTS` counts it) and completed when ACCEPTED; a repairer's estimate is open while SUBMITTED and completed when ACCEPTED, and a REJECTED one is neither. Neither table records when a job was accepted, so completion is dated by the record's last change (`updated_at`). A repair estimate has no currency column; it is its claim's policy's currency (BR-033, V0072's comment). The open amount is what is assessed so far (none until reported) or estimated. With no `kind`, both kinds show.
  3. **Turnaround (`GENERAL_CLAIM_TAT`):** a claim's days in a status are summed over each time it entered it (a reopened claim), from the tenant's date of the change to the next change, or to the business date while it is still in it; this includes the final statuses (CLOSED, DECLINED), whose days keep counting. The average and longest are over claims.
  4. **Status register (`GENERAL_CLAIM_STATUS`):** `status` filters the status changed to, not the current status. `daysInPrevious` is between the tenant's dates of the change and the one before it; empty on a claim's first row.
  5. **Reserve movements (`CLAIM_RESERVE_MOVES`):** the outstanding after a movement is the claim's reserves less its payments of that reserve type up to and including it, as `ClaimFinancials.Outstanding` counts them; a recovery leaves it unchanged. `netPaid` is the net of arrears (OQ-137) or, with none deducted, the amount paid. Movements of the same instant are in id order.
  6. **Treaty risk profile (`RE_RISK_PROFILE`):** bands are given as lower bounds of gross sum insured or gross premium (`bandBy`, sum insured by default), at most 20; 0 is added when the first bound is above it. A risk is each policy's latest cession under the treaty calculated by the as-at date whose period covers it, if it cedes anything; facultative cessions aren't a treaty's.
  7. **Facultative register (`RE_FAC_OUTWARD`):** the period filter is on the cession's period start, as `RE_CESSIONS`'s; the policy number is the arrangement's risk reference, of the version the cession was calculated with; `share` is the cession's ceded share (the arrangement's per cent over 100 for a cession without one).
  8. **Scope:** Reinsurance's two reports and `CASH_MOVEMENTS` are for a caller unrestricted by branch and product, as those modules' reports are (a cession and a payment have no branch). Applying product scope alone to the cessions, which carry a product, would need Ade's word.
  9. **Conversion (`SALES_CONVERSION`):** reached quotation is having entered a QUOTATION or WON stage; open is now at an OPEN or QUOTATION stage; the conversion rate is won over created, and the win rate won over won and lost (empty when neither), to four decimals. An owner group is the owner's user id.
  10. **Sales roles (decision 9):** no role template holds the Sales functions yet (OQ-224 item 5), so the sample tenant's catalogue gives the two Sales reports to the operations roles (OPERATIONS_ANALYST, COMPLIANCE_OFFICER, AUDITOR and the demo roles); a sales role joins once one exists. The claims and General reports are the operations roles' too, and the reinsurance, cash and commission reports finance's, as the existing rows of the same kinds.
      - **Decided (Ade, 2 January 2027; `docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, row "230 item 10"):** add `SALES_OFFICER` and `SALES_MANAGER` role templates holding the Sales functions and reports. Built on branch `sales-role-templates` (not merged); the split and the catalogue rows are OQ-245.
  11. **Who and what:** the pipeline's `opportunity` is the opportunity's id (it has no number), and owners show by user id, as providers show by party id (OQ-208).
- **Open, for Ade:** confirm or change items 1 to 11; in particular the shortened codes (item 1), how completion is dated (item 2) and the two rates (item 9).

### OQ-231 Reinsurance extensions: the slice plan, and slice 1, participants, what REI-004 leaves open (A-001 design notes (d) and (h) step 6; REI-004 to REI-023; 29 December 2026)
- **What happens:** the reinsurance extensions (E01, REI-004 to REI-023) and the reinsurer portal (note (d)) are too big for one branch, so they are built in the slices below, in dependency order, each merged with its contract and tests. Slice 1 (REI-004) is merged (`fba8cb2`). Where REI-004 is silent, the code follows the defaults in items 1.1 to 1.12 (slice 1's items 1 to 12 below), each marked `TODO(spec)` where it is a guess.
- **What existed before:** a treaty is tier 1 static data (`reinsurance.cfg_treaty_definitions`, maker-checker through the static data lifecycle), whose `participants` column already held `[{"reinsurer", "share"}]`, unchecked; only the first entry was used, as the reinsurer adapter's partner (the "lead"). Cessions (`reinsurance.cession`, never changed, superseded on recalculation, REI-002) and recoveries (`reinsurance.recovery`, IDENTIFIED, BILLED, SETTLED) were per treaty, with no participant.
- **Slice 1, built, as proposed (REI-004):**
  1. **Where participants live:** in the treaty version's own `participants`, as before: no new treaty table and no catalogue change. A version is now checked when it is drafted, edited or imported (`TreatyParticipantsValidator`, 422 with a `participants` field error), and approved by a second person as any tier 1 static data (SRS-002). The first participant listed is the lead.
  2. **Scale:** a share is per cent, above 0 and at most 100, to four decimals at most, as co-insurance shares (OQ-228 item 2); stored `numeric(7,4)` on each part. The shares total exactly 100.0000; each reinsurer participates once; at least one participant.
  3. **Rounding and the remainder:** each part is the amount × share ÷ 100, cut down to the cent; the cents left over go one each to the participants whose parts lost most in the cut, the earlier listed first on a tie (so an odd cent on an even split goes to the lead). The parts always total the whole and none is negative. The cession's and recovery's own amounts are rounded as before (half away from zero, OQ-063). The alternative is "rounded half away from zero, the lead takes the difference", which can make a very small lead part negative.
  4. **Existing data:** nothing is migrated. Cessions and recoveries calculated before V0169 have no parts (`participants` is empty), because they weren't calculated per participant and the treaty JSON was never checked, so made-up parts would assert a split nobody calculated (REI-002 reproducibility). A treaty with one reinsurer at 100% (every sample and test treaty) cedes and recovers exactly the same amounts as before, all of them to that reinsurer, and its events are unchanged.
  5. **The reinsurer register:** a participant's code isn't checked against `reinsurance.mst_reinsurer_register`, nor its status (APPROVED, RESTRICTED, NOT_APPROVED). Whether a NOT_APPROVED or RESTRICTED reinsurer may participate, and whether reinsurers become parties (note (d) links portal users to a reinsurer party), is open.
  6. **Recoveries:** a proportional recovery is split by the shares its cession was split by, not by the treaty in force on the payment date. For a cession calculated before V0169, by the very treaty (or facultative arrangement) version it was calculated under, as that version names its participants; unsplit, as before, when that version can't be found or its participants aren't valid. An excess of loss recovery is split by the participants of the treaty version in force on the payment date.
  7. **The recovery's lifecycle** stays the treaty's: it is billed to the lead through the adapter and settled whole, as before. Billing, receipts and settlement per participant come with slice 8 (REI-017, REI-018).
  8. **A treaty version whose participants aren't valid** (left from before the check) can't be applied: its cessions and excess of loss recoveries are parked as configuration (`TREATY_NOT_APPLICABLE`, item `RI_TREATY_NOT_SUPPORTED`; ADR-022) until a valid version is published. No new error code, so the AI-2 evaluation set doesn't change. An excess of loss recovery refused for any other `RI_TREATY_NOT_SUPPORTED` reason (a retention that isn't an amount) now parks too, where before it was retried and dead-lettered.
  9. **Facultative:** an arrangement names one reinsurer, which takes all of the cession (one part at 100%). Several participants on a placement come with slice 9 (REI-019).
  10. **Records:** each part is a row beside its cession or recovery (`reinsurance.cession_participant`, `reinsurance.recovery_participant`), with its order, reinsurer, share, amounts and currency; insert-only for `insys_reinsurance` and RLS forced (V0169). `CessionView` and `RecoveryView` show `participants`, the lead first.
  11. **Events and postings:** `CessionCalculated`, `RecoveryBilled` and `RecoverySettled` are unchanged and carry the treaty's totals, so Finance posts as before. Postings per participant come with REI-023 in slice 7 (statements) and slice 8.
  12. **Bordereaux** stay one per treaty and period, one row per cession; whether a participant gets its own bordereau is for slice 7.
- **Proposed plan for the other slices** ("needs Ade" marks what must be decided before building; REI-023 applies in every slice that creates a reinsurance transaction: each posts to the ledger through versioned posting rules, in Finance, from an event written through the outbox in the same transaction as the record, so no reinsurance invoice exists without its posting):
  - **Slice 2, excess of loss programmes (REI-005, REI-006, REI-009, REI-010):** a programme's layers, each with its retention and limit per occurrence, an annual aggregate limit and aggregate deductible; a recovery allocated layer by layer up to the aggregate; remaining capacity per layer after recoveries (and, from slice 3, reinstatements); the loss net of facultative recoveries, co-insurers' shares and salvage and subrogation, by the treaty's net loss definition, recalculated when any of these change. **Needs Ade:** whether layers are a new static data table (a catalogue and V0002-style change, tier 1 maker-checker) or columns on the treaty; what "occurrence" groups claims by (an event code on the claim, which claims don't record yet); and the net loss definition's options. Depends on co-insurance slice 3 (GEN-011, claims carrying co-insurers' shares) and on Claims publishing salvage and subrogation recoveries. **Decided** by Ade's decisions record of 2 January 2027 (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, Reinsurance slice 2: layers a new tier 1 table under the treaty, the occurrence an optional event code on a General claim, the net loss flags on the treaty). **Built** on branch `rei-layers` (V0179), not merged; the readings are OQ-243.
  - **Slice 3, reinstatements and indexation (REI-008, REI-007):** per layer the number of reinstatements and the reinstatement premium rate; reinstatement premium calculated when a recovery erodes the layer, pro rata as to amount and, where the treaty says so, as to time; indexation (SHOULD) adjusting retention and limit by an index. **Needs Ade:** A-3 takes the formulas from each treaty's terms with no platform default, so the shape of those terms (rate, count, time basis) is needed; for indexation, the index and where its values come from. **Decided** by Ade's decisions record of 2 January 2027 (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, Reinsurance slice 3: per layer the number of reinstatements or unlimited, a rate per reinstatement of the layer's premium, a pro rata as to time flag, pro rata as to amount always; indexation as tenant static data of index values and a franchise percentage per treaty, no external feed). **Built** on branch `rei-reinstatements` (V0183), not merged; the readings are OQ-248.
  - **Slice 4, minimum and deposit premium and adjustment (REI-011, REI-012):** MDP per layer with its instalment schedule, invoiced to participants (split as in slice 1) and tracked paid against due; at the treaty year's end the adjustment premium (adjustable rate on subject premium, less MDP paid) invoiced or credited. **Needs Ade:** where reinsurance debit and credit notes live (Reinsurance's own records posted to Finance, or Billing invoices) and what subject premium is (gross net premium income from which modules' figures). **Decided** by Ade's decisions record of 2 January 2027 (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, Reinsurance slice 4: the notes live in Reinsurance as its own technical accounts, posted to Finance through versioned posting rules; subject premium is gross net premium income, the own-share gross written premium on the treaty's classes less returns and inuring reinsurance, from General and Reinsurance events). **Built** on branch `rei-technical-accounts` (V0185), not merged; the readings are OQ-249.
  - **Slice 5, commissions (REI-013, REI-014):** profit commission per treaty terms (rate, management expense percentage, deficit carried forward), with clean-cut portfolio entries and withdrawals; sliding-scale commission (SHOULD). **Needs Ade:** the terms' shape (A-3), and how portfolio entries and withdrawals are valued.
  - **Slice 6, taxes (REI-015):** reinsurance taxes by jurisdiction and applicability (withholding or non-resident tax on premium, VAT on premium and commission for locally registered reinsurers), each posted to its configured account. **Needs Ade:** a new static data table (catalogue change) or Finance's existing tax configuration, and which reinsurer attributes (residency, local registration) decide applicability: the register holds only the country.
  - **Slice 7, statements (REI-016):** per treaty, participant or broker, and period (monthly to yearly): premium, commission, taxes, claims paid, outstanding claims, cash calls, portfolio movements and the net balance, from a Reinsurance read model fed by slices 1 to 6. **Needs Ade:** how reinsurance brokers are recorded (a register or parties) and linked to the reinsurers they place (note (d)); and whether outstanding claims come from a Claims contract read.
  - **Slice 8, cash calls, receipts and payments (REI-017, REI-018):** cash calls on large losses per treaty terms, invoiced to participants; one receipt across several recoveries or debit notes (by selection or file upload), partial payments, and facultative premium paid to participants' verified bank accounts through Payments; per participant settlement of recoveries (item 1.7). **Needs Ade:** the cash call threshold's terms, and reinsurers as parties (bank accounts and their verification are Party's); depends on slices 4 and 7.
  - **Slice 9, facultative placements and override approval (REI-019, REI-020):** placements with participants, shares, premium and commission; a risk above treaty capacity held as pending placement and referred for approval before issue; participants notified of the placement and of losses from templates; a manual override of an automatic cession referred for second-person approval with a reason (Workflow). **Needs Ade:** how issue is held (General asking Reinsurance through a contract query before issue, or an issue hold released by an event), since a General command can't change a Reinsurance record.
  - **Slice 10, the reinsurer portal (REI-021, note (d)):** audience REINSURER in `/identity/me`, Keycloak client `reinsurer-portal` with MFA, role template `REINSURER` with the `REINSURER_PORTAL` functions; a user linked to a reinsurer party, or to a broker acting for named reinsurers, sees only their own treaties' and placements' statements, accounts, recoveries and loss notices, every read limited on the back end to the participant's own parts (slice 1). Note (d) decides the shape; **needs Ade** only for the reinsurer-party link (as slice 7). Depends on slices 1, 7 and 9.
  - **Slice 11, letters (REI-022, SHOULD):** recovery and demand letters per recovery type from Communications or Documents templates. No decision needed beyond the template types.
- **Open, for Ade:**
  - Confirm or change items 1.1 to 1.12; in particular the rounding (item 1.3), no backfill (item 1.4), the register check (item 1.5) and which shares a recovery takes (item 1.6).
  - The decisions each later slice is marked as needing.
  - Slice 4: items 4.5 (a reason on the request) and 4.6 (reopens by upheld cases). Slice 13: items 13.1 (a reopened claim's remaining limit) and 13.3 (Life's premium position).

### OQ-232 Claims extensions: the slice plan, and slice 1, multi-level approvals, what WFL-006, WFL-007 and CLM-007 leave open (A-001 design notes (g) and (h) step 7; GEN-015 to GEN-020, CLM-006 to CLM-013, WFL-006, WFL-007; 29 December 2026)
- **What happens:** the claims extensions (E04) are too big for one branch, so they are built in the slices below, in dependency order, each merged with its contract and tests. Slice 1 is multi-level approvals (WFL-006, CLM-007, and the part of WFL-007 note (g) names: the requester sees each level's outcome), merged (`44f2eba`). Where WFL-006, WFL-007, CLM-007 and note (g) are silent, the code follows the defaults in items 1.1 to 1.14 (slice 1's items below), each marked `TODO(spec)` where it is a guess.
- **What existed before:** every module asks for maker-checker approval with `workflow.ApprovalRequested` (`BuildingBlocks.Contracts.Approvals`); Workflow keeps one `workflow.approval` per request, decided once by a checker who is not the maker (SRS-002), holds authority for the type covering the amount (`workflow.cfg_delegation_and_approval_authority`, or a module's own limits through `IApprovalAuthoritySource`, Life claims; WFL-004), is in scope (F103), holds any permission and function the requester named, and isn't excluded by the owning module (BR-109). A grant raises `workflow.ApprovalGranted`, any other ending `workflow.ApprovalRejected`. The checker's inbox is the decidable list and count (BR-004); the requester's is `/workflow/approvals/mine` (DE-044) and a follow-up task when an approval expires or is withdrawn. Nothing sends email to staff: Communications sends only to parties (`NotificationRequested.RecipientPartyId`). Claims raise approvals in three places: General's settlement (`CLAIM_SETTLEMENT`), the Claims Framework's payment instruction (`CLAIM_PAYMENT`) and Life's claim (`LIFE_CLAIM`). No category existed. Finance converts currencies only inside its own posting (`IFinanceConfiguration.Rate`); no Contracts query exposes a rate.
- **Slice 1, built, as proposed (WFL-006, CLM-007, WFL-007 in part):**
  1. **Where bands live:** a new tier 1 static data table `workflow.cfg_approval_levels` (CFG, scope T; V0170), maker-checker through the static data lifecycle like the delegation table it sits beside: `approval_type`, `approval_category` (empty: any category), `amount_from` (in the tenant's base currency, at least 0) and `levels` (1 to 5). A band runs from its `amount_from` up to the next band's.
  2. **Which band applies:** the rows in force on the business date for the approval's type; those for its category if any exist, otherwise those without a category; the one with the highest `amount_from` at or below the amount, the most levels on a tie. An approval without an amount is compared as 0. None applies: one level, so every existing approval type is unchanged until a tenant configures it.
  3. **When:** the number of levels is fixed when the approval is created (`required_levels` on the approval). A band changed later doesn't change approvals already waiting.
  4. **At most five levels:** a guard, not from the SRS.
  5. **Currency (note (g)):** an amount in the base currency is compared as it is. **An amount in another currency, or when the tenant has no base currency, takes the most levels any band of its type and category requires (fail closed), `TODO(spec)`:** note (g) says the business date's rate, but Finance exposes no rate through a Contracts query. Needs Ade: whether Finance publishes `IExchangeRates` (its SPOT rate in force on the day, `finance.ref_exchange_rates_and_rate_types`) for Workflow to use.
     - **Decided (Ade, 2 January 2027; X1 in `docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`):** Finance publishes `IExchangeRates`; an amount in another currency is compared at the business date's spot rate, and without one still fails closed. Built on branch `finance-exchange-rates`; readings in OQ-239.
  6. **Who decides each level:** a different person from the maker and from every earlier level's checker (refused with the existing `MAKER_CHECKER_SAME_PERSON`, so no new error code), with every check a single-level approval has: scope, the named permission and function, exclusions, and authority for the type covering the whole amount. **No level needs a more senior role or a higher limit than another** (`TODO(spec)`): the SRS says "within authority", and nothing ties a level to a role.
  7. **Pending until the last level:** an approval of a lower level leaves it REQUESTED, with a new row version (ETag), and in the decidable list of everyone else who can decide it. Only the last level's approval grants it (APPROVED, `workflow.ApprovalGranted` with that checker, as before).
  8. **Rejection at any level** ends it as a rejection does today (REJECTED, `workflow.ApprovalRejected` with the rejecting checker). Expiry and withdrawal are unchanged: the time limit runs from the request for the whole approval, not per level.
  9. **History:** each decision on a level is its own insert-only row in `workflow.approval_level` (level, checker, APPROVED or REJECTED, reason, time), RLS forced, insert-only for `insys_workflow` (V0170, `module_grants.sql`); a decided level is never updated. The approval's own `checker_id`, `decision` and `decision_reason` stay the final decision's, as before. Every decision from V0170 on writes its level row, single-level ones too (level 1); approvals decided before have none, and none is made up.
  10. **What the requester and checkers see (WFL-007):** `WorkflowApprovalView` gains `requiredLevels`, `approvedLevels`, `category` and `levels` (each level's checker, decision, reason and time), on the approvals list and read and on my requests (`/workflow/approvals/mine`). A single-level approval shows `requiredLevels` 1.
  11. **Categories (CLM-007):** a new static data table `claims.ref_claim_approval_categories` (REF, scope GT, tier 2, Claims Framework), with three global rows from CLM-007's examples: `REPAIR_AUTHORISATION`, `CASH_IN_LIEU` and `TOTAL_LOSS_DISCHARGE`; a tenant adds its own. `ApprovalRequested` gains an optional `Category`, kept on the approval (`workflow.approval.category`).
  12. **Where claims carry a category:** General's settlement request (`GeneralRequestSettlement`) takes an optional `approvalCategory`, checked in force through the Claims Framework's `IClaimApprovalCategories` (422 `VALIDATION_FAILED` on the field otherwise), and its approval carries it. Without one, the settlement's approval has no category, as before. The Claims Framework's payment instruction and Life's claim take none yet: CLM-007's examples are General settlements. Needs Ade: whether they should.
  13. **Audit:** each level's decision is audited as a decision is today (`APPROVAL` Approve or Reject, with the level).
  14. **Not in slice 1:** email (slice 2) and the requester's configurable window (slice 3). Until slice 2, approvers learn of an approval waiting for their level from their decidable list and count, and requesters from my requests.
- **Slice 4, merged `461fb0a` (CLM-011):** reopening a closed or declined claim needs a second person's approval. Where CLM-011 is silent, the code follows the defaults below; items marked `TODO(spec)` are guesses for Ade to confirm.
  1. **What existed:** General reopened a closed or declined claim at once (`POST /general/claims/{id}/reopen`, `GENERAL_CLAIM_REOPEN`, `general_claim.update`). Life and the Claims Framework have no reopen command: a Life (and General, and Health) claim reopens only when a dispute or appeal linking it is upheld (`CaseDecided`, OQ-103). So "Life's reopen likewise" has nothing to change.
  2. **How:** the same endpoint and function now ask for a new approval type, `CLAIM_REOPEN` (business reference `GENERAL_CLAIM_REOPEN`, the claim's ID; it opens with `GeneralGetClaim` and is scoped as the claim, F103), as Finance's `PERIOD_REOPEN` does: no amount, no subject hash, no required permission (as the settlement's). Granted, the claim is `Reopened` and assessment resumes as before; rejected, expired or withdrawn, the request is cleared. A grant the claim won't take (no request waiting) parks as `APPROVAL_NOT_APPLIED` (D-5).
  3. **While it waits the claim stays closed or declined** (the default this plan named), with `reopen.pending`, `reopen.requestedBy` and `reopen.requestedAt` on the claim view (`general.claim.reopen_requested_by`, `reopen_requested_at`, `reopen_approval_id`; V0171). A second request while one waits is 409 `INVALID_STATE_TRANSITION` (no new error code). A declined claim can still be closed while its reopen waits; a grant then reopens the closed claim.
  4. **Who decides:** a checker other than the requester (SRS-002, refused in Workflow and again by the claim), with authority for `CLAIM_REOPEN` (`workflow.cfg_delegation_and_approval_authority`; an approval with no amount, as `GENERAL_NON_RENEWAL`). The claims manager's role template approves it; the sample tenant's seed gives that role authority at limit 0, as the other approvals with no amount. Levels by band (slice 1) apply as to any type: with none configured, one level.
  5. **No reason is asked for** (`TODO(spec)`): CLM-011 names none, and the endpoint had no body. The approval's summary is "Reopen claim {number}". Needs Ade: whether the requester must give a reason (a body `{ reason }`) for the checker.
     - **Decided (Ade, 2 January 2027; `docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, row 4.5): a required reason of at most 500 characters, shown to the checker and kept in the audit trail.** Built on branch `claims-approval-emails`: `GeneralClaimReopen` takes `{ reason }`, the approval's reason is "Reopen claim {number}: {reason}", and the request's audit entry keeps it. Readings in OQ-246 items 1.1 to 1.3.
  6. **A reopen by an upheld dispute or appeal still needs no approval** (`TODO(spec)`): the case's decision is the reason (OQ-103), so it reopens at once as before, in General, Life and Health. If a General claim's own reopen was waiting, its approval is withdrawn (`ApprovalWithdrawn`, "Reopened by case …"). Needs Ade: whether CLM-011 covers these reopens too.
  7. **Audit:** the request is audited (`GENERAL` `RequestReopenClaim`, with the claim's status); the decision is audited by Workflow, as every approval's.
  8. **Behaviour change:** before, `POST /general/claims/{id}/reopen` returned the claim `Reopened`; now it returns it still `Closed` or `Declined` with `reopen.pending` true. That is what CLM-011 requires; the front end must show the waiting state and offer no second request.
- **Slice 13, merged `461fb0a` (CLM-013, SHOULD):** the General claim view (`GET /general/claims/{id}` only) gains `figures`: the policy's premium position from Billing's existing Contracts query (`IPolicyArrears`: overdue instalments, oldest due date, outstanding, in the policy's currency) and the claim's limits by the settlement's own code (GEN-008, F062 §2): `coverageLimit` (the least of the sum insured and the coverage's limits and sublimits, `ExcessCalculator.Cap`), `aggregateLimit` and `aggregateRemaining` (`ClaimsAggregate.Remaining`: less the policy's other claims' settlements on the coverage in the period) and `remainingLimit` (the lesser of the two). Read only.
  1. **"Remaining limit"** (`TODO(spec)`): read as the most this claim can still be settled at under the settlement's own rules. The settlement doesn't subtract an earlier settlement of the same claim (after a reopen), so neither does the figure. Needs Ade: whether a reopened claim's remaining limit is net of what it was already paid.
     - **Decided (Ade, 2 January 2027; `docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, row 13.1): yes, and the settlement too.** Corrected on branch `claims-reopen-net-limit`: both are net of what the claim was already paid (its settlements whose payment completed, `general.claim.settled_to_date`, V0174).
  2. **Who sees the premium position:** any reader of the claim (`general_claim.read`); no Billing permission is asked, as CLM-013 puts it on the claim screen. It is the arrears summary only, never invoices.
  3. **Life's claim view is unchanged:** a Life claim pays a benefit with no limit or aggregate, so only the premium position would apply. Needs Ade: whether Life's claim view should show it.
- **Proposed plan for the other slices** ("needs Ade" marks what must be decided before building):
  - **Slice 2, email to approvers and requesters (WFL-007):** Workflow publishes `workflow.ApprovalLevelDecided` and Communications emails the requester each level's outcome, and the people who can decide the next level that it waits for them, besides the inbox. **Needs Ade:** staff users aren't parties, so Communications needs a user recipient whose address Identity resolves (`iam.user_account.email`), a new notification shape (`NotificationRequested` carries a party); who "approvers" are (everyone with authority, scope and function for the approval, which can be many, or a queue address per role); the notification types and default templates; and whether a user can opt out. **Decided:** `docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md` (X2, and this slice's row). The shared staff-user recipient (X2) is built on branch `communications-staff-recipient` (OQ-240); the approval emails themselves, their types and templates and the users' opt-out are still this slice's. **Built on branch `claims-approval-emails`** (migration V0184), as the record's row Slice 2 says: three notification types with default English and French templates in the sample seed, approvers found by the inbox's own rules, a role's queue address instead of its users, and each user's email choice; readings in OQ-246.
  - **Slice 3, the requester's window (WFL-007):** my requests show decided approvals for a configurable number of days (Workflow tenant static data, or a tenant setting). **Needs Ade:** the default number of days, and whether older ones leave the list or only the default filter. **Decided** (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, row Slice 3): 30 days by default, as tenant static data; older approvals leave only the default filter and stay findable. **Built on branch `claims-approval-emails`** (`workflow.cfg_requester_window`, V0184); readings in OQ-246.
  - **Slice 4, reopening needs approval (CLM-011):** reopening a closed or declined General claim asks for an approval (a new type, `CLAIM_REOPEN`) and the claim reopens only when it is granted; Life's reopen likewise if it has one. No decision needed beyond confirming the default that the claim stays closed while it waits.
  - **Slice 5, partial and total loss (GEN-015, GEN-016):** a claim classified PARTIAL or TOTAL from its assessment or settlement; a total loss sets a total-loss status on the insured item that blocks endorsements, renewals and new claims on it (an override by approval, a multi-level type from slice 1), and notifies underwriting. **Needs Ade:** where the insured item's status lives (General's risk object, its policy risk, or both), who "underwriting" is (a work queue task or a notification), and what the override lifts (one action, or the status).
  - **Slice 6, salvage (GEN-017 to GEN-019):** a write-off starts salvage on the item; a lot is published, bids recorded, the buyer selected (highest compliant bid, or an approved override), the sale recorded, then a debit note to the buyer with taxes and due date (Billing), receipted and posted to the ledger (Finance, from an event). Depends on slice 5. **Needs Ade:** whether bidders are parties (and bid through the provider portal of E05 or are recorded by staff), what makes a bid compliant, and the salvage taxes; the existing `general.cfg_salvage_disposal_methods` is used for the method.
  - **Slice 7, subrogation (GEN-020):** configurable indicators flag claims with a liable third party; the potential recovery is the claim amount × the liability share, recalculated when the claim changes; the demand letter from a template, beside General's existing recoveries. **Needs Ade:** the indicators' shape (Rules expressions on claim facts, as fraud indicators are, or a list of loss causes), and where the liability share is recorded.
  - **Slice 8, the legal register (CLM-006):** suits and summons linked to a claim or to no policy, court dates on business calendars, several legal representatives per appearance, appeals linked to the earlier matter, status, outcome and costs. A Claims Framework record. **Needs Ade:** whether representatives are parties with a role, and whether costs post to the ledger or are recorded only.
  - **Slice 9, fraud counts across claims (CLM-009):** a fraud indicator counts claims sharing an attribute (police station, claimant, repairer, vehicle model) over a period, from the claim register. **Needs Ade:** the list of attributes, and where the police station and vehicle model are recorded on a claim, as neither is today.
  - **Slice 10, turnaround and reminders (CLM-010):** time in each claim stage measured from the status history, and reminders for outstanding documents at a configurable interval through Communications (to parties, so not blocked by slice 2). **Needs Ade:** the stages measured and the default interval.
  - **Slice 11, proxies and the diary (CLM-012, SHOULD):** a user delegates their tasks during an absence; a personal diary. **Needs Ade:** whether a proxy also takes the absent user's approval authority (the delegation table's `delegation_allowed` column is unused today) or only their tasks, given SRS-002.
  - **Slice 12, providers' specialisations and service levels (CLM-008, SHOULD):** with E05 (the General provider portal and repair bidding), which builds the provider records it extends.
  - **Slice 13, the claim screen's figures (CLM-013, SHOULD):** the policy's premium position (Billing's arrears contract) and the remaining limit and aggregate (General already computes these for settlement) on the claim view. No decision needed.
- **Open, for Ade:**
  - Confirm or change items 1.1 to 1.14; in particular the fail-closed currency rule and a Finance rates contract (item 1.5), no per-level seniority (item 1.6), level rows for single-level approvals (item 1.9) and categories on General settlements only (item 1.12).
  - The decisions each later slice is marked as needing.

### OQ-233 Receipting, overpayments and fiscalisation: the slice plan, and slice 1, receipts and a payment's reversal, what BIL-005, BIL-012 and PAY-006 leave open (A-001 design notes (e) and (h) step 9; BIL-005 to BIL-012, PAY-006, DST-005, DST-006, FIN-008 to FIN-012, DOC-009, INT-009; 30 December 2026)
- **What happens:** E06 is too big for one branch, so it is built in the slices below, in dependency order, each merged with its contract and tests. Note (e)'s decisions (approved by Ade, 28 December 2026) stand and are not asked again: a receipt is dated the business date and corrected by reversal and re-receipt (A-5); an overpayment is a credit on the payer, allocated on request or to the oldest amount due if the tenant turns that on, refunded with approval through Payments (A-2); a credit note goes only to another account of the same payer; batch import is all or nothing with a confirmed warning on a bank reference already used; a pro forma is released after a manager's approval and signed with a key in the key service; an invoice waits as "pending fiscalisation" where the jurisdiction requires it, a failure parks and retries (ADR-022), and the connector is built when a tenant names its tax authority (A-8, INT-008); a credit never expires. Slice 1 is receipts (BIL-005, BIL-012) and a payment's reversal (PAY-006), merged `791e530`. Where BIL-005, BIL-012, PAY-006 and note (e) are silent, the code follows items 1.1 to 1.15, each marked `TODO(spec)` where it is a guess.
- **Slice 1, built (BIL-005, BIL-012, PAY-006):**
  1. **What existed:** Payments received money (`POST /payments/payments` inbound, sent to the provider at once, or a debit order collected on `billing.InvoiceIssued`), confirmed by the provider or a callback, or by a person deciding an unknown outcome (BR-042), and raised `payment.PaymentReceived`. Payments then allocated it with Billing's plan (`IAllocationPlanner`, BIL-003; `payment.payment_allocation`), Billing applied each `payment.PaymentAllocated` to its invoice, and Finance posted `PAYMENT_RECEIVED`. A succeeded payment was reversed at once by one person (`POST /payments/payments/{id}/reverse`, `PAYMENTS_REVERSE`, a privileged function of the finance manager's template), with reversing allocation rows, its invoices reopened and Finance reversing its posting. **There was no receipt, receipt number, narration or collecting bank anywhere;** the CASH_MOVEMENTS report says so ("receipts are payments in, not numbered receipts"). Billing numbered invoices and credit notes with the prefix of `billing.cfg_document_numbering_schemes` and a suffix from the record's ID, not a counter (OQ-058).
  2. **Where receipts live:** in Billing (`billing.receipt`, `billing.receipt_allocation`, V0172), from Payments' events, as BIL-005 is Billing's and the invoices, instalments and payer are there. One consumer (`billing.Receipting`) takes `PaymentReceived`, `PaymentAllocated` and `PaymentReversed`, so a payment's events apply in order (ADR-022 decision 3). Every payment received is receipted, whatever its purpose. A payment received before V0172 has no receipt; none is made up.
  3. **Number:** as invoices: a new document type `RECEIPT` in `billing.cfg_document_numbering_schemes` (V0172 widens its check) for the prefix, `RCT-` by default, then a suffix from the receipt's ID. **Not a gap-free sequence** (`TODO(spec)`, OQ-058's counter). Needs Ade: whether receipts must be numbered in an unbroken sequence (some tax authorities require it, which would also matter for slice 11).
     - **Decided by Ade on 2 January 2027: yes, as X5** (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`). Built on branch `billing-unbroken-numbering` (V0177): receipts and their reversals share one unbroken sequence per tenant and year, as invoices and credit notes have theirs; receipts already issued keep their numbers. Readings in OQ-241.
  4. **Narration:** an inbound payment takes an optional `narration` (at most 200 characters; `payment.payment.narration`, V0172), carried on `PaymentReceived`. Without one, the receipt reads "Premium payment PAY-…" (its purpose and the payment's reference) (`TODO(spec)`). A debit order Payments collects itself has none.
  5. **Cover dates (`TODO(spec)`):** each allocation shows the cover its invoice bills: from its first instalment's due date to the day before the period after its last one's (twelve months over the frequency's periods a year), never past the schedule's end. An invoice of no instalment (a recovery, a commission clawback, a premium brought from before migration) shows none.
  6. **Payer:** the payment's counterparty, else the payer of the billing account it pays (through its invoice, or a `BILLING_ACCOUNT` reference). A payment with neither has no payer and nobody is notified (`TODO(spec)`; logged).
  7. **Collecting bank (`TODO(spec)`):** the payment's provider (`payment.mst_payment_provider_and_bank_register`, a bank, gateway or mobile money operator), as `collectingBank`. Needs Ade: whether it should rather be the tenant's own account the money reached (`payment.mst_tenant_bank_accounts`, purpose COLLECTIONS), named on the payment; nothing records that today.
  8. **Date (BIL-012):** the business date Billing issues it on, whatever the money's value date (shown separately, `valueDate`). The receipt refuses any other date (`VALIDATION_FAILED`, "a receipt is dated the business date … reversed and receipted again"). No request names a receipt's date in slice 1, so nothing can back-date one; the batch import (slice 4) will refuse a line dated otherwise. No new field was invented to be refused.
  9. **Correction by reversal (BIL-012, FIN-002, FIN-003):** when a received payment is reversed, its receipt is reversed by a receipt of its own: kind `REVERSAL`, numbered and dated the business date, naming the receipt it reverses, with the reversal's reason and the allocations it reverses. The original is never changed: both tables are insert-only for `insys_billing` (`module_grants.sql`) and a trigger refuses any update or delete, even the owner's. Re-receipt is the new payment's own receipt. **Not built:** reversing a receipt alone while its payment stands (a wrong narration, say). Needs Ade: whether that is wanted, and if so who may do it and whether it needs approval.
  10. **The payer's notice:** a new notification type `RECEIPT_NOTICE` (Communications' platform types), requested when the receipt is issued, with merge fields `receipt_number`, `receipt_date`, `amount`, `currency` and `payment_ref`; never the narration, which is free text. As every notice, a tenant configures the type and its template; until then the request parks (`NOTIFICATION_TYPE_NOT_CONFIGURED`). The sample tenant's seed configures it with the others. The payer is not told of a reversal (`TODO(spec)`). Needs Ade: whether a reversal notice is wanted, and whether the notice should list the allocations (they come after the receipt, as Payments allocates).
  11. **Reads:** `GET /billing/receipts` (by payment, payer, account and receipt date, cursor-paged) and `GET /billing/receipts/{id}`, on a new screen `BILLING_RECEIPTS` ("Receipts", French AI draft "Reçus d'encaissement"), with `invoice.read`. Scope (F103): a receipt carries the product and node of the invoice it pays, or of its account when that bills one product and node; one paying no record, or an account across several, is read only by callers without a scope limit (`TODO(spec)`). No portal read yet.
  12. **A payment's reversal needs a second person (PAY-006):** `POST /payments/payments/{id}/reverse` now asks for a new approval type `PAYMENT_REVERSAL` (business reference `PAYMENT`, the payment's ID, as `UNKNOWN_PAYMENT_RESOLUTION`; the amount and currency are the payment's) and returns 202 with the payment still Succeeded and `reversalRequest` set (`payment.payment.reversal_requested_by`, `reversal_requested_at`, `reversal_reason`, V0172). A second request while one waits, or a payment not Succeeded, is 409 `INVALID_STATE_TRANSITION` (no new error code). The requester never decides it (SRS-002, refused in Workflow and again by the payment). Granted, the payment and its allocations are reversed as before (`reversal_approval_id`), its invoices reopen, the ledger reverses and its receipt is reversed; rejected, expired or withdrawn, the request is cleared and the payment stays Succeeded; a grant for a changed request parks (`APPROVAL_NOT_APPLIED`, D-5). It applies to payouts too, as PAY-006 says "a payment". The finance manager's template approves it; the sample seed gives that role authority to 5 000 000 ZAR, as the payout release.
  13. **Audit:** the request is audited (`PAYMENT` `RequestReversal`, with the reason); Workflow audits the decision. A receipt is a record change of its own (`RECORD_CHANGED`).
  14. **No new error code,** so no AI-2 evaluation case is added or changed.
  15. **Not in slice 1:** an overpayment's credit (the excess of a payment over what it was allocated still sits unallocated on the payment, as before), batch import, statements and the rest below.
- **Proposed plan for the other slices** ("needs Ade" marks what must be decided before building):
  - **Slice 2, overpayments as credit (BIL-006, A-2):** what a received payment leaves unallocated becomes a credit on the payer, allocated on request or, when the tenant turns it on, to the payer's oldest amount due; a refund of it goes through the existing refund approval and Payments. **Needs Ade:** whether the credit is held per payer across all their billing accounts or per account (note (e) says "on the payer"; refunds today are per account), where the tenant's automatic-allocation switch lives (a Billing tenant setting, or the allocation rules `billing.cfg_allocation_rules`), and whether a credit in one currency may pay an amount due in another (the default would be no).
    - **Decided by Ade on 2 January 2027** (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, Receipting, row "Slice 2"): per payer across their billing accounts (note (e)), each credit remembering the account it came from for refunds; the automatic-allocation switch is a Billing tenant setting; a credit never pays an amount due in another currency. **Built on branch `billing-overpayment-credit`** (V0182); readings in OQ-247.
  - **Slice 3, credit notes to another account (BIL-007):** a credit note's credit allocated to another account of the same payer only (decided). Depends on slice 2's credit. No decision needed beyond slice 2's.
  - **Slice 4, batch receipt import (BIL-008):** a spreadsheet template, all or nothing, each line a payment received and receipted; a bank reference already used warns and needs confirmation. Depends on slice 1. **Needs Ade:** the template's columns; what the "bank reference" is (the bank statement's reference, or the payment's external reference); whether the warning is confirmed by the importer or by a second person; and how money recorded rather than collected enters Payments (no inbound payment exists today without a provider: a "recorded" method with no gateway, say).
  - **Slice 5, statements and age analysis (BIL-009):** per policy, per customer (full history), debtors per intermediary, and age analysis per customer and per intermediary, through the reports framework with PDF and XLSX. Depends on slices 1 to 3. **Needs Ade:** each statement's columns, and how a policy's intermediary reaches Billing (Distribution's contract or an event-fed read model, RPT-002).
    - **Drafted, awaiting Ade's batch approval (2 January 2027):** the header fields, documents shown, opening balance and period rules, the statements per account, customer and policy, the intermediary's debtors statement and the age bands, section 3, in `docs/specs/addenda/batch-drafts-2027-01.md`.
  - **Slice 6, pro forma invoices (BIL-010):** a pro forma for a transaction awaiting payment, released after a manager's approval (a new approval type) and signed with a key in the key service. Depends on E10's signing (build order step 10). **Needs Ade:** which transactions offer one (a quote, an endorsement, a renewal), and whether the signature is the document's (E10) or Billing's own.
  - **Slice 7, cash and carry (BIL-011):** a product marked cash and carry starts cover only when its first premium is received; an exception needs approval. **Needs Ade:** where the mark lives (the product version), which lines it applies to, and the exception's approval type and who decides it.
  - **Slice 8, commission extensions (DST-005, DST-006):** a tax on commission by intermediary registration, foreign-currency commission converted at the policy's underwriting rate, payable batches by intermediary type, intermediary and currency, commission payable on unpaid premium as an option; profit share by channel and premium band with a loss-ratio threshold and frequency, paid like commission. In Distribution. **Needs Ade:** the surtax rates and how a registration maps to them; the rate source (Finance publishes no rates contract, as OQ-232 item 1.5 also asks); the profit share's loss ratio basis and period.
  - **Slice 9, Finance (FIN-008 to FIN-012):** periods soft-closing on a configured date (SHOULD); the chart of accounts mapped to a group chart with a cross-referenced trial balance; variance reports between the subledger and reports (SHOULD); payment requisitions' notes, default department and configurable verification and authorisation stages (SHOULD); cancellation refunds of taxes and levies pro rata by each one's rule. **Needs Ade:** the group chart's source and whether one account maps to one group account; what the variance compares; the requisitions' stages (do they use slice 1 of OQ-232's levels); each tax's and levy's refund rule.
  - **Slice 10, proof of payment in the portals (DOC-009):** customers and providers upload proof of payment and other documents, each category with an allowlist of file types. In Documents and the portals. **Needs Ade:** the categories and each one's file types, and whether an uploaded proof of payment raises a task for a receipt (slice 4's path).
  - **Slice 11, fiscalisation (INT-009, A-8):** where the jurisdiction requires it, an invoice is "pending fiscalisation" and its documents wait until the tax authority validates it; the fiscal reference prints on it; a failure parks and retries. The state, the parking and a stub connector can be built now; the real connector waits for a tenant's tax authority (INT-008). **Needs Ade:** whether credit notes and receipts are fiscalised too, and how a jurisdiction is marked as requiring it (tenant static data).
    - **Decided by Ade on 2 January 2027** (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, row "Slice 11"; and Ade's decision to build all of A-001, the shared part of INT-009 included): invoices and credit notes are fiscalised, receipts only where the jurisdiction requires it, through a tenant static data table per jurisdiction naming the document types and their connector. **Built on branch `billing-fiscalisation`** (V0188), the shared part only, with the `STUB` connector; readings in OQ-252. Whether a tax authority accepts X5's numbering break (OQ-241 item 6) is still to be checked.
- **Open, for Ade:**
  - Confirm or change items 1.1 to 1.15; in particular the ID-based number (item 1.3), the cover dates (item 1.5), the provider as collecting bank (item 1.7), no reversal of a receipt alone (item 1.9), no reversal notice (item 1.10) and PAY-006 on payouts too (item 1.12).
  - The decisions each later slice is marked as needing.

### OQ-234 General provider portal and repair bidding: the slice plan, and a proposed design note for step 8 (A-001 design note (h) step 8; E05: CLM-014, CLM-015; 30 December 2026)
- **What happens:** step 8 is the only step of note (h) with no design note of its own, and nothing decided so far covers General service providers on a portal. So nothing is built: this item is the plan, in dependency order, and a proposed design note in the style of note (d), for Ade to approve, change or refuse. Once approved, the note moves to `docs/specs/addenda/a001-design-notes.md` and slice 1 is built. CLM-008 (providers' specialisations and service levels, OQ-232 slice 12) waits for the provider records this step makes.
- **What existed before:**
  - **The provider portal is Health's.** External-user access (`docs/specs/addenda/external-user-access.md`, signed off 24 October 2026) links an external user to exactly one subject (`iam.user_subject_link`, V0045): `PARTY` (member portal), `INTERMEDIARY` (broker portal) or `PROVIDER`, keyed on `provider_id`, Health's provider register (`health.mst_provider_register`), and checked active there through `IProviderDirectory`. The `provider-portal` Keycloak client, audience `PROVIDER` with MFA always, the `PROVIDER` role template ("Provider (portal)", the `PROVIDER_PORTAL` functions) and the relationship scope (§2: "Health preauthorisations and medical claims whose `provider_id` is the provider's, and remittance advices") are all Health's. `ForPortal(provider)` routes are Health, Documents (read only) and Workflow cases.
  - **General's service providers are parties, not providers.** A loss assessment (`general.loss_assessment`) names `assessor_party_id`; a repair estimate (`general.repair_estimate`) names `repairer_party_id` and its assessment. Panels are tenant static data keyed on the party's ID: `general.mst_repairer_and_assessor_panels` (`panel_type` REPAIRER or ASSESSOR, `location` a subdivision, `approved_lines`, `labour_rate`, status ACTIVE or SUSPENDED) and `general.mst_adjuster_and_surveyor_panels` (assessors too, by region and line). `GeneralAppointAssessor` and `GeneralRecordEstimate` check the panel (`ASSESSOR_NOT_ON_PANEL`).
  - **Everything is staff-entered.** Staff appoint the assessor, start the assessment, record each panel repairer's estimate (amount only, while IN_PROGRESS; status always SUBMITTED, as nothing accepts or rejects an estimate), submit the report with the assessed amount and a report document ID, and accept it or ask for further work. There are no General portal routes for providers.
  - **Investigators** have no General record: the Claims Framework's fraud case names an investigator, who is a staff user (`InvestigatorId`), not a party, and no panel holds investigators.
  - **The payment instruction** is the Claims Framework's (`claims.claim_payment_instruction`: claim number, payee party, amount and currency, DRAFT then submitted for `CLAIM_PAYMENT` approval, then released to Payments), drafted by staff (`CLAIMS_DRAFT_INSTRUCTION`). General's own settlement (`GeneralRequestSettlement`, `CLAIM_SETTLEMENT`) pays the settlement payee.
  - **No portal uploads a document anywhere.** Portals read documents in categories whose allowed roles include a portal role (`PortalDocumentsList`, `PortalDocumentsReadContent`); staff store documents through Documents.
  - **Neither a claim nor its risk object records where the vehicle is** (CLM-015's "vehicle's location"); the risk object's `attributes` follow the product's attribute schema, which may or may not hold one.
- **Proposed design note (step 8): General provider portal, identity and access (CLM-014).** Every row needs Ade, because external-user access decided the provider portal for Health providers only:

  | Item | Proposed |
  |---|---|
  | Audience and external kind | Audience `PROVIDER`, the same portal CLM-014 names ("the provider portal"). A new link kind `SERVICE_PROVIDER`, keyed on `party_id`, returned by `/identity/me` as `externalSubject.kind` with `partyId`, as the other kinds are. Alternative: `PROVIDER` keyed on either `provider_id` or `party_id`, which mixes two registers in one kind. Either way V0173 widens `ck_user_subject_link_kind` and `ck_user_subject_link_key`. |
  | Keycloak client | `provider-portal`, as Health providers, with MFA required (external-user access §6). No new client. |
  | Role template | `SERVICE_PROVIDER`, "Service provider (portal)", actor type `PROVIDER`, with new `PROVIDER_PORTAL_GENERAL_*` functions (feature `PROVIDER_PORTAL`, sub-domain `PROVIDER_PORTAL`) and the portal's documents and cases functions. Health's `PROVIDER` template is unchanged, so a Health provider sees no General job and a repairer no Health screen. |
  | Who signs in | A user linked, under maker-checker (`EXTERNAL_SUBJECT_LINK`, as today), to a party that is on an ACTIVE repairer or assessor panel (either panel table) on the business date. A party suspended or off every panel signs in but sees no new job (its jobs already given stay readable until closed). A firm with several staff has one user per person, each linked to the firm's party. |
  | What they see | Only their own jobs: as assessor, the loss assessments whose `assessor_party_id` is theirs; as repairer, the repair jobs (and, from slice 2, the bid invitations) whose repairer is theirs; with each job's claim number, loss date, cause, the insured item's description and the documents the tenant's categories allow. In portal views (external-user access §4): no reserve, settlement, fraud indicator, other party's identity number or bank details, or staff names. |
  | What they submit | On their own jobs only: a quotation (an estimate) and an invoice, each with its amount, currency (the claim's policy's, BR-033) and documents; an assessor also the assessment report. The party is set from the link, never from the body (external-user access §3). |
  | Menus | From the function catalogue (ADR-026), as every portal. |

  - Every read is limited, on the back end, to the link's party, in General's repository loads and list queries (relationship scope, external-user access §2). Out of scope is 404 by ID and absent from lists; an action on another's job is 403 `OUT_OF_SCOPE`. A request from a linked service provider on any other client is refused `CHANNEL_NOT_ENABLED`, as for the other portals.
  - The front end's provider portal app shows General jobs to a `SERVICE_PROVIDER` user and Health screens to a `PROVIDER` user, both from the menu.
- **Slices, in dependency order** ("needs Ade" marks what must be decided before building):
  - **Slice 1, providers' own jobs, quotations and invoices (CLM-014):** the link kind, role template and functions above; portal reads of an assessor's assessments and a repairer's jobs; portal submission of a quotation, an invoice and an assessor's report, each with documents (`Idempotency-Key` on each create, ETag and If-Match on the job); staff accept or reject each; an accepted invoice updates the payment instruction, subject to approval; audit of each submission and decision. **Needs Ade:**
    1. The design note above, row by row.
    2. **Investigators:** where they are recorded and what their "job" is. Proposed: an `INVESTIGATOR` panel type, and a General investigation appointment on the claim beside the assessment (a new record). The alternative is investigators out of slice 1 until the fraud case can name a party.
    3. **The repair job:** today an estimate is a line on an assessment, recorded by staff. Proposed: a repairer's job is an estimate it was asked for or appointed to, and a quotation it submits is that estimate (ACCEPTED or REJECTED by staff, with a reason; never changed once decided, a new quotation supersedes it). Whether a repairer may quote without staff first naming it on the assessment (before bidding, slice 2) is open.
    4. **"Update the payment instruction, subject to approval":** proposed that an accepted invoice drafts a Claims Framework payment instruction to the provider's party for the invoice's amount (General asks through an event, as a command changes one aggregate), and that instruction's existing `CLAIM_PAYMENT` approval is the approval CLM-014 means; the provider's verified bank account is Party's (ADR-013). Alternatives: the invoice itself needs an approval before the instruction (two approvals), or the invoice changes an existing instruction's amount. Also: whether accepting a quotation is a `REPAIR_AUTHORISATION` approval (CLM-007's category, OQ-232 item 1.11), and whether an invoice above its accepted quotation is refused, referred or allowed.
    5. **Documents from a portal:** a new portal upload through Documents. Which categories a service provider may upload to (proposed: the tenant names portal roles allowed to upload on the category, as it does for reading), which file types (Documents has no file type allowlist today, only a scan status on each document; proposed: PDF, JPEG and PNG, checked by content as well as by the declared type), and the largest size.
    6. **Tax on invoices:** whether a provider's invoice carries VAT separately (and whether the payment pays the gross), or the amount is taken as the total payable.
  - **Slice 2, repair bidding (CLM-015):** after the assessment is accepted (or already when it is reported: open), General opens a bid on the repair job; the tenant's panel repairers for the line are notified through Communications (to parties, so no staff email is needed) with the vehicle's location; each bids (an amount, through the portal) until the closing time; a bid after it is refused; at closing the lowest compliant bid is selected automatically; choosing another needs an approval with a reason (Workflow, different person, SRS-002); the chosen repairer is appointed and the claim's reserve revised to the bid (the Claims Framework's reserve movement, from an event). Depends on slice 1 (repairers on the portal). **Needs Ade:**
    1. **Which repairers are invited:** every ACTIVE repairer on the panel for the claim's line, or those whose panel `location` matches the vehicle's (subdivision), or a radius. CLM-008's specialisations, when built, may narrow it.
    2. **The vehicle's location:** where it is recorded (a new field on the claim at notification or at assessment, or an attribute of the risk object), and whether it is a subdivision code or an address.
    3. **The closing time:** configurable how (proposed: tenant static data, hours after the bid opens on business calendars, per line), and what happens with no bid by closing (proposed: the job returns to staff, who extend or appoint directly).
    4. **"Compliant":** the requirement doesn't say. Proposed: submitted before closing by an invited repairer ACTIVE on the panel at closing, in the claim's currency, above 0, and at most the assessed amount (or the assessment's estimate). Ade to confirm or give the rule. A tie: the earliest bid.
    5. **What is revised:** the reserve to the selected bid's amount, or to the bid less the excess the assessment applied (GEN-008).
    6. **Whether a bid can be changed or withdrawn** before closing, and whether bidders see anything of others' bids (proposed: never).
  - **Slice 3, providers' specialisations and service levels (CLM-008, SHOULD; OQ-232 slice 12):** specialisations (vehicle type, use, location) on the panel record for automatic allocation, and service levels monitored against them. Depends on slices 1 and 2. **Needs Ade:** the specialisation lists and the service level measures.
- **Open, for Ade:** the proposed design note (every row), and slice 1's items 1 to 6 before anything is built; slice 2's items 1 to 6 before slice 2. Salvage bidders (OQ-232 slice 6) might bid through this portal too: if so, a buyer link kind joins slice 2's decisions.

### OQ-235 Documents: PDF templates, signing and the clause library: the slice plan, and a proposed design note for step 10 (A-001 design note (h) step 10; E10: DOC-005 to DOC-008, WFL-007; 30 December 2026)
- **What happens:** step 10 has no design note, and nothing decided so far says how a template is laid out, how a document is signed or where clauses live. So nothing is built: this item is the plan, in dependency order, and a proposed design note in the style of note (d), for Ade to approve, change or refuse. Once approved, the note moves to `docs/specs/addenda/a001-design-notes.md` and slice 1 is built. The pro forma (BIL-010, OQ-233 slice 6) waits for slice 4's signing. Portal uploads with a file type allowlist per category (DOC-009) are E06, planned as OQ-233 slice 10, and share their file type question with OQ-234 slice 1 item 5; they are not repeated here.
- **Requirements (A-001 §9 and §10):**
  - DOC-005: documents rendered as PDF from layouted templates, and selected document types digitally signed, keys held in the key service.
  - DOC-006: configurable templates for at least the key facts statement, certificates, schedules, discharge and payment vouchers, salvage release letters, estimate revision slips, recovery and demand letters, and statements.
  - DOC-007: a clause library, clauses selected per policy and printed on its documents.
  - DOC-008: notification triggers for cancellation, appointment of adjusters and assessors, further claim stages, outstanding documents, approval requests and outcomes, receipts, and internal notices to handlers.
  - WFL-007 (epic E10): requesters see their requests and outcomes for a configurable number of days; approvers and requesters are emailed as well as told in the inbox. Planned as OQ-232 slices 2 and 3.
  - DOC-002 (SRS) stands: a generated document keeps its template and product versions. Other A-001 requirements name templates too: GEN-011 (loss notice to co-insurers), GEN-020 (demand letter), REI-019 (placement and loss notices), REI-022 (recovery and demand letters), BIL-010 (pro forma).
- **What existed before:**
  - **Generation:** Documents' `DocumentGenerator` takes the template version in force (`document.cfg_document_templates`: template code, language, document type, `body_ref`, merge fields), stores the result in the tenant's own storage prefix, records the template code and version and the product version (DOC-002), and raises `DocumentGenerated`. It runs on Life and General policy issue, General endorsement and renewal invitation, and Health's payment runs (remittance advices), and for staff through `POST /documents/generate`. A product's templates are `product.cfg_product_template_assignments`; the language follows the recipient's chain (localisation §5). Missing configuration parks (ADR-022).
  - **No layout and no PDF:** the renderer is a stand-in (`PlainTextDocumentRenderer`, OQ-056). It lists each merge field and its value as plain text (`text/plain`). `body_ref` is never read; the catalogue's sample is a Word file (`doc://templates/mot-sch/v7.docx`). Merge values are flat: there are no repeating rows, such as a schedule's insured items or a statement's lines.
  - **PDF today:** only report exports, in Compliance, with PDFsharp 6.2.4, pinned and frozen (ADR-029): a simple table page with Liberation Sans embedded (SIL OFL 1.1). MigraDoc is not used, and ADR-029 says it must be checked and recorded before it is. The PDFsharp package also ships a `PdfSharp.Cryptography` assembly (ADR-029, as built); whether it can sign with a key kept in the key service is not checked.
  - **The key service** (`IKeyManagementService`: Huawei Cloud DEW KMS in production, OpenBao, a local key in development and CI; ADR-018) only creates and decrypts data keys for envelope encryption. Nothing signs anything, and no signing key or certificate is held.
  - **Clauses:** General has a static data table that no code uses: `general.cfg_special_conditions_and_clause_library` (CFG, tenant scope, Tier 1): clause code, title, `wording_ref` (a template version) and products. A referral's decision records `special_conditions` as free text on `general.underwriting_referral`; they are not checked against the library and never reach the policy. Life and Health have no clauses.
  - **DOC-006's documents:** the sample tenant has templates for the policy schedule, certificate, renewal notice and remittance advice only. There is none for a key facts statement, discharge or payment voucher, salvage release letter, estimate revision slip, recovery or demand letter, or statement. Several of their records aren't built yet: salvage (OQ-232 slice 6), a repairer's quotation and revised estimate (OQ-234 slice 1), the subrogation demand (OQ-232 slice 7), reinsurers' recovery letters (REI-022, E01), statements (OQ-233 slice 5; GEN-013).
  - **DOC-008's triggers today** (Communications notification types, each with a tenant's template): receipts (`RECEIPT_NOTICE`, OQ-233 slice 1); General and Life claim status (registered, approved, declined, settled, closed; `CLAIM_STATUS`); cancellation for non-payment (`NON_PAYMENT_CANCELLATION`). There is no notice for a General policy cancelled for another reason (`general.GeneralPolicyCancelled`), for an assessor's appointment (`general.AssessorAppointed`, which names the claim and the assessor's party), or for outstanding documents. Adjusters have panels (`general.mst_adjuster_and_surveyor_panels`) but no appointment record. Communications sends only to parties (`NotificationRequested` names a party), so approval requests and outcomes and internal notices to handlers, which go to staff users, can't be sent. The same gap blocks WFL-007's email (OQ-232 slice 2).
- **Proposed design note (step 10): templates, signing and clauses (DOC-005 to DOC-007).** **Approved by Ade on 30 December 2026, every row as proposed; now design note (i) in `docs/specs/addenda/a001-design-notes.md`.** Slice 1's item 1 is settled by it; its items 2 and 3, and the later slices' items, stay open.

  | Item | Proposed |
  |---|---|
  | Template format | A layout of our own, held as the template's body: page size and margins, header and footer, the tenant's logo, text blocks with merge fields, tables with repeating rows, a clauses block and a signature block. Drawn with PDFsharp 6.2.4, so no new package (MigraDoc 6.2.x for text flow only if checked and recorded in ADR-029 first). Alternatives: Word templates converted to PDF (needs a converter, such as LibreOffice, as a separate service), or HTML printed by a headless browser; either is a new component, checked under the package rules first. A Word template is easier for a tenant to edit; our own layout needs an editor in the console. |
  | Where bodies live | In Documents, as a document in a new internal category, referenced by `body_ref`. A change is a new template version, approved under maker-checker as Tier 1 static data (SDM-003). |
  | Merge data | Each owning module sends its data in the event Documents consumes, as today, now with lists for repeating rows. A missing field still parks. Medical and identity data appear only on document types whose category is classified for them (DOC-004). |
  | Output | Every generated document is a PDF; the plain-text stand-in goes. Documents already generated stay as they are (as note (a) decided for the name). Reports' font moves to a shared place. |
  | Signing | A document type is marked "signed" in tenant static data. Documents signs the PDF (an invisible PDF signature) with an asymmetric key held in the key service, one per tenant, which never leaves it. The certificate is the tenant's, issued for that key by a certificate authority the tenant chooses, and loaded by the platform operator. While no key or certificate is in force, a signed document type parks instead of issuing unsigned. Whether DEW KMS and OpenBao both sign with a key kept inside them is checked first. |
  | Clause library | In Documents, so Life and Health can use it, with General's table retired; or kept in General if DOC-007 is for General only. A clause has a code, title, wording per language (versioned), the products it applies to, and whether it is mandatory for a product. |
  | Clauses on a policy | Chosen on the quote by the underwriter, or by a referral's decision (which then names library codes, not free text); carried to the policy version; changed only by endorsement, effective-dated. Mandatory clauses are added by themselves. Printed in the clauses block of the policy's documents, in the wording version in force on the policy version's date. |
  | Who configures | The tenant's document administrators, through Documents' static data, as today. |
- **Slices, in dependency order** ("needs Ade" marks what must be decided before building; "needs no decision" only where the requirement and approved notes settle it):
  - **Slice 1, PDF from layouted templates (DOC-005, first half; DOC-002):** the template format, the renderer, repeating rows, the font and logo; the existing templates (schedule, certificate, renewal notice, remittance advice) rendered as PDF; a preview with sample data for administrators. **Needs Ade:**
    1. The design note's rows on the format, where bodies live, merge data and output.
    2. Where the tenant's logo and letterhead are held (Tenancy, or a Documents setting).
    3. Whether the sample tenant's current templates are rewritten by the seed in the new format.
  - **Slice 2, DOC-006's documents whose records exist:** a document type, a default template and a trigger for the key facts statement, the discharge voucher and the payment voucher. The others join the slice that builds their record: salvage release letter (OQ-232 slice 6), estimate revision slip (OQ-234 slice 1), recovery and demand letters (OQ-232 slice 7; REI-022), statements (OQ-233 slice 5; GEN-013; reinsurance statements in E01). Depends on slice 1. **Needs Ade,** for each of the three:
    1. When it is produced (the key facts statement at quote or at issue; the discharge voucher when a settlement is offered or approved; the payment voucher when a claim payment is released) and for which lines.
    2. What it shows (its merge fields).
    3. Whether a discharge voucher must come back signed by the claimant (uploaded through a portal, DOC-009) before the payment is released.
    4. Whether each is signed (slice 4).
    - **Drafted, awaiting Ade's batch approval (2 January 2027):** the merge fields of the key facts statement, discharge voucher and payment voucher, with each field's source and sensitivity, section 2, in `docs/specs/addenda/batch-drafts-2027-01.md`.
  - **Slice 3, the clause library (DOC-007):** the library, clauses on quotes and policies, and printing. Depends on slice 1. **Needs Ade:**
    1. The design note's two clause rows; in particular General only or every line.
    2. Whether a referral's special conditions become library codes. That is a behaviour change: free text would be refused.
    3. Whether adding or removing a clause by endorsement can change the premium, or never does.
    4. Which documents print clauses (proposed: the schedule and the certificate).
    - **Decided by Ade, 2 January 2027** (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, Documents rows "235 slice 3"): every line, in Documents, with General's table retired; library codes only, with a manuscript clause whose wording the referral's decider writes; a clause carries no premium of its own, and rating may read which clauses a policy has; printed on the schedule, the certificate and the policy wording. **Built on branch `documents-clauses` (not merged):** the library (`document.cfg_clause_library`, V0180), General wired end to end; readings in OQ-244.
  - **Slice 4, signing (DOC-005, second half):** signing keys and certificates per tenant, the "signed" mark, signing on generation, and a check that the signature verifies. Depends on slice 1; BIL-010's pro forma depends on it. **Needs Ade:**
    1. The design note's signing row.
    2. Which document types are signed by default (proposed: none, the tenant chooses; the pro forma always, as BIL-010 says).
    3. The certificate: the tenant's own, from its chosen authority, or one platform certificate for every tenant.
    4. A visible signature block, or invisible only.
    5. Before building: whether PDFsharp 6.2.4 can sign with a key outside the process. If not, the choice is another MIT library, checked and recorded first, or our own signature writer.
    - **Decided by Ade, 2 January 2027** (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, Documents, row "235 slice 4"): no document type signed by default, the pro forma always (BIL-010); the certificate is the tenant's own; a visible signature block on by default for signed types, able to be turned off; PDFsharp checked first. **Checked (ADR-029, signing):** PDFsharp 6.2.4's `IDigitalSigner` signs with a key outside the process, through a signer of our own, so no new library; OpenBao Transit and DEW KMS both sign a digest with a key that never leaves them. **Built on branch `documents-signing` (not merged):** the signing setting per document type (`document.cfg_document_signing`) and the tenant's signing credential (`tenant.signing_credential`), V0186; readings in OQ-250.
  - **Slice 5, DOC-008's notices to parties:**
    1. **A General policy cancelled** for any reason but non-payment (which has its notice) notifies the policyholder through a new notification type, with the policy number, effective date and refund. **Needs no decision** for General: DOC-008 names cancellation, the policyholder is the recipient, and the tenant configures the template as for every notice. **Needs Ade:** whether "cancellation" also covers a Life policy's lapse (`life.LifePolicyLapsed`) and a Health membership's termination.
    2. **An assessor's or adjuster's appointment.** **Needs Ade:** who is told (the policyholder or claimant, the assessor's party, or both), and where an adjuster's appointment is recorded, as nothing records one today.
    3. **Further claim stages.** **Needs Ade:** which stages beyond the five already notified (for example assessment reported, reopened, payment made), and for which lines.
    4. **Outstanding documents** are built by OQ-232 slice 10 (CLM-010), with its own decisions. **Receipts** are done (OQ-233 slice 1).
  - **Slice 6, DOC-008's notices to staff and WFL-007:** approval requests and outcomes, internal notices to handlers, and WFL-007's email and window, built with OQ-232 slices 2 and 3, as they share the staff recipient. **Needs Ade:** OQ-232 slice 2's decisions (a user recipient that Identity resolves, who the approvers are, the types and templates, opt-out) and slice 3's (the number of days); and what an internal notice to a handler is: which events (proposed: a claim assigned or reassigned to them, a task of theirs past its due date, a document received on their claim), and whether in the inbox only or by email too.
- **Open, for Ade:** the proposed design note (every row); slices 1 to 4's items before each is built; slice 5's items 1 to 3; slice 6's items. Only slice 5's General cancellation notice can be built without a decision.

### OQ-236 Configurable dashboards and cross-module reports: the slice plan for step 11 (A-001 design notes (f) and (h) step 11; E08: RPT-001, RPT-002, RPT-004 to RPT-006; 30 December 2026)
- **What happens:** note (f) (approved by Ade, 28 December 2026) decided the shape, and it is not asked again: cross-module reports come after the single-module ones, in Analytics, from a read model fed by events (RPT-002); schedules run daily to yearly and are sent to named roles through Communications (RPT-004); dashboards are per role and built from the same report definitions (RPT-005); a scheduled extract per tenant feeds the tenant's warehouse, and group consolidation happens outside the platform (RPT-006, A-9); each report's columns are drafted from its data and approved by Ade in batches. So no new design note is proposed. Nothing is built for step 11: this item is the plan, in dependency order, with what note (f) leaves open.
- **Requirements (A-001 §11):** RPT-001 (the §16 reports), RPT-002 (reports combining modules read a reporting read model fed by events, never another module's schema), RPT-004 (schedulable daily, weekly, monthly, quarterly and yearly, with distribution to named roles), RPT-005 (dashboards configurable per role, with charts and KPIs, including claims, recoveries, receipts and operational risk), RPT-006 (a scheduled extract to an external warehouse or BI tool; consolidation across tenants happens there). RPT-003 (PDF and XLSX) is built (ADR-029).
- **What existed before:**
  - **The reports framework** (Ade, 28 November 2026): each module declares an `IReport` (code of at most 20 characters, parameters of kind date, month, choice or text with defaults relative to the business date, typed columns, money with its currency column, PERSONAL columns masked (OQ-206), totals per currency) and applies the caller's branch and product scope itself (F103). Compliance runs them: `GET /reports` lists what the caller may run, from the tenant's catalogue (`reporting.cfg_report_catalogue_and_access_rules`: report code, name, roles, export allowed); `POST /reports/{code}/runs` runs one at once, with a row cap, and stores the result (`reporting.report_run.result`); `GET /reports/runs` and `GET /reports/runs/{id}` read it (a run is its requester's: anyone else gets 404); `GET /reports/runs/{id}/export` gives CSV, PDF or XLSX, audited. 41 reports, batch 1's ten included (OQ-230's items 1 to 11 are still open).
  - **No schedule:** a report runs only when a user asks. No run has a recipient. Communications sends only to parties, with no attachment.
  - **Analytics** keeps a read model fed by events (`analytics.event_log`, rebuildable, OQ-065) with facts for written premium, claims incurred and renewals; it declares `WRITTEN_PREMIUM`, `CLAIMS_INCURRED` and `LOSS_RATIO`, serves `GET /analytics/summary`, and totals metrics from `analytics.cfg_metric_definitions` (metric code, formula, source, owner). `analytics.ref_reporting_dimension_hierarchies` is unused. Sales keeps its own read models (RPT-002).
  - **Dashboards** are fixed figures, one summary per module (dashboard figures addendum, 24 October 2026: `GET /analytics/summary`, `/payments/summary`, `/compliance/returns/summary`, `/integration/deliveries/summary`); the front end lays out the panels. Nothing is configurable per role, and there is no chart data shape besides report rows. External users get no figures.
  - **Operational risk:** nothing records it (no risk register, incident or loss event).
  - **No extract** exists.
  - **Jobs:** each module runs its daily jobs as a hosted service; running them once across several instances is NFR-016 (E13, not ordered yet).
  - **The §16 reports still to build** (`docs/specs/reports-batch-1.md`): nine cross-module ones, and twelve that waited for a step. Of the twelve, sales targets against actual (Sales slice 3) and the receipt register and receipt allocation (receipting slice 1) now have their data in one module. Unallocated receipts wait for overpayments (OQ-233 slice 2), daily sales by bank for the collecting bank (OQ-233 item 1.7), the salvage register and job distribution for E04 and E05, and five reinsurance reports for E01's layers, MDP and placements.
- **Slices, in dependency order** ("needs Ade" marks what must be decided before building; "needs no decision" only where the requirement and approved notes settle it):
  - **Slice 1, report batch 2: single-module reports now ready (RPT-001):** sales targets against actual (Sales), the receipt register with narration and receipt allocation (Billing). Step 4's process, listed here because the data now exists. **Needs Ade:** only the columns, drafted and approved as a batch (note (f)); and whether this batch belongs to step 11 or is taken now as a step 4 batch.
    - **Drafted, awaiting Ade's batch approval (2 January 2027):** report batch 2's columns, section 1, in `docs/specs/addenda/batch-drafts-2027-01.md`.
  - **Slice 2, the cross-module read model and report batch 3 (RPT-002):** Analytics gains facts fed by events for the nine cross-module reports (outstanding claims by company, branch, class, intermediary and insured; claims paid by underwriting year and date of loss; claims paid with reinsurance recoveries; premium ceded by class, section, branch and region; reinsurance claims per treaty; outstanding claims with reinsurance splits; debtors per intermediary; debtors split direct and facultative; gross premium written by class, business unit or channel, and location), each declared by Analytics and rebuildable from the event log. Source modules may need to add fields to their events (for example the intermediary on a policy event, the class and region on a cession). The debtors reports depend on OQ-233 slices 2, 3 and 5. **Needs Ade:**
    1. Each report's columns, as a batch (note (f)).
    2. What "company" is (the tenant's legal entity, or an organisation node), since consolidation across tenants is outside (A-9).
    3. "Underwriting year": the policy's inception year, or the treaty's year for reinsurance reports.
    4. "Region" and "location": the organisation node, or the risk's address.
    5. "Section": a package product's section (GEN-023, E11, not built), or left out until then.
    6. Scope: whether a read model row carries branch and product, so the caller's scope applies (F103) as in single-module reports (proposed: yes).
    - **Drafted, awaiting Ade's batch approval (2 January 2027):** report batch 3's columns, section 5, in `docs/specs/addenda/batch-drafts-2027-01.md`.
  - **Slice 3, schedules (RPT-004):** a schedule names a report, its parameters (relative defaults such as previous-month), a frequency (daily, weekly, monthly, quarterly, yearly), a format and the recipient roles; a daily job runs those due on the tenant's business date. Depends on a staff recipient in Communications (OQ-232 slice 2; OQ-235 slice 6). **Needs Ade:**
    1. Whose access and scope a scheduled run uses. Proposed: one run per recipient, under that person's own roles and scope (F103), so nobody receives rows they may not see. The alternative, one run as the schedule's owner sent to everyone in the roles, can show rows outside a recipient's scope.
    2. What is sent. Proposed: an email that the report is ready, with a link to the run in the console, no file attached (reports carry personal data, and Communications has no attachments). Alternative: the export attached.
    3. Who may create a schedule (a new function), and whether it needs a second person.
    4. When each frequency runs (weekly on which day; monthly, quarterly and yearly on the first business day after the period, for the period just ended).
    5. How long scheduled runs are kept, and whether an empty run is sent.
  - **Slice 4, dashboards per role (RPT-005):** a dashboard is tenant static data: the role, and panels, each naming a report, fixed parameters, a chart kind and the columns it uses; KPI tiles show a report's total. A read for the caller (for example `GET /dashboards/mine`) returns each panel's data, computed under the caller's scope; the front end draws the charts. Single-module panels can start once decided; cross-module panels need slice 2. **Needs Ade:**
    1. The chart kinds offered (proposed: KPI tile, bar, line, table).
    2. Whether KPIs come only from report totals (note (f)'s "same report definitions"), or also from `analytics.cfg_metric_definitions` formulas.
    3. Freshness: computed when the dashboard opens (each panel runs its report), or cached, and for how long.
    4. One dashboard per role or several; what a user with several roles sees; whether users may arrange their own.
    5. The default KPIs for claims, recoveries and receipts.
    6. **Operational risk:** the platform records none. Either a risk and incident register is specified (a new capability, not in A-001), or the dashboard shows the operational indicators the platform has (parked and dead-lettered deliveries, payments with an unknown outcome, fraud cases, items past their service level). Ade to choose, or wait for a tenant's specification.
    - **Drafted, awaiting Ade's batch approval (2 January 2027):** the default KPIs per role template and the operational risk indicators, section 4, in `docs/specs/addenda/batch-drafts-2027-01.md`.
  - **Slice 5, the data extract (RPT-006, A-9):** a scheduled extract per tenant, only that tenant's data. **Needs Ade:**
    1. What it holds: Analytics' facts, the rows of chosen reports, or a dataset per module.
    2. The format (CSV, or a columnar format whose library is checked first).
    3. Delivery: to the tenant's own storage location, by secure file transfer, or through a connector built when a tenant names its warehouse (INT-008).
    4. Frequency (proposed default: daily) and whether full or only what changed.
    5. Personal data: masked, pseudonymised, or included under the tenant's agreement.
    6. Who configures it; each run is audited.
- **Open, for Ade:** each slice's items before it is built; OQ-230's items 1 to 11; and whether slice 1 is a step 4 batch. No slice of step 11 can be built without a decision.

### OQ-237 DOC-008: a General policy's cancellation notice, what the requirement leaves open (A-001; OQ-235 slice 5 item 1; 30 December 2026)
- **What happens:** DOC-008 names cancellation among the notification triggers. Non-payment already had its notice (`NON_PAYMENT_CANCELLATION`, F006). Now a General policy cancelled by a person (`POST /general/policies/{id}/cancel`) tells its policyholder through a new Communications notification type, `CANCELLATION_NOTICE`, requested by General in the cancellation's transaction. The grace job's cancellation for non-payment raises only its own notice. Built without a decision, as OQ-235 slice 5 item 1 says; the items below are defaults, for Ade to confirm or change.
- **Defaults taken:**
  1. **The type's code** is `CANCELLATION_NOTICE`, named like `GRACE_NOTICE`, `NON_RENEWAL_NOTICE` and `RECEIPT_NOTICE`. It names no line of business, so a Life lapse or a Health termination could use it later, if Ade decides they are "cancellation" (OQ-235 slice 5 item 1).
  2. **Merge fields:** `policy_number`, `product_code`, `effective_date`, `refund_amount` and `currency`. The date is `effective_date`, as the cancellation's own field and `BROKER_CHANGE_NOTICE` call it, not `cancelled_from` as `NON_PAYMENT_CANCELLATION` does. Alternative: `cancelled_from`, so one template text fits both.
  3. **The refund is always merged,** as `0.00` when the reason refunds nothing (refund basis `NONE`, or a fee of at least the refund), so a template that names it reads "0.00". Alternative: omit the field when nothing is refunded; the template would then show an empty value.
  4. **The reason isn't merged.** `general.cfg_cancellation_reasons_and_refund_rules` has a code, an initiator and the refund rule, but no customer wording, and a code isn't wording for a customer. Alternative: a customer wording column on the reason (a migration), merged as `reason`, as the non-renewal notice does.
  5. **Non-payment is told apart by how the policy was cancelled, not by its reason code.** Only the grace job's cancellation (F006) sends `NON_PAYMENT_CANCELLATION`, and only it is left out. A person who cancels with the non-payment reason code sends `CANCELLATION_NOTICE`, since no other notice would tell the policyholder. Alternative: leave out every cancellation whose reason is the grace rule's reason.
  6. **Every cancellation by a person is told,** an issued policy's cancellation from inception (BR-037) included. A reinstatement tells nobody: DOC-008 doesn't name it.
  7. **The recipient is the policyholder only,** as every General policy notice is. A different payer and the broker of record aren't told.
  8. **A tenant that hasn't configured the type** parks each request (`NOTIFICATION_TYPE_NOT_CONFIGURED`), as for every notice, until it configures the type and its template. The sample tenant's seed configures it by email with a sample English template.
- **Out of scope, for Ade (OQ-235 slice 5 item 1):** whether "cancellation" also covers a Life policy's lapse (`life.LifePolicyLapsed`) and a Health membership's termination.
- **Open, for Ade:** items 1 to 8.


### OQ-238 DOC-005 slice 1: PDF documents from layouted templates, what the design note and the requirement leave open (A-001 design note (i); OQ-235 slice 1; DOC-005, DOC-002, DOC-004; 30 December 2026)
- **What happens:** built on branch `documents-pdf-templates`, as design note (i) says. Every document Documents generates is now a PDF drawn with PDFsharp 6.2.4 (ADR-029) from its template's layout: a format of the platform's own (`layout/1`: page size and margins, a header with the tenant's logo and letterhead and a line of text, a footer with a line of text and page numbers, and blocks: `HEADING`, `TEXT`, `FIELDS`, `TABLE` with a row per item of a list, `CLAUSES` and `SIGNATURE`, the last two placeholders for slices 3 and 4). A layout is saved through `POST /documents/template-bodies` as a document in the new internal category `TEMPLATE_CONTENT` (V0173), and a template version names it in `body_ref` (`document:{id}`); that version is approved by a second person, as any Tier 1 change (SDM-003), and its submission checks the layout and DOC-004. `POST /documents/template-previews` draws a layout with sample data. General's issue and endorsement events now carry the policy's coverages, and Life's issue event its benefits, as lists. The plain-text stand-in is gone; documents already generated stay as they are. Reports' font (Liberation Sans) and PDFsharp moved to a shared building block, `Insys.BuildingBlocks.Pdf`, which Compliance and Documents both use.
- **Decided by Ade, 30 December 2026 (OQ-235 slice 1 items 2 and 3):**
  1. **The tenant's logo and letterhead are a Documents setting,** not Tenancy's: `document.cfg_letterhead_settings` (CFG, scope T, Tier 1): the logo (`logo_ref`, a PNG or JPEG stored in `TEMPLATE_CONTENT`, drawn only once its malware scan clears it) and up to six letterhead lines.
  2. **The seed rewrites the sample tenant's templates in the new format:** the policy schedule, certificate, renewal notice and remittance advice get a layout each; a tenant seeded before gets a new version of each, approved by its second administrator.
- **Defaults chosen, open for Ade:**
  3. **A template whose body names no layout** (made before layouts, such as `doc://templates/mot-sch/v7.docx`) is drawn in the platform's default layout: its document type as the heading, each merge field with its value, and a list as a table. The alternative is that it parks until a layout is approved, which would stop every tenant's existing templates until each is redrawn. `TODO(spec)` in `TemplateLayouts.Default`.
  4. **Optional blocks:** a block marked `optional` is drawn only when the data has every field it uses, and its fields need not be among the template's merge fields; every other field the layout uses must be (refused on submission otherwise, `DOCUMENT_LAYOUT_INVALID`). This lets one schedule serve Life and General, whose events send different fields. A missing field of a block that isn't optional still parks (ADR-022).
  5. **"Medical and identity data" (DOC-004) are the merge fields the merge field dictionary classifies `HIGHLY_SENSITIVE`;** they appear only on a document type whose category is classified `HIGHLY_SENSITIVE`, refused on submission and at generation (`DOCUMENT_FIELD_NOT_CLASSIFIED`). A list's item field is matched as `list.field`. `TODO(spec)` in `TemplateContent.CheckClassification`.
  6. **Values are printed as the owning module sends them:** amounts as their decimal (`250000.00`), dates as `yyyy-MM-dd`, true and false as Yes and No. Formatting by the document's language (as D-36 does in the console) is not specified. "Page n of m" is in English whatever the template's language. `TODO(spec)` in `TemplateMerge.Value`.
     - **Changed by Ade, 2 January 2027** (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, row "238 item 6"): amounts, dates and page numbers follow the document's language, as the console does (D-36); NFR-022 needs it for Portuguese. **Built on branch `documents-clauses` (not merged):** `DocumentFormat`, with French beside English and a file per further language; readings in OQ-244 item 9.
  7. **The lists sent:** General's policy issue and endorsement send `coverages` (`coverage_code`, `sum_insured`, `premium`, of the risks attached on the day) and `sum_insured`; Life's issue sends `benefits` (`benefit_code`, `sum_assured`, `premium`, `start_date`, `end_date`; no loadings or exclusions). Health's remittance advice sends no list: a run holds each remittance's claim count, not its claims, so a remittance's claim lines need Health to keep them first. An event raised before lists were sent has none, so a template needing one parks for it.
  8. **A saved layout is never changed:** a change is a new body and a new template version. Saved bodies are documents filed under `DOCUMENT_TEMPLATE_BODY` (their own ID), retained with no retention date, and need no malware scan (they are drawn up by the platform from a checked model; V0173 allows `NOT_REQUIRED` for them). A logo is uploaded through `POST /documents/documents` in `TEMPLATE_CONTENT`, so it is scanned.
  9. **Who saves and previews layouts:** two new actions on the Documents static data screen (`SD_DOCUMENT_AND_CONTENT_MANAGEMENT_VIEW`): `DOCUMENTS_SAVE_TEMPLATE_BODY` (`static_data.create`) and `DOCUMENTS_PREVIEW_TEMPLATE` (`static_data.read`, which also reads a saved body). Neither is privileged; using a body still needs a template version approved by a second person. The tenant administrator's template holds them (`CONFIG_DOCUMENTS`).
- **Open, for Ade:** items 3 to 9.

### OQ-245 The Sales role templates: how the Sales functions are split between the officer and the manager (OQ-230 item 10; A-001 design note (b); SAL-001 to SAL-012; 2 January 2027)
- **What happens:** Ade's decisions record of 2 January 2027 (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`, row "230 item 10") adds `SALES_OFFICER` and `SALES_MANAGER` role templates holding the Sales functions and reports. Built on branch `sales-role-templates`. SAL-001 to SAL-012 and note (b) name "sales officers and teams" (SAL-003, SAL-005, SAL-007) but no manager and no split, so the split below is a reading. `RoleTemplates.SalesManagerOnly` holds the manager-only functions.
- **Readings taken:**
  1. **The split.** The officer holds the SALES sub-domain less the manager-only functions: prospects (create), opportunities (create, move stage, mark lost, link a quote or proposal), tenders (record, reschedule, record the outcome), and the targets, segments and campaigns screens, read only. The manager holds all of SALES: also reassigning prospects and opportunities (SAL-003), setting and amending targets (SAL-007), defining and changing segments (SAL-009), and creating, launching and cancelling campaigns (SAL-010, SAL-012). Alternative: the officer records and reschedules tenders but the manager records their outcome, or the officer defines segments.
  2. **An officer can still name an owner when creating** a prospect or opportunity (the create takes one, OQ-224 item 4); only reassigning afterwards is the manager's. Alternative: refuse an owner other than the caller without the assign function (a code change).
  3. **Party:** both templates hold what recording a prospect needs of Party (SAL-001): the parties screen, searching, registering and updating a person or organisation, giving it the PROSPECT role, addresses and contact points, and its consents (granting and withdrawing marketing consent, SAL-010, SAL-012). Not the rest of the PARTIES sub-domain: no bank accounts, imports, exports, due diligence or deaths. Raising a quote or proposal stays with the underwriters' templates; Sales only links it.
  4. **Reports:** the manager holds the reports framework's functions (`REPORTS`, `REPORTS_RUN`, `REPORTS_EXPORT`), and the sample tenant's catalogue gives it `SALES_PIPELINE` and `SALES_CONVERSION` beside the operations roles, which keep them (this ends OQ-230 item 10's interim). The officer holds none: both reports cover every owner's opportunities and have no "my own" filter; an officer sees their own on the opportunities screen (`ownerUserId`). Alternative: the officer runs the pipeline report too.
  5. **Approvals and maker-checker:** Sales raises no Workflow approval of its own. The manager keeps Sales configuration (`CONFIG_SALES`: stages, lost reasons, sources, channels, teams) and approves it (`STATIC_DATA_T1`, `STATIC_DATA_T2`), never a change of their own (SRS-002, SDM-003); the sample tenant gives `SALES_MANAGER` that authority, as each module role approves its own areas' static data (BR-141). The officer maintains no configuration, so nothing an officer requests is decided by a manager today. No Sales function is privileged, so assigning either role needs no `PRIVILEGED_ROLE` approval.
  6. **French names (AI draft, for the translator's review):** `SALES_OFFICER` "Chargé de clientèle commerciale", `SALES_MANAGER` "Responsable commercial". No role template name has a French name anywhere (`GET /identity/role-templates` is English), so they are carried as the sample tenant's role labels (`docs/i18n/fr/sample-data.json`, `identity/static/roles-and-permission-sets`); English keeps showing the template's name.
  7. **The sample tenant:** the seed makes a role and a persona per template, so it now has `SALES_OFFICER` and `SALES_MANAGER` roles and the users `oftza-sales-officer` and `oftza-sales-manager`. The demo roles (`DEMO_MAKER`, `DEMO_CHECKER`) hold every template's staff functions, so they now hold the Sales functions and Sales configuration too; no segregation-of-duties rule touches them.
  8. **The platform static data steward** now covers `CONFIG_SALES` with every other module's configuration baseline; it was left out when Sales was added.
- **Open, for Ade:** confirm or change items 1 to 8; in particular the split (item 1), whether the officer runs the pipeline report (item 4), and whether launching a campaign, which sends marketing messages, needs a second person (none does today).

### OQ-239 X1: Finance's exchange rates for other modules, what the decision leaves open (Ade's decision X1, 2 January 2027; OQ-232 item 1.5; WFL-006, A-001 design note (g); 2 January 2027)
- **What happens:** Finance publishes `Insys.Finance.Contracts.IExchangeRates` (`Spot` and `Convert`), read from the existing Tier 1 static data table `finance.ref_exchange_rates_and_rate_types` (scope GT, reference lifecycle, maker-checker) on Finance's own connection and role, under the tenant's row-level security. Workflow's approval levels (OQ-232 item 1.5) use it. No migration: the table existed (V0002), and posting already read it. Where X1 is silent, the code follows the readings below; each is the back end's own, recorded as the decisions record allows.
  1. **"In force on the business date":** among the rows whose version is in force on that day (status `ACTIVE` or `DEPRECATED`, effective period covering the day), the `SPOT` row with the latest `rate_date` on or before the day. A rate dated after the business date is never used, nor a version not yet effective or still a draft. This is the rule posting already uses (`PostingConfiguration.Rate`), so a journal's base amount and an approval's level use the same rate.
  2. **Platform and tenant rows:** a tenant sees the platform's rows (tenant NULL) and its own, never another tenant's. The latest rate date wins; on the same rate date the tenant's own row comes before the platform's. So a newer platform rate is used over an older tenant rate, as in posting.
  3. **Direct rates only:** only a rate configured from the amount's currency to the target currency counts. No inverse (1 / rate) and no cross rate through a third currency is derived, so nothing is used that no one approved. The same currency is rate 1 with no row.
  4. **Rounding:** `Convert` is amount × rate in decimal, not rounded; the rate is as stored (`numeric(18,8)`). A caller that stores the converted amount rounds it to the currency's minor units; Workflow compares it unrounded with the bands.
  5. **No rate:** `Spot` and `Convert` answer null, never throw or guess. Workflow then keeps the fail-closed rule: the most levels any band of the type and category requires, as with no base currency.
  6. **When the rate is taken:** when the approval is requested, with its levels (OQ-232 item 1.3); a later rate doesn't change an approval already waiting.
  7. **Not changed:** a checker's authority limit still counts only in the approval's own currency (OQ-112); X1 names approval levels and commission, not authority limits. Changing that would be a new question.
- **Seed:** unchanged; the sample tenant has only its base currency.
- **Open, for Ade:** confirm or change readings 1 to 7, in particular direct rates only (3) and authority limits unchanged (7).

### OQ-240 X2: a staff-user recipient for notifications, what the decision leaves open (Ade's decisions of 2 January 2027, X2; WFL-007; OQ-232 slice 2, OQ-235 slice 6, OQ-236 slice 3; 2 January 2027)
- **What happens:** X2 says "Communications gains a staff-user recipient whose address Identity resolves from the user account." Built on branch `communications-staff-recipient` (migration V0176), as the shared piece for approval emails (OQ-232 slice 2), staff notices (OQ-235 slice 6) and report schedules (OQ-236 slice 3); none of those slices is built here. Where X2 is silent, the code follows the readings below.
- **Readings:**
  1. **The shape:** `communication.NotificationRequested` gains an optional `recipientUserId`; a producer builds a staff notice with `NotificationRequested.ToUser(...)`, whose `recipientPartyId` is `Guid.Empty`. Naming both a party and a user is refused (the delivery fails, as any malformed event does). Existing events keep their meaning. `NotificationSent` and `NotificationFailed` gain the same optional `recipientUserId`, with `recipientPartyId` `Guid.Empty` for a staff notice. A notification row holds exactly one of `recipient_party_id` and `recipient_user_id` (V0176's check).
  2. **Identity's query:** `Insys.Identity.Contracts.IUserEmailAddresses.Resolve(tenantId, userId)` reads `iam.user_account` on Identity's own connection under the tenant's row-level security, so another tenant's user is unknown. Only an **active person's** account with an address resolves; an unknown, pending, invited, locked or disabled user, a service account, or one without an address resolves to "no address". A locked user is treated as disabled for email, since they can't sign in to act on it. Alternative: send to locked users too. The answer holds the account's preferred language, for the template.
  3. **Email only,** in the account's preferred language, then the tenant's default, then English, with the tenant's template for the type, as for parties. A type that lists no `EMAIL` channel, or has no enabled email provider or email template, parks the request at queueing as for parties (`CHANNEL_PROVIDER_NOT_CONFIGURED`, `NOTIFICATION_TEMPLATE_NOT_IN_FORCE`). A staff notice is never marketing; one whose type is marketing is refused.
  4. **No address waits, it doesn't park the delivery.** The address isn't needed to queue: the sending job asks Identity for it each time it sends. While Identity resolves none, the notification **waits**, still queued, with `waitingFor` **`USER_EMAIL_NOT_AVAILABLE`** (a new shared code in `PrerequisiteCodes`) and `waitingItem` `TYPE:EMAIL`, and no attempt used up, exactly as a notice waits for withdrawn configuration (ADR-022's rule, V0141). It is tried again every 15 minutes and when configuration is published, and is sent once the account resolves. It is not a parked delivery because ADR-022 holds a record's later deliveries to the consumer behind a parked one: a staff notice about a claim, parked on a disabled handler, would hold the claimant's own notices about that claim. Alternative: park the delivery in the ledger (visible in the parked deliveries view and escalated), accepting that hold. A waiting staff notice never ends by itself; whether one should end (undeliverable) after a time, and whether re-enabling a user should retry at once, is left for the slices that send them.
  5. **The address** is read from Identity when queueing (for the language only) and when sending, and never kept, logged or put in an event: the attempt keeps it masked, as for parties, and `UserEmailAddress.ToString()` leaves it out.
  6. **A staff notice isn't the claim's correspondence:** Claims Framework's log of a claim's notices (`LogClaimNotice`) skips notices to staff users, since it records what was sent to the claim's parties.
  7. **Staff reads:** `NotificationView` and `NotificationSummary` gain `recipientUserId`, and `recipientPartyId` becomes nullable. A staff notice is within a reader's scope by its source record's product and node (F103), as any notice; no portal shows one. No filter by user is added.
  8. **The users' opt-out isn't built here.** "Users may turn the emails off; the inbox always shows" (OQ-232 slice 2, OQ-235 slice 6) needs a per-user, per-type email preference with its own self-service endpoint, function and console screen, and a decision on which types a user may turn off (a report schedule's email is one the user asked for). It is left for OQ-232 slice 2, the first slice that sends staff emails.
     - **Built for the approval emails (OQ-232 slice 2) on branch `claims-approval-emails`,** as Ade's decisions record of 2 January 2027 (row Slice 2) says: a per-user, per-type email choice (`communication.staff_email_preference`, V0184) with its own endpoints (`CommunicationsGetMyEmailPreferences`, `CommunicationsSetMyEmailPreference`) and functions in My work; a user may turn off only the three approval notices for now. Readings in OQ-246 items 2.5 and 2.6.
- **Open, for Ade:** items 2, 4 and 8 (confirm, or choose the alternative).

### OQ-241 X5: unbroken numbering of invoices, credit notes and receipts, what the decision leaves open (Ade's decisions record of 2 January 2027, row X5; OQ-233 item 1.3, OQ-058; 2 January 2027)
- **What happens:** built on branch `billing-unbroken-numbering`, as X5 says. A new invoice, credit note or receipt takes the next number from `billing.document_number_counter` (V0177: tenant, document type, year, last number; RLS forced), written with `INSERT … ON CONFLICT DO UPDATE … RETURNING` in the transaction that issues the document. The row stays locked until that transaction ends, so a concurrent issue of the same type and year waits and takes the next number, and a rollback takes its number back with it. A trigger lets the counter only go up by one and never be removed, even by the owner. The domain asks for the number (`IDocumentNumbers`) only once nothing can refuse the document, so a refused invoice, credit note, credit note decision (rejected, lapsed or redelivered) or receipt takes none. A number asked for outside a transaction is refused, as it would be kept whether or not the document was. No new error code and no API shape change.
- **Readings (defaults, open for Ade):**
  1. **"Year"** is the calendar year of the document's issue date, which is the tenant's business date it is issued on: an invoice's and a credit note's `issue_date`, a receipt's and a reversal's `receipt_date`. Not a financial year: no module holds one that differs from the calendar. `TODO(spec)` in `DocumentNumbers`.
  2. **Format:** the prefix, the year and the counter, `INV-2027-000123`. The prefix is the one in `billing.cfg_document_numbering_schemes` in force on the issue date (a trailing hyphen is dropped), else `INV`, `CRN` or `RCT`. The counter is zero-padded to the scheme's `sequence_length`, or 6 digits without a scheme, and at most as many as fit the 20 characters of `invoice_number` and `receipt_number` (8 with a six-character prefix); a counter past its padding simply has more digits.
  3. **`reset_rule` and `example_output` are not read:** X5 fixes the reset as yearly, whatever the scheme says. The billing scheme has no check digit column, and none is added.
  4. **A reversal receipt is a receipt:** it takes the next number of the receipts' sequence. Each other document type (invoice, credit note) has its own. `DEBIT_NOTE` is in the scheme's check but Billing issues none, so it has no counter.
  5. **A premium brought from before migration** (B-013) is an invoice issued by the platform on the business date it is loaded, so it takes the next invoice number; its number in the source system stays in `source_reference`.
  6. **Documents already issued keep their numbers** (the prefix and an ID-based suffix); nothing is renumbered, as posted records are never changed (FIN-002). Each sequence starts at 1 from the first document issued after V0177, even in a year that already has ID-numbered documents. Whether a tax authority accepts that break in the year of the change should be checked before fiscalisation (OQ-233 slice 11).
  7. **Claims, payments, journals, billing accounts and the other references stay ID-based,** as the record says.
  8. **Throughput:** issues of one type in one tenant and year are serialised by the counter's row lock until each transaction commits. Each Billing command and consumer issues one document type per transaction, so two transactions never wait on each other's counters in opposite order.
- **Front end:** the number's format changes for new documents only (`docs/api/contract-changes.md`). The console should treat a number as text: never parse it, and sort by date, not number.
- **Open, for Ade:** items 1 to 8.

### OQ-246 Approval emails, the requester's window and a reopen's reason, what the decisions leave open (Ade's decisions record of 2 January 2027, rows 4.5, Slice 2 and Slice 3, and X2; OQ-232 item 4.5 and slices 2 and 3; OQ-240 item 8; WFL-007, CLM-011; 2 January 2027)
- **What happens:** built on branch `claims-approval-emails`, in three commits: the reopen's reason (OQ-232 item 4.5), approval emails (slice 2) and the requester's window (slice 3). Where the record is silent, the code follows the readings below, each marked `TODO(spec)` where it is a guess.
- **1. A reopen's reason (OQ-232 item 4.5; items 1.1 to 1.3):**
  1. **Where it goes:** a required body `{ reason }` on `GeneralClaimReopen`, at most 500 characters (kept trimmed); a blank one, a longer one or a body without it is 422 `VALIDATION_FAILED` (no new error code), and no body at all is the framework's 400, as for every endpoint with a required body. The approval's `reason`, which the checker sees on the approval, is "Reopen claim {number}: {reason}". The request's audit entry (`GENERAL` `RequestReopenClaim`) keeps the reason beside the claim's status.
  2. **The claim does not keep it:** the reason lives on the approval and in the audit trail, as the decision record says; the claim view is unchanged (no migration for it). A rejected reopen shows its checker's reason in `reopen.latestRejection`, as before.
  3. **A reopen by an upheld dispute or appeal** gives no reason of its own: the case is the reason (confirmed as built, row 4.6).
- **2. Approval emails (OQ-232 slice 2, WFL-007; migration V0184; items 2.1 to 2.8):**
  1. **Workflow's events:** Workflow now publishes `workflow.ApprovalOpened` (an approval is opened, waiting for its first level) and `workflow.ApprovalLevelDecided` (a level below the last was approved; it waits for the next), besides `ApprovalGranted` and `ApprovalRejected`. Workflow consumes its own four events and asks Communications for the emails through its outbox (`NotificationRequested`, source type `WORKFLOW_APPROVAL`, the approval's ID, product and node for F103 reads): `APPROVAL_REQUESTED` to the approvers when it is opened and after each lower level; `APPROVAL_LEVEL_DECIDED` to the requester after each lower level; `APPROVAL_DECIDED` to the requester when it is granted or rejected. **An approval that expires or is withdrawn sends no email** (`TODO(spec)`): "decided" is read as a checker's decision, and the requester's follow-up task tells them as before. An approval the platform raised (BR-109) has no requester to tell. A level-decided email is not sent for a single-level approval, nor for the last level (its decision is the approval's).
  2. **Who the approvers are:** every active staff person (a person account with no portal link) holding the approvals screen's approve function `WORKFLOW_APPROVE` in a role in force, then checked one by one exactly as the inbox's decidable list checks them (BR-004, `ApprovalDecision.ApproveRefusal`), under their own role assignments in a read-only scope of their own: scope (F103), the permission the requester named, the owning module's function, its exclusions, not the maker nor an earlier level's checker, authority covering the type and amount, and not expired. Identity gains `IUserRoleQuery.ActiveStaffHolders` and resolves a user by ID for such a check (`IPrincipalResolver.ResolveUserForCheck`). So the requester, who may well hold the authority, is never emailed as an approver of their own request. **A static data change decided only on its table's routes** by someone without `WORKFLOW_APPROVE` isn't emailed to them (`TODO(spec)`): the approvers are the inbox's.
  3. **When nobody can decide it,** no approval email is sent; the approval waits in the inbox as before. No readiness check is added for it.
  4. **Queue addresses:** a new tier 1 static data table, `communications/static/staff-queue-addresses` (`communication.cfg_staff_queue_addresses`: `roleCode`, `emailAddress`, optional `language`), approved by a second person since it redirects approvals' emails. **A queue address is not a user,** so a notice can now be to a role's queue (`NotificationRequested.ToQueue`, `recipient_queue_role` on the notification, exactly one of party, user and queue role): Communications reads the address from the table in force when it sends, never keeps it, and while none is in force the notice waits with `waitingFor` `STAFF_QUEUE_ADDRESS_NOT_IN_FORCE` (item `TYPE:ROLE`), as a user's notice waits for an address. It is sent in the queue's language, else the tenant's default, then English. **Which users it replaces** (`TODO(spec)`): an approver holding any role with a queue address in force gets no email of their own; each such role among the approvers' gets one email. A role is not narrowed to those granting authority for the type, so a tenant sets queue addresses on approving roles. Nobody turns a queue's emails off.
  5. **Turning the emails off:** a staff user's choice per type (`communication.staff_email_preference`: user, type, `email_on`; RLS forced), read and set by the user alone (`GET /communications/my-email-preferences`, `PUT /communications/my-email-preferences/{typeCode}` with `{ emailOn }` and optional If-Match), under two new functions in the process area My work (`COMMUNICATIONS_MY_EMAIL_PREFERENCES`, `COMMUNICATIONS_SET_MY_EMAIL_PREFERENCE`, permissions `own_email_preference.read` and `.update`), so every staff role template holds them. A portal user is refused. Each change is audited. Turned off, nothing of that type is queued for the user (no notification row; those already queued still go); the inbox always shows the approval.
  6. **Which types a user may turn off:** the three approval notices only (`StaffEmailChoices.UserMayTurnOff`); any other is 422 `PREFERENCE_NOT_ALLOWED` (the existing code; no new error code). Whether staff notices (OQ-235 slice 6) and report schedules (OQ-236 slice 3) join the list is for those slices.
  7. **Merge fields** (business references only, never the request's free-text reason): `approval_type`, `record_type` (the business reference type), `level`, `required_levels` and `decision` (`APPROVED` or `REJECTED`, empty while waiting). The emails name no record number: a module's record reference isn't on the approval (`TODO(spec)`).
  8. **Templates:** the three types and their default English and French email templates are in the sample seed (`OftzaSeed.ApprovalNoticeTemplates`; the French an AI draft, like the other French), by email only and not shown in portals. **An approval email the tenant hasn't configured to send is not queued, and nothing parks** (`TODO(spec)`): with no type in force, no enabled email provider or no template in a language of the chain when it is requested, unlike other notices, whose request parks (`NOTIFICATION_TYPE_NOT_CONFIGURED`, `CHANNEL_PROVIDER_NOT_CONFIGURED`, `NOTIFICATION_TEMPLATE_NOT_IN_FORCE`). The approval emails are optional beside the inbox, and parking one delivery per approval in every tenant without them, or while a tenant sets them up (its own static data changes are approvals), would flood the parked deliveries view. One already queued still waits for withdrawn configuration, as any notice does.
- **3. The requester's window (OQ-232 slice 3, WFL-007; migration V0184; items 3.1 to 3.4):**
  1. **Where it lives:** a new tier 2 static data table, `workflow/static/requester-window` (`workflow.cfg_requester_window`: `settingCode`, `windowDays` from 1 to 3650), the tenant's own row in force (the latest if several); **30 days** without one. Tier 2, not 1: it changes only what a requester's default list shows, never a decision.
  2. **What leaves the default list:** an approval decided (approved, rejected, expired or withdrawn) more than the window's days before now, counted from its `decidedAt` in elapsed days, not business days (`TODO(spec)`). One still waiting (`Requested`) or granted but not applied (`NotApplied`, the requester still has to follow it) never leaves it.
  3. **"Stay findable":** `WorkflowListMyApprovals` with a `status` shows every approval of that status whatever its age (as before); a new optional `includeOlder=true` shows all of them, as the list did before; and `WorkflowGetMyApproval` reads any of them by ID. Nothing is deleted or hidden from the approvals screen (`WorkflowListApprovals`), whose readers are checkers.
  4. **Unchanged:** the requester's tasks (APPROVAL_OUTCOME, APPROVAL_FOLLOW_UP), the approvals screen and the emails.
- **Open, for Ade:** the `TODO(spec)` readings: no email when an approval expires or is withdrawn (2.1); approvers are the inbox's, so a static data change decided only on its table's routes isn't emailed to those who decide it there (2.2); a queue address replaces every approver holding the role, whatever their authority comes from (2.4); an approval email the tenant hasn't configured to send is dropped, parking nothing (2.8); the emails name no record number (2.7); the window counts elapsed days (3.2).

### OQ-242 Co-insurance slice 2: billing, commission and followers' payables, what GEN-010 and the decisions record leave open (decision A-1; OQ-228 slice 2; Ade's decisions record of 2 January 2027; 2 January 2027)
- **What happens:** built as Ade decided (the lead bills 100%, pays the intermediary's commission on 100%, and owes each follower its share less its share of commission and any lead fee; configurable per arrangement). The arrangement gains `leadFeePct` (default 0) and `commissionOnOwnShare` (default false), on the quote, the endorsement and each version (V0178). Billing bills a policy the tenant follows at its own share; Distribution accrues commission on what is billed, and when the tenant follows only if `commissionOnOwnShare`; when the tenant leads, Billing records each follower's payable as insert-only entries (`billing.co_insurer_payable`), published as `billing.CoInsurerPayableRecorded` and listed by `BillingListCoInsurerPayables`. Existing arrangements have no lead fee and no own-share commission, so they behave as before (GEN-014). Where the record is silent, the code follows the readings below, each marked `TODO(spec)`.
- **Built, as proposed:**
  1. **Where each term applies:** a lead fee only when the tenant leads (a following tenant bills its own share only, so no money passes through the lead it could deduct from), and `commissionOnOwnShare` only when it follows (leading, commission is always on 100%). Either out of place is refused with `GENERAL_COINSURANCE_INVALID`. The lead fee is per cent to four decimals, from 0 to below 100, as shares are.
  2. **The lead fee's basis:** a per cent of each follower's share of premium (net of tax), not of 100%, so a follower's fee is its share of premium × the fee.
  3. **Rounding:** each figure of each follower's entry (share of premium, lead fee on that share, share of commission) is rounded to the cent, half away from zero, on its own, as General's `ShareOf` (OQ-228 item 3); the lead fee is worked out on the rounded share. The tenant, as lead, keeps whatever remains of each 100% figure, so nothing is lost between the shares. The largest remainder method (as reinsurance participants) isn't used: the tenant's own share isn't an entry, so there is no set of entries that must total the 100% figure.
  4. **Which arrangement:** an invoice's entries, and whether commission is paid on it, follow the version in effect on the invoice's due date. For an issue or an endorsement, the schedule is billed from the version the event carries (the period start's, or the effective date's), so a `CO_INSURANCE` endorsement that changes the tenant's share or role re-bills from its date as a premium change does. A credit note and a clawback take the shares of the entries they correct.
  5. **What the payable is made of:** entries are recorded as the documents are made: the invoice (PREMIUM: the share of its net premium, less the lead fee), each credit note on it (PREMIUM_CREDIT: the same shares of its net amount, the lead fee taken back with it), each commission accrual on it (COMMISSION: the share of the commission, deducted) and each clawback (COMMISSION_CLAWBACK: given back). Tax isn't shared: the lead bills and remits it. Commission accrued before Billing has seen the invoice makes the invoice's entries first, so the order the events arrive in doesn't matter.
  6. **Following, the other 100% figures:** a cover extension's extra premium is billed at the share in effect on its last day, and a cancellation's refund, which General works out at 100% with the reason's fee, is credited at the share in effect on the cancellation date, fee included.
  7. **Finance:** the entries are not posted yet. Posting them needs the accounts a tenant would use (premium due to co-insurers, commission and lead fee recoverable from them), as transaction types and posting rules; the event carries every figure for it.
  8. **Settlement:** nothing is paid to a follower in this slice. The co-insurer statement (GEN-013, slice 5) is where a period's entries are totalled, approved and paid through Payments; the entries are recorded so it can show premium, commission, lead fee and balance.
  9. **Scope and access:** the entries carry the invoice's product and organisation node, and `BillingListCoInsurerPayables` lists only those in the caller's scope, on the invoices screen with `invoice.read`, as receipts are.
- **Open, for Ade:** items 1 to 9; in particular the lead fee's basis (item 2), the arrangement's date (item 4), how the entries post to Finance (item 7) and when a follower is paid (item 8).

### OQ-243 Reinsurance slice 2: excess of loss layers, occurrences and the net loss, what the decisions record leaves open (OQ-231 slice 2; REI-005, REI-006, REI-009, REI-010; 2 January 2027)
- **What happens:** Ade's decisions record of 2 January 2027 decides slice 2's three questions (Reinsurance section; every formula's terms on the treaty, no platform defaults, A-3). Built on branch `rei-layers` (V0179): treaty layers (`reinsurance.cfg_treaty_layers`, tier 1, maker-checker, under a treaty version), the treaty's three net loss flags, the General claim's existing `cat_event_code` as the event code (set at notification or later through `GeneralSetClaimEvent`, audited), Reinsurance's record of each claim's loss (`reinsurance.xl_claim`, from events only), each occurrence's recovery per layer (`reinsurance.layer_recovery`), and each excess of loss recovery's layer parts (`reinsurance.recovery_layer`, insert-only). Where the record is silent, the code follows the readings below, each marked `TODO(spec)` where it is a guess.
- **Readings:**
  1. **The event:** the tenant's static data of events is the existing catastrophe event register (`general.mst_catastrophe_event_register`: code, peril, dates, area), which gains an optional `name`. An event code names an event in force whose dates include the claim's loss date, at notification and later (so `GeneralNotifyLoss` now refuses a code outside the loss date, where before it checked only that the code existed). The event's peril isn't compared with the claim's, since one event may cause losses under several perils.
  2. **Changing it:** `GeneralSetClaimEvent` sets, changes or clears the code in any status, with a reason, audited (`SetClaimEvent`: from, to, reason); it needs `general_claim.update` and `If-Match`, and no second person. General publishes `GeneralClaimEventChanged`; Reinsurance recalculates the occurrence the claim left and the one it joined.
  3. **The net loss of a claim:** the tenant's own share (the co-insurance arrangement in effect on the loss date, from `IGeneralCoInsurance`; 100% when none) of indemnity paid, plus what was paid under reserve types of the `EXPENSE` category when loss adjustment expenses are included, less the salvage and subrogation recovered when deducted; rounded to the cent, half away from zero; less what facultative arrangements recover on the claim (already on the tenant's share) when deducted; never below zero. The occurrence's ultimate net loss is the sum of its claims'. Proportional (quota share and surplus) recoveries on the claim aren't deducted: the flags name facultative only.
  4. **Which treaty:** each excess of loss treaty whose cession rule names the claim's product, in the version in force on the claim's loss date, when the loss date is in the treaty's period (losses occurring). A layer belongs to a treaty version: a new treaty version needs its own layers. An occurrence's claims are those under that same treaty version.
  5. **Aggregates:** each layer's aggregate deductible and annual aggregate limit apply over the treaty version's occurrences in the order of their first loss date, then their key; every change recalculates every occurrence of the layer in that order. An empty aggregate limit is none; an aggregate deductible of 0 is none (both stated by the tenant, not defaulted).
  6. **Currency:** a claim in a currency other than the layers' (one currency per treaty's layers) parks until exchange rates apply (X1).
  7. **Recoveries:** when a recalculation raises what an occurrence recovers from its layers beyond what was identified, the increase is identified as one recovery on the claim whose change caused it, with each layer's part, split across the treaty's participants (REI-004) and billed as before. An increase in another occurrence, freed by a recalculation of the aggregate, is shown on its layer recovery and identified when that occurrence next changes. A decrease changes no recovery: the layer recovery shows `overRecovered`, to be returned through the technical accounts of slice 4 (REI-023). A claim may now have several excess of loss recoveries under one treaty (the one-per-claim-and-treaty rule stays for proportional ones).
  8. **Salvage and subrogation:** every recovery General records on a claim (`RecoveryRecorded`: salvage and third-party recovery, GEN-007) counts, at 100%, whatever its type.
  9. **Terms missing:** a treaty without all three flags, without layers in force, or with two layers of one number or layers in two currencies, parks as configuration (`TREATY_NOT_APPLICABLE`, item `RI_TREATY_NOT_SUPPORTED`), as slice 1's participants check does; no new error code.
  10. **Existing data:** nothing is backfilled. A claim settled before V0179 has no `xl_claim` and isn't in any occurrence; a later payment on it counts from then on. Excess of loss recoveries identified before V0179 stay as they were (no occurrence, no layers).
  11. **Life claims:** each is its own occurrence, on its payment date, with no event code, expenses or salvage.
  12. **Remaining capacity (REI-009):** per layer, the aggregate limit less what is recoverable, until reinstatements restore it in slice 3.
- **Open, for Ade:** items 1 to 12; in particular the net loss formula's order of the share and the deductions (item 3), the loss-date order of the aggregates (item 5), and where an increase freed by the aggregate is identified (item 7).

### OQ-244 DOC-007 and OQ-238 item 6: the clause library, and documents formatted by their language, what the decisions leave open (OQ-235 slice 3; A-001 design note (i); NFR-022; 2 January 2027)
- **What happens:** built on branch `documents-clauses`, as Ade decided on 2 January 2027 (`docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md`). The clause library is a Documents setting, `document.cfg_clause_library` (CFG, scope T, Tier 1, maker-checker through the static data lifecycle; V0180), read by any module through `IClauseLibrary`; General's unused `general.cfg_special_conditions_and_clause_library` is dropped (nothing read it). A General quote's clauses are library codes: the underwriter's (`clauses` on `POST /general/quotes`), the product's mandatory clauses (added by themselves), and those an approved referral's decision names (`specialConditions`, now library codes only, with `manuscriptWordings` for a manuscript clause). They are carried to the policy (`clauses` on the day, `clauseVersions`), changed only by endorsement (`clauses: {add, remove}` on `POST /general/policies/{id}/endorsements`), effective-dated, and printed by a layout's `CLAUSES` block in the library version in force on the policy version's date. Every generated document prints amounts, dates, Yes and No and "Page n of m" in its language (OQ-238 item 6).
- **Readings, defaults for Ade to confirm or change:**
  1. **The library's shape:** one row per clause and version, with `title` (for lists), `wordings` (a JSON object by language, each a title and a text; a manuscript clause has a title only), `products` (at least one), `mandatory_products` (only among its products) and `manuscript`. A manuscript clause is never mandatory. The library's wording versions are its static data versions, effective-dated. `TODO(spec)`: whether a clause may apply to every product without naming them.
  2. **A clause without wording in the document's language** (or with no version in force on the version's date) isn't printed in another language: a consumer's document parks (`CLAUSE_WORDING_NOT_IN_FORCE`, item `code` or `code:language`) until a library version has it, and the API's own generation answers `DOCUMENT_CODE_NOT_IN_FORCE`. The alternative is printing the English wording. `TODO(spec)` in `ClauseData.Resolve`.
  3. **The underwriter chooses library codes only, never a manuscript clause:** a manuscript clause is named by a referral's decision (or added by an endorsement, with its wording). Each quote version states its own clauses, as it states its risks and co-insurance (OQ-228 item 1): a new version doesn't carry an earlier version's referral clauses. Codes are checked in force on the business date, for the quote's product.
  4. **A referral's decision:** `specialConditions` holds library codes (free text refused, `GENERAL_CODE_NOT_IN_FORCE`: a behaviour change for the console); `manuscriptWordings` gives each manuscript clause's wording (at most 8,000 characters), refused for any other clause and required for a manuscript one (`VALIDATION_FAILED`). A declined referral names no clauses. The wording is audited with the decision (`DecideReferral`, `manuscript_wording:{code}`). Referrals decided before V0180 keep their free text as recorded, not carried to any policy.
  5. **Mandatory clauses** are added when the quote is made, as the library has them that day; an endorsement never removes one. A renewal without re-rating keeps the clauses on the expiring policy's last day as they are (mandatory clauses added to the library since aren't added); a re-rated renewal's quote keeps them and adds the mandatory clauses in force. A clause no longer in the library is carried as it is. `TODO(spec)` in `GeneralPolicy.RenewPolicy` and `RenewalReviewSteps`.
  6. **Changing clauses by endorsement** needs no new endorsement type: any endorsement rated through Rating (not `INTERMEDIARY`, `PREMIUM_ADJUST`, `BILLING_FREQ` or `CO_INSURANCE`) may add and remove clauses, with or without risk changes, and is rated and approved as usual, so its rating can change the premium (Ade). An endorsement removes only clauses the policy has on its effective date. Each change is a new version of the whole set from that date; of two versions from one date, the later applies.
  7. **Rating reads the clauses** where General builds the inputs (a quote priced as it is made, a renewal's re-rating): the input `clause` holds each of the product's library clauses as true or false (Rating flattens it to `clause.{code}`), so a rating factor can read one. It is left out when the product has no clauses, so ratings without clauses are unchanged. A calculation staff request themselves carries the values they send. A clause carries no premium of its own.
  8. **Printing:** the issue event's clauses are those on the period's first day, printed in the library version in force then; an endorsement's those from its effective date. Every layout with a `CLAUSES` block prints them (each title, then its wording), its `emptyText` when there are none, and nothing for a document that names none (Life and Health today). The policy wording is document type `POLICY_WORDING`, generated at issue only when the product assigns a template for it (the schedule and certificate stay required); an endorsement type may list it among its documents.
  9. **Formats (OQ-238 item 6):** a number prints grouped, with the decimals the owning module sent (`250000.00` is `250,000.00` in English, `250 000,00` in French, a narrow no-break space); a string that is a business date (`yyyy-MM-dd`) prints as `25 Oct 2026` or `25 oct. 2026`; Yes and No as `Oui` and `Non`; `Page n of m` as `Page n sur m`. A date and time, or a number sent as a string, prints as sent. The currency is where the template writes it: templates are per language, so a French template writes `{annual_premium} {currency}`; no currency sign is added. The formats are files, not runtime culture data (the platform runs with invariant globalization): English is in code, French in `i18n/fr/document-formats.json` (an AI draft), and a language with no file prints as English. Portuguese (NFR-022) has no platform resource yet, so none is added; adding it is a file, with no code. The template preview takes an optional `language`.
  10. **Life and Health** may use the library (it names products, not lines) but aren't wired: they need clauses on their quotes or applications and policies, carried in their issue events as General's are, and their documents then print them with no change in Documents.
  11. **Sample data:** the sample tenant's seed has no clauses yet.
- **Open, for Ade:** items 1 to 11.

### OQ-248 Reinsurance slice 3: reinstatements and indexation, what the decisions record leaves open (OQ-231 slice 3; REI-007, REI-008, REI-009; 2 January 2027)
- **What happens:** Ade's decisions record of 2 January 2027 sets slice 3's terms (Reinsurance section; every formula's terms on the treaty, no platform defaults, A-3). Built on branch `rei-reinstatements` (V0183): each layer's reinstatement terms and premium (`reinsurance.cfg_treaty_layers`, tier 1, maker-checker), the treaty's stability clause (`index_code`, `index_franchise_pct` on `reinsurance.cfg_treaty_definitions`), the tenant's index values (`reinsurance.cfg_treaty_index_values`: index code, date, value; tier 1, maker-checker; no external feed), and the reinstatement premium due when a recovery uses a layer's cover (`reinsurance.reinstatement_premium`, insert-only), raised as `reinsurance.ReinstatementPremiumDue` for the technical accounts of slice 4. Where the record is silent, the code follows the readings below, each marked `TODO(spec)` where it is a guess.
- **Readings:**
  1. **The terms' shape:** on each layer, `reinstatements` (0 to 100) or `reinstatementsUnlimited` true; `reinstatementRates`, a list of percentages of the layer's premium (0 to 1000, four decimals), one per reinstatement in order, or for unlimited reinstatements at least one, the last applying to every later reinstatement; `reinstatementProRataTime`; and the layer's `premium`. The rate, time flag and premium are required only when the layer has reinstatements (0 reinstatements needs none). Terms given are checked whole when a draft is created, edited or imported (422 with a `reinstatements` field error); a layer that states none can be drafted, but a treaty with such a layer in force parks as configuration (`TREATY_NOT_APPLICABLE`, item `RI_TREATY_NOT_SUPPORTED`), as slice 2's missing terms do. No new error code.
  2. **Capacity (REI-009):** the layer's cover over the treaty period is its limit per occurrence, once and again for each reinstatement; its capacity is that cover, at most its annual aggregate limit; with unlimited reinstatements and no aggregate limit it has none (`capacity` and `remainingCapacity` null). The aggregate deductible still applies first, then the capacity caps what occurrences recover, in the order of their first loss date (OQ-243 item 5), so the layer is exhausted after its last reinstatement is used. `remainingCapacity` is the capacity less what is recoverable; `remainingAggregate` stays as in slice 2.
  3. **Which reinstatement a recovery uses:** the cover used so far is what the layer's recoveries have identified, over all occurrences of the treaty version, before the new recovery; the first limit's worth of use is reinstated by the first reinstatement, the next by the second, and so on; use beyond the number times the limit isn't reinstated. Recoveries use reinstatements in the order they are identified (as claims are paid), while occurrences recover in loss-date order (OQ-243 item 5); a recalculation that moves aggregate between occurrences doesn't re-order reinstatement premium already recorded. `TODO(spec)` in `Reinstatements`.
  4. **Pro rata as to amount:** each reinstatement's part of the recovery over the layer's limit per occurrence as stated (not indexed, item 9).
  5. **Pro rata as to time:** the days from the occurrence's first loss date to the treaty period's last day, both counted, over the period's days, both counted (a loss on the first day pays the whole rate). The layer's period is its treaty version's period.
  6. **The premium line:** layer premium × the reinstatement's own rate ÷ 100 × the part ÷ the limit (× the time factor), rounded to the cent half away from zero, per reinstatement and recovery. A free reinstatement (rate 0) is recorded with premium 0 and raises nothing.
  7. **The layer's premium:** neither the treaty nor the layer had a premium field (the treaty holds retention and capacity only), so the layer gains `premium`, the layer's premium for the treaty period, with no default. Whether reinstatement premium is later calculated on the adjusted premium rather than the deposit (REI-011, REI-012) is for slice 4; this slice records it on the premium stated, and doesn't adjust it at the year's end.
  8. **Recording and billing:** one `reinsurance.reinstatement_premium` row per reinstatement a recovery uses (recovery, layer, occurrence, reinstatement number, amount reinstated, limit, rate, layer premium, time flag, loss date, days, premium, currency), insert-only for `insys_reinsurance`, RLS forced; shown on `ReinsuranceRecoveryView.reinstatements`, and in total per layer on `ReinsuranceGetTreatyLayers` (`reinstatementPremium`). `ReinstatementPremiumDue` carries the recovery's total and lines, not split by participant; nothing consumes it yet and Finance doesn't post it: slice 4's technical accounts bill it to the participants (split as in slice 1) and post it through versioned posting rules (REI-023). A recalculation that lowers what is recoverable (over-recovered, OQ-243 item 7) doesn't return reinstatement premium; that is for the technical accounts too.
  9. **Indexation (REI-007), which dates:** the base date is the treaty period's first day, and the settlement date the latest date any of the occurrence's claims was last paid (`xl_claim.last_paid_on`, from the payment events; for a claim last paid before V0183, its loss date). The index's value on a date is the latest value dated on or before it, in force on that date. A missing value parks the delivery (`TREATY_INDEX_VALUE_MISSING`, item `<index>:<yyyy-MM-dd>`, a new prerequisite code), retried when the tenant publishes configuration. `TODO(spec)` in `ExcessOfLoss.Indexed`.
  10. **The adjustment:** when |index at settlement ÷ index at base − 1| × 100 is strictly greater than the franchise, in either direction, the layer's retention and limit per occurrence are multiplied by that ratio, each rounded to the cent half away from zero; within the franchise (or exactly at it) they stay as stated. The whole ratio applies, not only the part beyond the franchise. The aggregate limit, aggregate deductible, capacity and the pro rata as to amount keep the stated amounts. The basis of each layer recovery records the index values, dates, ratio, franchise, whether it applied, and the retention and limit used. Of two values in force for one index and date, the later effective version's, then the higher code.
  11. **The stability clause on the treaty:** `indexCode` and `indexFranchisePct` (0 to 100) are given together, or neither; a treaty naming neither has no stability clause. A version with only one parks as configuration and is refused when drafted (422, `indexCode`).
  12. **Existing data:** nothing is backfilled. Layers published before V0183 have no reinstatement terms, so their treaties now park until a new layer version states them (a behaviour change for any tenant with slice 2 layers in use). Recoveries identified before V0183 have no reinstatement premium.
- **Open, for Ade:** items 1 to 12; in particular reinstatements used in the order recoveries are identified (item 3), the inclusive day count (item 5), reinstatement premium on the stated layer premium until slice 4 (item 7), and the indexation dates and whole-ratio adjustment (items 9 and 10).

### OQ-247 BIL-006: overpayments held as credit on the payer, what the decision leaves open (OQ-233 slice 2; Ade's decisions record of 2 January 2027, Receipting, row "Slice 2"; A-001 design note (e), decision A-2; 2 January 2027)
- **What happens:** built on branch `billing-overpayment-credit` (migration V0182). Once Payments has allocated a received payment with Billing's plan, what is left over is handed to Billing (`payment.PaymentOverpaid`; `payment.payment.credited_amount`, never allocated by Payments again), and Billing holds it as a credit on the payer (`billing.payer_credit`), remembering the account it came from. Every movement of a credit is an insert-only, numbered row (`billing.payer_credit_movement`): an allocation to one of the payer's invoices, on request (`POST /billing/payer-credits/{id}/allocations`) or automatic when the tenant turns it on (`billing.cfg_credit_settings`, a Tier 1 Billing setting, off by default); a refund held for a refund request (`POST /billing/payer-credits/{id}/refunds`, the existing `REFUND` approval and payout); a refund returned when the request ends unpaid; and, when the payment is reversed, each allocation reversed and the credit taken away. A credit never pays another currency and never expires. Reads: `GET /billing/payer-credits` and `/{id}`, on the new screen `BILLING_PAYER_CREDITS`. Where the decision and note (e) are silent, the code follows the readings below, each marked `TODO(spec)` where it is a guess.
- **Readings (defaults, open for Ade):**
  1. **Which payments leave a credit:** a received payment Billing allocates, that is one paying an invoice or a billing account, whatever its purpose (a premium, a recovery). The excess is what its allocation left, at the time it is allocated (on receipt, or a later `POST /payments/payments/{id}/allocate`). A payment for no invoice or account, and a payout, leave none. Payments received before V0182 keep any unallocated remainder on the payment; it becomes a credit only if someone allocates the payment again. None is made up.
  2. **The payer** is the payer of the account the payment paid (through its invoice, or the account it names), even when someone else paid it (the receipt still names the payment's counterparty). So the credit is allocated to that payer's accounts and refunded to that payer's bank account, as an account's refund is today. `TODO(spec)` in `PayerCredits`. Alternative: the counterparty when there is one.
  3. **Currency:** the payment's. An invoice in another currency is refused (`CURRENCY_MISMATCH`), and automatic allocation passes it by. No conversion is made.
  4. **Automatic allocation** (when `autoAllocateCredit` is true in the tenant's setting in force; the first code if several): when a credit is taken, and when an invoice is issued to the payer (Billing's own `billing.InvoiceIssued`). The payer's credits in the currency, oldest first, pay their open invoices in it (issued, part paid or overdue, due or not yet), on any of their accounts, by due date, then issue date. Not when a refund's amount comes back, nor on a schedule. `TODO(spec)` in `PayerCredits`. **Checked (2 January 2027): an invoice fully paid by credit is not dropped from collection.** Payments starts and sends a debit order's collection to the provider in its own consumer of `billing.InvoiceIssued` (`PaymentPolicies`), in no order with Billing's automatic allocation, and nothing later withdraws a pending collection when its invoice is settled. So with the setting on, an invoice the credit pays is still collected in full; once received, the collection finds nothing to allocate and its whole amount becomes a new credit on the payer. No money is lost, but the payer is charged and then holds a credit. Not fixed here: a fix means Payments asking Billing, before it collects, what the invoice still asks for after credit (a new query, and collecting less than was invoiced), or Billing allocating credit inside the transaction that issues the invoice and carrying what is left on `InvoiceIssued`; either changes agreed collection behaviour, so it needs Ade. Until then, a tenant that collects by debit order may prefer to leave the setting off. The allocation rules' `overpayment_handling` column is still not read (OQ-058).
     - **Decided by Ade, 2 January 2027: option B.** Built on branch `billing-fiscalisation`, in a commit of its own after the fiscalisation commit. With the tenant's `auto_allocate_credit` on, Billing applies the payer's available credit to an invoice inside the transaction that issues it (`DueInvoices`, `Invoice.IssueInvoice` with `CreditAtIssue`), by the same rules as the automatic allocation: the same currency only, the payer's credit across their accounts, oldest credit first. `billing.InvoiceIssued` then carries **`amountToCollect`** (new, optional: the total less the credit applied; null from earlier producers, read as the total), and Payments' debit-order consumer collects that amount instead of the total; when nothing is left, nothing is collected and no collection is created. The invoice is announced, then settled (`InvoiceSettled`) when the credit paid it all. This replaces the automatic-allocation consumer of `InvoiceIssued` for the credit that exists at issue (removed from `PayerCredits`); the allocation when a credit is taken stays. With fiscalisation required (OQ-252), collection waits for finality as everything else does: the amount to collect is fixed at issue, as a pending invoice takes no allocation, and is what is collected once the invoice is final. Tests `Insys.IntegrationTests.CreditAtIssueTests` and `PayerCreditTests` (BIL006, OQ247).
     - **Two records in the issue transaction:** issuing an invoice now writes the invoice and the credit's movement together, as a credit note's decision writes the credit note and its invoice and an allocation writes the movement and its invoice (item 10).
     - **Known gap:** a credit that arrives between an invoice's issue and its collection is not caught: it is allocated to the payer's oldest amount due when it is taken (which reduces what the invoice asks for), but the debit order already asked for is collected in full, and the excess becomes a new credit. The same holds for an invoice that was pending fiscalisation when a credit was taken: the credit passed it by, and its issue at finality doesn't apply credit again.
     - **Reading, unverified:** whether the collection rules allow a debit order for less than the amount pre-notified to the payer. If they don't, the payer must be notified of the reduced amount before it is collected (no such notice is built).
  5. **Allocation on request** needs no second person: no money leaves, and a wrong one can only pay the same payer's invoice. Amount optional (as much as both allow), never more than the balance (`PAYER_CREDIT_EXCEEDED`, new) or the invoice asks for (`CREDIT_EXCEEDS_INVOICE`). Audited (`AllocatePayerCredit`). There is no command to undo a person's allocation; a wrong one waits for a decision (a reversal of an allocation by a second person, say).
  6. **A refund of a credit** is a refund request as any (`REFUND`, business reference `REFUND_REQUEST`, approved by a second person within their authority, paid in a released payout batch, retried or cancelled as DE-008 says), of the account the credit came from, in the credit's currency, to the payer's own verified, current account in that currency. Its amount is held on the credit from the request; a rejection, expiry, withdrawal or cancellation after a failed payout gives it back; once paid it stays taken. `BillingRequestRefund` on an account is unchanged and still not checked against any credit; whether it should draw on the payer's credits is open.
  7. **A reversed payment** (PAY-006, once approved) takes its credit back: each allocation the credit made is reversed and its invoice reopens, as Payments reverses the payment's own, then what the credit holds is taken away (BIL-012, FIN-003). If part of it is refunded or a refund of it waits, money has left or may leave, so nothing is changed and Billing's delivery **parks** (`PAYER_CREDIT_REFUNDED`, item `PAYER_CREDIT:<id>`) for a person to decide what the payer owes. The receipt's reversal is a separate consumer, so it is not held by that.
  8. **Finance:** nothing new is posted. `PAYMENT_RECEIVED` already credits the whole payment to the receivable, so the credit is a credit balance there; a credit's allocation posts nothing, as a payment's allocation doesn't; its refund posts `REFUND_PAID` when its payout succeeds, as any refund; a reversal posts `PAYMENT_REVERSED` for the whole payment. No posting rule or account moves a credit to a liability (unallocated cash, say); that would be a new transaction type for Finance to define. `TODO(spec)` in `PayerCredit.Take`.
  9. **Money actions (front end):** `BILLING_REFUND_PAYER_CREDIT` starts a refund, so it is one (`MOVES_MONEY`); its approval `REFUND` is already in `RELEASES_MONEY`. `BILLING_ALLOCATE_PAYER_CREDIT` is not, as it moves no money out; Ade may decide it should ask for a typed reference too.
  10. **One transaction, two records:** an allocation writes the credit's movement and the invoice it pays, and a refund the refund request and the credit's hold, in one transaction, as a credit note's decision writes the credit note and its invoice. So a credit is never spent twice (a second writer of the same movement number is refused and retried) and an invoice never takes more than it asks for.
  11. **Scope (F103):** a credit carries the product and node of the record the payment paid, as its receipt does; a payment of an account billing several is read only by callers without a scope limit. An allocation needs the credit and the invoice in scope; a refund, the whole source account (OQ-081), as any refund.
  12. **Not built:** a portal read of credits, a notice to the payer that they hold one, and the unallocated receipts report (which now has its data). Credit notes to another account (slice 3) will use the same credit.
- **Seed:** unchanged; the sample tenant has no credit setting, so its credit is allocated only on request.
- **Open, for Ade:** items 1 to 12, in particular the payer when someone else paid (2), when automatic allocation runs and debit-order invoices (4), no second person for an allocation (5), the account refund not drawing on credits (6), parking a refunded credit's reversal (7) and no posting of the credit (8).

### OQ-249 Reinsurance slice 4: technical accounts, minimum and deposit premium and its adjustment, what the decisions record leaves open (OQ-231 slice 4; REI-011, REI-012, REI-016, REI-023; 2 January 2027)
- **What happens:** Ade's decisions record of 2 January 2027 decides slice 4's two questions (Reinsurance section): debit and credit notes live in Reinsurance as its own technical accounts, posted to Finance through versioned posting rules (REI-023), Billing staying for policyholders and intermediaries; subject premium is gross net premium income. Built on branch `rei-technical-accounts` (V0185): each excess of loss layer's minimum and deposit premium (`reinsurance.cfg_treaty_layers`: `deposit_premium`, `minimum_premium`, `adjustable_rate_pct`, `deposit_instalments`; tier 1, maker-checker, no default); subject premium as written (`reinsurance.subject_premium`, insert-only); each participant's account lines (`reinsurance.technical_account_line`, insert-only); the accounts, closed by a second person into numbered debit or credit notes (`reinsurance.technical_account`, with its lines fixed in `reinsurance.technical_account_entry`, insert-only); and the notes' counter (`reinsurance.note_number_counter`). Finance posts a closed account through five new transaction types. Where the record is silent, the code follows the readings below, each marked `TODO(spec)` where it is a guess.
- **Readings:**
  1. **Written premium:** a General policy's annual premium when issued (dated its period start), an endorsement's premium delta (dated its effective date; a delta below 0 is a return) and a cancellation's refund (a return, dated its effective date), each at the tenant's own share of a co-insured policy (the arrangement on the event, or for a cancellation the one in effect on its date; GEN-012). `TODO(spec)` in `SubjectPremiums`.
  2. **Classes and period:** an entry is subject premium of an excess of loss treaty version when it is written in the treaty's period and its product is named by a cession rule of that treaty, in the treaty version in force on the day it is written (the same test as a claim's, OQ-243 item 4). Life premium isn't subject premium until a Life excess of loss treaty asks for it. An entry in another currency than the layers' refuses the adjustment until exchange rates apply (X1), as a claim does (OQ-243 item 6).
  3. **Inuring reinsurance:** the premium ceded to facultative arrangements on the same policies (Reinsurance's own cessions, a recalculation's change included), deducted only when the treaty's net loss deducts facultative recoveries (the reinsurance whose recoveries the losses are net of, OQ-243 item 3). Proportional treaties' cessions aren't deducted, as their recoveries aren't (OQ-243 item 3). `TODO(spec)` in `SubjectPremium.Of`.
  4. **The terms:** per layer, the deposit premium and the minimum premium (two figures, so an adjustment can be credited, REI-012 "invoiced or credited"), the adjustable rate in per cent of subject premium (the rate is the layer's, as each layer is priced on its own), and an instalment schedule of due dates and percentages totalling 100; all four or none (422, field `depositPremium`). The layer's `premium` of slice 3 stays the basis of reinstatement premium: it isn't recalculated on the adjusted premium (OQ-248 item 7 stays open).
  5. **Deposit:** `ReinsuranceChargeDepositPremium` charges each instalment due on or before today and not yet charged, the deposit split by the instalments' percentages and each instalment by the treaty version's shares, both by the largest remainder (slice 1's rule); dated the instalment's due date. A layer already adjusted charges no more deposit. Nothing charges it automatically: a person (or a later job) runs it.
  6. **Adjustment:** `ReinsuranceAdjustLayerPremium`, only after the treaty period, sets each layer's premium to the rate on subject premium (none below 0), rounded to the cent half away from zero, at least the minimum; each participant is charged its share of that, by the largest remainder, less the deposit and earlier adjustments charged to it: so a later run (subject premium changed since) charges only the difference, below 0 credited. It deducts the deposit charged, not paid: what the participants paid is recorded from slice 8 (REI-018), and the account's note settles the difference; REI-011's "paid against due" shows due against charged until then (`ReinsuranceGetLayerPremiums`). `TODO(spec)` in `AdjustLayerPremium`.
  7. **Lines:** from Reinsurance's own events, each participant's part: ceded premium of a proportional treaty's cession, or its change on a recalculation against the superseded cession's parts; a recovery when it is billed (below 0); reinstatement premium when due, split by the shares the recovery was split by; an over-recovery (OQ-243 item 7) when a recalculation changes it, split by the treaty version's shares (a later increase of what is recoverable, below 0, recovers it again). Each is dated the business day it is booked. Facultative arrangements have no treaty account (placements are slice 9). A recovery identified before REI-004 has no parts and no line. A treaty version whose shares can't be applied parks (`TREATY_NOT_APPLICABLE`). No commission: slices 1 to 3 compute none (profit and sliding-scale commission are slice 5). `TODO(spec)` in `AccountLines`.
  8. **Accounts and periods:** an account is a treaty's account with one participant in one currency for a period: a month, quarter, half year or year (`yyyy-MM`, `yyyy-Qn`, `yyyy-Hn`, `yyyy`), chosen when it is closed, since the treaty states no accounting frequency. Its close is requested only after the period ends, and holds every open line dated on or before the period's end, so a line booked late for a period already closed joins the next account. Periods close in order, and one request waits at a time per treaty, participant and currency. A balance below 0 (the participant owes the tenant) is a debit note, otherwise a credit note (0.00 included). `TODO(spec)` in `TechnicalAccount`.
  9. **Numbering:** notes are numbered as X5 numbers Billing's fiscal documents, reused inside Reinsurance: an unbroken sequence per tenant, note type and calendar year of the note's date, taken in the transaction that issues it (`RDN-2027-000001`, `RCN-2027-000001`), rather than an ID-based reference, because a note is what a reinsurer books and reconciles against and may be fiscalised with the other documents (OQ-233 slice 11).
  10. **Maker-checker and correction:** one person requests the close (`ri_account.create`), another approves or rejects it (`ri_account.approve`; SRS-002). A closed account never changes; its reversal is requested with a reason (at most 500 characters) and approved by another person, issues a note of the other kind with that kind's next number, and frees its lines for a new account (FIN-002, FIN-003). Audited throughout.
  11. **Postings (REI-023):** a closed account posts, in Finance, through the posting rule in force on the note's date, what no event posted before: `RI_DEPOSIT_PREMIUM`, `RI_ADJUSTMENT_PREMIUM` (or `RI_ADJUSTMENT_CREDITED` when below 0), `RI_REINSTATEMENT_PREMIUM` and `RI_RECOVERY_RETURNED` (or `RI_RECOVERABLE` when an over-recovery is recovered again), each the account's total of that kind, business reference `RI_ACCOUNT` and the account's ID, source domain `SHARED`; ceded premium and recoveries were posted when ceded and billed (`PREMIUM_CEDED`, `RI_RECOVERABLE`). A tenant with no rule for a type keeps the posting as a posting exception (FIN-007). A reversal reverses the account's journals on its date; one that finds none (the posting waits as an exception) or no open period parks (`POSTING_NOT_REVERSIBLE`, item `RI_ACCOUNT:<note>`), retried once it can. No starter pack or sample tenant rule is added for the new types.
  12. **Existing data:** nothing is backfilled. Cessions, recoveries and reinstatement premium before V0185 have no lines, and policies written before it have no subject premium; a treaty year running across V0185 needs its earlier subject premium loaded before it is adjusted.
- **Open, for Ade:** items 1 to 12; in particular the written premium's dates and the facultative-only inuring premium (items 1 and 3), the two figures and the layer's own rate (item 4), the adjustment on deposit charged rather than paid (item 6), the period chosen at close with no treaty frequency (item 8), and posting at note issue only what wasn't posted before (item 11).

### OQ-251 NFR-022: Portuguese supported as French is, what the decision leaves open (A-001; Ade, 2 January 2027; branch `portuguese-nfr022`)
- **What happens:** Ade decided on 2 January 2027 to build all of A-001, NFR-022 included: "Portuguese MUST be supported as French is: screens, portals, error titles, notices, documents and sign-in, with formats following the language." Built on branch `portuguese-nfr022`: every place French is a file or a listed language now has Portuguese beside it (`docs/i18n/README.md`). OQ-246 to OQ-250 are reserved by branches merging first, so this is OQ-251.
- **Readings taken:**
  1. **The code is `pt`, the text European Portuguese.** French is coded `fr` (two lower-case letters; the function catalogue generator refuses anything else, and `Accept-Language` counts only the primary subtag), so Portuguese is `pt`, not `pt-PT` or `pt-BR`, and a request's `pt-*` tag reads as `pt`. The drafts follow the European norm with the post-1990 spelling (prémio, registo, fatura, utilizador, contacto, ata adicional, tomador do seguro), as the French follows France's. A Brazilian variant would need a code beyond two letters in the register, the labels and the generators: a new question if a jurisdiction needs it.
  2. **Enabled by data, no migration.** Portuguese shows only where the global language register has `pt` and the tenant's locale defaults list it (D-54), as French. No migration seeds the register row, as none seeds French's: the platform's steward adds it with maker-checker. Only the repeatable `R__function_catalogue.sql` and `R__error_message_translations.sql` are regenerated; their generated rows' change reason now names NFR-022 too.
  3. **Every French entry has its Portuguese:** 879 menu labels, 323 error titles (the 192 codes shown with their kind's generic title get that title in Portuguese), 35 approval types, 32 history event types, and the 108 glossary terms. Where one English label has two French ones by code (for example "Claims": Health's "pedidos de reembolso", General's "sinistros"), the Portuguese follows the French's meaning. History operations have no French names, so none in Portuguese either.
  4. **Sample data:** no `pt/sample-data.json`. The sample tenant offers no Portuguese (its languages are English, Afrikaans, isiZulu and isiXhosa; on the Preview, English and French), so Portuguese code names there would never show; the seed is unchanged and the AI-2 set isn't regenerated. A Portuguese sample tenant, like `french-oftza`, would be Ade's ask.
  5. **Notices:** the product ships no default notification templates in French (templates are the tenant's static data), so none in Portuguese; a tenant's `pt` template is picked for a recipient who chose Portuguese, as French (tested).
  6. **Document formats follow European Portuguese:** a no-break space (U+00A0) between thousands, a decimal comma, "d MMM yyyy" with lower-case abbreviated months ("5 fev. 2027"), Sim and Não, "Página n de m". One difference from the usual European convention, kept for consistency with French and English: documents group a four-digit amount ("3 050,00"), where that convention (and Intl's `pt-PT`) writes "3050,00". The console should format `pt` as `pt-PT`: Intl's bare `pt` is Brazilian ("250.000,00"). For the translator's review.
  7. **Sign-in:** the realm offers `en`, `fr` and `pt`, English the default, so a user's Portuguese reaches their Keycloak locale and the ID token. The theme is the console's, held to an approved list of files (BR-168), so the back end can't add its Portuguese bundle: `docs/i18n/pt/sign-in-messages.properties` is the draft for the console's `messages_pt.properties` (with `locales=en,fr,pt`), synced back from its commit with a new approved list. Until then Keycloak's own Portuguese shows its strings and the theme's own words fall back to English. The draft names the product OFTSure UIP (SRS-004), where the current English and French bundles still say INSYS, pending the console's rename. The Preview's realm takes `pt` only through `keycloak-locale`, with its confirm word.
  8. **The glossary** (`docs/i18n/pt/glossary.json`) has the French glossary's 108 English terms in Portuguese and no differences yet, as the console has no Portuguese draft; once it has one, differences are recorded there with a proposal, as for French.
  9. **Unchanged, as for French:** error details stay English (`detailLanguage: "en"`); AI Assist stays in English; codes never change with the language.
- **Open, for Ade:** the European norm (1), no sample tenant in Portuguese (4), the four-digit grouping (6), and the sign-in theme's Portuguese from the console (7).

### OQ-250 DOC-005 and BIL-010: signing generated documents, what the decisions leave open (OQ-235 slice 4; A-001 design note (i), row "Signing"; Ade's decisions record of 2 January 2027, Documents, row "235 slice 4"; ADR-029, signing; 2 January 2027)
- **What happens:** built on branch `documents-signing` (migration V0186). PDFsharp 6.2.4 was checked first, as the record asks: its `IDigitalSigner` takes the document's signed byte ranges and returns the signature container, so a signer of our own (`Insys.BuildingBlocks.Pdf.KeyServicePdfSigner`) sends the key service only a SHA-256 digest and gets a signature back; OpenBao Transit and DEW KMS both sign a digest with a key that never leaves them (ADR-029, signing, with sources). No package was added. A document type the tenant marks signed (`document.cfg_document_signing`, Tier 1) is issued as a PDF signed with the tenant's key under the tenant's certificate, which one platform operator loads and a second approves (`tenant.signing_credential`, in Tenancy); without a credential in force it parks, or is refused to staff, instead of issuing unsigned. Where the record and the note are silent, the code follows the readings below.
- **Readings (defaults, open for Ade):**
  1. **The signature** is PKCS #7 detached (`adbe.pkcs7.detached`, what PDFsharp writes), SHA-256, with signed attributes (content type, signing time, message digest, and the signing certificate v2 of RFC 5035), and the certificate in the container. RSA (PKCS #1 v1.5) or ECDSA, chosen from the certificate's key. No timestamp from a timestamp authority and no long-term validation data (PAdES B-T or B-LTA): neither is asked for, and either needs a new outside service. The signing time is the platform's clock.
  2. **Invisible, with a visible block:** the PDF signature itself is invisible (design note (i)); the "visible signature block" (Ade) is the layout's `SIGNATURE` block, which, for a signed type with it on, says above its line "Digitally signed by {signer} on {business date}" in the document's language (French: "Signé électroniquement par {0} le {1}", an AI draft). The signer is the certificate's common name. A layout without a `SIGNATURE` block shows nothing, but is signed all the same.
  3. **Which types are signed:** a type with no row in force in `document.cfg_document_signing` is not signed (none by default, Ade). `visibleSignature` is a required field the console offers on; the database default is true. One setting a type: a second code for a type another code covers is refused on submission. The pro forma invoice's type is `PRO_FORMA_INVOICE`, always signed whatever its row says, and a row saying otherwise is refused (422 on `signed`; a check constraint too). No pro forma is generated yet: BIL-010's slice (OQ-233 slice 6) names its template with that type and is signed from the start.
  4. **Where the credential lives:** in Tenancy (`tenant.signing_credential`, a child of the tenant register's aggregate, RLS forced), because that is where platform operators act for a tenant (TEN-007); Documents reads the one in force through `ITenantSigningCredentials`. Only the public certificate (DER) and its facts are held; a PEM with a `PRIVATE KEY` block, or a certificate carrying a key, is refused (`SIGNING_CERTIFICATE_INVALID`).
  5. **Loading checks:** the certificate must be valid now, its key usage (when stated) must allow digital signature or non-repudiation, and its public key must be the key service's public key at `keyRef` (`SIGNING_KEY_MISMATCH` otherwise, or when the key service has no key there). The certificate's chain to its authority is not checked by the platform: the tenant chooses the authority (Ade), and a verifier checks the chain. Revocation (CRL or OCSP) is not checked.
  6. **Maker-checker:** one platform operator loads (`LOAD_SIGNING_CREDENTIAL`), another approves (`APPROVE_SIGNING_CREDENTIAL`; `MAKER_CHECKER_SAME_PERSON` for the same one); one waits at a time. Withdrawing (`WITHDRAW_SIGNING_CREDENTIAL`, with a reason) needs one operator, as it only stops signing. All three are audited in the tenant. They are not flagged privileged: loading already needs a second operator, as the smoke run does, so the platform administrator template holds them; whether to flag them is Ade's call.
  7. **In force:** the latest approved, not withdrawn, whose certificate is valid at the time of signing. An expired certificate stops signing by itself (signed types then park); nothing warns before it expires. Approving an expired one is refused.
  8. **Parking and retrying:** a signed type without a credential in force parks as configuration (`DOCUMENT_SIGNING_NOT_IN_FORCE`, item the document type), as does a key that can't sign under the certificate (the signature is checked against the certificate before it is written, so a wrong key never reaches a document). An approved credential doesn't itself retry the parks: the periodic retry does (ADR-022), as does a new static data version in the tenant. Staff asking for a signed type get 422 `DOCUMENT_SIGNING_NOT_IN_FORCE`. A key service that can't be reached is a failure, retried as any, not a park.
  9. **Keys:** the platform operator creates the tenant's signing key in the key service (OpenBao Transit: `rsa-2048` to `rsa-4096` or `ecdsa-p256`/`p384`, not exportable; DEW KMS: `SIGN_VERIFY`, RSA or EC), gets its public key there for the authority's certificate request, and names it as `keyRef`. The platform doesn't create keys or certificate requests. Rotating a Transit signing key in place changes the key the certificate names, so signing stops (the check in item 8) until a certificate for the new version is loaded: a new key is a new `keyRef` and a new credential. In development and CI, the local key service makes an RSA-2048 key (or ECDSA P-256 for a reference starting `ec:`) in memory on first use; it is lost on restart, so a development credential is loaded again after one.
  10. **The key service is now registered whichever field protector is used** (`Kms:Provider`: local by default, DEW KMS or OpenBao), since signing needs it even where fields are protected locally. A deployment naming OpenBao still needs `Kms:Address`, `Kms:Token` and `Kms:KeyName`.
  11. **DEW KMS** signs through Huawei's SDK (`SignAsync` with message type `DIGEST`, `ShowPublicKeyAsync`), the API confirmed from the SDK the platform uses; it hasn't been run against the real service, whose documentation isn't reachable from here: the real-cloud test runs only with credentials (ADR-018). Whether DEW returns an ECDSA signature DER-encoded or as r‖s is not stated where checked; both are accepted.
  12. **Not built:** signing documents already generated, a preview signed, signature fields a recipient signs, and a tenant's own console screen for its credential (the platform operator's only).
- **Open, for Ade:** items 1 to 12; in particular no timestamp authority (1), the visible block's wording (2), the chain and revocation left to the verifier (5), the three functions not privileged (6), no warning before a certificate expires (7), and parks retried by the periodic retry (8).

### OQ-252 INT-009: fiscalisation of Billing's documents, the shared part, what the decisions leave open (decision A-8; A-001 design note (e); OQ-233 slice 11; Ade's decisions record of 2 January 2027, row "Slice 11"; 2 January 2027)
- **Number:** OQ-246 to OQ-251 are held by branches merging first, so this is OQ-252.
- **What happens:** built on branch `billing-fiscalisation` (migration V0188), as the decisions record's row "Slice 11" and Ade's decision to build all of A-001, the shared part of INT-009 included, set it. A new Tier 1 tenant table `billing.cfg_fiscalisation_rules` names, per jurisdiction and document type (`INVOICE`, `CREDIT_NOTE`, `RECEIPT`), whether the tax authority must validate a document before it is final, and the connector that sends it. A document of a type that needs it is issued as today, numbered by X5 in the issuing transaction, but waits as pending fiscalisation: Billing asks for its fiscalisation through its outbox (`integration.FiscalisationRequested`), Integration calls the connector the rule names and, on validation, answers through its own outbox (`integration.DocumentFiscalised`); Billing then stores the fiscal reference and makes the document final, and only then does the rest of the platform see it. A rejection or a connector failure parks in Integration and is retried (ADR-022). The only connector is `STUB`. A type with no rule requiring it behaves exactly as before.
- **Readings (defaults, open for Ade):**
  1. **The tenant's jurisdiction** is the ISO 3166 country of its locale defaults (`tenant.cfg_locale_defaults.country`, through Tenancy's `ITenantFormatting`) in force on the document's issue date. A tenant with no locale in force has no jurisdiction, so its documents are final when issued. `TODO(spec)` in `BillingRepository.Fiscalisation`.
  2. **Rules:** one per jurisdiction and type is expected; with two in force, the first by code applies (no set guard was added). `fiscalisation_required = false` is the same as no rule. A rule that requires fiscalisation must name a connector (422 `VALIDATION_FAILED` on `connectorCode`, and a database check).
  3. **Pending, for invoices and credit notes,** is a new invoice state `PENDING_FISCALISATION` (`InvoiceStatus.PendingFiscalisation`; `billing.invoice.status` widened to 25 characters). Receipts have no state and are insert-only, so a receipt that needs fiscalisation names its connector when it is issued (`billing.receipt.fiscal_connector_code`) and its validation is an insert-only record of its own (`billing.receipt_fiscalisation`, a trigger refusing change); the receipt view reads `fiscalStatus` `NOT_REQUIRED`, `PENDING` or `VALIDATED`. A receipt's reversal is a receipt and is fiscalised as receipts are.
  4. **Downstream waits for finality:** `billing.InvoiceIssued` and `billing.CreditNoteIssued` are raised only when the tax authority validated the document. So a pending invoice is not collected (Payments' debit order), **not posted by Finance**, not accrued for commission, and no co-insurer payable, policy effect or Health recovery follows it until then. A payer's credit, when the tenant allocates it automatically, is applied at issue, before the invoice waits, and fixes what is collected once it is final (OQ-247 item 4, option B). **Decided here: posting waits for finality,** so the ledger never holds a document the authority may still refuse, and no reversal is ever needed for one it refuses. A receipt's money is posted from Payments' `PaymentReceived`, not from the receipt, so it is not held; only the payer's receipt notice waits.
  5. **While pending, an invoice** takes no allocation (Billing's allocation plan leaves it out and `ApplyAllocation` takes none), is not credited (409 `INVALID_STATE_TRANSITION`, a credit note asked for directly or through approval), is not overdue, in arrears or offset against a claim. A cancellation's refund that would credit it parks, `FISCALISATION_PENDING` with the invoice number, and the periodic retry applies it once the invoice is final. Its `outstanding` still shows the total. Once final after its due date, the daily ageing marks it overdue.
  6. **A credit note pending fiscalisation:** the invoice records the credit at once (the adjustment), so no more is collected, but the credit note itself is not final, posted or announced until validated. `CreditNoteIssued` then carries the reason of the adjustment and what the invoice asks for at validation, not at issue. `TODO(spec)`.
  7. **Numbering (X5):** the number is taken at issue, inside the issuing transaction, whatever the fiscalisation does later: pending and final documents share one unbroken sequence, and a document the authority rejects keeps its number and stays pending. Nothing cancels or re-numbers a rejected document. **Still open (OQ-241 item 6):** whether a tax authority accepts the break in numbering in the year X5 took effect (documents already issued keep their ID-based numbers, and the sequence starts at 1) must be checked against each target jurisdiction's rules before a real connector is built.
  8. **Rejections and failures park in Integration** (consumer `integration.FiscalisationRequests.Fiscalisation`): `FISCALISATION_REJECTED` (item `<connector>:<document number>`) when the authority refuses the document; `FISCAL_CONNECTOR_UNAVAILABLE` (item the connector) when it can't be reached or fails; `FISCAL_CONNECTOR_NOT_CONFIGURED` (item the connector) for a connector the platform doesn't have, or `STUB` in Production. The periodic retry and an operator's retry send it again; the parked-delivery alert and escalation apply as for any park. A real rejection usually needs the document corrected: no flow to cancel and re-issue a rejected document is built. Needs Ade: what happens to a document its authority finally refuses (a credit note and a new invoice, once the authority's rules are known).
  9. **The STUB connector** validates every document with the fiscal reference `STUB-<document number>`, sends nothing to a tax authority, records each call in `integration.external_call_log` (codes only) and is listed by `GET /platform/environment` (area `FISCALISATION`). **The platform's production mark is the host's Production environment** (the same mark `nonProduction` reports): there a rule naming `STUB` is refused (422 on `connectorCode`), and a document sent to it parks (`FISCAL_CONNECTOR_NOT_CONFIGURED`). Unlike the payment simulator, it needs no "declared non-production" setting elsewhere, so a Preview deployment can demonstrate it. Tests set its answer per tenant (`StubTaxAuthority`: validate, reject, unavailable).
  10. **The fiscal reference** shows on `InvoiceView` (`fiscalConnectorCode`, `fiscalReference`, `fiscalisedAt`), on the portal's `PortalInvoiceView` (`fiscalReference`) and on `ReceiptView` (`fiscalStatus`, `fiscalConnectorCode`, `fiscalReference`, `fiscalisedAt`). **As a merge field:** `billing.InvoiceIssued` and `billing.CreditNoteIssued` carry `fiscalReference`, as the events a document of the invoice is drawn from; and the receipt notice (`RECEIPT_NOTICE`) gains the merge field `fiscal_reference` for a fiscalised receipt. No invoice or credit note document is generated today, so no template uses it yet.
  11. **What is sent:** the document's type, number, ID, jurisdiction, issue date, currency, net, tax and total amounts, tax code and the document it corrects; never a party's details. A real authority will need more (the seller's and buyer's tax identifiers, the lines, the authority's own codes): each connector reads what its authority needs when it is built (INT-008). `TODO(spec)`.
  12. **Not fiscalised:** premiums brought from before migration (B-013), which were invoiced in the source system; and documents issued before V0188 or before the tenant's rule took effect. Nothing is sent retroactively.
  13. **No new error code, function or approval type.** The rules are Tier 1 static data, maker-checker as any, on Billing's static data screens. French AI-draft glossary terms added; main has no Portuguese support yet, so the Portuguese labels are left to the Portuguese branch.
- **Front end:** `docs/api/contract-changes.md`, entry "INT-009".
- **Open, for Ade:** items 1 to 13, in particular the jurisdiction from the locale (1), posting waiting for finality (4), a pending invoice's behaviour (5), the credit note's effect before validation (6), a finally rejected document (8), the stub outside Production (9), and OQ-241 item 6, still to check.
