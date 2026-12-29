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
-- V0168: co-insurance on General policies, slice 1 (A-001 design note (c); GEN-009, GEN-010 recording, GEN-014). The arrangement on the policy:
-- the lead insurer, each follower and its share, and the tenant's own role and share. Co-insurers are parties holding Party's CO_INSURER role.
--  * A quote states the arrangement it is offered on (general.quote.co_insurance); the policy issued from it starts with it, from its period
--    start. After issue a share changes only by a CO_INSURANCE endorsement, effective-dated (general.endorsement.new_co_insurance), which adds a
--    version. Versions are never changed (insert-only, module_grants.sql).
--  * Shares are per cent as numeric(7,4), as every per cent General stores (OQ-228 item 2). They total exactly 100%, and no follower's share
--    exceeds the lead's: checked by General, not here, as they span rows.
--  * A policy with no version is 100% own share, so existing policies don't change (GEN-014). Rating stays at 100%; the tenant's share of the
--    premium, sum insured and limits is worked out from it (GEN-010).
-- =====================================================================

-- GEN-009: the arrangement a quote version is offered on, as stated: {"ownRole","ownSharePct","coInsurers":[{"partyId","role","sharePct"}]}.
ALTER TABLE general.quote ADD COLUMN co_insurance jsonb;
COMMENT ON COLUMN general.quote.co_insurance IS 'co_insurance: the co-insurance arrangement the quote is offered on (GEN-009); null is 100% own share (GEN-014). Module: General. Provenance: A-001 design note (c).';

-- GEN-009 (decided): a CO_INSURANCE endorsement states the new arrangement in full. It doesn't re-rate (rating is at 100%, GEN-010), so it has no rating request.
ALTER TABLE general.endorsement ADD COLUMN new_co_insurance jsonb;
COMMENT ON COLUMN general.endorsement.new_co_insurance IS 'new_co_insurance: the co-insurance arrangement a CO_INSURANCE endorsement puts in effect from its effective date (GEN-009). Module: General. Provenance: A-001 design note (c).';
ALTER TABLE general.endorsement DROP CONSTRAINT ck_endorsement_rated;
ALTER TABLE general.endorsement ADD CONSTRAINT ck_endorsement_rated CHECK (status = 'DRAFT' OR (new_annual_premium IS NOT NULL
  AND (rating_request_id IS NOT NULL OR (endorsement_type = 'INTERMEDIARY' AND new_intermediary_code IS NOT NULL)
       OR (endorsement_type = 'PREMIUM_ADJUST' AND adjustment_pct IS NOT NULL) OR (endorsement_type = 'BILLING_FREQ' AND new_billing_frequency IS NOT NULL)
       OR (endorsement_type = 'CO_INSURANCE' AND new_co_insurance IS NOT NULL))));

-- GEN-009: a version of a policy's arrangement, in effect from effective_from until the next version's; of two from the same day, the higher sequence.
CREATE TABLE general.policy_co_insurance (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  policy_id                  uuid NOT NULL,
  sequence                   integer NOT NULL,
  effective_from             date NOT NULL,
  endorsement_id             uuid,
  own_role                   varchar(10) NOT NULL,
  own_share_pct              numeric(7,4) NOT NULL,
  CONSTRAINT pk_policy_co_insurance PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_policy_co_insurance_policy_id FOREIGN KEY (tenant_id, policy_id) REFERENCES general.policy (tenant_id, id),
  CONSTRAINT fk_policy_co_insurance_endorsement_id FOREIGN KEY (tenant_id, endorsement_id) REFERENCES general.endorsement (tenant_id, id),
  CONSTRAINT uq_policy_co_insurance_sequence UNIQUE (tenant_id, policy_id, sequence),
  CONSTRAINT ck_policy_co_insurance_sequence CHECK (sequence >= 1),
  CONSTRAINT ck_policy_co_insurance_own_role CHECK (own_role IN ('LEAD', 'FOLLOWER')),
  CONSTRAINT ck_policy_co_insurance_own_share CHECK (own_share_pct > 0 AND own_share_pct < 100)
);
ALTER TABLE general.policy_co_insurance ENABLE ROW LEVEL SECURITY;
ALTER TABLE general.policy_co_insurance FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON general.policy_co_insurance
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE general.policy_co_insurance IS 'Versions of a General policy''s co-insurance arrangement (GEN-009): the tenant''s own role and share, from a date; insert-only. A policy with none is 100% own share (GEN-014). Module: General. Provenance: A-001 design note (c).';
COMMENT ON COLUMN general.policy_co_insurance.own_share_pct IS 'own_share_pct: the tenant''s share in per cent, to four decimals (OQ-228 item 2). Sample: 40.0000';
COMMENT ON COLUMN general.policy_co_insurance.endorsement_id IS 'endorsement_id: the CO_INSURANCE endorsement that made the version; null for the arrangement the policy was issued or renewed with.';

-- GEN-009: each other co-insurer of a version, a party holding the CO_INSURER role when named, with its role and share.
CREATE TABLE general.policy_co_insurer (
  tenant_id                  uuid NOT NULL,
  id                         uuid NOT NULL,
  created_at                 timestamptz NOT NULL,
  created_by                 varchar(80) NOT NULL,
  arrangement_id             uuid NOT NULL,
  party_id                   uuid NOT NULL,
  role                       varchar(10) NOT NULL,
  share_pct                  numeric(7,4) NOT NULL,
  CONSTRAINT pk_policy_co_insurer PRIMARY KEY (tenant_id, id),
  CONSTRAINT fk_policy_co_insurer_arrangement_id FOREIGN KEY (tenant_id, arrangement_id) REFERENCES general.policy_co_insurance (tenant_id, id),
  CONSTRAINT uq_policy_co_insurer_party UNIQUE (tenant_id, arrangement_id, party_id),
  CONSTRAINT ck_policy_co_insurer_role CHECK (role IN ('LEAD', 'FOLLOWER')),
  CONSTRAINT ck_policy_co_insurer_share CHECK (share_pct > 0 AND share_pct < 100)
);
-- Later slices read a co-insurer's policies (GEN-013 statements).
CREATE INDEX ix_policy_co_insurer_party ON general.policy_co_insurer (tenant_id, party_id);
ALTER TABLE general.policy_co_insurer ENABLE ROW LEVEL SECURITY;
ALTER TABLE general.policy_co_insurer FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON general.policy_co_insurer
  USING (tenant_id = current_setting('app.tenant_id')::uuid) WITH CHECK (tenant_id = current_setting('app.tenant_id')::uuid);
COMMENT ON TABLE general.policy_co_insurer IS 'The other co-insurers of a version of a General policy''s co-insurance arrangement (GEN-009), with role and share; insert-only. Module: General. Provenance: A-001 design note (c).';
COMMENT ON COLUMN general.policy_co_insurer.share_pct IS 'share_pct: the co-insurer''s share in per cent, to four decimals (OQ-228 item 2). Sample: 35.0000';
-- Grants: db/roles/module_grants.sql gives insys_general its schema's tables, these two insert-only.
