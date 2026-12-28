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
using Insys.Finance.Contracts;

namespace Insys.IntegrationTests;

/// <summary>DE-068: a period's own posting exceptions, by the accounting date their event was to be posted on.</summary>
public sealed class FinancePostingExceptionListTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task APeriodsPostingExceptions_AreThoseWhoseAccountingDateFallsInIt_DE068()
    {
        var factory = await fixture.Host();
        var tenant = Guid.CreateVersion7();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await fixture.Database.SeedTenant(tenant, "PX" + suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(tenant, $"px-{suffix}", FinancePermissions.PostingExceptionRead);
        var client = factory.ClientFor(tenant, $"px-{suffix}");

        var june = Guid.CreateVersion7();
        var july = Guid.CreateVersion7();
        var legacy = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO finance.accounting_period (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, period_code, start_date, end_date, status)
            VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', '2026-06', DATE '2026-06-01', DATE '2026-06-30', 'OPEN'),
                   (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', '2026-07', DATE '2026-07-01', DATE '2026-07-31', 'OPEN');
            INSERT INTO finance.posting_exception (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, source_event_id, event_type, error, status,
                                                   business_event)
            VALUES (@t, @june, 1, TIMESTAMPTZ '2026-07-02 10:00Z', 'seed', now(), 'seed', gen_random_uuid(), 'PX-EVENT', 'No rule', 'OPEN', '{"accountingDate":"2026-06-30"}'),
                   (@t, @july, 1, TIMESTAMPTZ '2026-07-02 10:00Z', 'seed', now(), 'seed', gen_random_uuid(), 'PX-EVENT', 'No rule', 'OPEN', '{"accountingDate":"2026-07-01"}'),
                   (@t, @legacy, 1, TIMESTAMPTZ '2026-06-15 10:00Z', 'seed', now(), 'seed', gen_random_uuid(), 'PX-EVENT', 'No rule', 'OPEN', NULL);
            """, ("t", tenant), ("june", june), ("july", july), ("legacy", legacy));

        async Task<List<Guid>> Listed(string query) =>
            (await (await client.GetAsync($"/api/v1/finance/posting-exceptions?{query}")).Json()).GetProperty("items").EnumerateArray()
                .Select(e => e.GetProperty("id").GetGuid()).ToList();

        (await Listed("periodCode=2026-06")).ShouldBe([june], "by accounting date, not when it was raised; one with no stored event is in no period");
        (await Listed("periodCode=2026-07&status=OPEN")).ShouldBe([july]);
        (await Listed("periodCode=2026-07&status=RESOLVED")).ShouldBeEmpty();
        (await Listed("")).Count.ShouldBe(3);
        (await client.GetAsync("/api/v1/finance/posting-exceptions?periodCode=1999-01")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
