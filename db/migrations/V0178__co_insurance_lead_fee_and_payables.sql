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
-- V0178: co-insurance slice 2, billing and commission (GEN-010, decision A-1; Ade, 2 January 2027; OQ-228 slice 2, OQ-242).
--  * general.policy_co_insurance: the arrangement's lead fee, a per cent of each follower's share of premium the tenant keeps when it leads
--    (default 0), and, when the tenant follows, whether it pays the intermediary commission on its own share (default no, as the lead normally
--    pays it). A quote's and an endorsement's arrangement (jsonb) carries the same two terms.
--  * billing.co_insurer_payable: when the tenant leads, it bills 100% and owes each follower its share of the premium, less its share of the
--    commission and less the lead fee. Each entry records one movement of one follower's payable, by the document that caused it (an invoice, a
--    credit note, a commission accrual or its clawback). Insert-only (module_grants.sql), as posted financial records (FIN-002).
--  Existing arrangements get no lead fee and no commission on the own share, so their behaviour is unchanged.
-- =====================================================================

ALTER TABLE general.policy_co_insurance
  ADD COLUMN lead_fee_pct            numeric(7,4) NOT NULL DEFAULT 0,
  ADD COLUMN commission_on_own_share boolean NOT NULL DEFAULT false,
  ADD CONSTRAINT ck_policy_co_insurance_lead_fee CHECK (lead_fee_pct >= 0 AND lead_fee_pct < 100 AND (lead_fee_pct = 0 OR own_role = 'LEAD')),
  ADD CONSTRAINT ck_policy_co_insurance_commission CHECK (NOT commission_on_own_share OR own_role = 'FOLLOWER');
COMMENT ON COLUMN general.policy_co_insurance.lead_fee_pct IS 'lead_fee_pct: when the tenant leads, the lead fee in per cent of each follower''s share of premium, deducted from the follower''s payable (GEN-010; Ade, 2 January 2027); 0 otherwise. Sample: 2.5000';
COMMENT ON COLUMN general.policy_co_insurance.commission_on_own_share IS 'commission_on_own_share: when the tenant follows, whether it pays the intermediary commission on its own share (GEN-010; Ade, 2 January 2027); the lead normally pays it, so false by default.';

-- GEN-010: an entry of a follower's payable. amount = premium_share - commission_share - lead_fee, each signed as the entry type says.
CREATE TABLE billing.co_insurer_payable (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  co_insurer_party_id        uuid NOT NULL,
  source_domain              varchar(10) NOT NULL,
  policy_ref                 uuid NOT NULL,
  invoice_id                 uuid NOT NULL,
  entry_type                 varchar(20) NOT NULL,
  source_id                  uuid NOT NULL,
  share_pct                  numeric(7,4) NOT NULL,
  lead_fee_pct               numeric(7,4) NOT NULL,
  premium_share              numeric(18,2) NOT NULL,
  commission_share           numeric(18,2) NOT NULL,
  lead_fee                   numeric(18,2) NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  entry_date                 date NOT NULL,
  product_code               varchar(15),
  org_node_code              varchar(15),
  CONSTRAINT pk_co_insurer_payable PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_co_insurer_payable_invoice FOREIGN KEY (tenant_id, invoice_id) REFERENCES billing.invoice (tenant_id, id),
  CONSTRAINT uq_co_insurer_payable_source UNIQUE (tenant_id, entry_type, source_id, co_insurer_party_id),
  CONSTRAINT ck_co_insurer_payable_type CHECK (entry_type IN ('PREMIUM', 'PREMIUM_CREDIT', 'COMMISSION', 'COMMISSION_CLAWBACK')),
  CONSTRAINT ck_co_insurer_payable_share CHECK (share_pct > 0 AND share_pct < 100 AND lead_fee_pct >= 0 AND lead_fee_pct < 100),
  CONSTRAINT ck_co_insurer_payable_amount CHECK (amount = premium_share - commission_share - lead_fee),
  CONSTRAINT ck_co_insurer_payable_signs CHECK (
    (entry_type = 'PREMIUM' AND premium_share > 0 AND commission_share = 0 AND lead_fee >= 0)
    OR (entry_type = 'PREMIUM_CREDIT' AND premium_share < 0 AND commission_share = 0 AND lead_fee <= 0)
    OR (entry_type = 'COMMISSION' AND premium_share = 0 AND commission_share >= 0 AND lead_fee = 0)
    OR (entry_type = 'COMMISSION_CLAWBACK' AND premium_share = 0 AND commission_share <= 0 AND lead_fee = 0))
);
-- The statements (GEN-013, slice 5) read a co-insurer's entries; the entries of an invoice are read when its credit notes and commission come.
CREATE INDEX ix_co_insurer_payable_party ON billing.co_insurer_payable (tenant_id, co_insurer_party_id, entry_date);
CREATE INDEX ix_co_insurer_payable_invoice ON billing.co_insurer_payable (tenant_id, invoice_id);
ALTER TABLE billing.co_insurer_payable ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.co_insurer_payable FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.co_insurer_payable
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE billing.co_insurer_payable IS 'GEN-010, decision A-1 (OQ-228 slice 2, OQ-242): an entry of what the tenant, leading a co-insured General policy, owes a follower: its share of an invoice''s premium less the lead fee (PREMIUM), of a credit note (PREMIUM_CREDIT), of the commission accrued on the invoice (COMMISSION) or of its clawback (COMMISSION_CLAWBACK). The payable is the sum of the amounts. Insert-only. Module: Billing. Provenance: A-001 design note (c).';
COMMENT ON COLUMN billing.co_insurer_payable.co_insurer_party_id IS 'co_insurer_party_id: the follower, a party holding Party''s CO_INSURER role when the arrangement named it';
COMMENT ON COLUMN billing.co_insurer_payable.source_id IS 'source_id: the document that caused the entry: the invoice, the credit note, the commission entitlement (commission.commission_entitlement) or the clawback';
COMMENT ON COLUMN billing.co_insurer_payable.share_pct IS 'share_pct: the follower''s share in per cent, by the arrangement in effect on the invoice''s due date. Sample: 35.0000';
COMMENT ON COLUMN billing.co_insurer_payable.amount IS 'amount: the entry''s effect on the follower''s payable, premium_share - commission_share - lead_fee; each figure rounded to the cent, half away from zero, per follower (OQ-242 item 3)';
-- Grants: db/roles/module_grants.sql gives insys_billing its schema's tables, this one insert-only.
