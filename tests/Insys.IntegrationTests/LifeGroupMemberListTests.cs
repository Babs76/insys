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
using Insys.Life.Contracts;
using Insys.Testing;
using Shouldly;

namespace Insys.IntegrationTests;

/// <summary>DE-054: group members are listed across schemes, so the members whose cover waits for evidence are on a work list, within the caller's scope.</summary>
public sealed class LifeGroupMemberListTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;
    private const string In = "DE054-LIN", Out = "DE054-LOUT";

    [Fact]
    public async Task GroupMembersAcrossSchemes_FilterByEvidenceStatusAndCurrent_OnSchemesWithinScope_DE054()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "de054-life-all", [LifePermissions.SchemeRead]);
        var scopedUser = await fixture.Database.UserWithPermissions(T, "de054-life-scoped", [LifePermissions.SchemeRead]);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY[@p] WHERE user_id = @u", ("p", In), ("u", scopedUser));
        var all = factory.ClientFor(T, "de054-life-all");
        var scoped = factory.ClientFor(T, "de054-life-scoped");

        var inside = await rows.Insert(T, "life.group_scheme", ("product_code", In), ("status", "ACTIVE"), ("currency", "ZAR"));
        var outside = await rows.Insert(T, "life.group_scheme", ("product_code", Out), ("status", "ACTIVE"), ("currency", "ZAR"));
        var waiting = await Member(rows, inside, "REQUIRED", left: false, cover: 900000m);
        var accepted = await Member(rows, inside, "ACCEPTED", left: false, cover: 800000m);
        var gone = await Member(rows, inside, "REQUIRED", left: true, cover: 700000m);
        var waitingOut = await Member(rows, outside, "REQUIRED", left: false, cover: 600000m);

        async Task<List<Guid>> Ids(HttpClient client, string query)
        {
            var seen = new List<Guid>();
            string? cursor = null;
            do
            {
                var response = await client.GetAsync($"/api/v1/life/group-members?{query}&limit=1{(cursor is null ? "" : $"&cursor={cursor}")}");
                response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
                var page = await response.Json();
                seen.AddRange(page.GetProperty("items").EnumerateArray().Select(m => m.GetProperty("id").GetGuid()));
                cursor = page.GetProperty("nextCursor").GetString() is { } next ? Uri.EscapeDataString(next) : null;
            }
            while (cursor is not null);
            return seen;
        }

        (await Ids(all, $"schemeId={inside}")).ShouldBe(new[] { waiting, accepted, gone }.Order().ToList());
        (await Ids(all, $"schemeId={inside}&evidenceStatus=REQUIRED&current=true")).ShouldBe([waiting]);
        (await Ids(all, $"schemeId={inside}&current=false")).ShouldBe([gone]);
        var waitingEverywhere = await Ids(all, "evidenceStatus=REQUIRED&current=true");
        waitingEverywhere.ShouldContain(waiting);
        waitingEverywhere.ShouldContain(waitingOut);
        var waitingInScope = await Ids(scoped, "evidenceStatus=REQUIRED&current=true");
        waitingInScope.ShouldContain(waiting);
        waitingInScope.ShouldNotContain(waitingOut, "its scheme is outside the caller's scope");

        var item = (await (await all.GetAsync($"/api/v1/life/group-members?schemeId={inside}&evidenceStatus=ACCEPTED")).Json()).GetProperty("items")[0];
        (item.GetProperty("schemeId").GetGuid(), item.GetProperty("coverAmount").GetDecimal(), item.GetProperty("currency").GetString(), item.GetProperty("evidenceStatus").GetString())
            .ShouldBe((inside, 800000m, "ZAR", "ACCEPTED"));
        item.TryGetProperty("annualSalary", out _).ShouldBeFalse("the salary is on the scheme, not the list");
        (await all.GetAsync("/api/v1/life/group-members?evidenceStatus=PENDING")).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    private static async Task<Guid> Member(RowFiller rows, Guid scheme, string evidence, bool left, decimal cover)
    {
        (string, object)[] values = [("scheme_id", scheme), ("category_code", "STAFF"), ("cover_amount", cover), ("evidence_status", evidence),
            ("joined_on", new DateOnly(2026, 1, 1))];
        return await rows.Insert(T, "life.group_member", left ? [.. values, ("left_on", new DateOnly(2026, 6, 1))] : values);
    }
}
