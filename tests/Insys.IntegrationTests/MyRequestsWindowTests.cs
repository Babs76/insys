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
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Contracts.Approvals;
using Insys.General.Contracts;
using Insys.Workflow.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// WFL-007 (Ade's decisions record of 2 January 2027, row Slice 3; OQ-232 slice 3): requesters see their own requests and outcomes for a configurable
/// number of days, 30 by default, as tenant static data (workflow.cfg_requester_window). Older approvals leave only the default list: they stay findable by
/// status, with includeOlder and by ID. A waiting approval is never out of the window, and another tenant's window doesn't apply.
/// </summary>
public sealed class MyRequestsWindowTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Mine = "/api/v1/workflow/approvals/mine";
    private static readonly DateOnly From = TestClock.Today.AddDays(-30);
    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync() => _factory = await fixture.Host();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TheDefaultList_HoldsWhatWaitsAndWhatWasDecidedWithinThirtyDays_AndOlderApprovalsStayFindable_WFL007()
    {
        var (tenant, client, maker) = await Requester("rw-default");
        var waiting = await Requested(tenant, maker);
        var recent = await Decided(tenant, maker, "APPROVED", daysAgo: 10);
        var old = await Decided(tenant, maker, "APPROVED", daysAgo: 40);
        var rejectedOld = await Decided(tenant, maker, "REJECTED", daysAgo: 31);
        var notApplied = await Decided(tenant, maker, "NOT_APPLIED", daysAgo: 90);

        var listed = await Ids(client, Mine);
        listed.ShouldContain(waiting, "a waiting approval is never out of the window");
        listed.ShouldContain(recent);
        listed.ShouldContain(notApplied, "granted but not applied: still the requester's to follow");
        listed.ShouldNotContain(old, "decided 40 days ago: out of the 30-day default window");
        listed.ShouldNotContain(rejectedOld);

        // Still findable: by status, with includeOlder, and by ID.
        (await Ids(client, $"{Mine}?status=Approved")).ShouldBe([recent, old], ignoreOrder: true);
        (await Ids(client, $"{Mine}?status=Rejected")).ShouldBe([rejectedOld]);
        (await Ids(client, $"{Mine}?includeOlder=true")).ShouldBe([waiting, recent, old, rejectedOld, notApplied], ignoreOrder: true);
        (await client.GetAsync($"{Mine}/{old}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheWindow_IsTheTenantsStaticData_AndAnotherTenantsWindowNeverApplies_WFL007()
    {
        var (tenant, client, maker) = await Requester("rw-sixty");
        await fixture.Database.SeedStatic(tenant, "workflow.cfg_requester_window", "EFFECTIVE", "DEFAULT", From, ("setting_code", "DEFAULT"), ("window_days", 60));
        var forty = await Decided(tenant, maker, "APPROVED", daysAgo: 40);
        var seventy = await Decided(tenant, maker, "APPROVED", daysAgo: 70);
        var listed = await Ids(client, Mine);
        listed.ShouldContain(forty, "the tenant's window is 60 days");
        listed.ShouldNotContain(seventy);

        // A short window in another tenant changes nothing for this one's requesters, nor this one's for theirs.
        var (other, otherClient, otherMaker) = await Requester("rw-other");
        await fixture.Database.SeedStatic(other, "workflow.cfg_requester_window", "EFFECTIVE", "DEFAULT", From, ("setting_code", "DEFAULT"), ("window_days", 1));
        var tenDays = await Decided(other, otherMaker, "APPROVED", daysAgo: 10);
        (await Ids(otherClient, Mine)).ShouldNotContain(tenDays, "their own window is one day");
        (await Ids(client, Mine)).ShouldContain(forty);
        (await Ids(otherClient, $"{Mine}?includeOlder=true")).ShouldBe([tenDays], "a requester sees only their own, in their own tenant");

        // Tenant static data under forced row-level security.
        (await fixture.Database.ScalarAsOwner<bool>("SELECT relforcerowsecurity FROM pg_class WHERE oid = 'workflow.cfg_requester_window'::regclass")).ShouldBeTrue();
    }

    private async Task<(Guid Tenant, HttpClient Client, Guid Maker)> Requester(string name)
    {
        var db = fixture.Database;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Guid.CreateVersion7();
        await db.SeedTenant(tenant, "RW" + suffix.ToUpperInvariant());
        await db.SeedStatic(tenant, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", From, ("tenant", "RW" + suffix.ToUpperInvariant()), ("base_currency", "ZAR"),
            ("languages", new[] { "en" }), ("default_language", "en"), ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        var maker = await db.UserWithPermissions(tenant, $"{name}-{suffix}", WorkflowPermissions.OwnApprovalRead, WorkflowPermissions.OwnApprovalWithdraw);
        return (tenant, _factory.ClientFor(tenant, $"{name}-{suffix}"), maker);
    }

    /// <summary>An approval the maker asked for, delivered to Workflow as the outbox would; still waiting.</summary>
    private async Task<Guid> Requested(Guid tenant, Guid maker)
    {
        var refId = Guid.CreateVersion7();
        var requested = new ApprovalRequested(GeneralApprovals.EndorsementBusinessRefType, refId, GeneralApprovals.EndorsementApprovalType, maker, 100m, "ZAR", "Window test");
        await _factory.Services.GetRequiredService<IEventBus>().Publish(new EventEnvelope(Guid.CreateVersion7(), tenant, "workflow.ApprovalRequested", 1,
            DateTimeOffset.UtcNow, "WindowTest", refId, Guid.CreateVersion7(), null, JsonSerializer.SerializeToElement(requested, JsonSerializerOptions.Web)),
            CancellationToken.None);
        return await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_id = @r", ("t", tenant), ("r", refId));
    }

    /// <summary>One decided some days ago: no API backdates a decision, so an owner update stands for the time passed.</summary>
    private async Task<Guid> Decided(Guid tenant, Guid maker, string status, int daysAgo)
    {
        var id = await Requested(tenant, maker);
        await fixture.Database.ExecuteAsOwner("""
            UPDATE workflow.approval SET status = @s, decision = CASE WHEN @s = 'REJECTED' THEN 'REJECTED' ELSE 'APPROVED' END, checker_id = gen_random_uuid(),
                   decided_at = now() - make_interval(days => @d), not_applied_by = CASE WHEN @s = 'NOT_APPLIED' THEN 'General' END,
                   not_applied_at = CASE WHEN @s = 'NOT_APPLIED' THEN now() END
            WHERE tenant_id = @t AND id = @a
            """, ("s", status), ("d", daysAgo), ("t", tenant), ("a", id));
        return id;
    }

    private static async Task<List<Guid>> Ids(HttpClient client, string url)
    {
        var response = await client.GetAsync(url.Contains('?') ? $"{url}&limit=200" : $"{url}?limit=200");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return [.. (await response.Json()).GetProperty("items").EnumerateArray().Select(a => a.GetProperty("id").GetGuid())];
    }
}
