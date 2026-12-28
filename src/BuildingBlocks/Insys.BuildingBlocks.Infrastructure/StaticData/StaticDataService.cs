/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Infrastructure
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
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Security;
using Insys.BuildingBlocks.Contracts.StaticData;
using Insys.BuildingBlocks.Domain;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.BuildingBlocks.Infrastructure.StaticData;

/// <summary>Error codes for static data governance.</summary>
public static class StaticDataErrorCodes
{
    [ErrorCode(409, "error.static_data.draft_exists", Means = "This code already has a version in progress.",
        Remedy = "Finish or discard that version first.")]
    public const string DraftExists = "STATIC_DRAFT_EXISTS";

    [ErrorCode(403, "error.static_data.maker_only", Means = "Only the person who created the draft can change it, so who made the change stays known.",
        Remedy = "Ask the draft's maker to change it, or start your own draft once it's finished.")]
    public const string MakerOnly = "STATIC_MAKER_ONLY";

    [ErrorCode(422, "error.static_data.scope_not_allowed", Means = "The change is at a scope this table doesn't allow: some tables hold only an organisation's own rows, others only platform-wide rows.",
        Remedy = "Make the change at the table's own scope; platform-wide rows are changed by the platform's administrators.")]
    public const string ScopeNotAllowed = "STATIC_SCOPE_NOT_ALLOWED";

    [ErrorCode(422, "error.static_data.retroactive_change", Means = "The new version would start before the version now in force starts.",
        Remedy = "Set the start date after the start of the version in force.")]
    public const string RetroactiveChange = "STATIC_RETROACTIVE_CHANGE";

    [ErrorCode(422, "error.static_data.import_rejected", Means = "Some lines of the import have errors, so nothing was saved.",
        Remedy = "Correct the lines listed and import again.")]
    public const string ImportRejected = "STATIC_IMPORT_REJECTED";

    [ErrorCode(409, "error.static_data.draft_not_stale", Means = "Someone else's draft can be discarded only once it has been left untouched for the organisation's number of days, and this one was changed more recently.",
        Remedy = "Ask its maker to finish or discard it, or discard it from the time given (discardableFrom), 7 days after its last change unless the static data settings say otherwise.")]
    public const string DraftNotStale = "STATIC_DRAFT_NOT_STALE";

    [ErrorCode(403, "error.static_data.user_required", Means = "Static data changes are made by identified people, for maker-checker.",
        Remedy = "Make the change signed in as yourself.")]
    public const string UserRequired = "STATIC_USER_REQUIRED";
}

/// <summary>An import submitted as one change (BR-016): its change request and the hash its approval is bound to.</summary>
public sealed record StaticImportSubmission(Guid BatchId, Guid ChangeRequestId, int Lines, string Hash);

/// <summary>Creates a module context on the platform administrator's connection, for global rows only.</summary>
public sealed class StaticDataContextFactory<TDbContext>(IServiceProvider services)
    where TDbContext : ModuleDbContext
{
    public TDbContext CreatePlatformAdmin()
    {
        var options = new DbContextOptionsBuilder<TDbContext>()
            .UseNpgsql(services.GetRequiredKeyedService<NpgsqlDataSource>(DataSourceKeys.PlatformAdmin), npgsql => npgsql.UseNodaTime())
            .AddInterceptors(services.GetRequiredService<TenantTransactionInterceptor>())
            .Options;
        return ActivatorUtilities.CreateInstance<TDbContext>(services, options);
    }
}

/// <summary>
/// The static data lifecycle for any generated entity (SDM-002 to SDM-015). Tenant rows are written on the owning
/// module's connection; global rows (tenant_id IS NULL) only on the platform administrator's connection, which the
/// API allows only for the platform operator tenant. Approval itself happens in the Static Data module, which checks
/// that maker and checker differ; this service applies the outcome from its events.
/// </summary>
public sealed class StaticDataService<TDbContext>(
    TDbContext tenantDb,
    StaticDataContextFactory<TDbContext> contexts,
    IExecutionContext execution,
    ITenantContext tenant,
    IStaleDraftSetting staleDrafts,
    IBusinessDate businessDate, IClock clock,
    IFieldProtector protector,
    IEnumerable<IStaticChangeGuard> guards,
    IEnumerable<IStaticSetGuard> setGuards,
    IEnumerable<IStaticRemovalGuard> removalGuards,
    IEnumerable<IStaticRecordValidator> validators,
    IEnumerable<IStaticSubmissionGuard> submissionGuards)
    where TDbContext : ModuleDbContext
{
    /// <summary>PostgreSQL's bytewise collation, under which codes sort as <see cref="StringComparer.Ordinal"/> sorts them.</summary>
    public const string BytewiseCollation = "C";

    public async Task<IReadOnlyList<TEntity>> ListInForce<TEntity>(StaticDataDescriptor descriptor, DateOnly asAt, string? afterCode, int limit,
        CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        await using var transaction = await ReadOnly(tenantDb, cancellationToken);
        var query = InForce(tenantDb.Set<TEntity>(), descriptor, asAt);
        // The cursor, the database's order and the overlay's ordinal sort must agree, or a code on a page boundary is
        // skipped (BR-087): the database's own collation (en_US) ignores underscores, so codes are compared and ordered
        // bytewise ("C"), which is the ordinal order for the ASCII codes static data uses.
        if (afterCode is not null)
        {
            query = query.Where(r => string.Compare(EF.Functions.Collate(r.Code, BytewiseCollation), afterCode) > 0);
        }

        // Fetch both global and tenant rows for each code, then let the tenant row override the baseline.
        var rows = await query.OrderBy(r => EF.Functions.Collate(r.Code, BytewiseCollation)).ThenBy(r => r.TenantId == null).Take(limit * 2)
            .ToListAsync(cancellationToken);
        return Overlay(rows).Take(limit).ToList();
    }

    public async Task<TEntity?> GetInForce<TEntity>(StaticDataDescriptor descriptor, string code, DateOnly asAt, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        await using var transaction = await ReadOnly(tenantDb, cancellationToken);
        var rows = await InForce(tenantDb.Set<TEntity>(), descriptor, asAt).Where(r => r.Code == code).ToListAsync(cancellationToken);
        return Overlay(rows).FirstOrDefault();
    }

    public async Task<IReadOnlyList<TEntity>> Versions<TEntity>(StaticDataDescriptor descriptor, string code, bool global, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        await using var lease = Lease(global);
        await using var transaction = await ReadOnly(lease.Context, cancellationToken);
        var versions = await Scoped(lease.Context.Set<TEntity>(), global).Where(r => r.Code == code).OrderBy(r => r.Version).ToListAsync(cancellationToken);
        await MarkDiscardable(descriptor, versions, cancellationToken);
        return versions;
    }

    /// <summary>The tenant's number of days after which anyone holding a table's maintain function may discard a draft left untouched (DE-016, OQ-204).</summary>
    public Task<int> StaleDraftDiscardDays(CancellationToken cancellationToken) => staleDrafts.StaleDraftDiscardDays(tenant.RequireTenantId(), cancellationToken);

    /// <summary>
    /// DE-016, OQ-204: when a draft may be discarded by someone other than its maker: <paramref name="days"/> 24-hour periods after
    /// it was last touched (created or edited); null for a version that is not discarded at all (submitted, a draft a rejection
    /// returned, a line of an import).
    /// </summary>
    public static DateTimeOffset? DiscardableByOthersFrom(StaticDataDescriptor descriptor, StaticRecord record, int days) =>
        IsDiscardable(descriptor, record) ? StaleFrom(LastTouched(record), days) : null;

    private async Task MarkDiscardable<TEntity>(StaticDataDescriptor descriptor, IReadOnlyList<TEntity> records, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        if (!records.Any(r => IsDiscardable(descriptor, r)))
        {
            return;
        }

        var days = await StaleDraftDiscardDays(cancellationToken);
        foreach (var record in records)
        {
            record.DiscardableByOthersFrom = DiscardableByOthersFrom(descriptor, record, days);
        }
    }

    private static bool IsDiscardable(StaticDataDescriptor descriptor, StaticRecord record) =>
        record.RecordStatus == descriptor.Lifecycle.Draft && record.ChangeRequestId is null && record.ImportBatchId is null;

    /// <summary>The later of when the draft was created and when its maker last edited it.</summary>
    private static DateTimeOffset LastTouched(StaticRecord record) => record.EditedAt is { } edited && edited > record.CreatedAt ? edited : record.CreatedAt;

    /// <summary><paramref name="days"/> 24-hour periods after <paramref name="touched"/>, or the end of time for a number of days past it.</summary>
    private static DateTimeOffset StaleFrom(DateTimeOffset touched, int days) =>
        days < (DateTimeOffset.MaxValue - touched).TotalDays ? touched.AddDays(days) : DateTimeOffset.MaxValue;

    public Task<Result<TEntity>> CreateDraft<TEntity, TInput>(StaticDataDescriptor descriptor, TInput input, bool global, CancellationToken cancellationToken)
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput =>
        Write<TEntity>(global, "CreateDraft", descriptor, async (db, audit) =>
        {
            var checks = CheckWrite<TEntity, TInput>(descriptor, input);
            if (checks is not null)
            {
                return checks;
            }

            var existing = await Scoped(db.Set<TEntity>(), global).Where(r => r.Code == input.Code).ToListAsync(cancellationToken);
            if (existing.FirstOrDefault(r => r.RecordStatus == descriptor.Lifecycle.Draft || descriptor.Lifecycle.Submitted.Contains(r.RecordStatus)
                    || r.RecordStatus == descriptor.Lifecycle.Approved) is { } inProgress)
            {
                // DE-016: the refusal names the version in progress and the way out of each state.
                return Error.Conflict(StaticDataErrorCodes.DraftExists, $"This code already has version {inProgress.Version} in progress ({inProgress.RecordStatus}). "
                    + (inProgress.RecordStatus == descriptor.Lifecycle.Draft
                        ? $"Submit it, or its maker discards it: POST …/{inProgress.Code}/versions/{inProgress.Version}/discard."
                        : inProgress.RecordStatus == descriptor.Lifecycle.Approved
                            ? $"Activate it first: POST …/{inProgress.Code}/versions/{inProgress.Version}/activate."
                            : "Wait for its approval to be decided: a rejection returns it to draft."));
            }

            var current = existing.Where(r => descriptor.Lifecycle.IsInForce(r.RecordStatus)).MaxBy(r => r.Version);
            var entity = new TEntity
            {
                Id = Guid.CreateVersion7(),
                TenantId = global ? null : db.CurrentTenantId,
                Code = input.Code,
                Version = existing.Count == 0 ? 1 : existing.Max(r => r.Version) + 1,
                EffectiveFrom = input.EffectiveFrom ?? businessDate.Today,
                RecordStatus = descriptor.Lifecycle.Draft,
                SupersedesId = current?.Id,
            };
            entity.ApplyCommon(input);
            entity.ApplyFields(input, protector);
            db.Set<TEntity>().Add(entity);
            audit(entity, null);
            return entity;
        }, cancellationToken);

    public Task<Result<TEntity>> EditDraft<TEntity, TInput>(StaticDataDescriptor descriptor, string code, int version, long expectedRowVersion, TInput input,
        bool global, CancellationToken cancellationToken)
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput =>
        Write<TEntity>(global, "EditDraft", descriptor, async (db, audit) =>
        {
            var checks = CheckWrite<TEntity, TInput>(descriptor, input);
            if (checks is not null)
            {
                return checks;
            }

            var loaded = await LoadForChange<TEntity>(db, code, version, expectedRowVersion, global, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.Error;
            }

            var entity = loaded.Value;
            if (entity.RecordStatus != descriptor.Lifecycle.Draft)
            {
                return InvalidTransition("Only drafts can be edited; approved versions are immutable (SDM-002).");
            }

            if (input.Code != entity.Code)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, "The code of a version cannot change.");
            }

            if (entity.CreatedBy != execution.ActorId)
            {
                return Error.Forbidden(StaticDataErrorCodes.MakerOnly, "Only the maker who created the draft edits it, so the maker of the change stays known (SDM-003).");
            }

            var before = Snapshot(entity);
            entity.ApplyCommon(input);
            entity.ApplyFields(input, protector);
            entity.EditedAt = clock.UtcNow; // DE-016, OQ-204: an edit touches the draft, so its time to be discarded by others starts again
            audit(entity, before);
            return entity;
        }, cancellationToken);

    /// <summary>The longest reason for discarding someone else's draft, as the module's other reasons.</summary>
    public const int DiscardReasonMaxLength = 500;

    /// <summary>
    /// DE-016: the maker discards their own draft that was never submitted, and the code is free for a new draft. Drafts are
    /// the only static data rows that may be deleted (SDM-007; the V0144 guard refuses deleting any other status), so the
    /// row is deleted; the audit entry keeps what it held. A line of an import goes with its import, and a draft a
    /// rejection returned (it has a change request) stays for its maker to edit and submit again.
    /// OQ-204 (Ade, 25 November 2026): anyone else who reaches this holds the table's maintain function (the route's function,
    /// FunctionChecks) and may discard the draft once it has been untouched for the tenant's stale_draft_discard_days
    /// (24-hour periods by the clock), giving a reason; it is audited as DiscardStaleDraft, with the reason, the maker and
    /// how many days it was untouched. Before then 409 STATIC_DRAFT_NOT_STALE names when it becomes discardable.
    /// </summary>
    public Task<Result<TEntity>> DiscardDraft<TEntity>(StaticDataDescriptor descriptor, string code, int version, long expectedRowVersion, string? reason,
        bool global, CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        Write<TEntity>(global, "DiscardDraft", descriptor, async (db, audit) =>
        {
            var loaded = await LoadForChange<TEntity>(db, code, version, expectedRowVersion, global, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.Error;
            }

            var entity = loaded.Value;
            if (entity.RecordStatus != descriptor.Lifecycle.Draft)
            {
                return InvalidTransition($"Only a draft is discarded; this version is {entity.RecordStatus} (SDM-007: deprecate or retire instead).");
            }

            if (entity.ChangeRequestId is not null)
            {
                // TODO(spec): whether a draft returned by a rejection may be discarded too (DE-016 covers a draft never submitted).
                return InvalidTransition("This draft was submitted and returned by a rejection; edit it and submit it again.");
            }

            if (entity.ImportBatchId is { } batch)
            {
                return InvalidTransition($"This draft is a line of import {batch}; the import's lines are kept together (BR-016): discard the import as a whole, POST …/imports/{batch}/discard (OQ-203).");
            }

            var before = Snapshot(entity);
            if (entity.CreatedBy == execution.ActorId)
            {
                db.Set<TEntity>().Remove(entity);
                audit(entity, before, null, null);
                return entity;
            }

            // OQ-204: someone else's draft, once it has been left untouched for the tenant's number of days.
            var days = await StaleDraftDiscardDays(cancellationToken);
            var touched = LastTouched(entity);
            var from = StaleFrom(touched, days);
            var now = clock.UtcNow;
            if (now < from)
            {
                return Error.Conflict(StaticDataErrorCodes.DraftNotStale,
                    $"Only its maker discards this draft until it has been untouched for {days} days: anyone holding the table's maintain function may discard it "
                    + $"from {from.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)} (discardableFrom).")
                    with { Extensions = new Dictionary<string, object?> { ["discardableFrom"] = from, ["staleDraftDiscardDays"] = days } };
            }

            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > DiscardReasonMaxLength)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, "A reason is required to discard someone else's draft.",
                    new Dictionary<string, string[]> { ["reason"] = [$"reason is required, at most {DiscardReasonMaxLength} characters: why the draft is discarded."] });
            }

            db.Set<TEntity>().Remove(entity);
            var makerId = Guid.TryParse(entity.CreatedBy, out var maker) ? maker : (Guid?)null;
            if (makerId is { } told && Guid.TryParse(execution.ActorId, out var discardedBy))
            {
                // Ade, 25 November 2026 (OQ-204): the maker is told who discarded it, when and why; a seeded draft has no maker to tell.
                db.Publish(new StaticDataDraftDiscarded(Ref(descriptor, entity), told, discardedBy, now, reason.Trim(), ListPendingOperation(descriptor, global)),
                    descriptor.EntityName, entity.Id, now);
            }

            audit(entity, before, "DiscardStaleDraft", new Dictionary<string, string?>
            {
                ["reason"] = reason.Trim(),
                ["makerId"] = makerId?.ToString(),
                ["daysUntouched"] = ((int)Math.Floor((now - touched).TotalDays)).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["staleDraftDiscardDays"] = days.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
            return entity;
        }, cancellationToken);

    /// <summary>
    /// DE-015: the versions of a table not in force, waiting at one of <paramref name="statuses"/> (a draft, one submitted for
    /// approval, or one approved and waiting to be activated), by ID after <paramref name="afterId"/>: the rows the list in force leaves out.
    /// </summary>
    public async Task<IReadOnlyList<TEntity>> NotInForce<TEntity>(StaticDataDescriptor descriptor, IReadOnlyCollection<string> statuses, bool global, Guid? afterId,
        int limit, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        await using var lease = Lease(global);
        await using var transaction = await ReadOnly(lease.Context, cancellationToken);
        var query = Scoped(lease.Context.Set<TEntity>().AsNoTracking(), global).Where(r => statuses.Contains(r.RecordStatus));
        if (afterId is { } after)
        {
            query = query.Where(r => r.Id.CompareTo(after) > 0);
        }

        var versions = await query.OrderBy(r => r.Id).Take(limit).ToListAsync(cancellationToken);
        await MarkDiscardable(descriptor, versions, cancellationToken);
        return versions;
    }

    /// <summary>Draft → pending approval. Raises StaticDataChangeSubmitted; the Static Data module records the change request.</summary>
    public Task<Result<TEntity>> Submit<TEntity>(StaticDataDescriptor descriptor, string code, int version, long expectedRowVersion, bool global,
        CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        Write<TEntity>(global, "SubmitChange", descriptor, async (db, audit) =>
        {
            var loaded = await LoadForChange<TEntity>(db, code, version, expectedRowVersion, global, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.Error;
            }

            var entity = loaded.Value;
            if (entity.RecordStatus != descriptor.Lifecycle.Draft)
            {
                return InvalidTransition($"Only drafts can be submitted; this version is {entity.RecordStatus}.");
            }

            if (entity.CreatedBy != execution.ActorId)
            {
                return Error.Forbidden(StaticDataErrorCodes.MakerOnly, "Only the maker who created the draft submits it (SDM-003).");
            }

            if (entity.ImportBatchId is { } batch)
            {
                return InvalidTransition($"This draft is a line of import {batch}; the import is submitted as a whole (BR-016).");
            }

            if (await CheckSubmission(db, descriptor, entity, cancellationToken) is { } refused)
            {
                return refused;
            }

            entity.RecordStatus = descriptor.Lifecycle.PendingApproval;
            entity.ChangeRequestId = Guid.CreateVersion7();
            db.Publish(new StaticDataChangeSubmitted(entity.ChangeRequestId.Value, Ref(descriptor, entity), entity.SupersedesId is null ? "CREATE" : "UPDATE",
                Guid.Parse(entity.CreatedBy), descriptor.Tier, descriptor.Scope.ToString(), entity.EffectiveFrom, entity.ChangeReason ?? ""),
                descriptor.EntityName, entity.Id, clock.UtcNow);
            audit(entity, null);
            return entity;
        }, cancellationToken);

    /// <summary>The checks a draft passes to be submitted: alone, or as a line of its import (BR-016).</summary>
    private async Task<Error?> CheckSubmission<TEntity>(TDbContext db, StaticDataDescriptor descriptor, TEntity entity, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        // SDM-013 again on submit: the new period must start after the version it supersedes, and Tier 1 data that is
        // already in force must not change retroactively (SDM-005).
        var current = entity.SupersedesId is { } supersedes
            ? await db.Set<TEntity>().SingleOrDefaultAsync(r => r.Id == supersedes, cancellationToken)
            : null;
        if (current is not null && entity.EffectiveFrom <= current.EffectiveFrom)
        {
            return Error.Validation(StaticDataErrorCodes.RetroactiveChange, "effectiveFrom must be after the start of the version in force.");
        }

        if (current is not null && descriptor.Tier == 1 && entity.EffectiveFrom < businessDate.Today)
        {
            return Error.Validation(StaticDataErrorCodes.RetroactiveChange,
                "Tier 1 data in force cannot change retroactively; use the correction workflow (SDM-005).");
        }

        // A module's own rules for a change to one of its tables (an intermediary's lifecycle, say).
        foreach (var guard in guards.Where(g => g.Schema == descriptor.Schema && g.Table == descriptor.Table))
        {
            var allowed = guard.Check(entity, current);
            if (allowed.IsFailure)
            {
                return allowed.Error;
            }
        }

        // A module's rules across the table: the other codes in force (or on their way) from this version's start.
        var applicable = setGuards.Where(g => g.Schema == descriptor.Schema && g.Table == descriptor.Table).ToList();
        var reading = submissionGuards.Where(g => g.Schema == descriptor.Schema && g.Table == descriptor.Table).ToList();
        if (applicable.Count > 0 || reading.Count > 0)
        {
            string[] closed = ["DRAFT", "VALIDATED", "WITHDRAWN", "RETIRED"];
            var others = (await db.Set<TEntity>().AsNoTracking()
                    .Where(r => r.Code != entity.Code && !closed.Contains(r.RecordStatus) && r.EffectiveFrom <= entity.EffectiveFrom
                                && (r.EffectiveTo == null || r.EffectiveTo > entity.EffectiveFrom))
                    .ToListAsync(cancellationToken))
                .GroupBy(r => r.Code).Select(g => (StaticRecord)g.OrderByDescending(r => r.Version).First()).ToList();
            foreach (var guard in applicable)
            {
                var allowed = guard.Check(entity, others);
                if (allowed.IsFailure)
                {
                    return allowed.Error;
                }
            }

            if (reading.Count > 0)
            {
                // The import's other lines are drafts, so the set above leaves them out: two lines of one import can break a rule together.
                var importLines = entity.ImportBatchId is { } batchId
                    ? (await db.Set<TEntity>().AsNoTracking().Where(r => r.ImportBatchId == batchId && r.Id != entity.Id).ToListAsync(cancellationToken)).Cast<StaticRecord>().ToList()
                    : [];
                foreach (var guard in reading)
                {
                    var allowed = await guard.Check(db, entity, others, importLines, cancellationToken);
                    if (allowed.IsFailure)
                    {
                        return allowed.Error;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Approved → active (reference) or published (configuration). Raises StaticDataVersionActivated (SDM-009).</summary>
    public Task<Result<TEntity>> Activate<TEntity>(StaticDataDescriptor descriptor, string code, int version, long expectedRowVersion, bool global,
        CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        Transition<TEntity>(descriptor, code, version, expectedRowVersion, global, "ActivateVersion", [descriptor.Lifecycle.Approved], descriptor.Lifecycle.Active,
            (db, entity) => db.Publish(Activated(descriptor, entity),
                descriptor.EntityName, entity.Id, clock.UtcNow),
            cancellationToken);

    public Task<Result<TEntity>> Deprecate<TEntity>(StaticDataDescriptor descriptor, string code, int version, long expectedRowVersion, bool global,
        CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        Transition<TEntity>(descriptor, code, version, expectedRowVersion, global, "DeprecateCode", descriptor.Lifecycle.InForce, descriptor.Lifecycle.Deprecated,
            (db, entity) => db.Publish(new StaticDataCodeDeprecated(entity.ChangeRequestId, Ref(descriptor, entity)), descriptor.EntityName, entity.Id, clock.UtcNow),
            cancellationToken);

    public Task<Result<TEntity>> Retire<TEntity>(StaticDataDescriptor descriptor, string code, int version, long expectedRowVersion, bool global,
        CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        Transition<TEntity>(descriptor, code, version, expectedRowVersion, global, "RetireCode",
            descriptor.Lifecycle == StaticLifecycle.Reference ? [descriptor.Lifecycle.Deprecated] : [.. descriptor.Lifecycle.InForce, descriptor.Lifecycle.Deprecated],
            descriptor.Lifecycle.Retired, (_, _) => { }, cancellationToken);

    /// <summary>
    /// Applies an approval decided by the Static Data module. The version it supersedes is closed at the new version's
    /// start, because approved versions already count for the no-overlap rule (SDM-004). Idempotent.
    /// </summary>
    public async Task ApplyApproval<TEntity>(StaticDataDescriptor descriptor, StaticDataChangeApproved approved, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        await ApplyDecision<TEntity>(approved.Record, async db =>
        {
            var entity = await db.Set<TEntity>().SingleOrDefaultAsync(r => r.Id == approved.Record.RecordId, cancellationToken);
            if (entity is null || entity.RecordStatus != descriptor.Lifecycle.PendingApproval || entity.ChangeRequestId != approved.ChangeRequestId)
            {
                return;
            }

            if (entity.SupersedesId is { } supersedes
                && await db.Set<TEntity>().SingleOrDefaultAsync(r => r.Id == supersedes, cancellationToken) is { } previous
                && (previous.EffectiveTo is null || previous.EffectiveTo > entity.EffectiveFrom))
            {
                previous.EffectiveTo = entity.EffectiveFrom;
                // OQ-210 (Ade, 1 December 2026): the version in force is closed in its own statement before the new one counts as approved.
                // The no-overlap constraint is checked row by row, and EF orders the updates of one save by key, so relying on the save would
                // depend on the two rows' ids sorting in time. Both statements are in the same transaction (the consumer's, or the one below).
                await db.SaveChangesAsync(cancellationToken);
            }

            entity.RecordStatus = descriptor.Lifecycle.Approved;
            entity.ApprovedAt = approved.ApprovedAt;
            entity.ApprovedBy = approved.CheckerId.ToString();
        }, cancellationToken);
    }

    /// <summary>Applies a rejection: the version goes back to draft for the maker to correct. Idempotent.</summary>
    public async Task ApplyRejection<TEntity>(StaticDataDescriptor descriptor, StaticDataChangeRejected rejected, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        await ApplyDecision<TEntity>(rejected.Record, async db =>
        {
            var entity = await db.Set<TEntity>().SingleOrDefaultAsync(r => r.Id == rejected.Record.RecordId, cancellationToken);
            if (entity is not null && entity.RecordStatus == descriptor.Lifecycle.PendingApproval && entity.ChangeRequestId == rejected.ChangeRequestId)
            {
                entity.RecordStatus = descriptor.Lifecycle.Draft;
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Creates drafts for every line, all or nothing (SDM-012). Each line is validated, then inserted under a savepoint
    /// so every rejected line is reported, not just the first.
    /// </summary>
    public async Task<Result<(int Count, Guid BatchId)>> Import<TEntity, TInput>(StaticDataDescriptor descriptor, IReadOnlyList<TInput> lines, string fileRef, bool global,
        CancellationToken cancellationToken, Guid? batchId = null)
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput
    {
        if (RequireUser() is { } userError)
        {
            return userError;
        }

        var batch = batchId ?? Guid.CreateVersion7();
        await using var lease = Lease(global);
        var context = lease.Context;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var errors = await Stage<TEntity, TInput>(context, transaction, descriptor, lines, global, batch, cancellationToken);
        var submittedBy = Guid.Parse(execution.ActorId);
        if (errors.Count > 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            context.ChangeTracker.Clear();
            await using var report = await context.Database.BeginTransactionAsync(cancellationToken);
            context.Publish(new StaticDataImportRejected(batch, descriptor.EntityCode, fileRef, lines.Count, submittedBy, errors, global),
                "ImportBatch", batch, clock.UtcNow);
            await context.SaveChangesAsync(cancellationToken);
            await report.CommitAsync(cancellationToken);
            return Error.Validation(StaticDataErrorCodes.ImportRejected, $"The import was rejected: {errors.Count} line error(s). Nothing was saved.",
                errors.GroupBy(e => $"line {e.Line}").ToDictionary(g => g.Key, g => g.Select(e => $"{e.Field}: {e.Message}").ToArray()));
        }

        context.Publish(new StaticDataImportCompleted(batch, descriptor.EntityCode, fileRef, lines.Count, submittedBy, global), "ImportBatch", batch, clock.UtcNow);
        context.PublishAudit([new AuditEntry("STATIC_DATA", "CommitImport", descriptor.EntityCode, batch.ToString(),
            new Dictionary<string, string?> { ["rows"] = lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), ["global"] = global.ToString() })],
            AuditOutcome.Success);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (lines.Count, batch);
    }

    /// <summary>
    /// AIA-085: the lines as an import would take them, saving nothing. Every check the import makes is made, the database's own included: the lines are
    /// inserted in a transaction that is then rolled back, and no event is raised.
    /// </summary>
    public async Task<IReadOnlyList<ImportLineError>> CheckImport<TEntity, TInput>(StaticDataDescriptor descriptor, IReadOnlyList<TInput> lines, CancellationToken cancellationToken)
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput
    {
        if (RequireUser() is { } userError)
        {
            return [new ImportLineError(0, "user", userError.Message)];
        }

        await using var lease = Lease(global: false);
        var context = lease.Context;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            return await Stage<TEntity, TInput>(context, transaction, descriptor, lines, global: false, Guid.CreateVersion7(), cancellationToken, checkSubmission: true);
        }
        finally
        {
            await transaction.RollbackAsync(cancellationToken);
            context.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// The import's checks and inserts, in the caller's transaction: each line is validated, then inserted under a savepoint so every rejected line is
    /// reported, not just the first. The caller commits or rolls back.
    /// </summary>
    private async Task<List<ImportLineError>> Stage<TEntity, TInput>(TDbContext context, IDbContextTransaction transaction, StaticDataDescriptor descriptor,
        IReadOnlyList<TInput> lines, bool global, Guid batchId, CancellationToken cancellationToken, bool checkSubmission = false)
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput
    {
        var errors = new List<ImportLineError>();
        for (var i = 0; i < lines.Count; i++)
        {
            var scopeError = CheckScope(descriptor, global);
            foreach (var (field, messages) in lines[i].Validate().Concat(ValidateRecord<TEntity, TInput>(descriptor, lines[i])))
            {
                errors.AddRange(messages.Select(m => new ImportLineError(i + 1, field, m)));
            }

            if (scopeError is not null)
            {
                errors.Add(new ImportLineError(i + 1, "scope", scopeError.Message));
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        var existingCodes = await Scoped(context.Set<TEntity>(), global).Select(r => r.Code).Distinct().ToListAsync(cancellationToken);
        for (var i = 0; i < lines.Count; i++)
        {
            if (existingCodes.Contains(lines[i].Code) || lines.Take(i).Any(l => l.Code == lines[i].Code))
            {
                errors.Add(new ImportLineError(i + 1, "code", "The code already exists; change existing codes through a new version."));
                continue;
            }

            var entity = new TEntity
            {
                Id = Guid.CreateVersion7(),
                TenantId = global ? null : context.CurrentTenantId,
                Code = lines[i].Code,
                Version = 1,
                EffectiveFrom = lines[i].EffectiveFrom ?? businessDate.Today,
                RecordStatus = descriptor.Lifecycle.Draft,
                ImportBatchId = batchId,
            };
            entity.ApplyCommon(lines[i]);
            entity.ApplyFields(lines[i], protector);
            await transaction.CreateSavepointAsync("line", cancellationToken);
            context.Set<TEntity>().Add(entity);
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException postgres)
            {
                await transaction.RollbackToSavepointAsync("line", cancellationToken);
                context.Entry(entity).State = EntityState.Detached;
                errors.Add(new ImportLineError(i + 1, postgres.ColumnName ?? postgres.ConstraintName ?? "row", DescribeDatabaseError(postgres)));
                continue;
            }

            // AIA-085: a check made before a SETUP submission makes the submission's own checks too (the module's rules for the table and across its rows),
            // so a batch isn't refused part-way through a submission for a reason the check could have seen.
            if (checkSubmission && await CheckSubmission(context, descriptor, entity, cancellationToken) is { } refused)
            {
                errors.Add(new ImportLineError(i + 1, refused.Details?.Keys.FirstOrDefault() ?? "row", refused.Message));
            }
        }

        return errors;
    }

    /// <summary>
    /// AIA-086: one table's batch of a SETUP change set, imported as drafts and submitted to the set (BR-016), with the batch's id chosen by the set. Resumable:
    /// lines already imported in the batch are submitted, and a batch already submitted is returned as it stands, so a retry does nothing twice.
    /// </summary>
    public async Task<Result<StaticImportSubmission>> ImportToSet<TEntity, TInput>(StaticDataDescriptor descriptor, IReadOnlyList<TInput> lines, Guid batchId, Guid setId,
        CancellationToken cancellationToken)
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput
    {
        if (RequireUser() is { } userError)
        {
            return userError;
        }

        List<TEntity> existing;
        await using (var read = await ReadOnly(tenantDb, cancellationToken))
        {
            existing = await Scoped(tenantDb.Set<TEntity>().AsNoTracking(), global: false).Where(r => r.ImportBatchId == batchId).OrderBy(r => r.Code).ThenBy(r => r.Version)
                .ToListAsync(cancellationToken);
        }

        if (existing.Count > 0 && existing.All(l => l.RecordStatus == descriptor.Lifecycle.PendingApproval && l.ChangeRequestId is not null))
        {
            return new StaticImportSubmission(batchId, existing[0].ChangeRequestId!.Value, existing.Count, ImportHash(existing));
        }

        if (existing.Count == 0)
        {
            var imported = await Import<TEntity, TInput>(descriptor, lines, $"SETUP:{setId}", global: false, cancellationToken, batchId);
            if (imported.IsFailure)
            {
                return imported.Error;
            }

            // The submission hashes the lines as stored, which its approval compares with; not the import's copies still tracked here.
            tenantDb.ChangeTracker.Clear();
        }

        return await SubmitImport<TEntity>(descriptor, batchId, global: false, cancellationToken, setId);
    }

    /// <summary>BR-016: an import's lines (its drafts, or the versions they became), in code order, for the maker and the checker.</summary>
    public async Task<Result<IReadOnlyList<TEntity>>> ImportLines<TEntity>(Guid batchId, bool global, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        await using var lease = Lease(global);
        await using var transaction = await ReadOnly(lease.Context, cancellationToken);
        var lines = await Scoped(lease.Context.Set<TEntity>().AsNoTracking(), global).Where(r => r.ImportBatchId == batchId)
            .OrderBy(r => r.Code).ThenBy(r => r.Version).ToListAsync(cancellationToken);
        return lines.Count == 0 ? Error.NotFound(ErrorCodes.NotFound, "The import was not found.") : lines;
    }

    /// <summary>
    /// BR-016 (signed off 27 October 2026): the maker submits an import as one change. Every line must still be a draft of
    /// theirs and pass the checks a draft passes alone; then all go to pending approval under one change request, whose
    /// approval is bound to the hash of the complete import. Raises StaticDataImportSubmitted; the Static Data module
    /// records the change request and asks Workflow for one approval of the table's tier.
    /// </summary>
    public async Task<Result<StaticImportSubmission>> SubmitImport<TEntity>(StaticDataDescriptor descriptor, Guid batchId, bool global, CancellationToken cancellationToken,
        Guid? setupSetId = null)
        where TEntity : StaticRecord
    {
        if (RequireUser() is { } userError)
        {
            return userError;
        }

        if (CheckScope(descriptor, global) is { } scopeError)
        {
            return scopeError;
        }

        await using var lease = Lease(global);
        var context = lease.Context;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var lines = await Scoped(context.Set<TEntity>(), global).Where(r => r.ImportBatchId == batchId).OrderBy(r => r.Code).ThenBy(r => r.Version)
            .ToListAsync(cancellationToken);
        if (lines.Count == 0)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The import was not found.");
        }

        if (lines.FirstOrDefault(l => l.RecordStatus != descriptor.Lifecycle.Draft) is { } notDraft)
        {
            return InvalidTransition($"Line {notDraft.Code} is {notDraft.RecordStatus}: an import is submitted while every line is a draft.");
        }

        if (lines.Any(l => l.CreatedBy != execution.ActorId))
        {
            return Error.Forbidden(StaticDataErrorCodes.MakerOnly, "Only the maker who imported the lines submits the import (SDM-003).");
        }

        foreach (var line in lines)
        {
            if (await CheckSubmission(context, descriptor, line, cancellationToken) is { } refused)
            {
                return refused with { Message = $"Line {line.Code}: {refused.Message}" };
            }
        }

        var changeRequestId = Guid.CreateVersion7();
        foreach (var line in lines)
        {
            line.RecordStatus = descriptor.Lifecycle.PendingApproval;
            line.ChangeRequestId = changeRequestId;
        }

        var hash = ImportHash(lines);
        var maker = Guid.Parse(execution.ActorId);
        context.Publish(new StaticDataImportSubmitted(changeRequestId, batchId, Ref(descriptor, lines[0]), lines.Count, hash, maker, descriptor.Tier,
            descriptor.Scope.ToString(), lines.Min(l => l.EffectiveFrom), lines[0].ChangeReason ?? "", setupSetId), "ImportBatch", batchId, clock.UtcNow);
        context.PublishAudit([new AuditEntry("STATIC_DATA", "SubmitImport", descriptor.EntityCode, batchId.ToString(),
            new Dictionary<string, string?> { ["changeRequest"] = changeRequestId.ToString(), ["lines"] = lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["hash"] = hash, ["global"] = global.ToString(), ["setupSet"] = setupSetId?.ToString() })], AuditOutcome.Success);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict(ErrorCodes.ConcurrencyConflict, "A line was changed by another request. Read the import again and retry.");
        }

        await transaction.CommitAsync(cancellationToken);
        return new StaticImportSubmission(batchId, changeRequestId, lines.Count, hash);
    }

    /// <summary>
    /// BR-016: the import's approval, from the Static Data module. Every line is approved in one transaction, and only if the
    /// lines still hash as they did when submitted; otherwise nothing is applied and the delivery parks (D-5). Idempotent.
    /// </summary>
    public async Task ApplyImportApproval<TEntity>(StaticDataDescriptor descriptor, StaticDataImportApproved approved, CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        await ApplyDecision<TEntity>(approved.Record, async db =>
        {
            var lines = await db.Set<TEntity>().Where(r => r.ChangeRequestId == approved.ChangeRequestId).OrderBy(r => r.Code).ThenBy(r => r.Version)
                .ToListAsync(cancellationToken);
            var done = approved.SetupSetId is null ? descriptor.Lifecycle.Approved : descriptor.Lifecycle.Active;
            if (lines.Count > 0 && lines.All(l => l.RecordStatus == done))
            {
                return;
            }

            if (lines.Count != approved.LineCount || lines.Any(l => l.RecordStatus != descriptor.Lifecycle.PendingApproval) || ImportHash(lines) != approved.Hash)
            {
                throw new Application.Messaging.PrerequisiteMissingException(Application.Messaging.PrerequisiteCodes.ApprovalNotApplied,
                    $"STATIC_DATA_IMPORT:{approved.ChangeRequestId}");
            }

            foreach (var line in lines)
            {
                line.RecordStatus = descriptor.Lifecycle.Approved;
                line.ApprovedAt = approved.ApprovedAt;
                line.ApprovedBy = approved.CheckerId.ToString();
            }

            // AIA-086: a SETUP change set's batch is put in force as it is approved, every line in this one transaction (SDM-009 for each), and the set is
            // told so it applies its next batch, in dependency order.
            if (approved.SetupSetId is { } setId)
            {
                foreach (var line in lines)
                {
                    line.RecordStatus = descriptor.Lifecycle.Active;
                    db.Publish(Activated(descriptor, line), descriptor.EntityName,
                        line.Id, clock.UtcNow);
                }

                db.Publish(new StaticDataSetupBatchApplied(setId, approved.ChangeRequestId, approved.BatchId, descriptor.EntityCode, lines.Count), "ImportBatch",
                    approved.BatchId, clock.UtcNow);
                db.PublishAudit([new AuditEntry("STATIC_DATA", "ApplySetupBatch", descriptor.EntityCode, approved.BatchId.ToString(),
                    new Dictionary<string, string?> { ["setupSet"] = setId.ToString(), ["lines"] = lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["checker"] = approved.CheckerId.ToString() })], AuditOutcome.Success);
            }
        }, cancellationToken);

    /// <summary>BR-016: an import not approved (rejected, expired, withdrawn) returns every line to draft, as a whole. Idempotent.</summary>
    public async Task ApplyImportRejection<TEntity>(StaticDataDescriptor descriptor, StaticDataImportNotApproved rejected, CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        await ApplyDecision<TEntity>(rejected.Record, async db =>
        {
            var pending = db.Set<TEntity>().Where(r => r.ChangeRequestId == rejected.ChangeRequestId && r.RecordStatus == descriptor.Lifecycle.PendingApproval);
            if (rejected.SetupSetId is null)
            {
                foreach (var line in await pending.ToListAsync(cancellationToken))
                {
                    line.RecordStatus = descriptor.Lifecycle.Draft;
                }

                return;
            }

            // AIA-086: a SETUP change set not approved leaves nothing behind. Its drafts are discarded (only a draft may be deleted, SDM-007), so the setup
            // can be submitted again; the import and its change request stay on record.
            var draft = descriptor.Lifecycle.Draft;
            await pending.ExecuteUpdateAsync(u => u.SetProperty(r => r.RecordStatus, draft), cancellationToken);
            var discarded = await db.Set<TEntity>().Where(r => r.ChangeRequestId == rejected.ChangeRequestId && r.RecordStatus == draft).ExecuteDeleteAsync(cancellationToken);
            db.PublishAudit([new AuditEntry("STATIC_DATA", "DiscardSetupBatch", descriptor.EntityCode, rejected.BatchId.ToString(),
                new Dictionary<string, string?> { ["setupSet"] = rejected.SetupSetId.ToString(), ["lines"] = discarded.ToString(System.Globalization.CultureInfo.InvariantCulture) })],
                AuditOutcome.Success);
        }, cancellationToken);

    /// <summary>BR-016: an approved import is put in force as a whole, every line in one transaction (SDM-009 for each).</summary>
    public async Task<Result<int>> ActivateImport<TEntity>(StaticDataDescriptor descriptor, Guid batchId, bool global, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        if (RequireUser() is { } userError)
        {
            return userError;
        }

        await using var lease = Lease(global);
        var context = lease.Context;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var lines = await Scoped(context.Set<TEntity>(), global).Where(r => r.ImportBatchId == batchId).ToListAsync(cancellationToken);
        if (lines.Count == 0)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The import was not found.");
        }

        if (lines.FirstOrDefault(l => l.RecordStatus != descriptor.Lifecycle.Approved) is { } waiting)
        {
            return InvalidTransition($"Line {waiting.Code} is {waiting.RecordStatus}: an import is activated once every line is approved.");
        }

        foreach (var line in lines)
        {
            line.RecordStatus = descriptor.Lifecycle.Active;
            context.Publish(Activated(descriptor, line), descriptor.EntityName,
                line.Id, clock.UtcNow);
        }

        context.PublishAudit([new AuditEntry("STATIC_DATA", "ActivateImport", descriptor.EntityCode, batchId.ToString(),
            new Dictionary<string, string?> { ["lines"] = lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), ["global"] = global.ToString() })],
            AuditOutcome.Success);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return lines.Count;
    }

    /// <summary>
    /// OQ-203 (Ade, 26 November 2026): an import never submitted is discarded as a whole, under the rules of a draft (DE-016, OQ-204). "Never
    /// submitted" is every line still a draft with no change request: an import whose lines went to approval, or that a rejection returned
    /// (its lines carry the change request), is not discarded (409 INVALID_STATE_TRANSITION), as a draft a rejection returned is not. Its
    /// maker discards it at any time (DiscardImport); anyone else reaching this holds the table's maintain function and discards it, with a
    /// reason, once no line has been touched for the tenant's stale_draft_discard_days (DiscardStaleImport); sooner, 409
    /// STATIC_DRAFT_NOT_STALE with discardableFrom. Every line is deleted in one transaction and audited with what it held, and
    /// sdm.StaticDataImportDiscarded tells Static Data (the import reads DISCARDED) and, when someone else discarded it, the maker.
    /// </summary>
    public async Task<Result<int>> DiscardImport<TEntity>(StaticDataDescriptor descriptor, Guid batchId, string? reason, bool global, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        if (RequireUser() is { } userError)
        {
            return userError;
        }

        if (CheckScope(descriptor, global) is { } scopeError)
        {
            return scopeError;
        }

        await using var lease = Lease(global);
        var context = lease.Context;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var lines = await Scoped(context.Set<TEntity>(), global).Where(r => r.ImportBatchId == batchId).OrderBy(r => r.Code).ThenBy(r => r.Version)
            .ToListAsync(cancellationToken);
        if (lines.Count == 0)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The import was not found.");
        }

        if (lines.FirstOrDefault(l => l.RecordStatus != descriptor.Lifecycle.Draft) is { } notDraft)
        {
            return InvalidTransition($"Line {notDraft.Code} is {notDraft.RecordStatus}: only an import never submitted is discarded, while every line is a draft (SDM-007).");
        }

        if (lines.Any(l => l.ChangeRequestId is not null))
        {
            // TODO(spec): OQ-204, as a draft a rejection returned: whether an import a rejection returned may be discarded too.
            return InvalidTransition("This import was submitted and returned by a rejection; edit its lines and submit it again.");
        }

        var maker = lines[0].CreatedBy;
        var makerId = Guid.TryParse(maker, out var parsedMaker) ? parsedMaker : (Guid?)null;
        var ownImport = lines.All(l => l.CreatedBy == execution.ActorId);
        var now = clock.UtcNow;
        var touched = lines.Max(LastTouched);
        Dictionary<string, string?> extra;
        string operation;
        if (ownImport)
        {
            operation = "DiscardImport";
            extra = new Dictionary<string, string?>();
        }
        else
        {
            // OQ-204's rule for someone else's draft, counted from the last change to any line.
            var days = await StaleDraftDiscardDays(cancellationToken);
            var from = StaleFrom(touched, days);
            if (now < from)
            {
                return Error.Conflict(StaticDataErrorCodes.DraftNotStale,
                    $"Only its maker discards this import until no line has been touched for {days} days: anyone holding the table's maintain function may discard it "
                    + $"from {from.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)} (discardableFrom).")
                    with { Extensions = new Dictionary<string, object?> { ["discardableFrom"] = from, ["staleDraftDiscardDays"] = days } };
            }

            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > DiscardReasonMaxLength)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, "A reason is required to discard someone else's import.",
                    new Dictionary<string, string[]> { ["reason"] = [$"reason is required, at most {DiscardReasonMaxLength} characters: why the import is discarded."] });
            }

            operation = "DiscardStaleImport";
            extra = new Dictionary<string, string?>
            {
                ["reason"] = reason.Trim(),
                ["makerId"] = makerId?.ToString(),
                ["daysUntouched"] = ((int)Math.Floor((now - touched).TotalDays)).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["staleDraftDiscardDays"] = days.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
        }

        extra["importBatchId"] = batchId.ToString();
        extra["lines"] = lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var entries = new List<AuditEntry>();
        foreach (var line in lines)
        {
            var details = AuditDetails(descriptor, line, Snapshot(line), global);
            foreach (var (key, value) in extra)
            {
                details[key] = value;
            }

            entries.Add(new AuditEntry("STATIC_DATA", operation, descriptor.EntityCode, line.Id.ToString(), details));
            context.Set<TEntity>().Remove(line);
        }

        if (makerId is { } told && Guid.TryParse(execution.ActorId, out var discardedBy))
        {
            context.Publish(new StaticDataImportDiscarded(batchId, Ref(descriptor, lines[0]), lines.Count, told, discardedBy, now, ownImport ? null : reason!.Trim(),
                ListPendingOperation(descriptor, global)), "ImportBatch", batchId, now);
        }

        context.PublishAudit(entries, AuditOutcome.Success);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict(ErrorCodes.ConcurrencyConflict, "A line was changed by another request. Read the import again and retry.");
        }

        await transaction.CommitAsync(cancellationToken);
        return lines.Count;
    }

    /// <summary>
    /// OQ-203 (Ade, 26 November 2026): the operationId of the table's list of versions not in force (List{Table}Pending, Global for the platform rows), the
    /// table's page a discarded draft or import links to. The API names its operations from <see cref="StaticDataDescriptor.OperationName"/>.
    /// </summary>
    public static string ListPendingOperation(StaticDataDescriptor descriptor, bool global) => $"List{descriptor.OperationName}Pending{(global ? "Global" : "")}";

    /// <summary>
    /// The hash an import's approval is bound to: SHA-256 over every line in code order, each its full record without the
    /// fields its approval itself changes (status, change request, approver, row version).
    /// </summary>
    public static string ImportHash(IEnumerable<StaticRecord> lines)
    {
        string[] volatileFields = ["recordStatus", "changeRequestId", "approvedAt", "approvedBy", "rowVersion", "displayLabel", "displayLabelLanguage"];
        var text = new System.Text.StringBuilder();
        foreach (var line in lines.OrderBy(l => l.Code, StringComparer.Ordinal).ThenBy(l => l.Version))
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(Snapshot(line))!.AsObject();
            foreach (var field in volatileFields)
            {
                node.Remove(field);
            }

            text.Append(node.ToJsonString()).Append('\n');
        }

        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>A version's activation, with what its table's facts name (a feature entitlement's tenant and feature, StaticActivationFacts).</summary>
    public static StaticDataVersionActivated Activated(StaticDataDescriptor descriptor, StaticRecord entity) =>
        StaticActivationFacts.Entitlement(descriptor, entity) is { } named
            ? new StaticDataVersionActivated(entity.ChangeRequestId, Ref(descriptor, entity), entity.EffectiveFrom, entity.EffectiveTo, named.Tenant, named.Feature)
            : new StaticDataVersionActivated(entity.ChangeRequestId, Ref(descriptor, entity), entity.EffectiveFrom, entity.EffectiveTo);

    public static StaticRecordRef Ref(StaticDataDescriptor descriptor, StaticRecord entity) =>
        new(descriptor.Schema, descriptor.Table, descriptor.EntityCode, descriptor.ModuleRoute, descriptor.EntityRoute, entity.Id, entity.Code, entity.Version,
            entity.TenantId is null);

    private Task<Result<TEntity>> Transition<TEntity>(StaticDataDescriptor descriptor, string code, int version, long expectedRowVersion, bool global,
        string operation, string[] from, string to, Action<TDbContext, TEntity> publish, CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        Write<TEntity>(global, operation, descriptor, async (db, audit) =>
        {
            var loaded = await LoadForChange<TEntity>(db, code, version, expectedRowVersion, global, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.Error;
            }

            var entity = loaded.Value;
            if (!from.Contains(entity.RecordStatus))
            {
                return InvalidTransition($"{operation} is not allowed when the version is {entity.RecordStatus}.");
            }

            // A module's rules for a code leaving force (OQ-190): checked against the other codes in force or on their way today.
            if (to == descriptor.Lifecycle.Deprecated || to == descriptor.Lifecycle.Retired)
            {
                var applicable = removalGuards.Where(g => g.Schema == descriptor.Schema && g.Table == descriptor.Table).ToList();
                if (applicable.Count > 0)
                {
                    string[] closed = ["DRAFT", "VALIDATED", "WITHDRAWN", "RETIRED", "DEPRECATED"];
                    var today = businessDate.Today;
                    var others = (await db.Set<TEntity>().AsNoTracking()
                            .Where(r => r.Code != entity.Code && !closed.Contains(r.RecordStatus) && (r.EffectiveTo == null || r.EffectiveTo > today))
                            .ToListAsync(cancellationToken))
                        .GroupBy(r => r.Code).Select(g => (StaticRecord)g.OrderByDescending(r => r.Version).First()).ToList();
                    foreach (var guard in applicable)
                    {
                        var allowed = guard.Check(entity, others);
                        if (allowed.IsFailure)
                        {
                            return allowed.Error;
                        }
                    }
                }
            }

            var before = entity.RecordStatus;
            entity.RecordStatus = to;
            publish(db, entity);
            audit(entity, before);
            return entity;
        }, cancellationToken);

    /// <summary>Runs one change in one transaction, with the audit entry and events in the same commit.</summary>
    private Task<Result<TEntity>> Write<TEntity>(bool global, string operation, StaticDataDescriptor descriptor,
        Func<TDbContext, Action<TEntity, string?>, Task<Result<TEntity>>> change, CancellationToken cancellationToken)
        where TEntity : StaticRecord =>
        Write<TEntity>(global, operation, descriptor, (db, audit) => change(db, (entity, before) => audit(entity, before, null, null)), cancellationToken);

    /// <summary>
    /// Runs one change in one transaction, with the audit entry and events in the same commit. The change may audit under another
    /// operation than <paramref name="operation"/>, and add details of its own.
    /// </summary>
    private async Task<Result<TEntity>> Write<TEntity>(bool global, string operation, StaticDataDescriptor descriptor,
        Func<TDbContext, Action<TEntity, string?, string?, IReadOnlyDictionary<string, string?>?>, Task<Result<TEntity>>> change, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        if (RequireUser() is { } userError)
        {
            return userError;
        }

        if (CheckScope(descriptor, global) is { } scopeError)
        {
            return scopeError;
        }

        await using var lease = Lease(global);
        var context = lease.Context;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var entries = new List<AuditEntry>();
        var result = await change(context, (entity, before, audited, extra) =>
        {
            var details = AuditDetails(descriptor, entity, before, global);
            foreach (var (key, value) in extra ?? new Dictionary<string, string?>())
            {
                details[key] = value;
            }

            entries.Add(new AuditEntry("STATIC_DATA", audited ?? operation, descriptor.EntityCode, entity.Id.ToString(), details));
        });
        if (result.IsFailure)
        {
            await transaction.RollbackAsync(cancellationToken);
            return result;
        }

        context.PublishAudit(entries, AuditOutcome.Success);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict(ErrorCodes.ConcurrencyConflict, "The record was changed by another request. Read it again and retry.");
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task ApplyDecision<TEntity>(StaticRecordRef record, Func<TDbContext, Task> apply, CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        if (!record.Global)
        {
            // Runs inside the consumer's inbox transaction on the module context.
            await apply(tenantDb);
            return;
        }

        // A global row: only the platform administrator's connection may change it. The inbox row commits separately on
        // the module connection, which is safe because applying a decision twice changes nothing.
        await using var admin = contexts.CreatePlatformAdmin();
        await using var transaction = await admin.Database.BeginTransactionAsync(cancellationToken);
        await apply(admin);
        await admin.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<Result<TEntity>> LoadForChange<TEntity>(TDbContext db, string code, int version, long expectedRowVersion, bool global,
        CancellationToken cancellationToken)
        where TEntity : StaticRecord
    {
        var entity = await Scoped(db.Set<TEntity>(), global).SingleOrDefaultAsync(r => r.Code == code && r.Version == version, cancellationToken);
        if (entity is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The static data version was not found.");
        }

        return entity.RowVersion == expectedRowVersion
            ? entity
            : Error.PreconditionFailed(ErrorCodes.PreconditionFailed, "The version has changed since it was read.");
    }

    private Error? RequireUser() =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out _)
            ? null
            : Error.Forbidden(StaticDataErrorCodes.UserRequired, "Static data changes are made by identified users (maker-checker, SDM-003).");

    private static Error? CheckScope(StaticDataDescriptor descriptor, bool global) =>
        global && !descriptor.AllowsGlobalRows
            ? Error.Validation(StaticDataErrorCodes.ScopeNotAllowed, $"{descriptor.EntityName} is tenant-owned (scope T); it has no global rows.")
            : !global && !descriptor.AllowsTenantRows
                ? Error.Forbidden(StaticDataErrorCodes.ScopeNotAllowed, $"{descriptor.EntityName} is platform-global (scope G); only platform administrators change it.")
                : null;

    private Error? CheckWrite<TEntity, TInput>(StaticDataDescriptor descriptor, TInput input)
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput
    {
        var errors = input.Validate();
        var code = ErrorCodes.ValidationFailed;
        if (errors.Count == 0)
        {
            errors = ValidateRecord<TEntity, TInput>(descriptor, input);
            code = validators.FirstOrDefault(v => v.Schema == descriptor.Schema && v.Table == descriptor.Table)?.RefusalCode ?? code;
        }

        return errors.Count > 0 ? Error.Validation(code, "The static data record is not valid.", errors) : null;
    }

    /// <summary>A module's own rules across a table's fields (IStaticRecordValidator), checked on a probe built from the input.</summary>
    private IReadOnlyDictionary<string, string[]> ValidateRecord<TEntity, TInput>(StaticDataDescriptor descriptor, TInput input)
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput
    {
        var applicable = validators.Where(v => v.Schema == descriptor.Schema && v.Table == descriptor.Table).ToList();
        if (applicable.Count == 0 || input.Validate().Count > 0)
        {
            return new Dictionary<string, string[]>();
        }

        var probe = new TEntity();
        probe.ApplyCommon(input);
        probe.ApplyFields(input, protector);
        return applicable.SelectMany(v => v.Validate(probe)).GroupBy(e => e.Key).ToDictionary(g => g.Key, g => g.SelectMany(e => e.Value).ToArray());
    }

    /// <summary>The module context for tenant rows (shared with the request), or a new platform administrator context for global rows.</summary>
    private ContextLease Lease(bool global) => global ? new(contexts.CreatePlatformAdmin(), owned: true) : new(tenantDb, owned: false);

    private static IQueryable<TEntity> Scoped<TEntity>(IQueryable<TEntity> rows, bool global)
        where TEntity : StaticRecord =>
        global ? rows.Where(r => r.TenantId == null) : rows.Where(r => r.TenantId != null);

    private static IQueryable<TEntity> InForce<TEntity>(IQueryable<TEntity> rows, StaticDataDescriptor descriptor, DateOnly asAt)
        where TEntity : StaticRecord
    {
        var statuses = descriptor.Lifecycle.InForce;
        return rows.AsNoTracking().Where(r => statuses.Contains(r.RecordStatus) && r.EffectiveFrom <= asAt && (r.EffectiveTo == null || r.EffectiveTo > asAt));
    }

    /// <summary>Tenant rows override the global baseline for the same code (scope GT, SDM-008).</summary>
    private static IEnumerable<TEntity> Overlay<TEntity>(IEnumerable<TEntity> rows)
        where TEntity : StaticRecord =>
        rows.GroupBy(r => r.Code).Select(g => g.FirstOrDefault(r => r.TenantId is not null) ?? g.First()).OrderBy(r => r.Code, StringComparer.Ordinal);

    private static async Task<IDbContextTransaction> ReadOnly(TDbContext db, CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", cancellationToken);
        return transaction;
    }

    /// <summary>Before and after values for the audit trail (SDM-014), left out for personal and highly sensitive records.</summary>
    private static Dictionary<string, string?> AuditDetails(StaticDataDescriptor descriptor, StaticRecord entity, string? before, bool global)
    {
        var details = new Dictionary<string, string?>
        {
            ["code"] = entity.Code,
            ["version"] = entity.Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["status"] = entity.RecordStatus,
            ["global"] = global.ToString(),
            ["tier"] = descriptor.Tier.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (entity.RecordClass is not ("PERSONAL" or "HIGHLY_SENSITIVE"))
        {
            details["before"] = before;
            details["after"] = Snapshot(entity);
        }

        return details;
    }

    private static string Snapshot(StaticRecord entity) => JsonSerializer.Serialize(entity, entity.GetType(), ModuleDbContext.EventJson);

    private static Error InvalidTransition(string message) => Error.Conflict(ErrorCodes.InvalidStateTransition, message);

    private static string DescribeDatabaseError(PostgresException postgres) => postgres.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ExclusionViolation => "Duplicates or overlaps an existing record.",
        PostgresErrorCodes.CheckViolation => $"Breaks the rule {postgres.ConstraintName}.",
        PostgresErrorCodes.NotNullViolation => "A required value is missing.",
        PostgresErrorCodes.StringDataRightTruncation => "A value is too long.",
        _ => "The database rejected the line.",
    };

    /// <summary>Disposes the context only when this service created it.</summary>
    private readonly struct ContextLease(TDbContext context, bool owned) : IAsyncDisposable
    {
        public TDbContext Context { get; } = context;

        public ValueTask DisposeAsync() => owned ? Context.DisposeAsync() : ValueTask.CompletedTask;
    }
}
