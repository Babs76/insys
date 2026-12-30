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
-- V0173: PDF documents from layouted templates, slice 1 (A-001 design note (i), approved by Ade on 30 December 2026; DOC-005, DOC-002; OQ-235
-- slice 1, OQ-238).
--  * document.ref_document_categories: a global internal category, TEMPLATE_CONTENT, for the documents a template's body_ref names (its layout) and
--    the tenant's logo. INTERNAL: no purpose is asked to read it, and it carries no personal data.
--  * document.cfg_letterhead_settings: the tenant's letterhead, held in Documents (OQ-235 slice 1 item 2, decided by Ade on 30 December 2026):
--    the logo (a TEMPLATE_CONTENT image) and the lines printed beside it in a layout's header. Tier 1, maker-checker through the static data
--    lifecycle, as the templates are (SDM-003).
--  * document.document: a saved layout is drawn up by the platform from a checked model, not uploaded, so it needs no malware scan (NOT_REQUIRED), as a
--    generated document doesn't; it has no template of its own. A logo is uploaded, so it is scanned (AIA-010).
-- Documents already generated stay as they are (text/plain); new ones are application/pdf.
-- =====================================================================

ALTER TABLE document.document DROP CONSTRAINT ck_document_scan_not_required;
ALTER TABLE document.document ADD CONSTRAINT ck_document_scan_not_required
  CHECK (scan_status <> 'NOT_REQUIRED' OR template_code IS NOT NULL OR (category_code = 'TEMPLATE_CONTENT' AND business_ref_type = 'DOCUMENT_TEMPLATE_BODY' AND file_name IS NULL));

INSERT INTO document.ref_document_categories (tenant_id, code, version, effective_from, record_status, created_by, change_reason, category_code, label,
                                              classification, domain, allowed_roles) VALUES
  (NULL, 'TEMPLATE_CONTENT', 1, DATE '2026-01-01', 'ACTIVE', 'V0173', 'DOC-005', 'TEMPLATE_CONTENT', 'Template layouts and logos', 'INTERNAL', 'ALL', '{}');

CREATE TABLE document.cfg_letterhead_settings (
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
  logo_ref                       varchar(300),
  letterhead_lines               text[],
  CONSTRAINT cfg_letterhead_settings_pk PRIMARY KEY (id),
  CONSTRAINT cfg_letterhead_settings_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_letterhead_settings_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_letterhead_settings_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_letterhead_settings_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_letterhead_settings_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_letterhead_settings_lookup ON document.cfg_letterhead_settings (tenant_id, code, effective_from);
CREATE INDEX cfg_letterhead_settings_import ON document.cfg_letterhead_settings (import_batch_id) WHERE import_batch_id IS NOT NULL;
ALTER TABLE document.cfg_letterhead_settings ENABLE ROW LEVEL SECURITY;
ALTER TABLE document.cfg_letterhead_settings FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON document.cfg_letterhead_settings
  USING (tenant_id = current_setting('app.tenant_id')::uuid)
  WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON document.cfg_letterhead_settings
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE document.cfg_letterhead_settings IS 'Letterhead settings. CFG, scope T, Tier 1. The tenant''s logo and letterhead lines, printed in the header of a template layout that asks for them (DOC-005; OQ-235 slice 1 item 2, decided by Ade on 30 December 2026: a Documents setting). Module: Document and Content Management; sub-module: Template management and versioning. Proposed owner role: TENANT_ADMIN. Provenance: A-001 design note (i); OQ-238.';
COMMENT ON COLUMN document.cfg_letterhead_settings.setting_code IS 'setting_code: the setting, one in force per tenant. Sample: DEFAULT';
COMMENT ON COLUMN document.cfg_letterhead_settings.logo_ref IS 'logo_ref: the logo, document:<id> of a TEMPLATE_CONTENT document that is a PNG or JPEG image; drawn only once its malware scan has cleared it. Sample: document:01940000-0000-7000-8000-000000000000';
COMMENT ON COLUMN document.cfg_letterhead_settings.letterhead_lines IS 'letterhead_lines: up to six lines (the insurer''s name, address, registration) printed beside the logo. Sample: Sample Insurer Ltd, 1 Sample Street';
COMMENT ON COLUMN document.cfg_document_templates.body_ref IS 'body_ref: the template''s body. document:<id> names a TEMPLATE_CONTENT document holding its layout (DOC-005, V0173); any other value is a template made before layouts, drawn in the platform''s default layout (OQ-238). Sample: document:01940000-0000-7000-8000-000000000000';
