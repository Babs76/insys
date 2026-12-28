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
using Insys.Sales.Contracts;
using Insys.Testing;
using Npgsql;

namespace Insys.IntegrationTests;

/// <summary>
/// The Sales module, slice 1 (A-001 design note (b); SAL-001 to SAL-004) through the API: prospects of parties holding the PROSPECT role,
/// opportunities through the tenant's pipeline with days in each stage, assignment, lost reasons, and the rules every create and change keeps.
/// </summary>
public sealed class SalesTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;
    private static readonly Guid Other = DatabaseFixture.TenantB;
    private static readonly DateOnly From = new(2026, 1, 1);
    private const string Product = "SAL-GMOT";

    private static readonly string[] AllPermissions =
    [
        SalesPermissions.ProspectRead, SalesPermissions.ProspectCreate, SalesPermissions.ProspectAssign, SalesPermissions.OpportunityRead,
        SalesPermissions.OpportunityCreate, SalesPermissions.OpportunityUpdate, SalesPermissions.OpportunityAssign,
    ];

    [Fact]
    public async Task AProspect_IsAPartyWithThePROSPECTRole_WithItsSourceChannelOwnerAndTeam_SAL001_SAL003()
    {
        var (client, officer) = await World(T, "sal-maker");
        var colleague = await fixture.Database.UserWithPermissions(T, "sal-colleague", SalesPermissions.ProspectRead);
        var notAProspect = await Party(T, role: null);

        var refused = await Create(client, "/api/v1/sales/prospects", new { partyId = notAProspect, sourceCode = "REFERRAL", channelCode = "DIRECT" });
        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await refused.Code()).ShouldBe("SALES_PROSPECT_ROLE_MISSING", "a prospect is a party role (SAL-001)");

        var party = await Party(T, role: "PROSPECT");
        var unknownSource = await Create(client, "/api/v1/sales/prospects", new { partyId = party, sourceCode = "NOPE", channelCode = "DIRECT" });
        (await unknownSource.Code()).ShouldBe("SALES_CODE_NOT_IN_FORCE");

        var created = await Create(client, "/api/v1/sales/prospects", new { partyId = party, sourceCode = "REFERRAL", channelCode = "DIRECT", teamCode = "CORPORATE" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var prospect = await created.Json();
        DocumentedSchema.ResponseProblems(prospect, "core", "SalesCreateProspect").ShouldBeEmpty();
        prospect.GetProperty("ownerUserId").GetGuid().ShouldBe(officer, "the caller owns it unless another owner is given");
        prospect.GetProperty("teamCode").GetString().ShouldBe("CORPORATE");
        var id = prospect.GetProperty("id").GetGuid();

        (await (await Create(client, "/api/v1/sales/prospects", new { partyId = party, sourceCode = "REFERRAL", channelCode = "DIRECT" })).Code())
            .ShouldBe("SALES_PROSPECT_EXISTS");

        var read = await client.GetAsync($"/api/v1/sales/prospects/{id}");
        var etag = read.ETag();
        var reassigned = await client.Send(HttpMethod.Post, $"/api/v1/sales/prospects/{id}/assign", new { ownerUserId = colleague, teamCode = (string?)null }, ifMatch: etag,
            raw: true);
        reassigned.StatusCode.ShouldBe(HttpStatusCode.OK, await reassigned.Content.ReadAsStringAsync());
        (await reassigned.Json()).GetProperty("ownerUserId").GetGuid().ShouldBe(colleague);
        reassigned.ETag().ShouldNotBe(etag);

        var page = await (await client.GetAsync($"/api/v1/sales/prospects?ownerUserId={colleague}")).Json();
        DocumentedSchema.ResponseProblems(page, "core", "SalesListProspects").ShouldBeEmpty();
        page.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("id").GetGuid()).ShouldBe([id]);
        await (await fixture.Host()).DrainOutbox();
        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND event_type = 'SALES' AND operation = 'AssignProspect' AND target_id = @id
            """, ("t", T), ("id", id.ToString()))).ShouldBe(1L, "a reassignment is audited");
    }

    [Fact]
    public async Task AnOpportunity_MovesThroughThePipeline_WithDaysInEachStage_AndIsLostOnlyWithAReason_SAL002_SAL004()
    {
        var (client, officer) = await World(T, "sal-pipeline");
        var party = await Party(T, role: null);

        var created = await Create(client, "/api/v1/sales/opportunities",
            new { partyId = party, productCode = Product, expectedPremium = 12_345.67m, currency = "ZAR", teamCode = "CORPORATE" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var opportunity = await created.Json();
        DocumentedSchema.ResponseProblems(opportunity, "core", "SalesCreateOpportunity").ShouldBeEmpty();
        var id = opportunity.GetProperty("id").GetGuid();
        opportunity.GetProperty("stageCode").GetString().ShouldBe("LEAD", "it starts at the first OPEN stage by order");
        opportunity.GetProperty("expectedPremium").GetDecimal().ShouldBe(12_345.67m);
        opportunity.GetProperty("currency").GetString().ShouldBe("ZAR");
        opportunity.GetProperty("ownerUserId").GetGuid().ShouldBe(officer);
        var etag = created.ETag();

        var qualified = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/stage", new { stageCode = "QUALIFIED" }, ifMatch: etag, raw: true);
        qualified.StatusCode.ShouldBe(HttpStatusCode.OK, await qualified.Content.ReadAsStringAsync());
        etag = qualified.ETag();

        var noReason = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/stage", new { stageCode = "LOST" }, ifMatch: etag, raw: true);
        noReason.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await noReason.Code()).ShouldBe("SALES_LOST_REASON_REQUIRED", "a lost opportunity records a reason (SAL-004)");
        var retiredReason = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/lost", new { lostReasonCode = "OLD_REASON" }, ifMatch: etag, raw: true);
        (await retiredReason.Code()).ShouldBe("SALES_LOST_REASON_REQUIRED", "a reason in force");

        // Days in each stage come from the business dates the stages were entered (ADR-025): the first stage was entered ten days ago.
        await fixture.Database.ExecuteAsOwner("""
            UPDATE sales.opportunity_stage_entry SET entered_on = entered_on - 10 WHERE tenant_id = @t AND opportunity_id = @id AND stage_code = 'LEAD'
            """, ("t", T), ("id", id));
        var read = await (await client.GetAsync($"/api/v1/sales/opportunities/{id}")).Json();
        DocumentedSchema.ResponseProblems(read, "core", "SalesGetOpportunity").ShouldBeEmpty();
        var stages = read.GetProperty("stages").EnumerateArray().Select(s => (s.GetProperty("stageCode").GetString(), s.GetProperty("days").GetInt32())).ToList();
        stages.ShouldBe([("LEAD", 10), ("QUALIFIED", 0)]);
        read.GetProperty("daysInStage").GetInt32().ShouldBe(0);

        var lost = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/lost", new { lostReasonCode = "PRICE" }, ifMatch: etag, raw: true);
        lost.StatusCode.ShouldBe(HttpStatusCode.OK, await lost.Content.ReadAsStringAsync());
        var closed = await lost.Json();
        (closed.GetProperty("stageCode").GetString(), closed.GetProperty("lostReasonCode").GetString(), closed.GetProperty("closed").GetBoolean()).ShouldBe(("LOST", "PRICE", true));

        var reopened = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/stage", new { stageCode = "QUALIFIED" }, ifMatch: lost.ETag(), raw: true);
        (await reopened.Code()).ShouldBe("SALES_OPPORTUNITY_CLOSED");

        var list = await (await client.GetAsync($"/api/v1/sales/opportunities?partyId={party}&open=false")).Json();
        DocumentedSchema.ResponseProblems(list, "core", "SalesListOpportunities").ShouldBeEmpty();
        list.GetProperty("items").EnumerateArray().Single().GetProperty("stageKind").GetString().ShouldBe("LOST");
        (await (await client.GetAsync($"/api/v1/sales/opportunities?partyId={party}&open=true")).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);

        var events = await Events(T, id);
        events.ShouldBe(["sales.OpportunityCreated", "sales.OpportunityStageChanged", "sales.OpportunityStageChanged", "sales.OpportunityLost"],
            ignoreOrder: true, "each change writes its events to sales.outbox_event in its own transaction");
    }

    [Fact]
    public async Task AWonOpportunity_RaisesWon_AndIsReassignedWithIfMatch_SAL002_SAL003()
    {
        var (client, _) = await World(T, "sal-won");
        var colleague = await fixture.Database.UserWithPermissions(T, "sal-won-colleague", SalesPermissions.OpportunityRead);
        var opportunity = await (await Create(client, "/api/v1/sales/opportunities",
            new { partyId = await Party(T, role: null), productCode = Product, expectedPremium = 500m, currency = "ZAR" })).Json();
        var id = opportunity.GetProperty("id").GetGuid();

        var won = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/stage", new { stageCode = "WON" }, ifMatch: "\"1\"", raw: true);
        won.StatusCode.ShouldBe(HttpStatusCode.OK, await won.Content.ReadAsStringAsync());
        var assigned = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/assign", new { ownerUserId = colleague, teamCode = "CORPORATE" },
            ifMatch: won.ETag(), raw: true);
        assigned.StatusCode.ShouldBe(HttpStatusCode.OK, await assigned.Content.ReadAsStringAsync());
        (await assigned.Json()).GetProperty("ownerUserId").GetGuid().ShouldBe(colleague);

        var notAUser = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/assign", new { ownerUserId = Guid.CreateVersion7() }, ifMatch: assigned.ETag(),
            raw: true);
        (await notAUser.Code()).ShouldBe("SALES_OWNER_NOT_ACTIVE");
        (await Events(T, id)).ShouldBe(["sales.OpportunityCreated", "sales.OpportunityStageChanged", "sales.OpportunityWon"], ignoreOrder: true);
    }

    [Fact]
    public async Task AChange_WithAStaleIfMatch_Is412_AndWithoutOne_Is428_DBA011()
    {
        var (client, _) = await World(T, "sal-ifmatch");
        var created = await Create(client, "/api/v1/sales/opportunities",
            new { partyId = await Party(T, role: null), productCode = Product, expectedPremium = 1_000m, currency = "ZAR" });
        var id = (await created.Json()).GetProperty("id").GetGuid();
        var stale = created.ETag();
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/stage", new { stageCode = "QUALIFIED" }, ifMatch: stale, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var crossed = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/stage", new { stageCode = "QUOTED" }, ifMatch: stale, raw: true);
        crossed.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/stage", new { stageCode = "QUOTED" }, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        (await (await client.GetAsync($"/api/v1/sales/opportunities/{id}")).Json()).GetProperty("stageCode").GetString().ShouldBe("QUALIFIED", "nothing was written");
    }

    [Fact]
    public async Task ACreate_NeedsAnIdempotencyKey_AndItsReplay_CreatesNothingMore_INT003()
    {
        var (client, _) = await World(T, "sal-idem");
        var party = await Party(T, role: null);
        var body = new { partyId = party, productCode = Product, expectedPremium = 2_000m, currency = "ZAR" };

        var noKey = await client.Send(HttpMethod.Post, "/api/v1/sales/opportunities", body, raw: true);
        noKey.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await noKey.Code()).ShouldBe("IDEMPOTENCY_KEY_REQUIRED");

        var key = Guid.NewGuid().ToString();
        var first = await Post(client, "/api/v1/sales/opportunities", body, key);
        var second = await Post(client, "/api/v1/sales/opportunities", body, key);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await second.Json()).GetProperty("id").GetGuid().ShouldBe((await first.Json()).GetProperty("id").GetGuid());
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM sales.opportunity WHERE tenant_id = @t AND party_id = @p", ("t", T), ("p", party))).ShouldBe(1L);
    }

    [Fact]
    public async Task AnotherTenant_NeitherReadsNorChanges_AnOpportunity_AndRowLevelSecurityHidesItsRows_TEN004()
    {
        var (client, _) = await World(T, "sal-tenant-a");
        var (otherClient, _) = await World(Other, "sal-tenant-b");
        var created = await Create(client, "/api/v1/sales/opportunities",
            new { partyId = await Party(T, role: null), productCode = Product, expectedPremium = 3_000m, currency = "ZAR" });
        var id = (await created.Json()).GetProperty("id").GetGuid();

        (await otherClient.GetAsync($"/api/v1/sales/opportunities/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await otherClient.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/stage", new { stageCode = "QUALIFIED" }, ifMatch: "\"1\"", raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await (await otherClient.GetAsync("/api/v1/sales/opportunities?limit=200")).Json()).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetGuid()).ShouldNotContain(id);

        // As the module's own role, with the other tenant set: forced row-level security returns none of tenant A's rows.
        await using var connection = new NpgsqlConnection(fixture.Database.ConnectionFor("insys_sales"));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", connection, transaction))
        {
            set.Parameters.AddWithValue("t", Other.ToString());
            await set.ExecuteScalarAsync();
        }

        foreach (var table in new[] { "sales.opportunity", "sales.opportunity_stage_entry", "sales.outbox_event" })
        {
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM {table} WHERE tenant_id = @t", connection, transaction);
            count.Parameters.AddWithValue("t", T);
            ((long)(await count.ExecuteScalarAsync())!).ShouldBe(0L, table);
        }
    }

    [Fact]
    public async Task TheStageHistory_IsInsertOnly_ForTheModuleRole_SAL002()
    {
        foreach (var privilege in new[] { "UPDATE", "DELETE" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_sales', 'sales.opportunity_stage_entry', '{privilege}')")).ShouldBeFalse(privilege);
        }

        (await fixture.Database.ScalarAsOwner<bool>("SELECT has_table_privilege('insys_sales', 'sales.opportunity_stage_entry', 'INSERT')")).ShouldBeTrue();
    }

    /// <summary>A user with every Sales permission in the tenant, the tenant's pipeline (LEAD, QUALIFIED, QUOTED, WON, LOST), codes and a product on sale.</summary>
    private async Task<(HttpClient Client, Guid UserId)> World(Guid tenant, string subject)
    {
        var factory = await fixture.Host();
        var db = fixture.Database;
        foreach (var (code, order, kind) in new[] { ("LEAD", 1, "OPEN"), ("QUALIFIED", 2, "OPEN"), ("QUOTED", 3, "QUOTATION"), ("WON", 4, "WON"), ("LOST", 5, "LOST") })
        {
            await db.SeedStatic(tenant, "sales.cfg_pipeline_stages", "EFFECTIVE", code, From, ("stage_code", code), ("name", code), ("stage_order", order), ("stage_kind", kind));
        }

        await db.SeedStatic(tenant, "sales.cfg_lost_reasons", "EFFECTIVE", "PRICE", From, ("reason_code", "PRICE"), ("name", "Price"));
        await db.SeedStatic(tenant, "sales.cfg_lost_reasons", "RETIRED", "OLD_REASON", From, ("reason_code", "OLD_REASON"), ("name", "No longer used"));
        await db.SeedStatic(tenant, "sales.cfg_prospect_sources", "EFFECTIVE", "REFERRAL", From, ("source_code", "REFERRAL"), ("name", "Referral"));
        await db.SeedStatic(tenant, "sales.cfg_sales_channels", "EFFECTIVE", "DIRECT", From, ("channel_code", "DIRECT"), ("name", "Direct"));
        await db.SeedStatic(tenant, "sales.cfg_sales_teams", "EFFECTIVE", "CORPORATE", From, ("team_code", "CORPORATE"), ("name", "Corporate"));
        await db.ExecuteAsOwner("""
            INSERT INTO product.cfg_product_definitions_and_versions (tenant_id, id, code, version, effective_from, record_status, created_by, change_reason,
                                                                     product_code, domain, name, coverages, family_code, class_code, cover_starts_on)
            SELECT @t, gen_random_uuid(), @p, 1, @from, 'PUBLISHED', 'seed', 'published', @p, 'GENERAL', 'Motor', @coverages, 'GEN-MOTOR', 'MOTOR', 'ISSUE'
            WHERE NOT EXISTS (SELECT 1 FROM product.cfg_product_definitions_and_versions WHERE tenant_id = @t AND code = @p)
            """, ("t", tenant), ("p", Product), ("from", From), ("coverages", new[] { "OWN_DAMAGE" }));
        var user = await db.UserWithPermissions(tenant, subject, AllPermissions);
        return (factory.ClientFor(tenant, subject), user);
    }

    private async Task<Guid> Party(Guid tenant, string? role)
    {
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        var party = await rows.Insert(tenant, "party.party", ("status_code", "ACTIVE"), ("party_kind", "INDIVIDUAL"), ("display_name", "Sales test party"));
        if (role is not null)
        {
            await rows.Insert(tenant, "party.party_role", ("party_id", party), ("role_code", role), ("domain", "LIFE"), ("context_type", "SALES"),
                ("context_id", Guid.CreateVersion7()), ("valid_from", From));
        }

        return party;
    }

    private static Task<HttpResponseMessage> Create(HttpClient client, string url, object body) => Post(client, url, body, Guid.NewGuid().ToString());

    private static async Task<HttpResponseMessage> Post(HttpClient client, string url, object body, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = System.Net.Http.Json.JsonContent.Create(body) };
        request.Options.Set(TestPreconditionsHandler.Raw, true);
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private async Task<List<string>> Events(Guid tenant, Guid opportunity)
    {
        var types = await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(event_type, ',') FROM sales.outbox_event
            WHERE tenant_id = @t AND aggregate_id = @id AND event_type LIKE 'sales.%'
            """, ("t", tenant), ("id", opportunity));
        return types?.Split(',').ToList() ?? [];
    }
}
