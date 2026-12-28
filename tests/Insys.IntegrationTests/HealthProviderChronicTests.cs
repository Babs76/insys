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

/// <summary>
/// DE-041: a provider sees the chronic registrations it requested again, in a list and by the ID its request's Location names, with their status and
/// dates and none of their clinical detail; never another provider's.
/// </summary>
public sealed class HealthProviderChronicTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;
    private static readonly DateOnly From = new(2026, 1, 1);
    private const string Requested = "/api/v1/portal/health/chronic-registrations";

    [Fact]
    public async Task AProvider_SeesTheChronicRegistrationsItRequested_AndNoOthers_DE041()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.SeedStatic(T, "channel.cfg_channel_definitions", "EFFECTIVE", "CH-PRVD41", From, ("channel_code", "PRVD41"), ("audience", "PROVIDER"),
            ("name", "Provider portal"), ("client_ids", new[] { "provider-portal" }));
        await ProviderUser("de041-provider-1", "PR-D41-1");
        await ProviderUser("de041-provider-2", "PR-D41-2");
        var mine = factory.ClientFor(T, "de041-provider-1", "provider-portal", multiFactor: true);
        var theirs = factory.ClientFor(T, "de041-provider-2", "provider-portal", multiFactor: true);

        var membership = await rows.Insert(T, "health.membership", ("currency", "ZAR"), ("status", "ACTIVE"));
        var first = await rows.Insert(T, "health.chronic_registration", ("membership_id", membership), ("status", "REQUESTED"), ("requesting_provider_id", "PR-D41-1"));
        var second = await rows.Insert(T, "health.chronic_registration", ("membership_id", membership), ("status", "APPROVED"), ("requesting_provider_id", "PR-D41-1"),
            ("valid_from", From));
        var others = await rows.Insert(T, "health.chronic_registration", ("membership_id", membership), ("status", "REQUESTED"), ("requesting_provider_id", "PR-D41-2"));
        var staffs = await rows.Insert(T, "health.chronic_registration", ("membership_id", membership), ("status", "REQUESTED"), ("requesting_provider_id", DBNull.Value));

        var seen = new List<Guid>();
        string? cursor = null;
        do
        {
            var response = await mine.GetAsync($"{Requested}/requested?limit=1{(cursor is null ? "" : $"&cursor={cursor}")}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var page = await response.Json();
            seen.AddRange(page.GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetGuid()));
            cursor = page.GetProperty("nextCursor").GetString() is { } next ? Uri.EscapeDataString(next) : null;
        }
        while (cursor is not null);
        seen.ShouldBe(new[] { first, second }.Order().ToList());

        var read = await mine.GetAsync($"{Requested}/{second}");
        read.StatusCode.ShouldBe(HttpStatusCode.OK, await read.Content.ReadAsStringAsync());
        var view = await read.Json();
        (view.GetProperty("status").GetString(), view.GetProperty("validFrom").GetString()).ShouldBe(("APPROVED", "2026-01-01"));
        view.TryGetProperty("conditionCode", out _).ShouldBeFalse("no clinical detail");
        (await mine.GetAsync($"{Requested}/{others}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "another provider's request");
        (await mine.GetAsync($"{Requested}/{staffs}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "a request staff made");
        (await (await theirs.GetAsync($"{Requested}/requested")).Json()).GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetGuid())
            .ShouldBe([others]);
    }

    private async Task ProviderUser(string subject, string provider)
    {
        var user = await fixture.Database.UserWithPermissions(T, subject, HealthPermissions.ClaimRead, HealthPermissions.ChronicRead);
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO iam.user_subject_link (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, user_id, kind, party_id, intermediary_code,
                                               provider_id, status, requested_by, decided_by, decided_at)
            VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', @u, 'PROVIDER', NULL, NULL, @pr, 'ACTIVE', gen_random_uuid(), gen_random_uuid(), now())
            """, ("t", T), ("u", user), ("pr", provider));
    }
}
