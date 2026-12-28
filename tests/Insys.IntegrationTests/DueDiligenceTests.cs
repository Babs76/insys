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
using System.Net.Http.Json;
using System.Text.Json;
using Insys.Billing.Contracts;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Documents.Contracts;
using Insys.Integration.Infrastructure.Partners;
using Insys.Party.Contracts;
using Insys.Party.Infrastructure;
using Insys.Tenancy.Contracts;
using Insys.Testing;
using Insys.Workflow.Contracts;
using Npgsql;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Insys.IntegrationTests;

/// <summary>
/// Customer due diligence (addenda/due-diligence.md, signed off 29 October 2026; Wave 3 batch 2), §11: screening and the
/// review of hits (F003), a true sanctions match and its unblocking by a second person, a PEP and enhanced due diligence
/// (OQ-126), the gates (OQ-123, §5), ongoing due diligence (OQ-124, OQ-125), risk classes and their override (F077), a
/// payout held for its payee, readiness (§7) and privacy (§3). Each test has a tenant of its own, new since V0092, so its
/// gates are on (it is entitled to LIFE), with a screening and an identity verification partner. The stub screening
/// provider matches names containing SANCTIONLIST, PEPLIST or MEDIALIST.
/// </summary>
public sealed class DueDiligenceTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly DateOnly Today = TestClock.Today;

    /// <summary>The BR-112 host's clock: 22:30 UTC on 1 November, 00:30 on 2 November in Johannesburg.</summary>
    private static readonly DateTimeOffset Br112Instant = new(2026, 11, 1, 22, 30, 0, TimeSpan.Zero);

    /// <summary>The BR-112 host's business date. Its tests seed from it, not from the run's date, which is later than it.</summary>
    private static readonly DateOnly Br112Today = new(2026, 11, 2);

    private static readonly string[] Permissions =
    [
        PartyPermissions.PartyCreate, PartyPermissions.PartyRead, PartyPermissions.PartyUpdate, PartyPermissions.DueDiligenceRead, PartyPermissions.DueDiligenceCheck,
        PartyPermissions.DueDiligenceOverrideRisk, PartyPermissions.DueDiligenceReport, PartyPermissions.DueDiligenceUnblock, PartyPermissions.DueDiligenceApproveEnhanced,
        DocumentPermissions.DocumentCreate, DocumentPermissions.DocumentRead, WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove, TenancyPermissions.Read,
    ];

    [Fact]
    public async Task AScreeningHit_OpensAReviewTask_AndStopsClearance_AFalsePositiveWithAReason_ClearsIt_F003()
    {
        var w = await World();
        var party = await w.Clerk.RegisterPerson("Sanctionlist");
        await w.Factory.DrainOutbox();

        // Screened when registered: the hit stops clearance, and compliance gets a review task about the party, which holds no hit.
        var view = await DueDiligence(w.Clerk, party);
        view.GetProperty("status").GetString().ShouldBe("REFERRED");
        Outstanding(view).ShouldContain("HIT_REVIEW");
        view.GetProperty("hits").ValueKind.ShouldBe(JsonValueKind.Null, "the clerk does not hold due_diligence.review_hit");
        (await Running(w, "DUE_DILIGENCE_HIT_REVIEW", party)).ShouldBe(1L);
        (await fixture.Database.ScalarAsOwner<string>(
            "SELECT t.queue_code FROM workflow.process_instance p JOIN workflow.task t ON t.tenant_id = p.tenant_id AND t.process_instance_id = p.id WHERE p.business_ref_id = @p",
            ("p", party))).ShouldBe("COMPLIANCE");
        (await Gate(w, party, DueDiligenceSteps.Payout, "GENERAL")).Outstanding.ShouldContain("HIT_REVIEW", "s26B: no payout with a hit unreviewed");

        var reviewed = await DueDiligence(w.Reviewer, party);
        var hit = reviewed.GetProperty("hits").EnumerateArray().Single();
        (hit.GetProperty("listType").GetString(), hit.GetProperty("review").ValueKind).ShouldBe(("SANCTIONS", JsonValueKind.Null));
        var url = $"/api/v1/party/parties/{party}/due-diligence/hits/{hit.GetProperty("id").GetGuid()}/review";
        (await w.Clerk.Send(HttpMethod.Post, url, new { outcome = "FALSE_POSITIVE", reason = "Different person" }, ifMatch: await ETag(w.Clerk, party))).StatusCode
            .ShouldBe(HttpStatusCode.Forbidden, "reviewing hits needs PARTY_REVIEW_SCREENING_HIT");
        (await w.Reviewer.Send(HttpMethod.Post, url, new { outcome = "FALSE_POSITIVE", reason = "" }, ifMatch: await ETag(w.Reviewer, party))).StatusCode
            .ShouldBe(HttpStatusCode.UnprocessableEntity, "a false positive needs a reason");
        var cleared = await w.Reviewer.Send(HttpMethod.Post, url, new { outcome = "FALSE_POSITIVE", reason = "Different birth date and nationality" },
            ifMatch: await ETag(w.Reviewer, party));
        cleared.StatusCode.ShouldBe(HttpStatusCode.OK, await cleared.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();

        view = await DueDiligence(w.Clerk, party);
        view.GetProperty("status").GetString().ShouldBe("IN_PROGRESS", "the hit no longer stops it; identity and address are still needed");
        Outstanding(view).ShouldBe(["IDENTITY", "ADDRESS"], ignoreOrder: true);
        (await Running(w, "DUE_DILIGENCE_HIT_REVIEW", party)).ShouldBe(0L, "the review task closes with the review");
        (await Gate(w, party, DueDiligenceSteps.Payout, "GENERAL")).Cleared.ShouldBeTrue("screened, no hit waiting");

        // F002: the identity (verified by the provider when added) and the address (verified by the clerk against a document) clear it.
        await AddIdentifier(w, party, "7501015009081");
        await Check(w, party, "ADDRESS", await Document(w, party));
        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), view.GetProperty("riskClass").GetString(), view.GetProperty("level").GetString()).ShouldBe(("CLEARED", "LOW", "STANDARD"));
        view.GetProperty("nextReviewOn").GetString().ShouldBe(Today.AddYears(5).ToString("yyyy-MM-dd"), "OQ-124: LOW is reviewed every 5 years");
        view.GetProperty("partyNumber").GetString().ShouldNotBeNullOrEmpty("BR-107: it says whose it is");
        (await Gate(w, party, DueDiligenceSteps.Issue, "LIFE")).Cleared.ShouldBeTrue();
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.outbox_event WHERE event_type = 'party.DueDiligenceCleared' AND aggregate_id = @p",
            ("p", party))).ShouldBeGreaterThanOrEqualTo(0L);
    }

    [Fact]
    public async Task ATrueSanctionsMatch_BlocksTheParty_NeedsAReport_OpensAComplianceCase_AndIsUnblockedOnlyByASecondPerson_F003()
    {
        var w = await World();
        var party = await w.Clerk.RegisterPerson("Sanctionlist Listed");
        await w.Factory.DrainOutbox();
        var hit = (await DueDiligence(w.Reviewer, party)).GetProperty("hits").EnumerateArray().Single().GetProperty("id").GetGuid();
        (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/hits/{hit}/review",
            new { outcome = "TRUE_MATCH", reason = "Same name, birth date and nationality" }, ifMatch: await ETag(w.Reviewer, party))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await w.Factory.DrainOutbox();

        var view = await DueDiligence(w.Reviewer, party);
        (view.GetProperty("status").GetString(), view.GetProperty("blocked").GetBoolean()).ShouldBe(("BLOCKED", true));
        view.GetProperty("hits")[0].GetProperty("reportRequired").GetBoolean().ShouldBeTrue("s28A: property of a sanctioned person is reported");
        (await Running(w, "DUE_DILIGENCE_SANCTIONS", party)).ShouldBe(1L, "compliance's case");
        (await Running(w, "DUE_DILIGENCE_HIT_REVIEW", party)).ShouldBe(0L);
        (await Gate(w, party, DueDiligenceSteps.Payout, "GENERAL")).Outstanding.ShouldContain("BLOCKED");

        // DE-061: the reviewed hit that needs a report is on the work list until the report is recorded.
        var due = (await (await w.Reviewer.GetAsync("/api/v1/party/due-diligence?reportsDue=true")).Json()).GetProperty("items").EnumerateArray().ToList();
        due.Select(d => d.GetProperty("partyId").GetGuid()).ShouldBe([party]);
        (due[0].GetProperty("reportsDue").GetInt32(), due[0].GetProperty("openHits").GetInt32()).ShouldBe((1, 0), "reviewed, so not an open hit, but still due a report");

        var reported = await w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/report", new { hitId = hit, reportType = "S28A", ficReference = "FIC-2026-0042" });
        reported.StatusCode.ShouldBe(HttpStatusCode.OK, await reported.Content.ReadAsStringAsync());
        (await (await w.Reviewer.GetAsync("/api/v1/party/due-diligence?reportsDue=true")).Json()).GetProperty("items").GetArrayLength()
            .ShouldBe(0, "reported, so no longer due");
        (await (await w.Reviewer.GetAsync("/api/v1/party/due-diligence?reportsDue=false")).Json()).GetProperty("items").EnumerateArray()
            .Select(d => d.GetProperty("partyId").GetGuid()).ShouldContain(party);
        (await DueDiligence(w.Reviewer, party)).GetProperty("hits")[0].GetProperty("ficReference").GetString().ShouldBe("FIC-2026-0042");

        // Unblocking is privileged and needs a second person: the requester cannot approve it; another holder of the permission can.
        var requested = await w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/unblock", new { reason = "Delisted by OFAC on review" });
        requested.StatusCode.ShouldBe(HttpStatusCode.OK, await requested.Content.ReadAsStringAsync());
        (await requested.Json()).GetProperty("unblockPending").GetBoolean().ShouldBeTrue();
        await w.Factory.DrainOutbox();
        var approval = await Waiting(w, PartyApprovals.UnblockBusinessRefType, party);
        (await (await w.Clerk.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await DueDiligence(w.Clerk, party)).GetProperty("blocked").GetBoolean().ShouldBeTrue();
        var approved = await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"");
        approved.StatusCode.ShouldBe(HttpStatusCode.NoContent, await approved.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();

        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("blocked").GetBoolean(), view.GetProperty("status").GetString()).ShouldBe((false, "IN_PROGRESS"));
        (await Running(w, "DUE_DILIGENCE_SANCTIONS", party)).ShouldBe(0L);
    }

    [Fact]
    public async Task APep_RaisesTheLevelToEnhanced_AndClearanceNeedsAnApproval_TheMakerCannotGive_OQ126()
    {
        var w = await World();
        var party = await w.Clerk.RegisterPerson("Peplist");
        await w.Factory.DrainOutbox();
        await AddIdentifier(w, party, "6802025009087");
        await Check(w, party, "ADDRESS", await Document(w, party));
        var hit = (await DueDiligence(w.Reviewer, party)).GetProperty("hits").EnumerateArray().Single();
        hit.GetProperty("listType").GetString().ShouldBe("PEP");
        (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/hits/{hit.GetProperty("id").GetGuid()}/review",
            new { outcome = "TRUE_MATCH", reason = "A member of a provincial legislature" }, ifMatch: await ETag(w.Reviewer, party))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await w.Factory.DrainOutbox();

        var view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("level").GetString(), view.GetProperty("riskClass").GetString(), view.GetProperty("status").GetString())
            .ShouldBe(("ENHANCED", "HIGH", "IN_PROGRESS"), "F077: the PEP factor's weight gives HIGH; §4.3: a PEP is ENHANCED");
        Outstanding(view).ShouldBe(["SOURCE_OF_FUNDS"]);

        // The source of funds, verified against a document, completes it: clearance waits for PARTY_APPROVE_ENHANCED_DD, and the clerk who completed it is the maker.
        await Check(w, party, "SOURCE_OF_FUNDS", await Document(w, party));
        await w.Factory.DrainOutbox();
        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), Outstanding(view).Single()).ShouldBe(("IN_PROGRESS", "ENHANCED_APPROVAL"));
        var approval = await Waiting(w, PartyApprovals.DueDiligenceBusinessRefType, party);
        (await (await w.Clerk.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).Code())
            .ShouldBe("MAKER_CHECKER_SAME_PERSON", "BR-109: the reviewer of the PEP hit contributed to the assessment");
        (await w.Approver.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await w.Factory.DrainOutbox();

        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), view.GetProperty("clearedBy").GetGuid()).ShouldBe(("CLEARED", w.ApproverId));
        view.GetProperty("nextReviewOn").GetString().ShouldBe(Today.AddYears(1).ToString("yyyy-MM-dd"), "OQ-124: HIGH is reviewed every year");
    }

    /// <summary>
    /// BR-109 / GAP-112: when the identity provider's result is the last check to complete, no person is acting, so the
    /// platform requests the enhanced approval (the system requester). It is created, says it was raised by the system, and a
    /// person with authority approves it; the party is cleared.
    /// </summary>
    [Fact]
    public async Task APep_WhoseProvidersCheckFinishesLast_GetsOneEnhancedApproval_RaisedByTheSystem_AskedAgainOnExpiry_NoContributorMayApprove_BR109()
    {
        var w = await World();
        var party = await w.Clerk.RegisterPerson("Peplist");
        await w.Factory.DrainOutbox();
        var hit = (await DueDiligence(w.Reviewer, party)).GetProperty("hits").EnumerateArray().Single();
        (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/hits/{hit.GetProperty("id").GetGuid()}/review",
            new { outcome = "TRUE_MATCH", reason = "A member of a provincial legislature" }, ifMatch: await ETag(w.Reviewer, party))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await w.Factory.DrainOutbox();
        await Check(w, party, "ADDRESS", await Document(w, party));
        await Check(w, party, "SOURCE_OF_FUNDS", await Document(w, party));
        var view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("level").GetString(), view.GetProperty("status").GetString()).ShouldBe(("ENHANCED", "IN_PROGRESS"));
        Outstanding(view).ShouldNotContain("ENHANCED_APPROVAL", "the identity check is still missing");

        // The identity provider's result completes it, with no person acting.
        await AddIdentifier(w, party, "6802025009087");
        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), Outstanding(view).Single()).ShouldBe(("IN_PROGRESS", "ENHANCED_APPROVAL"));
        var approval = await Waiting(w, PartyApprovals.DueDiligenceBusinessRefType, party);
        var waiting = await (await w.Reviewer.GetAsync($"/api/v1/workflow/approvals/{approval}")).Json();
        (waiting.GetProperty("makerId").GetGuid(), waiting.GetProperty("raisedBySystem").GetBoolean()).ShouldBe((MakerChecker.SystemMaker, true));
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM integration.parked_delivery WHERE tenant_id = @t AND status IN ('FAILING', 'DEAD_LETTERED')",
            ("t", w.Tenant))).ShouldBe(0, "no delivery failed on the way");

        // It expires unanswered: Party asks again, and exactly one enhanced approval is open for the party, raised by the system
        // again. Nobody gets a requester follow-up task, since no person requested it.
        await fixture.Database.ExecuteAsOwner("UPDATE workflow.approval SET expires_at = now() - interval '1 minute' WHERE id = @id", ("id", approval));
        await w.Factory.Services.GetRequiredService<Insys.Workflow.Infrastructure.WorkflowJobs>().Run(CancellationToken.None);
        await w.Factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(status, ',' ORDER BY requested_at) FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @p
            """, ("t", w.Tenant), ("r", PartyApprovals.DueDiligenceBusinessRefType), ("p", party))).ShouldBe("EXPIRED,REQUESTED");
        var expired = approval;
        approval = await Waiting(w, PartyApprovals.DueDiligenceBusinessRefType, party);
        approval.ShouldNotBe(expired);
        (await (await w.Approver.GetAsync($"/api/v1/workflow/approvals/{approval}")).Json()).GetProperty("raisedBySystem").GetBoolean().ShouldBeTrue();
        (await Running(w, "APPROVAL_FOLLOW_UP", party)).ShouldBe(0);
        (await DueDiligence(w.Clerk, party)).GetProperty("status").GetString().ShouldBe("IN_PROGRESS");

        // BR-109 (Ade, 30 October 2026): nobody who contributed may approve it, whatever order the results came in: not the clerk who
        // recorded the source of funds, nor the reviewer of the PEP hit. A compliance officer who took no part does.
        foreach (var contributor in new[] { w.Clerk, w.Reviewer })
        {
            (await (await contributor.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        }

        (await w.Approver.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await w.Factory.DrainOutbox();
        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), view.GetProperty("clearedBy").GetGuid()).ShouldBe(("CLEARED", w.ApproverId));
    }

    /// <summary>
    /// BR-109: a request Workflow cannot create (here, one with no requester at all) is never lost. Its delivery fails, is
    /// recorded as failing in the delivery ledger, which operations see in the parked deliveries view, and is retried with
    /// back-off until it is dead-lettered.
    /// </summary>
    [Fact]
    public async Task AnApprovalRequestThatCannotBeCreated_FailsItsDelivery_AndIsListedForOperations_NotLost_BR109()
    {
        var w = await World();
        var party = Guid.CreateVersion7();
        var requested = new BuildingBlocks.Contracts.Approvals.ApprovalRequested(PartyApprovals.DueDiligenceBusinessRefType, party, PartyApprovals.EnhancedDueDiligenceType,
            Guid.Empty, null, null, "Clear enhanced due diligence", null, PartyPermissions.DueDiligenceApproveEnhanced);
        var envelope = new EventEnvelope(Guid.CreateVersion7(), w.Tenant, "workflow.ApprovalRequested", 1, DateTimeOffset.UtcNow, "DueDiligence", party, Guid.CreateVersion7(),
            null, JsonSerializer.SerializeToElement(requested, JsonSerializerOptions.Web));
        // The delivery fails (Workflow refuses an approval with no requester): the bus says so, and the ledger keeps it to retry.
        (await Should.ThrowAsync<AggregateException>(() => w.Factory.Services.GetRequiredService<IEventBus>().Publish(envelope, CancellationToken.None)))
            .InnerExceptions.Single().ShouldBeOfType<ArgumentException>();

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.approval WHERE tenant_id = @t AND business_ref_id = @p", ("t", w.Tenant), ("p", party)))
            .ShouldBe(0);
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT status || ' ' || failures FROM integration.parked_delivery WHERE tenant_id = @t AND event_id = @e AND consumer LIKE 'workflow.%RequestApprovalPolicy%'
            """, ("t", w.Tenant), ("e", envelope.EventId))).ShouldBe("FAILING 1", "failed, to be retried with back-off");

        await fixture.Database.UserWithPermissions(w.Tenant, "dd-ops", Integration.Contracts.IntegrationPermissions.DeadLetterRead);
        var listed = await (await w.Factory.ClientFor(w.Tenant, "dd-ops").GetAsync("/api/v1/integration/parked-deliveries?status=Failing")).Json();
        listed.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("eventType").GetString()).ShouldContain("workflow.ApprovalRequested");
    }

    /// <summary>BR-109: the system requester is reserved: no user account may have its ID (V0097), so it cannot be given a role, sign in or decide.</summary>
    [Fact]
    public async Task TheSystemRequester_IsReserved_NoUserAccountMayHaveIt_BR109()
    {
        var w = await World();
        var user = await fixture.Database.UserWithPermissions(w.Tenant, "dd-plain-" + Guid.NewGuid().ToString("N")[..8]);
        var refused = await Should.ThrowAsync<Npgsql.PostgresException>(() => fixture.Database.ExecuteAsOwner(
            "UPDATE iam.user_account SET id = @s WHERE tenant_id = @t AND id = @u", ("s", MakerChecker.SystemMaker), ("t", w.Tenant), ("u", user)));
        (refused.SqlState, refused.ConstraintName).ShouldBe(("23514", "ck_user_account_not_system_requester"));
    }

    [Fact]
    public async Task TheGates_FollowTheSignedOffDefaults_AndAreOffForATenantThatExistedBefore_OQ123()
    {
        var w = await World();
        var unscreened = Guid.CreateVersion7();
        var member = await w.Clerk.RegisterPerson("Member");
        await w.Factory.DrainOutbox();

        // §5 defaults: quotes allowed; Life issue needs cleared due diligence; payouts need a sanctions screening in the last 30 days with no hit waiting.
        (await Gate(w, unscreened, DueDiligenceSteps.Quote, "LIFE")).Cleared.ShouldBeTrue();
        (await Gate(w, unscreened, DueDiligenceSteps.Issue, "GENERAL")).Cleared.ShouldBeTrue();
        var issue = await Gate(w, unscreened, DueDiligenceSteps.Issue, "LIFE");
        (issue.Cleared, issue.Outstanding.Single()).ShouldBe((false, "NOT_STARTED"));
        (await Gate(w, unscreened, DueDiligenceSteps.Payout, DueDiligenceSteps.AnyDomain)).Outstanding.ShouldBe(["SCREENING"]);
        (await Gate(w, member, DueDiligenceSteps.ClaimPayout, "HEALTH")).Cleared.ShouldBeTrue("a screened member with no hit is paid by Health as before");
        (await Gate(w, member, DueDiligenceSteps.Payout, DueDiligenceSteps.AnyDomain)).Cleared.ShouldBeTrue();
        var life = await Gate(w, member, DueDiligenceSteps.ClaimPayout, "LIFE");
        life.Cleared.ShouldBeFalse("Life needs the payee's CDD cleared");
        life.Outstanding.ShouldBe(["IDENTITY", "ADDRESS"], ignoreOrder: true);

        // A screening older than the gate allows is not enough (30 days). Two days over: from 22:00 UTC this host's test date, in UTC, is a day behind the tenant's date for the screening.
        await fixture.Database.ExecuteAsOwner("UPDATE party.due_diligence SET last_screened_at = now() - interval '32 days' WHERE party_id = @p", ("p", member));
        (await Gate(w, member, DueDiligenceSteps.ClaimPayout, "HEALTH")).Outstanding.ShouldBe(["SCREENING"]);

        // A tenant from before V0092 has its gates off (§5): everything is cleared.
        (await Gate(w with { Tenant = DatabaseFixture.TenantA }, unscreened, DueDiligenceSteps.Issue, "LIFE")).Cleared.ShouldBeTrue();
    }

    /// <summary>
    /// OQ-124, OQ-138: past its review date the party expires and Workflow opens the review. Its class reviews by a person (PERSON,
    /// the default), so a fresh screening keeps sanctions current but leaves it expired, and the review task cannot be closed by
    /// hand. A person with the review function completes the review (a fresh screening runs as part of it): the party clears,
    /// the reviewer is recorded, the next review counts from today, and the task closes. An identifier with no expiry date does
    /// not hold up the review.
    /// </summary>
    [Fact]
    public async Task APassedReviewDate_ExpiresTheParty_ARescreenLeavesItExpired_AndOnlyAPersonsReviewClearsIt_OQ124_OQ138()
    {
        var w = await World();
        var party = await w.Clerk.RegisterPerson("Reviewed");
        await w.Factory.DrainOutbox();
        await AddIdentifier(w, party, "7708085009086");
        await Check(w, party, "ADDRESS", await Document(w, party));
        (await DueDiligence(w.Clerk, party)).GetProperty("status").GetString().ShouldBe("CLEARED");
        (await (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/review", new { detailsCurrent = true },
            ifMatch: await ETag(w.Reviewer, party))).Code()).ShouldBe("DUE_DILIGENCE_NOT_UNDER_REVIEW", "no review is due yet");
        await Expire(w, party);
        (await Gate(w, party, DueDiligenceSteps.Issue, "LIFE")).Cleared.ShouldBeFalse("an expired party is not cleared");

        // The automatic screening: sanctions are current, but the review waits for a person.
        await Screen(w, party);
        var view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), Outstanding(view).Single(), view.GetProperty("reviewDue").GetBoolean()).ShouldBe(("EXPIRED", "PERIODIC_REVIEW", true));
        var task = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT p.id FROM workflow.process_instance p WHERE p.tenant_id = @t AND p.process_code = 'DUE_DILIGENCE_REVIEW' AND p.business_ref_id = @p AND p.ended_at IS NULL
            """, ("t", w.Tenant), ("p", party));
        var worker = "dd-wf-" + Guid.NewGuid().ToString("N")[..8];
        await fixture.Database.UserWithPermissions(w.Tenant, worker, WorkflowPermissions.ProcessRead, WorkflowPermissions.ProcessUpdate);
        var taskId = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM workflow.task WHERE tenant_id = @t AND process_instance_id = @p", ("t", w.Tenant), ("p", task));
        var version = await fixture.Database.ScalarAsOwner<long>("SELECT row_version FROM workflow.process_instance WHERE id = @p", ("p", task));
        var byHand = await w.Factory.ClientFor(w.Tenant, worker).Send(HttpMethod.Post, $"/api/v1/workflow/processes/{task}/tasks/{taskId}/complete",
            new { toState = "REVIEWED" }, ifMatch: $"\"{version}\"");
        (await byHand.Code()).ShouldBe("TASK_CLOSED_BY_ITS_RECORD");

        (await (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/review", new { detailsCurrent = false },
            ifMatch: await ETag(w.Reviewer, party))).Code()).ShouldBe("VALIDATION_FAILED", "the reviewer confirms the details are current");
        var reviewed = await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/review", new { detailsCurrent = true, note = "Address confirmed by phone" },
            ifMatch: await ETag(w.Reviewer, party));
        reviewed.StatusCode.ShouldBe(HttpStatusCode.OK, await reviewed.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), view.GetProperty("nextReviewOn").GetString(), view.GetProperty("reviewedBy").GetGuid(), view.GetProperty("reviewDue").GetBoolean())
            .ShouldBe(("CLEARED", Today.AddYears(5).ToString("yyyy-MM-dd"), w.ReviewerId, false));
        view.GetProperty("reviewedBySystem").GetBoolean().ShouldBeFalse();
        (await Running(w, "DUE_DILIGENCE_REVIEW", party)).ShouldBe(0L);
    }

    /// <summary>OQ-138: a class the tenant sets to AUTOMATIC (here LOW) ends its review on the fresh screening, with the system recorded as the reviewer.</summary>
    [Fact]
    public async Task AnAutomaticClass_ClearsOnAFreshScreening_WithTheSystemAsReviewer_OQ138()
    {
        var w = await World();
        await fixture.Database.SeedStatic(w.Tenant, "party.cfg_customer_risk_classes", "EFFECTIVE", "LOW", Today.AddDays(-1), ("risk_class", "LOW"), ("min_score", -1000),
            ("max_score", 29), ("dd_level", "STANDARD"), ("review_interval", TimeSpan.FromDays(365 * 5)), ("review_mode", "AUTOMATIC"));
        var party = await w.Clerk.RegisterPerson("Automatic");
        await w.Factory.DrainOutbox();
        await AddIdentifier(w, party, "7708085009086");
        await Check(w, party, "ADDRESS", await Document(w, party));
        await Expire(w, party);

        await Screen(w, party);
        var view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), view.GetProperty("reviewedBy").GetGuid(), view.GetProperty("reviewedBySystem").GetBoolean())
            .ShouldBe(("CLEARED", MakerChecker.SystemMaker, true));
        (await Running(w, "DUE_DILIGENCE_REVIEW", party)).ShouldBe(0L, "closed by the system when the party cleared");
    }

    /// <summary>
    /// BR-112 (GAP-116, ADR-025): a screening is fresh for a review from the start of the review date as the tenant sees
    /// it. At 22:30 UTC on 1 November it is 00:30 on 2 November in Johannesburg: a screening then, on the review date,
    /// ends an AUTOMATIC class's review. Judged from UTC midnight, it was a day early and the review stayed open.
    /// </summary>
    [Fact]
    public async Task AScreeningJustAfterLocalMidnightOnTheReviewDate_IsFreshForTheReview_BR112()
    {
        var host = await Br112Host();
        var w = await World(host, Br112Today);
        var reviewDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Br112Instant, TimeZoneInfo.FindSystemTimeZoneById(TestClock.DefaultTimeZone)).DateTime);
        reviewDate.ShouldBeGreaterThan(DateOnly.FromDateTime(Br112Instant.UtcDateTime), "the tenant's day has begun; UTC's has not");
        await fixture.Database.SeedStatic(w.Tenant, "party.cfg_customer_risk_classes", "EFFECTIVE", "LOW", Br112Today.AddDays(-1), ("risk_class", "LOW"), ("min_score", -1000),
            ("max_score", 29), ("dd_level", "STANDARD"), ("review_interval", TimeSpan.FromDays(365 * 5)), ("review_mode", "AUTOMATIC"));
        var party = await w.Clerk.RegisterPerson("Midnight");
        await w.Factory.DrainOutbox();
        await AddIdentifier(w, party, "7708085009086");
        await Check(w, party, "ADDRESS", await Document(w, party));
        (await DueDiligence(w.Clerk, party)).GetProperty("status").GetString().ShouldBe("CLEARED");

        // The review date is today, locally: the job expires the party, and a screening now (00:30 locally) is fresh for it.
        await fixture.Database.ExecuteAsOwner("UPDATE party.due_diligence SET next_review_on = @d WHERE party_id = @p", ("d", reviewDate), ("p", party));
        (await w.Factory.Services.GetRequiredService<DueDiligenceJobs>().RunForTenant(w.Tenant, CancellationToken.None))!.Expired.ShouldBe(1);
        await w.Factory.DrainOutbox();
        (await DueDiligence(w.Clerk, party)).GetProperty("status").GetString().ShouldBe("EXPIRED");
        await Screen(w, party);
        var view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), view.GetProperty("reviewedBySystem").GetBoolean()).ShouldBe(("CLEARED", true), view.GetRawText());
        (await Gate(w, party, DueDiligenceSteps.Payout, "GENERAL")).Cleared.ShouldBeTrue("screened today, within the payout's 30 days");
    }

    /// <summary>
    /// BR-112 (decided 30 October 2026): a screening age in hours counts in whole days rounded down, at least one, the stricter
    /// direction for a sanctions check. A 36-hour limit is one day: a screening yesterday (locally) is fresh, the day before not.
    /// </summary>
    [Fact]
    public async Task AScreeningAgeOf36Hours_IsOneDay_RoundedDown_BR112()
    {
        var w = await World(await Br112Host(), Br112Today);
        await fixture.Database.SeedStatic(w.Tenant, "party.cfg_due_diligence_gates", "EFFECTIVE", "GENERAL-PAYOUT", Br112Today.AddDays(-1), ("domain", "GENERAL"),
            ("step", DueDiligenceSteps.Payout), ("requirement", "SCREENED"), ("screening_max_age", TimeSpan.FromHours(36)));
        var party = await w.Clerk.RegisterPerson("Hourly");
        await w.Factory.DrainOutbox();

        // The host's business date is 2 November: 1 November is a day ago and 31 October two, in the tenant's zone (these instants keep their date from UTC to UTC+14).
        foreach (var (screened, fresh) in new[] { (new DateTimeOffset(2026, 11, 1, 2, 0, 0, TimeSpan.Zero), true), (new DateTimeOffset(2026, 10, 31, 2, 0, 0, TimeSpan.Zero), false) })
        {
            await fixture.Database.ExecuteAsOwner("UPDATE party.due_diligence SET last_screened_at = @s WHERE party_id = @p", ("s", screened), ("p", party));
            var gate = await Gate(w, party, DueDiligenceSteps.Payout, "GENERAL");
            (gate.Outstanding.Contains("SCREENING")).ShouldBe(!fresh, $"screened {screened:u}: {string.Join(", ", gate.Outstanding)}");
        }
    }

    /// <summary>
    /// A host of this class's own whose clock is 22:30 UTC on 1 November, 00:30 on 2 November in Johannesburg (BR-112). The
    /// class's shared host runs on the same database, so this one is allowed alongside it.
    /// </summary>
    private Task<InsysApiFactory> Br112Host() => fixture.Shared("dd-br112-2230-utc", () => new InsysApiFactory(fixture.Database,
        new Dictionary<string, string?> { ["Identity:PermissionCache:AllowMultipleInstances"] = "true" },
        time: new FakeTimeProvider(Br112Instant)).Warm());

    /// <summary>
    /// OQ-138: the reviewer contributed to the assessment, so they cannot give the party's enhanced approval on review; a person
    /// who took no part does. The approval of the earlier cycle does not make its approver a contributor now.
    /// </summary>
    [Fact]
    public async Task TheReviewerOfAnEnhancedParty_IsRefusedItsEnhancedApproval_AnotherPersonGivesIt_OQ138()
    {
        var w = await World();
        await fixture.Database.SeedStatic(w.Tenant, "party.cfg_customer_risk_factors", "EFFECTIVE", "ZA-TEST", Today.AddDays(-1), ("factor", "COUNTRY"),
            ("match_values", new[] { "ZA" }), ("weight", 70));
        var party = await w.Clerk.RegisterPerson("Highrisk");
        await w.Factory.DrainOutbox();
        await AddIdentifier(w, party, "6802025009087");
        await Check(w, party, "ADDRESS", await Document(w, party));
        await Check(w, party, "SOURCE_OF_FUNDS", await Document(w, party));
        (await w.Approver.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{await Waiting(w, PartyApprovals.DueDiligenceBusinessRefType, party)}/approve",
            ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await w.Factory.DrainOutbox();
        (await DueDiligence(w.Clerk, party)).GetProperty("status").GetString().ShouldBe("CLEARED");
        await Expire(w, party);

        var reviewed = await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/review", new { detailsCurrent = true },
            ifMatch: await ETag(w.Reviewer, party));
        reviewed.StatusCode.ShouldBe(HttpStatusCode.OK, await reviewed.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
        var view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), Outstanding(view).Single()).ShouldBe(("IN_PROGRESS", "ENHANCED_APPROVAL"));
        var approval = await Waiting(w, PartyApprovals.DueDiligenceBusinessRefType, party);
        (await (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await w.Approver.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await w.Factory.DrainOutbox();
        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("status").GetString(), view.GetProperty("reviewedBy").GetGuid(), view.GetProperty("clearedBy").GetGuid())
            .ShouldBe(("CLEARED", w.ReviewerId, w.ApproverId));
    }

    /// <summary>
    /// OQ-138: a review cannot complete while the identity check's document has a recorded expiry date that has passed and no newer
    /// one of its kind is on file; the refusal names the document type only. Once a new passport with a future expiry is recorded
    /// and verified, the same review completes.
    /// </summary>
    [Fact]
    public async Task AReview_IsRefusedOnAnExpiredPassport_AndCompletesOnceANewOneIsRecorded_OQ138()
    {
        var w = await World();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO party.ref_identity_document_types (tenant_id, code, version, effective_from, record_status, created_by, change_reason, country, doc_type, label, format_pattern)
            VALUES (@t, 'ZA-PASSPORT', 1, DATE '2026-01-01', 'ACTIVE', 'seed', 'test seed', 'ZA', 'PASSPORT', 'Passport', '^[A-Z][0-9]{8}$')
            """, ("t", w.Tenant));
        var party = await w.Clerk.RegisterPerson("Traveller");
        await w.Factory.DrainOutbox();
        await AddIdentifier(w, party, "M12345671", "PASSPORT", Today.AddDays(10));
        await Check(w, party, "ADDRESS", await Document(w, party));
        (await DueDiligence(w.Clerk, party)).GetProperty("status").GetString().ShouldBe("CLEARED");
        await Expire(w, party);
        await fixture.Database.ExecuteAsOwner("UPDATE party.party_identifier SET expiry_date = @d WHERE party_id = @p", ("d", Today.AddDays(-1)), ("p", party));

        var refused = await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/review", new { detailsCurrent = true },
            ifMatch: await ETag(w.Reviewer, party));
        var problem = await refused.Json();
        (problem.GetProperty("code").GetString(), problem.GetProperty("status").GetInt32()).ShouldBe(("DD_IDENTITY_DOCUMENT_EXPIRED", 422));
        problem.GetRawText().ShouldContain("PASSPORT");
        problem.GetRawText().ShouldNotContain("12345671", Case.Sensitive, "never the number");

        // A renewed passport, expiring later, is recorded beside the old one and verified by the provider; the review completes.
        await AddIdentifier(w, party, "M76543219", "PASSPORT", Today.AddYears(10));
        var reviewed = await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/review", new { detailsCurrent = true },
            ifMatch: await ETag(w.Reviewer, party));
        reviewed.StatusCode.ShouldBe(HttpStatusCode.OK, await reviewed.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
        var view = await DueDiligence(w.Clerk, party);
        view.GetProperty("status").GetString().ShouldBe("CLEARED");
        var passports = (await (await w.Clerk.GetAsync($"/api/v1/party/parties/{party}")).Json()).GetProperty("identifiers").EnumerateArray()
            .Where(i => i.GetProperty("docType").GetString() == "PASSPORT").ToList();
        passports.Select(i => (i.GetProperty("expiryDate").GetString(), i.GetProperty("verified").GetBoolean()))
            .ShouldBe([(Today.AddDays(-1).ToString("yyyy-MM-dd"), true), (Today.AddYears(10).ToString("yyyy-MM-dd"), true)], ignoreOrder: true);
    }

    // ---------------------------------------------------------------------------------------------------------------------------
    // The evidence and deciding split (role-templates.md, signed off by Ade on 21 November 2026), against due-diligence.md §4.3,
    // §4.2 (requirement sets) and the OQ-138 amendment at its top. The evidence user holds the General underwriter template as
    // built: PARTY_DUE_DILIGENCE and PARTY_RUN_DUE_DILIGENCE_CHECK, and no compliance function. Tests only; no behaviour changed.
    // ---------------------------------------------------------------------------------------------------------------------------

    /// <summary>The deciding side of the split: compliance's functions, the enhanced approval and the privileged unblock.</summary>
    private static readonly string[] Deciding =
    [
        "PARTY_REVIEW_SCREENING_HIT", "PARTY_COMPLETE_DUE_DILIGENCE_REVIEW", "PARTY_OVERRIDE_RISK_CLASS", "PARTY_RECORD_FIC_REPORT", "PARTY_UNBLOCK_DUE_DILIGENCE",
        "PARTY_APPROVE_ENHANCED_DD",
    ];

    /// <summary>
    /// §4.2, §4.3: a party with no hit clears once its requirement set's checks are recorded, by a user who holds only the evidence
    /// functions. STANDARD (Life, an individual) needs identity and address with sanctions and PEP; SIMPLIFIED needs identity and
    /// sanctions. No compliance function, approval or review takes part.
    /// </summary>
    [Theory]
    [InlineData("STANDARD")]
    [InlineData("SIMPLIFIED")]
    public async Task ACleanParty_ClearsOnTheEvidenceAlone_RecordedByAUserWithNoComplianceFunction_F003(string level)
    {
        var w = await World();
        if (level == "SIMPLIFIED")
        {
            await fixture.Database.SeedStatic(w.Tenant, "party.cfg_customer_risk_classes", "EFFECTIVE", "LOW", Today.AddDays(-1), ("risk_class", "LOW"), ("min_score", -1000),
                ("max_score", 29), ("dd_level", "SIMPLIFIED"), ("review_interval", TimeSpan.FromDays(365 * 5)));
        }

        var (evidence, evidenceId) = await EvidenceUser(w);
        var e = w with { Clerk = evidence };
        var party = await evidence.RegisterPerson("Clean" + level.ToLowerInvariant());
        await w.Factory.DrainOutbox();
        var view = await DueDiligence(evidence, party);
        (view.GetProperty("status").GetString(), view.GetProperty("level").GetString()).ShouldBe(("IN_PROGRESS", level));
        Outstanding(view).ShouldBe(level == "STANDARD" ? ["IDENTITY", "ADDRESS"] : ["IDENTITY"], ignoreOrder: true, "§4.2: the requirement set of the level");

        await Screen(e, party);
        await AddIdentifier(e, party, "7708085009086");
        if (level == "STANDARD")
        {
            await Check(e, party, "ADDRESS", await Document(e, party));
        }

        view = await DueDiligence(evidence, party);
        (view.GetProperty("status").GetString(), view.GetProperty("level").GetString(), Outstanding(view).Count).ShouldBe(("CLEARED", level, 0), view.GetRawText());
        view.GetProperty("checks").EnumerateArray().Select(c => c.GetProperty("checkedBy")).Where(c => c.ValueKind != JsonValueKind.Null).Select(c => c.GetGuid())
            .ShouldAllBe(by => by == evidenceId, "every check a person recorded is the evidence user's");
        (view.GetProperty("clearedBy").ValueKind, view.GetProperty("reviewedBy").ValueKind).ShouldBe((JsonValueKind.Null, JsonValueKind.Null), "no approval or review cleared it");
        (await Running(w, "DUE_DILIGENCE_HIT_REVIEW", party)).ShouldBe(0L);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.approval WHERE tenant_id = @t AND business_ref_id = @p", ("t", w.Tenant), ("p", party)))
            .ShouldBe(0L, "no approval was asked for");
        (await Gate(w, party, DueDiligenceSteps.Issue, "LIFE")).Cleared.ShouldBeTrue("the Life issue gate needs CDD CLEARED (§5)");
    }

    /// <summary>
    /// §4.3: a hit stops clearance. The evidence user records every check (identity, address, a fresh screening): the party stays
    /// REFERRED, the hits are hidden from them, and their review is refused (403). It clears only when a holder of
    /// PARTY_REVIEW_SCREENING_HIT marks the hits false positives.
    /// </summary>
    [Fact]
    public async Task AScreeningHit_IsNeverClearedWithoutTheComplianceFunction_TheEvidenceUserIsRefusedTheReview_F003()
    {
        var w = await World();
        var (evidence, _) = await EvidenceUser(w);
        var e = w with { Clerk = evidence };
        var party = await evidence.RegisterPerson("Sanctionlist Evidence");
        await w.Factory.DrainOutbox();
        await AddIdentifier(e, party, "7501015009081");
        await Check(e, party, "ADDRESS", await Document(e, party));
        await Screen(e, party);

        var view = await DueDiligence(evidence, party);
        (view.GetProperty("status").GetString(), Outstanding(view).Single()).ShouldBe(("REFERRED", "HIT_REVIEW"), view.GetRawText());
        view.GetProperty("hits").ValueKind.ShouldBe(JsonValueKind.Null, "hits are shown only to holders of PARTY_REVIEW_SCREENING_HIT (§9)");
        var hits = (await DueDiligence(w.Reviewer, party)).GetProperty("hits").EnumerateArray().Select(h => h.GetProperty("id").GetGuid()).ToList();
        hits.ShouldNotBeEmpty();
        (await evidence.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/hits/{hits[0]}/review",
            new { outcome = "FALSE_POSITIVE", reason = "Different person" }, ifMatch: await ETag(evidence, party))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await DueDiligence(evidence, party)).GetProperty("status").GetString().ShouldBe("REFERRED");

        foreach (var hit in hits)
        {
            var reviewed = await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/hits/{hit}/review",
                new { outcome = "FALSE_POSITIVE", reason = "Different birth date and nationality" }, ifMatch: await ETag(w.Reviewer, party));
            reviewed.StatusCode.ShouldBe(HttpStatusCode.OK, await reviewed.Content.ReadAsStringAsync());
        }

        await w.Factory.DrainOutbox();
        (await DueDiligence(evidence, party)).GetProperty("status").GetString().ShouldBe("CLEARED");
    }

    /// <summary>
    /// §4.3, OQ-126: a true PEP match makes the level ENHANCED. With the source of funds recorded by the evidence user the party
    /// stays uncleared, waiting for DUE_DILIGENCE_ENHANCED; the evidence user cannot approve it (403: it needs
    /// due_diligence.approve_enhanced). A holder of PARTY_APPROVE_ENHANCED_DD who took no part approves it, and the party clears.
    /// </summary>
    [Fact]
    public async Task AnEnhancedParty_IsNeverClearedWithoutTheComplianceFunction_OnlyByTheEnhancedApproval_F003()
    {
        var w = await World();
        var (evidence, _) = await EvidenceUser(w);
        var e = w with { Clerk = evidence };
        var party = await evidence.RegisterPerson("Peplist Evidence");
        await w.Factory.DrainOutbox();
        await AddIdentifier(e, party, "6802025009087");
        await Check(e, party, "ADDRESS", await Document(e, party));
        var hit = (await DueDiligence(w.Reviewer, party)).GetProperty("hits").EnumerateArray().Single().GetProperty("id").GetGuid();
        (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/hits/{hit}/review",
            new { outcome = "TRUE_MATCH", reason = "A member of a provincial legislature" }, ifMatch: await ETag(w.Reviewer, party))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await w.Factory.DrainOutbox();
        (await DueDiligence(evidence, party)).GetProperty("level").GetString().ShouldBe("ENHANCED");

        await Check(e, party, "SOURCE_OF_FUNDS", await Document(e, party));
        await Check(e, party, "ADDRESS", await Document(e, party));
        var view = await DueDiligence(evidence, party);
        (view.GetProperty("status").GetString(), Outstanding(view).Single()).ShouldBe(("IN_PROGRESS", "ENHANCED_APPROVAL"), view.GetRawText());
        var approval = await Waiting(w, PartyApprovals.DueDiligenceBusinessRefType, party);
        (await evidence.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await DueDiligence(evidence, party)).GetProperty("status").GetString().ShouldBe("IN_PROGRESS");

        var approved = await w.Approver.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"");
        approved.StatusCode.ShouldBe(HttpStatusCode.NoContent, await approved.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
        view = await DueDiligence(evidence, party);
        (view.GetProperty("status").GetString(), view.GetProperty("clearedBy").GetGuid()).ShouldBe(("CLEARED", w.ApproverId));
    }

    /// <summary>
    /// §4.3: a true sanctions match blocks the party. It stays BLOCKED after the evidence user records identity and address; the
    /// evidence user can neither ask to unblock it nor approve an unblock (403). Only PARTY_UNBLOCK_DUE_DILIGENCE, asked by one
    /// holder and approved by a second (DUE_DILIGENCE_UNBLOCK), lifts the block.
    /// </summary>
    [Fact]
    public async Task ABlockedParty_IsNeverClearedWithoutTheComplianceFunction_OnlyBySecondPersonUnblocking_F003()
    {
        var w = await World();
        var (evidence, _) = await EvidenceUser(w);
        var e = w with { Clerk = evidence };
        var party = await evidence.RegisterPerson("Sanctionlist Blocked");
        await w.Factory.DrainOutbox();
        var hit = (await DueDiligence(w.Reviewer, party)).GetProperty("hits").EnumerateArray().Single().GetProperty("id").GetGuid();
        (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/hits/{hit}/review",
            new { outcome = "TRUE_MATCH", reason = "Same name, birth date and nationality" }, ifMatch: await ETag(w.Reviewer, party))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await w.Factory.DrainOutbox();

        await AddIdentifier(e, party, "7501015009081");
        await Check(e, party, "ADDRESS", await Document(e, party));
        var view = await DueDiligence(evidence, party);
        (view.GetProperty("status").GetString(), view.GetProperty("blocked").GetBoolean()).ShouldBe(("BLOCKED", true), view.GetRawText());
        (await evidence.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/unblock", new { reason = "Delisted" })).StatusCode
            .ShouldBe(HttpStatusCode.Forbidden, "asking to unblock needs PARTY_UNBLOCK_DUE_DILIGENCE");

        var requested = await w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/unblock", new { reason = "Delisted by OFAC on review" });
        requested.StatusCode.ShouldBe(HttpStatusCode.OK, await requested.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
        var approval = await Waiting(w, PartyApprovals.UnblockBusinessRefType, party);
        (await evidence.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode
            .ShouldBe(HttpStatusCode.Forbidden, "approving the unblock needs due_diligence.unblock");
        (await (await w.Clerk.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await DueDiligence(evidence, party)).GetProperty("blocked").GetBoolean().ShouldBeTrue();

        var approved = await w.Approver.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"");
        approved.StatusCode.ShouldBe(HttpStatusCode.NoContent, await approved.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
        view = await DueDiligence(evidence, party);
        (view.GetProperty("blocked").GetBoolean(), view.GetProperty("status").GetString()).ShouldBe((false, "CLEARED"), view.GetRawText());
    }

    /// <summary>
    /// OQ-138 (the amendment at the top of due-diligence.md), F077: an EXPIRED party whose class reviews by a person (PERSON, the
    /// default) is not cleared by a fresh screening or a recorded check from the evidence user, who is refused the review (403).
    /// Only PARTY_COMPLETE_DUE_DILIGENCE_REVIEW clears it.
    /// </summary>
    [Fact]
    public async Task AnExpiredParty_InPersonReviewMode_IsNeverClearedWithoutTheComplianceFunction_OnlyByTheReview_F077_OQ138()
    {
        var w = await World();
        var (evidence, _) = await EvidenceUser(w);
        var e = w with { Clerk = evidence };
        var party = await evidence.RegisterPerson("Expiring Evidence");
        await w.Factory.DrainOutbox();
        await AddIdentifier(e, party, "7708085009086");
        await Check(e, party, "ADDRESS", await Document(e, party));
        (await DueDiligence(evidence, party)).GetProperty("status").GetString().ShouldBe("CLEARED");
        await Expire(w, party);

        await Screen(e, party);
        await Check(e, party, "ADDRESS", await Document(e, party));
        var view = await DueDiligence(evidence, party);
        (view.GetProperty("status").GetString(), Outstanding(view).Single()).ShouldBe(("EXPIRED", "PERIODIC_REVIEW"), view.GetRawText());
        (await evidence.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/review", new { detailsCurrent = true },
            ifMatch: await ETag(evidence, party))).StatusCode.ShouldBe(HttpStatusCode.Forbidden, "completing the review needs PARTY_COMPLETE_DUE_DILIGENCE_REVIEW");
        (await DueDiligence(evidence, party)).GetProperty("status").GetString().ShouldBe("EXPIRED");

        var reviewed = await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/review", new { detailsCurrent = true },
            ifMatch: await ETag(w.Reviewer, party));
        reviewed.StatusCode.ShouldBe(HttpStatusCode.OK, await reviewed.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
        view = await DueDiligence(evidence, party);
        (view.GetProperty("status").GetString(), view.GetProperty("reviewedBy").GetGuid()).ShouldBe(("CLEARED", w.ReviewerId));
    }

    /// <summary>
    /// A user holding the General underwriter template as built (role-templates.md): the evidence functions and none of
    /// <see cref="Deciding"/>. It also pins the split the addendum records: evidence in the two underwriters, the membership
    /// administrator and the compliance officer; deciding in the compliance officer only; the enhanced approval in no template.
    /// </summary>
    private async Task<(HttpClient Client, Guid Id)> EvidenceUser(DdWorld w)
    {
        var catalogue = Insys.BuildingBlocks.Api.Functions.FunctionRegistry.All();
        var templates = Insys.Identity.Api.RoleTemplates.All;
        HashSet<string> Functions(string code) =>
            [.. Insys.Identity.Api.RoleTemplates.Expand(templates.Single(t => t.Code == code), catalogue).Select(f => f.Code)];
        foreach (var code in new[] { "GENERAL_UNDERWRITER", "LIFE_UNDERWRITER", "HEALTH_MEMBERSHIP_ADMINISTRATOR", "COMPLIANCE_OFFICER" })
        {
            Functions(code).IsSupersetOf(["PARTY_DUE_DILIGENCE", "PARTY_RUN_DUE_DILIGENCE_CHECK"]).ShouldBeTrue($"{code} holds the evidence functions");
        }

        templates.Where(t => Functions(t.Code).Overlaps(Deciding)).Select(t => t.Code).ShouldBe(["COMPLIANCE_OFFICER"], "only compliance decides");
        Functions("COMPLIANCE_OFFICER").Intersect(Deciding).ShouldBe(Deciding.Where(d => d != "PARTY_APPROVE_ENHANCED_DD"), ignoreOrder: true);
        templates.Where(t => (t.Approves ?? []).Any(a => a is PartyApprovals.EnhancedDueDiligenceType or PartyApprovals.RiskClassOverrideType or PartyApprovals.UnblockType))
            .Select(t => (t.Code, string.Join(",", t.Approves!.Where(a => a.StartsWith("DUE_DILIGENCE_", StringComparison.Ordinal)).Order(StringComparer.Ordinal))))
            .ShouldBe([("COMPLIANCE_OFFICER", $"{PartyApprovals.RiskClassOverrideType},{PartyApprovals.UnblockType}")], "the enhanced approval is in no template");

        var subject = "dd-evidence-" + Guid.NewGuid().ToString("N")[..8];
        var id = await fixture.Database.UserWithFunctions(w.Tenant, subject, [.. Functions("GENERAL_UNDERWRITER")]);
        return (w.Factory.ClientFor(w.Tenant, subject), id);
    }

    private async Task Expire(DdWorld w, Guid party)
    {
        await fixture.Database.ExecuteAsOwner("UPDATE party.due_diligence SET next_review_on = @d WHERE party_id = @p", ("d", Today.AddDays(-1)), ("p", party));
        var run = await w.Factory.Services.GetRequiredService<DueDiligenceJobs>().RunForTenant(w.Tenant, CancellationToken.None);
        run!.Expired.ShouldBe(1);
        await w.Factory.DrainOutbox();
        (await DueDiligence(w.Clerk, party)).GetProperty("status").GetString().ShouldBe("EXPIRED");
        (await Running(w, "DUE_DILIGENCE_REVIEW", party)).ShouldBe(1L);
    }

    /// <summary>A screening as the monthly job runs it: no person reviews anything.</summary>
    private static async Task Screen(DdWorld w, Guid party)
    {
        var screened = await w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/checks", new { checkType = "SCREENING" }, idempotent: true);
        screened.StatusCode.ShouldBe(HttpStatusCode.OK, await screened.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
    }

    [Fact]
    public async Task AProvidersListUpdate_ScreensAgainThePartiesScreenedOnTheOlderList_OQ125()
    {
        var w = await World();
        var party = await w.Clerk.RegisterPerson("Relisted");
        await w.Factory.DrainOutbox();
        (await ListVersion(party)).ShouldBe(StubScreeningLists.InitialVersion);
        var jobs = w.Factory.Services.GetRequiredService<DueDiligenceJobs>();
        (await jobs.RunForTenant(w.Tenant, CancellationToken.None))!.Rescreened.ShouldBe(0, "screened on today's lists");

        StubScreeningLists.Update(w.Tenant, "STUB-2");
        (await jobs.RunForTenant(w.Tenant, CancellationToken.None))!.Rescreened.ShouldBe(1);
        (await ListVersion(party)).ShouldBe("STUB-2");
    }

    [Fact]
    public async Task RiskFactors_GiveTheConfiguredClass_AndAnOverrideNeedsASecondPersonAndIsAudited_F077()
    {
        var w = await World();

        // The tenant's own factors replace the platform's: a South African resident scores 70, which is HIGH.
        await fixture.Database.SeedStatic(w.Tenant, "party.cfg_customer_risk_factors", "EFFECTIVE", "ZA-TEST", Today.AddDays(-1), ("factor", "COUNTRY"),
            ("match_values", new[] { "ZA" }), ("weight", 70));
        var party = await w.Clerk.RegisterPerson("Classified");
        await w.Factory.DrainOutbox();
        var view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("riskScore").GetInt32(), view.GetProperty("riskClass").GetString(), view.GetProperty("level").GetString()).ShouldBe((70, "HIGH", "ENHANCED"));

        var asked = await w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/risk-class", new { riskClass = "MEDIUM", reason = "Long-standing local client" });
        asked.StatusCode.ShouldBe(HttpStatusCode.OK, await asked.Content.ReadAsStringAsync());
        (await asked.Json()).GetProperty("pendingOverrideClass").GetString().ShouldBe("MEDIUM");
        await w.Factory.DrainOutbox();
        (await DueDiligence(w.Clerk, party)).GetProperty("riskClass").GetString().ShouldBe("HIGH", "it applies once approved");
        var approval = await Waiting(w, PartyApprovals.RiskOverrideBusinessRefType, party);
        (await (await w.Clerk.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await w.Factory.DrainOutbox();

        view = await DueDiligence(w.Clerk, party);
        (view.GetProperty("riskClass").GetString(), view.GetProperty("riskClassOverridden").GetBoolean(), view.GetProperty("level").GetString())
            .ShouldBe(("MEDIUM", true, "STANDARD"));
        foreach (var operation in new[] { "OverrideRiskClass", "ApproveDueDiligence", "ReadDueDiligence" })
        {
            (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND operation = @o", ("t", w.Tenant), ("o", operation)))
                .ShouldBeGreaterThan(0L, operation);
        }
    }

    [Fact]
    public async Task ARefundToAPayeeWithAHitWaiting_IsHeldOutOfTheBatches_AndReleasedOnceTheHitIsCleared_OQ123()
    {
        var w = await World();
        await fixture.Database.SeedStatic(w.Tenant, "payment.mst_payment_provider_and_bank_register", "ACTIVE", "SIMULATOR", Today.AddDays(-30),
            ("provider_code", "SIMULATOR"), ("type", "PAYMENT_GATEWAY"), ("supported_methods", new[] { "EFT" }), ("credential_ref", "vault:simulator"));
        await fixture.Database.SeedStatic(w.Tenant, "payment.ref_payment_methods", "ACTIVE", "EFT", Today.AddDays(-30), ("method_code", "EFT"), ("direction", "PAY"),
            ("currencies", new[] { "ZAR" }), ("countries", new[] { "ZA" }));
        var payee = await w.Clerk.RegisterPerson("Sanctionlist Refund");
        await w.Factory.DrainOutbox();

        var refund = Guid.CreateVersion7();
        var approved = new EventEnvelope(Guid.CreateVersion7(), w.Tenant, "billing.RefundApproved", 1, DateTimeOffset.UtcNow, "Refund", refund, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(new RefundApproved(refund, Guid.CreateVersion7(), payee, Guid.CreateVersion7(), 210.00m, "ZAR"), JsonSerializerOptions.Web));
        await w.Factory.Services.GetRequiredService<IEventBus>().Deliver(approved, CancellationToken.None);
        await w.Factory.DrainOutbox();
        (await Held(refund)).ShouldBe("DUE_DILIGENCE_NOT_CLEARED", "held, not refused: the payment exists and waits outside the batches");

        // DE-062: the held payout is found by its held reason, and an unknown reason is refused.
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await fixture.Database.UserWithPermissions(w.Tenant, $"dd-payments-{suffix}", [Insys.Payments.Contracts.PaymentPermissions.PaymentRead]);
        var payments = w.Factory.ClientFor(w.Tenant, $"dd-payments-{suffix}");
        var heldList = await payments.GetAsync("/api/v1/payments/payments?heldReason=DUE_DILIGENCE_NOT_CLEARED");
        heldList.StatusCode.ShouldBe(HttpStatusCode.OK, await heldList.Content.ReadAsStringAsync());
        var heldItems = (await heldList.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray().ToList();
        heldItems.Select(i => i.GetProperty("idempotencyKey").GetString()).ShouldBe([$"REFUND:{refund:N}"]);
        heldItems.Single().GetProperty("heldReason").GetString().ShouldBe("DUE_DILIGENCE_NOT_CLEARED");
        (await payments.GetAsync("/api/v1/payments/payments?heldReason=SOMETHING_ELSE")).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        var hit = (await DueDiligence(w.Reviewer, payee)).GetProperty("hits").EnumerateArray().Single().GetProperty("id").GetGuid();
        (await w.Reviewer.Send(HttpMethod.Post, $"/api/v1/party/parties/{payee}/due-diligence/hits/{hit}/review", new { outcome = "FALSE_POSITIVE", reason = "Not the same person" },
            ifMatch: await ETag(w.Reviewer, payee))).StatusCode.ShouldBe(HttpStatusCode.OK);
        await w.Factory.DrainOutbox();
        (await Held(refund)).ShouldBeNull("released for the next batch once the payee is cleared for a payout");
        (await (await payments.GetAsync("/api/v1/payments/payments?heldReason=DUE_DILIGENCE_NOT_CLEARED")).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("items").GetArrayLength().ShouldBe(0, "a released payout is no longer listed as held");
    }

    [Fact]
    public async Task Readiness_FlagsALifeTenantWithItsGatesOff_AndAGatedTenantWithoutAProviderOrAReviewer_OQ123()
    {
        var gated = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(gated, "DDR" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), dueDiligenceGates: true);
        await fixture.Database.UserWithPermissions(gated, "dd-ready", TenancyPermissions.Read);
        var factory = await fixture.Host();
        var checks = await Checks(factory.ClientFor(gated, "dd-ready"));
        checks["DUE_DILIGENCE_LIFE_GATE"].ShouldBeEmpty("a new LIFE tenant has its gates on");
        checks["DUE_DILIGENCE_PROVIDER"].ShouldBe(["SCREENING", "IDENTITY_VERIFICATION"]);
        checks["DUE_DILIGENCE_REVIEWER"].ShouldBe(["PARTY_REVIEW_SCREENING_HIT", "PARTY_COMPLETE_DUE_DILIGENCE_REVIEW"], "OQ-138: a role also completes periodic reviews");

        await fixture.Database.UserWithPermissions(DatabaseFixture.TenantB, "dd-ready-b", TenancyPermissions.Read);
        checks = await Checks(factory.ClientFor(DatabaseFixture.TenantB, "dd-ready-b"));
        checks["DUE_DILIGENCE_LIFE_GATE"].ShouldBe(["GATES_OFF"], "a tenant from before V0092 starts with its gates off, and readiness flags it");
        checks["DUE_DILIGENCE_PROVIDER"].ShouldBeEmpty("with the gates off, nothing needs a provider");
    }

    [Fact]
    public async Task NoEventTaskOrAuditEntry_CarriesAHitsListNameOrScore_AndAPortalSchemaHasNoDueDiligence_DueDiligence3()
    {
        var w = await World();
        var party = await w.Clerk.RegisterPerson("Sanctionlist Private");
        await w.Factory.DrainOutbox();
        foreach (var sql in new[]
                 {
                     "SELECT count(*) FROM party.outbox_event WHERE tenant_id = @t AND (payload::text ILIKE '%sanctionlist%' OR payload::text ILIKE '%STUB SANCTIONS%' OR payload::text LIKE '%92.5%')",
                     "SELECT count(*) FROM workflow.outbox_event WHERE tenant_id = @t AND (payload::text ILIKE '%sanctionlist%' OR payload::text ILIKE '%STUB SANCTIONS%')",
                     "SELECT count(*) FROM workflow.approval WHERE tenant_id = @t AND reason ILIKE '%sanctionlist%'",
                     "SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND (details::text ILIKE '%STUB SANCTIONS%' OR details::text LIKE '%92.5%')",
                     "SELECT count(*) FROM integration.external_call_log WHERE tenant_id = @t AND row_to_json(external_call_log)::text ILIKE '%sanctionlist%'",
                 })
        {
            (await fixture.Database.ScalarAsOwner<long>(sql, ("t", w.Tenant))).ShouldBe(0L, sql);
        }

        // §6: no portal operation's documented response has a due diligence field.
        var portal = DocumentedSchema.PortalResponseProperties();
        foreach (var field in new[] { "riskClass", "riskScore", "riskClassOverridden", "hits", "ficReference", "lastScreenedAt", "nextReviewOn", "dueDiligence", "heldReason" })
        {
            portal.ShouldNotContain(field);
        }
    }

    private sealed record DdWorld(InsysApiFactory Factory, Guid Tenant, HttpClient Clerk, HttpClient Reviewer, Guid ReviewerId, HttpClient Approver, Guid ApproverId);

    /// <summary>
    /// BR-115: the screening on registration has opened the record but not committed it when the first check runs. The check waits on the
    /// unique party index, loses, and runs again on what is committed. Without IRetryOnConflict this answers 409 DUPLICATE_RECORD.
    /// </summary>
    [Fact]
    public async Task TheFirstCheck_RacingTheScreeningThatOpensTheRecord_Succeeds_WithOneRecord_BR115()
    {
        var w = await World();
        var party = await w.Clerk.RegisterPerson("Racer");
        var transaction = await OpenTheRecordUncommitted(w, party);
        await using (transaction)
        {
            var check = w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/checks", new { checkType = "SCREENING" }, idempotent: true);
            await WaitingOnTheRecord(check);
            await transaction.CommitAsync();
            var response = await check;
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        }

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.due_diligence WHERE party_id = @p", ("p", party))).ShouldBe(1L);
        (await DueDiligence(w.Clerk, party)).GetProperty("checks").GetArrayLength().ShouldBeGreaterThan(0);
    }

    /// <summary>BR-115: adding a passport waits for a screening in flight, as the record's foreign key holds the party's row, and is then simply saved.</summary>
    [Fact]
    public async Task APassportAddedStraightAfterRegistering_WaitsForTheScreening_AndIsAdded_BR115()
    {
        var w = await World();
        await Passports(w);
        var party = await w.Clerk.RegisterPerson("Traveller");
        var url = $"/api/v1/party/parties/{party}";
        var transaction = await OpenTheRecordUncommitted(w, party);
        await using (transaction)
        {
            var adding = w.Clerk.Send(HttpMethod.Post, $"{url}/identifiers", new { docType = "PASSPORT", country = "ZA", number = "A12345678" }, ifMatch: (await w.Clerk.GetAsync(url)).ETag());
            await WaitingOnTheRecord(adding);
            await transaction.CommitAsync();
            var added = await adding;
            added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        }

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.due_diligence WHERE party_id = @p", ("p", party))).ShouldBe(1L);
    }

    /// <summary>
    /// BR-115: verifying a passport against a document opens the record under the party's If-Match, which the plain retry leaves out, so it raced
    /// the screening and answered 409 DUPLICATE_RECORD. It now retries too, and If-Match still holds.
    /// </summary>
    [Fact]
    public async Task VerifyingAPassport_RacingTheScreeningThatOpensTheRecord_Succeeds_WithOneRecord_BR115()
    {
        var w = await World();
        await Passports(w);
        var party = await w.Clerk.RegisterPerson("Verified");
        var document = await Document(w, party);
        var url = $"/api/v1/party/parties/{party}";
        var added = await w.Clerk.Send(HttpMethod.Post, $"{url}/identifiers", new { docType = "PASSPORT", country = "ZA", number = "B12345678" }, ifMatch: (await w.Clerk.GetAsync(url)).ETag());
        added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        var identifier = (await added.Json()).GetProperty("id").GetGuid();
        var etag = (await w.Clerk.GetAsync(url)).ETag();
        var body = new { verificationRef = "PP-SEEN", documentId = document };
        var transaction = await OpenTheRecordUncommitted(w, party);
        await using (transaction)
        {
            var verify = w.Clerk.Send(HttpMethod.Post, $"{url}/identifiers/{identifier}/verify", body, ifMatch: etag);
            await WaitingOnTheRecord(verify);
            await transaction.CommitAsync();
            var verified = await verify;
            verified.IsSuccessStatusCode.ShouldBeTrue(await verified.Content.ReadAsStringAsync());
        }

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.due_diligence WHERE party_id = @p", ("p", party))).ShouldBe(1L);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.due_diligence_check WHERE party_id = @p AND check_type = 'IDENTITY'", ("p", party))).ShouldBe(1L);
        (await w.Clerk.Send(HttpMethod.Post, $"{url}/identifiers/{identifier}/verify", body, ifMatch: etag)).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed, "the party has moved on");
    }

    /// <summary>BR-115: an organisation's first beneficial owner opens the record too, so it can race the screening the same way.</summary>
    [Fact]
    public async Task TheFirstBeneficialOwner_RacingTheScreeningThatOpensTheRecord_Succeeds_WithOneRecord_BR115()
    {
        var w = await World();
        await fixture.Database.SeedStatic(w.Tenant, "party.ref_party_types_and_legal_forms", "ACTIVE", "BR115", Today.AddYears(-1), ("party_kind", "ORGANISATION"), ("label", "Private company"));
        var registered = await w.Clerk.Send(HttpMethod.Post, "/api/v1/party/parties", new { organisation = new { legalName = "Racer (Pty) Ltd", legalFormCode = "BR115" }, confirmNew = true, reason = "A separate test organisation" },
            idempotent: true);
        registered.StatusCode.ShouldBe(HttpStatusCode.Created, await registered.Content.ReadAsStringAsync());
        var organisation = (await registered.Json()).GetProperty("id").GetGuid();
        var owner = await w.Clerk.RegisterPerson("Owner");
        var document = await Document(w, organisation);
        var transaction = await OpenTheRecordUncommitted(w, organisation);
        await using (transaction)
        {
            var recording = w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{organisation}/beneficial-owners",
                new { ownerPartyId = owner, controlType = "OWNERSHIP", sharePercent = 60m, establishedBy = "DOCUMENT", documentId = document }, idempotent: true);
            await WaitingOnTheRecord(recording);
            await transaction.CommitAsync();
            var recorded = await recording;
            recorded.IsSuccessStatusCode.ShouldBeTrue(await recorded.Content.ReadAsStringAsync());
        }

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.due_diligence WHERE party_id = @p", ("p", organisation))).ShouldBe(1L);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.beneficial_owner WHERE party_id = @p", ("p", organisation))).ShouldBe(1L);
    }

    private Task Passports(DdWorld w) => fixture.Database.ExecuteAsOwner("""
        INSERT INTO party.ref_identity_document_types (tenant_id, code, version, effective_from, record_status, created_by, change_reason, country, doc_type, label, format_pattern)
        VALUES (@t, 'ZA-PP', 1, DATE '2026-01-01', 'ACTIVE', 'seed', 'test seed', 'ZA', 'PASSPORT', 'Passport', '^[A-Z][0-9]{8}$')
        """, ("t", w.Tenant));

    /// <summary>Holds, in a transaction of its own, the insert the screening on registration makes first.</summary>
    private async Task<NpgsqlTransaction> OpenTheRecordUncommitted(DdWorld w, Guid party)
    {
        var connection = new NpgsqlConnection(fixture.Database.OwnerConnectionString);
        await connection.OpenAsync();
        var transaction = await connection.BeginTransactionAsync();
        await using var insert = new NpgsqlCommand("""
            INSERT INTO party.due_diligence (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, party_id, status, dd_level)
            VALUES (@t, gen_random_uuid(), 1, now(), 'screening', now(), 'screening', @p, 'NOT_STARTED', 'STANDARD')
            """, connection, transaction);
        insert.Parameters.AddWithValue("t", w.Tenant);
        insert.Parameters.AddWithValue("p", party);
        await insert.ExecuteNonQueryAsync();
        return transaction;
    }

    /// <summary>Until the request is blocked on the uncommitted insert into the record. A request that answers first didn't race it.</summary>
    private async Task WaitingOnTheRecord(Task<HttpResponseMessage> request)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM pg_locks WHERE NOT granted AND locktype = 'transactionid'") == 0)
        {
            if (request.IsCompleted)
            {
                throw new ShouldAssertException($"It answered without waiting: {(int)(await request).StatusCode} {await (await request).Content.ReadAsStringAsync()}");
            }

            DateTime.UtcNow.ShouldBeLessThan(deadline, "nothing came to wait on the record");
            await Task.Delay(50);
        }
    }

    /// <summary>A tenant and its people, its config in force from the day before <paramref name="today"/> (the shared hosts': the run's date).</summary>
    private async Task<DdWorld> World(InsysApiFactory? host = null, DateOnly? today = null)
    {
        var factory = host ?? await fixture.Host();
        var from = today ?? Today;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Guid.CreateVersion7();
        var db = fixture.Database;
        await db.SeedTenant(tenant, "DD" + suffix.ToUpperInvariant(), dueDiligenceGates: true);
        var clerk = await db.UserWithPermissions(tenant, $"dd-clerk-{suffix}", Permissions);
        var reviewer = await db.UserWithPermissions(tenant, $"dd-review-{suffix}", [.. Permissions, PartyPermissions.DueDiligenceReviewHit, PartyPermissions.DueDiligenceReview]);
        // BR-109: a compliance officer who took no part in the assessment, for the enhanced approval.
        var approver = await db.UserWithPermissions(tenant, $"dd-approve-{suffix}", Permissions);
        var officer = await db.RoleWithPermissions(tenant);
        await db.AssignRole(tenant, clerk, officer);
        await db.AssignRole(tenant, reviewer, officer);
        await db.AssignRole(tenant, approver, officer);
        foreach (var type in new[] { PartyApprovals.EnhancedDueDiligenceType, PartyApprovals.RiskClassOverrideType, PartyApprovals.UnblockType })
        {
            await db.SeedStatic(tenant, "workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", $"AUTH-{type}", from.AddYears(-1), ("role_code", officer),
                ("transaction_type", type), ("limit_value", 1_000_000m), ("delegation_allowed", false));
        }

        foreach (var (partner, type) in new[] { ("SCR-1", "SCREENING"), ("IDV-1", "IDENTITY_VERIFICATION") })
        {
            await db.SeedStatic(tenant, "integration.mst_partner_register", "ACTIVE", partner, from.AddDays(-1), ("partner_code", partner), ("partner_type", type),
                ("legal_name", $"{type} (stub)"), ("status", "ACTIVE"));
        }

        await db.ExecuteAsOwner("""
            INSERT INTO party.ref_identity_document_types (tenant_id, code, version, effective_from, record_status, created_by, change_reason, country, doc_type, label, format_pattern)
            VALUES (@t, 'ZA-NID', 1, DATE '2026-01-01', 'ACTIVE', 'seed', 'test seed', 'ZA', 'NATIONAL_ID', 'National identity number', '^[0-9]{13}$')
            """, ("t", tenant));
        await db.SeedStatic(tenant, "document.ref_document_categories", "ACTIVE", "KYC", from.AddDays(-1), ("category_code", "KYC"), ("label", "Due diligence evidence"),
            ("classification", "PERSONAL"), ("domain", "ALL"), ("allowed_roles", Array.Empty<string>()));
        return new DdWorld(factory, tenant, factory.ClientFor(tenant, $"dd-clerk-{suffix}"), factory.ClientFor(tenant, $"dd-review-{suffix}"), reviewer,
            factory.ClientFor(tenant, $"dd-approve-{suffix}"), approver);
    }

    private static async Task<JsonElement> DueDiligence(HttpClient client, Guid party)
    {
        var response = await client.GetAsync($"/api/v1/party/parties/{party}/due-diligence");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Json();
    }

    private static async Task<string> ETag(HttpClient client, Guid party) => (await client.GetAsync($"/api/v1/party/parties/{party}/due-diligence")).ETag();

    private static List<string> Outstanding(JsonElement view) => [.. view.GetProperty("outstanding").EnumerateArray().Select(o => o.GetString()!)];

    private static async Task<DueDiligenceAnswer> Gate(DdWorld w, Guid party, string step, string domain)
    {
        await using var scope = w.Factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ExecutionScope>().InitialiseForService(w.Tenant, "test");
        return await scope.ServiceProvider.GetRequiredService<IDueDiligenceStatus>().ClearedFor(w.Tenant, party, step, domain, CancellationToken.None);
    }

    private Task<long> Running(DdWorld w, string process, Guid party) =>
        fixture.Database.ScalarAsOwner<long>(
            "SELECT count(*) FROM workflow.process_instance WHERE tenant_id = @t AND process_code = @c AND business_ref_id = @p AND ended_at IS NULL",
            ("t", w.Tenant), ("c", process), ("p", party));

    private Task<Guid> Waiting(DdWorld w, string businessRefType, Guid party) =>
        fixture.Database.ScalarAsOwner<Guid>(
            "SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @p AND status = 'REQUESTED'",
            ("t", w.Tenant), ("r", businessRefType), ("p", party));

    private Task<string?> ListVersion(Guid party) =>
        fixture.Database.ScalarAsOwner<string>("SELECT screened_list_version FROM party.due_diligence WHERE party_id = @p", ("p", party));

    private Task<string?> Held(Guid refund) =>
        fixture.Database.ScalarAsOwner<string>("SELECT held_reason FROM payment.payment WHERE idempotency_key = @k", ("k", $"REFUND:{refund:N}"));

    private static async Task AddIdentifier(DdWorld w, Guid party, string number, string docType = "NATIONAL_ID", DateOnly? expiryDate = null)
    {
        var etag = (await w.Clerk.GetAsync($"/api/v1/party/parties/{party}")).ETag();
        var added = await w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/identifiers", new { docType, country = "ZA", number, expiryDate }, ifMatch: etag);
        added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
    }

    private static async Task<Guid> Document(DdWorld w, Guid party)
    {
        var stored = await w.Clerk.Send(HttpMethod.Post, "/api/v1/documents/documents", new
        {
            categoryCode = "KYC", businessRefType = "PARTY", businessRefId = party, mimeType = "text/plain", contentBase64 = Convert.ToBase64String("evidence"u8.ToArray()),
        }, idempotent: true);
        stored.StatusCode.ShouldBe(HttpStatusCode.Created, await stored.Content.ReadAsStringAsync());
        return (await stored.Json()).GetProperty("id").GetGuid();
    }

    private static async Task Check(DdWorld w, Guid party, string checkType, Guid document)
    {
        var checkedNow = await w.Clerk.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/due-diligence/checks", new { checkType, documentId = document }, idempotent: true);
        checkedNow.StatusCode.ShouldBe(HttpStatusCode.OK, await checkedNow.Content.ReadAsStringAsync());
        await w.Factory.DrainOutbox();
    }

    private static async Task<Dictionary<string, List<string>>> Checks(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/tenancy/readiness");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Json()).GetProperty("steps").EnumerateArray().SelectMany(s => s.GetProperty("checks").EnumerateArray())
            .Where(c => c.GetProperty("code").GetString()!.StartsWith("DUE_DILIGENCE_", StringComparison.Ordinal))
            .ToDictionary(c => c.GetProperty("code").GetString()!, c => c.GetProperty("missing").EnumerateArray().Select(m => m.GetString()!).ToList());
    }
}
