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
using System.Text.Json;
using Insys.Health.Contracts;
using Insys.Testing;

namespace Insys.IntegrationTests;

/// <summary>DE-057: the claims approved for payment that wait for a run, as counts and amounts per currency, for the payment run screen.</summary>
public sealed class HealthAwaitingRunTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private const string Path = "/api/v1/health/payment-runs/awaiting";

    [Fact]
    public async Task ClaimsAwaitingARun_AreCountedAndTotalledPerCurrency_AsARunWouldTakeThem_WithNoClaimDetail_DE057()
    {
        var tenant = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(tenant, "AW" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant());
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        var (inside, outside) = (await Membership(rows, tenant, "AW-IN"), await Membership(rows, tenant, "AW-OUT"));
        var oldest = DateTimeOffset.UtcNow.AddDays(-3);
        await Claim(rows, tenant, inside, "PROVIDER", "PR-1", "ZAR", 120.50m, oldest);
        await Claim(rows, tenant, inside, "PROVIDER", "PR-2", "ZAR", 79.50m, DateTimeOffset.UtcNow.AddDays(-1));
        await Claim(rows, tenant, outside, "MEMBER", null, "USD", 40m, DateTimeOffset.UtcNow.AddHours(-2));

        // Not what a run would take: already in a run, a provider claim with no provider, nothing to pay, and not yet approved for payment.
        var run = await rows.Insert(tenant, "health.provider_payment_run", ("run_code", "AW-RUN"), ("status", "RELEASED"));
        await Claim(rows, tenant, inside, "PROVIDER", "PR-1", "ZAR", 500m, oldest.AddDays(-1), run: run);
        await Claim(rows, tenant, inside, "PROVIDER", null, "ZAR", 500m, oldest.AddDays(-1));
        await Claim(rows, tenant, inside, "PROVIDER", "PR-1", "ZAR", 0m, oldest.AddDays(-1));
        await Claim(rows, tenant, inside, "PROVIDER", "PR-1", "ZAR", 500m, null, status: "ADJUDICATED");

        await fixture.Database.UserWithPermissions(tenant, "aw-finance", HealthPermissions.RunRead);
        var all = await Read(factory.ClientFor(tenant, "aw-finance"));
        all.GetProperty("allInYourScope").GetBoolean().ShouldBeTrue();
        var totals = all.GetProperty("totals").EnumerateArray().Select(t => (t.GetProperty("currency").GetString(), t.GetProperty("claimCount").GetInt32(),
            t.GetProperty("amount").GetDecimal())).ToList();
        totals.ShouldBe([("USD", 1, 40m), ("ZAR", 2, 200m)]);
        var zar = all.GetProperty("totals").EnumerateArray().Single(t => t.GetProperty("currency").GetString() == "ZAR");
        zar.GetProperty("oldestApprovedAt").GetDateTimeOffset().ShouldBe(oldest, TimeSpan.FromSeconds(1));
        zar.EnumerateObject().Select(p => p.Name).ShouldBe(["currency", "claimCount", "amount", "oldestApprovedAt"], ignoreOrder: true, "no claim, member, provider or medical detail");

        // F103: a reader scoped to one product sees the same totals, and that some are outside the scope (so a run's calculation would refuse them).
        var scoped = await fixture.Database.UserWithPermissions(tenant, "aw-scoped", HealthPermissions.RunRead);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['AW-IN'] WHERE user_id = @u", ("u", scoped));
        (await Read(factory.ClientFor(tenant, "aw-scoped"))).GetProperty("allInYourScope").GetBoolean().ShouldBeFalse();

        await fixture.Database.UserWithPermissions(tenant, "aw-none", HealthPermissions.ClaimRead);
        (await factory.ClientFor(tenant, "aw-none").GetAsync(Path)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<JsonElement> Read(HttpClient client)
    {
        var response = await client.GetAsync(Path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Json();
    }

    private static Task<Guid> Membership(RowFiller rows, Guid tenant, string product) => rows.Insert(tenant, "health.membership", ("status", "ACTIVE"),
        ("product_code", product), ("member_number", $"AW{Random.Shared.Next(1_000_000, 9_999_999)}"), ("principal_party_id", Guid.CreateVersion7()));

    private static Task<Guid> Claim(RowFiller rows, Guid tenant, Guid membership, string source, string? provider, string currency, decimal paid,
        DateTimeOffset? approvedAt, Guid? run = null, string status = "APPROVED_FOR_PAYMENT") =>
        rows.Insert(tenant, "health.medical_claim", ("membership_id", membership), ("patient_party_id", Guid.CreateVersion7()),
            ("claim_number", $"AW{Random.Shared.Next(10_000_000, 99_999_999)}"), ("source", source), ("status", status), ("currency", currency),
            ("total_claimed", paid), ("total_paid", paid), ("approved_at", (object?)approvedAt ?? DBNull.Value), ("payment_run_id", (object?)run ?? DBNull.Value),
            ("provider_id", (object?)provider ?? DBNull.Value));
}
