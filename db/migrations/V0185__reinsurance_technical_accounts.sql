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
-- V0185: technical accounts, slice 4 of the reinsurance extensions (A-001 design note (h) step 6; REI-011, REI-012, REI-016, REI-023; OQ-231;
-- Ade's decisions record of 2 January 2027, Reinsurance slice 4: debit and credit notes live in Reinsurance as its own technical accounts, posted to
-- Finance through versioned posting rules; subject premium is gross net premium income; OQ-249).
--  * reinsurance.cfg_treaty_layers: each excess of loss layer's minimum and deposit premium (the deposit, the minimum, the adjustable rate on subject
--    premium and the deposit's instalment schedule). Empty until the tenant states them: there is no platform default (A-3).
--  * reinsurance.subject_premium (insert-only): the tenant's own-share gross written premium, its returns, and the premium of facultative reinsurance
--    that inures to an excess of loss treaty's benefit, from General's and Reinsurance's events, by product and the date it was written.
--  * reinsurance.technical_account_line (insert-only): what a treaty's participant is owed or owes, one line per source (ceded premium, deposit and
--    adjustment premium, reinstatement premium, recoveries and recoveries returned), signed: above 0 is due to the reinsurer.
--  * reinsurance.technical_account: a treaty's account with one participant for a period, closed by a second person into a debit or credit note; a
--    closed account is a statement, never changed, and corrected only by its reversal (FIN-002, FIN-003).
--  * reinsurance.technical_account_entry (insert-only): the lines an account holds, fixed when its close is requested.
--  * reinsurance.note_number_counter: the last debit or credit note number given per tenant, note type and year, taken in the transaction that
--    issues the note, as Billing's fiscal documents are numbered (X5, V0177).
-- =====================================================================

-- REI-011, REI-012: a layer's minimum and deposit premium. No platform default (A-3): empty until stated.
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN deposit_premium numeric(18,2);
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN minimum_premium numeric(18,2);
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN adjustable_rate_pct numeric(9,4);
ALTER TABLE reinsurance.cfg_treaty_layers ADD COLUMN deposit_instalments jsonb;
ALTER TABLE reinsurance.cfg_treaty_layers ADD CONSTRAINT cfg_treaty_layers_mdp CHECK ((deposit_premium IS NULL OR deposit_premium >= 0)
  AND (minimum_premium IS NULL OR minimum_premium >= 0) AND (adjustable_rate_pct IS NULL OR adjustable_rate_pct BETWEEN 0 AND 1000));
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.deposit_premium IS 'deposit_premium: the layer''s deposit premium for the treaty period, in the layer''s currency, charged to the participants by its instalments (REI-011). Required, with the minimum, rate and instalments, for the layer''s premium to be charged; no default. Sample: 120000.00';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.minimum_premium IS 'minimum_premium: the least the layer''s premium is after its adjustment at the end of the treaty period (REI-012). Required with the deposit; no default. Sample: 100000.00';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.adjustable_rate_pct IS 'adjustable_rate_pct: the rate, in per cent of the treaty''s subject premium (gross net premium income), the layer''s premium is adjusted to at the end of the treaty period (REI-012). Required with the deposit; no default. Sample: 1.2500';
COMMENT ON COLUMN reinsurance.cfg_treaty_layers.deposit_instalments IS 'deposit_instalments: the deposit''s instalment schedule, a list of {"dueDate", "pct"} in order of due date, the percentages of the deposit totalling 100 (REI-011). Required with the deposit; no default. Sample: [{"dueDate": "2027-01-01", "pct": 50}, {"dueDate": "2027-07-01", "pct": 50}]';

-- Subject premium (Ade's decisions record of 2 January 2027, Reinsurance slice 4), insert-only.
CREATE TABLE reinsurance.subject_premium (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  source_event_id            uuid NOT NULL,
  kind                       varchar(10) NOT NULL,
  source_domain              varchar(10) NOT NULL,
  policy_ref                 uuid NOT NULL,
  product_code               varchar(15) NOT NULL,
  written_on                 date NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  cession_id                 uuid,
  CONSTRAINT pk_subject_premium PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_subject_premium_source UNIQUE (tenant_id, source_event_id, kind),
  CONSTRAINT ck_subject_premium_kind CHECK (kind IN ('WRITTEN', 'RETURNED', 'INURING')),
  CONSTRAINT ck_subject_premium_amount CHECK (kind = 'INURING' OR amount >= 0)
);
CREATE INDEX ix_subject_premium_product ON reinsurance.subject_premium (tenant_id, product_code, written_on);
ALTER TABLE reinsurance.subject_premium ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.subject_premium FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.subject_premium
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.subject_premium IS 'Subject premium (gross net premium income) as it is written (REI-012; Ade''s decisions record of 2 January 2027): the tenant''s own-share gross written premium of a policy (WRITTEN), its returns (RETURNED), both from General''s events, and the premium ceded to facultative reinsurance that inures to an excess of loss treaty''s benefit (INURING, signed: a recalculation that cedes less is below 0), from Reinsurance''s cessions. Insert-only. Module: Reinsurance. Provenance: A-001 design note (h); OQ-231 slice 4.';
COMMENT ON COLUMN reinsurance.subject_premium.written_on IS 'written_on: the date the premium is written for: the policy''s period start, an endorsement''s or a cancellation''s effective date, or for facultative premium the cession''s period start (the business date it was recalculated on, for a recalculation).';

-- REI-016, REI-023: what a participant is owed or owes under a treaty, insert-only.
CREATE TABLE reinsurance.technical_account_line (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  treaty_code                varchar(15) NOT NULL,
  treaty_version             integer,
  reinsurer                  varchar(80) NOT NULL,
  currency                   char(3) NOT NULL,
  entry_date                 date NOT NULL,
  kind                       varchar(25) NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  source_type                varchar(20) NOT NULL,
  source_id                  uuid NOT NULL,
  item_key                   varchar(60) NOT NULL,
  layer_code                 varchar(120),
  basis                      jsonb,
  CONSTRAINT pk_technical_account_line PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_technical_account_line_source UNIQUE (tenant_id, kind, source_id, reinsurer, item_key),
  CONSTRAINT ck_technical_account_line_kind CHECK (kind IN ('CEDED_PREMIUM', 'DEPOSIT_PREMIUM', 'ADJUSTMENT_PREMIUM', 'REINSTATEMENT_PREMIUM', 'RECOVERY',
    'RECOVERY_RETURNED'))
);
CREATE INDEX ix_technical_account_line_account ON reinsurance.technical_account_line (tenant_id, treaty_code, reinsurer, currency, entry_date);
ALTER TABLE reinsurance.technical_account_line ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.technical_account_line FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.technical_account_line
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.technical_account_line IS 'A line of a treaty''s technical account with one participant (REI-016, REI-023): ceded premium, deposit and adjustment premium, reinstatement premium, recoveries and recoveries returned, each the participant''s own part, signed from the participant''s side: above 0 is due to the reinsurer, below 0 is due from it. Insert-only; a line is in at most one account that stands. Module: Reinsurance. Provenance: A-001 design note (h); OQ-231 slice 4.';
COMMENT ON COLUMN reinsurance.technical_account_line.item_key IS 'item_key: what the line is for within its source, so one source gives each line once: the instalment, the reinstatement, the event, or the adjustment''s number.';

-- A treaty's account with one participant for a period; closed by a second person (SRS-002) into a debit or credit note.
CREATE TABLE reinsurance.technical_account (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  treaty_code                varchar(15) NOT NULL,
  reinsurer                  varchar(80) NOT NULL,
  currency                   char(3) NOT NULL,
  period_code                varchar(7) NOT NULL,
  period_from                date NOT NULL,
  period_to                  date NOT NULL,
  status                     varchar(20) NOT NULL,
  ceded_premium              numeric(18,2) NOT NULL,
  deposit_premium            numeric(18,2) NOT NULL,
  adjustment_premium         numeric(18,2) NOT NULL,
  reinstatement_premium      numeric(18,2) NOT NULL,
  recoveries                 numeric(18,2) NOT NULL,
  recoveries_returned        numeric(18,2) NOT NULL,
  balance                    numeric(18,2) NOT NULL,
  requested_by               uuid NOT NULL,
  requested_at               timestamptz NOT NULL,
  decided_by                 uuid,
  decided_at                 timestamptz,
  note_kind                  varchar(6),
  note_number                varchar(20),
  note_date                  date,
  reversal_reason            varchar(500),
  reversal_requested_by      uuid,
  reversal_requested_at      timestamptz,
  reversed_by                uuid,
  reversed_at                timestamptz,
  reversal_note_number       varchar(20),
  reversal_date              date,
  CONSTRAINT pk_technical_account PRIMARY KEY (tenant_id, id),
  CONSTRAINT ck_technical_account_status CHECK (status IN ('PENDING_CLOSE', 'CLOSED', 'REJECTED', 'REVERSAL_PENDING', 'REVERSED')),
  CONSTRAINT ck_technical_account_note CHECK (note_kind IS NULL OR note_kind IN ('DEBIT', 'CREDIT')),
  CONSTRAINT ck_technical_account_period CHECK (period_to >= period_from),
  CONSTRAINT ck_technical_account_balance CHECK (balance = ceded_premium + deposit_premium + adjustment_premium + reinstatement_premium + recoveries
    + recoveries_returned)
);
-- One account at a time waits for a second person per treaty, participant and currency; a period has one account that stands.
CREATE UNIQUE INDEX uq_technical_account_pending ON reinsurance.technical_account (tenant_id, treaty_code, reinsurer, currency)
  WHERE status IN ('PENDING_CLOSE', 'REVERSAL_PENDING');
CREATE UNIQUE INDEX uq_technical_account_period ON reinsurance.technical_account (tenant_id, treaty_code, reinsurer, currency, period_code)
  WHERE status IN ('PENDING_CLOSE', 'CLOSED', 'REVERSAL_PENDING');
CREATE UNIQUE INDEX uq_technical_account_note ON reinsurance.technical_account (tenant_id, note_number) WHERE note_number IS NOT NULL;
ALTER TABLE reinsurance.technical_account ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.technical_account FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.technical_account
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.technical_account IS 'A treaty''s technical account with one participant for a period (REI-016, REI-023): requested by one person, closed by another into a debit note (the participant owes the tenant) or a credit note (the tenant owes the participant), numbered and posted to Finance. A closed account is a statement: its lines and totals never change, and it is corrected only by its reversal, approved by a second person. Module: Reinsurance. Provenance: A-001 design note (h); OQ-231 slice 4.';

CREATE TABLE reinsurance.technical_account_entry (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  account_id                 uuid NOT NULL,
  line_id                    uuid NOT NULL,
  CONSTRAINT pk_technical_account_entry PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_technical_account_entry UNIQUE (tenant_id, account_id, line_id),
  CONSTRAINT fk_technical_account_entry_account FOREIGN KEY (tenant_id, account_id) REFERENCES reinsurance.technical_account (tenant_id, id),
  CONSTRAINT fk_technical_account_entry_line FOREIGN KEY (tenant_id, line_id) REFERENCES reinsurance.technical_account_line (tenant_id, id)
);
CREATE INDEX ix_technical_account_entry_line ON reinsurance.technical_account_entry (tenant_id, line_id);
ALTER TABLE reinsurance.technical_account_entry ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.technical_account_entry FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.technical_account_entry
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE reinsurance.technical_account_entry IS 'The lines a technical account holds, fixed when its close is requested. Insert-only. A line is free again only when its account''s close is rejected or the closed account is reversed. Module: Reinsurance. Provenance: OQ-231 slice 4.';

-- Debit and credit notes are numbered as Billing's fiscal documents are (X5, V0177): unbroken per tenant, note type and year.
CREATE TABLE reinsurance.note_number_counter (
  tenant_id                  uuid NOT NULL,
  note_type                  varchar(20) NOT NULL,
  year                       integer NOT NULL,
  last_number                bigint NOT NULL,
  CONSTRAINT pk_note_number_counter PRIMARY KEY (tenant_id, note_type, year),
  CONSTRAINT ck_note_number_counter_type CHECK (note_type IN ('DEBIT_NOTE', 'CREDIT_NOTE')),
  CONSTRAINT ck_note_number_counter_year CHECK (year BETWEEN 2000 AND 9999),
  CONSTRAINT ck_note_number_counter_last CHECK (last_number >= 1)
);
COMMENT ON TABLE reinsurance.note_number_counter IS 'The last number given to a reinsurance debit or credit note in the tenant, per note type and year of issue (OQ-249, as X5 numbers Billing''s documents). Written only in the transaction that issues the note; only ever increases by one.';
ALTER TABLE reinsurance.note_number_counter ENABLE ROW LEVEL SECURITY;
ALTER TABLE reinsurance.note_number_counter FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON reinsurance.note_number_counter
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

CREATE FUNCTION reinsurance.guard_note_number_counter() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'reinsurance.note_number_counter is never removed: a number once given is never given again' USING ERRCODE = '42501';
  END IF;
  IF NEW.tenant_id <> OLD.tenant_id OR NEW.note_type <> OLD.note_type OR NEW.year <> OLD.year OR NEW.last_number <> OLD.last_number + 1 THEN
    RAISE EXCEPTION 'reinsurance.note_number_counter only goes up, one number at a time' USING ERRCODE = '42501';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER note_number_counter_guard BEFORE UPDATE OR DELETE ON reinsurance.note_number_counter
  FOR EACH ROW EXECUTE FUNCTION reinsurance.guard_note_number_counter();
-- Grants: db/roles/module_grants.sql gives insys_reinsurance its schema's tables, subject_premium, technical_account_line and technical_account_entry
-- insert-only.
