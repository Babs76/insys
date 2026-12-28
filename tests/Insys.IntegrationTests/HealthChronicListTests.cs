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
using Insys.Health.Contracts;
using Insys.Testing;
using Shouldly;

namespace Insys.IntegrationTests;

/// <summary>DE-057: an approved chronic registration past its validTo still reads Approved but is no longer in force; it is listed by asking for it.</summary>
public sealed class HealthChronicListTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;

    [Fact]
    public async Task AnApprovedRegistrationPastItsValidTo_IsListedByAskingForIt_DE057()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "de057-chronic", [HealthPermissions.ChronicRead]);
        var client = factory.ClientFor(T, "de057-chronic");
        var membership = await rows.Insert(T, "health.membership", ("currency", "ZAR"), ("status", "ACTIVE"));
        var lapsed = await Registration(rows, membership, "APPROVED", new DateOnly(2020, 1, 31));
        var running = await Registration(rows, membership, "APPROVED", new DateOnly(2099, 12, 31));
        var openEnded = await Registration(rows, membership, "APPROVED", null);
        var ended = await Registration(rows, membership, "ENDED", new DateOnly(2020, 1, 31));

        async Task<Guid[]> Listed(string filter)
        {
            var response = await client.GetAsync($"/api/v1/health/chronic-registrations?membershipId={membership}{filter}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Json()).GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToArray();
        }

        (await Listed("&pastValidTo=true")).ShouldBe([lapsed]);
        (await Listed("&status=APPROVED")).ShouldBe(new[] { lapsed, running, openEnded }.Order().ToArray());
        (await Listed("")).Length.ShouldBe(4, $"{ended} is listed too, without the filter");
    }

    private static async Task<Guid> Registration(RowFiller rows, Guid membership, string status, DateOnly? validTo)
    {
        (string, object)[] values = [("membership_id", membership), ("status", status), ("valid_from", new DateOnly(2019, 1, 1))];
        return await rows.Insert(T, "health.chronic_registration", validTo is { } to ? [.. values, ("valid_to", to)] : [.. values, ("valid_to", DBNull.Value)]);
    }
}
