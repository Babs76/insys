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
-- V0177: unbroken numbering of fiscal documents (X5, Ade's decisions of 2 January 2027; OQ-233 item 1.3, OQ-058, OQ-241).
--  * billing.document_number_counter: the last number given per tenant, document type (INVOICE, CREDIT_NOTE, RECEIPT; a reversal receipt is
--    a RECEIPT) and year. Billing takes the next number by writing the row (INSERT ... ON CONFLICT DO UPDATE ... RETURNING) inside the
--    transaction that issues the document, so the row is locked until that transaction ends: a concurrent issue waits, so no two documents share
--    a number, and a rolled-back issue takes its number back with it, so none is skipped. The year is the calendar year of the document's issue
--    date, the tenant's business date it is issued on.
--  * The counter only goes up, one at a time, and is never removed: a trigger refuses any other change, even the owner's.
-- Documents already issued keep their numbers (the scheme's prefix and an ID-based suffix); the sequence starts at 1 for new documents.
-- =====================================================================

CREATE TABLE billing.document_number_counter (
  tenant_id                  uuid NOT NULL,
  document_type              varchar(40) NOT NULL,
  year                       integer NOT NULL,
  last_number                bigint NOT NULL,
  CONSTRAINT pk_document_number_counter PRIMARY KEY (tenant_id, document_type, year),
  CONSTRAINT ck_document_number_counter_type CHECK (document_type IN ('INVOICE', 'CREDIT_NOTE', 'RECEIPT')),
  CONSTRAINT ck_document_number_counter_year CHECK (year BETWEEN 2000 AND 9999),
  CONSTRAINT ck_document_number_counter_last CHECK (last_number >= 1)
);
COMMENT ON TABLE billing.document_number_counter IS 'X5 (OQ-241): the last number given to an invoice, credit note or receipt in the tenant, per document type and year of issue. Written only in the transaction that issues the document; only ever increases by one.';
COMMENT ON COLUMN billing.document_number_counter.year IS 'The calendar year of the issue date: the tenant''s business date the document is issued on';
ALTER TABLE billing.document_number_counter ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.document_number_counter FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.document_number_counter
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

CREATE FUNCTION billing.guard_document_number_counter() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'billing.document_number_counter is never removed: a number once given is never given again (X5)' USING ERRCODE = '42501';
  END IF;
  IF NEW.tenant_id <> OLD.tenant_id OR NEW.document_type <> OLD.document_type OR NEW.year <> OLD.year OR NEW.last_number <> OLD.last_number + 1 THEN
    RAISE EXCEPTION 'billing.document_number_counter only goes up, one number at a time (X5)' USING ERRCODE = '42501';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER document_number_counter_guard BEFORE UPDATE OR DELETE ON billing.document_number_counter
  FOR EACH ROW EXECUTE FUNCTION billing.guard_document_number_counter();
