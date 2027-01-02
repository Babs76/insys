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
/// Multi-level approvals (WFL-006, WFL-007, CLM-007; A-001 design note (g); OQ-232 slice 1), through the whole host: the levels an approval needs come
/// from the tenant's bands when it is requested; each level is decided by another person within authority; it stays waiting until the last level
/// approves; each level's decision is its own insert-only record, which the requester and checkers see.
/// </summary>
public sealed class MultiLevelApprovalTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Approvals = "/api/v1/workflow/approvals";
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly string[] Permissions =
    [
        WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove, WorkflowPermissions.OwnApprovalRead, WorkflowPermissions.OwnApprovalWithdraw,
    ];

    private InsysApiFactory _factory = null!;
    private Guid _tenant;
    private string _suffix = "";
    private Guid _maker;
    private readonly Dictionary<string, Guid> _checkers = [];

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        var db = fixture.Database;
        _suffix = Guid.NewGuid().ToString("N")[..8];
        _tenant = Guid.CreateVersion7();
        var code = "ML" + _suffix.ToUpperInvariant();
        await db.SeedTenant(_tenant, code);
        await db.SeedStatic(_tenant, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", Today.AddDays(-30), ("tenant", code), ("base_currency", "ZAR"),
            ("languages", new[] { "en" }), ("default_language", "en"), ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        _maker = await db.UserWithPermissions(_tenant, $"ml-maker-{_suffix}", Permissions);
        var approver = await db.RoleWithPermissions(_tenant);
        foreach (var name in new[] { "first", "second", "third" })
        {
            _checkers[name] = await db.UserWithPermissions(_tenant, $"ml-{name}-{_suffix}", Permissions);
            await db.AssignRole(_tenant, _checkers[name], approver);
        }

        await db.SeedStatic(_tenant, "workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", $"AUTH-{_suffix}", Today.AddDays(-30), ("role_code", approver),
            ("transaction_type", GeneralApprovals.SettlementApprovalType), ("limit_value", 10_000_000m), ("delegation_allowed", false));
        // The tenant's bands for settlements: one level below 100,000, two from it; a cash in lieu settlement three levels from 0.
        await Band("ANY-0", null, 0m, 1);
        await Band("ANY-100K", null, 100_000m, 2);
        await Band("CIL-0", "CASH_IN_LIEU", 0m, 3);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private HttpClient Client(string user) => _factory.ClientFor(_tenant, user == "maker" ? $"ml-maker-{_suffix}" : $"ml-{user}-{_suffix}");

    [Fact]
    public async Task AnApproval_StaysWaitingUntilItsLastLevelApproves_EachLevelByAnotherPerson_AndEveryoneSeesEachLevel_WFL006_WFL007()
    {
        var id = await Requested(150_000m, "ZAR");
        var url = $"{Approvals}/{id}";
        var read = await (await Client("first").GetAsync(url)).Json();
        (read.GetProperty("requiredLevels").GetInt32(), read.GetProperty("approvedLevels").GetInt32()).ShouldBe((2, 0));
        read.GetProperty("levels").GetArrayLength().ShouldBe(0);

        // The first level: still waiting, with a new version, and no grant yet.
        var first = await Client("first").Send(HttpMethod.Post, $"{url}/approve", new { reason = "Within the assessment" }, ifMatch: "\"1\"");
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent, await first.Content.ReadAsStringAsync());
        first.Headers.ETag!.Tag.ShouldBe("\"2\"");
        var waiting = await (await Client("second").GetAsync(url)).Json();
        waiting.GetProperty("status").GetString().ShouldBe("Requested");
        waiting.GetProperty("approvedLevels").GetInt32().ShouldBe(1);
        waiting.GetProperty("checkerId").ValueKind.ShouldBe(JsonValueKind.Null);
        var level = waiting.GetProperty("levels").EnumerateArray().Single();
        (level.GetProperty("level").GetInt32(), level.GetProperty("checkerId").GetGuid(), level.GetProperty("decision").GetString(), level.GetProperty("reason").GetString())
            .ShouldBe((1, _checkers["first"], "APPROVED", "Within the assessment"));
        await _factory.DrainOutbox();
        (await Granted(id)).ShouldBe(0);

        // SRS-002: the first level's checker can't decide the next level; it leaves their decidable list, and stays in another checker's.
        var mine = (await (await Client("first").GetAsync(url)).Json()).GetProperty("myDecision");
        (mine.GetProperty("canApprove").GetBoolean(), mine.GetProperty("refusalCode").GetString()).ShouldBe((false, "MAKER_CHECKER_SAME_PERSON"));
        var again = await Client("first").Send(HttpMethod.Post, $"{url}/approve", ifMatch: "\"2\"");
        again.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await again.Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await Decidable("first")).ShouldNotContain(id);
        (await Decidable("second")).ShouldContain(id);
        (await Decidable("maker")).ShouldNotContain(id);

        // The last level grants it, once.
        var second = await Client("second").Send(HttpMethod.Post, $"{url}/approve", ifMatch: "\"2\"");
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent, await second.Content.ReadAsStringAsync());
        var approved = await (await Client("second").GetAsync(url)).Json();
        approved.GetProperty("status").GetString().ShouldBe("Approved");
        approved.GetProperty("checkerId").GetGuid().ShouldBe(_checkers["second"]);
        await _factory.DrainOutbox();
        (await Granted(id)).ShouldBe(1);

        // WFL-007: the requester sees each level's outcome among their own requests.
        var own = await (await Client("maker").GetAsync($"{Approvals}/mine/{id}")).Json();
        own.GetProperty("levels").EnumerateArray().Select(l => (l.GetProperty("level").GetInt32(), l.GetProperty("checkerId").GetGuid(), l.GetProperty("decision").GetString()))
            .ShouldBe([(1, _checkers["first"], "APPROVED"), (2, _checkers["second"], "APPROVED")]);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.approval_level WHERE tenant_id = @t AND approval_id = @a", ("t", _tenant), ("a", id)))
            .ShouldBe(2);
    }

    [Fact]
    public async Task ARejectionAtALaterLevel_EndsTheApproval_AndKeepsTheEarlierLevel_WFL006()
    {
        var id = await Requested(150_000m, "ZAR");
        var url = $"{Approvals}/{id}";
        (await Client("first").Send(HttpMethod.Post, $"{url}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var rejected = await Client("second").Send(HttpMethod.Post, $"{url}/reject", new { reason = "Above the repair estimate" }, ifMatch: "\"2\"");
        rejected.StatusCode.ShouldBe(HttpStatusCode.NoContent, await rejected.Content.ReadAsStringAsync());

        var view = await (await Client("maker").GetAsync($"{Approvals}/mine/{id}")).Json();
        view.GetProperty("status").GetString().ShouldBe("Rejected");
        view.GetProperty("levels").EnumerateArray().Select(l => (l.GetProperty("level").GetInt32(), l.GetProperty("decision").GetString()))
            .ShouldBe([(1, "APPROVED"), (2, "REJECTED")]);
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.outbox_event WHERE event_type = 'workflow.ApprovalRejected' AND aggregate_id = @id",
            ("id", id))).ShouldBe(1);
        var third = await Client("third").Send(HttpMethod.Post, $"{url}/approve", ifMatch: "\"3\"");
        third.StatusCode.ShouldNotBe(HttpStatusCode.NoContent);
    }

    /// <summary>WFL-006: below every band but the first, and with no band of its type, an approval needs one level, as every approval did before.</summary>
    [Fact]
    public async Task BelowTheBandAndWithoutBands_AnApprovalNeedsOneLevel_AsBefore_WFL006()
    {
        var small = await Requested(99_999.99m, "ZAR");
        (await Levels(small)).ShouldBe(1);
        (await Client("first").Send(HttpMethod.Post, $"{Approvals}/{small}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await (await Client("first").GetAsync($"{Approvals}/{small}")).Json()).GetProperty("status").GetString().ShouldBe("Approved");

        // An approval type with no band in force: one level whatever the amount.
        var other = await Requested(5_000_000m, "ZAR", approvalType: GeneralApprovals.EndorsementApprovalType, refType: GeneralApprovals.EndorsementBusinessRefType);
        (await Levels(other)).ShouldBe(1);
    }

    /// <summary>CLM-007: a category with bands of its own uses them; one without uses the type's bands for any category.</summary>
    [Fact]
    public async Task AClaimsApprovalsCategory_ChoosesItsOwnBands_WhereItHasAny_CLM007()
    {
        var cashInLieu = await Requested(10m, "ZAR", category: "CASH_IN_LIEU");
        (await Levels(cashInLieu)).ShouldBe(3);
        (await (await Client("first").GetAsync($"{Approvals}/{cashInLieu}")).Json()).GetProperty("category").GetString().ShouldBe("CASH_IN_LIEU");
        (await Levels(await Requested(150_000m, "ZAR", category: "REPAIR_AUTHORISATION"))).ShouldBe(2);
        (await Levels(await Requested(10m, "ZAR", category: "REPAIR_AUTHORISATION"))).ShouldBe(1);
    }

    /// <summary>OQ-232 item 1.5, X1: with no spot rate in force to the base currency, an amount in another currency takes the most levels of its bands.</summary>
    [Fact]
    public async Task AnAmountInAnotherCurrency_WithNoRateInForce_TakesTheMostLevelsOfItsBands_FailingClosed_WFL006()
    {
        (await Levels(await Requested(10m, "USD"))).ShouldBe(2);

        // Only a direct rate counts: the inverse (base to USD) is not inverted, and a rate dated after the business date is not used.
        await Rate("ZAR-USD", "ZAR", "USD", 0.055m, Today.AddDays(-5));
        await Rate("USD-ZAR-LATER", "USD", "ZAR", 18m, Today.AddDays(1));
        (await Levels(await Requested(10m, "USD"))).ShouldBe(2);
    }

    /// <summary>
    /// Note (g), X1 (OQ-232 item 1.5): an amount in another currency gets the levels of its base-currency equivalent, at Finance's spot rate in force on
    /// the business date (the latest rated on or before it), never a later one; a category's own bands apply as in the base currency (CLM-007).
    /// </summary>
    [Fact]
    public async Task AnAmountInAnotherCurrency_GetsTheLevelsOfItsBaseCurrencyEquivalent_AtTheBusinessDatesRate_WFL006_CLM007()
    {
        await Rate("USD-ZAR-OLD", "USD", "ZAR", 17m, Today.AddDays(-20));
        await Rate("USD-ZAR", "USD", "ZAR", 18m, Today.AddDays(-5));
        await Rate("USD-ZAR-LATER", "USD", "ZAR", 20m, Today.AddDays(3));

        // 5,500 USD is 99,000 ZAR at 18 (one level), though 110,000 at the later 20; 6,000 USD is 108,000 ZAR (two levels).
        (await Levels(await Requested(5_500m, "USD"))).ShouldBe(1);
        (await Levels(await Requested(6_000m, "USD"))).ShouldBe(2);
        (await Levels(await Requested(6_000m, "USD", category: "REPAIR_AUTHORISATION"))).ShouldBe(2);
        (await Levels(await Requested(10m, "USD", category: "CASH_IN_LIEU"))).ShouldBe(3);
    }

    /// <summary>The bands' rows are tenant static data, and each level's decision is insert-only for Workflow's role, under forced row-level security.</summary>
    [Fact]
    public async Task EachLevelsDecision_IsInsertOnly_UnderForcedRowLevelSecurity_WFL006()
    {
        foreach (var privilege in new[] { "UPDATE", "DELETE" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_workflow', 'workflow.approval_level', '{privilege}')")).ShouldBeFalse(privilege);
        }

        (await fixture.Database.ScalarAsOwner<bool>("SELECT has_table_privilege('insys_workflow', 'workflow.approval_level', 'INSERT')")).ShouldBeTrue();
        foreach (var table in new[] { "workflow.approval_level", "workflow.cfg_approval_levels", "claims.ref_claim_approval_categories" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT relforcerowsecurity FROM pg_class WHERE oid = '{table}'::regclass")).ShouldBeTrue(table);
        }

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM claims.ref_claim_approval_categories WHERE tenant_id IS NULL AND record_status = 'ACTIVE'"))
            .ShouldBe(3);
    }

    private Task Band(string code, string? category, decimal from, int levels) =>
        fixture.Database.SeedStatic(_tenant, "workflow.cfg_approval_levels", "EFFECTIVE", $"{code}-{_suffix}", Today.AddDays(-30),
            ("approval_type", GeneralApprovals.SettlementApprovalType), ("approval_category", (object?)category ?? DBNull.Value), ("amount_from", from), ("levels", levels));

    private Task Rate(string code, string from, string to, decimal rate, DateOnly rateDate) =>
        fixture.Database.SeedStatic(_tenant, "finance.ref_exchange_rates_and_rate_types", "ACTIVE", $"{code}-{_suffix}", Today.AddDays(-30),
            ("rate_type", "SPOT"), ("from_currency", from), ("to_currency", to), ("rate", rate), ("rate_date", rateDate), ("source", "TEST"));

    /// <summary>Delivers an ApprovalRequested to Workflow as the outbox would; returns the approval's ID.</summary>
    private async Task<Guid> Requested(decimal amount, string currency, string? category = null, string approvalType = GeneralApprovals.SettlementApprovalType,
        string refType = GeneralApprovals.SettlementBusinessRefType)
    {
        var refId = Guid.CreateVersion7();
        var requested = new ApprovalRequested(refType, refId, approvalType, _maker, amount, currency, "Multi-level test", Category: category);
        var envelope = new EventEnvelope(Guid.CreateVersion7(), _tenant, "workflow.ApprovalRequested", 1, DateTimeOffset.UtcNow, "MultiLevelTest", refId, Guid.CreateVersion7(),
            null, JsonSerializer.SerializeToElement(requested, JsonSerializerOptions.Web));
        await _factory.Services.GetRequiredService<IEventBus>().Publish(envelope, CancellationToken.None);
        return await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_id = @r", ("t", _tenant), ("r", refId));
    }

    private Task<int> Levels(Guid approval) =>
        fixture.Database.ScalarAsOwner<int>("SELECT required_levels FROM workflow.approval WHERE id = @a", ("a", approval));

    private Task<long> Granted(Guid approval) =>
        fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM workflow.outbox_event WHERE event_type = 'workflow.ApprovalGranted' AND aggregate_id = @id", ("id", approval));

    private async Task<List<Guid>> Decidable(string user) =>
        (await (await Client(user).GetAsync($"{Approvals}?decidable=true&limit=200")).Json()).GetProperty("items").EnumerateArray().Select(a => a.GetProperty("id").GetGuid())
        .ToList();
}
