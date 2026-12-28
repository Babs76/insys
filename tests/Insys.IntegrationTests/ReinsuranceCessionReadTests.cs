/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : IntegrationTests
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
using System.Net;
using Insys.Reinsurance.Contracts;

namespace Insys.IntegrationTests;

/// <summary>DE-066: a cession is read by its id, superseded or not, so a recalculated cession can open the one it supersedes.</summary>
public sealed class ReinsuranceCessionReadTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task ACession_IsReadByItsId_AndNamesTheOneItSupersedes_DE066()
    {
        var factory = await fixture.Host();
        var tenant = Guid.CreateVersion7();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await fixture.Database.SeedTenant(tenant, "RC" + suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(tenant, $"rc-{suffix}", ReinsurancePermissions.CessionRead);
        await fixture.Database.UserWithPermissions(tenant, $"rc-none-{suffix}");
        var (old, recalculated, policy) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO reinsurance.cession (tenant_id, id, created_at, created_by, treaty_code, source_type, source_id, period_start, period_end, ceded_sum_insured, ceded_premium, currency,
                                             rule_code, rule_version, calculated_at, gross_sum_insured, gross_premium, supersedes_id, ceded_share, product_code)
            VALUES (@t, @old, now(), 'seed', 'RC-TRT', 'GENERAL_POLICY', @p, DATE '2026-01-01', DATE '2026-12-31', 400000.00, 800.00, 'ZAR', 'R', 1, now(), 1000000.00, 2000.00, NULL, 0.4, 'RC-P'),
                   (@t, @new, now(), 'seed', 'RC-TRT', 'GENERAL_POLICY', @p, DATE '2026-01-01', DATE '2026-12-31', 500000.00, 1000.00, 'ZAR', 'R', 2, now(), 1000000.00, 2000.00, @old, 0.5, 'RC-P');
            """, ("t", tenant), ("old", old), ("new", recalculated), ("p", policy));
        var client = factory.ClientFor(tenant, $"rc-{suffix}");

        var read = await (await client.GetAsync($"/api/v1/reinsurance/cessions/{recalculated}")).Json();
        (read.GetProperty("supersedesId").GetGuid(), read.GetProperty("policyRef").GetGuid(), read.GetProperty("cededPremium").GetDecimal()).ShouldBe((old, policy, 1000.00m));
        read.GetProperty("periodCode").GetString().ShouldNotBeNullOrEmpty("the month the list's periodCode finds it in");
        var superseded = await (await client.GetAsync($"/api/v1/reinsurance/cessions/{old}")).Json();
        (superseded.GetProperty("id").GetGuid(), superseded.GetProperty("ruleVersion").GetInt32()).ShouldBe((old, 1), "a superseded cession still reads");

        (await client.GetAsync($"/api/v1/reinsurance/cessions/{Guid.CreateVersion7()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await factory.ClientFor(tenant, $"rc-none-{suffix}").GetAsync($"/api/v1/reinsurance/cessions/{old}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
