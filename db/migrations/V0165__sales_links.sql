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
-- V0165: the Sales module, slice 2 (A-001 design note (b); SAL-002, SAL-005). Links from an opportunity to the quotes,
-- proposals and renewals of General and Life, and renewals into the pipeline.
--  * An opportunity's links are insert-only (module_grants.sql). Sales keeps the link; the quote modules never learn of
--    the opportunity, and Sales learns each record's outcome from its events.
--  * A record links to one opportunity at most: a renewal opens one opportunity only, however often its event arrives.
--  * A renewal's opportunity has no owner until someone assigns it: nothing records a policy's sales officer (OQ-225).
-- =====================================================================
ALTER TABLE sales.opportunity ALTER COLUMN owner_user_id DROP NOT NULL;

-- SAL-002, SAL-005: a General quote (QUOTE) or renewal (RENEWAL), or a Life proposal (PROPOSAL), the opportunity is linked to.
-- record_ref is the record's own number: a General quote's number (shared by its versions), a Life proposal's, or a renewing policy's.
CREATE TABLE sales.opportunity_link (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  opportunity_id             uuid NOT NULL,
  domain                     varchar(10) NOT NULL,
  record_type                varchar(10) NOT NULL,
  record_id                  uuid NOT NULL,
  record_ref                 varchar(30) NOT NULL,
  linked_at                  timestamptz NOT NULL,
  CONSTRAINT pk_opportunity_link PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_opportunity_link_opportunity FOREIGN KEY (tenant_id, opportunity_id) REFERENCES sales.opportunity (tenant_id, id),
  CONSTRAINT ck_opportunity_link_domain CHECK (domain IN ('GENERAL', 'LIFE', 'HEALTH')),
  CONSTRAINT ck_opportunity_link_record_type CHECK (record_type IN ('QUOTE', 'PROPOSAL', 'RENEWAL'))
);
CREATE UNIQUE INDEX uq_opportunity_link_record ON sales.opportunity_link (tenant_id, domain, record_type, record_id);
CREATE INDEX ix_opportunity_link_ref ON sales.opportunity_link (tenant_id, domain, record_type, record_ref);
CREATE INDEX ix_opportunity_link_opportunity ON sales.opportunity_link (tenant_id, opportunity_id);
ALTER TABLE sales.opportunity_link ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.opportunity_link FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.opportunity_link
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

COMMENT ON TABLE sales.opportunity_link IS 'The General quotes and renewals and Life proposals an opportunity is linked to (SAL-002, SAL-005). Insert-only. Module: Sales. Provenance: A-001 design note (b).';
