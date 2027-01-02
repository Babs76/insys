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
-- V0179: excess of loss layers, occurrences and the net loss, slice 2 of the reinsurance extensions (A-001 design note (h) step 6; REI-005, REI-006,
-- REI-009, REI-010; OQ-231; Ade's decisions record of 2 January 2027, Reinsurance slice 2).
--  * reinsurance.cfg_treaty_layers: a treaty version's layers, each with its retention and limit per occurrence, an annual aggregate limit and an
--    aggregate deductible. Tier 1, maker-checker through the static data lifecycle.
--  * reinsurance.cfg_treaty_definitions: the treaty's net loss flags. Empty until the tenant states them: there is no platform default (A-3), and an
--    excess of loss treaty without them, or without layers, is parked as configuration when it would recover (ADR-022).
--  * general.mst_catastrophe_event_register: the event's name. The register is the tenant's static data of events (name, peril, start and end dates);
--    a General claim's cat_event_code names its event, and claims sharing an event code are one occurrence.
--  * reinsurance.xl_claim: what Reinsurance knows of each settled claim's loss, from General's and Life's events only (never their schemas).
--  * reinsurance.layer_recovery: what each occurrence recovers from each layer, recalculated when any of its claims' figures change.
--  * reinsurance.recovery.occurrence_key, and reinsurance.recovery_layer (insert-only): which occurrence and layers an excess of loss recovery is for.
-- =====================================================================

-- REI-005, REI-006: a treaty version's layers. Each layer applies to the occurrence's ultimate net loss on its own: what exceeds its retention, at most
-- its limit, then its aggregate deductible and annual aggregate limit over the treaty period.
CREATE TABLE reinsurance.cfg_treaty_layers (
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
  treaty                         varchar(15) NOT NULL,
  treaty_version                 integer NOT NULL,
  layer_no                       integer NOT NULL,
  retention                      numeric(18,2) NOT NULL,
  occurrence_limit               numeric(18,2) NOT NULL,
  aggregate_limit                numeric(18,2),
  aggregate_deductible           numeric(18,2) NOT NULL,
  currency                       char(3) NOT NULL,
  CONSTRAINT cfg_treaty_layers_pk PRIMARY KEY (id),
  CONSTRAINT cfg_treaty_layers_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_treaty_layers_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_treaty_layers_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_treaty_layers_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_treaty_layers_ck1 CHECK (treaty_version BETWEEN 1 AND 100000),
  CONSTRAINT cfg_treaty_layers_ck2 CHECK (layer_no BETWEEN 1 AND 20),
  CONSTRAINT cfg_treaty_layers_amounts CHECK (retention >= 0 AND occurrence_limit > 0 AND aggregate_deductible >= 0 AND (aggregate_limit IS NULL OR aggregate_limit > 0)),
  CONSTRAINT cfg_treaty_layers_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_treaty_layers_lookup ON reinsurance.cfg_treaty_layers (tenant_id, code, effective_from);
CREATE INDEX cfg_treaty_layers_treaty ON reinsurance.cfg_treaty_layers (tenant_id, treaty, treaty_version);
ALTER TABLE reinsurance.cfg_treaty_layers ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.cfg_treaty_layers FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON reinsurance.cfg_treaty_layers FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON reinsurance.cfg_treaty_layers FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON reinsurance.cfg_treaty_layers FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON reinsurance.cfg_treaty_layers FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON reinsurance.cfg_treaty_layers TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON reinsurance.cfg_treaty_layers
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE reinsurance.cfg_treaty_layers IS 'Treaty layers. CFG, scope T, Tier 1. An excess of loss treaty version''s layers (REI-005, REI-006): each applies to an occurrence''s ultimate net loss, what exceeds its retention up to its limit per occurrence, then its aggregate deductible and annual aggregate limit over the treaty period. A treaty version without layers in force doesn''t recover (parked as configuration). Module: Reinsurance; sub-module: Treaty administration. Proposed owner role: ACT. Provenance: A-001 design note (h); OQ-231 slice 2; Ade''s decisions record of 2 January 2027.';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.treaty IS 'treaty: Ref Treaty, the treaty code (cfg_treaty_definitions.treaty_code) the layer belongs to. Sample: XL-PROP-2027';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.treaty_version IS 'treaty_version: the treaty version the layer belongs to; a new treaty version needs its own layers. Sample: 1';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.layer_no IS 'layer_no: the layer''s place in the programme, from 1 (the lowest). Sample: 1';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.retention IS 'retention: per occurrence, in the layer''s currency: the layer pays what the ultimate net loss exceeds it by. Sample: 1000000.00';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.occurrence_limit IS 'occurrence_limit: the most the layer pays for one occurrence. Sample: 4000000.00';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.aggregate_limit IS 'aggregate_limit: the most the layer pays over the treaty period, all occurrences together; empty when the treaty sets no annual aggregate limit. Sample: 8000000.00';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.aggregate_deductible IS 'aggregate_deductible: what the tenant keeps of the layer''s losses over the treaty period before the layer pays; 0 when the treaty sets none. Sample: 0.00';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.currency IS 'currency: Ref Currency, of the retention, limits and deductible; a claim in another currency isn''t recovered from the layer until exchange rates apply. Sample: ZAR';

-- REI-010: the treaty's net loss definition. No platform default (A-3): empty until stated.
ALTER TABLE reinsurance.cfg_treaty_definitions ADD COLUMN deduct_facultative boolean;
ALTER TABLE reinsurance.cfg_treaty_definitions ADD COLUMN deduct_salvage_subrogation boolean;
ALTER TABLE reinsurance.cfg_treaty_definitions ADD COLUMN include_loss_adjustment_expenses boolean;
COMMENT ON COLUMN reinsurance.cfg_treaty_definitions.deduct_facultative IS 'deduct_facultative: the net loss is net of facultative recoveries on the claim (REI-010). Required for an excess of loss treaty to recover; no default. Sample: true';
COMMENT ON COLUMN reinsurance.cfg_treaty_definitions.deduct_salvage_subrogation IS 'deduct_salvage_subrogation: the net loss is net of salvage and subrogation recovered on the claim (REI-010). Required for an excess of loss treaty to recover; no default. Sample: true';
COMMENT ON COLUMN reinsurance.cfg_treaty_definitions.include_loss_adjustment_expenses IS 'include_loss_adjustment_expenses: the net loss includes what the claim paid under expense reserve types (REI-010). Required for an excess of loss treaty to recover; no default. Co-insurers'' shares are always deducted. Sample: false';

-- The tenant's static data of events (Ade's decisions record of 2 January 2027): the event's name.
ALTER TABLE general.mst_catastrophe_event_register ADD COLUMN name varchar(200);
COMMENT ON COLUMN general.mst_catastrophe_event_register.name IS 'name: the event''s name. Claims naming the event''s code are one occurrence for excess of loss reinsurance (REI-005). Sample: November hailstorm';

-- REI-010: what Reinsurance knows of a claim's loss, from the claim modules' events: paid, expenses, salvage and subrogation, and its event.
CREATE TABLE reinsurance.xl_claim (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  source_domain              varchar(10) NOT NULL,
  claim_id                   uuid NOT NULL,
  claim_number               varchar(25) NOT NULL,
  policy_ref                 uuid,
  product_code               varchar(15),
  loss_date                  date,
  event_code                 varchar(15),
  currency                   char(3),
  indemnity_paid             numeric(18,2) NOT NULL,
  expenses_paid              numeric(18,2) NOT NULL,
  salvage_recovered          numeric(18,2) NOT NULL,
  CONSTRAINT pk_xl_claim PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_xl_claim_claim UNIQUE (tenant_id, claim_id),
  CONSTRAINT ck_xl_claim_domain CHECK (source_domain IN ('GENERAL', 'LIFE', 'HEALTH')),
  CONSTRAINT ck_xl_claim_amounts CHECK (indemnity_paid >= 0 AND expenses_paid >= 0 AND salvage_recovered >= 0)
);
CREATE INDEX ix_xl_claim_event ON reinsurance.xl_claim (tenant_id, event_code);
ALTER TABLE reinsurance.xl_claim ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.xl_claim FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.xl_claim
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.xl_claim IS 'A claim''s loss as excess of loss reinsurance sees it (REI-010): what it paid as indemnity and under expense reserve types, the salvage and subrogation recovered, its loss date and its event code, from the claim modules'' events. A claim settled before V0179 has none. Module: Reinsurance. Provenance: A-001 design note (h); OQ-231 slice 2.';
COMMENT ON COLUMN reinsurance.xl_claim.event_code IS 'event_code: the claim''s event (general.mst_catastrophe_event_register), as General last published it; claims sharing one are one occurrence, a claim with none is its own.';

-- REI-005, REI-006, REI-009: what one occurrence recovers from one layer, recalculated when its claims'' figures change.
CREATE TABLE reinsurance.layer_recovery (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  treaty_code                varchar(15) NOT NULL,
  treaty_version             integer NOT NULL,
  layer_code                 varchar(120) NOT NULL,
  layer_no                   integer NOT NULL,
  occurrence_key             varchar(40) NOT NULL,
  event_code                 varchar(15),
  first_loss_date            date NOT NULL,
  currency                   char(3) NOT NULL,
  ultimate_net_loss          numeric(18,2) NOT NULL,
  layer_loss                 numeric(18,2) NOT NULL,
  recoverable                numeric(18,2) NOT NULL,
  identified                 numeric(18,2) NOT NULL,
  basis                      jsonb NOT NULL,
  calculated_at              timestamptz NOT NULL,
  CONSTRAINT pk_layer_recovery PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_layer_recovery_occurrence UNIQUE (tenant_id, treaty_code, treaty_version, layer_code, occurrence_key),
  CONSTRAINT ck_layer_recovery_amounts CHECK (ultimate_net_loss >= 0 AND layer_loss >= 0 AND recoverable >= 0 AND identified >= 0)
);
ALTER TABLE reinsurance.layer_recovery ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.layer_recovery FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.layer_recovery
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.layer_recovery IS 'What one occurrence recovers from one layer of an excess of loss treaty version (REI-005, REI-006, REI-009): its ultimate net loss, the layer''s loss (above the retention, at most the limit), what is recoverable after the aggregate deductible and limit, and what has been identified as recoveries; recalculated when any of its claims'' figures change (REI-010), with the basis it was calculated on. Module: Reinsurance. Provenance: A-001 design note (h); OQ-231 slice 2.';
COMMENT ON COLUMN reinsurance.layer_recovery.occurrence_key IS 'occurrence_key: EVENT:<event code> for the claims sharing an event, CLAIM:<claim number> for a claim with none.';
COMMENT ON COLUMN reinsurance.layer_recovery.basis IS 'basis: each claim of the occurrence and its figures (paid, expenses, salvage and subrogation, facultative recovered, own share, net loss), and the treaty''s net loss flags, as calculated (REI-002).';

-- Which occurrence an excess of loss recovery is for; null for a proportional recovery, and for an excess of loss one identified before V0179.
ALTER TABLE reinsurance.recovery ADD COLUMN occurrence_key varchar(40);
COMMENT ON COLUMN reinsurance.recovery.occurrence_key IS 'The occurrence an excess of loss recovery is for (layer_recovery.occurrence_key); null for a proportional recovery, and for one identified before V0179.';
-- A claim recovers once per proportional treaty, as before; under an excess of loss treaty it may recover again when its occurrence''s recoverable grows.
DROP INDEX reinsurance.uq_recovery_claim_treaty;
CREATE UNIQUE INDEX uq_recovery_claim_treaty ON reinsurance.recovery (tenant_id, claim_number, treaty_code) WHERE occurrence_key IS NULL;

-- REI-005: an excess of loss recovery's part from each layer; insert-only.
CREATE TABLE reinsurance.recovery_layer (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  recovery_id                uuid NOT NULL,
  layer_recovery_id          uuid NOT NULL,
  layer_code                 varchar(120) NOT NULL,
  layer_no                   integer NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  CONSTRAINT pk_recovery_layer PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_recovery_layer_recovery_id FOREIGN KEY (tenant_id, recovery_id) REFERENCES reinsurance.recovery (tenant_id, id),
  CONSTRAINT fk_recovery_layer_layer_recovery_id FOREIGN KEY (tenant_id, layer_recovery_id) REFERENCES reinsurance.layer_recovery (tenant_id, id),
  CONSTRAINT uq_recovery_layer_layer UNIQUE (tenant_id, recovery_id, layer_recovery_id),
  CONSTRAINT ck_recovery_layer_amount CHECK (amount > 0)
);
ALTER TABLE reinsurance.recovery_layer ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.recovery_layer FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.recovery_layer
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.recovery_layer IS 'An excess of loss recovery''s part from each layer of its occurrence (REI-005), which the parts total; insert-only. Module: Reinsurance. Provenance: A-001 design note (h); OQ-231 slice 2.';
-- Grants: db/roles/module_grants.sql gives insys_reinsurance its schema's tables, recovery_layer insert-only.
