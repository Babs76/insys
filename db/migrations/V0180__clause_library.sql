/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Migrations
 * CONFIDENTIALITY AND INTELLECTUAL PROPERTY NOTICE
 * This source code and its associated documentation contain confidential and
 * proprietary information belonging to OpenFactor Technology Group or its
 * applicable intellectual property rights holder.
 * This material is provided solely for authorised development, maintenance,
 * operation or evaluation purposes, as applicable. No person may reproduce,
 * modify, distribute, disclose, publish or otherwise use this material except
 * as expressly permitted by an applicable written agreement or licence.
 * No ownership rights or licence to any intellectual property are granted
 * by the inclusion of this notice, except as expressly provided in an
 * applicable written agreement or licence.
 * Third-party software, open-source components and customer-owned materials
 * remain subject to their respective ownership rights and applicable licences
 * or agreements.
 * UNAUTHORISED ACCESS, USE, COPYING OR DISCLOSURE IS PROHIBITED.
 * ============================================================================
 */
-- =====================================================================
-- V0180: the clause library, OQ-235 slice 3 (DOC-007; A-001 design note (i), rows "Clause library" and "Clauses on a policy"; Ade's decisions record of
-- 2 January 2027, docs/decisions/ade-decisions-2027-01-02-oq228-to-oq238.md).
--  * document.cfg_clause_library: the library, in Documents so every line can use it. A clause has a code, a title and wording per language, the
--    products it applies to and those it is mandatory for; a manuscript clause's wording is written by a referral's decider. Versioned and Tier 1,
--    maker-checker through the static data lifecycle (SDM-003), as the templates are.
--  * general.cfg_special_conditions_and_clause_library is retired: nothing read it (Ade: the library is in Documents).
--  * general.quote.clauses: the clauses a quote version carries (chosen by the underwriter, added by themselves when mandatory, or named by the
--    referral's decision), as library codes; general.underwriting_referral.manuscript_wordings: the wording the decider wrote for a manuscript clause.
--  * general.policy.clause_versions: the policy's clauses, effective-dated: each version the whole set from a date, the one at issue or renewal and one
--    per endorsement that changes them; general.endorsement.clause_changes: the clauses an endorsement adds and removes.
-- A clause carries no premium of its own (Ade); rating reads which clauses a quote has.
-- =====================================================================

DROP TABLE general.cfg_special_conditions_and_clause_library;

CREATE TABLE document.cfg_clause_library (
  id                             uuid NOT NULL DEFAULT gen_random_uuid(),
  tenant_id                      uuid NOT NULL,
  code                           varchar(120) NOT NULL,
  version                        integer NOT NULL DEFAULT 1,
  effective_from                 date NOT NULL DEFAULT CURRENT_DATE,
  effective_to                   date,
  record_status                  varchar(20) NOT NULL DEFAULT 'DRAFT',
  supersedes_id                  uuid,
  labels                         jsonb,
  description                    text,
  record_source                  varchar(60),
  record_source_version          varchar(30),
  external_mappings              jsonb,
  record_class                   varchar(20) NOT NULL DEFAULT 'INTERNAL',
  sort_order                     integer,
  display_flags                  jsonb,
  change_request_id              uuid,
  created_at                     timestamptz NOT NULL DEFAULT now(),
  created_by                     varchar(80) NOT NULL,
  approved_at                    timestamptz,
  approved_by                    varchar(80),
  change_reason                  text,
  row_version                    bigint NOT NULL DEFAULT 1,
  import_batch_id                uuid,
  edited_at                      timestamptz,
  clause_code                    varchar(20) NOT NULL,
  title                          varchar(100) NOT NULL,
  wordings                       jsonb NOT NULL,
  products                       text[] NOT NULL,
  mandatory_products             text[],
  manuscript                     boolean NOT NULL DEFAULT false,
  CONSTRAINT cfg_clause_library_pk PRIMARY KEY (id),
  CONSTRAINT cfg_clause_library_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_clause_library_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_clause_library_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_clause_library_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_clause_library_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_clause_library_lookup ON document.cfg_clause_library (tenant_id, code, effective_from);
CREATE INDEX cfg_clause_library_import ON document.cfg_clause_library (import_batch_id) WHERE import_batch_id IS NOT NULL;
ALTER TABLE document.cfg_clause_library ENABLE ROW LEVEL SECURITY;
ALTER TABLE document.cfg_clause_library FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON document.cfg_clause_library
  USING (tenant_id = current_setting('app.tenant_id')::uuid)
  WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON document.cfg_clause_library
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE document.cfg_clause_library IS 'Clause library. CFG, scope T, Tier 1. Clauses selected per policy and printed on its schedule, certificate and policy wording (DOC-007; OQ-235 slice 3, decided by Ade on 2 January 2027: every line, in Documents). Module: Document and Content Management; sub-module: Template management and versioning. Proposed owner role: UW. Provenance: A-001 design note (i).';
COMMENT ON COLUMN document.cfg_clause_library.clause_code IS 'clause_code: the clause, one version in force per tenant on a day. Sample: CL-TRACKER';
COMMENT ON COLUMN document.cfg_clause_library.title IS 'title: the clause''s title in lists. Sample: Tracking device warranty';
COMMENT ON COLUMN document.cfg_clause_library.wordings IS 'wordings: the title and text per language, a JSON object {"en": {"title": "...", "text": "..."}, "fr": {...}}; a manuscript clause has a title and no text. Sample: {"en": {"title": "Tracking device warranty", "text": "The vehicle is fitted with a working tracking device."}}';
COMMENT ON COLUMN document.cfg_clause_library.products IS 'products: the products the clause applies to. Sample: GEN-MOTOR-PV';
COMMENT ON COLUMN document.cfg_clause_library.mandatory_products IS 'mandatory_products: those of its products on whose quotes the clause is added by itself. Sample: GEN-MOTOR-PV';
COMMENT ON COLUMN document.cfg_clause_library.manuscript IS 'manuscript: a clause whose wording a referral''s decider writes for the quote (Ade, 2 January 2027). Sample: false';

ALTER TABLE general.quote ADD COLUMN clauses jsonb NOT NULL DEFAULT '[]'::jsonb;
COMMENT ON COLUMN general.quote.clauses IS 'clauses: the clauses the quote version carries (DOC-007), a JSON array of {"code", "source", "wording"}: source UNDERWRITER, MANDATORY or REFERRAL; wording only for a manuscript clause. Module: General. Provenance: A-001 design note (i).';
ALTER TABLE general.underwriting_referral ADD COLUMN manuscript_wordings jsonb;
COMMENT ON COLUMN general.underwriting_referral.special_conditions IS 'special_conditions: the clause library codes the decision names (DOC-007; Ade, 2 January 2027: library codes only). Decisions recorded before V0180 may hold free text.';
COMMENT ON COLUMN general.underwriting_referral.manuscript_wordings IS 'manuscript_wordings: the wording the decider wrote for each manuscript clause the decision names, a JSON object {code: wording}. Module: General. Provenance: A-001 design note (i).';
ALTER TABLE general.policy ADD COLUMN clause_versions jsonb NOT NULL DEFAULT '[]'::jsonb;
COMMENT ON COLUMN general.policy.clause_versions IS 'clause_versions: the policy''s clauses, effective-dated (DOC-007): a JSON array of versions {"sequence", "effectiveFrom", "endorsementId", "clauses"}, each the whole set from its date; a version is never changed once written. Module: General. Provenance: A-001 design note (i).';
ALTER TABLE general.endorsement ADD COLUMN clause_changes jsonb;
COMMENT ON COLUMN general.endorsement.clause_changes IS 'clause_changes: the clauses the endorsement adds (library codes, with the wording of a manuscript clause) and removes, from its effective date (DOC-007). Module: General. Provenance: A-001 design note (i).';
