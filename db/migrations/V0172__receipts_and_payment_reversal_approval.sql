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
-- V0172: receipts, slice 1 of receipting, overpayments and fiscalisation (BIL-005, BIL-012, PAY-006; A-001 design note (e); OQ-233).
--  * billing.receipt: every payment received becomes a numbered receipt dated the tenant's business date, with its narration, the collecting
--    bank (the payment's provider) and the payer. A wrong receipt is corrected by reversal: a reversal receipt of its own, numbered and dated
--    the business date, names the receipt it reverses; the original is never changed. Insert-only, as posted financial records (FIN-002).
--  * billing.receipt_allocation: the receipt's allocations to invoices, with the cover dates of the instalments each invoice bills. Insert-only.
--  * billing.cfg_document_numbering_schemes: RECEIPT is a document type, so a tenant can set the receipts' prefix.
--  * payment.payment: the narration a received payment carries (shown on its receipt), and the reversal waiting for a second person's
--    PAYMENT_REVERSAL approval (PAY-006): who asked, when and why, and the approval that last reversed it.
-- =====================================================================
ALTER TABLE payment.payment
  ADD COLUMN narration              varchar(200),
  ADD COLUMN reversal_requested_by  uuid,
  ADD COLUMN reversal_requested_at  timestamptz,
  ADD COLUMN reversal_reason        varchar(500),
  ADD COLUMN reversal_approval_id   uuid,
  ADD CONSTRAINT ck_payment_reversal_request CHECK (
    (reversal_requested_by IS NULL) = (reversal_requested_at IS NULL) AND (reversal_requested_by IS NULL) = (reversal_reason IS NULL));
COMMENT ON COLUMN payment.payment.narration IS 'BIL-005: what a received payment is for, as given when it was recorded; shown on its receipt. Null for a payout.';
COMMENT ON COLUMN payment.payment.reversal_requested_by IS 'PAY-006: the user who asked for the payment to be reversed, while its PAYMENT_REVERSAL approval waits; null otherwise';
COMMENT ON COLUMN payment.payment.reversal_requested_at IS 'PAY-006: when the waiting reversal was asked for';
COMMENT ON COLUMN payment.payment.reversal_reason IS 'PAY-006: why the reversal was asked for';
COMMENT ON COLUMN payment.payment.reversal_approval_id IS 'PAY-006: the workflow approval that reversed the payment';

ALTER TABLE billing.cfg_document_numbering_schemes DROP CONSTRAINT cfg_document_numbering_schemes_ck1;
ALTER TABLE billing.cfg_document_numbering_schemes ADD CONSTRAINT cfg_document_numbering_schemes_ck1 CHECK (document_type IN ('INVOICE', 'DEBIT_NOTE', 'CREDIT_NOTE', 'RECEIPT'));

CREATE TABLE billing.receipt (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  receipt_number             varchar(20) NOT NULL,
  kind                       varchar(10) NOT NULL,
  receipt_date               date NOT NULL,
  payment_id                 uuid NOT NULL,
  payment_ref                varchar(25) NOT NULL,
  purpose                    varchar(15) NOT NULL,
  method_code                varchar(15),
  collecting_provider_code   varchar(15),
  payer_party_id             uuid,
  billing_account_id         uuid,
  business_ref_type          varchar(30),
  business_ref_id            uuid,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  value_date                 date NOT NULL,
  narration                  varchar(200) NOT NULL,
  reverses_receipt_id        uuid,
  reversal_reason            varchar(500),
  product_code               varchar(15),
  org_node_code              varchar(15),
  CONSTRAINT pk_receipt PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_receipt_receipt_number UNIQUE (tenant_id, receipt_number),
  CONSTRAINT fk_receipt_reverses FOREIGN KEY (tenant_id, reverses_receipt_id) REFERENCES billing.receipt (tenant_id, id),
  CONSTRAINT uq_receipt_reverses UNIQUE (tenant_id, reverses_receipt_id),
  CONSTRAINT ck_receipt_kind CHECK (kind IN ('RECEIPT', 'REVERSAL')),
  CONSTRAINT ck_receipt_amount CHECK (amount > 0),
  CONSTRAINT ck_receipt_reversal CHECK ((kind = 'REVERSAL') = (reverses_receipt_id IS NOT NULL) AND (kind = 'REVERSAL') = (reversal_reason IS NOT NULL))
);
CREATE UNIQUE INDEX uq_receipt_payment ON billing.receipt (tenant_id, payment_id) WHERE kind = 'RECEIPT';
CREATE INDEX ix_receipt_payer ON billing.receipt (tenant_id, payer_party_id);
CREATE INDEX ix_receipt_account ON billing.receipt (tenant_id, billing_account_id);
COMMENT ON TABLE billing.receipt IS 'BIL-005, BIL-012 (A-001 design note (e); OQ-233): a numbered receipt for a payment received, dated the tenant''s business date, or the reversal of one (kind REVERSAL, naming the receipt it reverses). Insert-only: a receipt is never changed or back-dated; it is corrected by reversal and re-receipt.';
COMMENT ON COLUMN billing.receipt.collecting_provider_code IS 'BIL-005: the collecting bank, the payment''s provider (payment.mst_payment_provider_and_bank_register.provider_code); null for receipts of payments received before Payments named it';
COMMENT ON COLUMN billing.receipt.value_date IS 'When the money was received, as the provider gave it; the receipt itself is dated receipt_date, the business date it was issued on';
ALTER TABLE billing.receipt ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.receipt FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.receipt
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

CREATE TABLE billing.receipt_allocation (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  receipt_id                 uuid NOT NULL,
  allocation_id              uuid NOT NULL,
  invoice_id                 uuid NOT NULL,
  invoice_number             varchar(20) NOT NULL,
  source_domain              varchar(10) NOT NULL,
  policy_ref                 uuid NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  cover_from                 date,
  cover_to                   date,
  CONSTRAINT pk_receipt_allocation PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_receipt_allocation_receipt FOREIGN KEY (tenant_id, receipt_id) REFERENCES billing.receipt (tenant_id, id),
  CONSTRAINT uq_receipt_allocation UNIQUE (tenant_id, receipt_id, allocation_id),
  CONSTRAINT ck_receipt_allocation_amount CHECK (amount > 0),
  CONSTRAINT ck_receipt_allocation_cover CHECK ((cover_from IS NULL) = (cover_to IS NULL) AND (cover_from IS NULL OR cover_from <= cover_to))
);
COMMENT ON TABLE billing.receipt_allocation IS 'BIL-005: a receipt''s allocation to an invoice (Payments'' payment_allocation, by allocation_id), with the cover dates of the instalments the invoice bills; null cover for an invoice of no instalment. A reversal receipt repeats the allocations it reverses. Insert-only.';
ALTER TABLE billing.receipt_allocation ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.receipt_allocation FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.receipt_allocation
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

CREATE FUNCTION billing.refuse_receipt_change() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION '%.% is a posted record: it is never changed; a receipt is corrected by reversal (BIL-012, FIN-002)', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = '42501';
END $$;
CREATE TRIGGER receipt_immutable BEFORE UPDATE OR DELETE ON billing.receipt FOR EACH ROW EXECUTE FUNCTION billing.refuse_receipt_change();
CREATE TRIGGER receipt_allocation_immutable BEFORE UPDATE OR DELETE ON billing.receipt_allocation FOR EACH ROW EXECUTE FUNCTION billing.refuse_receipt_change();
