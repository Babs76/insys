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
-- V0189: co-insurance slice 3, claims (GEN-011; A-001 design note (c); Ade's decisions record of 2 January 2027, row "228 slice 3"; OQ-228 slice 3,
-- OQ-253).
--  * billing.co_insurer_claim_share: a General claim on a co-insured policy is kept at 100%, and each co-insurer's share of what it paid and recovered
--    is recorded here by the arrangement version in effect on the loss date. When the tenant leads, each follower owes its share of each claim payment
--    (RECEIVABLE, CLAIM_PAYMENT, invoiced to the follower: the entry carries the invoice) less its share of each recovery (RECEIVABLE, RECOVERY).
--    When the tenant follows, it owes the lead its own share of each payment (PAYABLE, CLAIM_PAYMENT) less its own share of each recovery (PAYABLE,
--    RECOVERY). Insert-only (module_grants.sql), as posted financial records (FIN-002): a correction is an entry of its own.
--  Claims on a policy without an arrangement record nothing here, so they behave as before (GEN-014).
-- =====================================================================

-- GEN-011: an entry of a co-insurer's share of a claim. amount is signed: a claim payment's share is owed (positive), a recovery's share is taken off it.
CREATE TABLE billing.co_insurer_claim_share (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  co_insurer_party_id        uuid NOT NULL,
  direction                  varchar(12) NOT NULL,
  entry_type                 varchar(15) NOT NULL,
  source_domain              varchar(10) NOT NULL,
  policy_ref                 uuid NOT NULL,
  claim_ref                  uuid NOT NULL,
  claim_number               varchar(25) NOT NULL,
  loss_date                  date NOT NULL,
  source_id                  uuid NOT NULL,
  share_pct                  numeric(7,4) NOT NULL,
  amount_at_100              numeric(18,2) NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  entry_date                 date NOT NULL,
  invoice_id                 uuid,
  product_code               varchar(15),
  org_node_code              varchar(15),
  CONSTRAINT pk_co_insurer_claim_share PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_co_insurer_claim_share_invoice FOREIGN KEY (tenant_id, invoice_id) REFERENCES billing.invoice (tenant_id, id),
  CONSTRAINT uq_co_insurer_claim_share_source UNIQUE (tenant_id, entry_type, source_id, co_insurer_party_id),
  CONSTRAINT ck_co_insurer_claim_share_direction CHECK (direction IN ('RECEIVABLE', 'PAYABLE')),
  CONSTRAINT ck_co_insurer_claim_share_type CHECK (entry_type IN ('CLAIM_PAYMENT', 'RECOVERY')),
  CONSTRAINT ck_co_insurer_claim_share_domain CHECK (source_domain = 'GENERAL'),
  CONSTRAINT ck_co_insurer_claim_share_share CHECK (share_pct > 0 AND share_pct < 100),
  CONSTRAINT ck_co_insurer_claim_share_amount CHECK (amount_at_100 > 0
    AND ((entry_type = 'CLAIM_PAYMENT' AND amount > 0) OR (entry_type = 'RECOVERY' AND amount < 0)) AND abs(amount) <= amount_at_100),
  -- A follower's share of a claim payment is invoiced to it; nothing else carries an invoice.
  CONSTRAINT ck_co_insurer_claim_share_invoice CHECK ((invoice_id IS NOT NULL) = (direction = 'RECEIVABLE' AND entry_type = 'CLAIM_PAYMENT'))
);
-- The statements (GEN-013, slice 5) read a co-insurer's entries; a claim's are read on the claim.
CREATE INDEX ix_co_insurer_claim_share_party ON billing.co_insurer_claim_share (tenant_id, co_insurer_party_id, entry_date);
CREATE INDEX ix_co_insurer_claim_share_claim ON billing.co_insurer_claim_share (tenant_id, claim_ref);
ALTER TABLE billing.co_insurer_claim_share ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.co_insurer_claim_share FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.co_insurer_claim_share
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE billing.co_insurer_claim_share IS 'GEN-011 (OQ-228 slice 3, OQ-253): a co-insurer''s share of a General claim on a co-insured policy, by the arrangement in effect on the loss date. RECEIVABLE when the tenant leads: a follower''s share of a claim payment (invoiced to it) or of a recovery (taken off). PAYABLE when it follows: the tenant''s own share owed to the lead. What is owed is the sum of the amounts. Insert-only. Module: Billing. Provenance: A-001 design note (c).';
COMMENT ON COLUMN billing.co_insurer_claim_share.co_insurer_party_id IS 'co_insurer_party_id: the follower that owes its share (RECEIVABLE), or the lead the tenant owes its own share (PAYABLE); a party holding Party''s CO_INSURER role when the arrangement named it';
COMMENT ON COLUMN billing.co_insurer_claim_share.source_id IS 'source_id: what caused the entry: the claim payment (claims.claim_financial_movement) or the recovery (general.recovery_case)';
COMMENT ON COLUMN billing.co_insurer_claim_share.share_pct IS 'share_pct: the co-insurer''s share (RECEIVABLE) or the tenant''s own (PAYABLE) in per cent, by the arrangement in effect on the loss date. Sample: 25.0000';
COMMENT ON COLUMN billing.co_insurer_claim_share.amount_at_100 IS 'amount_at_100: the claim payment (gross) or the recovery at 100%';
COMMENT ON COLUMN billing.co_insurer_claim_share.amount IS 'amount: the share of amount_at_100, to the cent, half away from zero (OQ-242 item 3); positive for a claim payment, negative for a recovery';
COMMENT ON COLUMN billing.co_insurer_claim_share.invoice_id IS 'invoice_id: the invoice to the follower for its share of a claim payment (source domain GEN_COINS, numbered as every invoice, X5); null on every other entry';
-- Grants: db/roles/module_grants.sql gives insys_billing its schema's tables, this one insert-only.
