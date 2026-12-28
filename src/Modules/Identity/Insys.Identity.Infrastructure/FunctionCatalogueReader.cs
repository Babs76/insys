/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Identity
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
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Identity.Infrastructure;

/// <summary>A function in force in the catalogue (iam.ref_function_catalogue, ADR-026).</summary>
public sealed record CatalogueEntry(string Code, string Kind, string SubDomain, string ProcessArea, string? Parent, IReadOnlyList<string> Audiences, string? RouteKey,
    IReadOnlyList<string> Permissions, string? Feature, bool Privileged, bool AllowedWhileOnboarding, string? Labels, int SortOrder);

/// <summary>A domain or sub-domain of the menu (iam.ref_business_domains, iam.ref_business_sub_domains).</summary>
public sealed record TaxonomyEntry(string Code, string? DomainCode, string? Icon, string? Labels, int SortOrder);

/// <summary>
/// Reads the global function catalogue and taxonomy in force on a day, cached for the permission cache's time: they
/// change only with a release or a platform change, and an activation evicts them (ADR-026 §3).
/// </summary>
public sealed class FunctionCatalogueReader([FromKeyedServices(IdentityDbContext.SchemaName)] NpgsqlDataSource dataSource, IMemoryCache cache)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);
    private static readonly string[] Statuses = StaticLifecycle.Reference.InForce;
    private CancellationTokenSource _token = new();

    public Task<IReadOnlyDictionary<string, CatalogueEntry>> Functions(DateOnly day, CancellationToken cancellationToken) =>
        Cached($"function-catalogue:{day:yyyyMMdd}", () => LoadFunctions(day, cancellationToken));

    public Task<IReadOnlyList<TaxonomyEntry>> Domains(DateOnly day, CancellationToken cancellationToken) =>
        Cached($"business-domains:{day:yyyyMMdd}", () => LoadTaxonomy("iam.ref_business_domains", "NULL", day, cancellationToken));

    public Task<IReadOnlyList<TaxonomyEntry>> SubDomains(DateOnly day, CancellationToken cancellationToken) =>
        Cached($"business-sub-domains:{day:yyyyMMdd}", () => LoadTaxonomy("iam.ref_business_sub_domains", "domain_code", day, cancellationToken));

    public void Evict()
    {
        var old = Interlocked.Exchange(ref _token, new CancellationTokenSource());
        old.Cancel();
        old.Dispose();
    }

    private async Task<T> Cached<T>(string key, Func<Task<T>> load)
    {
        if (cache.TryGetValue(key, out T? value) && value is not null)
        {
            return value;
        }

        value = await load();
        cache.Set(key, value, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CacheFor,
            ExpirationTokens = { new Microsoft.Extensions.Primitives.CancellationChangeToken(_token.Token) },
        });
        return value;
    }

    private async Task<IReadOnlyDictionary<string, CatalogueEntry>> LoadFunctions(DateOnly day, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT DISTINCT ON (function_code) function_code, function_kind, sub_domain_code, process_area, parent_function_code, audiences, route_key,
                   required_permissions, required_feature, privileged, allowed_while_onboarding, labels::text, coalesce(sort_order, 0)
            FROM iam.ref_function_catalogue
            WHERE tenant_id IS NULL AND record_status = ANY(@statuses) AND effective_from <= @day AND (effective_to IS NULL OR effective_to > @day)
            ORDER BY function_code, version DESC
            """, connection);
        command.Parameters.AddWithValue("statuses", Statuses);
        command.Parameters.AddWithValue("day", day);
        var functions = new Dictionary<string, CatalogueEntry>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var code = reader.GetString(0);
            functions[code] = new CatalogueEntry(code, reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetFieldValue<string[]>(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetFieldValue<string[]>(7),
                reader.IsDBNull(8) ? null : reader.GetString(8), reader.GetBoolean(9), reader.GetBoolean(10), reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.GetInt32(12));
        }

        return functions;
    }

    private async Task<IReadOnlyList<TaxonomyEntry>> LoadTaxonomy(string table, string domainColumn, DateOnly day, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"""
            SELECT DISTINCT ON (code) code, {domainColumn}, icon, labels::text, coalesce(sort_order, 0) FROM {table}
            WHERE tenant_id IS NULL AND record_status = ANY(@statuses) AND effective_from <= @day AND (effective_to IS NULL OR effective_to > @day)
            ORDER BY code, version DESC
            """, connection);
        command.Parameters.AddWithValue("statuses", Statuses);
        command.Parameters.AddWithValue("day", day);
        var entries = new List<TaxonomyEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            entries.Add(new TaxonomyEntry(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetInt32(4)));
        }

        return entries.OrderBy(e => e.SortOrder).ThenBy(e => e.Code, StringComparer.Ordinal).ToList();
    }
}

/// <summary>A code is a staff function when it is in force in the catalogue with STAFF among its audiences.</summary>
internal sealed class FunctionCatalogueQuery(FunctionCatalogueReader catalogue, Tenancy.Contracts.ITenantFunctionSettings settings,
    Microsoft.Extensions.Options.IOptions<BuildingBlocks.Application.Context.PlatformOptions> platform) : Application.Users.IFunctionCatalogueQuery
{
    public async Task<IReadOnlyDictionary<string, string>> NotHoldable(Guid tenantId, IReadOnlyCollection<string> functionCodes, DateOnly day,
        CancellationToken cancellationToken)
    {
        var functions = await catalogue.Functions(day, cancellationToken);
        var allowed = await settings.For(tenantId, day, cancellationToken);
        var refused = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var code in functionCodes.Where(functions.ContainsKey))
        {
            if (Application.Users.FunctionHolding.Refusal(code, functions[code].Feature, allowed, tenantId == platform.Value.OperatorTenantId, functions[code].Audiences) is { } refusal)
            {
                refused[code] = refusal;
            }
        }

        return refused;
    }

    public async Task<IReadOnlyList<string>> NotForStaff(IReadOnlyCollection<string> functionCodes, DateOnly day, CancellationToken cancellationToken)
    {
        var functions = await catalogue.Functions(day, cancellationToken);
        return functionCodes.Where(c => !functions.TryGetValue(c, out var f) || !f.Audiences.Contains("STAFF")).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToList();
    }
}

/// <summary>The menu from the catalogue and taxonomy in force (ADR-026 §3).</summary>
internal sealed class MenuBuilder(FunctionCatalogueReader catalogue) : Application.Users.IMenuBuilder
{
    public async Task<Application.Users.MenuView> Build(IReadOnlySet<string> usable, string audience, IReadOnlyList<string> languages, DateOnly day,
        CancellationToken cancellationToken)
    {
        var functions = await catalogue.Functions(day, cancellationToken);
        var held = functions.Values.Where(f => usable.Contains(f.Code) && f.Audiences.Contains(audience)).ToList();
        var screens = held.Where(f => f.Kind == "SCREEN").OrderBy(f => f.SortOrder).ThenBy(f => f.Code, StringComparer.Ordinal)
            .Select(f => (f.SubDomain, Screen: new Application.Users.MenuScreen(f.Code, $"function.{f.Code}", Label(f.Labels, languages, f.Code), f.RouteKey,
                held.Where(a => a.Kind == "ACTION" && a.Parent == f.Code).OrderBy(a => a.SortOrder).ThenBy(a => a.Code, StringComparer.Ordinal)
                    .Select(a => new Application.Users.MenuAction(a.Code, $"function.{a.Code}", Label(a.Labels, languages, a.Code))).ToList())))
            .ToList();
        var subDomains = (await catalogue.SubDomains(day, cancellationToken))
            .Select(d => (d.DomainCode, SubDomain: new Application.Users.MenuSubDomain(d.Code, $"menu.subDomain.{d.Code}", Label(d.Labels, languages, d.Code), d.Icon,
                screens.Where(s => s.SubDomain == d.Code).Select(s => s.Screen).ToList())))
            .Where(d => d.SubDomain.Screens.Count > 0).ToList();
        var domains = (await catalogue.Domains(day, cancellationToken))
            .Select(d => new Application.Users.MenuDomain(d.Code, $"menu.domain.{d.Code}", Label(d.Labels, languages, d.Code), d.Icon,
                subDomains.Where(s => s.DomainCode == d.Code).Select(s => s.SubDomain).ToList()))
            .Where(d => d.SubDomains.Count > 0).ToList();
        return new Application.Users.MenuView(audience, domains);
    }

    /// <summary>The label in the first language of the chain that has one, else the code.</summary>
    private static string Label(string? labels, IReadOnlyList<string> languages, string code)
    {
        if (labels is null)
        {
            return code;
        }

        var texts = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(labels) ?? [];
        return languages.Append("en").Select(l => texts.GetValueOrDefault(l)).FirstOrDefault(t => !string.IsNullOrEmpty(t)) ?? code;
    }
}

/// <summary>
/// Whether a tenant may run a JOB function (ADR-026 §2), from the catalogue and the tenant's settings, cached per tenant
/// for the permission cache's time; an activated availability or entitlement evicts it.
/// </summary>
public sealed class FunctionAvailability(FunctionCatalogueReader catalogue, Tenancy.Contracts.ITenantFunctionSettings settings,
    Microsoft.Extensions.Options.IOptions<BuildingBlocks.Application.Context.PlatformOptions> platform, BuildingBlocks.Application.Context.IClock clock,
    BuildingBlocks.Application.Context.TenantBusinessDates dates)
    : BuildingBlocks.Application.Context.IFunctionAvailability
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, (DateTimeOffset At, Tenancy.Contracts.TenantFunctionSettings Settings)> _tenants = new();

    public async Task<bool> IsEnabled(Guid tenantId, string functionCode, CancellationToken cancellationToken) =>
        await Unavailable(tenantId, functionCode, cancellationToken) is null;

    public async Task<string?> Unavailable(Guid tenantId, string functionCode, CancellationToken cancellationToken)
    {
        var day = dates.TodayFor(tenantId);
        if (!(await catalogue.Functions(day, cancellationToken)).TryGetValue(functionCode, out var function))
        {
            return BuildingBlocks.Domain.ErrorCodes.FunctionDisabled;
        }

        var now = clock.UtcNow;
        var fresh = false;
        if (!_tenants.TryGetValue(tenantId, out var cached) || now - cached.At > TimeSpan.FromSeconds(30))
        {
            cached = (now, await settings.For(tenantId, day, cancellationToken));
            _tenants[tenantId] = cached;
            fresh = true;
        }

        var operatorTenant = tenantId == platform.Value.OperatorTenantId;
        var refusal = Application.Users.FunctionHolding.Refusal(functionCode, function.Feature, cached.Settings, operatorTenant);
        if (refusal is null || fresh)
        {
            return refusal;
        }

        // A refusal parks a delivery, so it is never taken from the cache (LQNEWA, 18 November 2026): an entitlement or a function switched on since the
        // cached read, and not yet evicted (its activation is another outbox's event), would otherwise park deliveries for up to 30 seconds.
        cached = (now, await settings.For(tenantId, day, cancellationToken));
        _tenants[tenantId] = cached;
        return Application.Users.FunctionHolding.Refusal(functionCode, function.Feature, cached.Settings, operatorTenant);
    }

    public async Task<IReadOnlyList<string>> JobFunctionsNeeding(string feature, CancellationToken cancellationToken) =>
        // The catalogue is the platform's, so it is read on the platform operator's business date.
        (await catalogue.Functions(dates.TodayFor(platform.Value.OperatorTenantId), cancellationToken)).Values
        .Where(f => f.Kind == "JOB" && f.Feature == feature).Select(f => f.Code).Order(StringComparer.Ordinal).ToList();

    public async Task<IReadOnlyList<string>> JobsSwitchedOff(Guid tenantId, CancellationToken cancellationToken)
    {
        var day = dates.TodayFor(tenantId);
        var jobs = (await catalogue.Functions(day, cancellationToken)).Values.Where(f => f.Kind == "JOB").Select(f => f.Code).ToHashSet(StringComparer.Ordinal);
        return (await settings.For(tenantId, day, cancellationToken)).DisabledFunctions.Where(jobs.Contains).Order(StringComparer.Ordinal).ToList();
    }

    public void Evict(Guid? tenantId)
    {
        if (tenantId is { } id)
        {
            _tenants.TryRemove(id, out _);
        }
        else
        {
            _tenants.Clear();
        }
    }
}

/// <summary>
/// OQ-098: /health detail names every tenant with a JOB function switched off, and which; their work waits (consumers park,
/// daily jobs skip the tenant). Healthy: it is the tenants' choice, shown so operators are not surprised by it.
/// </summary>
internal sealed class JobFunctionsHealthCheck(BuildingBlocks.Application.Context.ITenantDirectory tenants, Tenancy.Contracts.ITenantProfiles profiles,
    BuildingBlocks.Application.Context.IFunctionAvailability availability) : Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck
{
    public async Task<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult> CheckHealthAsync(
        Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var off = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var tenantId in await tenants.GetActiveTenantIds(cancellationToken))
        {
            if (await availability.JobsSwitchedOff(tenantId, cancellationToken) is { Count: > 0 } jobs)
            {
                off[(await profiles.Get(tenantId, cancellationToken))?.TenantCode ?? tenantId.ToString()] = jobs;
            }
        }

        return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(
            off.Count == 0
                ? "Every active tenant runs every JOB function."
                : $"{off.Count} tenant(s) have JOB functions switched off; their work waits until they are on again: "
                  + string.Join("; ", off.Take(20).Select(t => $"{t.Key}: {string.Join(", ", (IReadOnlyList<string>)t.Value)}")),
            off);
    }
}
