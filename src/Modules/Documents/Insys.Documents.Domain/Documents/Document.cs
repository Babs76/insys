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
using Insys.BuildingBlocks.Domain;

namespace Insys.Documents.Domain.Documents;

/// <summary>States from domain-model.json (document › Document) after rendering; Requested is the generation request.</summary>
public enum DocumentStatus
{
    Generated,
    Delivered,
    Disposed,
}

public enum DocumentTrigger
{
    DeliverDocument,
    RetentionEndedNoHold,
}

/// <summary>Classification, from the document category (V0002 record classes).</summary>
public static class Classifications
{
    /// <summary>Reading these needs a purpose, and is recorded (DOC-003).</summary>
    public static readonly IReadOnlyList<string> Sensitive = ["CONFIDENTIAL", "PERSONAL", "HIGHLY_SENSITIVE"];

    /// <summary>Reading these also needs one of the category's allowed roles (DOC-004).</summary>
    public static readonly IReadOnlyList<string> AllowedRoleOnly = ["HIGHLY_SENSITIVE"];

    public static bool IsSensitive(string classification) => Sensitive.Contains(classification);

    public static bool NeedsAllowedRole(string classification) => AllowedRoleOnly.Contains(classification);
}

/// <summary>Where the content is kept, and how to check it is intact.</summary>
public sealed record StoredContent(string StorageUri, string MimeType, long SizeBytes, string Sha256);

/// <summary>TemplateVersionRef: the template version a document was generated from (DOC-002).</summary>
public sealed record TemplateVersionRef(string TemplateCode, int Version);

public sealed record DocumentGenerated(Guid DocumentId, string CategoryCode, string BusinessRefType, Guid BusinessRefId, string? TemplateCode, int? TemplateVersion,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DocumentDelivered(Guid DocumentId, string Channel, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DocumentDisposed(Guid DocumentId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Releasing a legal hold asks Workflow for a second person's approval (LEGAL_HOLD_RELEASE, OQ-111).</summary>
public sealed record LegalHoldReleaseRequested(Guid DocumentId, Guid HoldId, string ReasonCode, Guid RequestedBy, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Entity Delivery (document.delivery).</summary>
public sealed class Delivery : Entity<Guid>, ITenantScoped
{
    private Delivery()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid DocumentId { get; private set; }

    public string Channel { get; private set; } = "";

    public string Recipient { get; private set; } = "";

    /// <summary>SENT or FAILED.</summary>
    public string Status { get; private set; } = "";

    public string? ProviderRef { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public long RowVersion { get; private set; }

    internal static Delivery Create(Guid documentId, string channel, string recipient, bool sent, string? providerRef, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        DocumentId = documentId,
        Channel = channel,
        Recipient = recipient,
        Status = sent ? "SENT" : "FAILED",
        ProviderRef = providerRef,
        SentAt = sent ? now : null,
    };
}

/// <summary>Entity LegalHold (document.legal_hold, scope DOCUMENT).</summary>
public sealed class LegalHold : Entity<Guid>, ITenantScoped
{
    public const string DocumentScope = "DOCUMENT";

    private LegalHold()
    {
    }

    public Guid TenantId { get; private set; }

    public string ScopeType { get; private set; } = DocumentScope;

    public Guid ScopeId { get; private set; }

    public string ReasonCode { get; private set; } = "";

    public Guid PlacedBy { get; private set; }

    public DateTimeOffset PlacedAt { get; private set; }

    public DateTimeOffset? ReleasedAt { get; private set; }

    /// <summary>The checker who approved the release; null while the hold is in force (and for holds released before OQ-111).</summary>
    public Guid? ReleasedBy { get; private set; }

    /// <summary>The LEGAL_HOLD_RELEASE approval that released the hold.</summary>
    public Guid? ReleaseApprovalId { get; private set; }

    /// <summary>Who asked for the hold to be released, while the release waits for approval (OQ-111).</summary>
    public Guid? ReleaseRequestedBy { get; private set; }

    public DateTimeOffset? ReleaseRequestedAt { get; private set; }

    public string? ReleaseReason { get; private set; }

    public long RowVersion { get; private set; }

    public bool IsActive => ReleasedAt is null;

    /// <summary>A release was asked for and waits for a second person's approval; the hold stays in force meanwhile.</summary>
    public bool ReleasePending => IsActive && ReleaseRequestedBy is not null;

    internal static LegalHold Place(Guid documentId, string reasonCode, Guid placedBy, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), ScopeId = documentId, ReasonCode = reasonCode, PlacedBy = placedBy, PlacedAt = now };

    internal void RequestRelease(Guid requestedBy, string reason, DateTimeOffset now)
    {
        ReleaseRequestedBy = requestedBy;
        ReleaseRequestedAt = now;
        ReleaseReason = reason;
    }

    internal void ClearReleaseRequest()
    {
        ReleaseRequestedBy = null;
        ReleaseRequestedAt = null;
        ReleaseReason = null;
    }

    internal void Release(Guid checkerId, Guid approvalId, DateTimeOffset now)
    {
        ClearReleaseRequest();
        ReleasedAt = now;
        ReleasedBy = checkerId;
        ReleaseApprovalId = approvalId;
    }
}

/// <summary>Entity AccessRecord (document.document_access_log): one read of a sensitive document (DOC-003). Never changed.</summary>
public sealed class AccessRecord : Entity<Guid>, ITenantScoped
{
    private AccessRecord()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid DocumentId { get; private set; }

    public Guid AccessorId { get; private set; }

    public string Action { get; private set; } = "";

    public string Purpose { get; private set; } = "";

    public DateTimeOffset AccessedAt { get; private set; }

    public static AccessRecord Create(Guid documentId, Guid accessorId, string action, string purpose, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        DocumentId = documentId,
        AccessorId = accessorId,
        Action = action,
        Purpose = Guard.MaxLength(Guard.NotNullOrWhiteSpace(purpose), 60),
        AccessedAt = now,
    };
}

/// <summary>document.generation_request: the Requested state of a generated document, with a reference to its data (not the data).</summary>
public sealed class GenerationRequest : Entity<Guid>, ITenantScoped
{
    private GenerationRequest()
    {
    }

    public Guid TenantId { get; private set; }

    public string TemplateCode { get; private set; } = "";

    public int TemplateVersion { get; private set; }

    public string Language { get; private set; } = "";

    /// <summary>JSON: the business reference and the merge field names supplied, never their values.</summary>
    public string DataRef { get; private set; } = "{}";

    /// <summary>GENERATED once rendered and stored.</summary>
    public string Status { get; private set; } = "";

    public Guid? DocumentId { get; private set; }

    public string? Error { get; private set; }

    public long RowVersion { get; private set; }

    public static GenerationRequest Generated(TemplateVersionRef template, string language, string dataRef, Guid documentId) => new()
    {
        Id = Guid.CreateVersion7(),
        TemplateCode = template.TemplateCode,
        TemplateVersion = template.Version,
        Language = language,
        DataRef = dataRef,
        Status = "GENERATED",
        DocumentId = documentId,
    };
}

/// <summary>
/// The Document aggregate: kept in tenant-scoped storage (DOC-001), with the template and product versions it was
/// generated from (DOC-002); access to sensitive documents is recorded (DOC-003); not disposed of before its retention
/// date or while on legal hold (§18.1).
/// </summary>
/// <summary>
/// Where a document stands with the malware scan (AIA-010, D-14): an upload is PENDING until the scanner says CLEAN or INFECTED, and its content is
/// released only when CLEAN. A document INSYS generates is NOT_REQUIRED: it isn't an upload.
/// </summary>
public static class ScanStatuses
{
    public const string NotRequired = "NOT_REQUIRED";
    public const string Pending = "PENDING";
    public const string Clean = "CLEAN";
    public const string Infected = "INFECTED";
}

public sealed class Document : AggregateRoot<Guid>
{
    public static readonly StateMachine<DocumentStatus, DocumentTrigger> Lifecycle = new StateMachine<DocumentStatus, DocumentTrigger>()
        .Allow(DocumentStatus.Generated, DocumentTrigger.DeliverDocument, DocumentStatus.Delivered)
        .Allow(DocumentStatus.Delivered, DocumentTrigger.DeliverDocument, DocumentStatus.Delivered)
        .Allow(DocumentStatus.Generated, DocumentTrigger.RetentionEndedNoHold, DocumentStatus.Disposed)
        .Allow(DocumentStatus.Delivered, DocumentTrigger.RetentionEndedNoHold, DocumentStatus.Disposed);

    private readonly List<Delivery> _deliveries = [];
    private readonly List<LegalHold> _holds = [];

    private Document()
    {
    }

    public string CategoryCode { get; private set; } = "";

    public string Classification { get; private set; } = "";

    public string StorageUri { get; private set; } = "";

    public string MimeType { get; private set; } = "";

    public long SizeBytes { get; private set; }

    public string Sha256 { get; private set; } = "";

    public string? TemplateCode { get; private set; }

    public int? TemplateVersion { get; private set; }

    /// <summary>The product version the document belongs to, such as "GEN-MOTOR-PV v4" (DOC-002).</summary>
    public string? ProductVersionRef { get; private set; }

    public string BusinessRefType { get; private set; } = "";

    public Guid BusinessRefId { get; private set; }

    /// <summary>Null until the retention trigger is known; a document without a retention date is never disposed of.</summary>
    public DateOnly? RetentionUntil { get; private set; }

    public bool LegalHold { get; private set; }

    /// <summary>The uploaded file's name, without any path (BR-027); null for a generated document.</summary>
    public string? FileName { get; private set; }

    public DocumentStatus Status { get; private set; }

    /// <summary>The malware scan (AIA-010): PENDING for an upload until scanned, NOT_REQUIRED for a generated document.</summary>
    public string ScanStatus { get; private set; } = ScanStatuses.NotRequired;

    public DateTimeOffset? ScannedAt { get; private set; }

    /// <summary>The scanner's name for what it found, for an infected upload; never content.</summary>
    public string? ScanFinding { get; private set; }

    /// <summary>
    /// F103 (scope batch 4, OQ-169): a document filed against a scoped record follows its scope. False: unattached, or filed against an unscoped record such
    /// as a party, so only its classification applies. True with neither product nor node: the record wasn't found or has several scopes, so only an
    /// unrestricted reader sees it (fail closed).
    /// </summary>
    public bool IsScoped { get; private set; }

    public string? ProductCode { get; private set; }

    public string? OrgNodeCode { get; private set; }

    public void ScopeTo(string? productCode, string? orgNodeCode)
    {
        IsScoped = true;
        ProductCode = productCode is null ? null : Guard.MaxLength(productCode, 15);
        OrgNodeCode = orgNodeCode is null ? null : Guard.MaxLength(orgNodeCode, 15);
    }

    /// <summary>How many times the scanner errored or timed out on this file, and when it last tried: it waits, after the others (AIA-010).</summary>
    public int ScanAttempts { get; private set; }

    public DateTimeOffset? ScanAttemptedAt { get; private set; }

    /// <summary>
    /// The content may be released (read, downloaded, delivered, sent to a model): only once an upload is clean (AIA-010). Uploads wait in quarantine while
    /// the scanner is down; an infected one is never released.
    /// </summary>
    public Result ContentAvailable() => ScanStatus switch
    {
        ScanStatuses.Clean or ScanStatuses.NotRequired => Result.Success(),
        ScanStatuses.Infected => Error.Conflict(DocumentErrorCodes.Quarantined, "The upload failed the malware scan, so its content is never released."),
        _ => Error.Conflict(DocumentErrorCodes.Quarantined, "The upload is waiting for its malware scan; its content is released once it is clean."),
    };

    /// <summary>The scanner's verdict on a pending upload. A redelivery of the same verdict changes nothing.</summary>
    /// <summary>The scanner was reached but couldn't scan the file: it stays held and is tried again later (AIA-010).</summary>
    public Result ScanFailed(DateTimeOffset now)
    {
        if (ScanStatus != ScanStatuses.Pending)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"The document's scan is {ScanStatus}.");
        }

        ScanAttempts++;
        ScanAttemptedAt = now;
        MarkChanged();
        return Result.Success();
    }

    /// <summary>The scanner's name for a finding, cut to the column: a long name never stops the verdict being recorded.</summary>
    private static string Clip(string? finding) => string.IsNullOrWhiteSpace(finding) ? "FOUND" : finding.Length <= 120 ? finding : finding[..120];

    public Result RecordScan(bool clean, string? finding, DateTimeOffset now)
    {
        if (ScanStatus != ScanStatuses.Pending)
        {
            return ScanStatus == (clean ? ScanStatuses.Clean : ScanStatuses.Infected)
                ? Result.Success()
                : Error.Conflict(ErrorCodes.InvalidStateTransition, $"The document's scan is {ScanStatus}.");
        }

        (ScanStatus, ScannedAt, ScanFinding) = (clean ? ScanStatuses.Clean : ScanStatuses.Infected, now, clean ? null : Clip(finding));
        MarkChanged();
        return Result.Success();
    }

    public DateTimeOffset? DisposedAt { get; private set; }

    public IReadOnlyList<Delivery> Deliveries => _deliveries;

    public IReadOnlyList<LegalHold> Holds => _holds;

    /// <summary>Commands GenerateDocument (with a template) and StoreDocument (without): the rendered or uploaded content is already stored.</summary>
    public static Document Create(Guid id, string categoryCode, string classification, StoredContent content, TemplateVersionRef? template, string? productVersionRef,
        string businessRefType, Guid businessRefId, DateOnly? retentionUntil, DateTimeOffset now, string? fileName = null, bool uploaded = false)
    {
        var document = new Document
        {
            Id = Guard.NotEmpty(id),
            CategoryCode = Guard.MaxLength(Guard.NotNullOrWhiteSpace(categoryCode), 20),
            Classification = classification,
            StorageUri = Guard.MaxLength(content.StorageUri, 300),
            MimeType = Guard.MaxLength(content.MimeType, 80),
            SizeBytes = content.SizeBytes,
            Sha256 = content.Sha256,
            TemplateCode = template?.TemplateCode,
            TemplateVersion = template?.Version,
            ProductVersionRef = productVersionRef is null ? null : Guard.MaxLength(productVersionRef, 30),
            BusinessRefType = Guard.MaxLength(Guard.NotNullOrWhiteSpace(businessRefType), 30),
            BusinessRefId = Guard.NotEmpty(businessRefId),
            RetentionUntil = retentionUntil,
            FileName = fileName is null ? null : Guard.MaxLength(Guard.NotNullOrWhiteSpace(fileName), 255),
            Status = DocumentStatus.Generated,
            ScanStatus = uploaded ? ScanStatuses.Pending : ScanStatuses.NotRequired,
        };
        document.Raise(new DocumentGenerated(id, document.CategoryCode, document.BusinessRefType, businessRefId, template?.TemplateCode, template?.Version, now));
        document.MarkChanged();
        return document;
    }

    /// <summary>Command DeliverDocument: every attempt is recorded; a sent delivery moves the document to Delivered.</summary>
    public Result<Delivery> DeliverDocument(string channel, string recipient, bool sent, string? providerRef, DateTimeOffset now)
    {
        if (Status == DocumentStatus.Disposed)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "The document was disposed of.");
        }

        var delivery = Delivery.Create(Id, channel, Guard.MaxLength(Guard.NotNullOrWhiteSpace(recipient), 200), sent, providerRef, now);
        _deliveries.Add(delivery);
        MarkChanged();
        if (sent && Fire(DocumentTrigger.DeliverDocument).IsSuccess)
        {
            Raise(new DocumentDelivered(Id, channel, now));
        }

        return delivery;
    }

    public Result<Guid> PlaceLegalHold(string reasonCode, Guid placedBy, DateTimeOffset now)
    {
        if (Status == DocumentStatus.Disposed)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "The document was disposed of.");
        }

        var hold = Documents.LegalHold.Place(Id, reasonCode, placedBy, now);
        _holds.Add(hold);
        LegalHold = true;
        MarkChanged();
        return hold.Id;
    }

    /// <summary>
    /// Command RequestLegalHoldRelease (OQ-111, 25 October 2026): releasing a hold needs a second person, so no one person
    /// can release a hold and dispose of what it protected. The request is recorded on the hold (who, when, why) and asks
    /// Workflow for LEGAL_HOLD_RELEASE approval; the hold stays in force until the release is approved.
    /// </summary>
    public Result RequestLegalHoldRelease(Guid holdId, Guid requestedBy, string reason, DateTimeOffset now)
    {
        var hold = _holds.SingleOrDefault(h => h.Id == holdId && h.IsActive);
        if (hold is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The document has no such active legal hold.");
        }

        if (hold.ReleasePending)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "Releasing the hold is already waiting for approval.");
        }

        var why = Guard.MaxLength(Guard.NotNullOrWhiteSpace(reason), 200);
        hold.RequestRelease(requestedBy, why, now);
        Raise(new LegalHoldReleaseRequested(Id, holdId, hold.ReasonCode, requestedBy, why, now));
        MarkChanged();
        return Result.Success();
    }

    /// <summary>True when the granted release was already applied: the hold was released by that approval. A redelivered grant changes nothing.</summary>
    public bool LegalHoldReleaseApplied(Guid holdId, Guid approvalId) => _holds.Any(h => h.Id == holdId && !h.IsActive && h.ReleaseApprovalId == approvalId);

    /// <summary>
    /// Workflow's decision on a release request. Approved: the hold is released, and disposal may then proceed under the
    /// retention rules. Every other ending (rejected, expired, withdrawn) clears the request and the hold stays in force;
    /// with no request waiting, such an ending was already applied. A grant with no request waiting (the hold changed: it
    /// was released, or the request is gone) is refused, as is a checker who is the requester (SRS-002).
    /// </summary>
    public Result DecideLegalHoldRelease(Guid holdId, bool approved, Guid approvalId, Guid checkerId, DateTimeOffset now)
    {
        var hold = _holds.SingleOrDefault(h => h.Id == holdId);
        if (hold is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The document has no such legal hold.");
        }

        if (!hold.ReleasePending || hold.ReleaseRequestedBy is not { } requester)
        {
            return approved ? Error.Conflict(ErrorCodes.InvalidStateTransition, "No release of the hold is waiting for approval.") : Result.Success();
        }

        if ((approved || checkerId != Guid.Empty) && checkerId == requester)
        {
            return MakerChecker.EnsureDifferentPeople(requester.ToString(), checkerId.ToString());
        }

        if (approved)
        {
            hold.Release(checkerId, approvalId, now);
            LegalHold = _holds.Any(h => h.IsActive);
        }
        else
        {
            hold.ClearReleaseRequest();
        }

        MarkChanged();
        return Result.Success();
    }

    /// <summary>Command DisposeDocument (transition "Retention ended, no hold"). The caller deletes the content from storage.</summary>
    public Result DisposeDocument(DateOnly today, DateTimeOffset now)
    {
        if (LegalHold)
        {
            return Error.Conflict(DocumentErrorCodes.OnLegalHold, "The document is on legal hold.");
        }

        if (RetentionUntil is null)
        {
            return Error.Conflict(DocumentErrorCodes.RetentionNotEnded, "The document has no retention date yet, so it is kept.");
        }

        if (RetentionUntil >= today)
        {
            return Error.Conflict(DocumentErrorCodes.RetentionNotEnded, $"The document is kept until {RetentionUntil:yyyy-MM-dd}.");
        }

        var result = Fire(DocumentTrigger.RetentionEndedNoHold);
        if (result.IsSuccess)
        {
            DisposedAt = now;
            Raise(new DocumentDisposed(Id, now));
        }

        return result;
    }

    private Result Fire(DocumentTrigger trigger)
    {
        var next = Lifecycle.Fire(Status, trigger);
        if (next.IsFailure)
        {
            return next.Error;
        }

        Status = next.Value;
        MarkChanged();
        return Result.Success();
    }
}

public static class DocumentErrorCodes
{
    [ErrorCode(409, "error.document.on_legal_hold")]
    public const string OnLegalHold = "DOCUMENT_ON_LEGAL_HOLD";

    [ErrorCode(409, "error.document.quarantined", Means = "The uploaded file is held until a malware scan clears it, or it failed the scan.",
        Remedy = "Wait for the scan, then open it again; a file that failed the scan has to be uploaded again from a clean copy.")]
    public const string Quarantined = "DOCUMENT_QUARANTINED";

    [ErrorCode(409, "error.document.retention_not_ended")]
    public const string RetentionNotEnded = "DOCUMENT_RETENTION_NOT_ENDED";

    [ErrorCode(422, "error.document.merge_field_missing")]
    public const string MergeFieldMissing = "DOCUMENT_MERGE_FIELD_MISSING";

    [ErrorCode(422, "error.document.code_not_in_force")]
    public const string CodeNotInForce = "DOCUMENT_CODE_NOT_IN_FORCE";

    [ErrorCode(403, "error.document.role_required")]
    public const string RoleRequired = "DOCUMENT_ROLE_REQUIRED";

    [ErrorCode(422, "error.document.purpose_required")]
    public const string PurposeRequired = "DOCUMENT_PURPOSE_REQUIRED";

    [ErrorCode(409, "error.document.content_mismatch")]
    public const string ContentMismatch = "DOCUMENT_CONTENT_MISMATCH";

    [ErrorCode(422, "error.document.layout_invalid", Means = "A template's layout is not one the platform can draw, or the body it names can't be read.",
        Remedy = "Correct the layout as the message says (each problem names its place, such as blocks[2].source), save it again and name the new body in the template.")]
    public const string TemplateLayoutInvalid = "DOCUMENT_LAYOUT_INVALID";

    [ErrorCode(422, "error.document.signing_not_in_force", Means = "The document type is signed (DOC-005), and the tenant has no signing certificate in force, or its key can't sign under it, so the document is not issued unsigned.",
        Remedy = "Ask the platform operator to load the tenant's signing certificate for its key in the key service, and a second operator to approve it; then generate the document again.")]
    public const string SigningNotInForce = "DOCUMENT_SIGNING_NOT_IN_FORCE";

    [ErrorCode(422, "error.document.field_not_classified", Means = "The template uses medical or identity data (a merge field classified HIGHLY_SENSITIVE), but its document type's category isn't classified for it (DOC-004).",
        Remedy = "Take the field out of the template, or use a document type whose category is classified HIGHLY_SENSITIVE.")]
    public const string FieldNotClassified = "DOCUMENT_FIELD_NOT_CLASSIFIED";
}
