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
-- V0176: a notification to a staff user (X2, Ade, 2 January 2027). Communications gains a staff-user recipient whose email address Identity
-- resolves from the user account when the notice is sent; the address is never kept here. A notification is to a party or to a user, exactly one.
-- Numbered V0176 (V0174 and V0175 are taken by other branches).
-- =====================================================================
ALTER TABLE communication.notification
  ALTER COLUMN recipient_party_id DROP NOT NULL,
  ADD COLUMN recipient_user_id uuid,
  ADD CONSTRAINT ck_notification_recipient CHECK ((recipient_party_id IS NULL) <> (recipient_user_id IS NULL));
CREATE INDEX ix_notification_user ON communication.notification (tenant_id, recipient_user_id, id) WHERE recipient_user_id IS NOT NULL;
COMMENT ON TABLE communication.notification IS 'One message to one party, or to one staff user (X2), from one trigger (addenda/communications.md §5).';
COMMENT ON COLUMN communication.notification.recipient_user_id IS 'X2: the staff user (iam.user_account, by ID only; no cross-schema key) a notice is to, or NULL for a party''s notice. The address is read from Identity when sending and never kept.';
COMMENT ON COLUMN communication.notification.waiting_for IS 'The configuration a queued notification waits for (CHANNEL_PROVIDER_NOT_CONFIGURED, NOTIFICATION_TEMPLATE_NOT_IN_FORCE), or for a staff user''s address (USER_EMAIL_NOT_AVAILABLE, X2), or NULL.';
