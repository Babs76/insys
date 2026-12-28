/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Testing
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
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Insys.Testing;

/// <summary>The real API host (Program) against a migrated test database, connecting as the non-owner role, with any extra settings.</summary>
/// <param name="environment">The host environment; Testing unless a test checks environment-specific behaviour.</param>
/// <param name="waitForWarmup">False only for tests of requests that arrive while the endpoints are still being built.</param>
public sealed class InsysApiFactory(TestDatabase database, IReadOnlyDictionary<string, string?>? settings = null, string environment = "Testing",
    bool waitForWarmup = true, TimeProvider? time = null, Microsoft.Extensions.Logging.ILoggerProvider? logs = null) : WebApplicationFactory<Program>
{
    public TestDatabase Database { get; } = database;

    /// <summary>The host's clock: the fixed or shifted one it was given, else the system's.</summary>
    public TimeProvider Clock => time ?? TimeProvider.System;

    /// <summary>
    /// Starts the host and waits for its endpoint warm-up before any client is made, as readiness makes production wait:
    /// otherwise the warm-up and the first request build the same endpoints at the same time.
    /// </summary>
    protected override Microsoft.Extensions.Hosting.IHost CreateHost(Microsoft.Extensions.Hosting.IHostBuilder builder)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var host = base.CreateHost(builder);
        if (waitForWarmup)
        {
            host.Services.GetRequiredService<Insys.BuildingBlocks.Api.EndpointWarmup>().Completed.GetAwaiter().GetResult();
        }

        ColdStart = stopwatch.Elapsed;
        return host;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);

        // UseSetting makes the test's settings visible while Program registers services, which some choices need
        // (FieldProtection:Provider, Documents:Storage:Provider); the in-memory collection below covers options read later.
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }
        // A host with a fixed clock of its own judges dates from it (the time-zone conversion under test), not from the run's fixed date.
        var hostSettings = TestTokens.HostSettings(Database);
        // Outside Development and Testing the host refuses it, as production would.
        if (time is not null || environment is not ("Development" or "Testing"))
        {
            hostSettings.Remove("BusinessDate:TestDate");
        }

        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(hostSettings).AddInMemoryCollection(settings ?? new Dictionary<string, string?>()));

        // Captured logs, for tests that check what is never logged.
        if (logs is not null)
        {
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
        }

        // No real model in tests (SRS §9.2): this is the only place the stub is registered.
        builder.ConfigureTestServices(services => services.AddSingleton<Insys.BuildingBlocks.Application.Ai.IAiModelProvider, StubAiModelProvider>());

        // No ClamAV in tests (AIA-010): the fake scanner, which flags the EICAR test string. ScanUploads runs the scan job.
        builder.ConfigureTestServices(services => services.AddSingleton<Insys.BuildingBlocks.Application.Storage.IMalwareScanner>(Scanner));

        // A fixed clock, for business date tests (ADR-025): every IClock and token check in the host reads it.
        if (time is not null)
        {
            builder.ConfigureTestServices(services => services.AddSingleton(time));
        }
    }

    /// <summary>A client whose token carries only sub and tenant_id.</summary>
    /// <param name="clientId">The OAuth client (azp) the token names, for a request on a channel (F005).</param>
    public HttpClient ClientFor(Guid? tenantId, string subject, string? clientId = null, bool multiFactor = false, string? username = null)
    {
        var client = CreateDefaultClient(ClientOptions.BaseAddress, new TestPreconditionsHandler());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            TestTokens.For(tenantId, subject, time?.GetUtcNow().UtcDateTime ?? DateTime.UtcNow, clientId, multiFactor, username));
        return client;
    }

    /// <summary>As <see cref="ClientFor"/>, with nothing supplied for the caller: what a client outside the tests meets.</summary>
    public HttpClient StrictClientFor(Guid? tenantId, string subject, string? clientId = null)
    {
        var client = CreateDefaultClient(ClientOptions.BaseAddress);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(tenantId, subject, time?.GetUtcNow().UtcDateTime ?? DateTime.UtcNow, clientId));
        return client;
    }

    /// <summary>The host's malware scanner: set Down to see uploads wait in quarantine.</summary>
    public FakeMalwareScanner Scanner { get; } = new();

    /// <summary>Runs the malware scan job once, as its schedule would (AIA-010): uploads leave quarantine, clean or infected.</summary>
    public Task<int> ScanUploads() => Services.GetRequiredService<Insys.Documents.Infrastructure.Scanning.DocumentScanJob>().Run(CancellationToken.None);

    /// <summary>Runs AI-1's job once (AIA-017): each queued run, acting for the user who asked.</summary>
    public Task<int> RunProductDrafts() => Services.GetRequiredService<Insys.Assist.Infrastructure.ProductDraftJob>().Run(CancellationToken.None);

    /// <summary>AI-3's job (7.8): every tenant's queued passes, as the users who asked.</summary>
    public Task<int> RunSetupAiPasses() => Services.GetRequiredService<Insys.Assist.Infrastructure.SetupAiJob>().Run(CancellationToken.None);

    /// <summary>Relays outbox events until none are left, so chains of events (a consumer publishing in turn) complete (the relay is off in tests).</summary>
    public async Task<int> DrainOutbox()
    {
        var processor = Services.GetRequiredService<Insys.BuildingBlocks.Infrastructure.Messaging.OutboxProcessor>();
        var total = 0;
        for (var pass = 0; pass < 10; pass++)
        {
            var relayed = await processor.ProcessOnce(CancellationToken.None);
            if (relayed == 0)
            {
                break;
            }

            total += relayed;
        }

        return total;
    }

    /// <summary>Starts the host and waits until every endpoint is built (EndpointWarmup), so no test request pays for it.</summary>
    public async Task<InsysApiFactory> Warm()
    {
        _ = Server;
        await Services.GetRequiredService<Insys.BuildingBlocks.Api.EndpointWarmup>().Completed;
        return this;
    }

    /// <summary>How long the host took from start until its endpoints were built.</summary>
    public TimeSpan? ColdStart { get; private set; }

    /// <summary>
    /// Returns a shared host to the state a fresh one has between tests: in-memory caches (permissions, rating, languages,
    /// messages) emptied, and the stub webhook transport's recorded requests cleared.
    /// </summary>
    public void ResetState()
    {
        (Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>() as Microsoft.Extensions.Caching.Memory.MemoryCache)?.Clear();
        Services.GetService<Insys.Integration.Infrastructure.Webhooks.StubWebhookTransport>()?.Received.Clear();
    }

}
