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
-- V0183: reinstatements and indexation, slice 3 of the reinsurance extensions (A-001 design note (h) step 6; REI-007, REI-008, REI-009; OQ-231;
-- Ade's decisions record of 2 January 2027, Reinsurance slice 3; OQ-248).
--  * reinsurance.cfg_treaty_layers: each layer's reinstatement terms (the number, or unlimited; a rate per reinstatement as a percentage of the layer's
--    premium; pro rata as to time) and the layer's premium. Empty until the tenant states them: there is no platform default (A-3), and an excess of
--    loss layer without them is parked as configuration when it would recover (ADR-022).
--  * reinsurance.cfg_treaty_definitions: the treaty's stability (indexation) clause: the index it follows and its franchise percentage. A treaty that
--    names no index has no stability clause.
--  * reinsurance.cfg_treaty_index_values: the tenant's index values (index code, date, value), entered by the tenant, with no external feed.
--    Tier 1, maker-checker through the static data lifecycle.
--  * reinsurance.xl_claim.last_paid_on: the date a claim was last paid, the settlement date of the stability clause.
--  * reinsurance.reinstatement_premium (insert-only): the reinstatement premium due when a recovery uses a layer's cover, per reinstatement, for the
--    technical accounts of slice 4 (REI-011, REI-023) to bill.
-- =====================================================================

-- REI-008: a layer's reinstatement terms and its premium. No platform default (A-3): empty until stated.
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN reinstatements integer;
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN reinstatements_unlimited boolean;
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN reinstatement_rates jsonb;
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN reinstatement_pro_rata_time boolean;
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN premium numeric(18,2);
ALTER TABLE reinsurance.cfg_treaty_layers ADD CONSTRAINT cfg_treaty_layers_ck3 CHECK (reinstatements BETWEEN 0 AND 100);
ALTER TABLE reinsurance.cfg_treaty_layers ADD CONSTRAINT cfg_treaty_layers_premium CHECK (premium IS NULL OR premium >= 0);
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.reinstatements IS 'reinstatements: how many times the layer''s cover is reinstated after a recovery uses it (REI-008); empty when unlimited. Required, with reinstatements_unlimited, for the layer to recover; no default. Sample: 2';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.reinstatements_unlimited IS 'reinstatements_unlimited: the cover is reinstated without limit of number (REI-008). Required for the layer to recover; no default. Sample: false';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.reinstatement_rates IS 'reinstatement_rates: the rate of each reinstatement in order, in per cent of the layer''s premium, for example [100, 50]: one per reinstatement, or for unlimited reinstatements at least one, the last applying to every later reinstatement. Sample: [100, 50]';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.reinstatement_pro_rata_time IS 'reinstatement_pro_rata_time: reinstatement premium is also pro rata as to time, from the loss date to the end of the treaty period (REI-008); pro rata as to amount always applies. Required when the layer has reinstatements; no default. Sample: true';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.premium IS 'premium: the layer''s premium for the treaty period, in the layer''s currency, on which reinstatement premium is calculated. Required when the layer has reinstatements; no default. Sample: 250000.00';

-- REI-007: the treaty's stability clause. A treaty that names no index has none.
ALTER TABLE reinsurance.cfg_treaty_definitions ADD COLUMN index_code varchar(15);
ALTER TABLE reinsurance.cfg_treaty_definitions ADD COLUMN index_franchise_pct numeric(7,4);
ALTER TABLE reinsurance.cfg_treaty_definitions ADD CONSTRAINT cfg_treaty_definitions_franchise CHECK (index_franchise_pct IS NULL OR index_franchise_pct BETWEEN 0 AND 100);
COMMENT ON COLUMN reinsurance.cfg_treaty_definitions.index_code IS 'index_code: the index of the treaty''s stability clause (cfg_treaty_index_values.index_code); empty when the treaty has none (REI-007). Sample: CPI';
COMMENT ON COLUMN reinsurance.cfg_treaty_definitions.index_franchise_pct IS 'index_franchise_pct: how far, in per cent, the index may move from its value on the first day of the treaty period before the layers'' retention and limit are adjusted (REI-007). Required when an index is named; no default. Sample: 10.0000';

-- REI-007: the tenant's index values, entered by the tenant.
CREATE TABLE reinsurance.cfg_treaty_index_values (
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
  index_code                     varchar(15) NOT NULL,
  value_date                     date NOT NULL,
  index_value                    numeric(18,6) NOT NULL,
  CONSTRAINT cfg_treaty_index_values_pk PRIMARY KEY (id),
  CONSTRAINT cfg_treaty_index_values_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_treaty_index_values_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_treaty_index_values_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_treaty_index_values_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_treaty_index_values_value CHECK (index_value > 0),
  CONSTRAINT cfg_treaty_index_values_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_treaty_index_values_lookup ON reinsurance.cfg_treaty_index_values (tenant_id, code, effective_from);
CREATE INDEX cfg_treaty_index_values_index ON reinsurance.cfg_treaty_index_values (tenant_id, index_code, value_date);
ALTER TABLE reinsurance.cfg_treaty_index_values ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.cfg_treaty_index_values FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON reinsurance.cfg_treaty_index_values FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON reinsurance.cfg_treaty_index_values FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON reinsurance.cfg_treaty_index_values FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON reinsurance.cfg_treaty_index_values FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON reinsurance.cfg_treaty_index_values TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON reinsurance.cfg_treaty_index_values
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE reinsurance.cfg_treaty_index_values IS 'Treaty index values. CFG, scope T, Tier 1. The values of the indices that treaties'' stability clauses follow (REI-007), entered by the tenant: an index code, the date of the value, and the value. The value on a date is the latest dated on or before it. Module: Reinsurance; sub-module: Treaty administration. Proposed owner role: ACT. Provenance: A-001 design note (h); OQ-231 slice 3; Ade''s decisions record of 2 January 2027.';
COMMENT ON COLUMN reinsurance.cfg_treaty_index_values.index_code IS 'index_code: the index the value is of, as a treaty names it (cfg_treaty_definitions.index_code). Sample: CPI';
COMMENT ON COLUMN reinsurance.cfg_treaty_index_values.value_date IS 'value_date: the date the value is for; it applies from that date until the next value of the index. Sample: 2027-01-01';
COMMENT ON COLUMN reinsurance.cfg_treaty_index_values.index_value IS 'index_value: the index''s value on the date, above 0. Sample: 112.400000';

-- REI-007: the settlement date of the stability clause, from the claim modules' payment events. Empty for a claim last paid before V0183.
ALTER TABLE reinsurance.xl_claim ADD COLUMN last_paid_on date;
COMMENT ON COLUMN reinsurance.xl_claim.last_paid_on IS 'last_paid_on: the date the claim was last paid, from its payment events; empty for a claim last paid before V0183, whose loss date is then used (OQ-248).';

-- REI-008: the reinstatement premium due when a recovery uses a layer's cover, one row per reinstatement it uses; insert-only.
CREATE TABLE reinsurance.reinstatement_premium (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  recovery_id                uuid NOT NULL,
  layer_recovery_id          uuid NOT NULL,
  treaty_code                varchar(15) NOT NULL,
  treaty_version             integer NOT NULL,
  layer_code                 varchar(120) NOT NULL,
  layer_no                   integer NOT NULL,
  occurrence_key             varchar(40) NOT NULL,
  reinstatement_no           integer NOT NULL,
  amount_reinstated          numeric(18,2) NOT NULL,
  occurrence_limit           numeric(18,2) NOT NULL,
  rate_pct                   numeric(9,4) NOT NULL,
  layer_premium              numeric(18,2) NOT NULL,
  pro_rata_time              boolean NOT NULL,
  loss_date                  date NOT NULL,
  days_remaining             integer NOT NULL,
  days_in_period             integer NOT NULL,
  premium                    numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  CONSTRAINT pk_reinstatement_premium PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_reinstatement_premium_recovery_id FOREIGN KEY (tenant_id, recovery_id) REFERENCES reinsurance.recovery (tenant_id, id),
  CONSTRAINT fk_reinstatement_premium_layer_recovery_id FOREIGN KEY (tenant_id, layer_recovery_id) REFERENCES reinsurance.layer_recovery (tenant_id, id),
  CONSTRAINT uq_reinstatement_premium_line UNIQUE (tenant_id, recovery_id, layer_recovery_id, reinstatement_no),
  CONSTRAINT ck_reinstatement_premium_amounts CHECK (reinstatement_no >= 1 AND amount_reinstated > 0 AND occurrence_limit > 0 AND rate_pct >= 0
    AND layer_premium >= 0 AND premium >= 0 AND days_remaining BETWEEN 0 AND days_in_period AND days_in_period > 0)
);
CREATE INDEX ix_reinstatement_premium_layer ON reinsurance.reinstatement_premium (tenant_id, treaty_code, treaty_version, layer_code);
ALTER TABLE reinsurance.reinstatement_premium ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.reinstatement_premium FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.reinstatement_premium
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.reinstatement_premium IS 'The reinstatement premium due when an excess of loss recovery uses a layer''s cover (REI-008), one row per reinstatement it uses: the amount reinstated, at that reinstatement''s rate of the layer''s premium, pro rata as to amount (the amount over the limit per occurrence) and, when the layer says so, as to time (the days from the loss date to the end of the treaty period over the period''s days). Insert-only; billed through the technical accounts of slice 4 (REI-011, REI-023). Module: Reinsurance. Provenance: A-001 design note (h); OQ-231 slice 3.';
-- Grants: db/roles/module_grants.sql gives insys_reinsurance its schema's tables, reinstatement_premium insert-only.
