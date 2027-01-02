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
using Insys.BuildingBlocks.Api.StaticData;
using Insys.ClaimsFramework.Contracts;
using Insys.Distribution.Contracts;
using Insys.Documents.Contracts;
using Insys.Finance.Contracts;
using Insys.General.Contracts;
using Insys.Health.Contracts;
using Insys.Identity.Contracts;
using Insys.Integration.Contracts;
using Insys.Integration.Infrastructure.Parking;
using Insys.Life.Contracts;
using Insys.Party.Contracts;
using Insys.Payments.Contracts;
using Insys.ProductFactory.Contracts;
using Insys.Rating.Contracts;
using Insys.Rules.Contracts;
using Insys.StaticData.Contracts;
using Insys.Tenancy.Contracts;
using Insys.Workflow.Contracts;
using Insys.Workflow.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// The rule signed off on 25 October 2026 (front-end integration guide §1, OQ-113, D-1 to D-5): every way an approval can
/// end (approved, rejected, expired, withdrawn) leaves its record in a defined state, never waiting for good. One row per
/// approval type and ending, each in a tenant of its own, through the real host: the waiting record is made as its module
/// makes it, the ending is driven through Workflow's endpoints (or its expiry job), the outbox is relayed, and the record is
/// read back. Expected states are the guide's §1 table. The rows are split by approval family into four classes (below), so
/// that xUnit runs them in parallel: in one class they held one slot for about 25 minutes on CI. Every approval type is in
/// exactly one family (tested).
/// </summary>
public abstract class ApprovalEndings(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Approved = "APPROVED";
    private const string Rejected = "REJECTED";
    private const string Expired = "EXPIRED";
    private const string Withdrawn = "WITHDRAWN";
    private const string RejectReason = "Checker says no";
    private const string WithdrawReason = "Requester no longer wants it";
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly DateOnly From = Today.AddYears(-2);
    private static readonly string Month = Today.ToString("yyyy-MM");

    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync() => _factory = await fixture.Host();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>The families the rows are split into, one test class each.</summary>
    public enum Family
    {
        Money,
        ClaimsAndUnderwriting,
        AccessPartiesAndStaticData,
        LegalHolds,
    }

    /// <summary>Every approval type in the table.</summary>
    public static IReadOnlyCollection<string> AllTypes => Cases.Keys;

    /// <summary>
    /// DE-002 (Ade, 25 November 2026): a user holding the data protection officer's template decides a portal registration's match (it needs
    /// party.resolve_match, which PARTY_DECIDE_MATCH grants) and is refused editing a party: deciding gives no party.update.
    /// </summary>
    protected async Task TheDataProtectionOfficer_DecidesAPartyMatch_ButCannotEditAParty()
    {
        var @case = Cases[PartyApprovals.MatchResolutionType];
        var world = await World.Create(fixture, _factory, @case);
        var waiting = await @case.Setup(world);
        await _factory.DrainOutbox();
        var approval = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", waiting.BusinessRefType), ("i", waiting.BusinessRefId));
        (await fixture.Database.ScalarAsOwner<string>("SELECT required_permission FROM workflow.approval WHERE id = @a", ("a", approval))).ShouldBe(PartyPermissions.MatchResolve);

        var template = Insys.Identity.Api.RoleTemplates.All.Single(t => t.Code == "DATA_PROTECTION_OFFICER");
        string[] functions = [.. Insys.Identity.Api.RoleTemplates.Expand(template, Insys.BuildingBlocks.Api.Functions.FunctionRegistry.All()).Select(f => f.Code)];
        functions.ShouldNotContain("PARTY_RESOLVE_MATCH");
        var subject = $"dpo-{world.Suffix}";
        var dpoId = await world.Db.UserWithPermissions(world.Tenant, subject);
        var role = await world.Db.RoleWithFunctions(world.Tenant, functions);
        await world.Db.AssignRole(world.Tenant, dpoId, role);
        await world.Seed("workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", $"AUTH-MATCH-DPO-{world.Suffix}", ("role_code", role),
            ("transaction_type", PartyApprovals.MatchResolutionType), ("limit_value", 0m), ("delegation_allowed", false));
        var dpo = world.Factory.ClientFor(world.Tenant, subject);

        // No party editing: the registration's details, or recording a death (both party.update).
        var party = await world.Get($"/api/v1/party/parties/{waiting.BusinessRefId}");
        var version = $"\"{party.GetProperty("rowVersion").GetInt64()}\"";
        (await dpo.Send(HttpMethod.Put, $"/api/v1/party/parties/{waiting.BusinessRefId}/individual",
            new { firstNames = "Changed", surname = "Known", birthDate = "1985-06-15", nationality = "ZA" }, ifMatch: version)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await dpo.Send(HttpMethod.Post, $"/api/v1/party/parties/{waiting.BusinessRefId}/death", new { deceasedDate = Today.ToString("yyyy-MM-dd") }, ifMatch: version))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // It decides the match: the registration is linked.
        await world.Ok(await dpo.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\""), HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        (await waiting.State()).ShouldBe("LINKED");
    }

    /// <summary>The family an approval type's rows run in; a type in no family fails the guard test.</summary>
    public static Family? FamilyOf(string approvalType) => approvalType.Split('/')[0] switch
    {
        "CLAIM_PAYMENT" or "REFUND" or "PAYOUT_RELEASE" or "UNKNOWN_PAYMENT_RESOLUTION" or "PROVIDER_PAYMENT_RUN" or "COMMISSION_STATEMENT" or "PERIOD_REOPEN"
            or "PAYOUT_RETRY" or "CREDIT_NOTE" or "PAYMENT_REVERSAL" => Family.Money,
        "CLAIM_SETTLEMENT" or "CLAIM_REOPEN" or "LIFE_CLAIM" or "LIFE_UNDERWRITING" or "ENDORSEMENT" or "PRODUCT_PUBLICATION" => Family.ClaimsAndUnderwriting,
        "PRIVILEGED_ROLE" or "EXTERNAL_SUBJECT_LINK" or "TENANT_ADMINISTRATOR" or "PARTY_MATCH_RESOLUTION" or "BANK_ACCOUNT_VERIFICATION" or "STATIC_DATA_T1"
            or "STATIC_DATA_T2" => Family.AccessPartiesAndStaticData,
        "LEGAL_HOLD_RELEASE" => Family.LegalHolds,
        _ => null,
    };

    /// <summary>A family's rows: each of its approval types with each ending.</summary>
    protected static TheoryData<string, string> RowsOf(Family family)
    {
        var rows = new TheoryData<string, string>();
        foreach (var type in TypesIn(family))
        {
            foreach (var ending in new[] { Approved, Rejected, Expired, Withdrawn })
            {
                rows.Add(type, ending);
            }
        }

        return rows;
    }

    protected static TheoryData<string> TypesOf(Family family) => new(TypesIn(family));

    private static IEnumerable<string> TypesIn(Family family) => Cases.Keys.Where(t => FamilyOf(t) == family);

    protected async Task EveryEnding(string approvalType, string ending)
    {
        var @case = Cases[approvalType];
        var world = await World.Create(fixture, _factory, @case);
        var waiting = await @case.Setup(world);
        await _factory.DrainOutbox();

        var approval = await fixture.Database.ScalarAsOwner<Guid?>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", waiting.BusinessRefType), ("i", waiting.BusinessRefId));
        approval.ShouldNotBeNull($"no {approvalType} approval waits for {waiting.BusinessRefType} {waiting.BusinessRefId}");
        (await fixture.Database.ScalarAsOwner<string>("SELECT approval_type FROM workflow.approval WHERE id = @a", ("a", approval.Value)))
            .ShouldBe(@case.ApprovalType ?? approvalType);

        var problems = new List<string>();
        Expect(problems, "while waiting", await waiting.State(), @case.WhileWaiting);
        if (ending == Approved)
        {
            problems.AddRange(await OpensItsRecord(world, approval.Value, waiting));
        }

        var ended = await End(world, approval.Value, ending);
        if (ended is not null)
        {
            problems.Add(ended);
        }
        else
        {
            await _factory.DrainOutbox();
            Expect(problems, "approval status", await fixture.Database.ScalarAsOwner<string>("SELECT status FROM workflow.approval WHERE id = @a", ("a", approval.Value)),
                ending);
            Expect(problems, $"record after {ending}", await waiting.State(), ending == Approved ? @case.WhenApproved : [@case.WhenNotApproved]);

            var parked = await fixture.Database.ScalarAsOwner<long>("""
                SELECT count(*) FROM integration.parked_delivery
                WHERE tenant_id = @t AND prerequisite_code = 'APPROVAL_ENDING_NOT_APPLIED' AND prerequisite_item LIKE '%' || @a
                """, ("t", world.Tenant), ("a", approval.Value.ToString()));
            if (parked != 0)
            {
                problems.Add($"the ending was parked APPROVAL_ENDING_NOT_APPLIED ({parked})");
            }

            if (ending == Expired)
            {
                var followUps = await fixture.Database.ScalarAsOwner<long>("""
                    SELECT count(*) FROM workflow.process_instance p JOIN workflow.task t ON t.tenant_id = p.tenant_id AND t.process_instance_id = p.id
                    WHERE p.tenant_id = @t AND p.process_code = 'APPROVAL_FOLLOW_UP' AND p.business_ref_id = @r AND t.assignee_id = @m
                    """, ("t", world.Tenant), ("r", waiting.BusinessRefId), ("m", world.MakerId));
                if (followUps != 1)
                {
                    problems.Add($"the requester has {followUps} APPROVAL_FOLLOW_UP tasks, not 1");
                }
            }

            if (ending != Approved && waiting.View is not null)
            {
                await LatestRejection(problems, world, await waiting.View(), @case.ApprovalType ?? approvalType, ending);
            }

            if (waiting.After is not null)
            {
                problems.AddRange(await waiting.After(ending));
            }
        }

        problems.ShouldBeEmpty($"{approvalType} {ending}:{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }

    /// <summary>
    /// D-5, extended (25 October 2026): a granted approval its record will not take, because the record changed after it was
    /// submitted, is never only logged. The module's delivery parks (APPROVAL_NOT_APPLIED, with an alert), the approval is
    /// NOT_APPLIED naming the module, the requester gets a follow-up task, and the record is left as the change left it.
    /// </summary>
    /// <summary>
    /// CLM-007, WFL-006 (OQ-232 items 1.11, 1.12): a General settlement's approval carries the category the maker gives, one in force, and needs the levels the
    /// tenant's bands for that category say; the claim waits for its last level, decided by another person, and is approved only then.
    /// </summary>
    protected async Task ASettlementsCategory_ChoosesItsApprovalLevels()
    {
        var @case = Cases[GeneralApprovals.SettlementApprovalType];
        var world = await World.Create(fixture, _factory, @case);
        await world.Seed("workflow.cfg_approval_levels", "EFFECTIVE", $"LVL-CIL-{world.Suffix}", ("approval_type", GeneralApprovals.SettlementApprovalType),
            ("approval_category", "CASH_IN_LIEU"), ("amount_from", 0m), ("levels", 2));
        var (claim, payee, account) = await GeneralClaimToSettle(world);
        object Body(string category) => new
        {
            payeePartyId = payee, bankAccountId = account, reserveType = "INDEMNITY", decisionCode = "SETTLE", rationale = "Cash in lieu of repair",
            approvalCategory = category,
        };

        var unknown = await world.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/settlement", Body("NO_SUCH_CATEGORY"));
        unknown.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await unknown.Content.ReadAsStringAsync());
        (await unknown.Json()).GetProperty("errors").TryGetProperty("approvalCategory", out _).ShouldBeTrue();
        await world.Ok(await world.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/settlement", Body("CASH_IN_LIEU")));
        var waiting = GeneralSettlementWaiting(world, claim);
        await _factory.DrainOutbox();
        var approval = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", waiting.BusinessRefType), ("i", claim));
        (await fixture.Database.ScalarAsOwner<string>("SELECT category || '|' || required_levels FROM workflow.approval WHERE id = @a", ("a", approval)))
            .ShouldBe("CASH_IN_LIEU|2");

        await world.Ok(await world.Checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\""), HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        (await waiting.State()).ShouldBe("UnderAssessment|settlement pending", "one level of two");

        var second = await fixture.Database.UserWithPermissions(world.Tenant, $"checker2-{world.Suffix}", @case.Permissions.CheckerSide());
        await fixture.Database.AssignRole(world.Tenant, second, world.ApproverRole);
        await world.Ok(await _factory.ClientFor(world.Tenant, $"checker2-{world.Suffix}").Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve",
            ifMatch: "\"2\""), HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        (await waiting.State()).ShouldBe("Approved");
    }

    /// <summary>
    /// CLM-011, CLM-013: a closed or declined claim's reopen waits for a second person (CLAIM_REOPEN) and a second request meanwhile is refused; the
    /// request is audited; the claim view shows the policy's premium position and the claim's remaining limit; a grant reopens it and assessment resumes.
    /// </summary>
    protected async Task AClaimsReopen_WaitsForASecondPerson_AndTheClaimShowsItsFigures()
    {
        var @case = Cases[GeneralApprovals.ReopenApprovalType];
        var world = await World.Create(fixture, _factory, @case);
        var waiting = await @case.Setup(world);
        var claim = waiting.BusinessRefId;
        var view = await world.Get($"/api/v1/general/claims/{claim}");
        view.GetProperty("status").GetString().ShouldBe("Declined");
        view.GetProperty("reopen").GetProperty("requestedBy").GetGuid().ShouldBe(world.MakerId);
        var again = await world.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/reopen", new { reason = "Asked again" });
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict, await again.Content.ReadAsStringAsync());
        (await again.Json()).GetProperty("code").GetString().ShouldBe("INVALID_STATE_TRANSITION");

        // CLM-013: the policy's premium position from Billing, and the settlement's own cap: the sum insured (100 000) under the 500 000 limit, no aggregate.
        var figures = view.GetProperty("figures");
        figures.GetProperty("currency").GetString().ShouldBe("ZAR");
        figures.GetProperty("coverageLimit").GetDecimal().ShouldBe(100_000m);
        figures.GetProperty("aggregateLimit").ValueKind.ShouldBe(JsonValueKind.Null);
        figures.GetProperty("remainingLimit").GetDecimal().ShouldBe(100_000m);
        figures.GetProperty("premiumPosition").GetProperty("overdueInstalments").GetInt32().ShouldBeGreaterThanOrEqualTo(0);
        var again2 = await (await world.Maker.PostAsync($"/api/v1/general/claims/{claim}/close", null)).Json();
        again2.GetProperty("figures").ValueKind.ShouldBe(JsonValueKind.Null, "the figures are read on the claim alone, not on a command's response");
        again2.GetProperty("status").GetString().ShouldBe("Closed", "a declined claim can be closed while its reopen waits");

        await _factory.DrainOutbox();
        var approval = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", GeneralApprovals.ReopenBusinessRefType), ("i", claim));
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND operation = 'RequestReopenClaim' AND target_id = @c",
            ("t", world.Tenant), ("c", claim.ToString()))).ShouldBeGreaterThanOrEqualTo(1);
        await world.Ok(await world.Checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\""), HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        (await waiting.State()).ShouldBe("Reopened|no reopen", "the grant reopens the claim closed meanwhile");
        await world.Ok(await world.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/assessor", new { assessorPartyId = Assessor }));
        (await world.Get($"/api/v1/general/claims/{claim}")).GetProperty("status").GetString().ShouldBe("UnderAssessment");
    }

    /// <summary>
    /// CLM-011, OQ-232 item 4.5 (Ade, 2 January 2027): a reopen request gives a reason of at most 500 characters; without one, or longer, it is refused; the
    /// checker sees it as the approval's reason, and it is kept in the audit trail.
    /// </summary>
    protected async Task AReopenRequest_GivesAReason_ShownToTheCheckerAndAudited()
    {
        var @case = Cases[GeneralApprovals.ReopenApprovalType];
        var world = await World.Create(fixture, _factory, @case);
        var waiting = await @case.Setup(world);
        var claim = waiting.BusinessRefId;
        foreach (var (body, why) in new (object?, string)[]
                 {
                     (new { reason = "" }, "an empty reason"), (new { reason = "   " }, "a blank reason"), (new { reason = new string('r', 501) }, "a reason of 501 characters"),
                 })
        {
            var refused = await world.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/reopen", body);
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, $"{why}: {await refused.Content.ReadAsStringAsync()}");
            (await refused.Json()).GetProperty("code").GetString().ShouldBe("VALIDATION_FAILED", why);
        }

        // No body at all is the framework's 400, as for every endpoint whose body is required; a body without a reason is 422.
        (await world.Maker.PostAsync($"/api/v1/general/claims/{claim}/reopen", null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var noReason = await world.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/reopen", new { });
        noReason.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await noReason.Content.ReadAsStringAsync());
        (await noReason.Json()).GetProperty("code").GetString().ShouldBe("VALIDATION_FAILED");

        await _factory.DrainOutbox();
        var approval = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", GeneralApprovals.ReopenBusinessRefType), ("i", claim));
        var seen = await world.Get($"/api/v1/workflow/approvals/{approval}", world.Checker);
        seen.GetProperty("reason").GetString().ShouldEndWith(": Fresh evidence from the assessor", Shouldly.Case.Sensitive, "the checker sees the requester's reason");
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT details ->> 'reason' FROM audit.audit_event WHERE tenant_id = @t AND operation = 'RequestReopenClaim' AND target_id = @c ORDER BY occurred_at DESC LIMIT 1
            """, ("t", world.Tenant), ("c", claim.ToString()))).ShouldBe("Fresh evidence from the assessor");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND operation = 'RequestReopenClaim' AND target_id = @c",
            ("t", world.Tenant), ("c", claim.ToString()))).ShouldBe(1, "a refused request changes and audits nothing");

        // Exactly 500 characters is allowed: rejected first, then asked again with the longest reason.
        await world.Ok(await world.Checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/reject", new { reason = "Not enough" }, ifMatch: "\"1\""),
            HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        await world.Ok(await world.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/reopen", new { reason = new string('r', 500) }));
    }

    protected async Task AGrantTheRecordWillNotTake(string approvalType)
    {
        var @case = Cases[approvalType];
        @case.Refuse.ShouldNotBeNull($"{approvalType} has no change that makes its record refuse the approval");
        var world = await World.Create(fixture, _factory, @case);
        var waiting = await @case.Setup(world);
        await _factory.DrainOutbox();
        var approval = (await fixture.Database.ScalarAsOwner<Guid?>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", waiting.BusinessRefType), ("i", waiting.BusinessRefId))).ShouldNotBeNull();

        await @case.Refuse(world, waiting);
        var problems = new List<string>();
        if (await End(world, approval, Approved) is { } failed)
        {
            problems.Add(failed);
        }
        else
        {
            await _factory.DrainOutbox();
            Expect(problems, "approval status", await fixture.Database.ScalarAsOwner<string>("SELECT status FROM workflow.approval WHERE id = @a", ("a", approval)),
                "NOT_APPLIED");
            Expect(problems, "approval not applied by",
                await fixture.Database.ScalarAsOwner<string>("SELECT not_applied_by FROM workflow.approval WHERE id = @a", ("a", approval)) is { Length: > 0 } ? "a module" : null,
                "a module");
            Expect(problems, $"record after the refused approval", await waiting.State(), @case.WhenRefused);
            var parked = await fixture.Database.ScalarAsOwner<long>("""
                SELECT count(*) FROM integration.parked_delivery
                WHERE tenant_id = @t AND status = 'PARKED' AND prerequisite_code = 'APPROVAL_NOT_APPLIED' AND prerequisite_item LIKE '%' || @a
                """, ("t", world.Tenant), ("a", approval.ToString()));
            Expect(problems, "parked APPROVAL_NOT_APPLIED deliveries", parked.ToString(), "1");
            var followUps = await fixture.Database.ScalarAsOwner<long>("""
                SELECT count(*) FROM workflow.process_instance p JOIN workflow.task t ON t.tenant_id = p.tenant_id AND t.process_instance_id = p.id
                WHERE p.tenant_id = @t AND p.process_code = 'APPROVAL_FOLLOW_UP' AND p.business_ref_id = @r AND t.assignee_id = @m
                """, ("t", world.Tenant), ("r", waiting.BusinessRefId), ("m", world.MakerId));
            Expect(problems, "the requester's APPROVAL_FOLLOW_UP tasks", followUps.ToString(), "1");
        }

        problems.ShouldBeEmpty($"{approvalType} refused:{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }

    /// <summary>
    /// D-5, recovery: a refund that would not take its granted approval (its amount changed) is put right, an operator
    /// retries the parked delivery, and the refund takes the approval after all: the approval is APPROVED again, no longer
    /// marked not applied, and the delivery is resolved.
    /// </summary>
    protected async Task ARefusedGrantPutRight()
    {
        var @case = Cases[BillingApprovals.RefundApprovalType];
        var world = await World.Create(fixture, _factory, @case);
        var waiting = await @case.Setup(world);
        await _factory.DrainOutbox();
        var approval = (await fixture.Database.ScalarAsOwner<Guid?>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", waiting.BusinessRefType), ("i", waiting.BusinessRefId))).ShouldNotBeNull();

        await RefuseRefund(world, waiting);
        (await End(world, approval, Approved)).ShouldBeNull();
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<string>("SELECT status FROM workflow.approval WHERE id = @a", ("a", approval))).ShouldBe("NOT_APPLIED");
        (await waiting.State()).ShouldBe("Requested");
        var parked = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM integration.parked_delivery
            WHERE tenant_id = @t AND status = 'PARKED' AND prerequisite_code = 'APPROVAL_NOT_APPLIED' AND prerequisite_item LIKE '%' || @a
            """, ("t", world.Tenant), ("a", approval.ToString()));

        // DE-023: the approval names its parked delivery, so it can be retried from the approval (the requester's own reads attach it the same way).
        foreach (var (client, path) in new[] { (world.Checker, $"/api/v1/workflow/approvals/{approval}") })
        {
            var read = await client.GetAsync(path);
            read.StatusCode.ShouldBe(HttpStatusCode.OK, $"{path}: {await read.Content.ReadAsStringAsync()}");
            var outcome = (await read.Json()).GetProperty("parkedOutcome");
            outcome.GetProperty("parkedDeliveryId").GetGuid().ShouldBe(parked, path);
            outcome.GetProperty("code").GetString().ShouldBe("APPROVAL_NOT_APPLIED", path);
            outcome.GetProperty("consumer").GetString().ShouldNotBeNullOrEmpty(path);
        }

        // The record is put right (the amount the approval was for), and an operator retries the parked delivery.
        await fixture.Database.ExecuteAsOwner("UPDATE billing.refund_request SET amount = 25 WHERE tenant_id = @t AND id = @id", ("t", world.Tenant),
            ("id", waiting.BusinessRefId));
        await fixture.Database.UserWithPermissions(world.Tenant, $"operator-{world.Suffix}", IntegrationPermissions.DeadLetterRead, IntegrationPermissions.DeadLetterUpdate);
        var operatorClient = _factory.ClientFor(world.Tenant, $"operator-{world.Suffix}");
        var retry = await operatorClient.PostAsync($"/api/v1/integration/parked-deliveries/{parked}/retry", null);
        retry.StatusCode.ShouldBe(HttpStatusCode.Accepted, await retry.Content.ReadAsStringAsync());
        var pass = await _factory.Services.GetRequiredService<ParkingJob>().RunForTenant(world.Tenant, CancellationToken.None);
        pass.Resolved.ShouldBe(1);
        await _factory.DrainOutbox();

        (await fixture.Database.ScalarAsOwner<string>("SELECT status FROM integration.parked_delivery WHERE id = @p", ("p", parked))).ShouldBe("RESOLVED");
        (await fixture.Database.ScalarAsOwner<string>("SELECT status FROM workflow.approval WHERE id = @a", ("a", approval))).ShouldBe(Approved);
        (await fixture.Database.ScalarAsOwner<string?>("SELECT not_applied_by FROM workflow.approval WHERE id = @a", ("a", approval))).ShouldBeNull();
        (await waiting.State()).ShouldBe("Approved");
        (await (await world.Checker.GetAsync($"/api/v1/workflow/approvals/{approval}")).Json()).GetProperty("parkedOutcome").ValueKind
            .ShouldBe(JsonValueKind.Null, "resolved, nothing waits");
    }

    /// <summary>
    /// DE-024: a rejection the record would not take (parked APPROVAL_ENDING_NOT_APPLIED by its module) shows on the approval, in the list and by ID,
    /// though the approval itself reads Rejected; once the delivery is discarded nothing waits and the approval shows none. The parked row stands in for
    /// the module's refusal: which change makes a record refuse its ending differs by module, and the tests above prove none parks in the ordinary case.
    /// </summary>
    protected async Task ARejectionTheRecordWouldNotTake()
    {
        var @case = Cases[BillingApprovals.RefundApprovalType];
        var world = await World.Create(fixture, _factory, @case);
        var waiting = await @case.Setup(world);
        await _factory.DrainOutbox();
        var approval = (await fixture.Database.ScalarAsOwner<Guid?>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", waiting.BusinessRefType), ("i", waiting.BusinessRefId))).ShouldNotBeNull();
        (await End(world, approval, Rejected)).ShouldBeNull();
        await _factory.DrainOutbox();

        var parked = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO integration.parked_delivery (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, consumer, event_id, event_type,
                event_version, occurred_at, aggregate_type, aggregate_id, correlation_id, payload, status, ledger_owned, attempts, failures, escalation_level,
                prerequisite_code, prerequisite_item, parked_at)
            VALUES (@t, @id, 1, now(), 'seed', now(), 'seed', 'billing.RefundApprovalPolicy', gen_random_uuid(), 'workflow.ApprovalRejected', 1, now(), 'Approval', @a,
                gen_random_uuid(), '{}'::jsonb, 'PARKED', true, 1, 1, 0, 'APPROVAL_ENDING_NOT_APPLIED', @item, now())
            """, ("t", world.Tenant), ("id", parked), ("a", approval), ("item", $"{BillingApprovals.RefundApprovalType}:{approval}"));

        var view = await (await world.Checker.GetAsync($"/api/v1/workflow/approvals/{approval}")).Json();
        view.GetProperty("status").GetString().ShouldBe("Rejected");
        var outcome = view.GetProperty("parkedOutcome");
        (outcome.GetProperty("parkedDeliveryId").GetGuid(), outcome.GetProperty("code").GetString(), outcome.GetProperty("consumer").GetString())
            .ShouldBe((parked, "APPROVAL_ENDING_NOT_APPLIED", "billing.RefundApprovalPolicy"));
        var listed = await (await world.Checker.GetAsync($"/api/v1/workflow/approvals?businessRefId={waiting.BusinessRefId}")).Json();
        listed.GetProperty("items").EnumerateArray().Single(a => a.GetProperty("id").GetGuid() == approval).GetProperty("parkedOutcome")
            .GetProperty("parkedDeliveryId").GetGuid().ShouldBe(parked, "the list shows it too");

        await fixture.Database.ExecuteAsOwner("UPDATE integration.parked_delivery SET status = 'DISCARDED', discard_reason = 'test' WHERE tenant_id = @t AND id = @id",
            ("t", world.Tenant), ("id", parked));
        (await (await world.Checker.GetAsync($"/api/v1/workflow/approvals/{approval}")).Json()).GetProperty("parkedOutcome").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    /// <summary>
    /// DE-019, DE-020, DE-022: the waiting approval says how to open its record (subjectOperation, subjectPath), and that read,
    /// by the ID the approval carries, opens it for the maker or the checker: a record that names that ID.
    /// </summary>
    /// <summary>
    /// OQ-203 (Ade, 26 November 2026): the existing read of each record a read by ID opens, from that read's view (or the business ref ID), and another
    /// function that holds a like permission but not the record's screen, where there is one (HLT-008: the audit trail's reader is not the search log's).
    /// </summary>
    private static readonly Dictionary<string, (Func<Guid, JsonElement, string> Existing, string? OtherFunction)> ExistingReads = new(StringComparer.Ordinal)
    {
        ["BANK_ACCOUNT_VERIFICATION"] = ((_, v) => $"/api/v1/party/parties/{v.GetProperty("partyId").GetGuid()}/bank-accounts", "PARTIES"),
        [IdentityApprovals.ApprovalType] = ((_, v) => $"/api/v1/identity/users/{v.GetProperty("userId").GetGuid()}", "IDENTITY_ROLE_ASSIGNMENTS"),
        [IdentityApprovals.SubjectLinkApprovalType] = ((_, v) => $"/api/v1/identity/users/{v.GetProperty("userId").GetGuid()}/subject-link", null),
        [FinanceApprovals.ReopenApprovalType] = ((_, v) => $"/api/v1/finance/periods/{v.GetProperty("periodCode").GetString()}", null),
        [ProductApprovals.ApprovalType] = ((_, v) => $"/api/v1/product-factory/products/{v.GetProperty("productCode").GetString()}/versions", null),
        [$"{DocumentApprovals.LegalHoldReleaseType}/{DocumentApprovals.LegalHoldBusinessRefType}"] =
            ((_, v) => $"/api/v1/documents/documents/{v.GetProperty("documentId").GetGuid()}", null),
        [$"{PartyApprovals.LegalHoldReleaseType}/{PartyApprovals.SearchLogHoldBusinessRefType}"] = ((_, _) => "/api/v1/party/search-log/holds", "AUDIT_TRAIL"),
    };

    /// <summary>
    /// OQ-203 item 4 (Ade, 26 November 2026): a record's read by ID (the approval's subjectPath) has exactly the guard of its record's existing read. For
    /// a caller in another tenant with the same permissions, it is 404 and the existing read doesn't show the record either; for a caller with a
    /// product-scoped role, it answers as the existing read does (these records are not product-scoped: both show it); for a caller without the record's
    /// screen function (none at all, or a function with a like permission), both are refused alike (403 FUNCTION_NOT_GRANTED, as the existing read is). No
    /// refusal names anything the record holds.
    /// </summary>
    protected async Task ItsRecordById_IsGuardedAsItsExistingRead(string approvalType)
    {
        var @case = Cases[approvalType];
        var world = await World.Create(fixture, _factory, @case);
        var waiting = await @case.Setup(world);
        await _factory.DrainOutbox();
        var approval = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", world.Tenant), ("r", waiting.BusinessRefType), ("i", waiting.BusinessRefId));
        var path = (await (await world.Checker.GetAsync($"/api/v1/workflow/approvals/{approval}")).Json()).GetProperty("subjectPath").GetString()!;
        var opened = await world.Maker.GetAsync(path);
        opened.StatusCode.ShouldBe(HttpStatusCode.OK, $"{path}: {await opened.Content.ReadAsStringAsync()}");
        var view = await opened.Json();
        var (existingOf, otherFunction) = ExistingReads[approvalType];
        var existing = existingOf(waiting.BusinessRefId, view);
        var id = waiting.BusinessRefId.ToString();
        var held = PersonalValues(view);

        async Task<(HttpStatusCode Status, string? Code, bool Shows)> Read(HttpClient client, string url)
        {
            var response = await client.GetAsync(url);
            var body = await response.Content.ReadAsStringAsync();
            if (response.StatusCode != HttpStatusCode.OK)
            {
                held.Where(v => body.Contains(v, StringComparison.Ordinal)).ShouldBeEmpty($"{url} refused with what the record holds: {body}");
            }

            return (response.StatusCode, response.StatusCode == HttpStatusCode.OK ? null : JsonDocument.Parse(body).RootElement.TryGetProperty("code", out var c) ? c.GetString() : null,
                response.StatusCode == HttpStatusCode.OK && body.Contains(id, StringComparison.OrdinalIgnoreCase));
        }

        (await Read(world.Maker, existing)).Shows.ShouldBeTrue($"the existing read {existing} shows the record to its maker");

        // Another tenant, the same permissions: not found, and the existing read doesn't show it.
        var otherTenant = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(otherTenant, "OQ" + world.Suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(otherTenant, $"other-{world.Suffix}", @case.Permissions.CheckerSide());
        var stranger = _factory.ClientFor(otherTenant, $"other-{world.Suffix}");
        (await Read(stranger, path)).Status.ShouldBe(HttpStatusCode.NotFound, "another tenant's record is not found");
        (await Read(stranger, existing)).Shows.ShouldBeFalse("nor does the existing read show it");

        // A product-scoped role: as the existing read answers.
        var scopedId = await fixture.Database.UserWithPermissions(world.Tenant, $"scoped-{world.Suffix}", @case.Permissions.CheckerSide());
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['OQ203-NONE'] WHERE user_id = @u", ("u", scopedId));
        var scoped = _factory.ClientFor(world.Tenant, $"scoped-{world.Suffix}");
        var (scopedStatus, _, scopedShows) = await Read(scoped, path);
        (scopedStatus == HttpStatusCode.OK).ShouldBe((await Read(scoped, existing)).Shows, $"a product-scoped caller: {path} answered {scopedStatus}");
        if (scopedStatus != HttpStatusCode.OK)
        {
            scopedStatus.ShouldBe(HttpStatusCode.NotFound, "out of scope is not found");
        }
        else
        {
            scopedShows.ShouldBeTrue();
        }

        // Without the record's screen function: refused alike.
        await fixture.Database.UserWithPermissions(world.Tenant, $"none-{world.Suffix}");
        var nobody = _factory.ClientFor(world.Tenant, $"none-{world.Suffix}");
        var refusedRead = await Read(nobody, path);
        (refusedRead.Status, refusedRead.Code).ShouldBe(((await Read(nobody, existing)).Status, (await Read(nobody, existing)).Code), "no function: as the existing read");
        (refusedRead.Status, refusedRead.Code).ShouldBe((HttpStatusCode.Forbidden, "FUNCTION_NOT_GRANTED"));
        if (otherFunction is not null)
        {
            await fixture.Database.UserWithFunctions(world.Tenant, $"like-{world.Suffix}", otherFunction);
            var like = _factory.ClientFor(world.Tenant, $"like-{world.Suffix}");
            var likeRead = await Read(like, path);
            var likeExisting = await Read(like, existing);
            (likeRead.Status, likeRead.Code).ShouldBe((likeExisting.Status, likeExisting.Code), $"{otherFunction} alone: as the existing read");
            (likeRead.Status, likeRead.Code).ShouldBe((HttpStatusCode.Forbidden, "FUNCTION_NOT_GRANTED"), $"{otherFunction} alone");
        }
    }

    /// <summary>The record's own text values a refusal must never repeat (names, numbers, reasons); not its IDs, codes or statuses.</summary>
    private static List<string> PersonalValues(JsonElement view)
    {
        var values = new List<string>();
        void Walk(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var p in e.EnumerateObject())
                    {
                        Walk(p.Value);
                    }

                    break;
                case JsonValueKind.Array:
                    foreach (var i in e.EnumerateArray())
                    {
                        Walk(i);
                    }

                    break;
                case JsonValueKind.String when e.GetString() is { Length: >= 6 } s && !Guid.TryParse(s, out _) && !DateTimeOffset.TryParse(s, out _)
                    && !System.Text.RegularExpressions.Regex.IsMatch(s, "^[A-Z0-9_\\-]+$"):
                    values.Add(s);
                    break;
            }
        }

        Walk(view);
        return values;
    }

    private static async Task<IReadOnlyList<string>> OpensItsRecord(World world, Guid approval, Waiting waiting)
    {
        var view = await (await world.Checker.GetAsync($"/api/v1/workflow/approvals/{approval}")).Json();
        var operation = view.GetProperty("subjectOperation");
        var path = view.GetProperty("subjectPath");
        if (operation.ValueKind != JsonValueKind.String || path.ValueKind != JsonValueKind.String)
        {
            return [$"the approval names no read of its record (subjectOperation {operation.ValueKind}, subjectPath {path.ValueKind})"];
        }

        var statuses = new List<string>();
        foreach (var client in new[] { world.Maker, world.Checker })
        {
            var read = await client.GetAsync(path.GetString());
            var body = await read.Content.ReadAsStringAsync();
            if (read.StatusCode == HttpStatusCode.OK)
            {
                return body.Contains(waiting.BusinessRefId.ToString(), StringComparison.OrdinalIgnoreCase) || !path.GetString()!.Contains(waiting.BusinessRefId.ToString())
                    ? []
                    : [$"{operation.GetString()} at {path.GetString()} returned a record that does not name {waiting.BusinessRefId}"];
            }

            statuses.Add(read.StatusCode.ToString());
        }

        return [$"{operation.GetString()} at {path.GetString()} did not open the record for the maker or the checker ({string.Join(", ", statuses)})"];
    }

    private async Task<string?> End(World world, Guid approval, string ending)
    {
        if (ending == Expired)
        {
            await fixture.Database.ExecuteAsOwner("UPDATE workflow.approval SET expires_at = now() - interval '1 minute' WHERE id = @id", ("id", approval));
            await _factory.Services.GetRequiredService<WorkflowJobs>().Run(CancellationToken.None);
            return null;
        }

        var read = await world.Checker.GetAsync($"/api/v1/workflow/approvals/{approval}");
        if (read.StatusCode != HttpStatusCode.OK)
        {
            return $"reading the approval returned {read.StatusCode}: {await read.Content.ReadAsStringAsync()}";
        }

        var ifMatch = $"\"{(await read.Json()).GetProperty("rowVersion").GetInt64()}\"";
        var response = ending switch
        {
            Approved => await world.Checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: ifMatch),
            Rejected => await world.Checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/reject", new { reason = RejectReason }, ifMatch: ifMatch),
            _ => await world.Maker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/withdraw", new { reason = WithdrawReason }, ifMatch: ifMatch),
        };
        return response.StatusCode == HttpStatusCode.NoContent ? null : $"{ending} returned {response.StatusCode}: {await response.Content.ReadAsStringAsync()}";
    }

    /// <summary>The record's own view shows how its approval ended (OQ-113): every record an approval is about has latestRejection.</summary>
    private static Task LatestRejection(List<string> problems, World world, JsonElement view, string approvalType, string ending)
    {
        if (!view.TryGetProperty("latestRejection", out var latest))
        {
            problems.Add("the record's view has no latestRejection (OQ-113)");
            return Task.CompletedTask;
        }

        if (latest.ValueKind != JsonValueKind.Object)
        {
            problems.Add($"latestRejection is {latest.ValueKind}");
            return Task.CompletedTask;
        }

        Expect(problems, "latestRejection.ending", latest.GetProperty("ending").GetString(), ending);
        Expect(problems, "latestRejection.approvalType", latest.GetProperty("approvalType").GetString(), approvalType);
        var by = latest.GetProperty("by");
        Expect(problems, "latestRejection.by", by.ValueKind == JsonValueKind.Null ? null : by.GetGuid().ToString(), ending == Rejected ? world.CheckerId.ToString() : null);
        var reason = latest.GetProperty("reason").GetString();
        if (ending == Expired ? string.IsNullOrWhiteSpace(reason) : reason != (ending == Rejected ? RejectReason : WithdrawReason))
        {
            problems.Add($"latestRejection.reason is '{reason}'");
        }

        return Task.CompletedTask;
    }

    private static void Expect(List<string> problems, string what, string? actual, params string?[] expected)
    {
        if (!expected.Contains(actual))
        {
            problems.Add($"{what}: expected {string.Join(" or ", expected.Select(e => e ?? "null"))}, was {actual ?? "null"}");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------
    // The cases: how each approval type's record is made to wait, how its state is read, and the guide's expected states.
    // ------------------------------------------------------------------------------------------------------------------

    /// <param name="Setup">Makes the record wait for an approval of the type; returns what the approval is about and how to read the record.</param>
    /// <param name="WhileWaiting">The record's state while the approval waits.</param>
    /// <param name="WhenApproved">Its state once approved (and any follow-on state the module reaches by itself).</param>
    /// <param name="WhenNotApproved">Its state once rejected, expired or withdrawn.</param>
    /// <param name="Operator">The record is the platform operator's (a first tenant administrator).</param>
    /// <param name="Refuse">Changes the waiting record, as a user or the module could after it was submitted, so that it will not take the approval (D-5).</param>
    /// <param name="WhenRefused">Its state once the approval is granted after that change: as the change left it.</param>
    /// <param name="ApprovalType">The approval type, when the row's key is not it: one type used for two records (LEGAL_HOLD_RELEASE, OQ-111) has a row per record.</param>
    private sealed record Case(string[] Permissions, string[] AuthorityTypes, Func<World, Task<Waiting>> Setup, string WhileWaiting, string[] WhenApproved,
        string WhenNotApproved, bool Operator = false, Func<World, Waiting, Task>? Refuse = null, string? WhenRefused = null, string? ApprovalType = null);

    /// <param name="State">The record's state, as a short text compared with the case's expected states.</param>
    /// <param name="View">The record's own view, for latestRejection.</param>
    /// <param name="After">Further checks after the ending, returning any problems.</param>
    private sealed record Waiting(string BusinessRefType, Guid BusinessRefId, Func<Task<string>> State, Func<Task<JsonElement>>? View = null,
        Func<string, Task<IReadOnlyList<string>>>? After = null);

    private static readonly string[] Approving = [WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove];

    private static readonly string[] StaticPermissionSet =
    [
        StaticDataPermissions.Read, StaticDataPermissions.Create, StaticDataPermissions.Update, StaticDataPermissions.Approve,
        StaticDataGovernancePermissions.ChangeRequestRead, WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove,
    ];

    // Built on first use: the permission sets further down are static fields initialised in textual order.
    private static readonly Lazy<Dictionary<string, Case>> AllCases = new(BuildCases);

    private static Dictionary<string, Case> Cases => AllCases.Value;

    private static Dictionary<string, Case> BuildCases() => new()
    {
        [GeneralApprovals.SettlementApprovalType] = new(GeneralPermissionSet, [GeneralApprovals.SettlementApprovalType, "BANK_ACCOUNT_VERIFICATION"], GeneralSettlement,
            "UnderAssessment|settlement pending", ["Approved"], "UnderAssessment|no settlement", Refuse: RefuseGeneralSettlement,
            WhenRefused: "UnderAssessment|settlement pending"),
        // CLM-011: a declined claim's reopen; it stays declined while it waits, and only a grant reopens it.
        [GeneralApprovals.ReopenApprovalType] = new(GeneralPermissionSet, [GeneralApprovals.ReopenApprovalType], GeneralClaimReopen,
            "Declined|reopen pending", ["Reopened|no reopen"], "Declined|no reopen", Refuse: RefuseGeneralClaimReopen, WhenRefused: "Declined|no reopen"),
        [LifeApprovals.ClaimApprovalType] = new(LifePermissionSet, [PaymentApprovals.PayoutApprovalType, "BANK_ACCOUNT_VERIFICATION"], LifeClaim,
            "InAssessment|approval pending|payees 1", ["Approved|payees 1"], "InAssessment|payees 0", Refuse: RefuseLifeClaim,
            WhenRefused: "InAssessment|approval pending|payees 1"),
        [LifeApprovals.UnderwritingApprovalType] = new(LifePermissionSet, [LifeApprovals.UnderwritingApprovalType], LifeUnderwriting,
            "InAssessment|decision pending", ["Decided"], "InAssessment", Refuse: RefuseLifeUnderwriting, WhenRefused: "InAssessment|decision pending"),
        [GeneralApprovals.EndorsementApprovalType] = new(GeneralPermissionSet, [GeneralApprovals.EndorsementApprovalType], GeneralEndorsement,
            "PendingApproval", ["Approved", "Applied"], "Rejected", Refuse: RefuseGeneralEndorsement, WhenRefused: "PendingApproval"),
        [ClaimsApprovals.InstructionApprovalType] = new(MoneyPermissionSet, [ClaimsApprovals.InstructionApprovalType, "BANK_ACCOUNT_VERIFICATION"], ClaimPayment,
            "PendingApproval", ["Approved"], "Rejected", Refuse: RefuseClaimPayment, WhenRefused: "PendingApproval"),
        [BillingApprovals.RefundApprovalType] = new(MoneyPermissionSet, [BillingApprovals.RefundApprovalType, "BANK_ACCOUNT_VERIFICATION"], Refund,
            "Requested", ["Approved"], "Rejected", Refuse: RefuseRefund, WhenRefused: "Requested"),
        // DE-008: a refund whose payout failed, paid again on a PAYOUT_RETRY; not granted, it stays PaymentFailed with the request cleared.
        [$"{PaymentApprovals.PayoutRetryApprovalType}/{BillingApprovals.RefundBusinessRefType}"] = new([.. MoneyPermissionSet, BillingPermissions.RefundRetryPayout],
            [PaymentApprovals.PayoutRetryApprovalType, BillingApprovals.RefundApprovalType, "BANK_ACCOUNT_VERIFICATION"], RefundPayoutRetry,
            "PaymentFailed|retry pending|attempt 1", ["Approved|no retry|attempt 2"], "PaymentFailed|no retry|attempt 1", Refuse: RefuseRefundPayoutRetry,
            WhenRefused: "PaymentFailed|retry pending|attempt 1", ApprovalType: PaymentApprovals.PayoutRetryApprovalType),
        // DE-010: a credit note whose reason requires approval; not granted, its request is cleared and nothing is credited.
        [BillingApprovals.CreditNoteApprovalType] = new(MoneyPermissionSet, [BillingApprovals.CreditNoteApprovalType], CreditNoteRequest,
            "Pending|credited 0", ["Issued|credited 30"], "Rejected|credited 0", Refuse: RefuseCreditNoteRequest, WhenRefused: "Pending|credited 0"),
        [DistributionApprovals.StatementApprovalType] = new(CommissionPermissionSet, [DistributionApprovals.StatementApprovalType, "BANK_ACCOUNT_VERIFICATION"],
            CommissionStatement, "Draft|approval pending", ["Approved"], "Draft", Refuse: RefuseCommissionStatement, WhenRefused: "Draft|approval pending"),
        [FinanceApprovals.ReopenApprovalType] = new([FinancePermissions.PeriodRead, FinancePermissions.PeriodUpdate, .. Approving], [FinanceApprovals.ReopenApprovalType],
            PeriodReopen, "SoftClose|reopen requested", ["Open"], "SoftClose", Refuse: RefusePeriodReopen, WhenRefused: "SoftClose"),
        [ProductApprovals.ApprovalType] = new(ProductPermissionSet, [ProductApprovals.ApprovalType], ProductPublication, "Submitted", ["Approved", "Published"], "Draft",
            Refuse: RefuseProductPublication, WhenRefused: "Draft"),
        ["STATIC_DATA_T1"] = new(StaticPermissionSet, ["STATIC_DATA_T1"], w => StaticDataChange(w, tier1: true),
            "version SUBMITTED|change PENDING_APPROVAL", ["version APPROVED|change APPROVED"], "version DRAFT|change REJECTED", Refuse: RefuseStaticDataChange,
            WhenRefused: "version SUBMITTED|change REJECTED"),
        ["STATIC_DATA_T2"] = new(StaticPermissionSet, ["STATIC_DATA_T2"], w => StaticDataChange(w, tier1: false),
            "version SUBMITTED|change PENDING_APPROVAL", ["version APPROVED|change APPROVED"], "version DRAFT|change REJECTED", Refuse: RefuseStaticDataChange,
            WhenRefused: "version SUBMITTED|change REJECTED"),
        [IdentityApprovals.ApprovalType] = new([IdentityPermissions.UserRead, IdentityPermissions.UserCreate, IdentityPermissions.UserUpdate, .. Approving],
            [IdentityApprovals.ApprovalType], PrivilegedRole, "PendingApproval", ["Active"], "Rejected", Refuse: RefusePrivilegedRole, WhenRefused: "Revoked"),
        [IdentityApprovals.SubjectLinkApprovalType] = new([IdentityPermissions.UserRead, IdentityPermissions.UserUpdate, PartyPermissions.PartyCreate, .. Approving],
            [IdentityApprovals.SubjectLinkApprovalType], SubjectLink, "PENDING", ["ACTIVE"], "REJECTED", Refuse: RefuseSubjectLink, WhenRefused: "ENDED"),
        [IdentityApprovals.TenantAdministratorApprovalType] = new(
            [TenancyPermissions.Read, TenancyPermissions.Create, TenancyPermissions.Update, IdentityPermissions.UserRead, IdentityPermissions.UserCreate, .. Approving],
            [IdentityApprovals.TenantAdministratorApprovalType], TenantAdministrator, "PendingApproval", ["Provisioned"], "Rejected", Operator: true,
            Refuse: RefuseTenantAdministrator, WhenRefused: "NotApplied"),
        [PartyApprovals.MatchResolutionType] = new([PartyPermissions.PartyCreate, PartyPermissions.PartyRead, PartyPermissions.PartyUpdate, PartyPermissions.MatchResolve, .. Approving],
            [PartyApprovals.MatchResolutionType], PartyMatch, "PROPOSED", ["LINKED"], "PENDING_REVIEW", Refuse: RefusePartyMatch, WhenRefused: "PROPOSED"),
        ["BANK_ACCOUNT_VERIFICATION"] = new(
            [PartyPermissions.PartyCreate, PartyPermissions.PartyRead, PartyPermissions.BankAccountCreate, PartyPermissions.BankAccountRead, PartyPermissions.BankAccountVerify,
             .. Approving],
            ["BANK_ACCOUNT_VERIFICATION"], BankAccount, "new PENDING_VERIFICATION|previous ACTIVE", ["new ACTIVE|previous SUPERSEDED"], "new REJECTED|previous ACTIVE",
            Refuse: RefuseBankAccount, WhenRefused: "new PENDING_VERIFICATION|previous ACTIVE"),
        [HealthApprovals.RunApprovalType] = new(HealthPermissionSet, [HealthApprovals.RunApprovalType, "BANK_ACCOUNT_VERIFICATION"], ProviderPaymentRun,
            "Calculated", ["Approved"], "Rejected", Refuse: RefuseProviderPaymentRun, WhenRefused: "Calculated"),
        [PaymentApprovals.PayoutApprovalType] = new(MoneyPermissionSet, [PaymentApprovals.PayoutApprovalType, BillingApprovals.RefundApprovalType, "BANK_ACCOUNT_VERIFICATION"],
            PayoutBatch, "Built", ["Approved"], "Rejected", Refuse: RefusePayoutBatch, WhenRefused: "Rejected"),
        [PaymentApprovals.UnknownResolutionApprovalType] = new(MoneyPermissionSet, [PaymentApprovals.UnknownResolutionApprovalType, "BANK_ACCOUNT_VERIFICATION"], UnknownPaymentResolution,
            "Unknown|requested", ["Succeeded|none"], "Unknown|none", Refuse: RefuseUnknownPaymentResolution, WhenRefused: "Unknown|requested"),
        // PAY-006 (OQ-233): a payment's reversal; granted, the payment and its allocations are reversed, the invoice reopens and its receipt is reversed.
        [PaymentApprovals.ReversalApprovalType] = new(MoneyPermissionSet, [PaymentApprovals.ReversalApprovalType, "BANK_ACCOUNT_VERIFICATION"], PaymentReversal,
            "Succeeded|requested|receipts 1", ["Reversed|none|receipts 2"], "Succeeded|none|receipts 1", Refuse: RefusePaymentReversal,
            WhenRefused: "Succeeded|requested|receipts 1"),
        [$"{DocumentApprovals.LegalHoldReleaseType}/{DocumentApprovals.LegalHoldBusinessRefType}"] = new(
            [DocumentPermissions.DocumentCreate, DocumentPermissions.DocumentRead, DocumentPermissions.LegalHoldManage, .. Approving],
            [DocumentApprovals.LegalHoldReleaseType], DocumentLegalHold, "held|release pending", ["released"], "held", Refuse: RefuseLegalHoldRelease,
            WhenRefused: "held", ApprovalType: DocumentApprovals.LegalHoldReleaseType),
        [$"{DocumentApprovals.LegalHoldReleaseType}/{DocumentApprovals.RecordHoldBusinessRefType}"] = new(
            [DocumentPermissions.LegalHoldManage, DocumentPermissions.LegalHoldRead, .. Approving],
            [DocumentApprovals.LegalHoldReleaseType], RecordLegalHold, "held|release pending", ["released"], "held", Refuse: RefuseLegalHoldRelease,
            WhenRefused: "held", ApprovalType: DocumentApprovals.LegalHoldReleaseType),
        [$"{PartyApprovals.LegalHoldReleaseType}/{PartyApprovals.SearchLogHoldBusinessRefType}"] = new(
            [PartyPermissions.SearchLogHold, Insys.Audit.Contracts.AuditPermissions.Read, .. Approving],
            [PartyApprovals.LegalHoldReleaseType], SearchLogHold, "held|release pending", ["released"], "held", Refuse: RefuseLegalHoldRelease,
            WhenRefused: "held", ApprovalType: PartyApprovals.LegalHoldReleaseType),
    };

    /// <summary>A tenant of its own for one row, with a maker and a checker (another user, holding authority for the case's types).</summary>
    private sealed class World
    {
        public Guid Tenant { get; private init; }

        public string Code { get; private init; } = "";

        public required TestDatabase Db { get; init; }

        public required InsysApiFactory Factory { get; init; }

        public HttpClient Maker { get; private set; } = null!;

        public HttpClient Checker { get; private set; } = null!;

        public Guid MakerId { get; private set; }

        public Guid CheckerId { get; private set; }

        public string MakerRole { get; private set; } = "";

        public string ApproverRole { get; private set; } = "";

        public string Suffix { get; private init; } = "";

        public static async Task<World> Create(DatabaseFixture fixture, InsysApiFactory factory, Case @case)
        {
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var tenant = @case.Operator ? DatabaseFixture.Operator : Guid.CreateVersion7();
            var world = new World { Db = fixture.Database, Factory = factory, Tenant = tenant, Code = "AE" + suffix.ToUpperInvariant(), Suffix = suffix };
            if (!@case.Operator)
            {
                await world.Db.SeedTenant(tenant, world.Code);
            }

            // The platform's segregation-of-duties baseline (OQ-197): the maker drafts, builds and adds; the checker releases and verifies.
            world.MakerId = await world.Db.UserWithPermissions(tenant, $"maker-{suffix}", @case.Permissions.MakerSide());
            world.CheckerId = await world.Db.UserWithPermissions(tenant, $"checker-{suffix}", @case.Permissions.CheckerSide());
            world.MakerRole = await world.Db.RoleWithPermissions(tenant);
            await world.Db.AssignRole(tenant, world.MakerId, world.MakerRole);
            world.ApproverRole = await world.Db.RoleWithPermissions(tenant);
            await world.Db.AssignRole(tenant, world.CheckerId, world.ApproverRole);
            foreach (var type in @case.AuthorityTypes)
            {
                await world.Seed("workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", $"AUTH-{type}-{suffix}", ("role_code", world.ApproverRole),
                    ("transaction_type", type), ("limit_value", 100_000_000m), ("delegation_allowed", false));
            }

            world.Maker = factory.ClientFor(tenant, $"maker-{suffix}");
            world.Checker = factory.ClientFor(tenant, $"checker-{suffix}");
            return world;
        }

        public Task Seed(string table, string status, string code, params (string Column, object Value)[] fields) =>
            Db.SeedStatic(Tenant, table, status, code, From, fields);

        public async Task<Guid> Created(string url, object body)
        {
            var response = await Maker.Send(HttpMethod.Post, url, body, idempotent: true);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, $"{url}: {await response.Content.ReadAsStringAsync()}");
            return (await response.Json()).GetProperty("id").GetGuid();
        }

        public async Task<JsonElement> Get(string url, HttpClient? client = null)
        {
            var response = await (client ?? Maker).GetAsync(url);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{url}: {await response.Content.ReadAsStringAsync()}");
            return await response.Json();
        }

        public async Task Ok(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK) =>
            response.StatusCode.ShouldBe(expected, $"{response.RequestMessage?.RequestUri}: {await response.Content.ReadAsStringAsync()}");

        /// <summary>The checker approves another approval the setup needs on the way (a refund before its payout batch).</summary>
        public async Task ApproveOnTheWay(string businessRefType, Guid businessRefId)
        {
            await Factory.DrainOutbox();
            var approval = await Db.ScalarAsOwner<Guid>("""
                SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
                """, ("t", Tenant), ("r", businessRefType), ("i", businessRefId));
            await Ok(await Checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\""), HttpStatusCode.NoContent);
            await Factory.DrainOutbox();
        }

        public async Task Locale() =>
            await Seed("tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", ("tenant", Code), ("base_currency", "ZAR"), ("languages", new[] { "en" }),
                ("default_language", "en"), ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));

        /// <summary>Finance: accounts, posting rules and the months given opened.</summary>
        public async Task Finance(params int[] monthsBack)
        {
            foreach (var account in new[] { "1100", "1200", "2100", "2200", "4000", "5000", "6000" })
            {
                await Seed("finance.mst_chart_of_accounts", "ACTIVE", $"ACC-{account}", ("account_code", account), ("name", account), ("type", "ASSET"),
                    ("gl_account", "GL" + account), ("status", "ACTIVE"));
            }

            foreach (var (rule, type, debit, credit) in new[]
                     {
                         ("PR-PREM", TransactionTypes.PremiumDue, "1100", "4000"), ("PR-RECEIPT", TransactionTypes.PaymentReceived, "1200", "1100"),
                         ("PR-CREDIT", TransactionTypes.PremiumCredited, "4000", "1100"), ("PR-CLM-UP", TransactionTypes.ClaimReserveIncrease, "5000", "2100"),
                         ("PR-CLM-PAID", TransactionTypes.ClaimPaid, "2100", "1200"), ("PR-REFUND", TransactionTypes.RefundPaid, "2100", "1200"),
                         ("PR-REVERSED", TransactionTypes.PaymentReversed, "1100", "1200"),
                     })
            {
                await Seed("finance.cfg_posting_rules", "EFFECTIVE", rule, ("rule_code", rule), ("transaction_type", type), ("debit_account", debit), ("credit_account", credit));
            }

            var month = new DateOnly(Today.Year, Today.Month, 1);
            foreach (var back in monthsBack.OrderByDescending(m => m))
            {
                var period = month.AddMonths(-back);
                await Seed("finance.cfg_accounting_calendar_and_periods", "EFFECTIVE", $"CAL-{period:yyyy-MM}", ("period_code", $"{period:yyyy-MM}"), ("start_date", period),
                    ("end_date", period.AddMonths(1).AddDays(-1)));
                await Ok(await Maker.PostAsync($"/api/v1/finance/periods/{period:yyyy-MM}/open", null));
            }
        }

        /// <summary>Billing and Payments: monthly debit orders and EFT payouts through the simulator provider.</summary>
        public async Task Money()
        {
            await Seed("billing.ref_billing_frequencies", "ACTIVE", "MONTHLY", ("label", "Monthly"), ("periods_per_year", 12));
            await Seed("billing.ref_collection_methods", "ACTIVE", "DEBIT_ORDER", ("method_code", "DEBIT_ORDER"), ("payment_method", "DEBIT_ORDER"),
                ("lead_time", TimeSpan.FromDays(2)));
            await Seed("billing.ref_adjustment_and_reversal_reason_codes", "ACTIVE", "OVERPAID", ("label", "Overpaid"), ("requires_approval", false),
                ("accounting_impact", "REFUND"));
            await Seed("billing.ref_adjustment_and_reversal_reason_codes", "ACTIVE", "INS_REQUEST", ("label", "Cancelled at the insured's request"),
                ("requires_approval", false), ("accounting_impact", "CREDIT"));
            await Seed("payment.ref_payment_methods", "ACTIVE", "DEBIT_ORDER", ("method_code", "DEBIT_ORDER"), ("direction", "COLLECT"), ("currencies", new[] { "ZAR" }),
                ("countries", new[] { "ZA" }));
            await Seed("payment.ref_payment_methods", "ACTIVE", "EFT", ("method_code", "EFT"), ("direction", "PAY"), ("currencies", new[] { "ZAR" }), ("countries", new[] { "ZA" }));
            await Seed("payment.mst_payment_provider_and_bank_register", "ACTIVE", "SIMULATOR", ("provider_code", "SIMULATOR"), ("type", "PAYMENT_GATEWAY"),
                ("supported_methods", new[] { "DEBIT_ORDER", "EFT" }), ("credential_ref", "vault:simulator"));
            foreach (var (status, platform) in new[] { ("PAID", "SUCCEEDED"), ("BOUNCED", "FAILED") })
            {
                await Seed("payment.ref_payment_status_mappings", "ACTIVE", $"SIM-{status}", ("provider_code", "SIMULATOR"), ("provider_status", status),
                    ("platform_status", platform), ("final", true));
            }

            await Seed("claims.ref_reserve_types", "ACTIVE", "INDEMNITY", ("category", "INDEMNITY"), ("posting_rule", "PR-CLM-UP"));
        }

        /// <summary>A payee registered and its bank account verified through Workflow (the checker holds BANK_ACCOUNT_VERIFICATION authority).</summary>
        public async Task<(Guid Party, Guid Account)> Payee(string surname, string number)
        {
            var party = await Maker.RegisterPerson(surname);
            return (party, await Maker.AddVerifiedBankAccount(Checker, Factory, party, number));
        }
    }

    // ---- Party, Identity, Static Data -------------------------------------------------------------------------------------

    private static async Task<Waiting> BankAccount(World w)
    {
        var (party, previous) = await w.Payee("Account", "62000111222");
        var added = await w.Maker.Send(HttpMethod.Post, $"/api/v1/party/parties/{party}/bank-accounts", new
        {
            accountNumber = "62000333444", bankCode = "632005", accountHolderName = "Holder", accountType = "CURRENT", currency = "ZAR",
        }, idempotent: true);
        await w.Ok(added, HttpStatusCode.Created);
        var account = (await added.Json()).GetProperty("id").GetGuid();

        async Task<string> State()
        {
            var accounts = (await w.Get($"/api/v1/party/parties/{party}/bank-accounts")).EnumerateArray().ToList();
            string StatusOf(Guid id) => accounts.Single(a => a.GetProperty("id").GetGuid() == id).GetProperty("status").GetString()!;
            return $"new {StatusOf(account)}|previous {StatusOf(previous)}";
        }

        return new(PartyApprovals.BankAccountBusinessRefType, account, State);
    }

    /// <summary>
    /// No API changes an account once it waits for verification (another account withdraws its approval instead), so an
    /// owner update stands for one changed since it was submitted: its number's hash, which the approval's subject binds.
    /// </summary>
    private static Task RefuseBankAccount(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE party.bank_account SET account_number_hash = repeat('f', 64) WHERE tenant_id = @t AND id = @a",
            ("t", w.Tenant), ("a", waiting.BusinessRefId));

    private static async Task<Waiting> PartyMatch(World w)
    {
        var known = await w.Maker.RegisterPerson("Known");
        var broker = await w.Db.UserWithPermissions(w.Tenant, $"broker-{w.Suffix}", PartyPermissions.PartyCreate);
        await w.Db.ExecuteAsOwner("""
            INSERT INTO iam.user_subject_link (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, user_id, kind, party_id, intermediary_code,
                                               status, requested_by, decided_by, decided_at)
            VALUES (@t, gen_random_uuid(), 1, now(), 'seed', now(), 'seed', @u, 'INTERMEDIARY', NULL, 'BRK-A', 'ACTIVE', gen_random_uuid(), gen_random_uuid(), now())
            """, ("t", w.Tenant), ("u", broker));
        await w.Seed("commission.mst_intermediary_register", "ACTIVE", "BRK-A", ("intermediary_code", "BRK-A"), ("type", "BROKER"), ("legal_name", "BRK-A"),
            ("licence_numbers", JsonSerializer.SerializeToElement(new[] { "FSP-1" })), ("status", "ACTIVE"), ("hierarchy_node", "NODE-BRK-A"));
        await w.Seed("channel.cfg_channel_definitions", "EFFECTIVE", "CH-BRK", ("channel_code", "BRK"), ("audience", "BROKER"), ("name", "Broker portal"),
            ("client_ids", new[] { "broker-portal" }));
        await w.Seed("channel.cfg_channel_definitions", "EFFECTIVE", "CH-STF", ("channel_code", "STF"), ("audience", "STAFF"), ("name", "Back office"),
            ("client_ids", new[] { "insys-web" }));

        var portal = w.Factory.ClientFor(w.Tenant, $"broker-{w.Suffix}", "broker-portal", multiFactor: true);
        var registered = await portal.Send(HttpMethod.Post, "/api/v1/portal/party/parties",
            new { individual = new { firstNames = "Test", surname = "Known", birthDate = "1985-06-15", nationality = "ZA" } }, idempotent: true);
        await w.Ok(registered, HttpStatusCode.Accepted);
        var registration = (await registered.Json()).GetProperty("id").GetGuid();
        await w.Factory.DrainOutbox();
        var reviewed = await w.Get($"/api/v1/party/parties/{registration}");
        reviewed.GetProperty("review").GetProperty("matchedPartyId").GetGuid().ShouldBe(known);
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/party/parties/{registration}/match-resolution", new { resolution = "LINK" },
            ifMatch: $"\"{reviewed.GetProperty("rowVersion").GetInt64()}\""), HttpStatusCode.NoContent);

        return new(PartyApprovals.MatchBusinessRefType, registration,
            async () => (await w.Get($"/api/v1/party/parties/{registration}")).GetProperty("review").GetProperty("status").GetString()!);
    }

    /// <summary>Through the API: the party the registration matched is merged into another, so it will not take the link.</summary>
    private static async Task RefusePartyMatch(World w, Waiting waiting)
    {
        var known = (await w.Get($"/api/v1/party/parties/{waiting.BusinessRefId}")).GetProperty("review").GetProperty("matchedPartyId").GetGuid();
        var survivor = await w.Maker.RegisterPerson("Survivor");
        await w.Db.UserWithPermissions(w.Tenant, $"merger-{w.Suffix}", PartyPermissions.PartyMerge);
        await w.Ok(await w.Factory.ClientFor(w.Tenant, $"merger-{w.Suffix}").Send(HttpMethod.Post, "/api/v1/party/merges",
            new { survivorId = survivor, mergedId = known, reason = "Same person" }, idempotent: true));
    }

    // ---- Legal hold release (OQ-111): one approval type for a document's hold and the party search log's hold ----------

    /// <summary>The hold's state: held (in force, with "release pending" while a release waits) or released.</summary>
    private static string HoldState(JsonElement hold) =>
        hold.GetProperty("releasedAt").ValueKind != JsonValueKind.Null ? "released"
        : hold.GetProperty("releaseRequestedBy").ValueKind == JsonValueKind.Null ? "held" : "held|release pending";

    private static async Task<Waiting> DocumentLegalHold(World w)
    {
        await w.Seed("document.ref_document_categories", "ACTIVE", "NOTE", ("category_code", "NOTE"), ("label", "Note"), ("classification", "PERSONAL"),
            ("domain", "ALL"), ("allowed_roles", Array.Empty<string>()));
        await w.Seed("document.ref_legal_hold_reason_codes", "ACTIVE", "LITIGATION", ("label", "Pending litigation"), ("authority_role", "COMPLIANCE_OFFICER"));
        var document = await w.Created("/api/v1/documents/documents", new
        {
            categoryCode = "NOTE", businessRefType = "PARTY", businessRefId = Guid.CreateVersion7(), mimeType = "text/plain",
            contentBase64 = Convert.ToBase64String("held"u8.ToArray()),
        });
        var placed = await w.Maker.Send(HttpMethod.Post, $"/api/v1/documents/documents/{document}/legal-holds", new { reasonCode = "LITIGATION" });
        await w.Ok(placed);
        var hold = (await placed.Json()).GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/documents/documents/{document}/legal-holds/{hold}/release", new { reason = "Litigation settled" }),
            HttpStatusCode.Accepted);

        async Task<JsonElement> Hold() =>
            (await w.Get($"/api/v1/documents/documents/{document}")).GetProperty("holds").EnumerateArray().Single(h => h.GetProperty("id").GetGuid() == hold);

        async Task<string> State()
        {
            var view = await w.Get($"/api/v1/documents/documents/{document}");
            var state = HoldState(view.GetProperty("holds").EnumerateArray().Single(h => h.GetProperty("id").GetGuid() == hold));
            var held = view.GetProperty("legalHold").GetBoolean();
            return state.StartsWith("held", StringComparison.Ordinal) == held ? state : $"{state}|document legalHold {held}";
        }

        return new(DocumentApprovals.LegalHoldBusinessRefType, hold, State, Hold);
    }

    /// <summary>A hold on a party itself (D-34), whose release waits.</summary>
    private static async Task<Waiting> RecordLegalHold(World w)
    {
        await w.Seed("document.ref_legal_hold_reason_codes", "ACTIVE", "LITIGATION", ("label", "Pending litigation"), ("authority_role", "COMPLIANCE_OFFICER"));
        var party = await new RowFiller(w.Db, DateTimeOffset.UtcNow).Insert(w.Tenant, "party.party", ("status_code", "ACTIVE"), ("party_kind", "INDIVIDUAL"));
        var placed = await w.Maker.Send(HttpMethod.Post, "/api/v1/documents/legal-holds", new { scopeType = "PARTY", scopeId = party, reasonCode = "LITIGATION" },
            idempotent: true);
        await w.Ok(placed, HttpStatusCode.Created);
        var hold = (await placed.Json()).GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/documents/legal-holds/{hold}/release", new { reason = "Litigation settled" }, ifMatch: placed.ETag()),
            HttpStatusCode.Accepted);

        async Task<JsonElement> Hold() => await w.Get($"/api/v1/documents/legal-holds/{hold}");

        return new(DocumentApprovals.RecordHoldBusinessRefType, hold, async () => HoldState(await Hold()), Hold);
    }

    private static async Task<Waiting> SearchLogHold(World w)
    {
        var placed = await w.Maker.Send(HttpMethod.Post, "/api/v1/party/search-log/holds", new { searchedBy = $"clerk-{w.Suffix}", reason = "Investigation 42" },
            idempotent: true);
        await w.Ok(placed, HttpStatusCode.Created);
        var hold = (await placed.Json()).GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/party/search-log/holds/{hold}/release", new { reason = "Investigation closed" }),
            HttpStatusCode.Accepted);

        async Task<JsonElement> Hold() =>
            (await w.Get("/api/v1/party/search-log/holds")).EnumerateArray().Single(h => h.GetProperty("id").GetGuid() == hold);

        return new(PartyApprovals.SearchLogHoldBusinessRefType, hold, async () => HoldState(await Hold()), Hold);
    }

    /// <summary>
    /// D-5: the release request is gone when the grant arrives (the hold stays in force), so there is nothing for the
    /// approval to release. No API drops a waiting request, so an owner SQL update stands in for the change.
    /// </summary>
    private static Task RefuseLegalHoldRelease(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner($"""
            UPDATE {waiting.BusinessRefType switch
            {
                DocumentApprovals.LegalHoldBusinessRefType => "document.legal_hold",
                DocumentApprovals.RecordHoldBusinessRefType => "document.record_hold",
                _ => "party.search_log_hold",
            }}
            SET release_requested_by = NULL, release_requested_at = NULL, release_reason = NULL WHERE tenant_id = @t AND id = @id
            """, ("t", w.Tenant), ("id", waiting.BusinessRefId));

    private static async Task<Waiting> PrivilegedRole(World w)
    {
        var role = "NIGHT_OP";
        await w.Db.ExecuteAsOwner("""
            INSERT INTO iam.cfg_roles_and_permission_sets (tenant_id, code, version, effective_from, record_status, created_by, change_reason, role_code)
            VALUES (@t, @role, 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'test seed', @role)
            """, ("t", w.Tenant), ("role", role));
        await w.Db.GrantFunctionsWithin(w.Tenant, role, Today.AddDays(-1), IntegrationPermissions.DeadLetterRead, IntegrationPermissions.DeadLetterUpdate);
        await w.Db.ExecuteAsOwner("""
            INSERT INTO iam.cfg_authentication_and_session_policies
              (tenant_id, code, version, effective_from, record_status, created_by, change_reason, policy_code, mfa_required_roles, session_timeout, lockout_attempts)
            VALUES (@t, 'MC_POLICY', 1, DATE '2026-01-01', 'EFFECTIVE', 'seed', 'test', 'MC_POLICY', @roles, interval '30 minutes', 5)
            """, ("t", w.Tenant), ("roles", new[] { role }));
        var target = await w.Db.UserWithPermissions(w.Tenant, $"night-{w.Suffix}");
        var user = await w.Maker.GetAsync($"/api/v1/identity/users/{target}");
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/identity/users/{target}/assign-role", new { roleCode = role }, ifMatch: user.ETag()),
            HttpStatusCode.NoContent);

        async Task<JsonElement> Assignment() =>
            (await w.Get($"/api/v1/identity/users/{target}")).GetProperty("roleAssignments").EnumerateArray().Single(a => a.GetProperty("roleCode").GetString() == role);

        return new(IdentityApprovals.BusinessRefType, (await Assignment()).GetProperty("id").GetGuid(), async () => (await Assignment()).GetProperty("status").GetString()!);
    }

    /// <summary>
    /// Revoking a role applies only to assignments in effect, so no API changes one waiting for approval: an owner update
    /// stands for an assignment revoked since it was submitted.
    /// </summary>
    private static Task RefusePrivilegedRole(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE iam.user_role_assignment SET status = 'REVOKED', revoked_at = now(), revoked_by = assigned_by WHERE tenant_id = @t AND id = @a",
            ("t", w.Tenant), ("a", waiting.BusinessRefId));

    private static async Task<Waiting> SubjectLink(World w)
    {
        var party = await w.Maker.RegisterPerson("Linked");
        var user = await w.Db.UserWithPermissions(w.Tenant, $"portal-{w.Suffix}");
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/identity/users/{user}/subject-link", new { kind = "Party", partyId = party },
            ifMatch: (await w.Maker.GetAsync($"/api/v1/identity/users/{user}")).ETag()), HttpStatusCode.NoContent);
        var link = (await w.Get($"/api/v1/identity/users/{user}/subject-link")).GetProperty("id").GetGuid();
        return new(IdentityApprovals.SubjectLinkBusinessRefType, link,
            async () => (await w.Db.ScalarAsOwner<string>("SELECT status FROM iam.user_subject_link WHERE id = @l", ("l", link)))!);
    }

    /// <summary>Through the API: the administrator ends the link while it waits for approval.</summary>
    private static async Task RefuseSubjectLink(World w, Waiting waiting)
    {
        var user = await w.Db.ScalarAsOwner<Guid>("SELECT user_id FROM iam.user_subject_link WHERE id = @l", ("l", waiting.BusinessRefId));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/identity/users/{user}/subject-link/end",
            ifMatch: (await w.Maker.GetAsync($"/api/v1/identity/users/{user}")).ETag()), HttpStatusCode.NoContent);
    }

    private static async Task<Waiting> TenantAdministrator(World w)
    {
        var code = "TA" + w.Suffix[..6].ToUpperInvariant();
        var registered = await w.Maker.Send(HttpMethod.Post, "/api/v1/tenancy/tenants",
            new { tenantCode = code, legalName = code + " Ltd", isolationProfile = "B", timeZone = "Africa/Johannesburg" }, idempotent: true);
        await w.Ok(registered, HttpStatusCode.Created);
        var tenantId = (await registered.Json()).GetProperty("id").GetGuid();
        var url = $"/api/v1/tenancy/tenants/{tenantId}";
        var etag = (await w.Maker.GetAsync(url)).ETag();
        await w.Db.SeedReadyTenant(tenantId, Today.AddDays(-30));
        foreach (var step in new[] { "PLATFORM_REFERENCE_DATA", "TENANT_REGISTRATION" })
        {
            var completed = await w.Maker.Send(HttpMethod.Post, $"{url}/complete-onboarding-step", new { step }, ifMatch: etag);
            await w.Ok(completed, HttpStatusCode.NoContent);
            etag = completed.ETag();
        }

        var request = await w.Created("/api/v1/identity/tenant-administrators", new
        {
            tenantId,
            administrators = new[]
            {
                new { username = $"admin-{w.Suffix}", displayName = "First administrator", idpCode = "OIDC", externalSubject = $"admin-{w.Suffix}", mfaEnrolled = true },
                new { username = $"admin2-{w.Suffix}", displayName = "Second administrator", idpCode = "OIDC", externalSubject = $"admin2-{w.Suffix}", mfaEnrolled = true },
            },
            functions = new[] { "ASSIGN_ROLE", "IDENTITY_USERS", "INTEGRATION_DEAD_LETTERS", "PROVISION_USER" },
        });
        return new(IdentityApprovals.TenantAdministratorBusinessRefType, request,
            async () => (await w.Get($"/api/v1/identity/tenant-administrators/{request}")).GetProperty("status").GetString()!);
    }

    /// <summary>
    /// No API adds a user to a tenant that has no administrator yet, so an owner insert stands for the new tenant having had
    /// a user since the request was made: its first administrator is then no longer provisioned.
    /// </summary>
    private static async Task RefuseTenantAdministrator(World w, Waiting waiting)
    {
        var tenant = await w.Db.ScalarAsOwner<Guid>("SELECT target_tenant_id FROM iam.tenant_administrator_request WHERE id = @r", ("r", waiting.BusinessRefId));
        await w.Db.UserWithPermissions(tenant, $"early-{w.Suffix}");
    }

    private static async Task<Waiting> StaticDataChange(World w, bool tier1)
    {
        var (url, code, body) = tier1
            ? ("/api/v1/identity/static/roles-and-permission-sets", "ROLE_AE", (object)new { code = "ROLE_AE", roleCode = "ROLE_AE", scopeProducts = new[] { "LIFE-TERM" },
                changeReason = "Test role" })
            : ("/api/v1/identity/static/access-review-schedules", "SCHED_AE",
                new { code = "SCHED_AE", scope = "PRIVILEGED", frequency = "P3M", reviewerRole = "AUDITOR", changeReason = "Test schedule" });
        var created = await w.Maker.Send(HttpMethod.Post, url, body, idempotent: true);
        await w.Ok(created, HttpStatusCode.Created);
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"{url}/{code}/versions/1/submit", ifMatch: created.ETag()));
        await w.Factory.DrainOutbox();
        var change = await w.Db.ScalarAsOwner<Guid>("SELECT id FROM sdm.change_request WHERE tenant_id = @t AND record_key = @k", ("t", w.Tenant), ("k", $"{code}@1"));

        async Task<string> State()
        {
            var version = (await w.Get($"{url}/{code}/versions"))[0].GetProperty("recordStatus").GetString();
            var status = await w.Db.ScalarAsOwner<string>("SELECT status FROM sdm.change_request WHERE id = @c", ("c", change));
            return $"version {version}|change {status}";
        }

        return new(StaticDataApprovals.BusinessRefType, change, State);
    }

    /// <summary>
    /// No API withdraws a submitted static data change, so an owner update stands for a change request rejected since it
    /// was submitted; the version stays submitted.
    /// </summary>
    private static Task RefuseStaticDataChange(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE sdm.change_request SET status = 'REJECTED' WHERE tenant_id = @t AND id = @c", ("t", w.Tenant), ("c", waiting.BusinessRefId));

    // ---- Money: Billing, Claims Framework, Payments, Finance, Distribution ---------------------------------------------

    private static readonly string[] MoneyPermissionSet =
    [
        PartyPermissions.PartyCreate, PartyPermissions.BankAccountCreate, PartyPermissions.BankAccountVerify,
        BillingPermissions.AccountRead, BillingPermissions.AccountCreate, BillingPermissions.AccountUpdate, BillingPermissions.InvoiceRead,
        BillingPermissions.InvoiceCreate, BillingPermissions.RefundRead, BillingPermissions.RefundCreate, PaymentPermissions.PaymentRead, PaymentPermissions.PaymentResolve,
        PaymentPermissions.PayoutRead, PaymentPermissions.PayoutCreate, PaymentPermissions.PayoutRelease, PaymentPermissions.ReconciliationRead,
        PaymentPermissions.CallbackEndpointUpdate, FinancePermissions.JournalRead, FinancePermissions.PeriodRead, FinancePermissions.PeriodUpdate,
        FinancePermissions.PostingExceptionRead, ClaimsPermissions.ClaimRead, ClaimsPermissions.ClaimCreate, ClaimsPermissions.FinancialsRead,
        ClaimsPermissions.FinancialsUpdate, ClaimsPermissions.InstructionRead, ClaimsPermissions.InstructionCreate, ClaimsPermissions.InstructionRelease,
        WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove,
    ];

    private static async Task MoneyWorld(World w)
    {
        await w.Locale();
        await w.Money();
        await w.Seed("claims.cfg_claim_numbering_schemes", "EFFECTIVE", "GENERAL", ("domain", "GENERAL"), ("prefix", "GEN"), ("sequence_length", 8));
        await w.Finance(0);
    }

    /// <summary>A refund of 25 against the payer's first invoice, to the payer's verified account; its approval waits.</summary>
    private static async Task<Guid> RequestRefund(World w)
    {
        var (payer, bankAccount) = await w.Payee("Refundee", "62000555501");
        var account = (await (await w.Maker.Send(HttpMethod.Post, "/api/v1/billing/accounts/",
            new { payerPartyId = payer, currency = "ZAR", collectionMethod = "DEBIT_ORDER" }, idempotent: true)).Json()).GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/schedules", new
        {
            sourceDomain = "GENERAL", policyRef = Guid.CreateVersion7(), productVersionRef = "MOTOR-v1", frequency = "MONTHLY", startDate = Today,
            endDate = (DateOnly?)null, instalmentAmount = 80m,
        }, idempotent: true));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/invoices", new { asOf = Today }, idempotent: true));
        await w.Factory.DrainOutbox();
        return await w.Created($"/api/v1/billing/accounts/{account}/refunds", new { amount = 25m, reasonCode = "OVERPAID", bankAccountId = bankAccount });
    }

    private static async Task<Waiting> Refund(World w)
    {
        await MoneyWorld(w);
        var refund = await RequestRefund(w);
        return new(BillingApprovals.RefundBusinessRefType, refund, async () => (await w.Get($"/api/v1/billing/refunds/{refund}")).GetProperty("status").GetString()!,
            () => w.Get($"/api/v1/billing/refunds/{refund}"));
    }

    /// <summary>
    /// D-5: the refund's amount changes after it was submitted (25 to 30), so the granted approval is for another subject.
    /// No API changes a requested refund, so an owner SQL update stands in for the change.
    /// </summary>
    private static Task RefuseRefund(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE billing.refund_request SET amount = 30 WHERE tenant_id = @t AND id = @id", ("t", w.Tenant), ("id", waiting.BusinessRefId));

    /// <summary>DE-008: an approved refund's payout fails (Payments' PaymentFailed for it), and a retry is asked for, with the failed payment's reference typed.</summary>
    private static async Task<Waiting> RefundPayoutRetry(World w)
    {
        await MoneyWorld(w);
        var refund = await RequestRefund(w);
        await w.ApproveOnTheWay(BillingApprovals.RefundBusinessRefType, refund);
        var failedRef = await RefundPayouts.Fail(w.Factory, w.Db, w.Tenant, refund);
        var url = $"/api/v1/billing/refunds/{refund}";
        var etag = $"\"{(await w.Get(url)).GetProperty("rowVersion").GetInt64()}\"";
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"{url}/retry-payout", new { paymentRef = failedRef, reason = "The payer's bank was down" }, ifMatch: etag));
        return new(BillingApprovals.RefundBusinessRefType, refund, async () =>
        {
            var view = await w.Get(url);
            return $"{view.GetProperty("status").GetString()}|{(view.GetProperty("retryPending").GetBoolean() ? "retry pending" : "no retry")}|attempt {view.GetProperty("payoutAttempt").GetInt32()}";
        }, () => w.Get(url));
    }

    /// <summary>D-5: the refund's amount changes after the retry was asked for (25 to 30), so the granted approval is for another subject (an owner SQL update).</summary>
    private static Task RefuseRefundPayoutRetry(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE billing.refund_request SET amount = 30 WHERE tenant_id = @t AND id = @id", ("t", w.Tenant), ("id", waiting.BusinessRefId));

    /// <summary>DE-010: a credit note of 30 on an invoice of 80, for a reason that requires approval; it waits as a credit note request.</summary>
    private static async Task<Waiting> CreditNoteRequest(World w)
    {
        await MoneyWorld(w);
        await w.Seed("billing.ref_adjustment_and_reversal_reason_codes", "ACTIVE", "WRITE_OFF", ("label", "Written off"), ("requires_approval", true),
            ("accounting_impact", "CREDIT"));
        var account = (await (await w.Maker.Send(HttpMethod.Post, "/api/v1/billing/accounts/",
            new { payerPartyId = Guid.CreateVersion7(), currency = "ZAR", collectionMethod = "DEBIT_ORDER" }, idempotent: true)).Json()).GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/schedules", new
        {
            sourceDomain = "GENERAL", policyRef = Guid.CreateVersion7(), productVersionRef = "MOTOR-v1", frequency = "MONTHLY", startDate = Today,
            endDate = (DateOnly?)null, instalmentAmount = 80m,
        }, idempotent: true));
        var invoice = (await (await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/invoices", new { asOf = Today }, idempotent: true)).Json())
            .EnumerateArray().Single().GetProperty("id").GetGuid();
        var asked = await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/invoices/{invoice}/credit-notes", new { amount = 30m, reasonCode = "WRITE_OFF" }, idempotent: true);
        await w.Ok(asked, HttpStatusCode.Accepted);
        var request = (await asked.Json()).GetProperty("id").GetGuid();
        var url = $"/api/v1/billing/credit-note-requests/{request}";
        return new(BillingApprovals.CreditNoteBusinessRefType, request, async () =>
            $"{(await w.Get(url)).GetProperty("status").GetString()}|credited {(await w.Get($"/api/v1/billing/invoices/{invoice}")).GetProperty("credited").GetDecimal():0}",
            () => w.Get(url));
    }

    /// <summary>D-5: the request's amount changes after it was asked for (30 to 20), so the granted approval is for another subject (an owner SQL update).</summary>
    private static Task RefuseCreditNoteRequest(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE billing.credit_note_request SET amount = 20 WHERE tenant_id = @t AND id = @id", ("t", w.Tenant), ("id", waiting.BusinessRefId));

    private static async Task<Waiting> ClaimPayment(World w)
    {
        await MoneyWorld(w);
        var number = (await (await w.Maker.Send(HttpMethod.Post, "/api/v1/claims/claims",
            new { domain = "GENERAL", domainClaimId = Guid.CreateVersion7(), policyRef = Guid.CreateVersion7() })).Json()).GetProperty("claimNumber").GetString()!;
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/claims/claims/{number}/reserves",
            new { action = "Set", reserveType = "INDEMNITY", amount = 1000m, currency = "ZAR", reason = "Assessed" }));
        var (payee, bankAccount) = await w.Payee("Claimant", "62000777701");
        var instruction = await w.Created($"/api/v1/claims/claims/{number}/payment-instructions", new
        {
            instructionRef = "SETTLE-1", payeePartyId = payee, bankAccountId = bankAccount, amount = 400m, approvedAmount = 400m, currency = "ZAR", reserveType = "INDEMNITY",
        });
        await w.Ok(await w.Maker.PostAsync($"/api/v1/claims/payment-instructions/{instruction}/submit", null));
        var url = $"/api/v1/claims/payment-instructions/{instruction}";
        return new(ClaimsApprovals.InstructionBusinessRefType, instruction, async () => (await w.Get(url)).GetProperty("status").GetString()!, () => w.Get(url));
    }

    /// <summary>
    /// D-5: the instruction's amount changes after it was submitted (400 to 300), so the granted approval is for another
    /// subject. No API changes an instruction awaiting approval, so an owner SQL update stands in for the change.
    /// </summary>
    private static Task RefuseClaimPayment(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE claims.claim_payment_instruction SET amount = 300 WHERE tenant_id = @t AND id = @id", ("t", w.Tenant), ("id", waiting.BusinessRefId));

    /// <summary>
    /// D-1: an approved refund's payment in a built batch. After an ending other than approval, the batch's payments leave it
    /// (payout_batch_id NULL) and a new batch takes them.
    /// </summary>
    private static async Task<Waiting> PayoutBatch(World w)
    {
        await MoneyWorld(w);
        var refund = await RequestRefund(w);
        await w.ApproveOnTheWay(BillingApprovals.RefundBusinessRefType, refund);
        var payment = await w.Db.ScalarAsOwner<Guid>("SELECT id FROM payment.payment WHERE business_ref_id = @r", ("r", refund));
        var batch = await w.Created("/api/v1/payments/payout-batches", new { purpose = PaymentPurposes.Refund, currency = "ZAR" });
        (await w.Db.ScalarAsOwner<Guid?>("SELECT payout_batch_id FROM payment.payment WHERE id = @p", ("p", payment))).ShouldBe(batch);
        var url = $"/api/v1/payments/payout-batches/{batch}";

        async Task<IReadOnlyList<string>> After(string ending)
        {
            if (ending == Approved)
            {
                return [];
            }

            var problems = new List<string>();
            var inBatch = await w.Db.ScalarAsOwner<Guid?>("SELECT payout_batch_id FROM payment.payment WHERE id = @p", ("p", payment));
            if (inBatch is not null)
            {
                problems.Add($"D-1: the payment is still in batch {inBatch}");
            }

            var again = await w.Maker.Send(HttpMethod.Post, "/api/v1/payments/payout-batches", new { purpose = PaymentPurposes.Refund, currency = "ZAR" }, idempotent: true);
            if (again.StatusCode != HttpStatusCode.Created)
            {
                problems.Add($"D-1: a new batch could not be built: {again.StatusCode} {await again.Content.ReadAsStringAsync()}");
            }
            else if (await w.Db.ScalarAsOwner<Guid?>("SELECT payout_batch_id FROM payment.payment WHERE id = @p", ("p", payment)) != (await again.Json()).GetProperty("id").GetGuid())
            {
                problems.Add("D-1: the new batch does not contain the released payment");
            }

            return problems;
        }

        return new(PaymentApprovals.PayoutBusinessRefType, batch, async () => (await w.Get(url)).GetProperty("status").GetString()!, () => w.Get(url), After);
    }

    /// <summary>
    /// D-5: the batch is no longer built when its grant arrives (it was rejected meanwhile), so it cannot be approved. No API
    /// ends a built batch other than its approval, so an owner SQL update stands in for the change.
    /// </summary>
    private static Task RefusePayoutBatch(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE payment.payout_batch SET status = 'REJECTED' WHERE tenant_id = @t AND id = @id", ("t", w.Tenant), ("id", waiting.BusinessRefId));

    /// <summary>
    /// BR-042: a collection of 150.99, which the simulator never answers, so it is Unknown; resolved as succeeded with no
    /// matched bank statement line, it waits for a second person. The state is the payment's status and its request.
    /// </summary>
    private static async Task<Waiting> UnknownPaymentResolution(World w)
    {
        await MoneyWorld(w);
        var (payer, _) = await w.Payee("Unanswered", "62000555503");
        var account = (await (await w.Maker.Send(HttpMethod.Post, "/api/v1/billing/accounts/",
            new { payerPartyId = payer, currency = "ZAR", collectionMethod = "DEBIT_ORDER" }, idempotent: true)).Json()).GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/schedules", new
        {
            sourceDomain = "GENERAL", policyRef = Guid.CreateVersion7(), productVersionRef = "MOTOR-v1", frequency = "MONTHLY", startDate = Today,
            endDate = (DateOnly?)null, instalmentAmount = 150.99m,
        }, idempotent: true));
        var invoice = (await (await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/invoices", new { asOf = Today }, idempotent: true)).Json())
            .EnumerateArray().Single().GetProperty("id").GetGuid();
        await w.Factory.DrainOutbox();
        var payment = await w.Db.ScalarAsOwner<Guid>("SELECT id FROM payment.payment WHERE business_ref_type = 'INVOICE' AND business_ref_id = @i", ("i", invoice));
        var url = $"/api/v1/payments/payments/{payment}";
        var resolved = await w.Maker.PostAsJsonAsync($"{url}/resolve", new { succeeded = true, evidence = "Provider report 17" });
        resolved.StatusCode.ShouldBe(HttpStatusCode.Accepted, await resolved.Content.ReadAsStringAsync());

        async Task<string> State()
        {
            var view = await w.Get(url);
            return $"{view.GetProperty("status").GetString()}|{(view.GetProperty("resolutionRequest").ValueKind == JsonValueKind.Null ? "none" : "requested")}";
        }

        return new(PaymentApprovals.PaymentBusinessRefType, payment, State);
    }

    /// <summary>A premium collected and confirmed, then asked to be reversed; its PAYMENT_REVERSAL approval waits (PAY-006).</summary>
    private static async Task<Waiting> PaymentReversal(World w)
    {
        await MoneyWorld(w);
        var (payer, _) = await w.Payee("Returned", "62000555504");
        var account = (await (await w.Maker.Send(HttpMethod.Post, "/api/v1/billing/accounts/",
            new { payerPartyId = payer, currency = "ZAR", collectionMethod = "DEBIT_ORDER" }, idempotent: true)).Json()).GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/schedules", new
        {
            sourceDomain = "GENERAL", policyRef = Guid.CreateVersion7(), productVersionRef = "MOTOR-v1", frequency = "MONTHLY", startDate = Today,
            endDate = (DateOnly?)null, instalmentAmount = 120.50m,
        }, idempotent: true));
        var invoice = (await (await w.Maker.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/invoices", new { asOf = Today }, idempotent: true)).Json())
            .EnumerateArray().Single().GetProperty("id").GetGuid();
        await w.Factory.DrainOutbox();
        var payment = await w.Db.ScalarAsOwner<Guid>("SELECT id FROM payment.payment WHERE business_ref_type = 'INVOICE' AND business_ref_id = @i", ("i", invoice));
        (await w.Maker.SimulatorCallback(w.Factory, w.Db, payment, "PAID")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await w.Factory.DrainOutbox();
        var url = $"/api/v1/payments/payments/{payment}";
        var requested = await w.Maker.PostAsJsonAsync($"{url}/reverse", new { reason = "Debit order returned" });
        requested.StatusCode.ShouldBe(HttpStatusCode.Accepted, await requested.Content.ReadAsStringAsync());

        async Task<string> State()
        {
            var view = await w.Get(url);
            var receipts = (await w.Get($"/api/v1/billing/receipts?paymentId={payment}")).GetProperty("items").GetArrayLength();
            return $"{view.GetProperty("status").GetString()}|{(view.GetProperty("reversalRequest").ValueKind == JsonValueKind.Null ? "none" : "requested")}|receipts {receipts}";
        }

        return new(PaymentApprovals.PaymentBusinessRefType, payment, State);
    }

    /// <summary>D-5: the reversal's reason changes after it was submitted, so the granted approval is for another subject.</summary>
    private static Task RefusePaymentReversal(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE payment.payment SET reversal_reason = 'Changed afterwards' WHERE tenant_id = @t AND id = @id", ("t", w.Tenant),
            ("id", waiting.BusinessRefId));

    /// <summary>D-5: the request's evidence changes after it was submitted, so the granted approval is for another subject.</summary>
    private static Task RefuseUnknownPaymentResolution(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE payment.payment SET resolution_evidence = 'Changed afterwards' WHERE tenant_id = @t AND id = @id", ("t", w.Tenant),
            ("id", waiting.BusinessRefId));

    private static async Task<Waiting> PeriodReopen(World w)
    {
        await w.Finance(0);
        await w.Ok(await w.Maker.PostAsync($"/api/v1/finance/periods/{Month}/soft-close", null));
        await w.Ok(await w.Maker.PostAsync($"/api/v1/finance/periods/{Month}/reopen", null));

        async Task<JsonElement> Period() =>
            (await w.Get("/api/v1/finance/periods")).EnumerateArray().Single(p => p.GetProperty("periodCode").GetString() == Month);

        async Task<string> State()
        {
            var period = await Period();
            return period.GetProperty("status").GetString() + (period.GetProperty("reopenRequestedBy").ValueKind == JsonValueKind.Null ? "" : "|reopen requested");
        }

        return new(FinanceApprovals.PeriodBusinessRefType, (await Period()).GetProperty("id").GetGuid(), State, Period);
    }

    /// <summary>
    /// D-5: the period's reopen request is gone when the grant arrives (the period stays soft-closed), so there is nothing
    /// for the approval to reopen. No API drops a waiting request (and the schema forbids closing a period with one waiting),
    /// so an owner SQL update stands in for the change.
    /// </summary>
    private static Task RefusePeriodReopen(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE finance.accounting_period SET reopen_requested_by = NULL, reopen_requested_at = NULL WHERE tenant_id = @t AND id = @id",
            ("t", w.Tenant), ("id", waiting.BusinessRefId));

    private static readonly string[] CommissionPermissionSet =
    [
        PartyPermissions.PartyCreate, PartyPermissions.BankAccountCreate, PartyPermissions.BankAccountRead, PartyPermissions.BankAccountVerify,
        DistributionPermissions.IntermediaryRead, DistributionPermissions.CommissionRead, DistributionPermissions.CommissionUpdate, DistributionPermissions.StatementRead,
        DistributionPermissions.StatementCreate, PaymentPermissions.PaymentRead, PaymentPermissions.PayoutRead, WorkflowPermissions.ApprovalRead,
        WorkflowPermissions.ApprovalApprove, FinancePermissions.PeriodUpdate,
    ];

    /// <summary>
    /// A broker with a verified account and a payable entitlement (seeded as Distribution leaves one once the premium is
    /// paid), and its statement prepared. After an ending other than approval, the entitlement is on the next statement.
    /// </summary>
    private static async Task<Waiting> CommissionStatement(World w)
    {
        await w.Locale();
        await w.Money();
        var (party, _) = await w.Payee("Broker", "8800112233");
        await w.Seed("commission.cfg_commission_plans", "EFFECTIVE", "PLAN-10", ("plan_code", "PLAN-10"), ("basis", "PREMIUM"), ("rate", 10m), ("clawback_rule", "UNEARNED"));
        await w.Seed("commission.mst_intermediary_register", "ACTIVE", "BRK-1", ("intermediary_code", "BRK-1"), ("type", "BROKER"), ("legal_name", "BRK-1"),
            ("licence_numbers", JsonSerializer.SerializeToElement(new[] { "FSP-1" })), ("status", "ACTIVE"), ("hierarchy_node", "NODE-1"), ("party_id", party));
        var entitlement = Guid.CreateVersion7();
        await w.Db.ExecuteAsOwner("""
            INSERT INTO commission.commission_entitlement (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, intermediary_code, source_type,
                                                           source_id, policy_ref, plan_code, plan_version, basis_amount, rate, amount, currency, status, product_code,
                                                           source_domain, due_date)
            VALUES (@t, @id, 1, now(), 'seed', now(), 'seed', 'BRK-1', 'INVOICE', gen_random_uuid(), gen_random_uuid(), 'PLAN-10', 1, 254.17, 10, 25.42, 'ZAR',
                    'PAYABLE', 'AE-GMOT', 'GENERAL', @d)
            """, ("t", w.Tenant), ("id", entitlement), ("d", Today));
        var statement = await w.Created("/api/v1/distribution/statements", new { intermediaryCode = "BRK-1", periodCode = Month, currency = "ZAR" });
        var url = $"/api/v1/distribution/statements/{statement}";

        async Task<string> State()
        {
            var view = await w.Get(url);
            return view.GetProperty("status").GetString() + (view.GetProperty("approvalPending").GetBoolean() ? "|approval pending" : "");
        }

        async Task<IReadOnlyList<string>> After(string ending)
        {
            if (ending == Approved)
            {
                return [];
            }

            var again = await w.Maker.Send(HttpMethod.Post, "/api/v1/distribution/statements", new { intermediaryCode = "BRK-1", periodCode = Month, currency = "ZAR" },
                idempotent: true);
            return again.IsSuccessStatusCode && (await again.Json()).GetProperty("netAmount").GetDecimal() == 25.42m
                ? []
                : [$"the entitlement was not released for the next statement: {again.StatusCode} {await again.Content.ReadAsStringAsync()}"];
        }

        return new(DistributionApprovals.StatementBusinessRefType, statement, State, () => w.Get(url), After);
    }

    /// <summary>
    /// D-5: the statement's amounts change after it was submitted (one more gross and net), so the granted approval is for
    /// another subject. No API changes a statement awaiting approval (preparing again is refused), so an owner SQL update
    /// stands in for the change.
    /// </summary>
    private static Task RefuseCommissionStatement(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("""
            UPDATE commission.commission_statement SET gross_amount = gross_amount + 1, net_amount = net_amount + 1 WHERE tenant_id = @t AND id = @id
            """, ("t", w.Tenant),
            ("id", waiting.BusinessRefId));

    // ---- Product Factory ---------------------------------------------------------------------------------------------

    private static readonly string[] ProductPermissionSet =
    [
        ProductPermissions.ProductRead, ProductPermissions.ProductCreate, ProductPermissions.ProductUpdate, ProductPermissions.ProductPublish,
        WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove, RatingPermissions.CalculationCreate, RatingPermissions.CalculationRead,
        StaticDataPermissions.Read,
    ];

    /// <summary>A version validated, simulated and submitted. After an ending other than approval it is a draft whose simulations are stale.</summary>
    private static async Task<Waiting> ProductPublication(World w)
    {
        const string product = "AE-MOTOR";
        var versionUrl = $"/api/v1/product-factory/products/{product}/versions/1";
        async Task Static(string table, string code, string columns, string values, bool reference = false) =>
            await w.Db.ExecuteAsOwner($"""
                INSERT INTO {table} (tenant_id, code, version, effective_from, record_status, created_by, change_reason, {columns})
                VALUES (@t, @code, 1, DATE '2026-01-01', '{(reference ? "ACTIVE" : "EFFECTIVE")}', 'seed', 'test seed', {values})
                """, ("t", w.Tenant), ("code", code));

        await Static("product.ref_product_taxonomy", "GEN-MOTOR", "line, family_code, family_name", "'GENERAL', 'GEN-MOTOR', 'Motor insurance'", reference: true);
        await Static("product.cfg_coverage_and_benefit_library", "OWN_DAMAGE", "type, name, basis, measure, domain", "'COVERAGE', 'Own damage', 'INDEMNITY', 'SUM_INSURED', 'GENERAL'");
        await Static("product.cfg_coverage_and_benefit_library", "THEFT", "type, name, basis, measure, domain", "'COVERAGE', 'Theft', 'INDEMNITY', 'SUM_INSURED', 'GENERAL'");
        await Static("rating.cfg_rating_factor_definitions", "VEHICLE_GROUP", "factor_code, data_type, source_attribute", "'VEHICLE_GROUP', 'CODE', 'vehicle_group'");
        await Static("rating.cfg_rating_tables", "MOT-BASE", "table_code, dimensions, values, interpolation",
            """'MOT-BASE', ARRAY['VEHICLE_GROUP'], '[{"key":["G3"],"value":0.03}]', 'NONE'""");
        await Static("rating.cfg_premium_parameters", "AE-BASE", "parameter_code, product_version, value, unit", $"'MOT-BASE', '{product} v1', 1, 'FACTOR'");
        await Static("rating.cfg_premium_parameters", "AE-FEE", "parameter_code, product_version, value, unit", $"'POLICY_FEE', '{product} v1', 50, 'AMOUNT'");
        await Static("rating.cfg_rounding_and_currency_precision_rules", "ZAR-2DP", "rule_code, currency, step, method, stage", "'ZAR-2DP', 'ZAR', 0.01, 'HALF_UP', 'FINAL_PREMIUM'");
        await Static("rating.cfg_rating_test_case_library", "AE-TC-1", "case_id, product_version, inputs, expected_premium, tolerance",
            $$"""'AE-TC-1', '{{product}} v1', '{"currency":"ZAR","frequency":"MONTHLY","sum_insured":100000,"vehicle_group":"G3"}', 3050, 0.01""");

        await w.Created("/api/v1/product-factory/products", new
        {
            productCode = product, domain = "General", familyCode = "GEN-MOTOR", name = "Motor comprehensive", coverages = new[] { "OWN_DAMAGE", "THEFT" }, effectiveFrom = Today,
        });
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"{versionUrl}/validate", ifMatch: (await w.Maker.GetAsync(versionUrl)).ETag()), HttpStatusCode.NoContent);
        (await (await w.Maker.Send(HttpMethod.Post, $"{versionUrl}/simulations", idempotent: true)).Json()).GetProperty("status").GetString().ShouldBe("Passed");
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"{versionUrl}/submit", new { reason = "Launch" }, ifMatch: (await w.Maker.GetAsync(versionUrl)).ETag()),
            HttpStatusCode.NoContent);
        var version = await w.Db.ScalarAsOwner<Guid>("SELECT id FROM product.cfg_product_definitions_and_versions WHERE tenant_id = @t AND code = @c AND version = 1",
            ("t", w.Tenant), ("c", product));

        async Task<IReadOnlyList<string>> After(string ending)
        {
            if (ending == Approved)
            {
                return [];
            }

            // Simulations stale: validated again, it cannot be submitted until simulated again.
            var validated = await w.Maker.Send(HttpMethod.Post, $"{versionUrl}/validate", ifMatch: (await w.Maker.GetAsync(versionUrl)).ETag());
            if (validated.StatusCode != HttpStatusCode.NoContent)
            {
                return [$"the draft could not be validated again: {validated.StatusCode} {await validated.Content.ReadAsStringAsync()}"];
            }

            var submitted = await w.Maker.Send(HttpMethod.Post, $"{versionUrl}/submit", new { reason = "Again" }, ifMatch: (await w.Maker.GetAsync(versionUrl)).ETag());
            var code = submitted.IsSuccessStatusCode ? "accepted" : await submitted.Code();
            return code == Insys.ProductFactory.Domain.Products.ProductErrorCodes.SimulationRequired ? [] : [$"simulations are not stale: submitting again was {code}"];
        }

        return new(ProductApprovals.BusinessRefType, version, async () => (await w.Get(versionUrl)).GetProperty("status").GetString()!, After: After);
    }

    /// <summary>No API changes a submitted version, so an owner update stands for one returned to draft since it was submitted.</summary>
    private static Task RefuseProductPublication(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE product.cfg_product_definitions_and_versions SET record_status = 'DRAFT' WHERE tenant_id = @t AND id = @v",
            ("t", w.Tenant), ("v", waiting.BusinessRefId));

    // ---- General ---------------------------------------------------------------------------------------------------------

    private const string GeneralProduct = "AE-GMOT";

    private static readonly string[] GeneralPermissionSet =
    [
        GeneralPermissions.RiskRead, GeneralPermissions.RiskCreate, GeneralPermissions.RiskUpdate, GeneralPermissions.QuoteRead, GeneralPermissions.QuoteCreate,
        GeneralPermissions.QuoteUpdate, GeneralPermissions.QuoteUnderwrite, GeneralPermissions.PolicyRead, GeneralPermissions.PolicyCreate, GeneralPermissions.PolicyUpdate,
        GeneralPermissions.PolicyCancel, GeneralPermissions.EndorsementRead, GeneralPermissions.EndorsementCreate, GeneralPermissions.ClaimRead, GeneralPermissions.ClaimCreate,
        GeneralPermissions.ClaimUpdate, GeneralPermissions.ClaimDecide, GeneralPermissions.AssessmentUpdate, GeneralPermissions.RecoveryUpdate,
        GeneralPermissions.AggregationAlertRead,
        RatingPermissions.CalculationCreate, RatingPermissions.CalculationRead, BillingPermissions.AccountRead, BillingPermissions.InvoiceRead,
        PaymentPermissions.PaymentRead, PaymentPermissions.PaymentResolve, PaymentPermissions.PayoutRead, PaymentPermissions.PayoutCreate, PaymentPermissions.PayoutRelease,
        PaymentPermissions.CallbackEndpointUpdate, ClaimsPermissions.ClaimRead, ClaimsPermissions.FinancialsRead, ClaimsPermissions.FinancialsUpdate,
        ClaimsPermissions.InstructionRead, ClaimsPermissions.InstructionRelease, ClaimsPermissions.InstructionCreate, FinancePermissions.JournalRead, FinancePermissions.PeriodUpdate,
        WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove, IntegrationPermissions.DeadLetterRead, IntegrationPermissions.DeadLetterUpdate,
        DocumentPermissions.DocumentRead, DocumentPermissions.DocumentCreate, PartyPermissions.PartyCreate, PartyPermissions.PartyUpdate,
        PartyPermissions.PartyRead, PartyPermissions.BankAccountCreate, PartyPermissions.BankAccountRead, PartyPermissions.BankAccountVerify,
    ];

    /// <summary>The General world of GeneralProcessTests: a published motor product rated at sum insured × 0.03 + 50, and a policy issued on it.</summary>
    private static async Task<(Guid Policy, Guid Vehicle)> GeneralPolicy(World w)
    {
        await w.Db.ExecuteAsOwner("""
            INSERT INTO product.cfg_product_definitions_and_versions (tenant_id, id, code, version, effective_from, record_status, created_by, change_reason,
                                                                     product_code, domain, name, coverages, family_code, class_code, cover_starts_on)
            VALUES (@t, gen_random_uuid(), @p, 1, @from, 'PUBLISHED', 'seed', 'published', @p, 'GENERAL', 'Motor', @coverages, 'GEN-MOTOR', 'MOTOR', 'ISSUE')
            """, ("t", w.Tenant), ("p", GeneralProduct), ("from", From), ("coverages", new[] { "OWN_DAMAGE", "THEFT" }));
        await w.Seed("product.cfg_limit_and_deductible_schedules", "EFFECTIVE", "MOT-LIM", ("schedule_code", "MOT-LIM"), ("coverage", "OWN_DAMAGE"), ("limit_type", "LIMIT"),
            ("amount", 500_000m), ("rule", "FIXED"), ("currency", "ZAR"));
        await w.Seed("product.cfg_limit_and_deductible_schedules", "EFFECTIVE", "MOT-EXC", ("schedule_code", "MOT-EXC"), ("coverage", "OWN_DAMAGE"), ("limit_type", "EXCESS"),
            ("amount", 5_000m), ("percentage", 5m), ("rule", "GREATER_OF"), ("currency", "ZAR"));
        foreach (var (type, fields) in new[]
                 {
                     ("POLICY_SCHEDULE", new[] { "policy_number", "annual_premium" }), ("CERTIFICATE", new[] { "policy_number", "period_start" }),
                     ("ENDORSEMENT", new[] { "endorsement_number", "effective_date" }),
                 })
        {
            await w.Seed("document.ref_document_categories", "ACTIVE", type, ("category_code", type), ("label", type), ("classification", "PERSONAL"), ("domain", "ALL"),
                ("allowed_roles", Array.Empty<string>()));
            await w.Seed("document.cfg_document_templates", "EFFECTIVE", $"TPL-{type}", ("template_code", $"TPL-{type}"), ("language", "en"), ("document_type", type),
                ("body_ref", $"doc://templates/{type}/v1"), ("merge_fields", fields));
            await w.Seed("product.cfg_product_template_assignments", "EFFECTIVE", $"TA-{type}", ("product_code", GeneralProduct), ("document_type", type),
                ("template", $"TPL-{type}"), ("language", "en"));
        }

        await w.Seed("rating.cfg_rating_factor_definitions", "EFFECTIVE", "VEHICLE_GROUP", ("factor_code", "VEHICLE_GROUP"), ("data_type", "CODE"),
            ("source_attribute", "vehicle_group"));
        await w.Db.ExecuteAsOwner("""
            INSERT INTO rating.cfg_rating_tables (tenant_id, code, version, effective_from, record_status, created_by, change_reason, table_code, dimensions, values, interpolation)
            VALUES (@t, 'GMOT-BASE', 1, @from, 'EFFECTIVE', 'seed', 'seed', 'GMOT-BASE', ARRAY['VEHICLE_GROUP'], '[{"key":["G3"],"value":0.03}]', 'NONE')
            """, ("t", w.Tenant), ("from", From));
        await w.Seed("rating.cfg_premium_parameters", "EFFECTIVE", "GMOT-P1", ("parameter_code", "GMOT-BASE"), ("product_version", $"{GeneralProduct} v1"), ("value", 1m),
            ("unit", "FACTOR"));
        await w.Seed("rating.cfg_premium_parameters", "EFFECTIVE", "GMOT-P2", ("parameter_code", "POLICY_FEE"), ("product_version", $"{GeneralProduct} v1"), ("value", 50m),
            ("unit", "AMOUNT"));
        await w.Seed("rating.cfg_rounding_and_currency_precision_rules", "EFFECTIVE", "ZAR-2DP", ("rule_code", "ZAR-2DP"), ("currency", "ZAR"), ("step", 0.01m),
            ("method", "HALF_UP"), ("stage", "FINAL_PREMIUM"));

        await w.Db.ExecuteAsOwner("""
            INSERT INTO general.cfg_risk_object_types_and_attribute_schemas (tenant_id, code, version, effective_from, record_status, created_by, change_reason,
                                                                             object_type, attributes, validation)
            VALUES (@t, 'VEHICLE', 1, @from, 'EFFECTIVE', 'seed', 'seed', 'VEHICLE', '["registration:String(10):Y","vehicle_group:String(5):Y","year:Integer:Y"]',
                    '["year <= current_year"]')
            """, ("t", w.Tenant), ("from", From));
        await w.Seed("general.cfg_quote_validity_periods", "EFFECTIVE", "QV-GMOT", ("product_code", GeneralProduct), ("days_valid", 30), ("re_rate_on_expiry", false));
        await w.Seed("general.cfg_policy_numbering_schemes", "EFFECTIVE", "GP", ("product_line", "GENERAL"), ("prefix", "GP"), ("sequence_length", 9));
        await w.Seed("general.cfg_cancellation_reasons_and_refund_rules", "EFFECTIVE", "INS_REQUEST", ("reason_code", "INS_REQUEST"), ("initiator", "INSURED"),
            ("refund_basis", "PRO_RATA"), ("fee", 0m));
        await w.Seed("general.cfg_endorsement_types", "EFFECTIVE", "CHANGE_SI", ("premium_method", "PRO_RATA"), ("documents", new[] { "ENDORSEMENT" }),
            ("requires_underwriting", false));
        await w.Seed("general.ref_loss_cause_codes", "ACTIVE", "COLLISION", ("cause_code", "COLLISION"), ("peril", "ACC"), ("label", "Collision"));
        await w.Seed("general.ref_peril_codes", "ACTIVE", "ACC", ("peril_code", "ACC"), ("label", "Accident"), ("line", "MOTOR"), ("catastrophe", false));
        await w.Seed("general.mst_repairer_and_assessor_panels", "ACTIVE", "ASSESSOR-1", ("party", Assessor.ToString()), ("panel_type", "ASSESSOR"), ("location", "CPT"),
            ("approved_lines", new[] { "MOTOR" }), ("status", "ACTIVE"));
        await w.Seed("general.mst_repairer_and_assessor_panels", "ACTIVE", "REPAIRER-1", ("party", Repairer.ToString()), ("panel_type", "REPAIRER"), ("location", "CPT"),
            ("approved_lines", new[] { "MOTOR" }), ("status", "ACTIVE"));
        await w.Seed("claims.cfg_claim_numbering_schemes", "EFFECTIVE", "GENERAL", ("domain", "GENERAL"), ("prefix", "GEN"), ("sequence_length", 8));
        await w.Locale();
        await w.Money();
        await w.Finance(0);

        var vehicle = await w.Created("/api/v1/general/risk-objects",
            new { objectType = "VEHICLE", attributes = new { registration = "CA123456", vehicle_group = "G3", year = Today.Year - 2 } });
        var quote = await w.Created("/api/v1/general/quotes", new
        {
            productCode = GeneralProduct, proposerPartyId = Guid.CreateVersion7(), currency = "ZAR", periodStart = Today, periodEnd = Today.AddYears(1).AddDays(-1),
            risks = new[]
            {
                new
                {
                    riskObjectId = vehicle, sumInsured = 100_000m,
                    coverages = new object[] { new { coverageCode = "OWN_DAMAGE", sumInsured = 100_000m, excessScheduleCode = "MOT-EXC" }, new { coverageCode = "THEFT", sumInsured = 50_000m } },
                },
            },
        });
        await GeneralRate(w, GeneralRatingSubjects.Quote, quote, 100_000m);
        await w.Ok(await w.Maker.PostAsync($"/api/v1/general/quotes/{quote}/issue", null));
        await w.Ok(await w.Maker.PostAsync($"/api/v1/general/quotes/{quote}/accept", null));
        var proposal = await w.Created("/api/v1/general/proposals", new { quoteId = quote, declarations = new { claims_last_3_years = 0 } });
        await w.Ok(await w.Maker.PostAsync($"/api/v1/general/proposals/{proposal}/accept", null));
        var policy = await w.Created("/api/v1/general/policies", new { quoteId = quote, billingFrequency = "MONTHLY", collectionMethod = "DEBIT_ORDER" });
        await w.Factory.DrainOutbox();
        return (policy, vehicle);
    }

    private static readonly Guid Assessor = Guid.CreateVersion7();
    private static readonly Guid Repairer = Guid.CreateVersion7();

    private static async Task GeneralRate(World w, string subjectType, Guid subjectId, decimal sumInsured)
    {
        var calculated = await w.Maker.Send(HttpMethod.Post, "/api/v1/rating/calculations", new
        {
            requestRef = $"AE-{subjectId:N}"[..20], sourceDomain = GeneralRatingSubjects.SourceDomain, subjectType, subjectId, productCode = GeneralProduct, productVersion = 1,
            currency = "ZAR", frequency = "ANNUAL", values = new { sum_insured = sumInsured, vehicle_group = "G3" },
        }, idempotent: true);
        await w.Ok(calculated, HttpStatusCode.Created);
        await w.Factory.DrainOutbox();
    }

    private static async Task<Waiting> GeneralEndorsement(World w)
    {
        var (policy, vehicle) = await GeneralPolicy(w);
        var endorsement = await w.Created($"/api/v1/general/policies/{policy}/endorsements", new
        {
            endorsementType = "CHANGE_SI", effectiveDate = Today,
            changes = new[] { new { action = "ChangeRisk", riskObjectId = vehicle, sumInsured = 150_000m, coverages = new[] { new { coverageCode = "OWN_DAMAGE", sumInsured = 150_000m } } } },
        });
        await GeneralRate(w, GeneralRatingSubjects.Endorsement, endorsement, 150_000m);
        await w.Ok(await w.Maker.PostAsync($"/api/v1/general/endorsements/{endorsement}/submit", null));
        return new(GeneralApprovals.EndorsementBusinessRefType, endorsement,
            async () => (await w.Get($"/api/v1/general/endorsements/{endorsement}")).GetProperty("status").GetString()!);
    }

    /// <summary>Through the API: the policy is cancelled while the endorsement waits, so it no longer takes endorsements.</summary>
    private static async Task RefuseGeneralEndorsement(World w, Waiting waiting)
    {
        var policy = await w.Db.ScalarAsOwner<Guid>("SELECT policy_id FROM general.endorsement WHERE id = @e", ("e", waiting.BusinessRefId));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/general/policies/{policy}/cancel", new { reasonCode = "INS_REQUEST", effectiveDate = Today }));
    }

    private static async Task<Waiting> GeneralSettlement(World w)
    {
        var (claim, payee, account) = await GeneralClaimToSettle(w);
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/settlement", new
        {
            payeePartyId = payee, bankAccountId = account, reserveType = "INDEMNITY", decisionCode = "SETTLE", rationale = "Repair estimate within the assessed amount",
        }));
        return GeneralSettlementWaiting(w, claim);
    }

    /// <summary>A registered General claim with its reserve set and its assessment accepted, and a payee with a verified account: ready to settle.</summary>
    private static async Task<(Guid Claim, Guid Payee, Guid Account)> GeneralClaimToSettle(World w)
    {
        var (policy, vehicle) = await GeneralPolicy(w);
        var claim = await w.Created("/api/v1/general/claims", new
        {
            policyId = policy, riskObjectId = vehicle, coverageCode = "OWN_DAMAGE", lossDate = Today, causeCode = "COLLISION", perilCode = "ACC", description = "Rear-ended",
        });
        var number = (await (await w.Maker.PostAsync($"/api/v1/general/claims/{claim}/register", null)).Json()).GetProperty("claimNumber").GetString()!;
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/claims/claims/{number}/reserves",
            new { action = "Set", reserveType = "INDEMNITY", amount = 50_000m, currency = "ZAR", reason = "Assessed" }));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/assessor", new { assessorPartyId = Assessor }));
        await w.Factory.DrainOutbox();
        var assessment = (await w.Get($"/api/v1/general/claims/{claim}/assessments")).GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.PostAsync($"/api/v1/general/assessments/{assessment}/start", null));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/general/assessments/{assessment}/estimates", new { repairerPartyId = Repairer, amount = 41_000m }));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/general/assessments/{assessment}/report", new { assessedAmount = 40_000m }));
        await w.Ok(await w.Maker.PostAsync($"/api/v1/general/assessments/{assessment}/accept", null));
        var (payee, account) = await w.Payee("Repairs", "62000123450");
        return (claim, payee, account);
    }

    private static Waiting GeneralSettlementWaiting(World w, Guid claim)
    {
        async Task<string> State()
        {
            var view = await w.Get($"/api/v1/general/claims/{claim}");
            var settlement = view.GetProperty("settlement");
            return view.GetProperty("status").GetString() + (view.GetProperty("status").GetString() == "Approved" ? ""
                : settlement.ValueKind == JsonValueKind.Null ? "|no settlement" : settlement.GetProperty("pending").GetBoolean() ? "|settlement pending" : "|settlement not pending");
        }

        return new(GeneralApprovals.SettlementBusinessRefType, claim, State);
    }

    /// <summary>CLM-011: a registered General claim, declined, whose reopen is asked for; it opens with GET /general/claims/{id}, whose reopen.latestRejection shows the ending.</summary>
    private static async Task<Waiting> GeneralClaimReopen(World w)
    {
        var (policy, vehicle) = await GeneralPolicy(w);
        var claim = await w.Created("/api/v1/general/claims", new
        {
            policyId = policy, riskObjectId = vehicle, coverageCode = "OWN_DAMAGE", lossDate = Today, causeCode = "COLLISION", perilCode = "ACC", description = "Rear-ended",
        });
        await w.Ok(await w.Maker.PostAsync($"/api/v1/general/claims/{claim}/register", null));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/assessor", new { assessorPartyId = Assessor }));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/decline", new { decisionCode = "EXCLUDED", rationale = "Excluded peril" }));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/reopen", new { reason = "Fresh evidence from the assessor" }));

        async Task<string> State()
        {
            var view = await w.Get($"/api/v1/general/claims/{claim}");
            return view.GetProperty("status").GetString() + (view.GetProperty("reopen").GetProperty("pending").GetBoolean() ? "|reopen pending" : "|no reopen");
        }

        return new(GeneralApprovals.ReopenBusinessRefType, claim, State, async () => (await w.Get($"/api/v1/general/claims/{claim}")).GetProperty("reopen"));
    }

    /// <summary>No API clears a reopen waiting for approval but an upheld dispute, which withdraws it; an owner update stands for a request no longer waiting.</summary>
    private static Task RefuseGeneralClaimReopen(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE general.claim SET reopen_requested_by = NULL, reopen_requested_at = NULL WHERE tenant_id = @t AND id = @c",
            ("t", w.Tenant), ("c", waiting.BusinessRefId));

    /// <summary>
    /// No API changes a settlement waiting for approval (nor declines the claim meanwhile), so an owner update stands for
    /// one changed since it was submitted: its amount, which the approval's subject binds.
    /// </summary>
    private static Task RefuseGeneralSettlement(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE general.claim SET settlement_amount = settlement_amount - 1 WHERE tenant_id = @t AND id = @c", ("t", w.Tenant), ("c", waiting.BusinessRefId));

    // ---- Life --------------------------------------------------------------------------------------------------------------

    private const string LifeProduct = "AE-LTERM";

    private static readonly string[] LifePermissionSet =
    [
        LifePermissions.ProposalRead, LifePermissions.ProposalCreate, LifePermissions.ProposalUpdate, LifePermissions.UnderwritingRead, LifePermissions.UnderwritingUpdate,
        LifePermissions.UnderwritingWaive, LifePermissions.UnderwritingDecide, LifePermissions.PolicyRead, LifePermissions.PolicyCreate, LifePermissions.PolicyUpdate,
        LifePermissions.ClaimRead, LifePermissions.ClaimCreate, LifePermissions.ClaimUpdate, LifePermissions.ClaimDecide, RatingPermissions.CalculationCreate,
        RatingPermissions.CalculationRead, RulesPermissions.DecisionCreate, RulesPermissions.DecisionRead, BillingPermissions.AccountRead, BillingPermissions.InvoiceRead,
        PaymentPermissions.PaymentRead, PaymentPermissions.PayoutRead, PaymentPermissions.PayoutCreate, PaymentPermissions.PayoutRelease, PaymentPermissions.CallbackEndpointUpdate,
        ClaimsPermissions.ClaimRead, ClaimsPermissions.FinancialsRead, ClaimsPermissions.FinancialsUpdate, ClaimsPermissions.InstructionRead,
        ClaimsPermissions.InstructionRelease, FinancePermissions.JournalRead, FinancePermissions.PeriodUpdate, WorkflowPermissions.ApprovalRead,
        WorkflowPermissions.ApprovalApprove, IntegrationPermissions.DeadLetterRead, DocumentPermissions.DocumentRead, PartyPermissions.PartyCreate,
        PartyPermissions.BankAccountCreate, PartyPermissions.BankAccountRead, PartyPermissions.BankAccountVerify,
    ];

    /// <summary>The Life world of LifeProcessTests: a published term product, its rating, rules and Life configuration.</summary>
    private static async Task LifeWorld(World w)
    {
        // The maker (underwriter) decides standard terms alone up to 2 000 000 sum assured when the rules agree.
        await w.Seed("rules.cfg_authority_matrices", "EFFECTIVE", "AM-UW", ("role_code", w.MakerRole), ("product_code", LifeProduct), ("max_sum_assured", 2_000_000m),
            ("decision_types", new[] { "STD" }));
        await w.Seed("rules.cfg_acceptance_and_referral_rules", "EFFECTIVE", "UW-SA-LIMIT", ("rule_code", "UW-SA-LIMIT"), ("condition", "sum_assured > threshold"),
            ("threshold", 5_000_000m), ("outcome", "REFER"));
        // Life claims are approved within the claims authority limits by claim type; only the checker's role has one.
        await w.Seed("life.cfg_claims_authority_limits", "EFFECTIVE", "CAL-DEATH", ("role", w.ApproverRole), ("claim_type", "DEATH"), ("limit_value", 5_000_000m));
        await w.Db.ExecuteAsOwner("""
            INSERT INTO product.cfg_product_definitions_and_versions (tenant_id, id, code, version, effective_from, record_status, created_by, change_reason,
                                                                     product_code, domain, name, coverages, family_code, class_code, cover_starts_on,
                                                                     eligibility_ruleset_code)
            VALUES (@t, gen_random_uuid(), @p, 1, @from, 'PUBLISHED', 'seed', 'published', @p, 'LIFE', 'Term life', @coverages, 'LIFE-RISK', 'TERM', 'ISSUE', 'LTERM-ELIG')
            """, ("t", w.Tenant), ("p", LifeProduct), ("from", From), ("coverages", new[] { "DEATH", "DISABILITY" }));
        await w.Seed("document.ref_document_categories", "ACTIVE", "POLICY_SCHEDULE", ("category_code", "POLICY_SCHEDULE"), ("label", "Policy schedule"),
            ("classification", "PERSONAL"), ("domain", "ALL"), ("allowed_roles", Array.Empty<string>()));
        await w.Seed("document.cfg_document_templates", "EFFECTIVE", "TPL-LSCH", ("template_code", "TPL-LSCH"), ("language", "en"), ("document_type", "POLICY_SCHEDULE"),
            ("body_ref", "doc://templates/life-schedule/v1"), ("merge_fields", new[] { "policy_number", "sum_assured" }));
        await w.Seed("product.cfg_product_template_assignments", "EFFECTIVE", "TA-LSCH", ("product_code", LifeProduct), ("document_type", "POLICY_SCHEDULE"),
            ("template", "TPL-LSCH"), ("language", "en"));
        await w.Seed("rating.cfg_rating_factor_definitions", "EFFECTIVE", "SMOKER", ("factor_code", "SMOKER"), ("data_type", "CODE"), ("source_attribute", "smoker"));
        await w.Db.ExecuteAsOwner("""
            INSERT INTO rating.cfg_rating_tables (tenant_id, code, version, effective_from, record_status, created_by, change_reason, table_code, dimensions, values, interpolation)
            VALUES (@t, 'LTERM-BASE', 1, @from, 'EFFECTIVE', 'seed', 'seed', 'LTERM-BASE', ARRAY['SMOKER'], '[{"key":["NS"],"value":0.00045}]', 'NONE')
            """, ("t", w.Tenant), ("from", From));
        await w.Seed("rating.cfg_premium_parameters", "EFFECTIVE", "LTERM-P1", ("parameter_code", "LTERM-BASE"), ("product_version", $"{LifeProduct} v1"), ("value", 1m),
            ("unit", "FACTOR"));
        await w.Seed("rating.cfg_rounding_and_currency_precision_rules", "EFFECTIVE", "ZAR-2DP", ("rule_code", "ZAR-2DP"), ("currency", "ZAR"), ("step", 0.01m),
            ("method", "HALF_UP"), ("stage", "FINAL_PREMIUM"));
        await w.Seed("rules.cfg_eligibility_rule_sets", "EFFECTIVE", "LTERM-ADULT", ("ruleset_code", "LTERM-ELIG"), ("conditions", "age_next >= 18 AND age_next <= 65"),
            ("outcome", "ELIGIBLE"));
        await w.Seed("life.cfg_policy_numbering_schemes", "EFFECTIVE", "LIFE", ("product_line", "LIFE"), ("prefix", "LP"), ("sequence_length", 9));
        await w.Seed("life.cfg_nomination_rules", "EFFECTIVE", "NOM-LTERM", ("product_code", LifeProduct), ("max_beneficiaries", 5), ("min_share", 10m),
            ("allowed_relationships", new[] { "SPOUSE", "CHILD" }));
        foreach (var relationship in new[] { "SPOUSE", "CHILD" })
        {
            await w.Seed("life.ref_beneficiary_relationship_types", "ACTIVE", relationship, ("label", relationship));
        }

        await w.Seed("life.cfg_grace_period_rules", "EFFECTIVE", "GRACE-M", ("frequency", "MONTHLY"), ("grace_days", 30), ("cover_during_grace", true));
        await w.Seed("life.cfg_lapse_and_reinstatement_rules", "EFFECTIVE", "LAPSE-LTERM", ("product_code", LifeProduct), ("missed_payments_to_lapse", 2),
            ("reinstatement_window", TimeSpan.FromDays(180)), ("evidence_required", "DECLARATION"));
        await w.Seed("life.ref_underwriting_decision_codes", "ACTIVE", "STD", ("label", "Standard terms"), ("requires_terms", false));
        await w.Seed("life.ref_underwriting_decision_codes", "ACTIVE", "EXCL", ("label", "Accepted with an exclusion"), ("requires_terms", true));
        await w.Seed("life.ref_life_claim_types", "ACTIVE", "DEATH", ("label", "Death"), ("benefit_type", "DEATH"));
        await w.Db.SeedGlobalStatic("life.ref_cause_of_event_codes", "ACTIVE", "I21", Today.AddYears(-1), ("code_system", "ICD-10"), ("accidental", false));
        await w.Db.SeedGlobalStatic("life.ref_life_benefit_types", "ACTIVE", "DEATH", Today.AddDays(-30), ("label", "Death"), ("payout_type", "LUMP_SUM"));
        await w.Seed("claims.cfg_claim_numbering_schemes", "EFFECTIVE", "LIFE", ("domain", "LIFE"), ("prefix", "LIF"), ("sequence_length", 8));
        await w.Locale();
        await w.Money();
        await w.Finance(1, 0);
    }

    private static int AgeNext(DateOnly on)
    {
        var birth = new DateOnly(1985, 6, 15);
        return on.Year - birth.Year - (birth.AddYears(on.Year - birth.Year) > on ? 1 : 0) + 1;
    }

    /// <summary>A proposal quoted, found eligible and submitted; returns it and its underwriting case, in assessment.</summary>
    private static async Task<(Guid Proposal, Guid Case)> LifeCase(World w, Guid applicant, Guid spouse, DateOnly inception)
    {
        var proposal = await w.Created("/api/v1/life/proposals", new
        {
            productCode = LifeProduct, applicantPartyId = applicant, channelCode = "BRANCH", currency = "ZAR", inceptionDate = inception, frequency = "MONTHLY",
            collectionMethod = "DEBIT_ORDER",
            lives = new[] { new { partyId = applicant, lifeRole = "MAIN", smokerStatus = "NS" } },
            covers = new[]
            {
                new { insuredPartyId = applicant, benefitCode = "DEATH", sumAssured = 1_000_000m, termYears = 20 },
                new { insuredPartyId = applicant, benefitCode = "DISABILITY", sumAssured = 500_000m, termYears = 20 },
            },
            disclosures = new[] { new { insuredPartyId = applicant, questionCode = "SMOKE_12M", questionVersion = 1, answer = JsonSerializer.SerializeToElement(new { value = false }) } },
            nominations = new[] { new { partyId = spouse, relationshipCode = "SPOUSE", sharePct = 100m } },
        });
        await w.Ok(await w.Maker.Send(HttpMethod.Post, "/api/v1/rating/calculations", new
        {
            requestRef = $"L-{proposal:N}"[..20], sourceDomain = LifeSubjects.SourceDomain, subjectType = LifeSubjects.Proposal, subjectId = proposal, productCode = LifeProduct,
            productVersion = 1, currency = "ZAR", frequency = "MONTHLY", values = new { sum_insured = 1_500_000m, smoker = "NS" },
        }, idempotent: true), HttpStatusCode.Created);
        await w.Factory.DrainOutbox();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, "/api/v1/rules/decisions",
            new { kind = "Eligibility", code = "LTERM-ELIG", subjectType = LifeSubjects.Proposal, subjectId = proposal, inputs = new { age_next = AgeNext(inception) } },
            idempotent: true), HttpStatusCode.Created);
        await w.Factory.DrainOutbox();
        await w.Ok(await w.Maker.PostAsync($"/api/v1/life/proposals/{proposal}/submit", null));
        await w.Factory.DrainOutbox();
        var caseId = (await w.Get($"/api/v1/life/proposals/{proposal}/underwriting-case")).GetProperty("id").GetGuid();
        await w.Ok(await w.Maker.PostAsync($"/api/v1/life/underwriting-cases/{caseId}/start-assessment", null));
        return (proposal, caseId);
    }

    /// <summary>A decision against the rules (no rule outcome, an exclusion), so it is proposed for a second person (guide §4).</summary>
    private static async Task<Waiting> LifeUnderwriting(World w)
    {
        await LifeWorld(w);
        var (_, caseId) = await LifeCase(w, await w.Maker.RegisterPerson("Applicant"), await w.Maker.RegisterPerson("Spouse"), Today);
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/life/underwriting-cases/{caseId}/decision", new
        {
            outcome = "Accept", decisionCode = "EXCL", reason = "AVIATION",
            items = new[] { new { benefitCode = "DEATH", decisionCode = "EXCL", exclusionCode = "EXC-AVIATION" } },
        }));
        var url = $"/api/v1/life/underwriting-cases/{caseId}";

        async Task<string> State()
        {
            var view = await w.Get(url);
            return view.GetProperty("status").GetString() + (view.GetProperty("decisionPending").GetBoolean() ? "|decision pending" : "");
        }

        return new(LifeApprovals.UnderwritingBusinessRefType, caseId, State, () => w.Get(url));
    }

    /// <summary>
    /// No API changes a decision waiting for approval, so an owner update stands for one changed since it was submitted:
    /// its reason, which the approval's subject binds.
    /// </summary>
    private static Task RefuseLifeUnderwriting(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE life.underwriting_case SET decision_reason = 'CHANGED' WHERE tenant_id = @t AND id = @c", ("t", w.Tenant), ("c", waiting.BusinessRefId));

    /// <summary>A death claim on a policy in force, assessed at its 1 000 000 sum assured; its approval is above the maker's claims authority.</summary>
    private static async Task<Waiting> LifeClaim(World w)
    {
        await LifeWorld(w);
        var applicant = await w.Maker.RegisterPerson("Insured");
        var spouse = await w.Maker.RegisterPerson("Widow");
        var inception = Today.AddMonths(-1);
        var (proposal, caseId) = await LifeCase(w, applicant, spouse, inception);
        await w.Ok(await w.Maker.Send(HttpMethod.Post, "/api/v1/rules/decisions",
            new { kind = "Underwriting", code = LifeProduct, subjectType = LifeSubjects.UnderwritingCase, subjectId = caseId, inputs = new { sum_assured = 1_500_000m } },
            idempotent: true), HttpStatusCode.Created);
        await w.Factory.DrainOutbox();
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/life/underwriting-cases/{caseId}/decision", new { outcome = "Accept", decisionCode = "STD", reason = "STANDARD" }));
        await w.Factory.DrainOutbox();
        var policy = await w.Created("/api/v1/life/policies", new { proposalId = proposal });
        await w.Factory.DrainOutbox();
        var view = await w.Get($"/api/v1/life/policies/{policy}");
        var life = view.GetProperty("lives")[0].GetProperty("id").GetGuid();
        var death = view.GetProperty("benefits").EnumerateArray().Single(b => b.GetProperty("benefitCode").GetString() == "DEATH").GetProperty("id").GetGuid();

        var claim = await w.Created("/api/v1/life/claims", new { policyId = policy, claimType = "DEATH", eventDate = Today, causeCode = "I21", claimantPartyId = spouse, insuredLifeId = life });
        await w.Ok(await w.Maker.PostAsync($"/api/v1/life/claims/{claim}/register", null));
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/life/claims/{claim}/assessment", new { lines = new[] { new { policyBenefitId = death, amount = 1_000_000m } } }));
        var account = await w.Maker.AddVerifiedBankAccount(w.Checker, w.Factory, spouse, "4400112233");
        await w.Ok(await w.Maker.Send(HttpMethod.Post, $"/api/v1/life/claims/{claim}/approval", new
        {
            payees = new[] { new { partyId = spouse, bankAccountId = account, sharePct = 100m } }, reserveType = "INDEMNITY", decisionReason = "DEATH_PROVEN",
            rationale = "Death certificate verified; cause not excluded.",
        }));
        var url = $"/api/v1/life/claims/{claim}";

        async Task<string> State()
        {
            var claimView = await w.Get(url);
            return claimView.GetProperty("status").GetString() + (claimView.GetProperty("approvalPending").GetBoolean() ? "|approval pending" : "")
                + $"|payees {claimView.GetProperty("payees").GetArrayLength()}";
        }

        return new(LifeApprovals.ClaimBusinessRefType, claim, State, () => w.Get(url));
    }

    /// <summary>
    /// No API changes a claim's approval request while it waits, so an owner update stands for one changed since it was
    /// submitted: its reason, which the approval's subject binds.
    /// </summary>
    private static Task RefuseLifeClaim(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE life.claim SET decision_reason = 'CHANGED' WHERE tenant_id = @t AND id = @c", ("t", w.Tenant), ("c", waiting.BusinessRefId));

    // ---- Health ------------------------------------------------------------------------------------------------------------

    private static readonly string[] HealthPermissionSet =
    [
        HealthPermissions.SchemeRead, HealthPermissions.SchemeCreate, HealthPermissions.SchemeUpdate, HealthPermissions.MembershipRead, HealthPermissions.MembershipCreate,
        HealthPermissions.MembershipUpdate, HealthPermissions.EligibilityCheck, HealthPermissions.PreauthRead, HealthPermissions.PreauthCreate,
        HealthPermissions.PreauthReview, HealthPermissions.ClaimRead, HealthPermissions.ClaimCreate, HealthPermissions.ClaimUpdate, HealthPermissions.ClaimApprove,
        HealthPermissions.AccumulatorRead, HealthPermissions.CaseRead, HealthPermissions.CaseUpdate, HealthPermissions.RunRead, HealthPermissions.RunUpdate,
        BillingPermissions.AccountRead, BillingPermissions.InvoiceRead, PaymentPermissions.PaymentRead, PaymentPermissions.PayoutRead, PaymentPermissions.PayoutCreate,
        PaymentPermissions.PayoutRelease, PaymentPermissions.CallbackEndpointUpdate, FinancePermissions.JournalRead, FinancePermissions.PeriodUpdate,
        WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove, IntegrationPermissions.DeadLetterRead, PartyPermissions.PartyCreate,
        PartyPermissions.BankAccountCreate, PartyPermissions.BankAccountRead, PartyPermissions.BankAccountVerify,
    ];

    /// <summary>
    /// D-2: a member's GP claim adjudicated and approved for payment, in a run cut off and calculated (HealthProcessTests).
    /// After an ending other than approval, the run's claims leave it (payment_run_id NULL) for a new run.
    /// </summary>
    private static async Task<Waiting> ProviderPaymentRun(World w)
    {
        await w.Seed("health.mst_sponsor_register", "ACTIVE", "S-ACME", ("sponsor_code", "S-ACME"), ("party", Guid.CreateVersion7().ToString()), ("schemes", Array.Empty<string>()));
        await w.Seed("health.cfg_scheme_member_categories", "EFFECTIVE", "ALL_STAFF", ("category_code", "ALL_STAFF"), ("eligibility_rule", "employment_type = 'PERMANENT'"),
            ("plan", "HLT-CORE"));
        await w.Seed("health.cfg_member_numbering_schemes", "EFFECTIVE", "HM", ("prefix", "HM"), ("sequence_length", 9), ("dependant_suffix", "-01"));
        await w.Seed("health.cfg_health_waiting_period_rules", "EFFECTIVE", "WP-GEN", ("rule_code", "WP-GEN"), ("type", "GENERAL"), ("duration", TimeSpan.FromDays(90)),
            ("exceptions", new[] { "EMERGENCY" }));
        await w.Seed("health.cfg_plans_and_options", "EFFECTIVE", "HLT-CORE-A", ("plan_code", "HLT-CORE"), ("option_code", "A"), ("benefit_schedule", "BS-CORE"),
            ("network", "NET-A"), ("reference_tariff_schedule_code", "REF"), ("benefit_year", "CALENDAR"));
        await w.Seed("health.cfg_network_definitions", "EFFECTIVE", "NET-A", ("network_code", "NET-A"), ("name", "Core network"), ("providers", new[] { "PR-1" }),
            ("plans", new[] { "HLT-CORE" }), ("tariff_schedule_code", "NET-1"));
        await w.Seed("health.cfg_payment_run_calendars", "EFFECTIVE", "PRV-WEEKLY", ("run_code", "PRV-WEEKLY"), ("frequency", "WEEKLY"), ("cut_off", "Wednesday 12:00"),
            ("calendar", "ZA-OFFICE"));
        await w.Db.ExecuteAsOwner("""
            INSERT INTO health.cfg_claim_format_definitions (tenant_id, code, version, effective_from, record_status, created_by, change_reason, format_code, field_mapping, transport)
            VALUES (@t, 'API', 1, @from, 'EFFECTIVE', 'seed', 'seed', 'API', '{}', 'API')
            """, ("t", w.Tenant), ("from", From));
        await w.Seed("health.cfg_benefit_category_mappings", "EFFECTIVE", "M-GP", ("code_system", "NRPL"), ("code_from", "0190"), ("code_to", "0199"),
            ("benefit_category", "GP_VISITS"));
        await w.Seed("health.cfg_limit_definitions", "EFFECTIVE", "LIM-GP-FAM", ("benefit", "GP_VISITS"), ("period", "ANNUAL"), ("amount", 2_000m), ("basis", "PER_FAMILY"));
        await w.Seed("health.cfg_tariff_schedules", "EFFECTIVE", "CON-1-0190", ("tariff_code", "0190"), ("price", 500m), ("schedule_code", "CON-1"));
        await w.Seed("health.cfg_tariff_schedules", "EFFECTIVE", "REF-0190", ("tariff_code", "0190"), ("price", 400m), ("schedule_code", "REF"));
        await w.Db.SeedGlobalStatic("health.ref_procedure_and_service_codes", "ACTIVE", "0190", From, ("code_system", "NRPL"), ("active", true));
        await w.Locale();
        await w.Money();
        await w.Finance(0);

        var scheme = await w.Created("/api/v1/health/schemes", new { sponsorCode = "S-ACME", startDate = Today.AddYears(-1), renewalDate = Today.AddMonths(6), currency = "ZAR" });
        var principal = await w.Maker.RegisterPerson("Claimant");
        var membership = await w.Created("/api/v1/health/memberships", new
        {
            principalPartyId = principal, schemeId = scheme, memberCategory = "ALL_STAFF", planCode = "HLT-CORE", optionCode = "A", startDate = Today.AddMonths(-6),
            currency = "ZAR", collectionMethod = "DEBIT_ORDER", facts = new { employment_type = "PERMANENT" },
        });
        await w.Maker.AddVerifiedBankAccount(w.Checker, w.Factory, principal, "5500112233");
        var claim = await w.Created("/api/v1/health/claims", new
        {
            source = "MEMBER", membershipId = membership, patientPartyId = principal, serviceDate = Today.AddDays(-3), formatCode = "API", currency = "ZAR",
            lines = new[] { new { tariffCode = "0190", quantity = 1, claimedAmount = 650m } },
        });
        await w.Ok(await w.Maker.PostAsync($"/api/v1/health/claims/{claim}/validate", null));
        await w.Ok(await w.Maker.PostAsync($"/api/v1/health/claims/{claim}/adjudicate", null));
        await w.Ok(await w.Maker.PostAsync($"/api/v1/health/claims/{claim}/approve", null));
        var run = await w.Created("/api/v1/health/payment-runs", new { runCode = "PRV-WEEKLY", currency = "ZAR" });
        await w.Ok(await w.Maker.PostAsync($"/api/v1/health/payment-runs/{run}/cut-off", null));
        await w.Ok(await w.Maker.PostAsync($"/api/v1/health/payment-runs/{run}/calculate", null));
        (await w.Db.ScalarAsOwner<Guid?>("SELECT payment_run_id FROM health.medical_claim WHERE id = @c", ("c", claim))).ShouldBe(run);
        var url = $"/api/v1/health/payment-runs/{run}";

        async Task<IReadOnlyList<string>> After(string ending)
        {
            if (ending == Approved)
            {
                return [];
            }

            var inRun = await w.Db.ScalarAsOwner<Guid?>("SELECT payment_run_id FROM health.medical_claim WHERE id = @c", ("c", claim));
            return inRun is null ? [] : [$"D-2: the claim is still in run {inRun}"];
        }

        return new(HealthApprovals.RunBusinessRefType, run, async () => (await w.Get(url)).GetProperty("status").GetString()!, () => w.Get(url), After);
    }

    /// <summary>
    /// D-5: the run's total changes after it was calculated, so the granted approval is for another subject. No API changes a
    /// calculated run, so an owner SQL update stands in for the change.
    /// </summary>
    private static Task RefuseProviderPaymentRun(World w, Waiting waiting) =>
        w.Db.ExecuteAsOwner("UPDATE health.provider_payment_run SET total_amount = total_amount + 1 WHERE tenant_id = @t AND id = @id", ("t", w.Tenant),
            ("id", waiting.BusinessRefId));
}

/// <summary>Approval endings (OQ-113) and refused grants (D-5) of money movements: payments, refunds, payouts, runs, statements and periods.</summary>
public sealed class ApprovalEndingsMoneyTests(DatabaseFixture fixture) : ApprovalEndings(fixture)
{
    public static TheoryData<string, string> Rows => RowsOf(Family.Money);

    public static TheoryData<string> Types => TypesOf(Family.Money);

    [Theory]
    [MemberData(nameof(Rows))]
    public Task EveryEnding_LeavesTheRecordInItsDefinedState_NeverWaitingForGood_OQ113(string approvalType, string ending) => EveryEnding(approvalType, ending);

    /// <summary>OQ-203 item 4 (Ade, 26 November 2026): each read by ID this family's approvals open has its record's existing guard; without access, 404.</summary>
    [Theory]
    [InlineData("PERIOD_REOPEN")]
    public Task ItsRecordById_IsNotFoundWithoutAccess_AsItsExistingRead_OQ203_F103(string approvalType) => ItsRecordById_IsGuardedAsItsExistingRead(approvalType);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AGrantTheRecordWillNotTake_Parks_IsMarkedNotApplied_AndTellsTheRequester_D5(string approvalType) => AGrantTheRecordWillNotTake(approvalType);

    [Fact]
    public Task ARefusedGrant_OnceTheRecordIsPutRight_AndTheParkedDeliveryRetried_IsApprovedAgain_D5() => ARefusedGrantPutRight();

    [Fact]
    public Task ARejectionItsRecordWouldNotTake_ShowsOnTheApproval_UntilTheDeliveryIsDiscarded_DE024() => ARejectionTheRecordWouldNotTake();
}

/// <summary>Approval endings (OQ-113) and refused grants (D-5) of claims, underwriting, endorsements and product publication.</summary>
public sealed class ApprovalEndingsClaimsTests(DatabaseFixture fixture) : ApprovalEndings(fixture)
{
    public static TheoryData<string, string> Rows => RowsOf(Family.ClaimsAndUnderwriting);

    public static TheoryData<string> Types => TypesOf(Family.ClaimsAndUnderwriting);

    [Theory]
    [MemberData(nameof(Rows))]
    public Task EveryEnding_LeavesTheRecordInItsDefinedState_NeverWaitingForGood_OQ113(string approvalType, string ending) => EveryEnding(approvalType, ending);

    /// <summary>OQ-203 item 4 (Ade, 26 November 2026): each read by ID this family's approvals open has its record's existing guard; without access, 404.</summary>
    [Theory]
    [InlineData("PRODUCT_PUBLICATION")]
    public Task ItsRecordById_IsNotFoundWithoutAccess_AsItsExistingRead_OQ203_F103(string approvalType) => ItsRecordById_IsGuardedAsItsExistingRead(approvalType);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AGrantTheRecordWillNotTake_Parks_IsMarkedNotApplied_AndTellsTheRequester_D5(string approvalType) => AGrantTheRecordWillNotTake(approvalType);

    [Fact]
    public Task ASettlementsApprovalCategory_ChoosesItsLevels_AndTheClaimWaitsForTheLast_CLM007_WFL006() => ASettlementsCategory_ChoosesItsApprovalLevels();

    [Fact]
    public Task ReopeningAClosedClaim_WaitsForASecondPersonsApproval_AndTheClaimShowsItsPremiumPositionAndRemainingLimit_CLM011_CLM013() =>
        AClaimsReopen_WaitsForASecondPerson_AndTheClaimShowsItsFigures();

    [Fact]
    public Task AReopenRequest_NeedsAReasonOfAtMost500Characters_ShownToTheChecker_AndKeptInTheAuditTrail_CLM011() =>
        AReopenRequest_GivesAReason_ShownToTheCheckerAndAudited();
}

/// <summary>Approval endings (OQ-113) and refused grants (D-5) of access, parties and static data.</summary>
public sealed class ApprovalEndingsAccessTests(DatabaseFixture fixture) : ApprovalEndings(fixture)
{
    public static TheoryData<string, string> Rows => RowsOf(Family.AccessPartiesAndStaticData);

    public static TheoryData<string> Types => TypesOf(Family.AccessPartiesAndStaticData);

    [Theory]
    [MemberData(nameof(Rows))]
    public Task EveryEnding_LeavesTheRecordInItsDefinedState_NeverWaitingForGood_OQ113(string approvalType, string ending) => EveryEnding(approvalType, ending);

    /// <summary>OQ-203 item 4 (Ade, 26 November 2026): each read by ID this family's approvals open has its record's existing guard; without access, 404.</summary>
    [Theory]
    [InlineData("BANK_ACCOUNT_VERIFICATION")]
    [InlineData("PRIVILEGED_ROLE")]
    [InlineData("EXTERNAL_SUBJECT_LINK")]
    public Task ItsRecordById_IsNotFoundWithoutAccess_AsItsExistingRead_OQ203_F103(string approvalType) => ItsRecordById_IsGuardedAsItsExistingRead(approvalType);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AGrantTheRecordWillNotTake_Parks_IsMarkedNotApplied_AndTellsTheRequester_D5(string approvalType) => AGrantTheRecordWillNotTake(approvalType);

    [Fact]
    public Task TheDataProtectionOfficer_DecidesAPartyMatch_ButCannotEditAParty_DE002() => TheDataProtectionOfficer_DecidesAPartyMatch_ButCannotEditAParty();
}

/// <summary>Approval endings (OQ-113) and refused grants (D-5) of legal hold releases; and the guard that splits the table.</summary>
public sealed class ApprovalEndingsHoldTests(DatabaseFixture fixture) : ApprovalEndings(fixture)
{
    public static TheoryData<string, string> Rows => RowsOf(Family.LegalHolds);

    public static TheoryData<string> Types => TypesOf(Family.LegalHolds);

    [Theory]
    [MemberData(nameof(Rows))]
    public Task EveryEnding_LeavesTheRecordInItsDefinedState_NeverWaitingForGood_OQ113(string approvalType, string ending) => EveryEnding(approvalType, ending);

    /// <summary>OQ-203 item 4 (Ade, 26 November 2026): each read by ID this family's approvals open has its record's existing guard; without access, 404.</summary>
    [Theory]
    [InlineData("LEGAL_HOLD_RELEASE/DOCUMENT_LEGAL_HOLD")]
    [InlineData("LEGAL_HOLD_RELEASE/SEARCH_LOG_HOLD")]
    public Task ItsRecordById_IsNotFoundWithoutAccess_AsItsExistingRead_OQ203_F103(string approvalType) => ItsRecordById_IsGuardedAsItsExistingRead(approvalType);

    [Theory]
    [MemberData(nameof(Types))]
    public Task AGrantTheRecordWillNotTake_Parks_IsMarkedNotApplied_AndTellsTheRequester_D5(string approvalType) => AGrantTheRecordWillNotTake(approvalType);

    /// <summary>Every approval type in the table runs in exactly one family's class, so splitting the table drops no row.</summary>
    [Fact]
    public void EveryApprovalType_IsInExactlyOneFamily()
    {
        AllTypes.Where(t => FamilyOf(t) is null).ShouldBeEmpty("an approval type in no family runs in no class");
        Enum.GetValues<Family>().Sum(f => RowsOf(f).Count).ShouldBe(AllTypes.Count * 4);
    }
}
