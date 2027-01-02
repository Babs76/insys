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
using Insys.BuildingBlocks.Api.StaticData;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.Communications.Contracts;
using Insys.Communications.Infrastructure;
using Insys.Communications.Infrastructure.Channels;
using Insys.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Insys.IntegrationTests;

/// <summary>
/// X2 (Ade, 2 January 2027; WFL-007): Communications sends a notice to a staff user at the email address Identity resolves from the user account, in
/// the account's language, with the tenant's template; a user with no address (unknown, disabled, or in another tenant) waits, naming
/// USER_EMAIL_NOT_AVAILABLE; a redelivered request queues nothing; the address is never kept, logged or put in an event.
/// </summary>
public sealed class StaffUserNotificationTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string StaffNotice = "STAFF_TEST_NOTICE";
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private static readonly DateOnly From = TestClock.Today.AddDays(-30);

    private InsysApiFactory _factory = null!;
    private CapturedLogs _logs = null!;
    private HttpClient _staff = null!;

    public async ValueTask InitializeAsync()
    {
        var shared = await fixture.Shared("staff-user-notices", async () =>
        {
            var logs = new CapturedLogs();
            var factory = await new InsysApiFactory(fixture.Database, logs: logs).Warm();
            await Seed();
            return Tuple.Create(factory, logs);
        });
        (_factory, _logs) = (shared.Item1, shared.Item2);
        _staff = _factory.ClientFor(Tenant, "staff-notice-reader");
    }

    public ValueTask DisposeAsync()
    {
        Outbox().Clear();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ANoticeToAStaffUser_IsSentToTheAddressIdentityResolves_InTheirLanguage_AndARedeliveryQueuesNothing_WFL007_X2()
    {
        var user = await User("notice-fr", "approver.one@insurer.test", "fr");
        var envelope = Request(StaffNotice, user, new() { ["claim_number"] = "GC-STAFF-1" });
        await Publish(envelope);
        await Publish(envelope);
        (await Count(user)).ShouldBe(1L, "a redelivered request queues nothing (INT-005)");

        await Send();
        var sent = await Single(user);
        sent.GetProperty("status").GetString().ShouldBe("Sent");
        sent.GetProperty("channel").GetString().ShouldBe("EMAIL");
        sent.GetProperty("language").GetString().ShouldBe("fr", "the user account's preferred language picks the template");
        sent.GetProperty("subject").GetString().ShouldBe("Sinistre GC-STAFF-1");
        sent.GetProperty("recipientUserId").GetGuid().ShouldBe(user);
        sent.GetProperty("recipientPartyId").ValueKind.ShouldBe(JsonValueKind.Null);
        sent.GetProperty("attempts")[0].GetProperty("maskedAddress").GetString().ShouldBe("a***@insurer.test");
        Outbox().Sent("EMAIL").ShouldContain(m => m.Message.Address == "approver.one@insurer.test" && m.Message.Body == "Le sinistre GC-STAFF-1 vous attend.");

        var listed = await (await _staff.GetAsync($"/api/v1/communications/notifications?typeCode={StaffNotice}")).Json();
        DocumentedSchema.ResponseProblems(sent, "core", "CommunicationsGetNotification").ShouldBeEmpty("a staff user's notice matches the contract");
        DocumentedSchema.ResponseProblems(listed, "core", "CommunicationsListNotifications").ShouldBeEmpty();
        listed.GetProperty("items").EnumerateArray().ShouldContain(n => n.GetProperty("recipientUserId").ValueKind == JsonValueKind.String && n.GetProperty("recipientUserId").GetGuid() == user);

        var events = await fixture.Database.ScalarAsOwner<string>(
            "SELECT string_agg(payload::text, ' ') FROM communication.outbox_event WHERE tenant_id = @t AND event_type = 'communication.NotificationSent' AND payload::text LIKE @u",
            ("t", Tenant), ("u", $"%{user}%"));
        events.ShouldNotBeNull("the sent event names the user");
        events.ShouldNotContain("approver.one", Case.Insensitive, "the address is never in an event");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM communication.notification WHERE merge_values::text ILIKE '%approver.one%' OR body ILIKE '%approver.one%'"))
            .ShouldBe(0L, "the address is never kept");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM communication.delivery_attempt WHERE masked_address ILIKE '%approver.one%'")).ShouldBe(0L);
        _logs.Messages.ShouldNotContain(m => m.Contains("approver.one", StringComparison.OrdinalIgnoreCase), "the address is never logged");
    }

    /// <summary>NFR-022: as for French, a staff user who chose Portuguese, in a tenant that has it, gets the tenant's Portuguese template.</summary>
    [Fact]
    public async Task ANoticeToAStaffUser_IsInPortuguese_WhereTheyChoseIt_AndTheTenantHasIt_NFR022()
    {
        var user = await User("notice-pt", "approver.pt@insurer.test", "pt");
        await Publish(Request(StaffNotice, user, new() { ["claim_number"] = "GC-STAFF-PT" }));

        await Send();
        var sent = await Single(user);
        sent.GetProperty("status").GetString().ShouldBe("Sent");
        sent.GetProperty("language").GetString().ShouldBe("pt", "the user account's preferred language picks the template");
        sent.GetProperty("subject").GetString().ShouldBe("Sinistro GC-STAFF-PT");
        Outbox().Sent("EMAIL").ShouldContain(m => m.Message.Address == "approver.pt@insurer.test" && m.Message.Body == "O sinistro GC-STAFF-PT aguarda por si.");
    }

    [Fact]
    public async Task ADisabledOrUnknownStaffUser_Waits_NamingUserEmailNotAvailable_AndIsSentOnceIdentityResolvesAnAddress_WFL007_X2()
    {
        var disabled = await User("notice-disabled", "disabled.user@insurer.test", null);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_account SET status = 'DISABLED' WHERE tenant_id = @t AND id = @u", ("t", Tenant), ("u", disabled));
        var unknown = Guid.CreateVersion7();
        var noAddress = await User("notice-no-address", null, null);
        foreach (var user in new[] { disabled, unknown, noAddress })
        {
            await Publish(Request(StaffNotice, user, new() { ["claim_number"] = "GC-STAFF-2" }));
        }

        await Send();
        foreach (var user in new[] { disabled, unknown, noAddress })
        {
            var waiting = await Single(user);
            waiting.GetProperty("status").GetString().ShouldBe("Queued", "it waits for the account, and is never refused for it");
            waiting.GetProperty("waitingFor").GetString().ShouldBe(PrerequisiteCodes.UserEmailNotAvailable);
            waiting.GetProperty("waitingItem").GetString().ShouldBe($"{StaffNotice}:EMAIL");
            waiting.GetProperty("attempts").GetArrayLength().ShouldBe(0, "no attempt is used up");
        }

        Outbox().Sent("EMAIL").ShouldNotContain(m => m.Message.Address == "disabled.user@insurer.test", "a disabled user's address is never used");

        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_account SET status = 'ACTIVE' WHERE tenant_id = @t AND id = @u", ("t", Tenant), ("u", disabled));
        await fixture.Database.ExecuteAsOwner("UPDATE communication.notification SET next_attempt_at = now() WHERE recipient_user_id = @u", ("u", disabled));
        await Send();
        var sent = await Single(disabled);
        sent.GetProperty("status").GetString().ShouldBe("Sent");
        sent.GetProperty("waitingFor").ValueKind.ShouldBe(JsonValueKind.Null);
        sent.GetProperty("language").GetString().ShouldBe("en", "no preferred language: the tenant's default");
    }

    [Fact]
    public async Task AUserOfAnotherTenant_IsNeverResolved_AndTheirNoticeWaits_X2()
    {
        var other = await fixture.Database.UserWithPermissions(DatabaseFixture.TenantB, "notice-other-tenant");
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_account SET email = 'other.tenant@insurer.test' WHERE tenant_id = @t AND id = @u",
            ("t", DatabaseFixture.TenantB), ("u", other));
        var addresses = _factory.Services.GetRequiredService<IUserEmailAddresses>();
        (await addresses.Resolve(DatabaseFixture.TenantB, other, CancellationToken.None))!.Email.ShouldBe("other.tenant@insurer.test");
        (await addresses.Resolve(Tenant, other, CancellationToken.None)).ShouldBeNull("row-level security: another tenant's user is unknown");

        await Publish(Request(StaffNotice, other, new() { ["claim_number"] = "GC-STAFF-3" }));
        await Send();
        (await Single(other)).GetProperty("waitingFor").GetString().ShouldBe(PrerequisiteCodes.UserEmailNotAvailable);
        Outbox().Sent("EMAIL").ShouldNotContain(m => m.Message.Address == "other.tenant@insurer.test");
    }

    [Fact]
    public async Task AResolvedAddress_NeverShowsInItsTextForm_X2()
    {
        var user = await User("notice-text", "text.form@insurer.test", "fr");
        var resolved = await _factory.Services.GetRequiredService<IUserEmailAddresses>().Resolve(Tenant, user, CancellationToken.None);
        resolved!.PreferredLanguage.ShouldBe("fr");
        resolved.ToString().ShouldNotContain("text.form", Case.Insensitive, "a logged or interpolated address reads as ***");
    }

    [Fact]
    public async Task ANoticeNamingBothAPartyAndAUser_IsNeverQueued_X2()
    {
        var user = await User("notice-both", "both@insurer.test", null);
        var source = Guid.CreateVersion7();
        var both = new NotificationRequested(StaffNotice, Guid.CreateVersion7(), "GENERAL_CLAIM", source, new Dictionary<string, string>(), RecipientUserId: user);
        var outcomes = await _factory.Services.GetRequiredService<IEventBus>().Deliver(Envelope("communication.NotificationRequested", source, both), CancellationToken.None);
        outcomes.ShouldContain(o => o.Status == DeliveryStatus.Failed);
        (await Count(user)).ShouldBe(0L);
    }

    private async Task Seed()
    {
        var db = fixture.Database;
        await db.UserWithPermissions(Tenant, "staff-notice-reader", CommunicationPermissions.NotificationRead, StaticDataPermissions.Read);
        foreach (var (code, name) in new[] { ("en", "English"), ("fr", "French"), ("pt", "Portuguese") })
        {
            await db.ExecuteAsOwner("""
                INSERT INTO refdata.ref_languages (code, version, effective_from, record_status, created_by, name)
                VALUES (@c, 1, @f, 'ACTIVE', 'seed', @n) ON CONFLICT DO NOTHING
                """, ("c", code), ("f", From), ("n", name));
        }

        await StaticRow("tenant.cfg_locale_defaults", "LOCALE", ("tenant", "A"), ("base_currency", "ZAR"), ("languages", new[] { "en", "fr", "pt" }), ("default_language", "en"),
            ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        await StaticRow("communication.cfg_channel_providers", "PRV-EMAIL", ("channel", "EMAIL"), ("provider_code", "MAIL-1"), ("sender_identity", "noreply@insurer.test"),
            ("enabled", true));
        await StaticRow("communication.cfg_channel_providers", "PRV-SMS", ("channel", "SMS"), ("provider_code", "SMS-1"), ("sender_identity", "INSURER"), ("enabled", true));
        await StaticRow("communication.cfg_notification_types", StaffNotice, ("type_code", StaffNotice), ("category", "SERVICE"), ("consent_purpose", DBNull.Value),
            ("channels", new[] { "SMS", "EMAIL" }), ("portal_visible", false));
        await StaticRow("communication.cfg_notification_templates", $"{StaffNotice}-EMAIL-en", ("type_code", StaffNotice), ("channel", "EMAIL"), ("language", "en"),
            ("subject", "Claim {claim_number}"), ("body", "Claim {claim_number} is waiting for you."));
        await StaticRow("communication.cfg_notification_templates", $"{StaffNotice}-EMAIL-fr", ("type_code", StaffNotice), ("channel", "EMAIL"), ("language", "fr"),
            ("subject", "Sinistre {claim_number}"), ("body", "Le sinistre {claim_number} vous attend."));
        await StaticRow("communication.cfg_notification_templates", $"{StaffNotice}-EMAIL-pt", ("type_code", StaffNotice), ("channel", "EMAIL"), ("language", "pt"),
            ("subject", "Sinistro {claim_number}"), ("body", "O sinistro {claim_number} aguarda por si."));
        await StaticRow("communication.cfg_notification_templates", $"{StaffNotice}-SMS-en", ("type_code", StaffNotice), ("channel", "SMS"), ("language", "en"),
            ("subject", DBNull.Value), ("body", "Claim {claim_number}"));
    }

    private Task StaticRow(string table, string code, params (string Column, object Value)[] fields) =>
        fixture.Database.SeedStatic(Tenant, table, "EFFECTIVE", code, From, fields);

    private async Task<Guid> User(string subject, string? email, string? language)
    {
        var user = await fixture.Database.UserWithPermissions(Tenant, subject);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_account SET email = @e, preferred_language = @l WHERE tenant_id = @t AND id = @u",
            ("e", (object?)email ?? DBNull.Value), ("l", (object?)language ?? DBNull.Value), ("t", Tenant), ("u", user));
        return user;
    }

    private Task Publish(EventEnvelope envelope) => _factory.Services.GetRequiredService<IEventBus>().Publish(envelope, CancellationToken.None);

    private static EventEnvelope Request(string type, Guid user, Dictionary<string, string> values)
    {
        var source = Guid.CreateVersion7();
        return Envelope("communication.NotificationRequested", source, NotificationRequested.ToUser(type, user, "GENERAL_CLAIM", source, values));
    }

    private static EventEnvelope Envelope<T>(string type, Guid aggregate, T payload) =>
        new(Guid.CreateVersion7(), Tenant, type, 1, DateTimeOffset.UtcNow, "Test", aggregate, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(payload, ModuleDbContext.EventJson));

    private Task<long> Count(Guid user) =>
        fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM communication.notification WHERE recipient_user_id = @u", ("u", user));

    private async Task<JsonElement> Single(Guid user)
    {
        var id = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM communication.notification WHERE recipient_user_id = @u ORDER BY id DESC LIMIT 1", ("u", user));
        var response = await _staff.GetAsync($"/api/v1/communications/notifications/{id}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Json();
    }

    private StubChannelOutbox Outbox() => _factory.Services.GetRequiredService<StubChannelOutbox>();

    private Task Send() => _factory.Services.GetRequiredService<NotificationSender>().RunForTenant(Tenant, CancellationToken.None);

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
