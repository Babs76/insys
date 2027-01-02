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
-- V0184: approval emails to approvers and requesters (WFL-007; OQ-232 slice 2; Ade's decisions record of 2 January 2027, row Slice 2 and X2).
--  * communication.notification: a notice may be to a role's queue address (recipient_queue_role) instead of a party or a user; exactly one of the three.
--    The address is read from communication.cfg_staff_queue_addresses when the notice is sent, and never kept on the notification.
--  * communication.cfg_staff_queue_addresses: a role's queue address (a shared mailbox), used instead of the role's users for approval emails.
--    CFG, scope T, Tier 1 (it redirects approvals' emails), maker-checker through the static data lifecycle.
--  * communication.staff_email_preference: a staff user's choice to receive, or not, the emails of a notification type they may turn off. The inbox
--    always shows the approval. RLS forced; grants are the schema's (module_grants.sql).
--  * workflow.cfg_requester_window: how many days the requester sees their decided approvals in my requests' default list (WFL-007; OQ-232 slice 3);
--    30 when none is in force. CFG, scope T, Tier 2.
-- Numbered V0184 (first numbered V0181; renumbered above V0183, the highest on main when it merged, as the migrator requires).
-- =====================================================================
ALTER TABLE communication.notification
  ADD COLUMN recipient_queue_role varchar(80),
  DROP CONSTRAINT ck_notification_recipient,
  ADD CONSTRAINT ck_notification_recipient CHECK (num_nonnulls(recipient_party_id, recipient_user_id, recipient_queue_role) = 1);
COMMENT ON TABLE communication.notification IS 'One message to one party, one staff user (X2) or one role''s queue address (OQ-232 slice 2), from one trigger (addenda/communications.md §5).';
COMMENT ON COLUMN communication.notification.recipient_queue_role IS 'OQ-232 slice 2: the role whose queue address (communication.cfg_staff_queue_addresses) a notice is to, or NULL. The address is read when sending and never kept.';
COMMENT ON COLUMN communication.notification.waiting_for IS 'The configuration a queued notification waits for (CHANNEL_PROVIDER_NOT_CONFIGURED, NOTIFICATION_TEMPLATE_NOT_IN_FORCE, STAFF_QUEUE_ADDRESS_NOT_IN_FORCE), or for a staff user''s address (USER_EMAIL_NOT_AVAILABLE, X2), or NULL.';

-- OQ-232 slice 2: a role's queue address, used instead of the role's users for approval emails.
CREATE TABLE communication.cfg_staff_queue_addresses (
  id                             uuid NOT NULL DEFAULT gen_random_uuid(),
  tenant_id                      uuid,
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
  role_code                      varchar(80) NOT NULL,
  email_address                  varchar(254) NOT NULL,
  language                       varchar(2),
  CONSTRAINT cfg_staff_queue_addresses_pk PRIMARY KEY (id),
  CONSTRAINT cfg_staff_queue_addresses_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_staff_queue_addresses_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_staff_queue_addresses_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_staff_queue_addresses_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_staff_queue_addresses_ck1 CHECK (email_address ~ '^[^@ ]+@[^@ ]+\.[^@ ]+$'),
  CONSTRAINT cfg_staff_queue_addresses_ck2 CHECK (language ~ '^[a-z]{2}$'),
  CONSTRAINT cfg_staff_queue_addresses_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_staff_queue_addresses_lookup ON communication.cfg_staff_queue_addresses (tenant_id, code, effective_from);
ALTER TABLE communication.cfg_staff_queue_addresses ENABLE ROW LEVEL SECURITY;
ALTER TABLE communication.cfg_staff_queue_addresses FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON communication.cfg_staff_queue_addresses FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON communication.cfg_staff_queue_addresses FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON communication.cfg_staff_queue_addresses FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON communication.cfg_staff_queue_addresses FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON communication.cfg_staff_queue_addresses TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON communication.cfg_staff_queue_addresses
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE communication.cfg_staff_queue_addresses IS 'Staff queue addresses. CFG, scope T, Tier 1. A role''s queue address (a shared mailbox, not a user): approval emails for the role''s users go to it instead (WFL-007; OQ-232 slice 2). Module: Communications and Notifications; sub-module: Notification routing. Proposed owner role: TENANT_ADMIN. Provenance: Ade''s decisions record of 2 January 2027, row Slice 2; OQ-246.';
COMMENT ON COLUMN communication.cfg_staff_queue_addresses.role_code IS 'role_code: Ref Role. Sample: CLAIMS_MANAGER';
COMMENT ON COLUMN communication.cfg_staff_queue_addresses.email_address IS 'email_address: Email. Sample: claims-approvals@example-insurer.co.za';
COMMENT ON COLUMN communication.cfg_staff_queue_addresses.language IS 'language: the language of the emails to the queue (ISO 639-1); empty for the tenant''s default language. Sample: en';

-- OQ-232 slice 2: a staff user turns off, or back on, the emails of a notification type they may turn off; the inbox always shows the approval.
CREATE TABLE communication.staff_email_preference (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  user_id                    uuid NOT NULL,
  type_code                  varchar(30) NOT NULL,
  email_on                   boolean NOT NULL,
  CONSTRAINT pk_staff_email_preference PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_staff_email_preference UNIQUE (tenant_id, user_id, type_code)
);
ALTER TABLE communication.staff_email_preference ENABLE ROW LEVEL SECURITY;
ALTER TABLE communication.staff_email_preference FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON communication.staff_email_preference
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE communication.staff_email_preference IS 'A staff user''s choice to receive the emails of a notification type they may turn off (OQ-232 slice 2): email_on false, none is queued for them. The user (iam.user_account) by ID only, no cross-schema key.';

-- OQ-232 slice 3: the requester's window. Older decided approvals leave only my requests' default list; they stay findable.
CREATE TABLE workflow.cfg_requester_window (
  id                             uuid NOT NULL DEFAULT gen_random_uuid(),
  tenant_id                      uuid,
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
  window_days                    integer NOT NULL,
  CONSTRAINT cfg_requester_window_pk PRIMARY KEY (id),
  CONSTRAINT cfg_requester_window_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_requester_window_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_requester_window_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_requester_window_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_requester_window_ck1 CHECK (window_days BETWEEN 1 AND 3650),
  CONSTRAINT cfg_requester_window_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_requester_window_lookup ON workflow.cfg_requester_window (tenant_id, code, effective_from);
ALTER TABLE workflow.cfg_requester_window ENABLE ROW LEVEL SECURITY;
ALTER TABLE workflow.cfg_requester_window FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON workflow.cfg_requester_window FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON workflow.cfg_requester_window FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON workflow.cfg_requester_window FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON workflow.cfg_requester_window FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON workflow.cfg_requester_window TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON workflow.cfg_requester_window
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE workflow.cfg_requester_window IS 'Requester window. CFG, scope T, Tier 2. How many days a requester sees their decided approvals in my requests'' default list (WFL-007); 30 when none is in force. Older ones stay findable by status, by ID and with includeOlder. Module: Workflow and Case Management; sub-module: Approvals. Proposed owner role: TENANT_ADMIN. Provenance: Ade''s decisions record of 2 January 2027, row Slice 3; OQ-232 slice 3; OQ-246.';
COMMENT ON COLUMN workflow.cfg_requester_window.setting_code IS 'setting_code: String(15). Sample: DEFAULT';
COMMENT ON COLUMN workflow.cfg_requester_window.window_days IS 'window_days: how many days after its decision an approval stays in the requester''s default list, 1 to 3650. Sample: 30';

