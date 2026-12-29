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
using Insys.BuildingBlocks.Contracts.StaticData;
using Insys.General.Contracts;
using Insys.Integration.Infrastructure.Parking;
using Insys.Life.Contracts;
using Insys.Sales.Contracts;
using Insys.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.IntegrationTests;

/// <summary>
/// The Sales module (A-001 design note (b)) through the API and its consumers. Slice 1 (SAL-001 to SAL-004): prospects of parties holding the PROSPECT role,
/// opportunities through the tenant's pipeline with days in each stage, assignment, lost reasons, and the rules every create and change keeps. Slice 2
/// (SAL-002, SAL-005): links to General quotes and Life proposals, won from their policies' events, and renewals due into the pipeline. Slice 3 (SAL-006,
/// SAL-007): tenders with closing dates, reminders and outcome, and targets compared with actual production from policy events. Slice 4 (SAL-009, SAL-010,
/// SAL-012): segments and cross-sell lists over the policies customers hold, and campaigns and greetings sent through Communications with marketing consent,
/// credited with leads, opportunities, quotes and policies.
/// </summary>
public sealed class SalesTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;
    private static readonly Guid Other = DatabaseFixture.TenantB;
    private static readonly DateOnly From = new(2026, 1, 1);
    private const string Product = "SAL-GMOT";
    private const string LifeProduct = "SAL-LTRM";
    private const string Consumer = "sales.SalesPipelineEvents";
    private const string ProductionConsumer = "sales.SalesProductionEvents";
    private const string HoldingConsumer = "sales.SalesHoldingEvents";

    private static readonly string[] AllPermissions =
    [
        SalesPermissions.ProspectRead, SalesPermissions.ProspectCreate, SalesPermissions.ProspectAssign, SalesPermissions.OpportunityRead,
        SalesPermissions.OpportunityCreate, SalesPermissions.OpportunityUpdate, SalesPermissions.OpportunityAssign, SalesPermissions.TenderRead, SalesPermissions.TenderCreate,
        SalesPermissions.TenderUpdate, SalesPermissions.TargetRead, SalesPermissions.TargetCreate, SalesPermissions.TargetUpdate, SalesPermissions.SegmentRead,
        SalesPermissions.SegmentCreate, SalesPermissions.SegmentUpdate, SalesPermissions.CampaignRead, SalesPermissions.CampaignCreate, SalesPermissions.CampaignLaunch,
        SalesPermissions.CampaignCancel,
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

        foreach (var table in new[] { "sales.opportunity", "sales.opportunity_stage_entry", "sales.outbox_event", "sales.tender", "sales.target", "sales.production_entry" })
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

    [Fact]
    public async Task ALinkedQuote_MovesTheOpportunityToQuotation_AndThePolicyIssuedFromAnyOfItsVersions_WinsIt_OnceOnReplay_SAL002()
    {
        var (client, _) = await World(T, "sal-link-general");
        var party = await Party(T, role: null);
        var (id, etag) = await NewOpportunity(client, party);
        var number = "SQ-" + Guid.CreateVersion7().ToString("N")[^8..];
        var first = await GeneralQuote(T, party, number, 1);
        var second = await GeneralQuote(T, party, number, 2);

        var linked = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/quotes", new { domain = "GENERAL", quoteId = first }, ifMatch: etag, raw: true);
        linked.StatusCode.ShouldBe(HttpStatusCode.OK, await linked.Content.ReadAsStringAsync());
        var view = await linked.Json();
        DocumentedSchema.ResponseProblems(view, "core", "SalesLinkOpportunityQuote").ShouldBeEmpty();
        (view.GetProperty("stageCode").GetString(), view.GetProperty("stageKind").GetString()).ShouldBe(("QUOTED", "QUOTATION"), "the first QUOTATION stage in force");
        var link = view.GetProperty("links").EnumerateArray().Single();
        (link.GetProperty("domain").GetString(), link.GetProperty("recordType").GetString(), link.GetProperty("recordId").GetGuid(), link.GetProperty("recordRef").GetString())
            .ShouldBe(("GENERAL", "QUOTE", first, number));
        linked.ETag().ShouldNotBe(etag);

        // The policy is issued from the quote's second version, which shares its number.
        var policy = await GeneralPolicy(T, party, second);
        var envelope = Envelope(T, Issued(policy, party), "general.GeneralPolicyIssued", "GeneralPolicy", policy);
        (await Deliver(envelope, "GeneralPolicyIssued")).ShouldBe(DeliveryStatus.Processed);

        var won = await (await client.GetAsync($"/api/v1/sales/opportunities/{id}")).Json();
        (won.GetProperty("stageCode").GetString(), won.GetProperty("closed").GetBoolean()).ShouldBe(("WON", true), "the first WON stage in force");
        won.GetProperty("stages").EnumerateArray().Select(s => s.GetProperty("stageCode").GetString()).ShouldBe(["LEAD", "QUOTED", "WON"]);

        // A replay of the same event is deduplicated by sales.inbox_message (INT-005): nothing changes, and Won is raised once.
        (await Deliver(envelope, "GeneralPolicyIssued")).ShouldBe(DeliveryStatus.Processed);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM sales.inbox_message WHERE tenant_id = @t AND event_id = @e AND consumer = @c",
            ("t", T), ("e", envelope.EventId), ("c", $"{Consumer}.GeneralPolicyIssued"))).ShouldBe(1L);
        (await Events(T, id)).Count(e => e == "sales.OpportunityWon").ShouldBe(1);
        (await Events(T, id)).ShouldContain("sales.OpportunityStageChanged");
    }

    [Fact]
    public async Task ALinkedLifeProposal_WinsItsOpportunity_WhenItsPolicyIsIssued_SAL002()
    {
        var (client, _) = await World(T, "sal-link-life");
        var party = await Party(T, role: null);
        var (id, etag) = await NewOpportunity(client, party, LifeProduct);
        var proposal = await LifeProposal(T, party, LifeProduct);

        var linked = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/quotes", new { domain = "LIFE", quoteId = proposal }, ifMatch: etag, raw: true);
        linked.StatusCode.ShouldBe(HttpStatusCode.OK, await linked.Content.ReadAsStringAsync());
        (await linked.Json()).GetProperty("links").EnumerateArray().Single().GetProperty("recordType").GetString().ShouldBe("PROPOSAL");

        var policy = Guid.CreateVersion7();
        var issued = new LifePolicyIssued(policy, $"SLP-{policy.ToString("N")[^8..]}", proposal, LifeProduct, 1, party, party, Guid.CreateVersion7(), "MONTHLY", "DEBIT_ORDER",
            "ZAR", 100m, TestClock.Today, null, 500_000m);
        (await Deliver(Envelope(T, issued, "life.LifePolicyIssued", "LifePolicy", policy), "LifePolicyIssued")).ShouldBe(DeliveryStatus.Processed);

        (await (await client.GetAsync($"/api/v1/sales/opportunities/{id}")).Json()).GetProperty("stageKind").GetString().ShouldBe("WON");
        (await Events(T, id)).ShouldContain("sales.OpportunityWon");
    }

    [Fact]
    public async Task LinkingAQuote_IsRefused_ForAnUnknownQuote_AnotherPartyOrProduct_Health_AQuoteLinkedElsewhere_OrWithoutIfMatch_SAL002()
    {
        var (client, _) = await World(T, "sal-link-refused");
        var party = await Party(T, role: null);
        var (id, etag) = await NewOpportunity(client, party);
        async Task<string?> Link(object body) =>
            await (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/quotes", body, ifMatch: etag, raw: true)).Code();

        (await Link(new { domain = "GENERAL", quoteId = Guid.CreateVersion7() })).ShouldBe("SALES_QUOTE_NOT_FOUND");
        (await Link(new { domain = "LIFE", quoteId = await GeneralQuote(T, party, "SQ-" + Guid.CreateVersion7().ToString("N")[^8..], 1) }))
            .ShouldBe("SALES_QUOTE_NOT_FOUND", "a General quote's id isn't a Life proposal");
        (await Link(new { domain = "GENERAL", quoteId = await GeneralQuote(T, await Party(T, role: null), "SQ-" + Guid.CreateVersion7().ToString("N")[^8..], 1) }))
            .ShouldBe("SALES_QUOTE_MISMATCH", "another party's quote");
        (await Link(new { domain = "GENERAL", quoteId = await GeneralQuote(T, party, "SQ-" + Guid.CreateVersion7().ToString("N")[^8..], 1, "SAL-OTHER") }))
            .ShouldBe("SALES_QUOTE_MISMATCH", "a quote for another product");
        (await Link(new { domain = "HEALTH", quoteId = Guid.CreateVersion7() })).ShouldBe("VALIDATION_FAILED", "Health keeps no quotes yet (OQ-225)");
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/quotes", new { domain = "GENERAL", quoteId = Guid.CreateVersion7() }, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);

        // A quote linked to one opportunity isn't linked to another, by any of its versions.
        var number = "SQ-" + Guid.CreateVersion7().ToString("N")[^8..];
        var quote = await GeneralQuote(T, party, number, 1);
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/quotes", new { domain = "GENERAL", quoteId = quote }, ifMatch: etag, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var (other, otherEtag) = await NewOpportunity(client, party);
        var again = await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{other}/quotes",
            new { domain = "GENERAL", quoteId = await GeneralQuote(T, party, number, 2) }, ifMatch: otherEtag, raw: true);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await again.Code()).ShouldBe("SALES_QUOTE_LINKED");
    }

    [Fact]
    public async Task ARenewalDue_EntersThePipelineOnce_Unassigned_IsListedByItsOwnerOnceAssigned_AndIsWonWhenRenewed_SAL005()
    {
        var (client, officer) = await World(T, "sal-renewal");
        var party = await Party(T, role: null);
        var policy = await GeneralPolicy(T, party, null, premium: 4_800m);
        var renewal = Guid.CreateVersion7();
        var opened = Envelope(T, new GeneralRenewalOpened(renewal, policy, Product, TestClock.Today.AddDays(30)), "general.GeneralRenewalOpened", "GeneralRenewal", renewal);

        (await Deliver(opened, "GeneralRenewalOpened")).ShouldBe(DeliveryStatus.Processed);
        (await Deliver(opened, "GeneralRenewalOpened")).ShouldBe(DeliveryStatus.Processed, "a replay is deduplicated by the inbox");
        var again = Envelope(T, new GeneralRenewalOpened(renewal, policy, Product, TestClock.Today.AddDays(30)), "general.GeneralRenewalOpened", "GeneralRenewal", renewal);
        (await Deliver(again, "GeneralRenewalOpened")).ShouldBe(DeliveryStatus.Processed);

        var page = await (await client.GetAsync($"/api/v1/sales/opportunities?partyId={party}")).Json();
        DocumentedSchema.ResponseProblems(page, "core", "SalesListOpportunities").ShouldBeEmpty();
        var item = page.GetProperty("items").EnumerateArray().Single();
        var id = item.GetProperty("id").GetGuid();
        (item.GetProperty("productCode").GetString(), item.GetProperty("expectedPremium").GetDecimal(), item.GetProperty("stageCode").GetString())
            .ShouldBe((Product, 4_800m, "LEAD"), "the renewing policy's product and annual premium, at the first OPEN stage");
        item.GetProperty("ownerUserId").ValueKind.ShouldBe(JsonValueKind.Null, "no record holds a policy's sales officer (OQ-225)");
        var read = await client.GetAsync($"/api/v1/sales/opportunities/{id}");
        var view = await read.Json();
        DocumentedSchema.ResponseProblems(view, "core", "SalesGetOpportunity").ShouldBeEmpty();
        var link = view.GetProperty("links").EnumerateArray().Single();
        (link.GetProperty("recordType").GetString(), link.GetProperty("recordId").GetGuid()).ShouldBe(("RENEWAL", renewal));

        // Listed by sales officer once assigned.
        (await (await client.GetAsync($"/api/v1/sales/opportunities?ownerUserId={officer}&partyId={party}")).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/assign", new { ownerUserId = officer }, ifMatch: read.ETag(), raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await (await client.GetAsync($"/api/v1/sales/opportunities?ownerUserId={officer}&partyId={party}")).Json()).GetProperty("items").EnumerateArray()
            .Select(o => o.GetProperty("id").GetGuid()).ShouldBe([id]);
        (await (await client.GetAsync($"/api/v1/sales/opportunities?ownerUserId={Guid.CreateVersion7()}&partyId={party}")).Json()).GetProperty("items").GetArrayLength()
            .ShouldBe(0, "another owner's list doesn't hold it");

        var renewed = new GeneralRenewalRenewed(renewal, policy, Product, TestClock.Today.AddDays(30), 4_800m, 5_000m, "ZAR");
        (await Deliver(Envelope(T, renewed, "general.GeneralRenewalRenewed", "GeneralRenewal", renewal), "GeneralRenewalRenewed")).ShouldBe(DeliveryStatus.Processed);
        (await (await client.GetAsync($"/api/v1/sales/opportunities/{id}")).Json()).GetProperty("stageKind").GetString().ShouldBe("WON");
        (await Events(T, id)).ShouldBe(["sales.OpportunityCreated", "sales.OpportunityStageChanged", "sales.OpportunityWon"], ignoreOrder: true);
    }

    [Fact]
    public async Task WithNoWonStageInForce_ALinkedQuotesPolicy_IsParked_AndWinsTheOpportunityOnceAStageIsPublished_ADR022()
    {
        var (client, _) = await World(T, "sal-parked");
        var party = await Party(T, role: null);
        var (id, etag) = await NewOpportunity(client, party);
        var quote = await GeneralQuote(T, party, "SQ-" + Guid.CreateVersion7().ToString("N")[^8..], 1);
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/quotes", new { domain = "GENERAL", quoteId = quote }, ifMatch: etag, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var policy = await GeneralPolicy(T, party, quote);
        var envelope = Envelope(T, Issued(policy, party), "general.GeneralPolicyIssued", "GeneralPolicy", policy);
        const string consumer = Consumer + ".GeneralPolicyIssued";

        // The tenant's WON stage is retired; a new version of it is published afterwards (a retired version never comes back, OQ-185).
        await fixture.Database.ExecuteAsOwner("UPDATE sales.cfg_pipeline_stages SET record_status = 'RETIRED' WHERE tenant_id = @t AND code = 'WON' AND record_status = 'EFFECTIVE'",
            ("t", T));
        try
        {
            (await Deliver(envelope, "GeneralPolicyIssued")).ShouldBe(DeliveryStatus.Parked);
            (await fixture.Database.ScalarAsOwner<string>(
                "SELECT prerequisite_code || ' ' || prerequisite_item FROM integration.parked_delivery WHERE event_id = @e AND consumer = @c AND status = 'PARKED'",
                ("e", envelope.EventId), ("c", consumer))).ShouldBe($"{PrerequisiteCodes.SalesStageNotInForce} WON");
            (await (await client.GetAsync($"/api/v1/sales/opportunities/{id}")).Json()).GetProperty("stageCode").GetString().ShouldBe("QUOTED", "nothing of it was applied");
        }
        finally
        {
            var version = await fixture.Database.ScalarAsOwner<int>("SELECT max(version) + 1 FROM sales.cfg_pipeline_stages WHERE tenant_id = @t AND code = 'WON'", ("t", T));
            await fixture.Database.SeedStatic(T, "sales.cfg_pipeline_stages", "EFFECTIVE", "WON", version, From, null, ("stage_code", "WON"), ("name", "WON"), ("stage_order", 4),
                ("stage_kind", "WON"));
        }

        var factory = await fixture.Host();
        var activated = new StaticDataVersionActivated(null,
            new StaticRecordRef("sales", "cfg_pipeline_stages", "PIPELINE_STAGES", "sales", "pipeline-stages", Guid.CreateVersion7(), "WON", 1, false), TestClock.Today, null);
        await factory.Services.GetRequiredService<IEventBus>().Publish(Envelope(T, activated, "sdm.StaticDataVersionActivated", "StaticRecord", Guid.CreateVersion7()),
            CancellationToken.None);
        await factory.Services.GetRequiredService<ParkingJob>().RunForTenant(T, CancellationToken.None);

        (await fixture.Database.ScalarAsOwner<string>("SELECT status FROM integration.parked_delivery WHERE event_id = @e AND consumer = @c",
            ("e", envelope.EventId), ("c", consumer))).ShouldBe("RESOLVED");
        (await (await client.GetAsync($"/api/v1/sales/opportunities/{id}")).Json()).GetProperty("stageKind").GetString().ShouldBe("WON");
        (await Events(T, id)).Count(e => e == "sales.OpportunityWon").ShouldBe(1);
    }

    [Fact]
    public async Task TheLinks_AreInsertOnly_ForTheModuleRole_SAL002()
    {
        foreach (var privilege in new[] { "UPDATE", "DELETE" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_sales', 'sales.opportunity_link', '{privilege}')")).ShouldBeFalse(privilege);
        }

        (await fixture.Database.ScalarAsOwner<bool>("SELECT has_table_privilege('insys_sales', 'sales.opportunity_link', 'INSERT')")).ShouldBeTrue();
    }

    [Fact]
    public async Task ATender_IsRecordedForAnOpenOpportunity_RemindsFromItsDates_AndIsClosedByItsOutcome_SAL006()
    {
        var (client, _) = await World(T, "sal-tender");
        var party = await Party(T, role: null);
        var (opportunity, _) = await NewOpportunity(client, party);
        var today = TestClock.Today;

        var noKey = await client.Send(HttpMethod.Post, "/api/v1/sales/tenders", new { opportunityId = opportunity, closingOn = today.AddDays(30) }, raw: true);
        (await noKey.Code()).ShouldBe("IDEMPOTENCY_KEY_REQUIRED", "a create takes an Idempotency-Key (INT-003)");
        (await (await Create(client, "/api/v1/sales/tenders", new { opportunityId = opportunity, closingOn = today.AddDays(-5) })).Code())
            .ShouldBe("SALES_TENDER_DATES_INVALID", "a closing date before today");
        (await (await Create(client, "/api/v1/sales/tenders", new { opportunityId = opportunity, closingOn = today.AddDays(30), reminderDates = new[] { today.AddDays(31) } })).Code())
            .ShouldBe("SALES_TENDER_DATES_INVALID", "a reminder after the closing date");

        var created = await Create(client, "/api/v1/sales/tenders",
            new { opportunityId = opportunity, tenderReference = "RFP-2027-01", closingOn = today.AddDays(30), reminderDates = new[] { today.AddDays(20), today.AddDays(10) } });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var tender = await created.Json();
        DocumentedSchema.ResponseProblems(tender, "core", "SalesRecordTender").ShouldBeEmpty();
        var id = tender.GetProperty("id").GetGuid();
        tender.GetProperty("reminderDates").EnumerateArray().Select(d => d.GetString()).ShouldBe([Text(today.AddDays(10)), Text(today.AddDays(20))], "in order");
        (tender.GetProperty("open").GetBoolean(), tender.GetProperty("reminderDue").GetBoolean(), tender.GetProperty("nextReminderOn").GetString())
            .ShouldBe((true, false, Text(today.AddDays(10))));
        (tender.GetProperty("partyId").GetGuid(), tender.GetProperty("productCode").GetString()).ShouldBe((party, Product), "the opportunity's party and product");

        // A reminder falls due on its business date and stays due until the tender closes or has an outcome (OQ-226).
        (await (await client.GetAsync($"/api/v1/sales/tenders?opportunityId={opportunity}&reminderDue=true")).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
        await fixture.Database.ExecuteAsOwner("UPDATE sales.tender SET reminder_dates = ARRAY[@due, @later]::date[] WHERE tenant_id = @t AND id = @id",
            ("t", T), ("id", id), ("due", today.AddDays(-2)), ("later", today.AddDays(20)));
        var due = await (await client.GetAsync($"/api/v1/sales/tenders?opportunityId={opportunity}&reminderDue=true")).Json();
        DocumentedSchema.ResponseProblems(due, "core", "SalesListTenders").ShouldBeEmpty();
        due.GetProperty("items").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ShouldBe([id]);
        var read = await client.GetAsync($"/api/v1/sales/tenders/{id}");
        var view = await read.Json();
        DocumentedSchema.ResponseProblems(view, "core", "SalesGetTender").ShouldBeEmpty();
        view.GetProperty("reminderDue").GetBoolean().ShouldBeTrue();

        (await client.Send(HttpMethod.Post, $"/api/v1/sales/tenders/{id}/schedule", new { closingOn = today.AddDays(45) }, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        var rescheduled = await client.Send(HttpMethod.Post, $"/api/v1/sales/tenders/{id}/schedule",
            new { closingOn = today.AddDays(45), reminderDates = new[] { today.AddDays(40) } }, ifMatch: read.ETag(), raw: true);
        rescheduled.StatusCode.ShouldBe(HttpStatusCode.OK, await rescheduled.Content.ReadAsStringAsync());
        var moved = await rescheduled.Json();
        (moved.GetProperty("closingOn").GetString(), moved.GetProperty("reminderDue").GetBoolean()).ShouldBe((Text(today.AddDays(45)), false), "the reminders given replace its reminders");

        var won = await client.Send(HttpMethod.Post, $"/api/v1/sales/tenders/{id}/outcome", new { outcome = "WON" }, ifMatch: rescheduled.ETag(), raw: true);
        won.StatusCode.ShouldBe(HttpStatusCode.OK, await won.Content.ReadAsStringAsync());
        var closed = await won.Json();
        (closed.GetProperty("outcome").GetString(), closed.GetProperty("open").GetBoolean(), closed.GetProperty("outcomeOn").ValueKind).ShouldBe(("WON", false, JsonValueKind.String));
        (await (await client.Send(HttpMethod.Post, $"/api/v1/sales/tenders/{id}/outcome", new { outcome = "LOST" }, ifMatch: won.ETag(), raw: true)).Code())
            .ShouldBe("SALES_TENDER_CLOSED");
        (await (await client.Send(HttpMethod.Post, $"/api/v1/sales/tenders/{id}/schedule", new { closingOn = today.AddDays(50) }, ifMatch: won.ETag(), raw: true)).Code())
            .ShouldBe("SALES_TENDER_CLOSED");
        (await (await client.GetAsync($"/api/v1/sales/tenders?opportunityId={opportunity}&open=false")).Json()).GetProperty("items").EnumerateArray()
            .Select(t => t.GetProperty("id").GetGuid()).ShouldBe([id]);

        (await Events(T, id)).ShouldBe(["sales.TenderRecorded", "sales.TenderRescheduled", "sales.TenderOutcomeRecorded"], ignoreOrder: true,
            "each change writes its event to sales.outbox_event in its own transaction");
    }

    [Fact]
    public async Task ATender_IsNotRecorded_ForAClosedOpportunity_OrAnotherTenantsOpportunity_SAL006_TEN004()
    {
        var (client, _) = await World(T, "sal-tender-closed");
        var (otherClient, _) = await World(Other, "sal-tender-other");
        var (id, etag) = await NewOpportunity(client, await Party(T, role: null));
        var body = new { opportunityId = id, closingOn = TestClock.Today.AddDays(10) };

        (await (await Create(otherClient, "/api/v1/sales/tenders", body)).Code()).ShouldBe("VALIDATION_FAILED", "another tenant's opportunity is not found");
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{id}/lost", new { lostReasonCode = "PRICE" }, ifMatch: etag, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var refused = await Create(client, "/api/v1/sales/tenders", body);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await refused.Code()).ShouldBe("SALES_OPPORTUNITY_CLOSED");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM sales.tender WHERE opportunity_id = @o", ("o", id))).ShouldBe(0L);
    }

    [Fact]
    public async Task ATarget_IsComparedWithActualProduction_FromGeneralAndLifePolicyEvents_ByBranchBusinessUnitClassAndSalesOfficer_SAL007()
    {
        var (client, officer) = await World(T, "sal-target");
        var party = await Party(T, role: null);
        var today = TestClock.Today;
        var (from, to) = (today.AddDays(-1), today.AddDays(30));

        // A General policy issued from the officer's linked quote, at a branch below SLNORTH: 1 200 at issue, +300 by endorsement, -200 refunded on cancellation.
        var (general, generalEtag) = await NewOpportunity(client, party);
        var quote = await GeneralQuote(T, party, "SQ-" + Guid.CreateVersion7().ToString("N")[^8..], 1);
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{general}/quotes", new { domain = "GENERAL", quoteId = quote }, ifMatch: generalEtag, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var policy = await GeneralPolicy(T, party, quote);
        var issued = Envelope(T, Issued(policy, party) with { OrgNodeCode = "SLNORTHA" }, "general.GeneralPolicyIssued", "GeneralPolicy", policy);
        (await Deliver(issued, "GeneralPolicyIssued", ProductionConsumer)).ShouldBe(DeliveryStatus.Processed);
        (await Deliver(issued, "GeneralPolicyIssued", ProductionConsumer)).ShouldBe(DeliveryStatus.Processed, "a replay is deduplicated by the inbox");
        var endorsed = new GeneralPolicyEndorsed(policy, "SGP-E", Guid.CreateVersion7(), "END-1", today, 1_500m, 300m, "ZAR", Product, 1, []);
        (await Deliver(Envelope(T, endorsed, "general.GeneralPolicyEndorsed", "GeneralPolicy", policy), "GeneralPolicyEndorsed", ProductionConsumer))
            .ShouldBe(DeliveryStatus.Processed);
        var cancelled = new GeneralPolicyCancelled(policy, "SGP-C", "CUSTOMER_REQUEST", today, 200m, "ZAR", Product, 1);
        (await Deliver(Envelope(T, cancelled, "general.GeneralPolicyCancelled", "GeneralPolicy", policy), "GeneralPolicyCancelled", ProductionConsumer))
            .ShouldBe(DeliveryStatus.Processed);

        // A Life policy from the officer's linked proposal, with no branch: 100 a month is 1 200 a year.
        var (life, lifeEtag) = await NewOpportunity(client, party, LifeProduct);
        var proposal = await LifeProposal(T, party, LifeProduct);
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{life}/quotes", new { domain = "LIFE", quoteId = proposal }, ifMatch: lifeEtag, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var lifePolicy = Guid.CreateVersion7();
        var lifeIssued = new LifePolicyIssued(lifePolicy, $"SLP-{lifePolicy.ToString("N")[^8..]}", proposal, LifeProduct, 1, party, party, Guid.CreateVersion7(), "MONTHLY",
            "DEBIT_ORDER", "ZAR", 100m, today, null, 500_000m);
        (await Deliver(Envelope(T, lifeIssued, "life.LifePolicyIssued", "LifePolicy", lifePolicy), "LifePolicyIssued", ProductionConsumer)).ShouldBe(DeliveryStatus.Processed);

        // A General policy no opportunity led to has no sales officer, so it counts for none of the officer's targets.
        var unlinked = await GeneralPolicy(T, party, null);
        (await Deliver(Envelope(T, Issued(unlinked, party), "general.GeneralPolicyIssued", "GeneralPolicy", unlinked), "GeneralPolicyIssued", ProductionConsumer))
            .ShouldBe(DeliveryStatus.Processed);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM sales.production_entry WHERE tenant_id = @t AND policy_id = @p", ("t", T), ("p", policy)))
            .ShouldBe(3L, "one entry per event, the replay none");

        async Task<JsonElement> Set(object body)
        {
            var response = await Create(client, "/api/v1/sales/targets", body);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            var target = await response.Json();
            DocumentedSchema.ResponseProblems(target, "core", "SalesSetTarget").ShouldBeEmpty();
            return target;
        }

        static (decimal Actual, decimal Variance, decimal Achieved) Compared(JsonElement t) =>
            (t.GetProperty("actual").GetDecimal(), t.GetProperty("variance").GetDecimal(), t.GetProperty("achievedPercent").GetDecimal());

        var all = await Set(new { salesOfficerUserId = officer, periodStart = from, periodEnd = to, amount = 5_000m, currency = "ZAR" });
        Compared(all).ShouldBe((2_500m, -2_500m, 50m), "General 1 300 and Life 1 200");
        Compared(await Set(new { branchCode = "SLNORTH", businessUnit = "GENERAL", salesOfficerUserId = officer, periodStart = from, periodEnd = to, amount = 1_000m, currency = "ZAR" }))
            .ShouldBe((1_300m, 300m, 130m), "the branch and the nodes below it");
        Compared(await Set(new { classCode = "TERM", salesOfficerUserId = officer, periodStart = from, periodEnd = to, amount = 1_200m, currency = "ZAR" }))
            .ShouldBe((1_200m, 0m, 100m), "the product's class in the taxonomy");
        Compared(await Set(new { businessUnit = "HEALTH", salesOfficerUserId = officer, periodStart = from, periodEnd = to, amount = 100m, currency = "ZAR" }))
            .ShouldBe((0m, -100m, 0m), "Health isn't counted yet (OQ-226)");
        Compared(await Set(new { businessUnit = "LIFE", salesOfficerUserId = officer, periodStart = from, periodEnd = to, amount = 100m, currency = "USD" }))
            .ShouldBe((0m, -100m, 0m), "only production in the target's own currency");

        var overlap = await Create(client, "/api/v1/sales/targets", new { salesOfficerUserId = officer, periodStart = to, periodEnd = to.AddDays(30), amount = 1m, currency = "ZAR" });
        overlap.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await overlap.Code()).ShouldBe("SALES_TARGET_OVERLAPS");
        (await Set(new { salesOfficerUserId = officer, periodStart = to.AddDays(1), periodEnd = to.AddDays(30), amount = 1m, currency = "ZAR" }))
            .GetProperty("actual").GetDecimal().ShouldBe(0m, "the next period has no production yet");
        foreach (var unknown in new object[]
                 {
                     new { branchCode = "SLNOPE", periodStart = from, periodEnd = to, amount = 1m, currency = "ZAR" },
                     new { branchCode = "SLROOT", periodStart = from, periodEnd = to, amount = 1m, currency = "ZAR" },
                     new { classCode = "NOPE", periodStart = from, periodEnd = to, amount = 1m, currency = "ZAR" },
                 })
        {
            (await (await Create(client, "/api/v1/sales/targets", unknown)).Code()).ShouldBe("SALES_TARGET_DIMENSION_UNKNOWN", "an unknown node, a node that isn't a branch, an unknown class");
        }

        (await (await Create(client, "/api/v1/sales/targets", new { salesOfficerUserId = Guid.CreateVersion7(), periodStart = from, periodEnd = to, amount = 1m, currency = "ZAR" }))
            .Code()).ShouldBe("SALES_OWNER_NOT_ACTIVE");

        var id = all.GetProperty("id").GetGuid();
        var read = await client.GetAsync($"/api/v1/sales/targets/{id}");
        var view = await read.Json();
        DocumentedSchema.ResponseProblems(view, "core", "SalesGetTarget").ShouldBeEmpty();
        (await (await client.Send(HttpMethod.Post, $"/api/v1/sales/targets/{id}/amount", new { amount = 2_000m, currency = "USD" }, ifMatch: read.ETag(), raw: true)).Code())
            .ShouldBe("VALIDATION_FAILED", "in the target's own currency");
        var amended = await client.Send(HttpMethod.Post, $"/api/v1/sales/targets/{id}/amount", new { amount = 2_000m, currency = "ZAR" }, ifMatch: read.ETag(), raw: true);
        amended.StatusCode.ShouldBe(HttpStatusCode.OK, await amended.Content.ReadAsStringAsync());
        Compared(await amended.Json()).ShouldBe((2_500m, 500m, 125m));
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/targets/{id}/amount", new { amount = 3_000m, currency = "ZAR" }, ifMatch: read.ETag(), raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);

        var page = await (await client.GetAsync($"/api/v1/sales/targets?salesOfficerUserId={officer}&activeOn={Text(today)}")).Json();
        DocumentedSchema.ResponseProblems(page, "core", "SalesListTargets").ShouldBeEmpty();
        page.GetProperty("items").GetArrayLength().ShouldBe(5, "the next period's target doesn't cover today");
        await (await fixture.Host()).DrainOutbox();
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(outcome, ',' ORDER BY outcome) FROM audit.audit_event WHERE tenant_id = @t AND event_type = 'SALES' AND operation = 'AmendTarget' AND target_id = @id
            """, ("t", T), ("id", id.ToString()))).ShouldBe("FAILURE,SUCCESS", "an amendment is audited, and so is the one refused for a stale If-Match");
        (await Events(T, id)).ShouldBe(["sales.TargetSet", "sales.TargetAmended"], ignoreOrder: true);
    }

    [Fact]
    public async Task ActualProduction_IsInsertOnly_ForTheModuleRole_SAL007()
    {
        foreach (var privilege in new[] { "UPDATE", "DELETE" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_sales', 'sales.production_entry', '{privilege}')")).ShouldBeFalse(privilege);
        }

        (await fixture.Database.ScalarAsOwner<bool>("SELECT has_table_privilege('insys_sales', 'sales.production_entry', 'INSERT')")).ShouldBeTrue();
    }

    [Fact]
    public async Task ASegment_SelectsCustomersByKindValueCountryAndHoldings_AndMakesCrossSellLists_SAL009()
    {
        var (client, _) = await World(T, "sal-segments");
        var today = TestClock.Today;
        var oneProduct = await Customer(T, "INDIVIDUAL", "FR");
        var twoProducts = await Customer(T, "INDIVIDUAL", "FR");
        var company = await Customer(T, "ORGANISATION", "BE");
        var deceased = await Customer(T, "INDIVIDUAL", "FR", deceased: true);
        var cancelled = await Customer(T, "INDIVIDUAL", "FR");
        foreach (var (party, premium) in new[] { (oneProduct, 1_200m), (twoProducts, 1_200m), (company, 5_000m), (deceased, 1_200m), (cancelled, 1_200m) })
        {
            var policy = Guid.CreateVersion7();
            (await Deliver(Envelope(T, Issued(policy, party) with { AnnualPremium = premium }, "general.GeneralPolicyIssued", "GeneralPolicy", policy), "GeneralPolicyIssued",
                HoldingConsumer)).ShouldBe(DeliveryStatus.Processed);
            if (party == cancelled)
            {
                (await Deliver(Envelope(T, new GeneralPolicyCancelled(policy, "SGP-X", "REQUEST", today, 0m, "ZAR", Product, 1), "general.GeneralPolicyCancelled",
                    "GeneralPolicy", policy), "GeneralPolicyCancelled", HoldingConsumer)).ShouldBe(DeliveryStatus.Processed);
            }
        }

        var life = Guid.CreateVersion7();
        (await Deliver(Envelope(T, new LifePolicyIssued(life, "SLP-SEG", Guid.CreateVersion7(), LifeProduct, 1, twoProducts, twoProducts, Guid.CreateVersion7(), "MONTHLY",
            "DEBIT_ORDER", "ZAR", 100m, today, null, 100_000m), "life.LifePolicyIssued", "LifePolicy", life), "LifePolicyIssued", HoldingConsumer)).ShouldBe(DeliveryStatus.Processed);

        async Task<(Guid Id, string ETag)> Define(object body)
        {
            var response = await Create(client, "/api/v1/sales/segments", body);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            var segment = await response.Json();
            DocumentedSchema.ResponseProblems(segment, "core", "SalesDefineSegment").ShouldBeEmpty();
            return (segment.GetProperty("id").GetGuid(), response.ETag());
        }

        async Task<List<Guid>> Members(Guid segment)
        {
            var page = await (await client.GetAsync($"/api/v1/sales/segments/{segment}/members")).Json();
            DocumentedSchema.ResponseProblems(page, "core", "SalesListSegmentMembers").ShouldBeEmpty();
            return page.GetProperty("items").EnumerateArray().Select(m => m.GetProperty("partyId").GetGuid()).ToList();
        }

        var crossSell = await Define(new { name = "One product", countryCodes = new[] { "FR" }, maxProducts = 1 });
        (await Members(crossSell.Id)).ShouldBe([oneProduct], "one product; the deceased and the cancelled are left out");
        (await Members((await Define(new { name = "Motor, no life", countryCodes = new[] { "FR" }, holdsBusinessUnit = "GENERAL", lacksBusinessUnit = "LIFE" })).Id))
            .ShouldBe([oneProduct]);
        var valuable = await Define(new { name = "Valuable", countryCodes = new[] { "FR", "BE" }, valueCurrency = "ZAR", valueFrom = 2_000m });
        (await Members(valuable.Id)).ShouldBe(new[] { twoProducts, company }.Order().ToList(), "2 400 and 5 000 in force, by party id");
        (await Members((await Define(new { name = "Companies", countryCodes = new[] { "FR", "BE" }, partyKind = "ORGANISATION" })).Id)).ShouldBe([company]);

        var first = await (await client.GetAsync($"/api/v1/sales/segments/{valuable.Id}/members?limit=1")).Json();
        var member = first.GetProperty("items").EnumerateArray().Single();
        var cursor = first.GetProperty("nextCursor").GetString();
        cursor.ShouldNotBeNull("a page as long as its limit has a next");
        (await (await client.GetAsync($"/api/v1/sales/segments/{valuable.Id}/members?limit=1&cursor={Uri.EscapeDataString(cursor)}")).Json())
            .GetProperty("items").GetArrayLength().ShouldBe(1);
        var two = (await (await client.GetAsync($"/api/v1/sales/segments/{valuable.Id}/members")).Json()).GetProperty("items").EnumerateArray()
            .Single(m => m.GetProperty("partyId").GetGuid() == twoProducts);
        (two.GetProperty("productCount").GetInt32(), string.Join(',', two.GetProperty("businessUnits").EnumerateArray().Select(u => u.GetString())),
            two.GetProperty("countryCode").GetString()).ShouldBe((2, "GENERAL,LIFE", "FR"));
        member.GetProperty("annualPremium")[0].GetProperty("currency").GetString().ShouldBe("ZAR");

        (await (await Create(client, "/api/v1/sales/segments", new { name = "Bad", valueFrom = 1m })).Code()).ShouldBe("VALIDATION_FAILED", "a value band has a currency");
        var changed = await client.Send(HttpMethod.Post, $"/api/v1/sales/segments/{crossSell.Id}/criteria", new { name = "Two or more", countryCodes = new[] { "FR" }, minProducts = 2 },
            ifMatch: crossSell.ETag, raw: true);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync());
        (await Members(crossSell.Id)).ShouldBe([twoProducts]);
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/segments/{crossSell.Id}/criteria", new { name = "Stale" }, ifMatch: crossSell.ETag, raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await Events(T, crossSell.Id)).ShouldBe(["sales.SegmentDefined", "sales.SegmentChanged"], ignoreOrder: true);
        var list = await (await client.GetAsync("/api/v1/sales/segments")).Json();
        DocumentedSchema.ResponseProblems(list, "core", "SalesListSegments").ShouldBeEmpty();
    }

    [Fact]
    public async Task ACampaign_SendsConsentCheckedMarketingThroughCommunications_OncePerMember_AndIsCreditedWithLeadsQuotesAndPolicies_SAL010()
    {
        var (client, _) = await World(T, "sal-campaign");
        await Marketing(T);
        var today = TestClock.Today;
        var consented = await Customer(T, "INDIVIDUAL", "LU", consent: true);
        var refused = await Customer(T, "INDIVIDUAL", "LU");
        var withdrawn = await Customer(T, "INDIVIDUAL", "LU", consent: true);
        await Consent(T, withdrawn, granted: false);
        foreach (var party in new[] { consented, refused, withdrawn })
        {
            var held = Guid.CreateVersion7();
            (await Deliver(Envelope(T, Issued(held, party), "general.GeneralPolicyIssued", "GeneralPolicy", held), "GeneralPolicyIssued", HoldingConsumer))
                .ShouldBe(DeliveryStatus.Processed);
        }

        var segment = (await (await Create(client, "/api/v1/sales/segments", new { name = "Luxembourg", countryCodes = new[] { "LU" } })).Json()).GetProperty("id").GetGuid();
        (await (await Create(client, "/api/v1/sales/campaigns", new { name = "Service", kind = "MESSAGE", segmentId = segment, notificationTypeCode = "SAL_SERVICE", startsOn = today }))
            .Code()).ShouldBe("SALES_CAMPAIGN_NOT_MARKETING", "a campaign sends only a marketing type, whose consent Communications checks");
        (await (await Create(client, "/api/v1/sales/campaigns", new { name = "Late", kind = "MESSAGE", segmentId = segment, notificationTypeCode = "SAL_PROMO", startsOn = today.AddDays(-1) }))
            .Code()).ShouldBe("SALES_CAMPAIGN_DATES_INVALID");

        var created = await Create(client, "/api/v1/sales/campaigns", new { name = "Year end", kind = "MESSAGE", segmentId = segment, notificationTypeCode = "SAL_PROMO", startsOn = today });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var campaign = await created.Json();
        DocumentedSchema.ResponseProblems(campaign, "core", "SalesCreateCampaign").ShouldBeEmpty();
        (campaign.GetProperty("status").GetString(), campaign.GetProperty("consentPurpose").GetString()).ShouldBe(("DRAFT", "SAL_MKT"), "the type's own consent purpose");
        var id = campaign.GetProperty("id").GetGuid();

        var lead = await Party(T, role: "PROSPECT");
        (await (await Create(client, "/api/v1/sales/prospects", new { partyId = lead, sourceCode = "REFERRAL", channelCode = "DIRECT", campaignId = id })).Code())
            .ShouldBe("SALES_CAMPAIGN_NOT_LAUNCHED", "a draft is credited with nothing");

        var launched = await client.Send(HttpMethod.Post, $"/api/v1/sales/campaigns/{id}/launch", new { }, ifMatch: created.ETag(), raw: true);
        launched.StatusCode.ShouldBe(HttpStatusCode.OK, await launched.Content.ReadAsStringAsync());
        (await (await client.Send(HttpMethod.Post, $"/api/v1/sales/campaigns/{id}/launch", new { }, ifMatch: launched.ETag(), raw: true)).Code()).ShouldBe("SALES_CAMPAIGN_NOT_DRAFT");

        var jobs = (await fixture.Host()).Services.GetRequiredService<Insys.Sales.Infrastructure.SalesCampaignJobs>();
        await jobs.RunForTenant(T, CancellationToken.None);
        await jobs.RunForTenant(T, CancellationToken.None);
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(outcome, ',' ORDER BY outcome) FROM sales.campaign_recipient WHERE tenant_id = @t AND campaign_id = @c AND party_id = ANY(@p)
            """, ("t", T), ("c", id), ("p", new[] { consented, refused, withdrawn }))).ShouldBe("NO_CONSENT,NO_CONSENT,REQUESTED", "once each, the run again sends nothing");
        var notice = await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(payload::text, '|') FROM sales.outbox_event WHERE tenant_id = @t AND aggregate_id = @c AND event_type = 'communication.NotificationRequested'
            """, ("t", T), ("c", id));
        var payload = JsonDocument.Parse(notice!).RootElement;
        (payload.GetProperty("recipientPartyId").GetGuid(), payload.GetProperty("notificationType").GetString(), payload.GetProperty("sourceType").GetString())
            .ShouldBe((consented, "SAL_PROMO", "SALES_CAMPAIGN"), "only the member whose consent is granted, through Communications");
        payload.GetProperty("mergeValues").EnumerateObject().Select(p => p.Name).ShouldBe(["campaign_name"], "a business reference only, never a name or contact");

        var read = await client.GetAsync($"/api/v1/sales/campaigns/{id}");
        var sent = await read.Json();
        DocumentedSchema.ResponseProblems(sent, "core", "SalesGetCampaign").ShouldBeEmpty();
        (sent.GetProperty("status").GetString(), sent.GetProperty("requestedCount").GetInt32(), sent.GetProperty("noConsentCount").GetInt32())
            .ShouldBe(("COMPLETED", 1, 2));
        (await (await client.Send(HttpMethod.Post, $"/api/v1/sales/campaigns/{id}/cancel", new { }, ifMatch: read.ETag(), raw: true)).Code()).ShouldBe("SALES_CAMPAIGN_CLOSED");

        // Attribution: a lead and an opportunity from the campaign; the opportunity's quote becomes a policy.
        var prospect = await Create(client, "/api/v1/sales/prospects", new { partyId = lead, sourceCode = "REFERRAL", channelCode = "DIRECT", campaignId = id });
        prospect.StatusCode.ShouldBe(HttpStatusCode.Created, await prospect.Content.ReadAsStringAsync());
        (await prospect.Json()).GetProperty("campaignId").GetGuid().ShouldBe(id);
        var opened = await Create(client, "/api/v1/sales/opportunities",
            new { partyId = consented, productCode = Product, expectedPremium = 1_200m, currency = "ZAR", campaignId = id });
        opened.StatusCode.ShouldBe(HttpStatusCode.Created, await opened.Content.ReadAsStringAsync());
        var opportunity = (await opened.Json()).GetProperty("id").GetGuid();
        var quote = await GeneralQuote(T, consented, "SGQ-CMP-" + id.ToString("N")[^6..], 1);
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/opportunities/{opportunity}/quotes", new { domain = "GENERAL", quoteId = quote }, ifMatch: opened.ETag(), raw: true))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var policy = await GeneralPolicy(T, consented, quote);
        (await Deliver(Envelope(T, Issued(policy, consented), "general.GeneralPolicyIssued", "GeneralPolicy", policy), "GeneralPolicyIssued", ProductionConsumer))
            .ShouldBe(DeliveryStatus.Processed);

        var credit = await (await client.GetAsync($"/api/v1/sales/campaigns/{id}/attribution")).Json();
        DocumentedSchema.ResponseProblems(credit, "core", "SalesGetCampaignAttribution").ShouldBeEmpty();
        (credit.GetProperty("leads").GetInt32(), credit.GetProperty("opportunities").GetInt32(), credit.GetProperty("opportunitiesWon").GetInt32(),
            credit.GetProperty("quotes").GetInt32(), credit.GetProperty("policies").GetInt32()).ShouldBe((1, 1, 1, 1, 1));
        credit.GetProperty("writtenPremium")[0].GetProperty("amount").GetDecimal().ShouldBe(1_200m);
        var policies = await (await client.GetAsync($"/api/v1/sales/campaigns/{id}/policies")).Json();
        DocumentedSchema.ResponseProblems(policies, "core", "SalesListCampaignPolicies").ShouldBeEmpty();
        policies.GetProperty("items").EnumerateArray().Single().GetProperty("policyId").GetGuid().ShouldBe(policy);
        (await (await client.GetAsync($"/api/v1/sales/prospects?campaignId={id}")).Json()).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await (await client.GetAsync($"/api/v1/sales/opportunities?campaignId={id}")).Json()).GetProperty("items").GetArrayLength().ShouldBe(1);
        var campaigns = await (await client.GetAsync($"/api/v1/sales/campaigns?segmentId={segment}")).Json();
        DocumentedSchema.ResponseProblems(campaigns, "core", "SalesListCampaigns").ShouldBeEmpty();

        (await Events(T, id)).Where(e => e.StartsWith("sales.", StringComparison.Ordinal))
            .ShouldBe(["sales.CampaignCreated", "sales.CampaignLaunched", "sales.CampaignCompleted"], ignoreOrder: true);
        await (await fixture.Host()).DrainOutbox();
        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND event_type = 'SALES' AND operation = 'LaunchCampaign' AND target_id = @id AND outcome = 'SUCCESS'
            """, ("t", T), ("id", id.ToString()))).ShouldBe(1L, "a launch is audited");
    }

    [Fact]
    public async Task ABirthdayGreeting_GoesOnlyToMembersWhoseBirthdayItIs_WithConsent_SAL012()
    {
        var (client, _) = await World(T, "sal-birthday");
        await Marketing(T);
        var today = TestClock.Today;
        var birthday = await Customer(T, "INDIVIDUAL", "MT", consent: true, born: today.AddYears(-40));
        var tomorrow = await Customer(T, "INDIVIDUAL", "MT", consent: true, born: today.AddYears(-40).AddDays(1));
        var noConsent = await Customer(T, "INDIVIDUAL", "MT", born: today.AddYears(-30));
        var company = await Customer(T, "ORGANISATION", "MT", consent: true);
        foreach (var party in new[] { birthday, tomorrow, noConsent, company })
        {
            var policy = Guid.CreateVersion7();
            (await Deliver(Envelope(T, Issued(policy, party), "general.GeneralPolicyIssued", "GeneralPolicy", policy), "GeneralPolicyIssued", HoldingConsumer))
                .ShouldBe(DeliveryStatus.Processed);
        }

        var segment = (await (await Create(client, "/api/v1/sales/segments", new { name = "Malta", countryCodes = new[] { "MT" } })).Json()).GetProperty("id").GetGuid();
        (await (await Create(client, "/api/v1/sales/campaigns", new { name = "Birthdays", kind = "BIRTHDAY_GREETING", segmentId = segment, notificationTypeCode = "SAL_PROMO", startsOn = today }))
            .Code()).ShouldBe("SALES_CAMPAIGN_DATES_INVALID", "a birthday greeting runs to an end date");
        var created = await Create(client, "/api/v1/sales/campaigns",
            new { name = "Birthdays", kind = "BIRTHDAY_GREETING", segmentId = segment, notificationTypeCode = "SAL_PROMO", startsOn = today, endsOn = today });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var id = (await created.Json()).GetProperty("id").GetGuid();
        (await client.Send(HttpMethod.Post, $"/api/v1/sales/campaigns/{id}/launch", new { }, ifMatch: created.ETag(), raw: true)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await (await fixture.Host()).Services.GetRequiredService<Insys.Sales.Infrastructure.SalesCampaignJobs>().RunForTenant(T, CancellationToken.None);
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(party_id::text || ':' || outcome, ',' ORDER BY outcome) FROM sales.campaign_recipient WHERE tenant_id = @t AND campaign_id = @c
            """, ("t", T), ("c", id))).ShouldBe($"{noConsent}:NO_CONSENT,{birthday}:REQUESTED",
            "today's birthdays only, never an organisation; the one without consent is held back; Sales keeps no birth date");
        (await (await client.GetAsync($"/api/v1/sales/campaigns/{id}")).Json()).GetProperty("status").GetString().ShouldBe("COMPLETED", "its last day is sent");
    }

    [Fact]
    public async Task CampaignRecipients_AreInsertOnly_AndSalesKeepsNoIdentityData_SAL010()
    {
        foreach (var privilege in new[] { "UPDATE", "DELETE" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_sales', 'sales.campaign_recipient', '{privilege}')")).ShouldBeFalse(privilege);
        }

        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM information_schema.columns WHERE table_schema = 'sales'
              AND (column_name LIKE '%birth%' OR column_name IN ('email', 'mobile', 'surname', 'first_names', 'display_name'))
            """)).ShouldBe(0L, "no birth date, personal name or contact detail in the sales schema");
    }

    /// <summary>A marketing notification type needing consent purpose SAL_MKT, and a service type.</summary>
    private async Task Marketing(Guid tenant)
    {
        await fixture.Database.SeedStatic(tenant, "communication.cfg_notification_types", "EFFECTIVE", "SAL_PROMO", From, ("type_code", "SAL_PROMO"), ("category", "MARKETING"),
            ("consent_purpose", "SAL_MKT"), ("channels", new[] { "EMAIL" }), ("portal_visible", false));
        await fixture.Database.SeedStatic(tenant, "communication.cfg_notification_types", "EFFECTIVE", "SAL_SERVICE", From, ("type_code", "SAL_SERVICE"), ("category", "SERVICE"),
            ("consent_purpose", DBNull.Value), ("channels", new[] { "EMAIL" }), ("portal_visible", false));
    }

    /// <summary>A party of the kind, with an address in the country, an individual's birth date, and consent for SAL_MKT if given.</summary>
    private async Task<Guid> Customer(Guid tenant, string kind, string country, bool consent = false, bool deceased = false, DateOnly? born = null)
    {
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        var party = await rows.Insert(tenant, "party.party", ("status_code", deceased ? "DECEASED" : "ACTIVE"), ("party_kind", kind), ("display_name", "Sales customer"));
        if (kind == "INDIVIDUAL")
        {
            await fixture.Database.ExecuteAsOwner("""
                INSERT INTO party.individual (tenant_id, row_version, created_at, created_by, updated_at, updated_by, party_id, first_names, surname, birth_date, deceased_date)
                VALUES (@t, 1, now(), 'seed', now(), 'seed', @p, 'Test', 'Customer', @born, @dead)
                """, ("t", tenant), ("p", party), ("born", born ?? new DateOnly(1980, 1, 1).AddDays(Random.Shared.Next(1, 300))),
                ("dead", deceased ? TestClock.Today.AddDays(-1) : (object)DBNull.Value));
        }

        await rows.Insert(tenant, "party.address", ("party_id", party), ("country", country), ("valid_from", From), ("valid_to", DBNull.Value));
        if (consent)
        {
            await Consent(tenant, party, granted: true);
        }

        return party;
    }

    private async Task Consent(Guid tenant, Guid party, bool granted) =>
        await new RowFiller(fixture.Database, DateTimeOffset.UtcNow).Insert(tenant, "party.consent_record", ("party_id", party), ("purpose_code", "SAL_MKT"), ("granted", granted),
            ("captured_at", DateTimeOffset.UtcNow.AddSeconds(granted ? -10 : 0)));

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private async Task<(Guid Id, string ETag)> NewOpportunity(HttpClient client, Guid party, string product = Product)
    {
        var created = await Create(client, "/api/v1/sales/opportunities", new { partyId = party, productCode = product, expectedPremium = 1_500m, currency = "ZAR" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        return ((await created.Json()).GetProperty("id").GetGuid(), created.ETag());
    }

    private async Task<Guid> GeneralQuote(Guid tenant, Guid party, string number, int version, string product = Product)
    {
        var id = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO general.quote (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, quote_number, quote_version, product_code, product_version,
                                       proposer_party_id, status, valid_until, currency, premium, rating_request_id, rating_version)
            VALUES (@t, @id, 1, now(), 'seed', now(), 'seed', @n, @v, @p, 1, @party, 'ACCEPTED', current_date + 30, 'ZAR', 1200.00, gen_random_uuid(), 1)
            """, ("t", tenant), ("id", id), ("n", number), ("v", (short)version), ("p", product), ("party", party));
        return id;
    }

    private async Task<Guid> GeneralPolicy(Guid tenant, Guid party, Guid? quote, decimal premium = 1_200m)
    {
        var id = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO general.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, product_code, product_version, rating_version,
                                        policyholder_party_id, status, period_start, period_end, currency, annual_premium, billing_account_ref, cover_starts_on, quote_id)
            VALUES (@t, @id, 1, now(), 'seed', now(), 'seed', @n, @p, 1, 1, @party, 'IN_FORCE', current_date, current_date + 364, 'ZAR', @premium, gen_random_uuid(), 'ISSUE', @q)
            """, ("t", tenant), ("id", id), ("n", "SGP-" + id.ToString("N")[^10..]), ("p", Product), ("party", party), ("premium", premium),
            ("q", (object?)quote ?? DBNull.Value));
        return id;
    }

    private async Task<Guid> LifeProposal(Guid tenant, Guid party, string product)
    {
        var id = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO life.proposal (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, proposal_number, product_code, product_version,
                                       applicant_party_id, channel_code, status, currency, frequency)
            VALUES (@t, @id, 1, now(), 'seed', now(), 'seed', @n, @p, 1, @party, 'DIRECT', 'DRAFT', 'ZAR', 'MONTHLY')
            """, ("t", tenant), ("id", id), ("n", "SLP-" + id.ToString("N")[^10..]), ("p", product), ("party", party));
        return id;
    }

    private static GeneralPolicyIssued Issued(Guid policy, Guid party) =>
        new(policy, "SGP-" + policy.ToString("N")[^10..], Product, 1, party, party, Guid.CreateVersion7(), "ANNUAL", "DEBIT_ORDER", "ZAR", 1_200m, TestClock.Today,
            TestClock.Today.AddDays(364), null);

    private static EventEnvelope Envelope<TEvent>(Guid tenant, TEvent integrationEvent, string type, string aggregateType, Guid aggregateId) =>
        new(Guid.CreateVersion7(), tenant, type, 1, DateTimeOffset.UtcNow, aggregateType, aggregateId, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(integrationEvent, JsonSerializerOptions.Web));

    /// <summary>Delivers the event to every consumer, as the relay does, and returns the Sales consumer's outcome.</summary>
    private async Task<DeliveryStatus> Deliver(EventEnvelope envelope, string suffix, string consumer = Consumer)
    {
        var factory = await fixture.Host();
        var outcome = (await factory.Services.GetRequiredService<IEventBus>().Deliver(envelope, CancellationToken.None)).Single(d => d.Consumer == $"{consumer}.{suffix}");
        outcome.Status.ShouldNotBe(DeliveryStatus.Failed, outcome.Error?.ToString());
        return outcome.Status;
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
        await db.ExecuteAsOwner("""
            INSERT INTO product.cfg_product_definitions_and_versions (tenant_id, id, code, version, effective_from, record_status, created_by, change_reason,
                                                                     product_code, domain, name, coverages, family_code, class_code, cover_starts_on)
            SELECT @t, gen_random_uuid(), @p, 1, @from, 'PUBLISHED', 'seed', 'published', @p, 'LIFE', 'Term', @coverages, 'LIFE-TERM', 'TERM', 'ISSUE'
            WHERE NOT EXISTS (SELECT 1 FROM product.cfg_product_definitions_and_versions WHERE tenant_id = @t AND code = @p)
            """, ("t", tenant), ("p", LifeProduct), ("from", From), ("coverages", new[] { "DEATH" }));
        // Slice 3 (SAL-007): a branch below a branch, the product taxonomy's classes and a billing frequency, through which targets are compared with production.
        foreach (var (node, type, parent) in new[] { ("SLROOT", "LEGAL_ENTITY", (string?)null), ("SLNORTH", "BRANCH", "SLROOT"), ("SLNORTHA", "BRANCH", "SLNORTH") })
        {
            await db.SeedStatic(tenant, "tenant.mst_organisation_structure", "ACTIVE", node, From, ("node_code", node), ("type", type), ("parent", (object?)parent ?? DBNull.Value),
                ("name", node));
        }

        await db.SeedStatic(tenant, "product.ref_product_taxonomy", "ACTIVE", "GEN-MOTOR", From, ("line", "GENERAL"), ("family_code", "GEN-MOTOR"), ("family_name", "Motor"),
            ("class_code", "MOTOR"), ("class_name", "Motor"));
        await db.SeedStatic(tenant, "product.ref_product_taxonomy", "ACTIVE", "LIFE-TERM", From, ("line", "LIFE"), ("family_code", "LIFE-TERM"), ("family_name", "Term"),
            ("class_code", "TERM"), ("class_name", "Term"));
        await db.SeedStatic(tenant, "billing.ref_billing_frequencies", "ACTIVE", "MONTHLY", From, ("label", "Monthly"), ("periods_per_year", 12));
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
