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
using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Contracts.Approvals;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.Communications.Contracts;
using Insys.Communications.Infrastructure;
using Insys.Communications.Infrastructure.Channels;
using Insys.General.Contracts;
using Insys.Workflow.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Insys.IntegrationTests;

/// <summary>
/// WFL-007 (Ade's decisions record of 2 January 2027, row Slice 2; X2; OQ-232 slice 2): approvers and requesters are emailed as well as shown in the
/// inbox. The approvers of the waiting level are everyone with the authority, scope and function to decide it, found by the inbox's own rules; the
/// requester is never told as an approver; a role's queue address replaces its users; a user who turned a type off gets no email of it, but the inbox
/// still shows the approval; no email address is ever logged or put in an event; another tenant's events reach nobody here.
/// </summary>
public sealed class ApprovalEmailTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Approvals = "/api/v1/workflow/approvals";
    private const string QueueAddress = "claims.queue@insurer.test";
    private static readonly DateOnly From = TestClock.Today.AddDays(-30);
    private static readonly string[] ApproverPermissions =
    [
        WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove, WorkflowPermissions.OwnApprovalRead, WorkflowPermissions.OwnApprovalWithdraw,
        CommunicationPermissions.OwnEmailPreferenceRead, CommunicationPermissions.OwnEmailPreferenceUpdate,
    ];

    private InsysApiFactory _factory = null!;
    private World _w = null!;

    /// <summary>One tenant for the class: its users and roles, seeded once (principals are cached per day).</summary>
    private sealed record World(Guid Tenant, string Suffix, IReadOnlyDictionary<string, Guid> Users, string QueueRole, ConcurrentQueue<string> Logs);

    public async ValueTask InitializeAsync()
    {
        var shared = await fixture.Shared("approval-emails", async () =>
        {
            var logs = new CapturedLogs();
            var factory = await new InsysApiFactory(fixture.Database, logs: logs).Warm();
            return Tuple.Create(factory, await Seed(logs.Messages));
        });
        (_factory, _w) = (shared.Item1, shared.Item2);
    }

    public ValueTask DisposeAsync()
    {
        Outbox().Clear();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task EachLevelsApprovers_AreEmailed_NotThoseWithoutAuthorityScopeOrFunction_NorTheRequester_AndTheRequesterIsToldEachOutcome_WFL007()
    {
        var id = await Requested(150_000m);
        await _factory.DrainOutbox();

        // Level 1 of 2: every user who could decide it, and nobody else; the maker holds the authority too, but is never told as an approver.
        (await Recipients(id, NotificationTypes.ApprovalRequested)).ShouldBe(Users("first", "second"), ignoreOrder: true);
        (await Decidable("first")).ShouldContain(id, "the inbox shows it as well");
        var values = await MergeValues(id, NotificationTypes.ApprovalRequested, User("first"));
        (values.GetProperty("approval_type").GetString(), values.GetProperty("level").GetString(), values.GetProperty("required_levels").GetString())
            .ShouldBe((GeneralApprovals.SettlementApprovalType, "1", "2"));

        // The first level approves: the requester is told, and the second level's approvers: not the first level's checker, who can't decide it.
        (await Client("first").Send(HttpMethod.Post, $"{Approvals}/{id}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        (await Recipients(id, NotificationTypes.ApprovalLevelDecided)).ShouldBe(Users("maker"));
        (await Recipients(id, NotificationTypes.ApprovalRequested)).ShouldBe(Users("first", "second", "second"), true, "level 2: only the second");

        // The last level grants it: the requester is told the decision.
        (await Client("second").Send(HttpMethod.Post, $"{Approvals}/{id}/approve", ifMatch: "\"2\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        (await Recipients(id, NotificationTypes.ApprovalDecided)).ShouldBe(Users("maker"));
        (await MergeValues(id, NotificationTypes.ApprovalDecided, User("maker"))).GetProperty("decision").GetString().ShouldBe("APPROVED");

        // Sent by email to the address Identity resolves, in the template's words.
        await Send();
        Outbox().Sent("EMAIL").ShouldContain(m => m.Message.Address == "maker@insurer.test" && m.Message.Subject == "Decided: APPROVED");
        Outbox().Sent("EMAIL").ShouldNotContain(m => m.Message.Address == "noauthority@insurer.test" || m.Message.Address == "outofscope@insurer.test"
                                                      || m.Message.Address == "nofunction@insurer.test");
    }

    [Fact]
    public async Task ARejection_IsEmailedToTheRequester_WithItsDecision_WFL007()
    {
        var id = await Requested(50_000m);
        await _factory.DrainOutbox();
        (await Client("second").Send(HttpMethod.Post, $"{Approvals}/{id}/reject", new { reason = "Over the estimate" }, ifMatch: "\"1\"")).StatusCode
            .ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
        (await Recipients(id, NotificationTypes.ApprovalDecided)).ShouldBe(Users("maker"));
        (await MergeValues(id, NotificationTypes.ApprovalDecided, User("maker"))).GetProperty("decision").GetString().ShouldBe("REJECTED");
        (await Recipients(id, NotificationTypes.ApprovalLevelDecided)).ShouldBeEmpty("a single level has no level email");
    }

    [Fact]
    public async Task ARolesQueueAddress_ReplacesItsUsers_WFL007()
    {
        var id = await Requested(50_000m);
        await _factory.DrainOutbox();

        // The queued user's role has a queue address: the queue is told once, instead of them; the others as before.
        (await Recipients(id, NotificationTypes.ApprovalRequested)).ShouldBe(Users("first", "second"), ignoreOrder: true);
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(recipient_queue_role, ',') FROM communication.notification WHERE tenant_id = @t AND source_id = @a AND type_code = @type
            """, ("t", _w.Tenant), ("a", id), ("type", NotificationTypes.ApprovalRequested))).ShouldBe(_w.QueueRole);

        await Send();
        Outbox().Sent("EMAIL").ShouldContain(m => m.Message.Address == QueueAddress);
        Outbox().Sent("EMAIL").ShouldNotContain(m => m.Message.Address == "queued@insurer.test");
        var row = await fixture.Database.ScalarAsOwner<string>(
            "SELECT status || '|' || coalesce(waiting_for, '') FROM communication.notification WHERE tenant_id = @t AND source_id = @a AND recipient_queue_role IS NOT NULL",
            ("t", _w.Tenant), ("a", id));
        row.ShouldBe("SENT|");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM communication.notification WHERE merge_values::text ILIKE '%claims.queue%'")).ShouldBe(0L);
    }

    [Fact]
    public async Task AUserWhoTurnedATypeOff_GetsNoEmailOfIt_ButTheInboxStillShowsTheApproval_WFL007()
    {
        var third = Client("third");
        var before = (await (await third.GetAsync("/api/v1/communications/my-email-preferences")).Json()).EnumerateArray().ToList();
        before.Select(p => p.GetProperty("typeCode").GetString()).ShouldBe([NotificationTypes.ApprovalRequested, NotificationTypes.ApprovalLevelDecided,
            NotificationTypes.ApprovalDecided]);
        before.ShouldAllBe(p => p.GetProperty("emailOn").GetBoolean());

        var off = await third.Send(HttpMethod.Put, $"/api/v1/communications/my-email-preferences/{NotificationTypes.ApprovalRequested}", new { emailOn = false });
        off.StatusCode.ShouldBe(HttpStatusCode.OK, await off.Content.ReadAsStringAsync());
        (await off.Json()).GetProperty("emailOn").GetBoolean().ShouldBeFalse();
        var notAllowed = await third.Send(HttpMethod.Put, "/api/v1/communications/my-email-preferences/CLAIM_STATUS", new { emailOn = false });
        notAllowed.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await notAllowed.Code()).ShouldBe("PREFERENCE_NOT_ALLOWED");
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND operation = 'SetMyEmailPreference' AND actor_id = @u",
            ("t", _w.Tenant), ("u", User("third").ToString()))).ShouldBe(1L, "audited");

        var id = await Endorsement();
        await _factory.DrainOutbox();
        (await Recipients(id, NotificationTypes.ApprovalRequested)).ShouldBe(Users("fourth"), false, "the third turned it off; the fourth, who can decide it too, is told");
        (await Decidable("third")).ShouldContain(id, "the inbox always shows the approval");

        // Another user's choice is theirs alone, and turning it back on sends the next one again.
        (await (await Client("first").GetAsync("/api/v1/communications/my-email-preferences")).Json()).EnumerateArray().ShouldAllBe(p => p.GetProperty("emailOn").GetBoolean());
        var on = await third.Send(HttpMethod.Put, $"/api/v1/communications/my-email-preferences/{NotificationTypes.ApprovalRequested}", new { emailOn = true },
            ifMatch: "\"1\"");
        on.StatusCode.ShouldBe(HttpStatusCode.OK, await on.Content.ReadAsStringAsync());
        var next = await Endorsement();
        await _factory.DrainOutbox();
        (await Recipients(next, NotificationTypes.ApprovalRequested)).ShouldBe(Users("third", "fourth"), ignoreOrder: true);
    }

    [Fact]
    public async Task AnotherTenantsApprovalEvents_ReachNobodyHere_AndNoAddressIsEverInALogOrAnEvent_WFL007()
    {
        var id = await Requested(50_000m);
        await _factory.DrainOutbox();
        (await Recipients(id, NotificationTypes.ApprovalRequested)).ShouldNotBeEmpty();

        // The same approval's event, forged in another tenant: under its row-level security the approval isn't found, so no one is told.
        var forged = new ApprovalOpened(id, GeneralApprovals.SettlementBusinessRefType, Guid.CreateVersion7(), GeneralApprovals.SettlementApprovalType, User("maker"), 1);
        await _factory.Services.GetRequiredService<IEventBus>().Publish(new EventEnvelope(Guid.CreateVersion7(), DatabaseFixture.TenantB, "workflow.ApprovalOpened", 1,
            DateTimeOffset.UtcNow, "Approval", id, Guid.CreateVersion7(), null, JsonSerializer.SerializeToElement(forged, ModuleDbContext.EventJson)), CancellationToken.None);
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM communication.notification WHERE tenant_id = @t AND source_id = @a",
            ("t", DatabaseFixture.TenantB), ("a", id))).ShouldBe(0L);

        await Send();
        foreach (var table in new[] { "workflow.outbox_event", "communication.outbox_event" })
        {
            (await fixture.Database.ScalarAsOwner<long>($"SELECT count(*) FROM {table} WHERE tenant_id = @t AND payload::text ILIKE '%@insurer.test%'", ("t", _w.Tenant)))
                .ShouldBe(0L, $"no address in {table}");
        }

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM communication.notification WHERE tenant_id = @t AND merge_values::text ILIKE '%@insurer.test%'",
            ("t", _w.Tenant))).ShouldBe(0L);
        _w.Logs.ShouldNotContain(m => m.Contains("@insurer.test", StringComparison.OrdinalIgnoreCase), "no address is ever logged");
    }

    /// <summary>
    /// OQ-246 item 2.8: beside the inbox the emails are optional; a tenant that hasn't configured one to be sent queues none, and parks nothing. Another type,
    /// unconfigured, still parks as before.
    /// </summary>
    [Fact]
    public async Task AnApprovalEmailWhoseTypeTheTenantHasntConfigured_IsNotQueued_AndParksNothing_WFL007()
    {
        var other = DatabaseFixture.TenantB;
        var user = await fixture.Database.UserWithPermissions(other, $"ae-unconfigured-{_w.Suffix}");
        var source = Guid.CreateVersion7();
        var request = NotificationRequested.ToUser(NotificationTypes.ApprovalRequested, user, NotificationSourceTypes.WorkflowApproval, source,
            new Dictionary<string, string> { ["approval_type"] = "CLAIM_SETTLEMENT" });
        var outcomes = await _factory.Services.GetRequiredService<IEventBus>().Deliver(new EventEnvelope(Guid.CreateVersion7(), other,
            "communication.NotificationRequested", 1, DateTimeOffset.UtcNow, "Approval", source, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(request, ModuleDbContext.EventJson)), CancellationToken.None);
        outcomes.ShouldAllBe(o => o.Status == DeliveryStatus.Processed);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM communication.notification WHERE tenant_id = @t AND source_id = @s", ("t", other), ("s", source)))
            .ShouldBe(0L);

        var staffNotice = NotificationRequested.ToUser("STAFF_UNCONFIGURED", user, "GENERAL_CLAIM", source, new Dictionary<string, string>());
        var parked = await _factory.Services.GetRequiredService<IEventBus>().Deliver(new EventEnvelope(Guid.CreateVersion7(), other, "communication.NotificationRequested",
            1, DateTimeOffset.UtcNow, "Test", Guid.CreateVersion7(), Guid.CreateVersion7(), null, JsonSerializer.SerializeToElement(staffNotice, ModuleDbContext.EventJson)),
            CancellationToken.None);
        parked.ShouldContain(o => o.Status == DeliveryStatus.Parked, "a notice that isn't an approval email parks without its type, as before");
    }

    // ---- The world -----------------------------------------------------------------------------------------------------------------

    private async Task<World> Seed(ConcurrentQueue<string> logs)
    {
        var db = fixture.Database;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenant = Guid.CreateVersion7();
        var code = "AE" + suffix.ToUpperInvariant();
        await db.SeedTenant(tenant, code);
        foreach (var (language, name) in new[] { ("en", "English"), ("fr", "French") })
        {
            await db.ExecuteAsOwner("""
                INSERT INTO refdata.ref_languages (code, version, effective_from, record_status, created_by, name)
                VALUES (@c, 1, @f, 'ACTIVE', 'seed', @n) ON CONFLICT DO NOTHING
                """, ("c", language), ("f", From), ("n", name));
        }

        async Task Row(string table, string rowCode, params (string Column, object Value)[] fields) => await db.SeedStatic(tenant, table, "EFFECTIVE", rowCode, From, fields);
        await Row("tenant.cfg_locale_defaults", "LOCALE", ("tenant", code), ("base_currency", "ZAR"), ("languages", new[] { "en", "fr" }), ("default_language", "en"),
            ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        await Row("communication.cfg_channel_providers", "PRV-EMAIL", ("channel", "EMAIL"), ("provider_code", "MAIL-1"), ("sender_identity", "noreply@sender.test"),
            ("enabled", true));
        foreach (var (type, subject) in new[]
                 {
                     (NotificationTypes.ApprovalRequested, "Waiting: {approval_type} level {level} of {required_levels}"),
                     (NotificationTypes.ApprovalLevelDecided, "Level {level} of {required_levels} approved"),
                     (NotificationTypes.ApprovalDecided, "Decided: {decision}"),
                 })
        {
            await Row("communication.cfg_notification_types", type, ("type_code", type), ("category", "SERVICE"), ("consent_purpose", DBNull.Value),
                ("channels", new[] { "EMAIL" }), ("portal_visible", false));
            await Row("communication.cfg_notification_templates", $"{type}-EMAIL-en", ("type_code", type), ("channel", "EMAIL"), ("language", "en"), ("subject", subject),
                ("body", "{approval_type} ({record_type})"));
        }

        // Two levels from 100,000 for settlements.
        foreach (var (band, from, levels) in new[] { ("ANY-0", 0m, 1), ("ANY-100K", 100_000m, 2) })
        {
            await Row("workflow.cfg_approval_levels", $"{band}-{suffix}", ("approval_type", GeneralApprovals.SettlementApprovalType), ("approval_category", DBNull.Value),
                ("amount_from", from), ("levels", levels));
        }

        // The approvers' role, with authority; a role without authority; one with authority but a product scope that doesn't cover the approval; one with
        // authority but without the approve function; and a role whose queue address replaces its users.
        var approver = await db.RoleWithPermissions(tenant, ApproverPermissions);
        var noAuthority = await db.RoleWithPermissions(tenant, ApproverPermissions);
        var scoped = await db.RoleWithPermissions(tenant, ApproverPermissions);
        var readOnly = await db.RoleWithPermissions(tenant, WorkflowPermissions.ApprovalRead, WorkflowPermissions.OwnApprovalRead);
        var queue = await db.RoleWithPermissions(tenant, ApproverPermissions);
        var endorser = await db.RoleWithPermissions(tenant, ApproverPermissions);
        foreach (var (role, type) in new[]
                 {
                     (approver, GeneralApprovals.SettlementApprovalType), (scoped, GeneralApprovals.SettlementApprovalType), (readOnly, GeneralApprovals.SettlementApprovalType),
                     (queue, GeneralApprovals.SettlementApprovalType), (endorser, GeneralApprovals.EndorsementApprovalType),
                 })
        {
            await Row("workflow.cfg_delegation_and_approval_authority", $"AUTH-{role}", ("role_code", role), ("transaction_type", type), ("limit_value", 10_000_000m),
                ("delegation_allowed", false));
        }

        await Row("communication.cfg_staff_queue_addresses", $"Q-{queue}", ("role_code", queue), ("email_address", QueueAddress), ("language", DBNull.Value));

        var users = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var (name, role) in new[]
                 {
                     ("maker", approver), ("first", approver), ("second", approver), ("noauthority", noAuthority), ("outofscope", scoped),
                     ("nofunction", readOnly), ("queued", queue), ("third", endorser), ("fourth", endorser),
                 })
        {
            var user = await db.UserWithPermissions(tenant, $"ae-{name}-{suffix}", WorkflowPermissions.OwnApprovalRead);
            await db.AssignRole(tenant, user, role);
            await db.ExecuteAsOwner("UPDATE iam.user_account SET email = @e WHERE tenant_id = @t AND id = @u", ("e", $"{name}@insurer.test"), ("t", tenant), ("u", user));
            if (role == scoped)
            {
                // F103: the assignment reaches one product only, which the approval's record isn't.
                await db.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY['GEN-OTHER'] WHERE tenant_id = @t AND user_id = @u AND role_code = @r",
                    ("t", tenant), ("u", user), ("r", role));
            }

            users[name] = user;
        }

        return new World(tenant, suffix, users, queue, logs);
    }

    private Guid User(string name) => _w.Users[name];

    private Guid[] Users(params string[] names) => [.. names.Select(User)];

    private HttpClient Client(string name) => _factory.ClientFor(_w.Tenant, $"ae-{name}-{_w.Suffix}");

    /// <summary>An endorsement's approval (decided by the third and fourth users only), asked for by the maker.</summary>
    private Task<Guid> Endorsement() => Requested(1_000m, GeneralApprovals.EndorsementApprovalType, GeneralApprovals.EndorsementBusinessRefType);

    /// <summary>An approval (a settlement's by default), asked for by the maker, delivered to Workflow as the outbox would; returns its ID.</summary>
    private async Task<Guid> Requested(decimal amount, string approvalType = GeneralApprovals.SettlementApprovalType,
        string refType = GeneralApprovals.SettlementBusinessRefType)
    {
        var refId = Guid.CreateVersion7();
        var requested = new ApprovalRequested(refType, refId, approvalType, User("maker"), amount, "ZAR", "Approval emails test");
        await _factory.Services.GetRequiredService<IEventBus>().Publish(new EventEnvelope(Guid.CreateVersion7(), _w.Tenant, "workflow.ApprovalRequested", 1,
            DateTimeOffset.UtcNow, "ApprovalEmailTest", refId, Guid.CreateVersion7(), null, JsonSerializer.SerializeToElement(requested, JsonSerializerOptions.Web)),
            CancellationToken.None);
        return await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_id = @r", ("t", _w.Tenant), ("r", refId));
    }

    /// <summary>The users a notice of the type about the approval was queued for, one entry per notice.</summary>
    private async Task<List<Guid>> Recipients(Guid approval, string type)
    {
        var joined = await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(recipient_user_id::text, ',' ORDER BY id) FROM communication.notification
            WHERE tenant_id = @t AND source_type = 'WORKFLOW_APPROVAL' AND source_id = @a AND type_code = @type AND recipient_user_id IS NOT NULL
            """, ("t", _w.Tenant), ("a", approval), ("type", type));
        return joined is null ? [] : [.. joined.Split(',').Select(Guid.Parse)];
    }

    private async Task<JsonElement> MergeValues(Guid approval, string type, Guid user) =>
        JsonDocument.Parse(await fixture.Database.ScalarAsOwner<string>("""
            SELECT merge_values::text FROM communication.notification
            WHERE tenant_id = @t AND source_id = @a AND type_code = @type AND recipient_user_id = @u ORDER BY id DESC LIMIT 1
            """, ("t", _w.Tenant), ("a", approval), ("type", type), ("u", user)) ?? "{}").RootElement;

    private async Task<List<Guid>> Decidable(string name) =>
        [.. (await (await Client(name).GetAsync($"{Approvals}?decidable=true&limit=200")).Json()).GetProperty("items").EnumerateArray().Select(a => a.GetProperty("id").GetGuid())];

    private StubChannelOutbox Outbox() => _factory.Services.GetRequiredService<StubChannelOutbox>();

    private Task Send() => _factory.Services.GetRequiredService<NotificationSender>().RunForTenant(_w.Tenant, CancellationToken.None);

    private sealed class CapturedLogs : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void Dispose()
        {
        }

        private sealed class Logger(CapturedLogs owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Messages.Enqueue(formatter(state, exception) + " " + exception);
        }
    }
}
