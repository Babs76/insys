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
-- V0188: fiscalisation of Billing's documents, the shared part (INT-009, decision A-8; A-001 design note (e); OQ-233 slice 11; Ade's decisions record of
-- 2 January 2027, row "Slice 11"; OQ-252).
--  * billing.cfg_fiscalisation_rules: per jurisdiction and document type (INVOICE, CREDIT_NOTE, RECEIPT), whether the tax authority must validate the
--    document before it is final, and the connector that sends it. Tier 1, maker-checker through the static data lifecycle. Without a rule in force
--    for the tenant's jurisdiction and the type, documents are final when issued, as before.
--  * billing.invoice: a document of a type that needs fiscalisation is issued PENDING_FISCALISATION (numbered as any other, X5) and is final only once
--    validated: fiscal_connector_code names the connector it went to, fiscal_reference and fiscalised_at the tax authority's validation.
--    status is widened to hold the new state.
--  * billing.receipt: fiscal_connector_code, set when the receipt is issued, for a receipt that needs fiscalisation.
--  * billing.receipt_fiscalisation (insert-only): the validation of such a receipt. A receipt is never changed, so its validation is a record of its own.
-- =====================================================================

CREATE TABLE billing.cfg_fiscalisation_rules (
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
  jurisdiction_code              varchar(2) NOT NULL,
  document_type                  varchar(12) NOT NULL,
  fiscalisation_required         boolean NOT NULL,
  connector_code                 varchar(15),
  CONSTRAINT cfg_fiscalisation_rules_pk PRIMARY KEY (id),
  CONSTRAINT cfg_fiscalisation_rules_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_fiscalisation_rules_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_fiscalisation_rules_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_fiscalisation_rules_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_fiscalisation_rules_ck1 CHECK (document_type IN ('INVOICE', 'CREDIT_NOTE', 'RECEIPT')),
  CONSTRAINT cfg_fiscalisation_rules_ck2 CHECK (jurisdiction_code ~ '^[A-Z]{2}$'),
  CONSTRAINT cfg_fiscalisation_rules_connector CHECK (NOT fiscalisation_required OR connector_code IS NOT NULL),
  CONSTRAINT cfg_fiscalisation_rules_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_fiscalisation_rules_lookup ON billing.cfg_fiscalisation_rules (tenant_id, code, effective_from);
CREATE INDEX cfg_fiscalisation_rules_document ON billing.cfg_fiscalisation_rules (tenant_id, jurisdiction_code, document_type, effective_from);
CREATE INDEX cfg_fiscalisation_rules_import ON billing.cfg_fiscalisation_rules (import_batch_id) WHERE import_batch_id IS NOT NULL;
ALTER TABLE billing.cfg_fiscalisation_rules ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.cfg_fiscalisation_rules FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.cfg_fiscalisation_rules
  USING (tenant_id = current_setting('app.tenant_id')::uuid)
  WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON billing.cfg_fiscalisation_rules
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE billing.cfg_fiscalisation_rules IS 'Fiscalisation rules. CFG, scope T, Tier 1. Per jurisdiction and document type, whether the tax authority must validate a document before it is final, and the connector that sends it (INT-009, decision A-8; OQ-233 slice 11, decided by Ade on 2 January 2027: a tenant static data table per jurisdiction). The tenant''s jurisdiction is the country of its locale defaults in force on the issue date. Without a rule in force, documents are final when issued. Module: Billing and Premium Receivables; sub-module: Invoice and debit-note generation. Proposed owner role: FIN. Provenance: A-001 design note (e); OQ-233; OQ-252.';
COMMENT ON COLUMN billing.cfg_fiscalisation_rules.jurisdiction_code IS 'jurisdiction_code: the jurisdiction, as the ISO 3166 country of the tenant''s locale defaults (tenant.cfg_locale_defaults.country). Sample: ZA';
COMMENT ON COLUMN billing.cfg_fiscalisation_rules.document_type IS 'document_type: Enum{Invoice,Credit note,Receipt}. Stored codes: INVOICE, CREDIT_NOTE, RECEIPT. A receipt''s reversal is a receipt. Sample: INVOICE';
COMMENT ON COLUMN billing.cfg_fiscalisation_rules.fiscalisation_required IS 'fiscalisation_required: documents of the type wait as pending fiscalisation until the tax authority validates them, and are not final, collected or posted before. Sample: true';
COMMENT ON COLUMN billing.cfg_fiscalisation_rules.connector_code IS 'connector_code: the Integration connector that sends the documents to the tax authority; required when fiscalisation is required. STUB validates with a made-up reference, for tests and demonstrations, and is refused in Production. Sample: STUB';

-- INT-009: an invoice or credit note waits as PENDING_FISCALISATION until the tax authority validates it.
ALTER TABLE billing.invoice ALTER COLUMN status TYPE varchar(25);
ALTER TABLE billing.invoice DROP CONSTRAINT ck_invoice_status;
ALTER TABLE billing.invoice ADD CONSTRAINT ck_invoice_status CHECK (status IN ('DRAFT', 'PENDING_FISCALISATION', 'ISSUED', 'PART_PAID', 'PAID', 'OVERDUE', 'CREDITED'));
ALTER TABLE billing.invoice ADD COLUMN fiscal_connector_code varchar(15);
ALTER TABLE billing.invoice ADD COLUMN fiscal_reference varchar(60);
ALTER TABLE billing.invoice ADD COLUMN fiscalised_at timestamptz;
ALTER TABLE billing.invoice ADD CONSTRAINT ck_invoice_fiscalised CHECK ((fiscal_reference IS NULL) = (fiscalised_at IS NULL) AND (fiscal_reference IS NULL OR fiscal_connector_code IS NOT NULL)
  AND (status <> 'PENDING_FISCALISATION' OR (fiscal_connector_code IS NOT NULL AND fiscal_reference IS NULL)));
COMMENT ON COLUMN billing.invoice.fiscal_connector_code IS 'INT-009: the connector the document was sent to for fiscalisation (billing.cfg_fiscalisation_rules); null for a document of a type the tenant''s jurisdiction does not fiscalise, or issued before V0188';
COMMENT ON COLUMN billing.invoice.fiscal_reference IS 'INT-009: the tax authority''s reference for the validated document, printed on it and its documents; null until validated or when not fiscalised';
COMMENT ON COLUMN billing.invoice.fiscalised_at IS 'INT-009: when the tax authority validated the document, as the connector reported it';

-- INT-009: a receipt of a type that needs fiscalisation names its connector when it is issued; its validation is a record of its own.
ALTER TABLE billing.receipt ADD COLUMN fiscal_connector_code varchar(15);
COMMENT ON COLUMN billing.receipt.fiscal_connector_code IS 'INT-009: the connector the receipt was sent to for fiscalisation (billing.cfg_fiscalisation_rules); null when the tenant''s jurisdiction does not fiscalise receipts. Validated when billing.receipt_fiscalisation has its row';

CREATE TABLE billing.receipt_fiscalisation (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  receipt_id                 uuid NOT NULL,
  receipt_number             varchar(20) NOT NULL,
  connector_code             varchar(15) NOT NULL,
  fiscal_reference           varchar(60) NOT NULL,
  fiscalised_at              timestamptz NOT NULL,
  CONSTRAINT pk_receipt_fiscalisation PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_receipt_fiscalisation_receipt UNIQUE (tenant_id, receipt_id),
  CONSTRAINT fk_receipt_fiscalisation_receipt FOREIGN KEY (tenant_id, receipt_id) REFERENCES billing.receipt (tenant_id, id)
);
COMMENT ON TABLE billing.receipt_fiscalisation IS 'INT-009 (decision A-8; OQ-252): the tax authority''s validation of a receipt that needed fiscalisation, with its fiscal reference. One per receipt. Insert-only, as the receipt is: a validation is never changed.';
ALTER TABLE billing.receipt_fiscalisation ENABLE ROW LEVEL SECURITY;
ALTER TABLE billing.receipt_fiscalisation FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.receipt_fiscalisation
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

CREATE FUNCTION billing.refuse_fiscalisation_change() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION '%.% is a posted record: a fiscal validation is never changed (INT-009, FIN-002)', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = '42501';
END $$;
CREATE TRIGGER receipt_fiscalisation_immutable BEFORE UPDATE OR DELETE ON billing.receipt_fiscalisation FOR EACH ROW EXECUTE FUNCTION billing.refuse_fiscalisation_change();
