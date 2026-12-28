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
using Insys.Documents.Contracts;
using Insys.Testing;
using Shouldly;

namespace Insys.IntegrationTests;

/// <summary>
/// DE-033, DE-034: documents across business records that need someone are listed by reason: past their retention with no legal hold (ready to dispose
/// of), or an upload the scanner failed on five times (kept in quarantine), within the caller's scope.
/// </summary>
public sealed class DocumentWorkListTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;
    private const string In = "DE033-IN", Out = "DE033-OUT";

    [Fact]
    public async Task DocumentsPastRetentionOrFailedScans_AreListedByReason_WithinScope_DE033_DE034()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "de033-all", [DocumentPermissions.DocumentRead]);
        var scopedUser = await fixture.Database.UserWithPermissions(T, "de033-scoped", [DocumentPermissions.DocumentRead]);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY[@p] WHERE user_id = @u", ("p", In), ("u", scopedUser));
        var all = factory.ClientFor(T, "de033-all");
        var scoped = factory.ClientFor(T, "de033-scoped");
        var past = new DateOnly(2020, 1, 31);

        var expired = await Document(rows, ("retention_until", past));
        var expiredOut = await Document(rows, ("retention_until", past), ("is_scoped", true), ("product_code", Out));
        var expiredIn = await Document(rows, ("retention_until", past), ("is_scoped", true), ("product_code", In));
        var held = await Document(rows, ("retention_until", past), ("legal_hold", true));
        var kept = await Document(rows, ("retention_until", new DateOnly(2099, 1, 1)));
        var disposed = await Document(rows, ("retention_until", past), ("status", "DISPOSED"), ("disposed_at", DateTimeOffset.UtcNow));
        var quarantined = await Document(rows, ("scan_status", "PENDING"), ("scan_attempts", 5));
        var stillTrying = await Document(rows, ("scan_status", "PENDING"), ("scan_attempts", 2));

        async Task<List<Guid>> Listed(HttpClient client, string reason)
        {
            var seen = new List<Guid>();
            string? cursor = null;
            do
            {
                var response = await client.GetAsync($"/api/v1/documents/documents/needing-action?reason={reason}&limit=100{(cursor is null ? "" : $"&cursor={cursor}")}");
                response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
                var page = await response.Json();
                seen.AddRange(page.GetProperty("items").EnumerateArray().Select(d => d.GetProperty("id").GetGuid()));
                cursor = page.GetProperty("nextCursor").GetString() is { } next ? Uri.EscapeDataString(next) : null;
            }
            while (cursor is not null);
            return seen;
        }

        var retention = await Listed(all, "RETENTION_ENDED");
        foreach (var id in new[] { expired, expiredOut, expiredIn })
        {
            retention.ShouldContain(id);
        }

        foreach (var id in new[] { held, kept, disposed, quarantined, stillTrying })
        {
            retention.ShouldNotContain(id);
        }

        var scans = await Listed(all, "SCAN_FAILED");
        scans.ShouldContain(quarantined);
        scans.ShouldNotContain(stillTrying, "the scan job still tries it");
        scans.ShouldNotContain(expired);

        var inScope = await Listed(scoped, "RETENTION_ENDED");
        inScope.ShouldContain(expiredIn);
        inScope.ShouldContain(expired, "an unscoped document keeps its classification only");
        inScope.ShouldNotContain(expiredOut, "its record is outside the caller's scope");

        (await all.GetAsync("/api/v1/documents/documents/needing-action?reason=OLD")).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    private static async Task<Guid> Document(RowFiller rows, params (string, object)[] values) =>
        await rows.Insert(T, "document.document", [("business_ref_type", "PARTY"), ("business_ref_id", Guid.NewGuid()), ("sha256", new string('a', 64)),
            ("scan_status", "CLEAN"), ("is_scoped", false), .. values]);
}
