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
-- V0169: reinsurance participants, slice 1 of the reinsurance extensions (A-001 design note (h) step 6; REI-004; OQ-231). A treaty's share is split
-- across its participating reinsurers by percentage, totalling exactly 100%, and what a cession cedes and a recovery recovers is calculated per
-- participant.
--  * The participants are the treaty version's own list, already in reinsurance.cfg_treaty_definitions.participants ([{"reinsurer","share"}], the lead
--    first). Reinsurance now checks it when a version is drafted (shares above 0, at most 100, four decimals, each reinsurer once, total exactly 100).
--  * Each part is recorded beside its cession or recovery, insert-only (module_grants.sql), as the cession itself is never changed (REI-002).
--  * Nothing existing changes: cessions and recoveries calculated before this have no parts, and none are made up for them, since they weren't
--    calculated per participant (OQ-231 item 1.4). A treaty with one reinsurer at 100% cedes and recovers the same amounts, all of them to it.
-- =====================================================================

-- REI-004: a participant's part of a cession: its share and what it takes of the ceded sum insured and premium, which the parts total exactly.
CREATE TABLE reinsurance.cession_participant (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  cession_id                 uuid NOT NULL,
  sequence                   integer NOT NULL,
  reinsurer                  varchar(80) NOT NULL,
  share_pct                  numeric(7,4) NOT NULL,
  ceded_sum_insured          numeric(20,2) NOT NULL,
  ceded_premium              numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  CONSTRAINT pk_cession_participant PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_cession_participant_cession_id FOREIGN KEY (tenant_id, cession_id) REFERENCES reinsurance.cession (tenant_id, id),
  CONSTRAINT uq_cession_participant_sequence UNIQUE (tenant_id, cession_id, sequence),
  CONSTRAINT uq_cession_participant_reinsurer UNIQUE (tenant_id, cession_id, reinsurer),
  CONSTRAINT ck_cession_participant_sequence CHECK (sequence >= 1),
  CONSTRAINT ck_cession_participant_share CHECK (share_pct > 0 AND share_pct <= 100),
  CONSTRAINT ck_cession_participant_amounts CHECK (ceded_sum_insured >= 0 AND ceded_premium >= 0)
);
-- Later slices read a participant's cessions (REI-016 statements, REI-021 portal).
CREATE INDEX ix_cession_participant_reinsurer ON reinsurance.cession_participant (tenant_id, reinsurer);
ALTER TABLE reinsurance.cession_participant ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.cession_participant FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.cession_participant
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.cession_participant IS 'A participating reinsurer''s part of a cession (REI-004): its share and what it takes of the ceded amounts, which the parts total exactly; insert-only. A cession calculated before V0169 has none. Module: Reinsurance. Provenance: A-001 design note (h); OQ-231.';
COMMENT ON COLUMN reinsurance.cession_participant.sequence IS 'sequence: the participant''s place in the treaty version''s list, from 1; 1 is the lead.';
COMMENT ON COLUMN reinsurance.cession_participant.reinsurer IS 'reinsurer: the treaty participant''s reinsurer code (mst_reinsurer_register), or a facultative arrangement''s reinsurer. Sample: RE-1';
COMMENT ON COLUMN reinsurance.cession_participant.share_pct IS 'share_pct: the participant''s share of the treaty in per cent, to four decimals (OQ-231 item 1.2). Sample: 60.0000';

-- REI-004: a participant's part of a recovery: its share and what is recoverable from it, which the parts total exactly.
CREATE TABLE reinsurance.recovery_participant (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  recovery_id                uuid NOT NULL,
  sequence                   integer NOT NULL,
  reinsurer                  varchar(80) NOT NULL,
  share_pct                  numeric(7,4) NOT NULL,
  recoverable                numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  CONSTRAINT pk_recovery_participant PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_recovery_participant_recovery_id FOREIGN KEY (tenant_id, recovery_id) REFERENCES reinsurance.recovery (tenant_id, id),
  CONSTRAINT uq_recovery_participant_sequence UNIQUE (tenant_id, recovery_id, sequence),
  CONSTRAINT uq_recovery_participant_reinsurer UNIQUE (tenant_id, recovery_id, reinsurer),
  CONSTRAINT ck_recovery_participant_sequence CHECK (sequence >= 1),
  CONSTRAINT ck_recovery_participant_share CHECK (share_pct > 0 AND share_pct <= 100),
  CONSTRAINT ck_recovery_participant_amount CHECK (recoverable >= 0)
);
CREATE INDEX ix_recovery_participant_reinsurer ON reinsurance.recovery_participant (tenant_id, reinsurer);
ALTER TABLE reinsurance.recovery_participant ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.recovery_participant FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.recovery_participant
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.recovery_participant IS 'A participating reinsurer''s part of a recovery (REI-004): its share and what is recoverable from it, which the parts total exactly; insert-only. A recovery identified before V0169 has none. Module: Reinsurance. Provenance: A-001 design note (h); OQ-231.';
COMMENT ON COLUMN reinsurance.recovery_participant.sequence IS 'sequence: the participant''s place in the list the recovery was split by, from 1; 1 is the lead.';
COMMENT ON COLUMN reinsurance.recovery_participant.share_pct IS 'share_pct: the participant''s share in per cent, to four decimals (OQ-231 item 1.2). Sample: 60.0000';
-- Grants: db/roles/module_grants.sql gives insys_reinsurance its schema's tables, these two insert-only.
