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
-- V0171: reopening a claim needs a second person's approval, slice 4 of the claims extensions (CLM-011; OQ-232).
--  * general.claim: who asked for a reopen and when, while it waits for its CLAIM_REOPEN approval (the claim stays closed or declined
--    meanwhile), and the approval that last reopened it, so a redelivered grant changes nothing. RLS and grants are the table's own.
-- =====================================================================
ALTER TABLE general.claim
  ADD COLUMN reopen_requested_by uuid,
  ADD COLUMN reopen_requested_at timestamptz,
  ADD COLUMN reopen_approval_id  uuid,
  ADD CONSTRAINT ck_general_claim_reopen_request CHECK ((reopen_requested_by IS NULL) = (reopen_requested_at IS NULL));

COMMENT ON COLUMN general.claim.reopen_requested_by IS 'CLM-011: the user who asked for the claim to be reopened, while its CLAIM_REOPEN approval waits; null otherwise';
COMMENT ON COLUMN general.claim.reopen_requested_at IS 'CLM-011: when the waiting reopen was asked for';
COMMENT ON COLUMN general.claim.reopen_approval_id IS 'CLM-011: the workflow approval that last reopened the claim';
