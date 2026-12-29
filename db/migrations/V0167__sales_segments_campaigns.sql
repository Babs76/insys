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
-- V0167: the Sales module, slice 4 (A-001 design note (b); SAL-009, SAL-010, SAL-012). Customer segments and cross-sell lists, campaigns
-- that send consent-checked marketing through Communications, seasonal and birthday greetings, and what campaigns are credited with.
--  * A segment is a rule, not a list: its members are worked out from Sales' own read model of the policies customers hold
--    (sales.customer_holding, fed by policy events; RPT-002) and Party's contract for kind, country and birthdays. Sales never reads
--    another module's schema, and keeps no birth date, name or contact detail (OQ-227).
--  * A campaign names a MARKETING notification type of Communications, whose templates are its wording, and that type's consent purpose.
--    Each member it sends to is recorded once per day, insert-only (module_grants.sql), with whether consent was granted.
--  * Leads (prospects), opportunities and, through their quotes and proposals, policies are credited to a campaign.
-- =====================================================================

-- SAL-009: a segment of customers by party kind, value band (annual premium in force, in one currency), country, and the products and
-- business units they hold. Each criterion is optional; a customer holds at least min_products products in force.
CREATE TABLE sales.segment (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  name                       varchar(100) NOT NULL,
  party_kind                 varchar(12),
  country_codes              text[] NOT NULL,
  value_currency             char(3),
  value_from                 numeric(18,2),
  value_to                   numeric(18,2),
  min_products               integer NOT NULL,
  max_products               integer,
  holds_business_unit        varchar(10),
  lacks_business_unit        varchar(10),
  CONSTRAINT pk_segment PRIMARY KEY (tenant_id, id),
  CONSTRAINT ck_segment_party_kind CHECK (party_kind IN ('INDIVIDUAL', 'ORGANISATION')),
  CONSTRAINT ck_segment_value CHECK ((value_currency IS NULL) = (value_from IS NULL AND value_to IS NULL)
                                     AND (value_from IS NULL OR value_from >= 0) AND (value_to IS NULL OR value_to >= coalesce(value_from, 0))),
  CONSTRAINT ck_segment_products CHECK (min_products >= 1 AND (max_products IS NULL OR max_products >= min_products)),
  CONSTRAINT ck_segment_units CHECK ((holds_business_unit IS NULL OR holds_business_unit IN ('LIFE', 'GENERAL', 'HEALTH'))
                                     AND (lacks_business_unit IS NULL OR lacks_business_unit IN ('LIFE', 'GENERAL', 'HEALTH'))
                                     AND (holds_business_unit IS NULL OR lacks_business_unit IS NULL OR holds_business_unit <> lacks_business_unit))
);
ALTER TABLE sales.segment ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.segment FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.segment
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

COMMENT ON TABLE sales.segment IS 'Customer segments and cross-sell lists (SAL-009): criteria only; members are worked out when read or messaged. Module: Sales. Provenance: A-001 design note (b).';
COMMENT ON COLUMN sales.segment.value_from IS 'value_from: the least annual premium in force, in value_currency, bounds included (OQ-227 item 2). Sample: 10000.00';
COMMENT ON COLUMN sales.segment.country_codes IS 'country_codes: the customer''s country is one of these (Party''s country of the latest address, else nationality); empty for any (OQ-227 item 3). Sample: {FR}';
COMMENT ON COLUMN sales.segment.max_products IS 'max_products: the most distinct products held in force; 1 for a cross-sell list of customers with one product. Sample: 1';

-- SAL-010, SAL-012: a campaign: its segment, the marketing notification type it sends and that type's consent purpose, and when it sends.
CREATE TABLE sales.campaign (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  name                       varchar(100) NOT NULL,
  kind                       varchar(20) NOT NULL,
  segment_id                 uuid NOT NULL,
  notification_type_code     varchar(30) NOT NULL,
  consent_purpose            varchar(20) NOT NULL,
  starts_on                  date NOT NULL,
  ends_on                    date,
  status                     varchar(10) NOT NULL,
  launched_on                date,
  closed_on                  date,
  last_sent_on               date,
  requested_count            integer NOT NULL,
  no_consent_count           integer NOT NULL,
  CONSTRAINT pk_campaign PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_campaign_segment FOREIGN KEY (tenant_id, segment_id) REFERENCES sales.segment (tenant_id, id),
  CONSTRAINT ck_campaign_kind CHECK (kind IN ('MESSAGE', 'SEASONAL_GREETING', 'BIRTHDAY_GREETING')),
  CONSTRAINT ck_campaign_status CHECK (status IN ('DRAFT', 'LAUNCHED', 'COMPLETED', 'CANCELLED')),
  CONSTRAINT ck_campaign_dates CHECK (CASE WHEN kind = 'BIRTHDAY_GREETING' THEN ends_on IS NOT NULL AND ends_on >= starts_on ELSE ends_on IS NULL END),
  CONSTRAINT ck_campaign_counts CHECK (requested_count >= 0 AND no_consent_count >= 0)
);
CREATE INDEX ix_campaign_status ON sales.campaign (tenant_id, status, starts_on);
ALTER TABLE sales.campaign ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.campaign FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.campaign
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

COMMENT ON TABLE sales.campaign IS 'Campaigns and greetings (SAL-010, SAL-012), sent through Communications with marketing consent. Module: Sales. Provenance: A-001 design note (b).';
COMMENT ON COLUMN sales.campaign.kind IS 'kind: MESSAGE or SEASONAL_GREETING (sent once, on starts_on) or BIRTHDAY_GREETING (each day from starts_on to ends_on, to members whose birthday it is) (OQ-227 item 4). Sample: BIRTHDAY_GREETING';
COMMENT ON COLUMN sales.campaign.notification_type_code IS 'notification_type_code: a MARKETING type of communication.cfg_notification_types; its templates are the wording. Sample: SEASONAL_GREETING';

-- SAL-010, SAL-012: each member a campaign sent to, once a day, and whether consent was granted. Ids only. Insert-only (module_grants.sql).
CREATE TABLE sales.campaign_recipient (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  campaign_id                uuid NOT NULL,
  party_id                   uuid NOT NULL,
  sent_on                    date NOT NULL,
  outcome                    varchar(12) NOT NULL,
  CONSTRAINT pk_campaign_recipient PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_campaign_recipient_campaign FOREIGN KEY (tenant_id, campaign_id) REFERENCES sales.campaign (tenant_id, id),
  CONSTRAINT uq_campaign_recipient UNIQUE (tenant_id, campaign_id, party_id, sent_on),
  CONSTRAINT ck_campaign_recipient_outcome CHECK (outcome IN ('REQUESTED', 'NO_CONSENT'))
);
ALTER TABLE sales.campaign_recipient ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.campaign_recipient FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.campaign_recipient
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

COMMENT ON TABLE sales.campaign_recipient IS 'The members a campaign sent to, a day at a time, and whether consent was granted (SAL-010, SAL-012). Insert-only. Module: Sales. Provenance: A-001 design note (b).';

-- SAL-009, RPT-002: the policies customers hold, from General's and Life's policy events into Sales' own read model.
CREATE TABLE sales.customer_holding (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  business_unit              varchar(10) NOT NULL,
  policy_id                  uuid NOT NULL,
  policy_number              varchar(30) NOT NULL,
  party_id                   uuid NOT NULL,
  product_code               varchar(20) NOT NULL,
  annual_premium             numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  ends_on                    date,
  status                     varchar(10) NOT NULL,
  CONSTRAINT pk_customer_holding PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_customer_holding_policy UNIQUE (tenant_id, business_unit, policy_id),
  CONSTRAINT ck_customer_holding_business_unit CHECK (business_unit IN ('LIFE', 'GENERAL', 'HEALTH')),
  CONSTRAINT ck_customer_holding_status CHECK (status IN ('IN_FORCE', 'ENDED'))
);
CREATE INDEX ix_customer_holding_party ON sales.customer_holding (tenant_id, party_id) WHERE status = 'IN_FORCE';
ALTER TABLE sales.customer_holding ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.customer_holding FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.customer_holding
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

COMMENT ON TABLE sales.customer_holding IS 'The policies customers hold (SAL-009), from policy events into Sales'' own read model (RPT-002). Module: Sales. Provenance: A-001 design note (b).';
COMMENT ON COLUMN sales.customer_holding.ends_on IS 'ends_on: the last day of cover, a General period end or a Life term end; null for whole of life. In force while status is IN_FORCE and ends_on is not past. Sample: 2027-12-31';

-- SAL-010: what a campaign is credited with: leads (prospects), opportunities and, through the opportunity a policy's quote or proposal is
-- linked to, policies (their production entries).
ALTER TABLE sales.prospect ADD COLUMN campaign_id uuid;
ALTER TABLE sales.prospect ADD CONSTRAINT fk_prospect_campaign FOREIGN KEY (tenant_id, campaign_id) REFERENCES sales.campaign (tenant_id, id);
CREATE INDEX ix_prospect_campaign ON sales.prospect (tenant_id, campaign_id) WHERE campaign_id IS NOT NULL;
ALTER TABLE sales.opportunity ADD COLUMN campaign_id uuid;
ALTER TABLE sales.opportunity ADD CONSTRAINT fk_opportunity_campaign FOREIGN KEY (tenant_id, campaign_id) REFERENCES sales.campaign (tenant_id, id);
CREATE INDEX ix_opportunity_campaign ON sales.opportunity (tenant_id, campaign_id) WHERE campaign_id IS NOT NULL;
ALTER TABLE sales.production_entry ADD COLUMN campaign_id uuid;
CREATE INDEX ix_production_entry_campaign ON sales.production_entry (tenant_id, campaign_id) WHERE campaign_id IS NOT NULL;

COMMENT ON COLUMN sales.prospect.campaign_id IS 'campaign_id: the campaign the lead is credited to (SAL-010), launched or completed when recorded. Sample: 0194f1a2-0000-7000-8000-000000000001';
COMMENT ON COLUMN sales.opportunity.campaign_id IS 'campaign_id: the campaign the opportunity is credited to (SAL-010); its quotes and policies are credited to it too. Sample: 0194f1a2-0000-7000-8000-000000000001';
COMMENT ON COLUMN sales.production_entry.campaign_id IS 'campaign_id: the campaign of the opportunity the policy''s quote or proposal is linked to, when the issue was recorded (SAL-010). Sample: 0194f1a2-0000-7000-8000-000000000001';
