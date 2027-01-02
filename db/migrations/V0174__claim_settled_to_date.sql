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
-- V0174: a General claim's settlement after a reopen, and its remaining limit, are net of what it was already paid (OQ-232 item 13.1,
-- Ade, 2 January 2027; CLM-011, CLM-013, GEN-008). A correction: as built, a reopened claim could be settled again up to its full limit.
--  * general.claim.settled_to_date: the gross of each of the claim's settlements whose payment completed, the premium offset included.
--    A settlement waiting for approval, or approved and not yet paid, is not in it. RLS and grants are the table's own.
--  * Backfill: a claim's current settlement is taken as paid unless it waits for approval or is approved and unpaid. A claim settled
--    more than once before this migration keeps only its latest settlement, the only one general.claim recorded.
-- =====================================================================
ALTER TABLE general.claim
  ADD COLUMN settled_to_date numeric(18,2) NOT NULL DEFAULT 0,
  ADD CONSTRAINT ck_general_claim_settled_to_date CHECK (settled_to_date >= 0);

COMMENT ON COLUMN general.claim.settled_to_date IS 'OQ-232 item 13.1: what the claim was already paid, the gross of each settlement whose payment completed; a settlement after a reopen and the remaining limit are net of it';

-- Backfill tenant by tenant: the table has forced row-level security, so each tenant is set in turn.
DO $$
DECLARE
  t uuid;
BEGIN
  FOR t IN SELECT id FROM tenant.tenant LOOP
    PERFORM set_config('app.tenant_id', t::text, true);
    UPDATE general.claim SET settled_to_date = settlement_amount
    WHERE settlement_amount IS NOT NULL
      AND status <> 'APPROVED'
      AND NOT (status = 'UNDER_ASSESSMENT' AND settlement_requested_by IS NOT NULL);
  END LOOP;
END $$;
