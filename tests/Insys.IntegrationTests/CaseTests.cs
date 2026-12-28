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
using Insys.Workflow.Application;
using Insys.Workflow.Contracts;
using Insys.Workflow.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// Cases (docs/specs/addenda/cases.md §12): a complaint through acknowledgement, extension, rejection, internal review and
/// the ombud, with the complaints report; reportability (the 23:30 UTC timeline case is CaseTimelineBoundaryTests); portal raising and
/// scope for each audience (OQ-108); redress approved by another person (OQ-104); legal hold and retention (OQ-106).
/// </summary>
public sealed class CaseTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Cases = "/api/v1/workflow/cases";
    private const string Portal = "/api/v1/portal/cases";
    private static readonly DateOnly From = new(2026, 1, 1);
    private static readonly Guid T = DatabaseFixture.TenantA;

    private static readonly string[] Staff =
    [
        CasePermissions.Read, CasePermissions.Create, CasePermissions.Update, CasePermissions.Decide, CasePermissions.Redress, CasePermissions.ReportRead,
        WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove,
    ];

    private InsysApiFactory _factory = null!;
    private HttpClient _clerk = null!;
    private HttpClient _reviewer = null!;
    private Guid _clerkId;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        var db = fixture.Database;
        _clerkId = await db.UserWithPermissions(T, "case-clerk", Staff);
        await db.UserWithPermissions(T, "case-reviewer", Staff);
        await db.UserWithPermissions(T, "case-health", [.. Staff, Health.Contracts.HealthPermissions.ClaimRead]);
        _clerk = _factory.ClientFor(T, "case-clerk");
        _reviewer = _factory.ClientFor(T, "case-reviewer");
        await SeedConfiguration(db);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    internal static async Task SeedConfiguration(TestDatabase db)
    {
        await db.ExecuteAsOwner("""
            INSERT INTO workflow.cfg_workflow_definitions (tenant_id, code, version, effective_from, record_status, created_by, change_reason, process_code, states,
                                                           transitions, domain_validation)
            VALUES (@t, 'CASE_PROC', 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'test seed', 'CASE_PROC', ARRAY['HANDLE','DONE'],
                    '[{"from":"HANDLE","to":"DONE"}]', '')
            ON CONFLICT DO NOTHING
            """, ("t", T));
        await Reference(db, "workflow.ref_business_calendars", "CAL-ZA", ("calendar_code", "CAL-ZA"), ("working_days", new[] { "Mon", "Tue", "Wed", "Thu", "Fri" }),
            ("hours", "08:00-17:00"), ("holiday_calendar", ""), ("time_zone", "Africa/Johannesburg"));
        await Reference(db, "workflow.ref_ombud_schemes", "NFO", ("scheme_code", "NFO"), ("name", "National Financial Ombud Scheme"), ("contact", "info@nfosa.co.za"),
            ("referral_information", "Refer within six months of our final decision."), ("families", new[] { "COMPLAINT", "APPEAL" }));
        await Reference(db, "workflow.ref_case_categories", "RPT", ("category_code", "RPT"), ("family", "COMPLAINT"), ("ppr_category", "SERVICE"), ("name", "Report test"));
        await Type(db, "COMPLAINT_T", "COMPLAINT", ["POLICY", "CLAIM", "INVOICE"], ["CUSTOMER", "BROKER"], true, "REVIEW_T");
        await Type(db, "REVIEW_T", "APPEAL", ["POLICY", "CLAIM"], ["CUSTOMER"], false, null);
        await Type(db, "ENQUIRY_T", "ENQUIRY", ["POLICY", "PARTY"], ["CUSTOMER", "BROKER"], false, null);
        await Type(db, "DISPUTE_P", "DISPUTE", ["REMITTANCE"], ["PROVIDER"], false, null);
        await Type(db, "DISPUTE_C", "DISPUTE", ["CLAIM", "POLICY"], ["CUSTOMER"], false, null);
        await Timeline(db, "COMPLAINT_T", "ACKNOWLEDGE", "P2D", "BUSINESS", "CAL-ZA", false, null);
        await Timeline(db, "COMPLAINT_T", "RESOLVE", "P30D", "CALENDAR", null, true, "P10D");
        await Timeline(db, "COMPLAINT_T", "DECIDE_REPRESENTATIONS", "P45D", "CALENDAR", null, false, null);
        await Timeline(db, "REVIEW_T", "REVIEW", "P10D", "BUSINESS", "CAL-ZA", false, null);
        await Seed(db, "workflow.cfg_case_reportability", "COMPLAINT_T", ("case_type_code", "COMPLAINT_T"), ("query_window", "P5D"));
        var checker = await db.RoleWithPermissions(T);
        await db.AssignRole(T, await db.UserWithPermissions(T, "case-reviewer"), checker);
        await Seed(db, "workflow.cfg_delegation_and_approval_authority", "CASE_REDRESS-" + checker, ("role_code", checker), ("transaction_type", "CASE_REDRESS"),
            ("limit_value", 100_000m), ("delegation_allowed", false), ("currency", "ZAR"));
    }

    private static Task Type(TestDatabase db, string code, string family, string[] links, string[] audiences, bool requiresCategory, string? review) =>
        Seed(db, "workflow.cfg_case_types", code, ("case_type_code", code), ("family", family), ("process_code", "CASE_PROC"), ("default_queue_code", "CASES"),
            ("link_types", links), ("portal_audiences", audiences), ("requires_category", requiresCategory), ("review_case_type_code", (object?)review ?? DBNull.Value),
            ("appeal_route", "PPR_NFO"), ("ombud_scheme_codes", new[] { "NFO" }));

    private static Task Timeline(TestDatabase db, string type, string step, string duration, string basis, string? calendar, bool extensionAllowed, string? max) =>
        Seed(db, "workflow.cfg_case_timelines", $"{type}-{step}", ("case_type_code", type), ("step", step), ("duration", duration), ("basis", basis),
            ("calendar_code", (object?)calendar ?? DBNull.Value), ("extension_allowed", extensionAllowed), ("max_extension", (object?)max ?? DBNull.Value));

    private static Task Seed(TestDatabase db, string table, string code, params (string Column, object Value)[] fields) =>
        db.SeedStatic(T, table, "EFFECTIVE", code, From, fields);

    private static Task Reference(TestDatabase db, string table, string code, params (string Column, object Value)[] fields) =>
        db.SeedStatic(T, table, "ACTIVE", code, From, fields);

    /// <summary>The ETag a change returns takes the next change (a case's version, returned as a number).</summary>
    [Fact]
    public async Task ACaseChangesReturnedETag_TakesTheNextChange_AndTheOneBeforeItIsRefused()
    {
        var id = await OpenComplaint();
        var before = (await _clerk.GetAsync($"{Cases}/{id}")).ETag();
        await (await _clerk.Send(HttpMethod.Post, $"{Cases}/{id}/acknowledge", new { }, ifMatch: before))
            .ShouldChain(before, etag => _clerk.Send(HttpMethod.Post, $"{Cases}/{id}/start", new { }, ifMatch: etag));
    }

    [Fact]
    public async Task AComplaint_IsAcknowledgedExtendedRejectedReviewedByAnotherPerson_AndGoesToTheOmbud_Cases12()
    {
        var policy = Guid.CreateVersion7();
        var opened = await Open(_clerk, new
        {
            caseTypeCode = "COMPLAINT_T", receivedChannel = "PHONE", complainantPartyId = Guid.CreateVersion7(), categoryCode = "RPT", summary = "My claim was ignored",
            links = new[] { new { linkType = "POLICY", recordId = policy, reference = "GP-1" } },
        });
        var id = opened.GetProperty("id").GetGuid();
        opened.GetProperty("caseNumber").GetString()!.ShouldMatch(@"^CASE-\d{6}$");
        opened.GetProperty("status").GetString().ShouldBe("Received");
        opened.GetProperty("expectedBy").ValueKind.ShouldBe(JsonValueKind.String, "the ACKNOWLEDGE timeline gives the expected date");
        opened.GetProperty("processInstanceId").ValueKind.ShouldBe(JsonValueKind.String, "the case type's process runs the case");
        var received = opened.GetProperty("receivedAt").GetDateTimeOffset();
        (await fixture.Database.ScalarAsOwner<string>("SELECT t.queue_code FROM workflow.task t JOIN workflow.service_case c ON c.process_instance_id = t.process_instance_id WHERE c.id = @id",
            ("id", id))).ShouldBe("CASES");

        (await Act(_clerk, id, "acknowledge")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var acknowledged = await Get(_clerk, id);
        acknowledged.GetProperty("expectedBy").GetDateTimeOffset().ShouldBe(received.AddDays(30), "RESOLVE: 30 calendar days from receipt");

        (await Act(_clerk, id, "extend", new { extendBy = "P5D", reason = "Awaiting the assessor's report" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await (await Act(_clerk, id, "extend", new { extendBy = "P6D", reason = "Again" })).Code()).ShouldBe("CASE_TIMELINE_NOT_EXTENDABLE", "at most P10D in all");
        (await Get(_clerk, id)).GetProperty("expectedBy").GetDateTimeOffset().ShouldBe(received.AddDays(35));

        (await (await Act(_clerk, id, "decide", new { outcome = "REJECTED" })).Code()).ShouldBe("CASE_REASONS_REQUIRED");
        (await Act(_clerk, id, "decide", new { outcome = "REJECTED", reasons = "The loss is excluded under clause 4." })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The internal review (PPR 18.6): an appeal of the decision, decided by someone other than who decided the complaint.
        var appeal = await Open(_clerk, new { caseTypeCode = "REVIEW_T", receivedChannel = "LETTER", complainantPartyId = Guid.CreateVersion7(), summary = "Review please", parentCaseId = id });
        var appealId = appeal.GetProperty("id").GetGuid();
        (await Act(_clerk, appealId, "acknowledge")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var same = await Act(_clerk, appealId, "decide", new { outcome = "UPHELD" });
        same.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await same.Code()).ShouldBe("CASE_DECIDER_SAME_PERSON");
        await fixture.Database.UserWithFunctions(T, "case-no-appeal", "SERVICE_COMPLAINTS", "CASE_DECIDE");
        var notGranted = await Act(_factory.ClientFor(T, "case-no-appeal"), appealId, "decide", new { outcome = "REJECTED", reasons = "No" });
        notGranted.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await notGranted.Code()).ShouldBe("FUNCTION_NOT_GRANTED");
        (await Act(_reviewer, appealId, "decide", new { outcome = "REJECTED", reasons = "The decision stands." })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The ombud: the case stays open for the outcome.
        (await (await Act(_clerk, id, "ombud-referral", new { schemeCode = "OTHER" })).Code()).ShouldBe("VALIDATION_FAILED");
        (await Act(_clerk, id, "ombud-referral", new { schemeCode = "NFO", ombudReference = "NFO/2026/1" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Act(_clerk, id, "close")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Act(_clerk, id, "ombud-outcome", new { outcome = "DISMISSED" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Act(_clerk, id, "close")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var closed = await Get(_clerk, id);
        closed.GetProperty("status").GetString().ShouldBe("Closed");
        closed.GetProperty("reportable").GetBoolean().ShouldBeTrue("a rejected complaint is reportable (§6.2)");
        closed.GetProperty("retainUntil").GetString().ShouldBe(TestClock.Today.AddYears(5).ToString("yyyy-MM-dd"), "5 years when no retention is in force (OQ-106)");
        closed.GetProperty("history").EnumerateArray().Select(h => h.GetProperty("eventType").GetString()).ShouldBe(
            ["RECEIVED", "LINKED", "ACKNOWLEDGED", "EXTENDED", "DECIDED", "REFERRED_TO_OMBUD", "OMBUD_OUTCOME", "CLOSED"]);
        var message = await Act(_clerk, id, "messages", new { body = "Anything else?" });
        (await message.Code()).ShouldBe("CASE_CLOSED");

        await _factory.DrainOutbox();
        foreach (var type in new[] { "workflow.CaseOpened", "workflow.CaseAcknowledged", "workflow.CaseUpdated", "workflow.CaseDecided", "workflow.CaseReferredToOmbud", "workflow.CaseClosed" })
        {
            (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.outbox_event WHERE aggregate_id = @id AND event_type = @type", ("id", id), ("type", type)))
                .ShouldBeGreaterThanOrEqualTo(1, type);
        }

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.outbox_event WHERE aggregate_id = @id AND payload::text LIKE '%ignored%'", ("id", id)))
            .ShouldBe(0, "events carry identifiers, never the complaint's text (INT-007)");

        // The 18.8.3 report and the dashboard.
        var report = await (await _clerk.GetAsync($"{Cases}/complaints-report?from={TestClock.Today.AddDays(-1):yyyy-MM-dd}&to={TestClock.Today.AddDays(1):yyyy-MM-dd}")).Json();
        var category = report.GetProperty("categories").EnumerateArray().Single(c => c.GetProperty("categoryCode").GetString() == "RPT");
        category.GetProperty("pprCategory").GetString().ShouldBe("SERVICE");
        category.GetProperty("received").GetInt64().ShouldBe(1);
        category.GetProperty("rejected").GetInt64().ShouldBe(1);
        category.GetProperty("referredToOmbud").GetInt64().ShouldBe(1);
        category.GetProperty("rejectionReasons").EnumerateArray().Single().GetString().ShouldBe("The loss is excluded under clause 4.");
        category.GetProperty("ombudOutcomes").EnumerateArray().Single().GetProperty("key").GetString().ShouldBe("DISMISSED");
        category.GetProperty("reportable").GetInt64().ShouldBe(1);
        var figures = (await (await _clerk.GetAsync($"{Cases}/summary")).Json()).GetProperty("figures").EnumerateArray()
            .ToDictionary(f => f.GetProperty("code").GetString()!, f => f);
        figures.Keys.ShouldBe(CaseFigures.All, ignoreOrder: true);
        figures[CaseFigures.ComplaintsRejected].GetProperty("count").GetInt64().ShouldBeGreaterThanOrEqualTo(1);
        figures[CaseFigures.ComplaintsReferredToOmbud].GetProperty("count").GetInt64().ShouldBeGreaterThanOrEqualTo(1);
        figures[CaseFigures.ComplaintsReceived].GetProperty("count").GetInt64().ShouldBeGreaterThanOrEqualTo(1);

        // Lists: by linked record, by status.
        var byLink = await (await _clerk.GetAsync($"{Cases}?linkType=POLICY&linkId={policy}")).Json();
        byLink.GetProperty("items").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ShouldBe([id]);
        var byStatus = await (await _clerk.GetAsync($"{Cases}?status=CLOSED&family=COMPLAINT")).Json();
        byStatus.GetProperty("items").EnumerateArray().ShouldContain(c => c.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task AComplaintUpheldWithinTheQueryWindow_IsNotReportable_AndOneUpheldAfterItIs_PPR18_1()
    {
        var inside = await OpenComplaint();
        var outside = await OpenComplaint();
        await fixture.Database.ExecuteAsOwner("UPDATE workflow.service_case SET received_at = now() - interval '20 days' WHERE id = @id", ("id", outside));
        var atReceipt = await Open(_clerk, new
        {
            caseTypeCode = "COMPLAINT_T", receivedChannel = "WALK_IN", complainantName = "A walk-in", complainantContact = "082 000 0000", categoryCode = "SERVICE",
            summary = "Fixed at the counter", upheldAtReceipt = true,
        });

        foreach (var id in new[] { inside, outside, atReceipt.GetProperty("id").GetGuid() })
        {
            (await Act(_clerk, id, "acknowledge")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await Act(_clerk, id, "decide", new { outcome = "UPHELD" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await Act(_clerk, id, "close")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await Get(_clerk, inside)).GetProperty("reportable").GetBoolean().ShouldBeFalse("upheld within the 5 business day query window");
        (await Get(_clerk, outside)).GetProperty("reportable").GetBoolean().ShouldBeTrue("upheld after the query window");
        (await Get(_clerk, atReceipt.GetProperty("id").GetGuid())).GetProperty("reportable").GetBoolean().ShouldBeFalse("upheld at receipt");
    }

    [Fact]
    public async Task APortalMember_RaisesAndSeesOnlyTheirOwnCases_AndAppealsADecision_Cases5()
    {
        await PortalChannels();
        var party = Guid.CreateVersion7();
        await PortalUser("member-1", "PARTY", party, null, null);
        await PortalUser("member-2", "PARTY", Guid.CreateVersion7(), null, null);
        var member = _factory.ClientFor(T, "member-1", "member-portal");
        var other = _factory.ClientFor(T, "member-2", "member-portal");

        var refused = await member.Send(HttpMethod.Post, Portal, new
        {
            caseTypeCode = "COMPLAINT_T", categoryCode = "SERVICE", summary = "Not my policy",
            links = new[] { new { linkType = "POLICY", recordId = Guid.CreateVersion7(), reference = "GP-X" } },
        }, idempotent: true);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await refused.Code()).ShouldBe("OUT_OF_SCOPE");
        (await (await member.Send(HttpMethod.Post, Portal, new { caseTypeCode = "DISPUTE_P", summary = "A provider type" }, idempotent: true)).Code())
            .ShouldBe("CASE_TYPE_NOT_IN_FORCE");

        // BR-099: the form offers what this portal may raise, not a provider's type.
        var options = await (await member.GetAsync($"{Portal}/options")).Json();
        options.GetProperty("types").EnumerateArray().Select(t => t.GetProperty("code").GetString()).ShouldContain("COMPLAINT_T");
        options.GetProperty("types").EnumerateArray().Select(t => t.GetProperty("code").GetString()).ShouldNotContain("DISPUTE_P");
        options.GetProperty("categories").EnumerateArray().Select(c => c.GetProperty("code").GetString()).ShouldContain("SERVICE");
        var raised = await member.Send(HttpMethod.Post, Portal, new { caseTypeCode = "COMPLAINT_T", categoryCode = "SERVICE", summary = "Slow service" }, idempotent: true);
        raised.StatusCode.ShouldBe(HttpStatusCode.Created, await raised.Content.ReadAsStringAsync());
        var id = (await raised.Json()).GetProperty("id").GetGuid();
        (await member.Send(HttpMethod.Post, $"{Portal}/{id}/messages", new { body = "Any news?" }, idempotent: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await (await member.GetAsync(Portal)).Json()).GetProperty("items").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ShouldBe([id]);
        (await (await other.GetAsync(Portal)).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await other.GetAsync($"{Portal}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await other.Send(HttpMethod.Post, $"{Portal}/{id}/messages", new { body = "Hi" }, idempotent: true)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var staffView = await Get(_clerk, id);
        (staffView.GetProperty("raisedByAudience").GetString(), staffView.GetProperty("complainantPartyId").GetGuid(), staffView.GetProperty("receivedChannel").GetString())
            .ShouldBe(("CUSTOMER", party, "PORTAL"));
        (await Act(_clerk, id, "acknowledge")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // BR-137: a case waiting for the member's answer needs their attention, and not another member's; staff have none.
        (await Act(_clerk, id, "start")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Attention(member)).Single().GetProperty("items").GetArrayLength().ShouldBe(0, "a case in progress waits for the firm");
        (await Act(_clerk, id, "await-complainant")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var awaiting = (await Attention(member)).Single();
        (awaiting.GetProperty("kind").GetString(), awaiting.GetProperty("functionCode").GetString(), awaiting.GetProperty("more").GetBoolean())
            .ShouldBe(("CASE_AWAITING_YOU", "CUSTOMER_PORTAL_CASES", false));
        var item = awaiting.GetProperty("items").EnumerateArray().Single();
        (item.GetProperty("id").GetGuid(), item.GetProperty("reference").GetString(), item.GetProperty("date").ValueKind)
            .ShouldBe((id, staffView.GetProperty("caseNumber").GetString(), JsonValueKind.Null));
        (await Attention(other)).Single().GetProperty("items").GetArrayLength().ShouldBe(0);
        (await Attention(_clerk)).ShouldBeEmpty();
        (await Act(_clerk, id, "resume")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Attention(member)).Single().GetProperty("items").GetArrayLength().ShouldBe(0);
        (await Act(_clerk, id, "decide", new { outcome = "REJECTED", reasons = "Within our service standards." })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var view = await (await member.GetAsync($"{Portal}/{id}")).Json();
        view.GetProperty("decisionReasons").GetString().ShouldBe("Within our service standards.");
        view.GetProperty("reviewOptions").GetString()!.ShouldContain("REVIEW_T");
        view.GetProperty("ombudDetails").GetString()!.ShouldContain("National Financial Ombud Scheme");
        view.GetProperty("messages").EnumerateArray().Single().GetProperty("direction").GetString().ShouldBe("IN");
        view.TryGetProperty("processInstanceId", out _).ShouldBeFalse("portal views leave out internal fields");

        var appealed = await member.Send(HttpMethod.Post, $"{Portal}/{id}/appeal", new { summary = "Please review" }, idempotent: true);
        appealed.StatusCode.ShouldBe(HttpStatusCode.Created, await appealed.Content.ReadAsStringAsync());
        var appeal = await appealed.Json();
        (appeal.GetProperty("family").GetString(), appeal.GetProperty("parentCaseId").GetGuid()).ShouldBe(("APPEAL", id));
    }

    /// <summary>
    /// BR-101: a member disputes their own claim in the portal. A case may name a claim exactly when the member's portal
    /// read of that claim shows it: their own General claim links; another member's claim, or one that does not exist,
    /// is 404, as the portal claim read answers.
    /// </summary>
    [Fact]
    public async Task APortalMember_LinksTheirOwnClaimToACase_AndAnotherMembersClaimIsNotFound_BR101()
    {
        await PortalChannels();
        var (mine, theirs) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var myClaim = await MemberGeneralClaim(mine);
        var theirClaim = await MemberGeneralClaim(theirs);
        await PortalUser("member-br101", "PARTY", mine, null, null);
        await fixture.Database.UserWithPermissions(T, "member-br101", General.Contracts.GeneralPermissions.ClaimRead);
        var member = _factory.ClientFor(T, "member-br101", "member-portal");

        // Their own claim reads in the portal, so the case may name it.
        var claimRead = await member.GetAsync($"/api/v1/portal/general/claims/{myClaim}");
        claimRead.StatusCode.ShouldBe(HttpStatusCode.OK, await claimRead.Content.ReadAsStringAsync());
        var raised = await member.Send(HttpMethod.Post, Portal, new
        {
            caseTypeCode = "COMPLAINT_T", categoryCode = "SERVICE", summary = "My claim was declined",
            links = new[] { new { linkType = "CLAIM", recordId = myClaim, reference = "GC-MINE" } },
        }, idempotent: true);
        raised.StatusCode.ShouldBe(HttpStatusCode.Created, await raised.Content.ReadAsStringAsync());
        var id = (await raised.Json()).GetProperty("id").GetGuid();
        (await member.GetAsync($"{Portal}/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Get(_clerk, id)).GetProperty("links").EnumerateArray().Single().GetProperty("recordId").GetGuid().ShouldBe(myClaim);

        // Another member's claim, as its portal read: 404, and no case is raised.
        (await member.GetAsync($"/api/v1/portal/general/claims/{theirClaim}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreach (var claim in new[] { theirClaim, Guid.CreateVersion7() })
        {
            var refused = await member.Send(HttpMethod.Post, Portal, new
            {
                caseTypeCode = "COMPLAINT_T", categoryCode = "SERVICE", summary = "Not my claim",
                links = new[] { new { linkType = "CLAIM", recordId = claim, reference = "GC-X" } },
            }, idempotent: true);
            refused.StatusCode.ShouldBe(HttpStatusCode.NotFound, await refused.Content.ReadAsStringAsync());
        }

        (await (await member.GetAsync(Portal)).Json()).GetProperty("items").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ShouldBe([id]);
    }

    private async Task<Guid> MemberGeneralClaim(Guid policyholder)
    {
        var (policy, claim) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO general.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, product_code, product_version,
                                        rating_version, policyholder_party_id, status, period_start, period_end, currency, annual_premium, billing_account_ref,
                                        cover_starts_on)
            VALUES (@t, @p, 1, now(), 'seed', now(), 'seed', @pn, 'MOTOR', 1, 1, @holder, 'IN_FORCE', current_date - 10, current_date + 355, 'ZAR', 1200,
                    gen_random_uuid(), 'ISSUE');
            INSERT INTO general.claim (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, policy_id, loss_date, notified_at,
                                       cause_code, peril_code, status, coverage_code, decision_code, decision_rationale)
            VALUES (@t, @c, 1, now(), 'seed', now(), 'seed', @cn, @p, current_date, now(), 'COLLISION', 'ACC', 'DECLINED', 'OWN_DAMAGE', 'EXCLUDED', 'Excluded peril');
            """, ("t", T), ("p", policy), ("c", claim), ("holder", policyholder), ("pn", "GP-" + policy.ToString("N")[..12]),
            ("cn", "GC-" + claim.ToString("N")[..20]));
        return claim;
    }

    [Fact]
    public async Task ABroker_SeesTheCasesItRaised_AndACaseOnItsPolicyOnlyOnceShared_OQ108()
    {
        await PortalChannels();
        var policy = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO general.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, product_code, product_version,
                                        rating_version, policyholder_party_id, status, period_start, period_end, currency, annual_premium, billing_account_ref,
                                        cover_starts_on, intermediary_code)
            VALUES (@t, @p, 1, now(), 'seed', now(), 'seed', @n, 'MOTOR', 1, 1, gen_random_uuid(), 'IN_FORCE', current_date - 10, current_date + 355, 'ZAR', 1200,
                    gen_random_uuid(), 'ISSUE', 'BRK-CASE-A')
            """, ("t", T), ("p", policy), ("n", "GP-" + policy.ToString("N")[..12]));
        await PortalUser("broker-case-a", "INTERMEDIARY", null, "BRK-CASE-A", null);
        await PortalUser("broker-case-b", "INTERMEDIARY", null, "BRK-CASE-B", null);
        var brokerA = _factory.ClientFor(T, "broker-case-a", "broker-portal", multiFactor: true);
        var brokerB = _factory.ClientFor(T, "broker-case-b", "broker-portal", multiFactor: true);

        var raised = await brokerA.Send(HttpMethod.Post, Portal, new { caseTypeCode = "ENQUIRY_T", summary = "Commission query" }, idempotent: true);
        raised.StatusCode.ShouldBe(HttpStatusCode.Created, await raised.Content.ReadAsStringAsync());
        var own = (await raised.Json()).GetProperty("id").GetGuid();
        var client = Guid.CreateVersion7();
        var forClient = await brokerA.Send(HttpMethod.Post, Portal, new
        {
            caseTypeCode = "COMPLAINT_T", categoryCode = "SERVICE", summary = "For my client", onBehalfOfPartyId = client,
            links = new[] { new { linkType = "POLICY", recordId = policy, reference = "GP-1" } },
        }, idempotent: true);
        forClient.StatusCode.ShouldBe(HttpStatusCode.Created, await forClient.Content.ReadAsStringAsync());
        (await brokerB.Send(HttpMethod.Post, Portal, new
        {
            caseTypeCode = "COMPLAINT_T", categoryCode = "SERVICE", summary = "Not mine", onBehalfOfPartyId = client,
            links = new[] { new { linkType = "POLICY", recordId = policy, reference = "GP-1" } },
        }, idempotent: true)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // A case staff opened on the broker's policy: not seen until shared.
        var staffCase = (await Open(_clerk, new
        {
            caseTypeCode = "COMPLAINT_T", receivedChannel = "PHONE", complainantPartyId = Guid.CreateVersion7(), categoryCode = "SERVICE", summary = "Policyholder called",
            links = new[] { new { linkType = "POLICY", recordId = policy, reference = "GP-1" } },
        })).GetProperty("id").GetGuid();
        (await brokerA.GetAsync($"{Portal}/{staffCase}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Act(_clerk, staffCase, "share-with-broker")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await brokerA.GetAsync($"{Portal}/{staffCase}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await brokerB.GetAsync($"{Portal}/{staffCase}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var seen = (await (await brokerA.GetAsync(Portal)).Json()).GetProperty("items").EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ToList();
        seen.ShouldContain(own);
        seen.ShouldContain(staffCase);
        (await (await brokerB.GetAsync(Portal)).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task AProvider_SeesOnlyItsOwnDisputes_AndStaffReadThemOnlyWithHealthClaimRead_Cases9()
    {
        await PortalChannels();
        await PortalUser("provider-case-1", "PROVIDER", null, null, "PR-CASE-1");
        await PortalUser("provider-case-2", "PROVIDER", null, null, "PR-CASE-2");
        var provider = _factory.ClientFor(T, "provider-case-1", "provider-portal", multiFactor: true);
        var other = _factory.ClientFor(T, "provider-case-2", "provider-portal", multiFactor: true);

        (await (await provider.Send(HttpMethod.Post, Portal, new { caseTypeCode = "ENQUIRY_T", summary = "Not for providers" }, idempotent: true)).Code())
            .ShouldBe("CASE_TYPE_NOT_IN_FORCE");
        var raised = await provider.Send(HttpMethod.Post, Portal, new { caseTypeCode = "DISPUTE_P", summary = "Short payment on claim 123" }, idempotent: true);
        raised.StatusCode.ShouldBe(HttpStatusCode.Created, await raised.Content.ReadAsStringAsync());
        var id = (await raised.Json()).GetProperty("id").GetGuid();

        (await provider.GetAsync($"{Portal}/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await other.GetAsync($"{Portal}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _clerk.GetAsync($"{Cases}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "a Health case needs medical_claim.read");
        (await (await _clerk.GetAsync($"{Cases}?type=DISPUTE_P")).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
        var health = _factory.ClientFor(T, "case-health");
        (await health.GetAsync($"{Cases}/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Get(health, id)).GetProperty("raisedByProviderId").GetString().ShouldBe("PR-CASE-1");
    }

    [Fact]
    public async Task Redress_IsApprovedByAnotherPerson_ThenPaid_AndARejectedOneIsRejected_OQ104()
    {
        var id = await OpenComplaint();
        var payee = Guid.CreateVersion7();
        var recorded = await _clerk.Send(HttpMethod.Post, $"{Cases}/{id}/redress", new { redressType = "COMPENSATION", amount = 750.50m, currency = "ZAR", payeePartyId = payee },
            idempotent: true);
        recorded.StatusCode.ShouldBe(HttpStatusCode.Created, await recorded.Content.ReadAsStringAsync());
        var requested = await recorded.Json();
        var redress = requested.GetProperty("id").GetGuid();
        requested.GetProperty("status").GetString().ShouldBe("Requested");
        await _factory.DrainOutbox();

        var approval = await Approval(redress);
        var byMaker = await Decide(_clerk, approval, "approve");
        (await byMaker.Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await Decide(_reviewer, approval, "approve")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();

        var approved = await (await _clerk.GetAsync($"{Cases}/{id}/redress/{redress}")).Json();
        approved.GetProperty("status").GetString().ShouldBe("Approved");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.outbox_event WHERE event_type = 'workflow.CaseRedressApproved' AND aggregate_id = @r",
            ("r", redress))).ShouldBe(1);

        var payment = Guid.CreateVersion7();
        var paid = new Payments.Contracts.PaymentSucceeded(payment, "PAY-1", CaseApprovals.RedressPaymentPurpose, 750.50m, "ZAR", TestClock.Today,
            CaseApprovals.RedressBusinessRefType, redress);
        await _factory.Services.GetRequiredService<IEventBus>().Deliver(new EventEnvelope(Guid.CreateVersion7(), T, "payment.PaymentSucceeded", 1, DateTimeOffset.UtcNow,
            "Payment", payment, Guid.CreateVersion7(), null, JsonSerializer.SerializeToElement(paid, JsonSerializerOptions.Web)), CancellationToken.None);
        var settled = await (await _clerk.GetAsync($"{Cases}/{id}/redress/{redress}")).Json();
        (settled.GetProperty("status").GetString(), settled.GetProperty("paymentId").GetGuid()).ShouldBe(("Paid", payment));

        var second = await (await _clerk.Send(HttpMethod.Post, $"{Cases}/{id}/redress", new { redressType = "GOODWILL", amount = 100m, currency = "ZAR", payeePartyId = payee },
            idempotent: true)).Json();
        await _factory.DrainOutbox();
        var secondApproval = await Approval(second.GetProperty("id").GetGuid());
        (await _reviewer.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{secondApproval}/reject", new { reason = "Not warranted" }, ifMatch: "\"1\""))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        var rejected = await (await _clerk.GetAsync($"{Cases}/{id}/redress/{second.GetProperty("id").GetGuid()}")).Json();
        rejected.GetProperty("status").GetString().ShouldBe("Rejected");
        rejected.GetProperty("latestRejection").GetProperty("reason").GetString().ShouldBe("Not warranted");

        var figures = (await (await _clerk.GetAsync($"{Cases}/summary")).Json()).GetProperty("figures").EnumerateArray()
            .Single(f => f.GetProperty("code").GetString() == CaseFigures.RedressPaid);
        figures.GetProperty("amounts").EnumerateArray().Single(a => a.GetProperty("currency").GetString() == "ZAR").GetProperty("amount").GetDecimal()
            .ShouldBeGreaterThanOrEqualTo(750.50m);
    }

    /// <summary>
    /// The case's own single-person hold is retired (V0068, Ade 28 October 2026). A case still held by it becomes a record
    /// hold on the case, placed by whoever placed it, so it stays past its retention until a second person releases it; the
    /// case reads as held, its flag is cleared, and the two operations are gone.
    /// </summary>
    [Fact]
    public async Task ACasesOwnHold_BecomesARecordHold_AndTheCaseStaysHeld_V0068()
    {
        var held = await ClosedComplaint();
        var disposed = await ClosedComplaint();
        var placer = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            UPDATE workflow.service_case SET legal_hold = true WHERE id = @c;
            INSERT INTO workflow.case_event (tenant_id, id, case_id, event_type, occurred_at, actor, detail)
            VALUES (@t, gen_random_uuid(), @c, 'LEGAL_HOLD_PLACED', TIMESTAMPTZ '2026-10-01 09:00:00+00', @p, 'Litigation');
            UPDATE workflow.service_case SET retain_until = current_date - 30 WHERE id = ANY(@ids);
            """, ("t", T), ("c", held), ("p", placer.ToString()), ("ids", new[] { held, disposed }));

        // The migration's statements, as they run on a database with such a case.
        var migration = await File.ReadAllTextAsync(Path.Combine(RepositoryPaths.Root, "db", "migrations", "V0068__case_holds_become_record_holds.sql"));
        await fixture.Database.ExecuteAsOwner(migration);

        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT scope_type || ' ' || reason_code || ' ' || placed_by || ' ' || to_char(placed_at AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI')
            FROM document.record_hold WHERE scope_id = @c AND released_at IS NULL
            """, ("c", held))).ShouldBe($"CASE CASE_HOLD {placer} 2026-10-01 09:00");
        (await fixture.Database.ScalarAsOwner<bool>("SELECT legal_hold FROM workflow.service_case WHERE id = @c", ("c", held))).ShouldBeFalse();
        (await (await _clerk.GetAsync($"{Cases}/{held}")).Json()).GetProperty("legalHold").GetBoolean().ShouldBeTrue("a record hold keeps it");

        await _factory.Services.GetRequiredService<CaseTimelineJobs>().RunForTenant(T, CancellationToken.None);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.service_case WHERE id = @id", ("id", held))).ShouldBe(1, "still held");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.service_case WHERE id = @id", ("id", disposed))).ShouldBe(0);

        (await Act(_clerk, held, "legal-hold", new { reason = "Litigation" })).StatusCode.ShouldBe(HttpStatusCode.NotFound, "the case's own hold is retired");
        (await Act(_clerk, held, "legal-hold/release", new { reason = "Settled" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>A legal hold on the case itself (D-34, document.record_hold) keeps it past its retention too, until the hold is released.</summary>
    /// <summary>
    /// BR-100 (OQ-196, Ade 20 November 2026): each case screen has its own reads, under its own function alone. A role holding only SERVICE_DISPUTES reads
    /// disputes and nothing else; one holding only CLAIM_DISPUTES reads only disputes that link a claim; neither reads the complaints screen's list.
    /// </summary>
    [Fact]
    public async Task EachCaseScreen_ReadsOnlyItsOwnCases_UnderItsOwnFunction_AndIsRefusedTheOthers_BR100()
    {
        var db = fixture.Database;
        var enquiry = (await Open(_clerk, new { caseTypeCode = "ENQUIRY_T", receivedChannel = "PHONE", complainantPartyId = Guid.CreateVersion7(), summary = "Q" }))
            .GetProperty("id").GetGuid();
        var complaint = await OpenComplaint();
        // A General claim: under OQ-196 (B) a claim whose line isn't known is Health's, and isn't a claim dispute.
        var generalClaim = await MemberGeneralClaim(Guid.CreateVersion7());
        var claimDispute = (await Open(_clerk, new
        {
            caseTypeCode = "DISPUTE_C", receivedChannel = "PHONE", complainantPartyId = Guid.CreateVersion7(), summary = "D",
            links = new[] { new { linkType = "CLAIM", recordId = generalClaim, reference = "GC-BR100" } },
        })).GetProperty("id").GetGuid();
        var policyDispute = (await Open(_clerk, new
        {
            caseTypeCode = "DISPUTE_C", receivedChannel = "PHONE", complainantPartyId = Guid.CreateVersion7(), summary = "D",
            links = new[] { new { linkType = "POLICY", recordId = Guid.CreateVersion7(), reference = "GP-BR100" } },
        })).GetProperty("id").GetGuid();

        string[] screens = ["enquiries", "disputes", "appeals", "claim-disputes", "claim-appeals", "health-claim-appeals", "provider-disputes"];
        await db.UserWithFunctions(T, "br100-disputes", "SERVICE_DISPUTES");
        await db.UserWithFunctions(T, "br100-claim-disputes", "CLAIM_DISPUTES");
        await db.UserWithFunctions(T, "br100-enquiries", "SERVICE_ENQUIRIES");
        var disputes = _factory.ClientFor(T, "br100-disputes");
        var claimDisputes = _factory.ClientFor(T, "br100-claim-disputes");
        var enquiries = _factory.ClientFor(T, "br100-enquiries");

        async Task<List<(Guid Id, string Family)>> List(HttpClient client, string screen)
        {
            var response = await client.GetAsync($"{Cases}/{screen}?limit=200");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Json()).GetProperty("items").EnumerateArray()
                .Select(i => (i.GetProperty("id").GetGuid(), i.GetProperty("family").GetString()!)).ToList();
        }

        // SERVICE_DISPUTES: every dispute, only disputes; the case itself through its own read; the complaints screen's reads and the other screens refused.
        var seen = await List(disputes, "disputes");
        seen.Select(c => c.Id).ShouldContain(claimDispute);
        seen.Select(c => c.Id).ShouldContain(policyDispute);
        seen.ShouldAllBe(c => c.Family == "DISPUTE");
        (await disputes.GetAsync($"{Cases}/disputes/{policyDispute}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await disputes.GetAsync($"{Cases}/disputes/{enquiry}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "an enquiry isn't a dispute");
        (await disputes.GetAsync(Cases)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, "the complaints screen's list needs SERVICE_COMPLAINTS");
        (await disputes.GetAsync($"{Cases}/{policyDispute}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        foreach (var other in screens.Where(s => s != "disputes"))
        {
            (await disputes.GetAsync($"{Cases}/{other}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden, other);
        }

        // CLAIM_DISPUTES: only disputes that link a claim.
        var claims = await List(claimDisputes, "claim-disputes");
        claims.Select(c => c.Id).ShouldContain(claimDispute);
        claims.Select(c => c.Id).ShouldNotContain(policyDispute);
        (await claimDisputes.GetAsync($"{Cases}/claim-disputes/{claimDispute}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await claimDisputes.GetAsync($"{Cases}/claim-disputes/{policyDispute}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "it links no claim");
        (await claimDisputes.GetAsync($"{Cases}/disputes")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // SERVICE_ENQUIRIES: only enquiries; not the complaint.
        var asked = await List(enquiries, "enquiries");
        asked.Select(c => c.Id).ShouldContain(enquiry);
        asked.Select(c => c.Id).ShouldNotContain(complaint);
        asked.ShouldAllBe(c => c.Family == "ENQUIRY");
        (await enquiries.GetAsync($"{Cases}/enquiries/{complaint}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// cases.md §9 (OQ-196, option B, Ade 20 November 2026): a Health claim appeal that links only its medical claim is Health's, as the claim's line,
    /// recorded on the link from Health's public query, says. It is readable only by those who may read Health claims (medical_claim.read), and it is
    /// under HEALTH_CLAIM_APPEALS, not CLAIM_APPEALS.
    /// </summary>
    [Fact]
    public async Task AHealthClaimAppeal_LinkingOnlyItsClaim_IsHiddenWithoutMedicalClaimRead_Cases9()
    {
        var db = fixture.Database;
        var claim = await MemberHealthClaim();
        var appeal = await ClaimAppeal(claim, "HC-OQ196");
        (await ClaimLine(appeal)).ShouldBe("HEALTH", "the line is recorded as the link is added");

        // Without medical_claim.read: not found, and left out of every list.
        (await _clerk.GetAsync($"{Cases}/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "a Health claim appeal needs medical_claim.read");
        (await ListIds(_clerk, $"{Cases}?family=APPEAL")).ShouldNotContain(appeal);
        await db.UserWithFunctions(T, "oq196-claim-appeals", "CLAIM_APPEALS");
        var claimAppeals = _factory.ClientFor(T, "oq196-claim-appeals");
        (await ListIds(claimAppeals, $"{Cases}/claim-appeals")).ShouldNotContain(appeal);
        (await claimAppeals.GetAsync($"{Cases}/claim-appeals/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // With it: read, and under HEALTH_CLAIM_APPEALS, not CLAIM_APPEALS.
        (await _factory.ClientFor(T, "case-health").GetAsync($"{Cases}/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var healthAppeals = await HealthScreenUser("oq196-health-appeals", "HEALTH_CLAIM_APPEALS");
        (await ListIds(healthAppeals, $"{Cases}/health-claim-appeals")).ShouldContain(appeal);
        (await healthAppeals.GetAsync($"{Cases}/health-claim-appeals/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var both = await HealthScreenUser("oq196-both-appeals", "CLAIM_APPEALS");
        (await ListIds(both, $"{Cases}/claim-appeals")).ShouldNotContain(appeal, "a Health claim is not a General or Life one");
        (await both.GetAsync($"{Cases}/claim-appeals/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// OQ-196 (Ade, 21 November 2026), cases.md §9: staff without medical_claim.read who open a Health claim appeal can't read it, so opening answers
    /// 201 with the case's receipt (CaseOpenedReceipt): exactly its id, caseNumber and status, and readable false, with no ETag. The case still is 404 to
    /// them, and Location names it.
    /// </summary>
    [Fact]
    public async Task OpeningACaseTheCallerCannotRead_Answers201WithOnlyItsReceipt_AndNoETag_OQ196()
    {
        var claim = await MemberHealthClaim();
        var opened = await _clerk.SendAsync(OpenRequest(await HealthClaimAppealBody(claim, "HC-OQ196-RECEIPT"), Guid.NewGuid().ToString()));
        var text = await opened.Content.ReadAsStringAsync();
        opened.StatusCode.ShouldBe(HttpStatusCode.Created, text);
        var receipt = await opened.Json();
        receipt.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToList()
            .ShouldBe(["caseNumber", "id", "readable", "status"], customMessage: "the receipt carries only the case's id, number and status");
        receipt.GetProperty("readable").GetBoolean().ShouldBeFalse();
        receipt.GetProperty("status").GetString().ShouldBe("Received");
        opened.Headers.ETag.ShouldBeNull("the caller can't change a case they can't read");
        text.ShouldNotContain("HC-OQ196-RECEIPT", customMessage: "nothing of the case's links is shown");
        var id = receipt.GetProperty("id").GetGuid();
        opened.Headers.Location!.ToString().ShouldBe($"{Cases}/{id}");
        receipt.GetProperty("caseNumber").GetString().ShouldBe(await fixture.Database.ScalarAsOwner<string>(
            "SELECT case_number FROM workflow.service_case WHERE id = @c", ("c", id)));

        (await _clerk.GetAsync($"{Cases}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "the receipt reads nothing the caller couldn't read before");
        (await _factory.ClientFor(T, "case-health").GetAsync($"{Cases}/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>OQ-196: a retry with the same Idempotency-Key replays the same 201 receipt, and opens no second case.</summary>
    [Fact]
    public async Task ARetryOfAnOpeningAnsweredWithAReceipt_ReplaysTheSameReceipt_AndOpensOneCase_OQ196()
    {
        var claim = await MemberHealthClaim();
        var body = await HealthClaimAppealBody(claim, "HC-OQ196-RETRY");
        var key = Guid.NewGuid().ToString();
        var first = await _clerk.SendAsync(OpenRequest(body, key));
        first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        var retry = await _clerk.SendAsync(OpenRequest(body, key));
        retry.StatusCode.ShouldBe(HttpStatusCode.Created, await retry.Content.ReadAsStringAsync());
        retry.Headers.GetValues(Insys.BuildingBlocks.Api.IdempotencyFilter.ReplayedHeader).ShouldBe(["true"]);

        var (once, again) = (await first.Json(), await retry.Json());
        again.GetProperty("id").GetGuid().ShouldBe(once.GetProperty("id").GetGuid());
        again.GetProperty("caseNumber").GetString().ShouldBe(once.GetProperty("caseNumber").GetString());
        again.GetProperty("readable").GetBoolean().ShouldBeFalse();
        retry.Headers.ETag.ShouldBeNull();
        retry.Headers.Location.ShouldBe(first.Headers.Location);
        (await fixture.Database.ScalarAsOwner<long>(
            "SELECT count(DISTINCT case_id) FROM workflow.case_link WHERE tenant_id = @t AND link_type = 'CLAIM' AND record_id = @c", ("t", T), ("c", claim)))
            .ShouldBe(1, "only one case links the claim");
    }

    /// <summary>OQ-196: a caller with medical_claim.read who opens a Health claim appeal gets the full CaseView with its ETag, as before; no readable field.</summary>
    [Fact]
    public async Task OpeningACaseTheCallerCanRead_StillAnswersTheCaseViewWithItsETag_OQ196()
    {
        var claim = await MemberHealthClaim();
        var opened = await _factory.ClientFor(T, "case-health").SendAsync(OpenRequest(await HealthClaimAppealBody(claim, "HC-OQ196-VIEW"), Guid.NewGuid().ToString()));
        opened.StatusCode.ShouldBe(HttpStatusCode.Created, await opened.Content.ReadAsStringAsync());
        var view = await opened.Json();
        view.TryGetProperty("readable", out _).ShouldBeFalse("a CaseView doesn't carry readable");
        view.GetProperty("caseTypeCode").GetString().ShouldBe("REVIEW_T");
        view.GetProperty("links").EnumerateArray().Single().GetProperty("reference").GetString().ShouldBe("HC-OQ196-VIEW");
        opened.Headers.ETag.ShouldNotBeNull();
        opened.Headers.ETag!.Tag.ShouldBe(Insys.BuildingBlocks.Api.Concurrency.ETagFor(view.GetProperty("rowVersion").GetInt64()));
        opened.Headers.Location!.ToString().ShouldBe($"{Cases}/{view.GetProperty("id").GetGuid()}");
    }

    private async Task<object> HealthClaimAppealBody(Guid claim, string reference) => new
    {
        caseTypeCode = "REVIEW_T", receivedChannel = "LETTER", complainantName = "X", summary = "Review", parentCaseId = await ClosedComplaint(),
        links = new[] { new { linkType = "CLAIM", recordId = claim, reference } },
    };

    private static HttpRequestMessage OpenRequest(object body, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Cases) { Content = System.Net.Http.Json.JsonContent.Create(body) };
        request.Options.Set(TestPreconditionsHandler.Raw, true);
        request.Headers.Add(Insys.BuildingBlocks.Api.IdempotencyFilter.HeaderName, key);
        return request;
    }

    /// <summary>
    /// OQ-196 (B): a CLAIM link records its claim's line when it is added, here through the case's link action; an appeal on a General claim is
    /// under CLAIM_APPEALS, not HEALTH_CLAIM_APPEALS, and staff without medical_claim.read read it.
    /// </summary>
    [Fact]
    public async Task AGeneralClaimAppeal_RecordsItsLine_AndIsUnderClaimAppeals_NotHealthClaimAppeals_OQ196()
    {
        var claim = await MemberGeneralClaim(Guid.CreateVersion7());
        var appeal = (await Open(_clerk, new { caseTypeCode = "REVIEW_T", receivedChannel = "LETTER", complainantName = "X", summary = "Review", parentCaseId = await ClosedComplaint() }))
            .GetProperty("id").GetGuid();
        (await Act(_clerk, appeal, "links", new { linkType = "CLAIM", recordId = claim, reference = "GC-OQ196" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ClaimLine(appeal)).ShouldBe("GENERAL");

        (await _clerk.GetAsync($"{Cases}/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.OK, "a General claim appeal isn't Health's");
        await fixture.Database.UserWithFunctions(T, "oq196-general-appeals", "CLAIM_APPEALS");
        var claimAppeals = _factory.ClientFor(T, "oq196-general-appeals");
        (await ListIds(claimAppeals, $"{Cases}/claim-appeals")).ShouldContain(appeal);
        (await claimAppeals.GetAsync($"{Cases}/claim-appeals/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var healthAppeals = await HealthScreenUser("oq196-general-health", "HEALTH_CLAIM_APPEALS");
        (await ListIds(healthAppeals, $"{Cases}/health-claim-appeals")).ShouldNotContain(appeal);
        (await healthAppeals.GetAsync($"{Cases}/health-claim-appeals/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>OQ-196 (B), point 3: a claim no claim module holds has no line, and the case fails closed: Health's, hidden without medical_claim.read.</summary>
    [Fact]
    public async Task AClaimAppeal_WhoseLineIsUnknown_FailsClosed_AsHealth_OQ196()
    {
        var appeal = await ClaimAppeal(Guid.CreateVersion7(), "XC-OQ196");
        (await ClaimLine(appeal)).ShouldBeNull("no module holds the claim");

        (await _clerk.GetAsync($"{Cases}/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ListIds(_clerk, $"{Cases}?family=APPEAL")).ShouldNotContain(appeal);
        var claimAppeals = await HealthScreenUser("oq196-unknown-claim", "CLAIM_APPEALS");
        (await ListIds(claimAppeals, $"{Cases}/claim-appeals")).ShouldNotContain(appeal, "an unknown line isn't General or Life");
        var healthAppeals = await HealthScreenUser("oq196-unknown-health", "HEALTH_CLAIM_APPEALS");
        (await ListIds(healthAppeals, $"{Cases}/health-claim-appeals")).ShouldContain(appeal);
    }

    /// <summary>
    /// OQ-196 (B), point 2: links added before V0148 have no line. The CASE_TIMELINES job fills it in through the claim modules' public query; until
    /// then the case counts as Health. A link whose claim no module holds stays without one.
    /// </summary>
    [Fact]
    public async Task TheCaseTimelinesJob_FillsInTheLineOfExistingClaimLinks_OQ196()
    {
        var db = fixture.Database;
        var life = await MemberLifeClaim();
        var appeal = await ClaimAppeal(life, "LC-OQ196");
        var unknown = await ClaimAppeal(Guid.CreateVersion7(), "XC-OQ196-2");
        (await ClaimLine(appeal)).ShouldBe("LIFE");
        await db.ExecuteAsOwner("UPDATE workflow.case_link SET claim_line = NULL WHERE case_id = @c", ("c", appeal));
        (await _clerk.GetAsync($"{Cases}/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "an existing link without its line counts as Health");

        var jobs = _factory.Services.GetRequiredService<CaseTimelineJobs>();
        (await jobs.ResolveClaimLines(T, CancellationToken.None)).Resolved.ShouldBeGreaterThanOrEqualTo(1);
        (await ClaimLine(appeal)).ShouldBe("LIFE");
        (await ClaimLine(unknown)).ShouldBeNull();
        (await _clerk.GetAsync($"{Cases}/{appeal}")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // The job's own run does the same.
        await db.ExecuteAsOwner("UPDATE workflow.case_link SET claim_line = NULL WHERE case_id = @c", ("c", appeal));
        await jobs.RunForTenant(T, CancellationToken.None);
        (await ClaimLine(appeal)).ShouldBe("LIFE");
    }

    /// <summary>
    /// OQ-196 B (Ade, 20 November 2026): each run of the CASE_TIMELINES job carries on after the last case it looked at, so a blank CLAIM link beyond the
    /// first batch is reached on a later run even when the cases before it can never be filled in; and each run reports how many cases are still blank.
    /// The batch is set to 1 here, standing for the job's 500, so that "beyond the first batch" needs two cases rather than 501.
    /// </summary>
    [Fact]
    public async Task ABlankClaimLink_BeyondTheFirstBatch_IsReachedOnALaterRun_AndTheBlankCountIsReported_OQ196()
    {
        var db = fixture.Database;
        var jobs = _factory.Services.GetRequiredService<CaseTimelineJobs>();
        var never = await ClaimAppeal(Guid.CreateVersion7(), "XC-OQ196-CURSOR");
        var later = await ClaimAppeal(await MemberLifeClaim(), "LC-OQ196-CURSOR");
        await db.ExecuteAsOwner("UPDATE workflow.case_link SET claim_line = NULL WHERE case_id = @c", ("c", later));
        (never < later).ShouldBeTrue("case ids are time ordered, so the case that can't be filled in comes first");
        Task<long> Blank() => db.ScalarAsOwner<long>(
            "SELECT count(DISTINCT case_id) FROM workflow.case_link WHERE tenant_id = @t AND link_type = 'CLAIM' AND claim_line IS NULL", ("t", T));
        var blank = await Blank();

        jobs.ClaimLineBatchSize = 1;
        try
        {
            // The first run takes the first blank case only: the later one is still blank, and the count says how many are.
            var first = await jobs.ResolveClaimLines(T, CancellationToken.None);
            (await ClaimLine(later)).ShouldBeNull("a batch of one doesn't reach the later case on the first run");
            first.StillBlank.ShouldBe((int)await Blank(), "the run reports how many cases are still blank");

            // Later runs carry on from the last case id, so the later case is filled in within as many runs as there are blank cases.
            for (var run = 1; run < blank && await ClaimLine(later) is null; run++)
            {
                await jobs.ResolveClaimLines(T, CancellationToken.None);
            }

            (await ClaimLine(later)).ShouldBe("LIFE", "the blank link beyond the first batch is reached on a later run");
            (await ClaimLine(never)).ShouldBeNull("a claim no module holds stays blank, and so Health");
            var after = await jobs.ResolveClaimLines(T, CancellationToken.None);
            after.StillBlank.ShouldBe((int)await Blank());
            after.StillBlank.ShouldBeLessThan((int)blank, "the later case is no longer blank");
        }
        finally
        {
            jobs.ClaimLineBatchSize = CaseTimelineJobs.ClaimLineBatch;
        }
    }

    /// <summary>Opened by a user with medical_claim.read: opening answers with the case, which a Health case's reader alone may read.</summary>
    private async Task<Guid> ClaimAppeal(Guid claim, string reference) =>
        (await Open(_factory.ClientFor(T, "case-health"), new
        {
            caseTypeCode = "REVIEW_T", receivedChannel = "LETTER", complainantName = "X", summary = "Review", parentCaseId = await ClosedComplaint(),
            links = new[] { new { linkType = "CLAIM", recordId = claim, reference } },
        })).GetProperty("id").GetGuid();

    private Task<string?> ClaimLine(Guid caseId) =>
        fixture.Database.ScalarAsOwner<string>("SELECT claim_line FROM workflow.case_link WHERE case_id = @c AND link_type = 'CLAIM'", ("c", caseId));

    /// <summary>A user holding a case screen's function and medical_claim.read.</summary>
    private async Task<HttpClient> HealthScreenUser(string subject, string function)
    {
        await fixture.Database.UserWithFunctions(T, subject, function);
        await fixture.Database.UserWithPermissions(T, subject, Health.Contracts.HealthPermissions.ClaimRead);
        return _factory.ClientFor(T, subject);
    }

    private static async Task<List<Guid>> ListIds(HttpClient client, string url)
    {
        var response = await client.GetAsync(url + (url.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "limit=200");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Json()).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
    }

    private async Task<Guid> MemberHealthClaim()
    {
        var (membership, claim, principal) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO health.membership (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, member_number, principal_party_id, plan_code,
                                           option_code, plan_version, status, start_date, currency)
            VALUES (@t, @m, 1, now(), 'seed', now(), 'seed', @mn, @pp, 'HLT-CORE', 'A', 1, 'ACTIVE', current_date - 100, 'ZAR');
            INSERT INTO health.medical_claim (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, source, provider_id,
                                              membership_id, patient_party_id, service_date, submitted_at, format_code, total_claimed, total_paid, status, currency)
            VALUES (@t, @c, 1, now(), 'seed', now(), 'seed', @cn, 'PROVIDER', 'PRV-1', @m, @pp, current_date - 3, now(), 'API', 1000, 0, 'REJECTED', 'ZAR');
            """, ("t", T), ("m", membership), ("c", claim), ("pp", principal), ("mn", "M" + membership.ToString("N")[..10]), ("cn", $"HC-{claim:N}"[..25]));
        return claim;
    }

    private async Task<Guid> MemberLifeClaim()
    {
        var (policy, claim) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO life.proposal (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, proposal_number, product_code, product_version,
                                       applicant_party_id, channel_code, status, currency, frequency)
            VALUES (@t, @p, 1, now(), 'seed', now(), 'seed', @pn, 'TERM', 1, gen_random_uuid(), 'BRK_PORTAL', 'DRAFT', 'ZAR', 'MONTHLY');
            INSERT INTO life.policy (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_number, proposal_id, product_code, product_version,
                                     rating_version, policyholder_party_id, status, inception_date, currency, premium_frequency, billing_account_ref)
            VALUES (@t, @p, 1, now(), 'seed', now(), 'seed', @pn, @p, 'TERM', 1, 1, gen_random_uuid(), 'IN_FORCE', current_date - 100, 'ZAR', 'MONTHLY', gen_random_uuid());
            INSERT INTO life.claim (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_number, policy_id, claim_type, event_date,
                                    claimant_party_id, status, insured_life_id, currency, notified_at, decision_reason, decision_rationale)
            VALUES (@t, @c, 1, now(), 'seed', now(), 'seed', @cn, @p, 'DEATH', current_date - 5, gen_random_uuid(), 'DECLINED', gen_random_uuid(), 'ZAR', now(),
                    'NON_DISCLOSURE', 'Not disclosed');
            """, ("t", T), ("p", policy), ("c", claim), ("pn", "LP-" + policy.ToString("N")[..12]), ("cn", "LC-" + claim.ToString("N")[..20]));
        return claim;
    }

    [Fact]
    public async Task ARecordHoldOnTheCase_KeepsItPastItsRetention_UntilReleased_D34()
    {
        var held = await ClosedComplaint();
        var hold = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            UPDATE workflow.service_case SET retain_until = current_date - 30 WHERE id = @c;
            INSERT INTO document.record_hold (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, scope_type, scope_id, reason_code, placed_by, placed_at)
            VALUES (@t, @h, 1, now(), 'test', now(), 'test', 'CASE', @c, 'LITIGATION', gen_random_uuid(), now());
            """, ("t", T), ("c", held), ("h", hold));

        await _factory.Services.GetRequiredService<CaseTimelineJobs>().RunForTenant(T, CancellationToken.None);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.service_case WHERE id = @id", ("id", held))).ShouldBe(1, "the case is held");

        await fixture.Database.ExecuteAsOwner("UPDATE document.record_hold SET released_at = now() WHERE id = @h", ("h", hold));
        await _factory.Services.GetRequiredService<CaseTimelineJobs>().RunForTenant(T, CancellationToken.None);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.service_case WHERE id = @id", ("id", held))).ShouldBe(0, "the hold was released");
    }

    [Fact]
    public async Task AnOverdueStep_IsToldToTheComplainantOnce_Cases7()
    {
        var id = await OpenComplaint();
        await fixture.Database.ExecuteAsOwner("UPDATE workflow.service_case SET expected_by = now() - interval '1 hour' WHERE id = @id", ("id", id));
        var jobs = _factory.Services.GetRequiredService<CaseTimelineJobs>();
        (await jobs.RunForTenant(T, CancellationToken.None)).Overdue.ShouldBeGreaterThanOrEqualTo(1);
        await jobs.RunForTenant(T, CancellationToken.None);
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.outbox_event WHERE aggregate_id = @id AND event_type = 'workflow.CaseUpdated'", ("id", id)))
            .ShouldBe(1);
        (await Get(_clerk, id)).GetProperty("overdue").GetBoolean().ShouldBeTrue();
        (await (await _clerk.GetAsync($"{Cases}?overdue=true")).Json()).GetProperty("items").EnumerateArray().ShouldContain(c => c.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task ACaseRaisedByAPerson_OpensWithoutTimelines_AndALinkTheTypeDoesNotAllowIsRefused_Cases3()
    {
        var enquiry = await Open(_clerk, new { caseTypeCode = "ENQUIRY_T", receivedChannel = "PHONE", complainantName = "Caller", summary = "Where is my policy?" });
        enquiry.GetProperty("expectedBy").ValueKind.ShouldBe(JsonValueKind.Null);
        var id = enquiry.GetProperty("id").GetGuid();
        (await (await Act(_clerk, id, "links", new { linkType = "INVOICE", recordId = Guid.CreateVersion7(), reference = "INV-1" })).Code()).ShouldBe("CASE_LINK_NOT_ALLOWED");
        (await Act(_clerk, id, "close")).StatusCode.ShouldBe(HttpStatusCode.NoContent, "an enquiry is answered straight from RECEIVED");
        (await Get(_clerk, id)).GetProperty("outcome").GetString().ShouldBe("ANSWERED");
        (await (await _clerk.Send(HttpMethod.Post, Cases, new { caseTypeCode = "COMPLAINT_T", receivedChannel = "PHONE", complainantName = "X", summary = "No category" },
            idempotent: true)).Code()).ShouldBe("CASE_CATEGORY_REQUIRED");
    }

    [Fact]
    public async Task ACategoryOfAnotherFamily_IsRefusedOnBothRoutes_AndAnAppealInheritsItsParents_BR126()
    {
        await Reference(fixture.Database, "workflow.ref_case_categories", "BR126_D", ("category_code", "BR126_D"), ("family", "DISPUTE"), ("ppr_category", "OTHER"), ("name", "A dispute's category"));
        (await (await _clerk.Send(HttpMethod.Post, Cases, new { caseTypeCode = "COMPLAINT_T", receivedChannel = "PHONE", complainantName = "X", categoryCode = "BR126_D", summary = "S" }, idempotent: true)).Code())
            .ShouldBe("CASE_CATEGORY_NOT_ALLOWED");
        (await (await _clerk.Send(HttpMethod.Post, Cases, new { caseTypeCode = "COMPLAINT_T", receivedChannel = "PHONE", complainantName = "X", categoryCode = "NO_SUCH", summary = "S" }, idempotent: true)).Code())
            .ShouldBe("VALIDATION_FAILED");

        await PortalChannels();
        var party = Guid.CreateVersion7();
        await PortalUser("member-br126", "PARTY", party, null, null);
        var member = _factory.ClientFor(T, "member-br126", "member-portal");
        (await (await member.Send(HttpMethod.Post, Portal, new { caseTypeCode = "COMPLAINT_T", categoryCode = "BR126_D", summary = "S" }, idempotent: true)).Code())
            .ShouldBe("CASE_CATEGORY_NOT_ALLOWED");

        // An appeal is another family than its parent, and takes the parent's category on both routes.
        var raised = await member.Send(HttpMethod.Post, Portal, new { caseTypeCode = "COMPLAINT_T", categoryCode = "SERVICE", summary = "S" }, idempotent: true);
        raised.StatusCode.ShouldBe(HttpStatusCode.Created, await raised.Content.ReadAsStringAsync());
        var id = (await raised.Json()).GetProperty("id").GetGuid();
        (await Act(_clerk, id, "acknowledge")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Act(_clerk, id, "decide", new { outcome = "REJECTED", reasons = "R" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var portalAppeal = await member.Send(HttpMethod.Post, $"{Portal}/{id}/appeal", new { summary = "Review" }, idempotent: true);
        portalAppeal.StatusCode.ShouldBe(HttpStatusCode.Created, await portalAppeal.Content.ReadAsStringAsync());
        (await Get(_clerk, (await portalAppeal.Json()).GetProperty("id").GetGuid())).GetProperty("categoryCode").GetString().ShouldBe("SERVICE");

        var parent = await ClosedComplaint();
        (await Open(_clerk, new { caseTypeCode = "REVIEW_T", receivedChannel = "LETTER", complainantName = "X", summary = "Review", parentCaseId = parent })).GetProperty("categoryCode").GetString()
            .ShouldBe("SERVICE", "with none given, the parent's");
        var other = await ClosedComplaint();
        (await Open(_clerk, new { caseTypeCode = "REVIEW_T", receivedChannel = "LETTER", complainantName = "X", categoryCode = "SERVICE", summary = "Review", parentCaseId = other })).GetProperty("categoryCode").GetString()
            .ShouldBe("SERVICE", "named, the parent's");
        var third = await ClosedComplaint();
        (await (await _clerk.Send(HttpMethod.Post, Cases, new { caseTypeCode = "REVIEW_T", receivedChannel = "LETTER", complainantName = "X", categoryCode = "BR126_D", summary = "Review", parentCaseId = third }, idempotent: true)).Code())
            .ShouldBe("CASE_CATEGORY_NOT_ALLOWED", "any other family's is still refused");
    }

    [Fact]
    public async Task LinkTypes_AreEnforcedOnEveryRouteThatOpensACase_BR126()
    {
        var invoice = new[] { new { linkType = "INVOICE", recordId = Guid.CreateVersion7(), reference = "INV-1" } };
        (await (await _clerk.Send(HttpMethod.Post, Cases, new { caseTypeCode = "ENQUIRY_T", receivedChannel = "PHONE", complainantName = "X", summary = "S", links = invoice }, idempotent: true)).Code())
            .ShouldBe("CASE_LINK_NOT_ALLOWED", "staff, opening");
        var parent = await ClosedComplaint();
        (await (await _clerk.Send(HttpMethod.Post, Cases, new { caseTypeCode = "REVIEW_T", receivedChannel = "LETTER", complainantName = "X", summary = "S", parentCaseId = parent, links = invoice }, idempotent: true)).Code())
            .ShouldBe("CASE_LINK_NOT_ALLOWED", "staff, appealing");

        await PortalChannels();
        var party = Guid.CreateVersion7();
        var claim = await MemberGeneralClaim(party);
        await PortalUser("member-links", "PARTY", party, null, null);
        await fixture.Database.UserWithPermissions(T, "member-links", General.Contracts.GeneralPermissions.ClaimRead);
        var member = _factory.ClientFor(T, "member-links", "member-portal");
        var own = new[] { new { linkType = "CLAIM", recordId = claim, reference = "GC-MINE" } };
        (await (await member.Send(HttpMethod.Post, Portal, new { caseTypeCode = "ENQUIRY_T", summary = "S", links = own }, idempotent: true)).Code())
            .ShouldBe("CASE_LINK_NOT_ALLOWED", "portal: their own claim, on a type that doesn't take claims");
        (await (await member.GetAsync(Portal)).Json()).GetProperty("items").GetArrayLength().ShouldBe(0, "no case is raised");

        // A portal appeal takes the parent's links; one its own type doesn't allow is left behind.
        var raised = await member.Send(HttpMethod.Post, Portal, new { caseTypeCode = "COMPLAINT_T", categoryCode = "SERVICE", summary = "S", links = own }, idempotent: true);
        raised.StatusCode.ShouldBe(HttpStatusCode.Created, await raised.Content.ReadAsStringAsync());
        var id = (await raised.Json()).GetProperty("id").GetGuid();
        (await Act(_clerk, id, "links", invoice[0])).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Act(_clerk, id, "acknowledge")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Act(_clerk, id, "decide", new { outcome = "REJECTED", reasons = "R" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var appealed = await member.Send(HttpMethod.Post, $"{Portal}/{id}/appeal", new { summary = "Review" }, idempotent: true);
        appealed.StatusCode.ShouldBe(HttpStatusCode.Created, await appealed.Content.ReadAsStringAsync());
        (await Get(_clerk, (await appealed.Json()).GetProperty("id").GetGuid())).GetProperty("links").EnumerateArray().Select(l => l.GetProperty("linkType").GetString()).ShouldBe(["CLAIM"]);
    }

    private async Task<Guid> OpenComplaint() =>
        (await Open(_clerk, new { caseTypeCode = "COMPLAINT_T", receivedChannel = "PHONE", complainantPartyId = Guid.CreateVersion7(), categoryCode = "SERVICE", summary = "S" }))
        .GetProperty("id").GetGuid();

    private async Task<Guid> ClosedComplaint()
    {
        var id = await OpenComplaint();
        (await Act(_clerk, id, "acknowledge")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Act(_clerk, id, "decide", new { outcome = "REJECTED", reasons = "R" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Act(_clerk, id, "close")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return id;
    }

    private static async Task<JsonElement> Open(HttpClient client, object body)
    {
        var response = await client.Send(HttpMethod.Post, Cases, body, idempotent: true);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await response.Json();
    }

    private static async Task<JsonElement> Get(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"{Cases}/{id}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Json();
    }

    /// <summary>BR-137: the user's attention groups.</summary>
    private static async Task<List<JsonElement>> Attention(HttpClient client)
    {
        var read = await client.GetAsync("/api/v1/identity/me/attention");
        read.StatusCode.ShouldBe(HttpStatusCode.OK, await read.Content.ReadAsStringAsync());
        return (await read.Json()).GetProperty("groups").EnumerateArray().ToList();
    }

    private static async Task<HttpResponseMessage> Act(HttpClient client, Guid id, string action, object? body = null)
    {
        var read = await client.GetAsync($"{Cases}/{id}");
        var etag = read.StatusCode == HttpStatusCode.OK ? read.ETag() : "\"1\"";
        return await client.Send(HttpMethod.Post, $"{Cases}/{id}/{action}", body ?? new { }, ifMatch: etag);
    }

    private Task<Guid> Approval(Guid redress) =>
        fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM workflow.approval WHERE business_ref_type = 'CASE_REDRESS' AND business_ref_id = @r AND status = 'REQUESTED'",
            ("r", redress));

    private static async Task<HttpResponseMessage> Decide(HttpClient client, Guid approval, string action)
    {
        var version = (await (await client.GetAsync($"/api/v1/workflow/approvals/{approval}")).Json()).GetProperty("rowVersion").GetInt64();
        return await client.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/{action}", ifMatch: $"\"{version}\"");
    }

    private async Task PortalChannels()
    {
        foreach (var (code, audience, clientId) in new[] { ("MEMC", "CUSTOMER", "member-portal"), ("BRKC", "BROKER", "broker-portal"), ("PRVC", "PROVIDER", "provider-portal") })
        {
            await fixture.Database.SeedStatic(T, "channel.cfg_channel_definitions", "EFFECTIVE", "CH-" + code, From, ("channel_code", code), ("audience", audience),
                ("name", audience + " portal"), ("client_ids", new[] { clientId }));
        }
    }

    private async Task PortalUser(string subject, string kind, Guid? party, string? broker, string? provider)
    {
        var user = await fixture.Database.UserWithPermissions(T, subject, CasePermissions.Read, CasePermissions.Create);
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO iam.user_subject_link (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, user_id, kind, party_id, intermediary_code,
                                               provider_id, status, requested_by, decided_by, decided_at)
            SELECT @t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', @u, @k, @p, @i, @pr, 'ACTIVE', gen_random_uuid(), gen_random_uuid(), now()
            WHERE NOT EXISTS (SELECT 1 FROM iam.user_subject_link WHERE tenant_id = @t AND user_id = @u)
            """, ("t", T), ("u", user), ("k", kind), ("p", (object?)party ?? DBNull.Value), ("i", (object?)broker ?? DBNull.Value), ("pr", (object?)provider ?? DBNull.Value));
    }
}
