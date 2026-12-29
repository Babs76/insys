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
-- V0170: multi-level approvals, slice 1 of the claims extensions (A-001 design notes (g) and (h) step 7; WFL-006, WFL-007, CLM-007; OQ-232).
--  * workflow.cfg_approval_levels: how many levels an approval of a type (and, for claims, a category) needs, by amount band in the tenant's base
--    currency. Tier 1, maker-checker through the static data lifecycle. With no band in force an approval needs one level, as before.
--  * claims.ref_claim_approval_categories: the categories a claims approval can carry (CLM-007), with three global rows from CLM-007's examples.
--  * workflow.approval: the levels it needs (fixed when it is requested; 1 for every existing approval) and its category.
--  * workflow.approval_level: each level's decision, its own insert-only row (module_grants.sql); a decided level is never updated.
-- =====================================================================

-- WFL-006: amount bands per approval type and category. A band runs from amount_from to the next band's.
CREATE TABLE workflow.cfg_approval_levels (
  id                             uuid NOT NULL DEFAULT gen_random_uuid(),
  tenant_id                      uuid,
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
  approval_type                  varchar(30) NOT NULL,
  approval_category              varchar(30),
  amount_from                    numeric(18,2) NOT NULL,
  levels                         integer NOT NULL,
  CONSTRAINT cfg_approval_levels_pk PRIMARY KEY (id),
  CONSTRAINT cfg_approval_levels_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_approval_levels_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_approval_levels_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_approval_levels_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_approval_levels_amount CHECK (amount_from >= 0),
  CONSTRAINT cfg_approval_levels_ck1 CHECK (levels BETWEEN 1 AND 5),
  CONSTRAINT cfg_approval_levels_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_approval_levels_lookup ON workflow.cfg_approval_levels (tenant_id, code, effective_from);

ALTER TABLE workflow.cfg_approval_levels ENABLE ROW LEVEL SECURITY;
ALTER TABLE workflow.cfg_approval_levels FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON workflow.cfg_approval_levels FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON workflow.cfg_approval_levels FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON workflow.cfg_approval_levels FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON workflow.cfg_approval_levels FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON workflow.cfg_approval_levels TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON workflow.cfg_approval_levels
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE workflow.cfg_approval_levels IS 'Approval levels. CFG, scope T, Tier 1. How many levels, each decided by a different person, an approval of a type (and category) needs from an amount in the tenant''s base currency (WFL-006, CLM-007); one level when no band is in force. Module: Workflow and Case Management; sub-module: Delegated authority. Proposed owner role: TENANT_ADMIN. Provenance: A-001 design note (g); OQ-232.';
COMMENT ON COLUMN workflow.cfg_approval_levels.approval_type IS 'approval_type: Ref Approval type. Sample: CLAIM_SETTLEMENT';
COMMENT ON COLUMN workflow.cfg_approval_levels.approval_category IS 'approval_category: the claims approval category (claims.ref_claim_approval_categories) the band is for; empty for any approval of the type without a band of its own category. Sample: CASH_IN_LIEU';
COMMENT ON COLUMN workflow.cfg_approval_levels.amount_from IS 'amount_from: the band starts at this amount, in the tenant''s base currency, and runs to the next band''s. Sample: 100000.00';
COMMENT ON COLUMN workflow.cfg_approval_levels.levels IS 'levels: how many levels, 1 to 5, each decided by a different person from the maker and earlier levels. Sample: 2';

-- CLM-007: what a claims approval is for.
CREATE TABLE claims.ref_claim_approval_categories (
  id                             uuid NOT NULL DEFAULT gen_random_uuid(),
  tenant_id                      uuid,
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
  category_code                  varchar(30) NOT NULL,
  name                           varchar(200) NOT NULL,
  CONSTRAINT ref_claim_approval_categories_pk PRIMARY KEY (id),
  CONSTRAINT ref_claim_approval_categories_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT ref_claim_approval_categories_stat CHECK (record_status IN ('DRAFT', 'PENDING_APPROVAL', 'APPROVED', 'ACTIVE', 'DEPRECATED', 'RETIRED')),
  CONSTRAINT ref_claim_approval_categories_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT ref_claim_approval_categories_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT ref_claim_approval_categories_ck1 CHECK (category_code ~ '^[A-Z][A-Z0-9_]*$'),
  CONSTRAINT ref_claim_approval_categories_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'ACTIVE'))
);
CREATE INDEX ref_claim_approval_categories_lookup ON claims.ref_claim_approval_categories (tenant_id, code, effective_from);
ALTER TABLE claims.ref_claim_approval_categories ENABLE ROW LEVEL SECURITY;
ALTER TABLE claims.ref_claim_approval_categories FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON claims.ref_claim_approval_categories FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON claims.ref_claim_approval_categories FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON claims.ref_claim_approval_categories FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON claims.ref_claim_approval_categories FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON claims.ref_claim_approval_categories TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON claims.ref_claim_approval_categories
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE claims.ref_claim_approval_categories IS 'Claim approval categories. REF, scope GT, Tier 2. What a claims approval is for, so approval levels can differ by category (CLM-007). A tenant''s own row wins over a global one with the same category code. Module: Shared Claims Framework; sub-module: Claim approvals. Proposed owner role: CLAIMS_MANAGER. Provenance: A-001 design note (g); OQ-232.';
COMMENT ON COLUMN claims.ref_claim_approval_categories.category_code IS 'category_code: the category, upper case. Sample: CASH_IN_LIEU';

INSERT INTO claims.ref_claim_approval_categories (tenant_id, code, version, effective_from, record_status, created_by, change_reason, category_code, name) VALUES
  (NULL, 'REPAIR_AUTHORISATION', 1, DATE '2026-01-01', 'ACTIVE', 'V0170', 'CLM-007', 'REPAIR_AUTHORISATION', 'Repair authorisation'),
  (NULL, 'CASH_IN_LIEU', 1, DATE '2026-01-01', 'ACTIVE', 'V0170', 'CLM-007', 'CASH_IN_LIEU', 'Cash in lieu'),
  (NULL, 'TOTAL_LOSS_DISCHARGE', 1, DATE '2026-01-01', 'ACTIVE', 'V0170', 'CLM-007', 'TOTAL_LOSS_DISCHARGE', 'Total-loss discharge');

-- WFL-006: the levels an approval needs, fixed when it is requested; every existing approval has one. CLM-007: its category.
ALTER TABLE workflow.approval
  ADD COLUMN required_levels integer NOT NULL DEFAULT 1,
  ADD COLUMN category varchar(30),
  ADD CONSTRAINT ck_approval_required_levels CHECK (required_levels BETWEEN 1 AND 5);
COMMENT ON COLUMN workflow.approval.required_levels IS 'How many levels must approve it, each a different person (WFL-006), from workflow.cfg_approval_levels when it was requested; 1 before V0170.';
COMMENT ON COLUMN workflow.approval.category IS 'The claims approval category it carries (CLM-007; claims.ref_claim_approval_categories), or null.';

-- WFL-006, WFL-007: each level's decision, insert-only. The approval's own checker and decision stay the final one's.
CREATE TABLE workflow.approval_level (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  approval_id                uuid NOT NULL,
  level                      integer NOT NULL,
  checker_id                 uuid NOT NULL,
  decision                   varchar(10) NOT NULL,
  reason                     text,
  decided_at                 timestamptz NOT NULL,
  CONSTRAINT pk_approval_level PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_approval_level_approval_id FOREIGN KEY (tenant_id, approval_id) REFERENCES workflow.approval (tenant_id, id),
  CONSTRAINT uq_approval_level_level UNIQUE (tenant_id, approval_id, level),
  CONSTRAINT uq_approval_level_checker UNIQUE (tenant_id, approval_id, checker_id),
  CONSTRAINT ck_approval_level_level CHECK (level BETWEEN 1 AND 5),
  CONSTRAINT ck_approval_level_decision CHECK (decision IN ('APPROVED', 'REJECTED'))
);
ALTER TABLE workflow.approval_level ENABLE ROW LEVEL SECURITY;
ALTER TABLE workflow.approval_level FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON workflow.approval_level
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE workflow.approval_level IS 'One level''s decision on an approval (WFL-006, WFL-007): the level, its checker (a different person from the maker and every earlier level), APPROVED or REJECTED, the reason and when; insert-only. An approval decided before V0170 has none. Module: Workflow. Provenance: A-001 design note (g); OQ-232.';
