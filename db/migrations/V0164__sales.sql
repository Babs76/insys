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
-- V0164: the Sales module, slice 1 (A-001 design note (b); SAL-001 to SAL-004). Its own schema, forced row-level security,
-- its outbox and inbox; prospects and opportunities with their stage history; and the tenant's pipeline stages, lost
-- reasons, prospect sources, sales channels and sales teams as tenant static data.
--  * A prospect is a party with a PROSPECT role in Party. Sales keeps only its own record of it: the party's id, source,
--    channel, owner and team. It never reads Party's tables.
--  * An opportunity's stage history is insert-only: an entry is the stage and the time and business date it was entered.
--    Days in a stage are derived from it, never stored.
-- =====================================================================
CREATE SCHEMA IF NOT EXISTS sales;

CREATE TABLE sales.outbox_event (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  aggregate_type             varchar(60) NOT NULL,
  aggregate_id               uuid NOT NULL,
  event_type                 varchar(80) NOT NULL,
  event_version              smallint NOT NULL,
  payload                    jsonb NOT NULL,
  occurred_at                timestamptz NOT NULL,
  correlation_id             uuid NOT NULL,
  causation_id               uuid,
  published_at               timestamptz,
  publish_attempts           smallint NOT NULL,
  CONSTRAINT pk_outbox_event PRIMARY KEY (tenant_id, id)
);
ALTER TABLE sales.outbox_event ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.outbox_event FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.outbox_event
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

CREATE TABLE sales.inbox_message (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  consumer                   varchar(60) NOT NULL,
  event_id                   uuid NOT NULL,
  event_type                 varchar(80) NOT NULL,
  received_at                timestamptz NOT NULL,
  processed_at               timestamptz,
  status                     varchar(12) NOT NULL,
  CONSTRAINT pk_inbox_message PRIMARY KEY (tenant_id, id)
);
CREATE UNIQUE INDEX uq_inbox_message_1 ON sales.inbox_message (tenant_id, consumer, event_id);
ALTER TABLE sales.inbox_message ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.inbox_message FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.inbox_message
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

-- Tenant static data (A-001 note (b)): the pipeline's stages in order, each OPEN, QUOTATION, WON or LOST (SAL-002); the lost reasons (SAL-004);
-- the prospect sources and sales channels (SAL-001); and the sales teams prospects and opportunities are assigned to (SAL-003).

CREATE TABLE sales.cfg_pipeline_stages (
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
  stage_code                     varchar(20) NOT NULL,
  name                           varchar(80) NOT NULL,
  stage_order                    integer NOT NULL,
  stage_kind                     varchar(10) NOT NULL,
  CONSTRAINT cfg_pipeline_stages_pk PRIMARY KEY (id),
  CONSTRAINT cfg_pipeline_stages_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_pipeline_stages_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_pipeline_stages_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_pipeline_stages_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_pipeline_stages_ck1 CHECK (stage_kind IN ('OPEN', 'QUOTATION', 'WON', 'LOST')),
  CONSTRAINT cfg_pipeline_stages_ck2 CHECK (stage_order BETWEEN 1 AND 999),
  CONSTRAINT cfg_pipeline_stages_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_pipeline_stages_lookup ON sales.cfg_pipeline_stages (tenant_id, code, effective_from);

ALTER TABLE sales.cfg_pipeline_stages ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.cfg_pipeline_stages FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON sales.cfg_pipeline_stages FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON sales.cfg_pipeline_stages FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON sales.cfg_pipeline_stages FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON sales.cfg_pipeline_stages FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON sales.cfg_pipeline_stages TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON sales.cfg_pipeline_stages
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE sales.cfg_pipeline_stages IS 'Pipeline stages. CFG, scope T, Tier 2. The pipeline''s stages in order (SAL-002); each is OPEN, QUOTATION (a quote is raised), WON (a policy) or LOST (with a reason, SAL-004). Module: Sales; sub-module: Pipeline. Proposed owner role: SALES_MANAGER. Provenance: A-001 design note (b).';

COMMENT ON COLUMN sales.cfg_pipeline_stages.stage_code IS 'stage_code: the stage. Sample: QUALIFIED';
COMMENT ON COLUMN sales.cfg_pipeline_stages.stage_order IS 'stage_order: the stage''s place in the pipeline, from 1. Sample: 2';
COMMENT ON COLUMN sales.cfg_pipeline_stages.stage_kind IS 'stage_kind: OPEN, QUOTATION, WON or LOST. Sample: OPEN';

CREATE TABLE sales.cfg_lost_reasons (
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
  reason_code                    varchar(20) NOT NULL,
  name                           varchar(80) NOT NULL,
  CONSTRAINT cfg_lost_reasons_pk PRIMARY KEY (id),
  CONSTRAINT cfg_lost_reasons_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_lost_reasons_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_lost_reasons_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_lost_reasons_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_lost_reasons_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_lost_reasons_lookup ON sales.cfg_lost_reasons (tenant_id, code, effective_from);

ALTER TABLE sales.cfg_lost_reasons ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.cfg_lost_reasons FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON sales.cfg_lost_reasons FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON sales.cfg_lost_reasons FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON sales.cfg_lost_reasons FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON sales.cfg_lost_reasons FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON sales.cfg_lost_reasons TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON sales.cfg_lost_reasons
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE sales.cfg_lost_reasons IS 'Lost reasons. CFG, scope T, Tier 2. Why an opportunity was lost (SAL-004). Module: Sales; sub-module: Pipeline. Proposed owner role: SALES_MANAGER. Provenance: A-001 design note (b).';

COMMENT ON COLUMN sales.cfg_lost_reasons.reason_code IS 'reason_code: the reason. Sample: PRICE';

CREATE TABLE sales.cfg_prospect_sources (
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
  source_code                    varchar(20) NOT NULL,
  name                           varchar(80) NOT NULL,
  CONSTRAINT cfg_prospect_sources_pk PRIMARY KEY (id),
  CONSTRAINT cfg_prospect_sources_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_prospect_sources_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_prospect_sources_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_prospect_sources_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_prospect_sources_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_prospect_sources_lookup ON sales.cfg_prospect_sources (tenant_id, code, effective_from);

ALTER TABLE sales.cfg_prospect_sources ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.cfg_prospect_sources FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON sales.cfg_prospect_sources FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON sales.cfg_prospect_sources FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON sales.cfg_prospect_sources FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON sales.cfg_prospect_sources FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON sales.cfg_prospect_sources TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON sales.cfg_prospect_sources
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE sales.cfg_prospect_sources IS 'Prospect sources. CFG, scope T, Tier 2. Where a prospect came from (SAL-001). Module: Sales; sub-module: Pipeline. Proposed owner role: SALES_MANAGER. Provenance: A-001 design note (b).';

COMMENT ON COLUMN sales.cfg_prospect_sources.source_code IS 'source_code: the source. Sample: REFERRAL';

CREATE TABLE sales.cfg_sales_channels (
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
  channel_code                   varchar(20) NOT NULL,
  name                           varchar(80) NOT NULL,
  CONSTRAINT cfg_sales_channels_pk PRIMARY KEY (id),
  CONSTRAINT cfg_sales_channels_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_sales_channels_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_sales_channels_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_sales_channels_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_sales_channels_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_sales_channels_lookup ON sales.cfg_sales_channels (tenant_id, code, effective_from);

ALTER TABLE sales.cfg_sales_channels ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.cfg_sales_channels FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON sales.cfg_sales_channels FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON sales.cfg_sales_channels FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON sales.cfg_sales_channels FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON sales.cfg_sales_channels FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON sales.cfg_sales_channels TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON sales.cfg_sales_channels
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE sales.cfg_sales_channels IS 'Sales channels. CFG, scope T, Tier 2. The channel a prospect is sold through (SAL-001). Module: Sales; sub-module: Pipeline. Proposed owner role: SALES_MANAGER. Provenance: A-001 design note (b).';

COMMENT ON COLUMN sales.cfg_sales_channels.channel_code IS 'channel_code: the channel. Sample: DIRECT';

CREATE TABLE sales.cfg_sales_teams (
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
  team_code                      varchar(20) NOT NULL,
  name                           varchar(80) NOT NULL,
  CONSTRAINT cfg_sales_teams_pk PRIMARY KEY (id),
  CONSTRAINT cfg_sales_teams_bkey UNIQUE NULLS NOT DISTINCT (tenant_id, code, version),
  CONSTRAINT cfg_sales_teams_stat CHECK (record_status IN ('DRAFT', 'VALIDATED', 'SUBMITTED', 'APPROVED', 'PUBLISHED', 'EFFECTIVE', 'WITHDRAWN', 'RETIRED')),
  CONSTRAINT cfg_sales_teams_dates CHECK (effective_to IS NULL OR effective_to > effective_from),
  CONSTRAINT cfg_sales_teams_rcls CHECK (record_class IN ('PUBLIC','INTERNAL','CONFIDENTIAL','PERSONAL','HIGHLY_SENSITIVE')),
  CONSTRAINT cfg_sales_teams_nolap EXCLUDE USING gist (
    (COALESCE(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, code WITH =,
    daterange(effective_from, effective_to, '[)') WITH &&)
    WHERE (record_status IN ('APPROVED', 'PUBLISHED', 'EFFECTIVE'))
);
CREATE INDEX cfg_sales_teams_lookup ON sales.cfg_sales_teams (tenant_id, code, effective_from);

ALTER TABLE sales.cfg_sales_teams ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.cfg_sales_teams FORCE ROW LEVEL SECURITY;
CREATE POLICY read_global_and_own ON sales.cfg_sales_teams FOR SELECT
  USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_insert ON sales.cfg_sales_teams FOR INSERT WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_update ON sales.cfg_sales_teams FOR UPDATE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid) WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY tenant_delete ON sales.cfg_sales_teams FOR DELETE USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
CREATE POLICY platform_baseline ON sales.cfg_sales_teams TO insys_platform_admin
  USING (tenant_id IS NULL) WITH CHECK (tenant_id IS NULL);
CREATE TRIGGER guard_versions BEFORE UPDATE OR DELETE ON sales.cfg_sales_teams
  FOR EACH ROW EXECUTE FUNCTION sdm.guard_static_version();
COMMENT ON TABLE sales.cfg_sales_teams IS 'Sales teams. CFG, scope T, Tier 2. The teams prospects and opportunities are assigned to (SAL-003). Module: Sales; sub-module: Pipeline. Proposed owner role: SALES_MANAGER. Provenance: A-001 design note (b).';

COMMENT ON COLUMN sales.cfg_sales_teams.team_code IS 'team_code: the team. Sample: CORPORATE';

-- SAL-001: Sales' own record of a prospect, one per party. The party and its PROSPECT role are Party's.
CREATE TABLE sales.prospect (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  party_id                   uuid NOT NULL,
  source_code                varchar(20) NOT NULL,
  channel_code               varchar(20) NOT NULL,
  owner_user_id              uuid NOT NULL,
  team_code                  varchar(20),
  CONSTRAINT pk_prospect PRIMARY KEY (tenant_id, id),
  CONSTRAINT uq_prospect_party UNIQUE (tenant_id, party_id)
);
CREATE INDEX ix_prospect_owner ON sales.prospect (tenant_id, owner_user_id);
ALTER TABLE sales.prospect ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.prospect FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.prospect
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

-- SAL-002 to SAL-004: an opportunity for a prospect or customer party, on a product, at a stage of the pipeline.
CREATE TABLE sales.opportunity (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  row_version                bigint NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  updated_at                 timestamptz NOT NULL,
  updated_by                 varchar(80) NOT NULL,
  party_id                   uuid NOT NULL,
  product_code               varchar(20) NOT NULL,
  expected_premium           numeric(18,2) NOT NULL,
  currency                   char(3) NOT NULL,
  stage_code                 varchar(20) NOT NULL,
  stage_kind                 varchar(10) NOT NULL,
  owner_user_id              uuid NOT NULL,
  team_code                  varchar(20),
  lost_reason_code           varchar(20),
  CONSTRAINT pk_opportunity PRIMARY KEY (tenant_id, id),
  CONSTRAINT ck_opportunity_premium CHECK (expected_premium >= 0),
  CONSTRAINT ck_opportunity_stage_kind CHECK (stage_kind IN ('OPEN', 'QUOTATION', 'WON', 'LOST')),
  CONSTRAINT ck_opportunity_lost_reason CHECK ((stage_kind = 'LOST') = (lost_reason_code IS NOT NULL))
);
CREATE INDEX ix_opportunity_owner ON sales.opportunity (tenant_id, owner_user_id);
CREATE INDEX ix_opportunity_party ON sales.opportunity (tenant_id, party_id);
ALTER TABLE sales.opportunity ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.opportunity FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.opportunity
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);

-- SAL-002: the opportunity's stages, in the order entered. Insert-only (module_grants.sql): an entry is never changed.
CREATE TABLE sales.opportunity_stage_entry (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  opportunity_id             uuid NOT NULL,
  stage_code                 varchar(20) NOT NULL,
  stage_kind                 varchar(10) NOT NULL,
  entered_at                 timestamptz NOT NULL,
  entered_on                 date NOT NULL,
  CONSTRAINT pk_opportunity_stage_entry PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_opportunity_stage_entry_opportunity FOREIGN KEY (tenant_id, opportunity_id) REFERENCES sales.opportunity (tenant_id, id),
  CONSTRAINT ck_opportunity_stage_entry_kind CHECK (stage_kind IN ('OPEN', 'QUOTATION', 'WON', 'LOST'))
);
CREATE INDEX ix_opportunity_stage_entry_1 ON sales.opportunity_stage_entry (tenant_id, opportunity_id, entered_at);
ALTER TABLE sales.opportunity_stage_entry ENABLE ROW LEVEL SECURITY;
ALTER TABLE sales.opportunity_stage_entry FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sales.opportunity_stage_entry
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
