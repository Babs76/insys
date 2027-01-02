# Ade's decision: build all of SRS addendum A-001 (2 January 2027)

**Decided by Ade on 2 January 2027.**

1. **Scope:** all of SRS addendum A-001 ([`srs-addendum-a001.md`](../specs/addenda/srs-addendum-a001.md)) is built as approved, following the decisions record of the same day ([`ade-decisions-2027-01-02-oq228-to-oq238.md`](ade-decisions-2027-01-02-oq228-to-oq238.md)). Nothing is held back. This includes:
   - **NFR-022:** Portuguese, supported as French is (screens, portals, error titles, notices, documents and sign-in, with formats following the language);
   - **INT-009, its shared part:** fiscalisation's state, the per-jurisdiction configuration of which document types need fiscalisation and which connector sends them, and a stub connector. A real connector is built when a tenant names its tax authority (decision A-8; OQ-233 slice 11).
2. **Order:** the back end builds the slices in its own dependency order, merging each on green CI of its exact head, and reports merges once checked.
3. **Public repository (standing rule):** no customer or prospect name appears anywhere in the repository: code, tests, seed data, commit messages, branch names, open questions, ADRs, handover notes and progress. Requirements are referred to by their IDs. Where a country matters, the rule is described generically ("a jurisdiction that requires fiscalisation"), and no country is named in connection with a bid. Material that names a customer is reworded before it is committed, and Ade is told. This rule is also in `CLAUDE.md`.
