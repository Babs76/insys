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
using System.Net.Http.Json;
using Insys.Testing;
using Microsoft.Extensions.Logging;

namespace Insys.IntegrationTests;

/// <summary>BR-134: a client reports a failed screen with codes only, logged with its tenant and user, and rate limited per user.</summary>
public sealed class ClientErrorTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private readonly CapturedLogs _logs = new();
    private InsysApiFactory _factory = null!;

    public ValueTask InitializeAsync()
    {
        _factory = new InsysApiFactory(fixture.Database, new Dictionary<string, string?> { ["RateLimiting:ClientErrorsPerMinute"] = "3" }, logs: _logs);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    private static object Report(string errorType = "RENDER_ERROR", string screen = "PARTY_SEARCH", Guid? last = null) =>
        new { errorType, screen, appVersion = "2026.12.04+5c3e1a2", occurredAt = DateTimeOffset.UtcNow, lastCorrelationId = last };

    [Fact]
    public async Task AReport_IsAccepted_AndLoggedWithTheTenantUserAndLastCorrelation_BR134()
    {
        var userId = await fixture.Database.UserWithPermissions(DatabaseFixture.TenantA, "client-error-user");
        var client = _factory.ClientFor(DatabaseFixture.TenantA, "client-error-user");
        var last = Guid.CreateVersion7();

        var response = await client.PostAsJsonAsync("/api/v1/identity/me/client-errors", Report(last: last), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var logged = _logs.Messages.Single(m => m.Contains(last.ToString(), StringComparison.Ordinal));
        logged.ShouldContain("RENDER_ERROR");
        logged.ShouldContain("PARTY_SEARCH");
        logged.ShouldContain("2026.12.04+5c3e1a2");
        logged.ShouldContain(DatabaseFixture.TenantA.ToString());
        logged.ShouldContain(userId.ToString());
    }

    [Theory]
    [InlineData("Cannot read properties of undefined", "PARTY_SEARCH")]
    [InlineData("RENDER_ERROR", "at PartySearch (index.js:12)")]
    [InlineData("", "PARTY_SEARCH")]
    public async Task FreeTextOrAMissingCode_IsRefused_AndNothingIsLogged_BR134(string errorType, string screen)
    {
        await fixture.Database.UserWithPermissions(DatabaseFixture.TenantA, "client-error-text");
        var client = _factory.ClientFor(DatabaseFixture.TenantA, "client-error-text");
        var last = Guid.CreateVersion7();

        var response = await client.PostAsJsonAsync("/api/v1/identity/me/client-errors", Report(errorType, screen, last), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        _logs.Messages.ShouldNotContain(m => m.Contains(last.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reports_AreRateLimitedPerUser_AndAnotherUserIsNotHeldBack_BR134()
    {
        await fixture.Database.UserWithPermissions(DatabaseFixture.TenantA, "client-error-busy");
        await fixture.Database.UserWithPermissions(DatabaseFixture.TenantA, "client-error-calm");
        var busy = _factory.ClientFor(DatabaseFixture.TenantA, "client-error-busy");
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            statuses.Add((await busy.PostAsJsonAsync("/api/v1/identity/me/client-errors", Report(), TestContext.Current.CancellationToken)).StatusCode);
        }

        statuses.ShouldBe([HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests]);
        var calm = await _factory.ClientFor(DatabaseFixture.TenantA, "client-error-calm")
            .PostAsJsonAsync("/api/v1/identity/me/client-errors", Report(), TestContext.Current.CancellationToken);
        calm.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task AnAnonymousCaller_CannotReport_BR134()
    {
        var anonymous = _factory.CreateClient();
        (await anonymous.PostAsJsonAsync("/api/v1/identity/me/client-errors", Report(), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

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
                owner.Messages.Enqueue(formatter(state, exception));
        }
    }
}
