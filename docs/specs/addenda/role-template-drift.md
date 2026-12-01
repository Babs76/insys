# Proposal: a tenant's roles against the current role templates (OQ-207)

Status: **proposal for Ade, not built** (1 December 2026). Ade, 1 December 2026: after 11 December. The Preview's operator tooling (`roles-diff`, `roles-sync`, `roles-prune`) stays as it is; this is the product feature production needs instead of it.

## The problem
A tenant's roles are copies of the role templates made when the tenant was set up. A role and its template share a code (`iam.cfg_roles_and_permission_sets.role_code`), and a role's functions are rows of `iam.cfg_role_function_assignments`. Nothing records which version of the template a role was copied from, so a later template change reaches only tenants made after it.

What that cost on the Preview's OFTZA, five days after its seeding:
- its roles lacked 191 functions their templates held (`roles-diff` run 46310569261), `PARTY_DECIDE_MATCH` among them, so an approval type had no checker who could decide it;
- seven roles held eight data-subject request functions their templates no longer give (DE-058).

## What exists to build on
- `GET /identity/role-templates/{code}?tenantId=` gives a template's functions as the tenant can hold them (available or not, and why), the read `roles-diff` uses.
- Role function assignments are Tier 1 static data. An import adds functions with maker-checker (BR-016), and the SoD grant guard and the platform baseline (OQ-197) apply to it.
- Ending a function is a new version with an end date (roles-prune). OQ-210 records the update-order dependency that path relies on.
- The upgrade check (OQ-205) lists approval types no role can decide.

## Proposed
1. **Read: each role's differences** (Identity, which owns both templates and roles; no other module involved). `GET /identity/roles/{code}/template-differences` gives:
   - the template's functions the role lacks, each marked privileged or not, and available or not with the reason;
   - the functions the role holds beyond its template;
   - the deviations the tenant has kept on purpose (item 3).

   It's read with the roles function. A summary per role (counts only) goes on the roles list and in onboarding readiness.
2. **Apply: a chosen set, through the existing paths, so no new approval type.**
   - Additions are one import of role function assignments: maker-checker, the SoD guard and the baseline all apply.
   - Removals are a new version per row, ending on the next business day. A privileged function follows the privileged-role rules already in force.
   - Nothing is applied automatically.
3. **Deviations kept on purpose.** A tenant administrator can mark a difference as kept ("we don't give claims handlers X"), with a reason. It stops being offered, stays visible, and is audited. This needs a place to store it: a new Tier 1 static table in IAM, so a migration.
4. **Which template revision a role follows.** Record on each role the template revision it was last aligned to, so a tenant sees what changed since then rather than only what differs. Templates need a revision number for this: a migration, plus a revision bump with every template change in `R__` or the template seed.
5. **Telling tenants.** When a template's revision changes, the platform raises an integration event. Each tenant then shows a My work item for its administrators (the work item mechanism exists) naming the roles affected.
6. **Upgrade check.** Name the role function a type's checker lacks (for example "no role holds both `PARTY_DECIDE_MATCH` and authority for `PARTY_MATCH_RESOLUTION`"), not only the type.

## Questions for Ade
- (a) Whether template changes are announced to tenants (item 5), or only shown when an administrator looks.
- (b) Whether removals are offered as well as additions, and with what approval. The proposal reuses Tier 1 maker-checker for both.
- (c) Whether deviations kept on purpose (item 3) are wanted, and whether they expire.
- (d) Whether a platform operator may apply a template change to a tenant's roles on its behalf. The proposal says no: only the tenant's administrators, with maker-checker.
- (e) The template revision (item 4): from the first release, or later.

## Size (estimate, back end only)
| Item | Estimate |
|---|---|
| 1. Differences read and summary | 1 to 2 days |
| 2. Apply through imports and end-dated versions, with tests | 2 to 3 days |
| 3. Deviations kept on purpose (migration, Tier 1 table) | 1 to 2 days |
| 4 and 5. Template revision, event, My work item | 2 to 3 days |
| 6. Upgrade check naming the function | half a day |

The console's screens are the front end's, sized there.
