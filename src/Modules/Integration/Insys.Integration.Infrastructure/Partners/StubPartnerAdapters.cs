/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Integration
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
using System.Diagnostics;
using System.Text.Json;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.Integration.Contracts;
using Insys.Integration.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Integration.Infrastructure.Partners;

/// <summary>
/// Stub partner adapters (PROMPT §11: interfaces and stubs only): every call is accepted with a reference and recorded in
/// integration.external_call_log, on Integration's own connection. Only codes and references are logged, never content.
/// </summary>
internal sealed class StubPartnerAdapters([FromKeyedServices(IntegrationDbContext.SchemaName)] NpgsqlDataSource dataSource, IClock clock)
    : IReinsurerAdapter, IRegulatorAdapter, IGeneralLedgerAdapter, IIdentityVerificationAdapter, IScreeningAdapter
{
    /// <summary>F003: a match on each list named whose marker the name contains. Only the partner and operation are logged, never the name.</summary>
    public async Task<ScreeningResult> Screen(Guid tenantId, string partnerCode, ScreeningSubject subject, IReadOnlyCollection<string> listTypes,
        CancellationToken cancellationToken)
    {
        var call = await Call(tenantId, partnerCode, "party.Screen", cancellationToken);
        var matches = listTypes
            .Where(list => StubScreeningLists.Markers.TryGetValue(list, out var marker) && subject.Name.Contains(marker, StringComparison.OrdinalIgnoreCase))
            .Select(list => new ScreeningMatch(list, $"STUB {list} LIST", subject.Name, 92.5m, $"{call.PartnerRef}-{list[..3]}"))
            .ToList();
        return new ScreeningResult(call.PartnerRef!, StubScreeningLists.Version(tenantId), matches);
    }

    public Task<string> ListVersion(Guid tenantId, string partnerCode, CancellationToken cancellationToken) =>
        Task.FromResult(StubScreeningLists.Version(tenantId));

    /// <summary>F001: verified, except a number ending 0000 (NO_MATCH). Only the partner and operation are logged, never the number or names.</summary>
    public async Task<IdentityVerificationResult> Verify(Guid tenantId, string partnerCode, string docType, string country, string number, string? firstNames,
        string? surname, DateOnly? birthDate, CancellationToken cancellationToken)
    {
        var call = await Call(tenantId, partnerCode, "party.VerifyIdentity", cancellationToken);
        return number.EndsWith("0000", StringComparison.Ordinal)
            ? new IdentityVerificationResult(false, call.PartnerRef, "NO_MATCH")
            : new IdentityVerificationResult(true, call.PartnerRef, null);
    }

    public Task<PartnerCallResult> SendGlExport(Guid tenantId, string layoutCode, string targetSystem, string periodCode, string content,
        CancellationToken cancellationToken) =>
        Call(tenantId, layoutCode, "finance.SendGlExport", cancellationToken);

    public Task<PartnerCallResult> SendBordereau(Guid tenantId, string partnerCode, string treatyCode, string periodCode, string content,
        CancellationToken cancellationToken) =>
        Call(tenantId, partnerCode, "reinsurance.SendBordereau", cancellationToken);

    public Task<PartnerCallResult> BillRecovery(Guid tenantId, string partnerCode, string treatyCode, string claimNumber, decimal amount, string currency,
        CancellationToken cancellationToken) =>
        Call(tenantId, partnerCode, "reinsurance.BillRecovery", cancellationToken);

    public Task<PartnerCallResult> SubmitReturn(Guid tenantId, string regulator, string returnCode, string periodCode, JsonElement values,
        CancellationToken cancellationToken) =>
        Call(tenantId, regulator, "regulator.SubmitReturn", cancellationToken);

    private Task<PartnerCallResult> Call(Guid tenantId, string partnerCode, string operation, CancellationToken cancellationToken) =>
        Record(tenantId, partnerCode, operation, "ACCEPTED", 202, cancellationToken);

    /// <summary>Records a stub call in integration.external_call_log, on Integration's own connection, with its outcome; codes and references only.</summary>
    internal async Task<PartnerCallResult> Record(Guid tenantId, string partnerCode, string operation, string status, int httpStatus, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var reference = $"STUB-{Guid.CreateVersion7():N}"[..20];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            INSERT INTO integration.external_call_log (tenant_id, id, created_at, created_by, partner_code, operation, request_id, status, http_status, latency_ms, called_at)
            VALUES (@t, @id, @now, 'stub-adapter', @partner, @operation, @request, @status, @http, @latency, @now)
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("now", clock.UtcNow);
        command.Parameters.AddWithValue("partner", partnerCode.Length <= 15 ? partnerCode : partnerCode[..15]);
        command.Parameters.AddWithValue("operation", operation);
        command.Parameters.AddWithValue("request", reference);
        command.Parameters.AddWithValue("latency", (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("http", (short)httpStatus);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new PartnerCallResult(status == "ACCEPTED", reference, null);
    }
}

/// <summary>
/// The stub screening provider's lists (OQ-125): the names it matches and each tenant's list version. A test moves a
/// tenant's version on to simulate the provider updating its lists.
/// </summary>
public static class StubScreeningLists
{
    public const string InitialVersion = "STUB-1";

    private static readonly ConcurrentDictionary<Guid, string> Versions = new();

    internal static readonly IReadOnlyDictionary<string, string> Markers = new Dictionary<string, string>
    {
        [ScreeningLists.Sanctions] = "SANCTIONLIST",
        [ScreeningLists.Pep] = "PEPLIST",
        [ScreeningLists.AdverseMedia] = "MEDIALIST",
    };

    public static string Version(Guid tenantId) => Versions.GetValueOrDefault(tenantId, InitialVersion);

    public static void Update(Guid tenantId, string version) => Versions[tenantId] = version;
}
