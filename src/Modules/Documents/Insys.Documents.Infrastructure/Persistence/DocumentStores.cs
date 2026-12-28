/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Documents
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
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Documents.Application;
using Insys.Documents.Domain.Documents;
using Insys.Documents.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NodaTime.Text;

namespace Insys.Documents.Infrastructure.Persistence;

internal sealed class DocumentRepository(DocumentsDbContext db, BuildingBlocks.Application.Context.IExecutionContext execution) : IDocumentRepository
{
    public async Task<IReadOnlyList<PendingScan>> PendingScans(int limit, CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking().Where(d => d.ScanStatus == ScanStatuses.Pending && d.Status != DocumentStatus.Disposed && d.ScanAttempts < ScanAttempts.Max)
            // Never tried first, then the longest since a failed attempt: one file the scanner errors on can't hold up the rest.
            .OrderBy(d => d.ScanAttemptedAt.HasValue).ThenBy(d => d.ScanAttemptedAt).ThenBy(d => d.Id).Take(limit)
            .Select(d => new PendingScan(d.Id, d.StorageUri, d.Sha256)).ToListAsync(cancellationToken);

    public Task<string?> StoredBy(Guid id, CancellationToken cancellationToken) =>
        db.Documents.AsNoTracking().Where(d => d.Id == id).Select(d => EF.Property<string>(d, BuildingBlocks.Infrastructure.Persistence.ModuleDbContext.CreatedBy)).SingleOrDefaultAsync(cancellationToken);

    /// <summary>F103 (scope batch 4): a document attached to a scoped record within the caller's scope only; outside it, not found on a read and refused on a change.</summary>
    public async Task<Document?> Get(Guid id, CancellationToken cancellationToken) =>
        await db.Documents.Include(d => d.Deliveries).Include(d => d.Holds).SingleOrDefaultAsync(d => d.Id == id, cancellationToken) is { } document
            ? document.IsScoped ? BuildingBlocks.Application.Context.AccessScopeChecks.InScope(execution, document, document.ProductCode, document.OrgNodeCode) : document
            : null;

    public async Task<Document?> WithHold(Guid holdId, CancellationToken cancellationToken) =>
        await db.Set<LegalHold>().AsNoTracking().Where(h => h.Id == holdId).Select(h => (Guid?)h.ScopeId).SingleOrDefaultAsync(cancellationToken) is { } documentId
            ? await Get(documentId, cancellationToken)
            : null;

    public async Task<IReadOnlyList<Document>> ForBusinessRef(string businessRefType, Guid businessRefId, CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking().Include(d => d.Deliveries).Include(d => d.Holds)
            .Where(d => d.BusinessRefType == businessRefType && d.BusinessRefId == businessRefId)
            .Where(d => !d.IsScoped || InScopeIds.Contains(d.Id)).OrderBy(d => d.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Document>> NeedingAction(string reason, DateOnly today, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var rows = db.Documents.AsNoTracking().Include(d => d.Deliveries).Include(d => d.Holds).Where(d => d.Status != DocumentStatus.Disposed);
        rows = reason == DocumentWorkReasons.RetentionEnded
            // As DisposeDocument allows: a retention date before today and no legal hold.
            ? rows.Where(d => !d.LegalHold && d.RetentionUntil != null && d.RetentionUntil < today)
            // As PendingScans leaves out: still PENDING after the last attempt the job makes.
            : rows.Where(d => d.ScanStatus == ScanStatuses.Pending && d.ScanAttempts >= ScanAttempts.Max);
        if (afterId is { } after)
        {
            rows = rows.Where(d => d.Id.CompareTo(after) > 0);
        }

        return await rows.Where(d => !d.IsScoped || InScopeIds.Contains(d.Id)).OrderBy(d => d.Id).Take(limit).ToListAsync(cancellationToken);
    }

    /// <summary>The scoped documents the caller's scope allows, in the query so the list holds (F103).</summary>
    private IQueryable<Guid> InScopeIds =>
        db.Documents.AsNoTracking().Where(d => d.IsScoped).InScope(execution.CurrentScope, d => d.ProductCode, d => d.OrgNodeCode).Select(d => d.Id);

    public void Add(Document document) => db.Documents.Add(document);

    public void Add(GenerationRequest request) => db.Set<GenerationRequest>().Add(request);

    public void Add(AccessRecord record) => db.Set<AccessRecord>().Add(record);
}

internal sealed class RecordHoldRepository(DocumentsDbContext db) : IRecordHoldRepository
{
    public Task<RecordHold?> Get(Guid id, CancellationToken cancellationToken) => db.Set<RecordHold>().SingleOrDefaultAsync(h => h.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RecordHold>> List(string? scopeType, Guid? scopeId, bool? inForce, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var holds = db.Set<RecordHold>().AsNoTracking();
        if (scopeType is not null)
        {
            holds = holds.Where(h => h.ScopeType == scopeType);
        }

        if (scopeId is { } id)
        {
            holds = holds.Where(h => h.ScopeId == id);
        }

        if (inForce is { } active)
        {
            holds = active ? holds.Where(h => h.ReleasedAt == null) : holds.Where(h => h.ReleasedAt != null);
        }

        if (afterId is { } after)
        {
            holds = holds.Where(h => h.Id.CompareTo(after) > 0);
        }

        return await holds.OrderBy(h => h.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public Task<bool> AnyInForce(IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken) =>
        db.Set<RecordHold>().AnyAsync(h => recordIds.Contains(h.ScopeId) && h.ReleasedAt == null, cancellationToken);

    public void Add(RecordHold hold) => db.Set<RecordHold>().Add(hold);
}

internal sealed class DocumentCatalogue(DocumentsDbContext db) : IDocumentCatalogue
{
    public async Task<(string Classification, IReadOnlyList<string> AllowedRoles)?> Category(string categoryCode, DateOnly day, CancellationToken cancellationToken)
    {
        var category = await InForce<DocumentCategories>(day).Where(c => c.CategoryCode == categoryCode).OrderByDescending(c => c.TenantId != null)
            .FirstOrDefaultAsync(cancellationToken);
        return category is null ? null : (category.Classification, category.AllowedRoles);
    }

    public async Task<TemplateDefinition?> Template(string templateCode, string language, DateOnly day, CancellationToken cancellationToken)
    {
        var template = await InForce<DocumentTemplates>(day).Where(t => t.TemplateCode == templateCode && t.Language == language).OrderByDescending(t => t.TenantId != null)
            .FirstOrDefaultAsync(cancellationToken);
        return template is null ? null : new TemplateDefinition(template.TemplateCode, template.Version, template.Language, template.DocumentType, template.BodyRef, template.MergeFields);
    }

    public async Task<DateOnly?> RetentionUntil(string categoryCode, string? jurisdiction, DateOnly created, CancellationToken cancellationToken)
    {
        var schedule = await InForce<RetentionSchedules>(created).Where(s => s.Category == categoryCode && s.Jurisdiction == jurisdiction)
            .OrderByDescending(s => s.TenantId != null).FirstOrDefaultAsync(cancellationToken);

        // TODO(spec): retention from policy end or claim closure starts when that event arrives; until then there is no date (OQ-056).
        if (schedule is null || schedule.TriggerEvent != "CREATION")
        {
            return null;
        }

        var period = PeriodPattern.NormalizingIso.Parse(schedule.Period);
        return period.Success ? NodaTime.LocalDate.FromDateOnly(created).Plus(period.Value).ToDateOnly() : null;
    }

    public Task<bool> LegalHoldReasonExists(string reasonCode, DateOnly day, CancellationToken cancellationToken) =>
        InForce<LegalHoldReasonCodes>(day).AnyAsync(r => r.Code == reasonCode, cancellationToken);

    public Task<bool> DeliveryChannelExists(string channel, DateOnly day, CancellationToken cancellationToken) =>
        InForce<DeliveryChannelSettings>(day).AnyAsync(c => c.Channel == channel, cancellationToken);

    private IQueryable<T> InForce<T>(DateOnly day) where T : StaticRecord =>
        db.Set<T>().AsNoTracking().InForce(DocumentsStaticData.Descriptors.Single(d => d.EntityType == typeof(T)).Lifecycle, day);
}

public sealed class DocumentStorageOptions
{
    /// <summary>"filesystem" (development, the default) or "object-store" (Huawei Cloud OBS in production; ADR-016).</summary>
    public string Provider { get; set; } = "filesystem";

    /// <summary>The folder the development storage writes to. TODO(spec): the production document store is not specified (OQ-056).</summary>
    public string Root { get; set; } = Path.Combine(Path.GetTempPath(), "insys-documents");
}

/// <summary>
/// Development storage on the local file system, one folder per tenant (DOC-001). A location outside the calling
/// tenant's folder is refused. Replace with the production object store.
/// </summary>
internal sealed class FileSystemDocumentStorage(IOptions<DocumentStorageOptions> options) : IDocumentStorage
{
    public async Task<StoredContent> Put(Guid tenantId, Guid documentId, byte[] content, string mimeType, CancellationToken cancellationToken)
    {
        var uri = $"tenant/{tenantId:N}/documents/{documentId:N}";
        var path = PathFor(tenantId, uri);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, cancellationToken);
        return new StoredContent(uri, mimeType, content.LongLength, Convert.ToHexStringLower(SHA256.HashData(content)));
    }

    public async Task<byte[]?> Get(Guid tenantId, string storageUri, CancellationToken cancellationToken)
    {
        var path = PathFor(tenantId, storageUri);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
    }

    public Task Delete(Guid tenantId, string storageUri, CancellationToken cancellationToken)
    {
        File.Delete(PathFor(tenantId, storageUri));
        return Task.CompletedTask;
    }

    private string PathFor(Guid tenantId, string storageUri)
    {
        var prefix = $"tenant/{tenantId:N}/";
        if (!storageUri.StartsWith(prefix, StringComparison.Ordinal) || storageUri.Contains("..", StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("The document belongs to another tenant's storage.");
        }

        return Path.Combine(options.Value.Root, storageUri.Replace('/', Path.DirectorySeparatorChar));
    }
}

/// <summary>
/// Stand-in renderer: a plain-text document listing the template's merge fields with their values. Every merge field
/// must be supplied. TODO(spec): rendering the template body (body_ref) needs the production template engine (OQ-056).
/// </summary>
internal sealed class PlainTextDocumentRenderer : IDocumentRenderer
{
    public Result<(byte[] Content, string MimeType)> Render(TemplateDefinition template, IReadOnlyDictionary<string, JsonElement> data)
    {
        var missing = template.MergeFields.Where(f => !data.ContainsKey(f)).ToList();
        if (missing.Count > 0)
        {
            return Error.Validation(DocumentErrorCodes.MergeFieldMissing, $"Template {template.TemplateCode} needs {string.Join(", ", missing)}.");
        }

        var text = new StringBuilder();
        text.Append(template.DocumentType).Append(" (").Append(template.TemplateCode).Append(" v").Append(template.Version).Append(", ").Append(template.Language).AppendLine(")");
        foreach (var field in template.MergeFields)
        {
            var value = data[field];
            text.Append(field).Append(": ").AppendLine(value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText());
        }

        return (Encoding.UTF8.GetBytes(text.ToString()), "text/plain");
    }
}

/// <summary>
/// Production storage in the object store (OBS): the same tenant-prefixed key layout as the development storage, and a
/// key outside the calling tenant's prefix is refused (DOC-001, TEN-004).
/// </summary>
internal sealed class ObjectStoreDocumentStorage(Insys.BuildingBlocks.Application.Storage.IObjectStore store) : IDocumentStorage
{
    public async Task<StoredContent> Put(Guid tenantId, Guid documentId, byte[] content, string mimeType, CancellationToken cancellationToken)
    {
        var key = $"tenant/{tenantId:N}/documents/{documentId:N}";
        await store.Put(key, content, mimeType, cancellationToken);
        return new StoredContent(key, mimeType, content.LongLength, Convert.ToHexStringLower(SHA256.HashData(content)));
    }

    public Task<byte[]?> Get(Guid tenantId, string storageUri, CancellationToken cancellationToken) => store.Get(Own(tenantId, storageUri), cancellationToken);

    public Task Delete(Guid tenantId, string storageUri, CancellationToken cancellationToken) => store.Delete(Own(tenantId, storageUri), cancellationToken);

    private static string Own(Guid tenantId, string storageUri) =>
        storageUri.StartsWith($"tenant/{tenantId:N}/", StringComparison.Ordinal) && !storageUri.Contains("..", StringComparison.Ordinal)
            ? storageUri
            : throw new UnauthorizedAccessException("The document belongs to another tenant's storage.");
}

/// <summary>Stand-in delivery: records a provider reference without sending. TODO(spec): delivery providers are configured per channel (OQ-056).</summary>
internal sealed class StubDocumentDelivery(ILogger<StubDocumentDelivery> logger) : IDocumentDelivery
{
    public Task<DeliveryReceipt> Send(string channel, string recipient, Guid documentId, string mimeType, byte[] content, CancellationToken cancellationToken)
    {
        logger.LogInformation("Stub delivery of document {DocumentId} by {Channel}", documentId, channel);
        return Task.FromResult(new DeliveryReceipt(true, BuildingBlocks.Domain.References.Of("STUB-", Guid.CreateVersion7(), 21)));
    }
}

internal sealed class DocumentsEventMapper : IDomainEventMapper
{
    public IIntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        DocumentGenerated e => new Contracts.DocumentGenerated(e.DocumentId, e.CategoryCode, e.BusinessRefType, e.BusinessRefId, e.TemplateCode, e.TemplateVersion),
        DocumentDelivered e => new Contracts.DocumentDelivered(e.DocumentId, e.Channel),
        DocumentDisposed e => new Contracts.DocumentDisposed(e.DocumentId),
        LegalHoldReleaseRequested e => new BuildingBlocks.Contracts.Approvals.ApprovalRequested(Contracts.DocumentApprovals.LegalHoldBusinessRefType, e.HoldId,
            Contracts.DocumentApprovals.LegalHoldReleaseType, e.RequestedBy, null, null, $"Release legal hold ({e.ReasonCode}) on document {e.DocumentId}: {e.Reason}"),
        RecordHoldReleaseRequested e => new BuildingBlocks.Contracts.Approvals.ApprovalRequested(Contracts.DocumentApprovals.RecordHoldBusinessRefType, e.HoldId,
            Contracts.DocumentApprovals.LegalHoldReleaseType, e.RequestedBy, null, null, $"Release legal hold ({e.ReasonCode}) on {e.ScopeType} {e.ScopeId}: {e.Reason}"),
        _ => null,
    };
}
