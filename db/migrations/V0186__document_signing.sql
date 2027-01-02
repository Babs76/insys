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
-- V0186: signed documents, OQ-235 slice 4 (DOC-005, second half; BIL-010; A-001 design note (i), row "Signing"; Ade's decisions record of 2 January
-- 2027, Documents, "235 slice 4"; ADR-029, signing).
--  * document.cfg_document_signing: which of the tenant's document types are signed, and whether a signed type shows a visible signature block. Tier 1,
--    maker-checker through the static data lifecycle (SDM-003). No document type is signed by default (a type with no row is not); the pro forma
--    invoice is always signed (BIL-010), whatever its row says, so a row can't turn it off.
--  * tenant.signing_credential: the tenant's signing key reference in the key service and the certificate issued for that key by the authority the
--    tenant chooses, loaded by a platform operator and approved by a second (SRS-002), in the Tenancy module, which is where operators act for a
--    tenant (TEN-007). Only the public certificate is held: the private key never leaves the key service. A child of the tenant register's aggregate,
--    like the status history.
-- =====================================================================

CREATE TABLE document.cfg_document_signing (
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
  document_type                  varchar(80) NOT NULL,
  signed                         boolean NOT NULL,
  visible_signature              boolean NOT NULL DEFAULT true,
  CONSTRAINT cfg_document_signing_pk PRIMARY KEY (id),
  CONSTRAINT cfg_document_signing_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_document_signing_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_document_signing_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_document_signing_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  -- BIL-010: the pro forma invoice is always signed.
  CONSTRAINT cfg_document_signing_pro_forma CHECK (document_type <> 'PRO_FORMA_INVOICE' OR signed),
  CONSTRAINT cfg_document_signing_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_document_signing_lookup ON document.cfg_document_signing (tenant_id, code, effective_from);
CREATE INDEX cfg_document_signing_import ON document.cfg_document_signing (import_batch_id) WHERE import_batch_id IS NOT NULL;
ALTER TABLE document.cfg_document_signing ENABLE ROW LEVEL SECURITY;
ALTER TABLE document.cfg_document_signing FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON document.cfg_document_signing
  USING (tenant_id = current_setting('app.tenant_id')::uuid)
  WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON document.cfg_document_signing
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE document.cfg_document_signing IS 'Document signing. CFG, scope T, Tier 1. Which of the tenant''s document types are digitally signed when generated, and whether a signed type shows a visible signature block (DOC-005; OQ-235 slice 4, decided by Ade on 2 January 2027: no type signed by default, the pro forma always (BIL-010), a visible block on by default and able to be turned off). Module: Document and Content Management; sub-module: Template management and versioning. Proposed owner role: TENANT_ADMIN. Provenance: A-001 design note (i), row "Signing".';
COMMENT ON COLUMN document.cfg_document_signing.document_type IS 'document_type: Ref DocumentCategory, the document type (a template''s document_type). A type with no row in force is not signed. Sample: CERTIFICATE';
COMMENT ON COLUMN document.cfg_document_signing.signed IS 'signed: the type''s generated PDFs are signed with the tenant''s key in the key service; while the tenant has no signing credential in force, one parks instead of issuing unsigned. Always true for PRO_FORMA_INVOICE (BIL-010). Sample: true';
COMMENT ON COLUMN document.cfg_document_signing.visible_signature IS 'visible_signature: a signed type''s layout SIGNATURE block shows who signed it and when; the signature itself is there either way. Sample: true';

CREATE TABLE tenant.signing_credential (
  tenant_id                      uuid NOT NULL,
  id                             uuid NOT NULL,
  created_at                     timestamptz NOT NULL,
  created_by                     varchar(80) NOT NULL,
  updated_at                     timestamptz NOT NULL,
  updated_by                     varchar(80) NOT NULL,
  key_ref                        varchar(200) NOT NULL,
  certificate                    bytea NOT NULL,
  subject                        varchar(500) NOT NULL,
  issuer                         varchar(500) NOT NULL,
  serial_number                  varchar(100) NOT NULL,
  thumbprint_sha256              char(64) NOT NULL,
  not_before                     timestamptz NOT NULL,
  not_after                      timestamptz NOT NULL,
  status                         varchar(12) NOT NULL,
  loaded_by                      uuid NOT NULL,
  loaded_at                      timestamptz NOT NULL,
  approved_by                    uuid,
  approved_at                    timestamptz,
  withdrawn_by                   uuid,
  withdrawn_at                   timestamptz,
  withdrawal_reason              text,
  CONSTRAINT pk_signing_credential PRIMARY KEY (tenant_id, id),
  CONSTRAINT ck_signing_credential_status CHECK (status IN ('PENDING', 'APPROVED', 'WITHDRAWN')),
  CONSTRAINT ck_signing_credential_dates CHECK (not_after > not_before),
  -- SRS-002: the operator who approves is not the one who loaded it.
  CONSTRAINT ck_signing_credential_checker CHECK (approved_by IS NULL OR approved_by <> loaded_by),
  CONSTRAINT ck_signing_credential_approved CHECK (status = 'PENDING' OR status = 'WITHDRAWN' OR (approved_by IS NOT NULL AND approved_at IS NOT NULL)),
  CONSTRAINT ck_signing_credential_withdrawn CHECK (status <> 'WITHDRAWN' OR (withdrawn_by IS NOT NULL AND withdrawn_at IS NOT NULL AND withdrawal_reason IS NOT NULL))
);
CREATE INDEX signing_credential_in_force ON tenant.signing_credential (tenant_id, approved_at) WHERE status = 'APPROVED';
ALTER TABLE tenant.signing_credential ENABLE ROW LEVEL SECURITY;
ALTER TABLE tenant.signing_credential FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON tenant.signing_credential
  USING (tenant_id = current_setting('app.tenant_id')::uuid)
  WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE tenant.signing_credential IS 'A tenant''s signing credential (DOC-005, BIL-010; A-001 design note (i), row "Signing"; OQ-235 slice 4): the reference of its asymmetric key in the key service and the certificate its chosen authority issued for that key, loaded by a platform operator and approved by a second. The credential in force is the latest approved one, not withdrawn, whose certificate is valid at the time of signing. Only the public certificate is held; the private key never leaves the key service.';
COMMENT ON COLUMN tenant.signing_credential.key_ref IS 'key_ref: the signing key in the key service: a Transit key name (OpenBao), a key ID (DEW KMS), or a local reference in development and CI. Sample: tenant-sample-signing';
COMMENT ON COLUMN tenant.signing_credential.certificate IS 'certificate: the X.509 certificate, DER, public only; checked on loading to be for the key at key_ref.';
