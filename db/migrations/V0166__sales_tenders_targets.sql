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
-- V0166: the Sales module, slice 3 (A-001 design note (b); SAL-006, SAL-007). Tenders with their closing dates, reminders and
-- outcome; targets by branch, business unit, class, sales officer and period; and the production read model they are compared with.
--  * A tender is linked to an opportunity. Its reminders are the business dates they fall due on (OQ-226).
--  * A target's dimensions are each optional: one left empty covers every value. Two targets for the same dimensions don't
--    overlap in time.
--  * Actual production is Sales' own read model, fed by policy events (RPT-002): an entry per event, insert-only
--    (module_grants.sql). Sales never reads another module's schema for it.
-- =====================================================================

-- SAL-006: a tender or bid for an opportunity, with its closing date, the dates reminders fall due, and its outcome once known.
CREATE TABLE sales.tender (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  opportunity_id             uuid NOT NULL,
  party_id                   uuid NOT NULL,
  product_code               varchar(20) NOT NULL,
  tender_reference           varchar(60),
  closing_on                 date NOT NULL,
  reminder_dates             date[] NOT NULL,
  outcome                    varchar(10),
  outcome_on                 date,
  CONSTRAINT pk_tender PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_tender_opportunity FOREIGN KEY (tenant_id, opportunity_id) REFERENCES sales.opportunity (tenant_id, id),
  CONSTRAINT ck_tender_outcome CHECK (outcome IN ('WON', 'LOST', 'WITHDRAWN', 'CANCELLED')),
  CONSTRAINT ck_tender_outcome_on CHECK ((outcome IS NULL) = (outcome_on IS NULL))
);
CREATE INDEX ix_tender_opportunity ON sales.tender (tenant_id, opportunity_id);
CREATE INDEX ix_tender_closing ON sales.tender (tenant_id, closing_on) WHERE outcome IS NULL;
ALTER TABLE sales.tender ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.tender FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.tender
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

COMMENT ON TABLE sales.tender IS 'Tenders and bids (SAL-006): the linked opportunity, closing date, reminder dates and outcome. Module: Sales. Provenance: A-001 design note (b).';
COMMENT ON COLUMN sales.tender.reminder_dates IS 'reminder_dates: the business dates reminders fall due, on or before the closing date (OQ-226). Sample: {2027-01-10,2027-01-20}';
COMMENT ON COLUMN sales.tender.outcome IS 'outcome: WON, LOST, WITHDRAWN or CANCELLED, once known (OQ-226). Sample: WON';

-- SAL-007: a target amount for a period, by branch (an organisation node), business unit (LIFE, GENERAL or HEALTH), class (the product
-- taxonomy's class, or family where a product has no class) and sales officer (a user). An empty dimension covers every value.
CREATE TABLE sales.target (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  branch_code                varchar(15),
  business_unit              varchar(10),
  class_code                 varchar(40),
  sales_officer_user_id      uuid,
  period_start               date NOT NULL,
  period_end                 date NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  CONSTRAINT pk_target PRIMARY KEY (tenant_id, id),
  CONSTRAINT ck_target_business_unit CHECK (business_unit IN ('LIFE', 'GENERAL', 'HEALTH')),
  CONSTRAINT ck_target_period CHECK (period_end >= period_start),
  CONSTRAINT ck_target_amount CHECK (amount > 0),
  CONSTRAINT ex_target_overlap EXCLUDE USING gist (
    tenant_id WITH =, (COALESCE(branch_code, '')) WITH =, (COALESCE(business_unit, '')) WITH =, (COALESCE(class_code, '')) WITH =,
    (COALESCE(sales_officer_user_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =,
    daterange(period_start, period_end, '[]') WITH &&)
);
CREATE INDEX ix_target_period ON sales.target (tenant_id, period_start, period_end);
ALTER TABLE sales.target ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.target FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.target
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

COMMENT ON TABLE sales.target IS 'Sales targets and budgets (SAL-007), compared with sales.production_entry. Module: Sales. Provenance: A-001 design note (b).';

-- SAL-007, RPT-002: actual production, one entry per policy event: a policy issued (its annual premium), endorsed (the premium change)
-- or cancelled (less the refund), with the dimensions targets are set by. Insert-only (module_grants.sql).
CREATE TABLE sales.production_entry (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  event_id                   uuid NOT NULL,
  entry_kind                 varchar(10) NOT NULL,
  business_unit              varchar(10) NOT NULL,
  policy_id                  uuid NOT NULL,
  policy_number              varchar(30) NOT NULL,
  product_code               varchar(20) NOT NULL,
  class_code                 varchar(40) NOT NULL,
  org_node_code              varchar(15),
  sales_officer_user_id      uuid,
  produced_on                date NOT NULL,
  amount                     numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  CONSTRAINT pk_production_entry PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_production_entry_event UNIQUE (tenant_id, event_id),
  CONSTRAINT ck_production_entry_kind CHECK (entry_kind IN ('ISSUED', 'ENDORSED', 'CANCELLED')),
  CONSTRAINT ck_production_entry_business_unit CHECK (business_unit IN ('LIFE', 'GENERAL', 'HEALTH'))
);
CREATE INDEX ix_production_entry_produced ON sales.production_entry (tenant_id, produced_on, currency);
CREATE INDEX ix_production_entry_policy ON sales.production_entry (tenant_id, business_unit, policy_id);
ALTER TABLE sales.production_entry ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.production_entry FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.production_entry
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

COMMENT ON TABLE sales.production_entry IS 'Actual production for targets (SAL-007), from policy events into Sales'' own read model (RPT-002). Insert-only. Module: Sales. Provenance: A-001 design note (b).';
