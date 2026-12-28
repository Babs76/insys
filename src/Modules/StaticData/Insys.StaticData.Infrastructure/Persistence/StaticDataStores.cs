/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : StaticData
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
using System.Text.Json;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Contracts.StaticData;
using Insys.BuildingBlocks.Domain;
using Insys.StaticData.Application.Changes;
using Insys.StaticData.Domain.Changes;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.StaticData.Infrastructure.Persistence;

internal sealed class ChangeRequestRepository(StaticDataDbContext db) : IChangeRequestRepository
{
    public Task<StaticDataChange?> Get(Guid id, CancellationToken cancellationToken) => db.Changes.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<StaticDataChange?> FindPending(string entityCode, string recordKey, CancellationToken cancellationToken) =>
        db.Changes.SingleOrDefaultAsync(c => c.EntityCode == entityCode && c.RecordKey == recordKey && c.Status == ChangeStatus.PendingApproval, cancellationToken);

    public void Add(StaticDataChange change) => db.Changes.Add(change);

    public void Add(ImportBatch batch) => db.ImportBatches.Add(batch);

    public Task<bool> BatchExists(Guid id, CancellationToken cancellationToken) => db.ImportBatches.AnyAsync(b => b.Id == id, cancellationToken);

    public Task<ImportBatch?> GetBatch(Guid id, CancellationToken cancellationToken) => db.ImportBatches.SingleOrDefaultAsync(b => b.Id == id, cancellationToken);

    public Task<TenantGovernanceSettings?> Settings(CancellationToken cancellationToken) => db.Settings.SingleOrDefaultAsync(cancellationToken);

    public void Add(TenantGovernanceSettings settings) => db.Settings.Add(settings);

    public Task<SetupChangeSet?> SetupSet(Guid id, CancellationToken cancellationToken) => db.SetupSets.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);

    public void Add(SetupChangeSet set) => db.SetupSets.Add(set);

    public async Task<IReadOnlyList<StaticDataChange>> SetupBatches(Guid setId, CancellationToken cancellationToken) =>
        await db.Changes.Where(c => c.SetupSetId == setId).ToListAsync(cancellationToken);
}

internal sealed class ChangeRequestQueries(StaticDataDbContext db) : IChangeRequestQueries
{
    public async Task<IReadOnlyList<ChangeRequestView>> List(string? status, string? entityCode, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var query = db.Changes.AsNoTracking();
        if (status is not null && Enum.TryParse<ChangeStatus>(status.Replace("_", "", StringComparison.Ordinal), ignoreCase: true, out var parsed))
        {
            query = query.Where(c => c.Status == parsed);
        }

        if (entityCode is not null)
        {
            query = query.Where(c => c.EntityCode == entityCode);
        }

        if (afterId is not null)
        {
            query = query.Where(c => c.Id.CompareTo(afterId.Value) > 0);
        }

        return (await query.OrderBy(c => c.Id).Take(limit).ToListAsync(cancellationToken)).Select(View).ToList();
    }

    public async Task<ChangeRequestView?> Get(Guid id, CancellationToken cancellationToken) =>
        await db.Changes.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken) is { } change ? View(change) : null;

    public async Task<IReadOnlyList<ImportBatchView>> Imports(ImportStatus? status, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var query = db.ImportBatches.AsNoTracking().Include(b => b.Errors).AsQueryable();
        if (status is { } only)
        {
            query = query.Where(b => b.Status == only);
        }

        if (afterId is not null)
        {
            query = query.Where(b => b.Id.CompareTo(afterId.Value) > 0);
        }

        return (await query.OrderBy(b => b.Id).Take(limit).ToListAsync(cancellationToken))
            .Select(b => new ImportBatchView(b.Id, b.BatchNumber, b.EntityCode, b.FileRef, b.RowCount, b.RejectedCount, b.Status, b.SubmittedBy,
                b.Errors.OrderBy(e => e.LineNo).Select(e => new ImportLineError(e.LineNo, e.Field, e.Message)).ToList(), b.Global))
            .ToList();
    }

    private static ChangeRequestView View(StaticDataChange c)
    {
        using var record = JsonDocument.Parse(c.After);
        var root = record.RootElement.Clone();
        return new ChangeRequestView(c.Id, c.RequestNumber, c.EntityCode, c.RecordKey, c.Action, c.Status, c.MakerId, c.CheckerId, c.EffectiveFrom,
            c.Reason, root, ChangeRequestLinks.VersionNumber(c.RecordKey, root), ChangeRequestLinks.EntityRoute(c.RecordKey, root), c.RowVersion);
    }
}

internal sealed class StaticDataEventMapper : IDomainEventMapper
{
    public IIntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        Domain.Changes.StaticDataChangeApproved approved when Import(approved.RecordRef) is { } import =>
            new BuildingBlocks.Contracts.StaticData.StaticDataImportApproved(approved.ChangeRequestId, import.BatchId, Record(approved.RecordRef), import.LineCount,
                import.Hash, approved.CheckerId, approved.OccurredAt, import.SetupSetId),
        Domain.Changes.StaticDataChangeApproved approved =>
            new BuildingBlocks.Contracts.StaticData.StaticDataChangeApproved(approved.ChangeRequestId, Record(approved.RecordRef), approved.CheckerId, approved.OccurredAt),
        Domain.Changes.StaticDataApprovalNeeded needed =>
            new BuildingBlocks.Contracts.Approvals.ApprovalRequested(Contracts.StaticDataApprovals.BusinessRefType, needed.ChangeRequestId, needed.ApprovalType,
                needed.MakerId, null, null, needed.Reason),
        Domain.Changes.GovernanceChangeRequested requested =>
            new BuildingBlocks.Contracts.Approvals.ApprovalRequested(Contracts.StaticDataApprovals.GovernanceBusinessRefType, requested.SettingsId, requested.ApprovalType,
                requested.RequestedBy, null, null, "Switch Tier 2 maker-checker off"),
        Domain.Changes.StaticDataChangeRejected rejected when Import(rejected.RecordRef) is { } import =>
            new BuildingBlocks.Contracts.StaticData.StaticDataImportNotApproved(rejected.ChangeRequestId, import.BatchId, Record(rejected.RecordRef), rejected.CheckerId,
                rejected.Reason, import.SetupSetId),
        Domain.Changes.SetupApprovalNeeded needed =>
            new BuildingBlocks.Contracts.Approvals.ApprovalRequested(Contracts.SetupChangeSets.BusinessRefType, needed.SetId, needed.ApprovalType, needed.MakerId, null, null,
                $"Tenant setup: {needed.Batches.ToString(System.Globalization.CultureInfo.InvariantCulture)} tables as one change (AIA-086)", needed.Hash),
        Domain.Changes.SetupChangeSetCompleted completed => new Contracts.SetupChangeSetApplied(completed.SetId, completed.SourceRef, completed.CheckerId, completed.OccurredAt),
        Domain.Changes.SetupChangeSetAbandonedEvent abandoned => new Contracts.SetupChangeSetAbandoned(abandoned.SetId, abandoned.SourceRef, abandoned.Applied,
            abandoned.Unapplied, abandoned.RequestedBy, abandoned.ApprovedBy),
        Domain.Changes.SetupChangeSetEnded ended => new Contracts.SetupChangeSetNotApproved(ended.SetId, ended.SourceRef, ended.Ending, ended.Reason),
        Domain.Changes.StaticDataChangeRejected rejected =>
            new BuildingBlocks.Contracts.StaticData.StaticDataChangeRejected(rejected.ChangeRequestId, Record(rejected.RecordRef), rejected.CheckerId, rejected.Reason),
        _ => null,
    };

    /// <summary>An IMPORT change's after (BR-016): its import, line count and hash, and its SETUP change set if it has one; null for a change of one version.</summary>
    private static (Guid BatchId, int LineCount, string Hash, Guid? SetupSetId)? Import(string json)
    {
        using var after = JsonDocument.Parse(json);
        var root = after.RootElement;
        return root.TryGetProperty("batchId", out var batch) && root.TryGetProperty("lineCount", out var count) && root.TryGetProperty("hash", out var hash)
            ? (batch.GetGuid(), count.GetInt32(), hash.GetString()!,
                root.TryGetProperty("setupSetId", out var set) && set.ValueKind == JsonValueKind.String ? set.GetGuid() : null)
            : null;
    }

    private static StaticRecordRef Record(string json) =>
        JsonSerializer.Deserialize<StaticRecordRef>(json, StaticDataGovernancePolicies.Json) ?? throw new InvalidOperationException("Change request without a record reference.");
}

internal sealed class StaticDataChangeLookup([FromKeyedServices(StaticDataDbContext.SchemaName)] NpgsqlDataSource dataSource) : Contracts.IStaticDataChangeLookup
{
    public async Task<Guid?> PendingChange(Guid tenantId, string entityCode, string code, int version, bool global, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT id FROM sdm.change_request WHERE tenant_id = @t AND entity_code = @entity AND record_key = @key AND status = @pending
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("entity", entityCode);
        command.Parameters.AddWithValue("key", StaticDataChange.KeyFor(code, version, global));
        command.Parameters.AddWithValue("pending", UpperCaseEnumConverter<ChangeStatus>.ToCode(ChangeStatus.PendingApproval));
        var id = await command.ExecuteScalarAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return id as Guid?;
    }

    public async Task<string?> EntityCode(Guid tenantId, Guid changeRequestId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("SELECT entity_code FROM sdm.change_request WHERE tenant_id = @t AND id = @id", connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("id", changeRequestId);
        var entity = await command.ExecuteScalarAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return entity as string;
    }

    public async Task<IReadOnlyList<string>> SetupEntityCodes(Guid tenantId, Guid setId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("SELECT entity_code FROM sdm.setup_change_set_batch WHERE tenant_id = @t AND set_id = @s ORDER BY seq", connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("s", setId);
        var codes = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                codes.Add(reader.GetString(0));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return codes;
    }
}

internal sealed class HolidayCalendar([FromKeyedServices(StaticDataDbContext.SchemaName)] NpgsqlDataSource dataSource) : Contracts.IHolidayCalendar
{
    private static readonly string[] InForce = StaticLifecycle.Reference.InForce;

    public async Task<IReadOnlyList<DateOnly>> Holidays(Guid tenantId, string calendarCode, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT date, observed_rule FROM refdata.ref_public_holiday_calendars
            WHERE calendar_code = @code AND record_status = ANY(@statuses) AND (tenant_id = @t OR tenant_id IS NULL)
              AND date BETWEEN @from AND @to
            """, connection, transaction);
        command.Parameters.AddWithValue("code", calendarCode);
        command.Parameters.AddWithValue("statuses", InForce);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("from", from.AddDays(-1));
        command.Parameters.AddWithValue("to", to);
        var days = new List<DateOnly>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var date = reader.GetFieldValue<DateOnly>(0);
                var rule = reader.IsDBNull(1) ? null : reader.GetString(1);
                days.Add(date.DayOfWeek == DayOfWeek.Sunday && rule is not null && rule.Contains("MONDAY", StringComparison.OrdinalIgnoreCase) ? date.AddDays(1) : date);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return days.Where(d => d >= from && d <= to).Distinct().Order().ToList();
    }
}

/// <summary>The language register: global reference data, readable without a tenant (V0002 read_all policy).</summary>
internal sealed class LanguageRegister([FromKeyedServices(StaticDataDbContext.SchemaName)] NpgsqlDataSource dataSource) : Contracts.ILanguageRegister
{
    public async Task<bool> Exists(string languageCode, DateOnly day, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT EXISTS (SELECT 1 FROM refdata.ref_languages
                           WHERE code = @code AND record_status = ANY(@statuses) AND effective_from <= @day AND (effective_to IS NULL OR effective_to > @day))
            """);
        command.Parameters.AddWithValue("code", languageCode);
        command.Parameters.AddWithValue("statuses", BuildingBlocks.Infrastructure.StaticData.StaticLifecycle.Reference.InForce);
        command.Parameters.AddWithValue("day", day);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }
}

/// <summary>
/// DE-016, OQ-204: the port IStaleDraftSetting, the tenant's stale_draft_discard_days on Static Data's own connection, for every
/// module's static data lifecycle. A tenant that never changed its settings has no row: the default applies.
/// </summary>
internal sealed class StaleDraftSetting([FromKeyedServices(StaticDataDbContext.SchemaName)] NpgsqlDataSource dataSource) : IStaleDraftSetting
{
    public async Task<int> StaleDraftDiscardDays(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("SELECT stale_draft_discard_days FROM sdm.tenant_governance_setting WHERE tenant_id = @t", connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        var days = await command.ExecuteScalarAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return days is int value ? value : TenantGovernanceSettings.DefaultStaleDraftDiscardDays;
    }
}
