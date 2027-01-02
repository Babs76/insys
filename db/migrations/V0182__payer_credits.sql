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
-- V0182: overpayments held as credit on the payer, slice 2 of receipting, overpayments and fiscalisation (BIL-006; A-001 design note (e),
-- decision A-2; OQ-233 slice 2, decided by Ade on 2 January 2027: per payer across their billing accounts, each credit remembering the account it
-- came from; the automatic-allocation switch is a Billing tenant setting; a credit never pays an amount due in another currency; a credit never
-- expires). Readings in OQ-247.
--  * payment.payment.credited_amount: what a received payment left over once allocated, handed to Billing as the payer's credit, so Payments
--    never allocates it again.
--  * billing.payer_credit: one credit per overpaid payment, on the payer of the billing account it came from, in the payment's currency.
--    Insert-only: its balance is its amount less its movements.
--  * billing.payer_credit_movement: every movement of a credit, numbered per credit (a second writer of the same number is refused, so a
--    balance is never spent twice): an allocation to one of the payer's invoices, on request or automatic; a refund held for a refund request;
--    a refund returned when the request ends unpaid; and, when the payment is reversed, each allocation reversed and the credit reversed.
--    Insert-only: a movement is corrected by a movement of its own (FIN-002, FIN-003).
--  * billing.refund_request.payer_credit_id: a refund of a credit names it; the refund is approved and paid as any refund (REFUND, SRS-002).
--  * billing.cfg_credit_settings: the tenant's switch to allocate credit to the payer's oldest amount due automatically, off until set.
-- =====================================================================
ALTER TABLE payment.payment
  ADD COLUMN credited_amount numeric(18,2) NOT NULL DEFAULT 0,
  ADD CONSTRAINT ck_payment_credited_amount CHECK (credited_amount >= 0 AND credited_amount <= amount);
COMMENT ON COLUMN payment.payment.credited_amount IS 'BIL-006: what the received payment left over once allocated, held by Billing as the payer''s credit (billing.payer_credit); never allocated by Payments again. 0 for a payout or a payment allocated in full.';

CREATE TABLE billing.payer_credit (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  payer_party_id             uuid NOT NULL,
  source_billing_account_id  uuid NOT NULL,
  payment_id                 uuid NOT NULL,
  payment_ref                varchar(25) NOT NULL,
  receipt_id                 uuid,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  credit_date                date NOT NULL,
  product_code               varchar(15),
  org_node_code              varchar(15),
  CONSTRAINT pk_payer_credit PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_payer_credit_payment UNIQUE (tenant_id, payment_id),
  CONSTRAINT fk_payer_credit_account FOREIGN KEY (tenant_id, source_billing_account_id) REFERENCES billing.billing_account (tenant_id, id),
  CONSTRAINT fk_payer_credit_receipt FOREIGN KEY (tenant_id, receipt_id) REFERENCES billing.receipt (tenant_id, id),
  CONSTRAINT ck_payer_credit_amount CHECK (amount > 0)
);
CREATE INDEX ix_payer_credit_payer ON billing.payer_credit (tenant_id, payer_party_id, currency);
CREATE INDEX ix_payer_credit_account ON billing.payer_credit (tenant_id, source_billing_account_id);
COMMENT ON TABLE billing.payer_credit IS 'BIL-006 (A-001 design note (e), decision A-2; OQ-233 slice 2): what a received payment left over once allocated, held as credit on the payer of the billing account it came from (source_billing_account_id, where a refund is paid from), in the payment''s currency. It never expires. Insert-only: its balance is amount less its movements (billing.payer_credit_movement).';
COMMENT ON COLUMN billing.payer_credit.credit_date IS 'The tenant''s business date the credit was taken on';
COMMENT ON COLUMN billing.payer_credit.receipt_id IS 'BIL-005: the receipt of the payment it came from; null for a payment received before receipts';
ALTER TABLE billing.payer_credit ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.payer_credit FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.payer_credit
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

ALTER TABLE billing.refund_request
  ADD COLUMN payer_credit_id uuid,
  ADD CONSTRAINT fk_refund_request_payer_credit FOREIGN KEY (tenant_id, payer_credit_id) REFERENCES billing.payer_credit (tenant_id, id);
CREATE INDEX ix_refund_request_payer_credit ON billing.refund_request (tenant_id, payer_credit_id) WHERE payer_credit_id IS NOT NULL;
COMMENT ON COLUMN billing.refund_request.payer_credit_id IS 'BIL-006: the payer''s credit the refund pays out, held on the credit while the refund waits or is paid; null for a refund of an account asked for directly';

CREATE TABLE billing.payer_credit_movement (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  credit_id                  uuid NOT NULL,
  movement_no                integer NOT NULL,
  kind                       varchar(20) NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  movement_date              date NOT NULL,
  automatic                  boolean NOT NULL,
  requested_by               uuid,
  invoice_id                 uuid,
  invoice_number             varchar(20),
  billing_account_id         uuid,
  refund_request_id          uuid,
  reverses_movement_id       uuid,
  reason                     varchar(500),
  CONSTRAINT pk_payer_credit_movement PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_payer_credit_movement_credit FOREIGN KEY (tenant_id, credit_id) REFERENCES billing.payer_credit (tenant_id, id),
  CONSTRAINT fk_payer_credit_movement_refund FOREIGN KEY (tenant_id, refund_request_id) REFERENCES billing.refund_request (tenant_id, id),
  CONSTRAINT fk_payer_credit_movement_reverses FOREIGN KEY (tenant_id, reverses_movement_id) REFERENCES billing.payer_credit_movement (tenant_id, id),
  CONSTRAINT uq_payer_credit_movement_no UNIQUE (tenant_id, credit_id, movement_no),
  CONSTRAINT uq_payer_credit_movement_reverses UNIQUE (tenant_id, reverses_movement_id),
  CONSTRAINT ck_payer_credit_movement_no CHECK (movement_no >= 1),
  CONSTRAINT ck_payer_credit_movement_kind CHECK (kind IN ('ALLOCATION', 'ALLOCATION_REVERSAL', 'REFUND', 'REFUND_RETURNED', 'REVERSAL')),
  CONSTRAINT ck_payer_credit_movement_amount CHECK (amount > 0),
  CONSTRAINT ck_payer_credit_movement_invoice CHECK ((kind IN ('ALLOCATION', 'ALLOCATION_REVERSAL')) = (invoice_id IS NOT NULL)
    AND (invoice_id IS NULL) = (invoice_number IS NULL) AND (invoice_id IS NULL) = (billing_account_id IS NULL)),
  CONSTRAINT ck_payer_credit_movement_refund CHECK ((kind IN ('REFUND', 'REFUND_RETURNED')) = (refund_request_id IS NOT NULL)),
  CONSTRAINT ck_payer_credit_movement_reverses CHECK ((kind = 'ALLOCATION_REVERSAL') = (reverses_movement_id IS NOT NULL)),
  CONSTRAINT ck_payer_credit_movement_automatic CHECK (NOT automatic OR requested_by IS NULL)
);
CREATE INDEX ix_payer_credit_movement_invoice ON billing.payer_credit_movement (tenant_id, invoice_id) WHERE invoice_id IS NOT NULL;
COMMENT ON TABLE billing.payer_credit_movement IS 'BIL-006: a movement of a payer''s credit, numbered per credit (movement_no; a second writer of the same number is refused). ALLOCATION pays one of the payer''s invoices in the same currency, on request (requested_by) or automatically (automatic, the tenant''s billing.cfg_credit_settings); REFUND holds an amount for a refund request (approved by a second person and paid through Payments), REFUND_RETURNED gives it back when the request ends unpaid; when the payment is reversed, ALLOCATION_REVERSAL reopens each invoice it paid and REVERSAL takes the credit away. Insert-only: a movement is corrected by a movement of its own (FIN-002, FIN-003).';
ALTER TABLE billing.payer_credit_movement ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.payer_credit_movement FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.payer_credit_movement
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

CREATE FUNCTION billing.refuse_credit_change() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION '%.% is a posted record: it is never changed; a credit is corrected by a movement of its own (BIL-006, FIN-002)', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = '42501';
END $$;
CREATE TRIGGER payer_credit_immutable BEFORE UPDATE OR DELETE ON billing.payer_credit FOR EACH ROW EXECUTE FUNCTION billing.refuse_credit_change();
CREATE TRIGGER payer_credit_movement_immutable BEFORE UPDATE OR DELETE ON billing.payer_credit_movement FOR EACH ROW EXECUTE FUNCTION billing.refuse_credit_change();

CREATE TABLE billing.cfg_credit_settings (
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
  setting_code                   varchar(15) NOT NULL,
  auto_allocate_credit           boolean NOT NULL,
  CONSTRAINT cfg_credit_settings_pk PRIMARY KEY (id),
  CONSTRAINT cfg_credit_settings_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_credit_settings_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_credit_settings_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_credit_settings_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_credit_settings_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_credit_settings_lookup ON billing.cfg_credit_settings (tenant_id, code, effective_from);
CREATE INDEX cfg_credit_settings_import ON billing.cfg_credit_settings (import_batch_id) WHERE import_batch_id IS NOT NULL;
ALTER TABLE billing.cfg_credit_settings ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.cfg_credit_settings FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.cfg_credit_settings
  USING (tenant_id = current_setting('app.tenant_id')::uuid)
  WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON billing.cfg_credit_settings
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE billing.cfg_credit_settings IS 'Credit settings. CFG, scope T, Tier 1. Whether a payer''s credit is allocated automatically to their oldest amount due in the same currency (BIL-006; OQ-233 slice 2, decided by Ade on 2 January 2027: a Billing tenant setting). Without a setting in force, credit is allocated only on request. Module: Billing and Premium Receivables; sub-module: Payment allocation. Proposed owner role: FIN. Provenance: A-001 design note (e); OQ-233.';
COMMENT ON COLUMN billing.cfg_credit_settings.setting_code IS 'setting_code: the setting, one in force per tenant. Sample: DEFAULT';
COMMENT ON COLUMN billing.cfg_credit_settings.auto_allocate_credit IS 'auto_allocate_credit: allocate a payer''s credit to their oldest amount due in the credit''s currency, across their billing accounts, when the credit is taken and when an invoice is issued to them. Sample: false';
