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
using System.Text.Json;
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Documents.Domain.Documents;
using Insys.Identity.Contracts;

namespace Insys.Documents.Application;

/// <summary>Tenant-scoped document storage (DOC-001). A location from another tenant is never read.</summary>
public interface IDocumentStorage
{
    Task<StoredContent> Put(Guid tenantId, Guid documentId, byte[] content, string mimeType, CancellationToken cancellationToken);

    Task<byte[]?> Get(Guid tenantId, string storageUri, CancellationToken cancellationToken);

    Task Delete(Guid tenantId, string storageUri, CancellationToken cancellationToken);
}

/// <summary>A template version in force (document.cfg_document_templates).</summary>
public sealed record TemplateDefinition(string TemplateCode, int Version, string Language, string DocumentType, string BodyRef, IReadOnlyList<string> MergeFields);

/// <summary>
/// Draws a planned document (DOC-005): every generated document is a PDF (application/pdf), drawn with PDFsharp 6.2.4 (ADR-029). A signed document type's
/// PDF is signed with the tenant's key in the key service (ADR-029, signing): the renderer hands the key service a digest and gets a signature back, and
/// never sees the private key.
/// </summary>
public interface IDocumentRenderer
{
    Task<(byte[] Content, string MimeType)> Render(DocumentPlan plan, DocumentSignature? signature, CancellationToken cancellationToken);
}

/// <summary>
/// How a document is signed (DOC-005; A-001 design note (i), row "Signing"): the tenant's key in the key service and the certificate issued for it, the
/// signing time, and, when the type shows one, the visible block's line ("Digitally signed by ... on ...") in the document's language.
/// </summary>
public sealed record DocumentSignature(string KeyRef, byte[] Certificate, DateTimeOffset SigningTime, string Reason, string? VisibleText);

/// <summary>
/// Which document types are signed (DOC-005; OQ-235 slice 4, decided by Ade on 2 January 2027): none by default, each as the tenant's
/// document.cfg_document_signing says; the pro forma invoice always (BIL-010), whatever its row says. A signed type shows a visible block unless its row
/// turns it off.
/// </summary>
public static class DocumentSigningRules
{
    /// <summary>
    /// The pro forma invoice's document type (BIL-010). TODO(spec): no pro forma is generated yet; BIL-010's slice (OQ-233 slice 6) names its template with
    /// this type, and it is signed from the start (OQ-250).
    /// </summary>
    public const string ProFormaInvoice = "PRO_FORMA_INVOICE";

    public static (bool Signed, bool Visible) For(string documentType, (bool Signed, bool VisibleSignature)? setting) =>
        documentType == ProFormaInvoice ? (true, setting?.VisibleSignature ?? true)
        : setting is { Signed: true } row ? (true, row.VisibleSignature)
        : (false, false);
}

public sealed record DeliveryReceipt(bool Sent, string? ProviderRef);

public interface IDocumentDelivery
{
    Task<DeliveryReceipt> Send(string channel, string recipient, Guid documentId, string mimeType, byte[] content, CancellationToken cancellationToken);
}

/// <summary>The Documents module's static data in force.</summary>
public interface IDocumentCatalogue
{
    Task<(string Classification, IReadOnlyList<string> AllowedRoles)?> Category(string categoryCode, DateOnly day, CancellationToken cancellationToken);

    Task<TemplateDefinition?> Template(string templateCode, string language, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The retention date from the schedule for the category and jurisdiction, when its trigger is creation; otherwise null.</summary>
    Task<DateOnly?> RetentionUntil(string categoryCode, string? jurisdiction, DateOnly created, CancellationToken cancellationToken);

    Task<bool> LegalHoldReasonExists(string reasonCode, DateOnly day, CancellationToken cancellationToken);

    Task<bool> DeliveryChannelExists(string channel, DateOnly day, CancellationToken cancellationToken);

    /// <summary>DOC-004: of these merge fields, those the merge field dictionary in force classifies HIGHLY_SENSITIVE (medical and identity data).</summary>
    Task<IReadOnlyList<string>> HighlySensitiveFields(IReadOnlyCollection<string> fields, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The tenant's letterhead setting in force (document.cfg_letterhead_settings): its logo's body reference and its lines; null when it has none.</summary>
    Task<(string? LogoRef, IReadOnlyList<string> Lines)?> Letterhead(DateOnly day, CancellationToken cancellationToken);

    /// <summary>The document type's signing setting in force (document.cfg_document_signing, DOC-005); null when it has none, so it isn't signed.</summary>
    Task<(bool Signed, bool VisibleSignature)?> Signing(string documentType, DateOnly day, CancellationToken cancellationToken);
}

public interface IDocumentRepository
{
    Task<Document?> Get(Guid id, CancellationToken cancellationToken);

    /// <summary>The document a legal hold is on.</summary>
    Task<Document?> WithHold(Guid holdId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Document>> ForBusinessRef(string businessRefType, Guid businessRefId, CancellationToken cancellationToken);

    /// <summary>DE-033, DE-034: the documents a work list reason covers on <paramref name="today"/>, in id order, within the caller's scope.</summary>
    Task<IReadOnlyList<Document>> NeedingAction(string reason, DateOnly today, Guid? afterId, int limit, CancellationToken cancellationToken);

    void Add(Document document);

    void Add(GenerationRequest request);

    void Add(AccessRecord record);

    /// <summary>Uploads waiting for their malware scan, oldest first (AIA-010).</summary>
    Task<IReadOnlyList<PendingScan>> PendingScans(int limit, CancellationToken cancellationToken);

    /// <summary>Who stored the document (its created_by): the uploader, for AI-1's confirmation (D-16).</summary>
    Task<string?> StoredBy(Guid id, CancellationToken cancellationToken);
}

/// <summary>An upload waiting for its malware scan: where its content is and its checksum.</summary>
public sealed record PendingScan(Guid DocumentId, string StorageUri, string Sha256);

/// <summary>Who uploaded a document, for AI-1's confirmation (D-16, §5.5): only the uploader confirms it.</summary>
public sealed record GetDocumentUploader(Guid DocumentId) : IQuery<string>;

internal sealed class GetDocumentUploaderHandler(IDocumentRepository documents) : IQueryHandler<GetDocumentUploader, string>
{
    public async Task<Result<string>> Handle(GetDocumentUploader query, CancellationToken cancellationToken) =>
        await documents.StoredBy(query.DocumentId, cancellationToken) is { } by ? by : Error.NotFound(ErrorCodes.NotFound, "The document was not found.");
}

/// <summary>The uploads waiting for their scan, for the scan job (AIA-010).</summary>
public sealed record ListPendingScans(int Limit) : IQuery<IReadOnlyList<PendingScan>>;

/// <summary>Records the scanner's verdict on an upload. Infected: its content is never released, and the job deletes it.</summary>
public sealed record RecordScan(Guid DocumentId, bool Clean, string? Finding) : ICommand<bool>;

/// <summary>The scanner was reached but couldn't scan the upload (an error reply or a timeout): it stays held and is tried again after the others.</summary>
public sealed record RecordScanFailure(Guid DocumentId) : ICommand<int>;

/// <summary>After this many failed attempts an upload is no longer tried: it stays held, and is listed as waiting (AIA-010).</summary>
public static class ScanAttempts
{
    public const int Max = 5;
}

internal sealed class ScanHandlers(IDocumentRepository documents, IClock clock, IAuditTrail audit)
    : IQueryHandler<ListPendingScans, IReadOnlyList<PendingScan>>, ICommandHandler<RecordScan, bool>, ICommandHandler<RecordScanFailure, int>
{
    public async Task<Result<int>> Handle(RecordScanFailure command, CancellationToken cancellationToken)
    {
        if (await documents.Get(command.DocumentId, cancellationToken) is not { } document)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The document was not found.");
        }

        var failed = document.ScanFailed(clock.UtcNow);
        return failed.IsFailure ? failed.Error : document.ScanAttempts;
    }

    public async Task<Result<IReadOnlyList<PendingScan>>> Handle(ListPendingScans query, CancellationToken cancellationToken) =>
        Result.Success(await documents.PendingScans(query.Limit, cancellationToken));

    public async Task<Result<bool>> Handle(RecordScan command, CancellationToken cancellationToken)
    {
        if (await documents.Get(command.DocumentId, cancellationToken) is not { } document)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The document was not found.");
        }

        var recorded = document.RecordScan(command.Clean, command.Finding, clock.UtcNow);
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        audit.Record(new AuditEntry("DOCUMENT", "RecordScan", nameof(Document), document.Id.ToString(), new Dictionary<string, string?>
        {
            ["result"] = document.ScanStatus, ["finding"] = document.ScanFinding,
        }));
        return command.Clean;
    }
}

public sealed record DeliveryView(Guid Id, [property: OneOf(DeliveryChannels.Email, DeliveryChannels.Sms, DeliveryChannels.Post, DeliveryChannels.Portal)] string Channel, string Recipient, [property: OneOf("SENT", "FAILED")] string Status, string? ProviderRef, DateTimeOffset? SentAt);

/// <summary>A legal hold: in force until releasedAt is set; a release waits for approval while releaseRequestedAt is set (OQ-111).</summary>
/// <param name="ReleaseRequestedBy">Who asked for the hold to be released, while that waits for a second person's approval (OQ-111); the hold is in force meanwhile.</param>
/// <param name="ReleasedBy">The checker who approved the release.</param>
/// <param name="LatestRejection">The hold's latest release approval that ended without being granted (OQ-113), or null.</param>
public sealed record LegalHoldView(Guid Id, [property: CodeList(DeliveryChannels.LegalHoldReasons, "code")] string ReasonCode, Guid PlacedBy, DateTimeOffset PlacedAt, DateTimeOffset? ReleasedAt, Guid? ReleasedBy,
    Guid? ReleaseRequestedBy, DateTimeOffset? ReleaseRequestedAt, string? ReleaseReason, Workflow.Contracts.LatestRejection? LatestRejection = null)
{
    public static LegalHoldView From(Domain.Documents.LegalHold h, Workflow.Contracts.LatestRejection? latestRejection = null) =>
        new(h.Id, h.ReasonCode, h.PlacedBy, h.PlacedAt, h.ReleasedAt, h.ReleasedBy, h.ReleaseRequestedBy, h.ReleaseRequestedAt, h.ReleaseReason, latestRejection);
}

/// <param name="PurposeRequired">Whether reading the content needs a purpose, by the document's classification (DOC-003).</param>
/// <param name="AllowedRoleRequired">Whether reading the content also needs one of the category's allowed roles (DOC-004).</param>
/// <param name="FileName">The uploaded file's name (BR-027); null for a generated document and for uploads made before it was kept.</param>
public sealed record DocumentView(Guid Id, [property: CodeList("document.ref_document_categories", "category_code")] string CategoryCode, string Classification, bool PurposeRequired,
    bool AllowedRoleRequired, DocumentStatus Status, string MimeType, string? FileName, long SizeBytes, string Sha256, [property: CodeList("document.cfg_document_templates", "template_code")] string? TemplateCode, int? TemplateVersion,
    string? ProductVersionRef, string BusinessRefType, Guid BusinessRefId, DateOnly? RetentionUntil, bool LegalHold, DateTimeOffset? DisposedAt,
    IReadOnlyList<DeliveryView> Deliveries, IReadOnlyList<LegalHoldView> Holds, long RowVersion,
    [property: System.ComponentModel.Description("The malware scan (AIA-010): NOT_REQUIRED for a generated document; PENDING while an upload is in quarantine; CLEAN, or INFECTED, never released.")]
    string ScanStatus = ScanStatuses.NotRequired)
{
    /// <param name="rejections">Each hold's latest release approval that ended without being granted (OQ-113), by hold.</param>
    public static DocumentView From(Document d, IReadOnlyDictionary<Guid, Workflow.Contracts.LatestRejection?>? rejections = null) => new(d.Id, d.CategoryCode,
        d.Classification, Classifications.IsSensitive(d.Classification), Classifications.NeedsAllowedRole(d.Classification), d.Status, d.MimeType, d.FileName, d.SizeBytes,
        d.Sha256, d.TemplateCode, d.TemplateVersion, d.ProductVersionRef, d.BusinessRefType, d.BusinessRefId,
        d.RetentionUntil, d.LegalHold, d.DisposedAt,
        d.Deliveries.OrderBy(x => x.Id).Select(x => new DeliveryView(x.Id, x.Channel, x.Recipient, x.Status, x.ProviderRef, x.SentAt)).ToList(),
        d.Holds.OrderBy(h => h.Id).Select(h => LegalHoldView.From(h, rejections?.GetValueOrDefault(h.Id))).ToList(), d.RowVersion, d.ScanStatus);

    /// <summary>The view with each hold's latest release rejection, from Workflow's approval history (OQ-113).</summary>
    public static async Task<DocumentView> With(Document d, Workflow.Contracts.IApprovalHistory history, CancellationToken cancellationToken)
    {
        var rejections = new Dictionary<Guid, Workflow.Contracts.LatestRejection?>();
        foreach (var hold in d.Holds)
        {
            rejections[hold.Id] = await history.Latest(Contracts.DocumentApprovals.LegalHoldBusinessRefType, hold.Id, cancellationToken);
        }

        return From(d, rejections);
    }
}

public sealed record DocumentContent(byte[] Content, string MimeType);

/// <summary>Command GenerateDocument: renders the template version in force with the data, stores it, and records the template and product versions (DOC-002).</summary>
public sealed record GenerateDocument(string TemplateCode, string Language, string CategoryCode, string BusinessRefType, Guid BusinessRefId, string? ProductVersionRef,
    string? Jurisdiction, JsonElement Data) : ICommand<DocumentView>;

/// <summary>Command StoreDocument: an uploaded document.</summary>
/// <param name="FileName">The uploaded file's name; any path before it is dropped (BR-027).</param>
public sealed record StoreDocument(string CategoryCode, string BusinessRefType, Guid BusinessRefId, string MimeType, byte[] Content, string? ProductVersionRef,
    string? Jurisdiction, string? FileName = null) : ICommand<DocumentView>
{
    /// <summary>The name without a path: browsers send C:\fakepath\name, and a path names the uploader's folders.</summary>
    public string? BaseFileName => FileName is null ? null : FileName[(FileName.LastIndexOfAny(['/', '\\']) + 1)..].Trim();
}

/// <summary>The channels a document is delivered by (document.cfg_delivery_channel_settings, its channel check), and the hold reasons' table.</summary>
public static class DeliveryChannels
{
    public const string Email = "EMAIL";
    public const string Sms = "SMS";
    public const string Post = "POST";
    public const string Portal = "PORTAL";
    public const string Settings = "document.cfg_delivery_channel_settings";
    public const string LegalHoldReasons = "document.ref_legal_hold_reason_codes";
}

public sealed record DeliverDocument(Guid DocumentId, string Channel, string Recipient) : ICommand<DeliveryView>;

public sealed record PlaceLegalHold(Guid DocumentId, string ReasonCode) : ICommand<Guid>;

/// <summary>Command RequestLegalHoldRelease: asks for a second person's approval to release the hold (OQ-111); it stays in force until approved.</summary>
public sealed record RequestLegalHoldRelease(Guid DocumentId, Guid HoldId, string Reason) : ICommand<LegalHoldView>;

public sealed record DisposeDocument(Guid DocumentId, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

/// <summary>Reads a document's content, recording the access for sensitive documents (DOC-003) and checking the allowed roles for highly sensitive ones (DOC-004).</summary>
public sealed record ReadDocumentContent(Guid DocumentId, string? Purpose) : ICommand<DocumentContent>;

public sealed record GetDocument(Guid DocumentId) : IQuery<DocumentView>;

/// <summary>DE-020: a legal hold on a document by its ID, the ID its LEGAL_HOLD_RELEASE approval carries, with the document it is on.</summary>
public sealed record GetDocumentHold(Guid HoldId) : IQuery<DocumentHoldView>;

/// <summary>A legal hold on a document (DE-020), with the document it is on: GET /documents/documents/{documentId} opens it.</summary>
public sealed record DocumentHoldView(Guid DocumentId, [property: CodeList("document.ref_document_categories", "category_code")] string CategoryCode, string BusinessRefType,
    Guid BusinessRefId, LegalHoldView Hold);

public sealed record ListDocuments(string BusinessRefType, Guid BusinessRefId) : IQuery<IReadOnlyList<DocumentView>>;

/// <summary>DE-033, DE-034: why a document is on a work list.</summary>
public static class DocumentWorkReasons
{
    /// <summary>Its retention date has passed, no legal hold applies and it is not disposed of: it can be disposed of now (DOC-004).</summary>
    public const string RetentionEnded = "RETENTION_ENDED";

    /// <summary>An upload the scanner failed on <see cref="ScanAttempts.Max"/> times: it stays in quarantine (PENDING) and the job no longer tries it (AIA-010).</summary>
    public const string ScanFailed = "SCAN_FAILED";
}

/// <summary>DE-033, DE-034: documents across business records that need someone, for one reason, in id order, within the caller's scope (F103).</summary>
public sealed record ListDocumentsNeedingAction([property: OneOf(DocumentWorkReasons.RetentionEnded, DocumentWorkReasons.ScanFailed)] string Reason, Guid? AfterId,
    int Limit) : IQuery<IReadOnlyList<DocumentView>>;

public sealed class ListDocumentsNeedingActionValidator : AbstractValidator<ListDocumentsNeedingAction>
{
    public ListDocumentsNeedingActionValidator() =>
        RuleFor(q => q.Reason).Must(r => r is DocumentWorkReasons.RetentionEnded or DocumentWorkReasons.ScanFailed)
            .WithMessage("reason is RETENTION_ENDED or SCAN_FAILED.");
}

/// <summary>
/// The business reference types INSYS files the documents it generates under (GAP-033): a General policy and endorsement,
/// a Life policy, a Health remittance. A stored or generated document may carry another type, so this is not a closed list.
/// </summary>
public static class DocumentReferenceTypes
{
    public static readonly IReadOnlyList<string> Known =
    [
        Contracts.PartyDocuments.RefType, General.Contracts.GeneralDocuments.PolicyRefType, General.Contracts.GeneralDocuments.EndorsementRefType, Life.Contracts.LifeDocuments.PolicyRefType,
        Health.Contracts.HealthReferences.RemittanceRefType,
    ];
}

public sealed class GenerateDocumentValidator : AbstractValidator<GenerateDocument>
{
    public GenerateDocumentValidator()
    {
        RuleFor(c => c.TemplateCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.Language).Length(2);
        RuleFor(c => c.CategoryCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.BusinessRefType).NotEmpty().MaximumLength(30);
        RuleFor(c => c.BusinessRefId).NotEmpty();
        RuleFor(c => c.ProductVersionRef).MaximumLength(30);
        RuleFor(c => c.Data.ValueKind).Equal(JsonValueKind.Object).WithMessage("Data must be a JSON object of merge field values.");
    }
}

public sealed class StoreDocumentValidator : AbstractValidator<StoreDocument>
{
    public const int MaxBytes = 10 * 1024 * 1024;

    public StoreDocumentValidator()
    {
        RuleFor(c => c.CategoryCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.BusinessRefType).NotEmpty().MaximumLength(30);
        RuleFor(c => c.BusinessRefId).NotEmpty();
        RuleFor(c => c.MimeType).NotEmpty().MaximumLength(80);
        RuleFor(c => c.Content).NotEmpty().Must(c => c.Length <= MaxBytes).WithMessage("A stored document is at most 10 MB.");
        RuleFor(c => c.ProductVersionRef).MaximumLength(30);
        RuleFor(c => c.BaseFileName).NotEmpty().MaximumLength(255).Must(n => n!.All(ch => !char.IsControl(ch)))
            .WithMessage("fileName is a file name of at most 255 characters, without control characters.").When(c => c.FileName is not null);
    }
}

public sealed class RequestLegalHoldReleaseValidator : AbstractValidator<RequestLegalHoldRelease>
{
    public RequestLegalHoldReleaseValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(200);
}

public sealed class DeliverDocumentValidator : AbstractValidator<DeliverDocument>
{
    public DeliverDocumentValidator()
    {
        RuleFor(c => c.Channel).NotEmpty().MaximumLength(10);
        RuleFor(c => c.Recipient).NotEmpty().MaximumLength(200);
    }
}

internal static class Users
{
    public static Result<Guid> Require(IExecutionContext execution) =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "This is done by an identified user.");
}

internal static class Loaded
{
    public static async Task<Result<Document>> Document(IDocumentRepository documents, Guid id, CancellationToken cancellationToken) =>
        await documents.Get(id, cancellationToken) is { } document ? document : Error.NotFound(ErrorCodes.NotFound, "The document was not found.");
}

internal sealed class GenerateDocumentHandler(DocumentGenerator generator) : ICommandHandler<GenerateDocument, DocumentView>
{
    public async Task<Result<DocumentView>> Handle(GenerateDocument command, CancellationToken cancellationToken)
    {
        var document = await generator.Generate(command, cancellationToken);
        return document.IsFailure ? document.Error : DocumentView.From(document.Value);
    }
}

/// <summary>
/// Renders the template version in force with the data, as a PDF from its layout (DOC-005), stores it, and records the template and product versions
/// (DOC-002). A template whose body names no layout is drawn in the platform's default layout (OQ-238).
/// </summary>
public sealed class DocumentGenerator(RecordHoldTargets scoping, IDocumentRepository documents, IDocumentCatalogue catalogue, IDocumentRenderer renderer, IDocumentStorage storage,
    TemplateContent content, ITenantContext tenant, IBusinessDate businessDate, IClock clock, Contracts.IClauseLibrary clauseLibrary,
    Tenancy.Contracts.ITenantSigningCredentials signingCredentials)
{
    public async Task<Result<Document>> Generate(GenerateDocument command, CancellationToken cancellationToken) => (await Make(command, cancellationToken)).Document;

    /// <summary>The document, or its refusal; with the clause a refusal lacked, or the signed document type that had no signing credential in force.</summary>
    private async Task<(Result<Document> Document, string? MissingClause, string? UnsignedType)> Make(GenerateDocument command, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        var category = await catalogue.Category(command.CategoryCode, today, cancellationToken);
        var template = await catalogue.Template(command.TemplateCode, command.Language, today, cancellationToken);
        if (category is null || template is null)
        {
            return (Error.Validation(DocumentErrorCodes.CodeNotInForce,
                category is null ? $"{command.CategoryCode} is not a document category in force." : $"No {command.Language} version of template {command.TemplateCode} is in force."), null, null);
        }

        var data = command.Data.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);
        var layout = await content.Layout(template, data, cancellationToken);
        if (layout.IsFailure)
        {
            return (layout.Error, null, null);
        }

        // DOC-004: medical and identity data only on a document type whose category is classified for it.
        var classified = await content.CheckClassification(template.MergeFields.Concat(TemplateLayouts.FieldsOf(layout.Value).All).ToList(), category.Value.Classification,
            template.DocumentType, today, cancellationToken);
        if (classified.IsFailure)
        {
            return (classified.Error, null, null);
        }

        // DOC-007: a layout that prints clauses prints those the data names, in the wording in force on their date, in the template's language.
        var clauses = await ClauseData.Resolve(clauseLibrary, template, layout.Value, data, today, cancellationToken);
        if (clauses.Missing is { } missing)
        {
            return (Error.Validation(DocumentErrorCodes.CodeNotInForce,
                $"Clause {missing.Split(':')[0]} has no {(missing.Contains(':', StringComparison.Ordinal) ? $"{template.Language} wording" : "version")} in the clause library in force on its date."), missing, null);
        }

        var plan = TemplateMerge.Plan(template, layout.Value, await content.Letterhead(today, cancellationToken), data, clauses.Clauses);
        if (plan.IsFailure)
        {
            return (plan.Error, null, null);
        }

        // DOC-005: a signed document type is signed with the tenant's key in the key service, under the certificate in force; without one it is not issued
        // unsigned (A-001 design note (i)).
        var signing = DocumentSigningRules.For(template.DocumentType, await catalogue.Signing(template.DocumentType, today, cancellationToken));
        DocumentSignature? signature = null;
        if (signing.Signed)
        {
            var now = clock.UtcNow;
            var credential = await signingCredentials.InForce(tenant.RequireTenantId(), now, cancellationToken);
            if (credential is null)
            {
                return (Error.Validation(DocumentErrorCodes.SigningNotInForce,
                    $"Document type {template.DocumentType} is signed, and the tenant has no signing certificate in force, so it is not issued unsigned."), null,
                    template.DocumentType);
            }

            signature = new DocumentSignature(credential.KeyRef, credential.Certificate, now, plan.Value.Title,
                signing.Visible ? DocumentFormats.For(template.Language).SignedByOn(credential.SignerName, today) : null);
        }

        (byte[] Content, string MimeType) rendered;
        try
        {
            rendered = await renderer.Render(plan.Value, signature, cancellationToken);
        }
        catch (Exception e) when (signature is not null && e is BuildingBlocks.Application.Security.SigningKeyUnavailableException or System.Security.Cryptography.CryptographicException)
        {
            // The key at the credential's reference can't sign, or isn't the certificate's: the credential isn't usable, so the document isn't issued.
            return (Error.Validation(DocumentErrorCodes.SigningNotInForce,
                $"Document type {template.DocumentType} is signed, and the tenant's signing key can't sign under its certificate ({e.GetType().Name}), so it is not issued unsigned."), null,
                template.DocumentType);
        }

        var id = Guid.CreateVersion7();
        var stored = await storage.Put(tenant.RequireTenantId(), id, rendered.Content, rendered.MimeType, cancellationToken);
        var retention = await catalogue.RetentionUntil(command.CategoryCode, command.Jurisdiction, today, cancellationToken);
        var document = Document.Create(id, command.CategoryCode, category.Value.Classification, stored, new TemplateVersionRef(template.TemplateCode, template.Version),
            command.ProductVersionRef, command.BusinessRefType, command.BusinessRefId, retention, clock.UtcNow);
        await scoping.ScopeDocument(document, cancellationToken);
        documents.Add(document);
        documents.Add(GenerationRequest.Generated(new TemplateVersionRef(template.TemplateCode, template.Version), command.Language,
            JsonSerializer.Serialize(new { businessRefType = command.BusinessRefType, businessRefId = command.BusinessRefId, bodyRef = template.BodyRef, fields = data.Keys.Order(StringComparer.Ordinal) },
                JsonSerializerOptions.Web), id));
        return (document, null, null);
    }

    /// <summary>
    /// For an event consumer (ADR-022): a category or template version not in force is missing configuration, so the delivery parks
    /// (DOCUMENT_CATEGORY_NOT_IN_FORCE, DOCUMENT_TEMPLATE_NOT_IN_FORCE) and is retried when it is published, rather than failing and being dead-lettered.
    /// So does a template whose layout can't be read (DOCUMENT_TEMPLATE_NOT_IN_FORCE, its body) and a merge field the data lacks
    /// (DOCUMENT_TEMPLATE_FIELD_UNAVAILABLE). Any other refusal is a failure.
    /// </summary>
    public async Task<Document> GenerateForDelivery(GenerateDocument command, string what, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        if (await catalogue.Category(command.CategoryCode, today, cancellationToken) is null)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.DocumentCategoryNotInForce, command.CategoryCode);
        }

        if (await catalogue.Template(command.TemplateCode, command.Language, today, cancellationToken) is null)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.DocumentTemplateNotInForce, $"{command.TemplateCode}:{command.Language}");
        }

        var (document, missingClause, unsignedType) = await Make(command, cancellationToken);
        if (unsignedType is not null)
        {
            // DOC-005: a signed type without a signing credential in force parks (ADR-022); the periodic retry, or a new setting, retries it.
            throw new PrerequisiteMissingException(PrerequisiteCodes.DocumentSigningNotInForce, unsignedType);
        }

        if (missingClause is not null)
        {
            // DOC-007: a clause with no wording in the document's language, or none in force on its date, is missing configuration (ADR-022).
            throw new PrerequisiteMissingException(PrerequisiteCodes.ClauseWordingNotInForce, missingClause);
        }

        if (document.IsFailure && document.Error.Code == DocumentErrorCodes.MergeFieldMissing)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.DocumentTemplateFieldUnavailable, $"{command.TemplateCode}:{command.Language}");
        }

        if (document.IsFailure && document.Error.Code == DocumentErrorCodes.TemplateLayoutInvalid)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.DocumentTemplateNotInForce, $"{command.TemplateCode}:{command.Language}:body");
        }

        return document.IsSuccess ? document.Value : throw new InvalidOperationException($"{what} was not generated: {document.Error.Message}");
    }
}

internal sealed class StoreDocumentHandler(RecordHoldTargets scoping, IDocumentRepository documents, IDocumentCatalogue catalogue, IDocumentStorage storage, ITenantContext tenant,
    IBusinessDate businessDate, IClock clock)
    : ICommandHandler<StoreDocument, DocumentView>
{
    public async Task<Result<DocumentView>> Handle(StoreDocument command, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        if (await catalogue.Category(command.CategoryCode, today, cancellationToken) is not { } category)
        {
            return Error.Validation(DocumentErrorCodes.CodeNotInForce, $"{command.CategoryCode} is not a document category in force.");
        }

        var id = Guid.CreateVersion7();
        var stored = await storage.Put(tenant.RequireTenantId(), id, command.Content, command.MimeType, cancellationToken);
        // AIA-010: an upload is held in quarantine (PENDING) until the scan job clears it.
        var document = Document.Create(id, command.CategoryCode, category.Classification, stored, null, command.ProductVersionRef, command.BusinessRefType,
            command.BusinessRefId, await catalogue.RetentionUntil(command.CategoryCode, command.Jurisdiction, today, cancellationToken), clock.UtcNow, command.BaseFileName,
            uploaded: true);
        await scoping.ScopeDocument(document, cancellationToken);
        documents.Add(document);
        return DocumentView.From(document);
    }
}

internal sealed class DeliverDocumentHandler(IDocumentRepository documents, IDocumentCatalogue catalogue, IDocumentStorage storage, IDocumentDelivery delivery,
    ITenantContext tenant, IBusinessDate businessDate, IClock clock, IAuditTrail audit) : ICommandHandler<DeliverDocument, DeliveryView>
{
    public async Task<Result<DeliveryView>> Handle(DeliverDocument command, CancellationToken cancellationToken)
    {
        var document = await Loaded.Document(documents, command.DocumentId, cancellationToken);
        if (document.IsFailure)
        {
            return document.Error;
        }

        if (!await catalogue.DeliveryChannelExists(command.Channel, businessDate.Today, cancellationToken))
        {
            return Error.Validation(DocumentErrorCodes.CodeNotInForce, $"No delivery channel {command.Channel} is configured.");
        }

        // AIA-010: an upload is never sent before the malware scan clears it.
        if (document.Value.ContentAvailable() is { IsFailure: true } quarantined)
        {
            return quarantined.Error;
        }

        var content = document.Value.Status == DocumentStatus.Disposed ? null : await storage.Get(tenant.RequireTenantId(), document.Value.StorageUri, cancellationToken);
        var receipt = content is null
            ? new DeliveryReceipt(false, null)
            : await delivery.Send(command.Channel, command.Recipient, document.Value.Id, document.Value.MimeType, content, cancellationToken);
        audit.Record(new AuditEntry("DOCUMENT", "DeliverDocument", nameof(Document), document.Value.Id.ToString(),
            new Dictionary<string, string?> { ["channel"] = command.Channel, ["sent"] = receipt.Sent.ToString() }));
        var result = document.Value.DeliverDocument(command.Channel, command.Recipient, receipt.Sent, receipt.ProviderRef, clock.UtcNow);
        return result.IsFailure
            ? result.Error
            : new DeliveryView(result.Value.Id, result.Value.Channel, result.Value.Recipient, result.Value.Status, result.Value.ProviderRef, result.Value.SentAt);
    }
}

internal sealed class PlaceLegalHoldHandler(IDocumentRepository documents, IDocumentCatalogue catalogue, IExecutionContext execution, IBusinessDate businessDate, IClock clock, IAuditTrail audit)
    : ICommandHandler<PlaceLegalHold, Guid>
{
    public async Task<Result<Guid>> Handle(PlaceLegalHold command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        var document = await Loaded.Document(documents, command.DocumentId, cancellationToken);
        if (user.IsFailure || document.IsFailure)
        {
            return user.IsFailure ? user.Error : document.Error!;
        }

        if (!await catalogue.LegalHoldReasonExists(command.ReasonCode, businessDate.Today, cancellationToken))
        {
            return Error.Validation(DocumentErrorCodes.CodeNotInForce, $"{command.ReasonCode} is not a legal hold reason in force.");
        }

        audit.Record(new AuditEntry("DOCUMENT", "PlaceLegalHold", nameof(Document), command.DocumentId.ToString(),
            new Dictionary<string, string?> { ["reason"] = command.ReasonCode }));
        return document.Value.PlaceLegalHold(command.ReasonCode, user.Value, clock.UtcNow);
    }
}

internal sealed class RequestLegalHoldReleaseHandler(IDocumentRepository documents, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<RequestLegalHoldRelease, LegalHoldView>
{
    public async Task<Result<LegalHoldView>> Handle(RequestLegalHoldRelease command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        var document = await Loaded.Document(documents, command.DocumentId, cancellationToken);
        if (user.IsFailure || document.IsFailure)
        {
            return user.IsFailure ? user.Error : document.Error!;
        }

        var result = document.Value.RequestLegalHoldRelease(command.HoldId, user.Value, command.Reason, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        audit.Record(new AuditEntry("DOCUMENT", "RequestLegalHoldRelease", nameof(Document), command.DocumentId.ToString(),
            new Dictionary<string, string?> { ["hold"] = command.HoldId.ToString() }));
        return LegalHoldView.From(document.Value.Holds.Single(h => h.Id == command.HoldId));
    }
}

/// <summary>
/// Workflow's decision on releasing a document's legal hold (LEGAL_HOLD_RELEASE, OQ-111). Approved: the hold is released,
/// and the document may then be disposed of under the retention rules. Rejected, expired or withdrawn: the request is
/// cleared and the hold stays in force. A redelivered grant already applied changes nothing; one the hold will not take
/// (no release waits any more, or the checker is the requester) parks the delivery (D-5, ADR-022): a grant as
/// APPROVAL_NOT_APPLIED, an ending as APPROVAL_ENDING_NOT_APPLIED.
/// </summary>
public sealed class LegalHoldReleasePolicy(IDocumentRepository documents, IClock clock, IAuditTrail audit) :
    IIntegrationEventHandler<Workflow.Contracts.ApprovalGranted>,
    IIntegrationEventHandler<Workflow.Contracts.ApprovalRejected>
{
    public Task Handle(Workflow.Contracts.ApprovalGranted granted, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Decide(granted.BusinessRefType, granted.BusinessRefId, true, granted.ApprovalId, granted.CheckerId, cancellationToken);

    public Task Handle(Workflow.Contracts.ApprovalRejected rejected, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Decide(rejected.BusinessRefType, rejected.BusinessRefId, false, rejected.ApprovalId, rejected.CheckerId, cancellationToken);

    private async Task Decide(string businessRefType, Guid holdId, bool approved, Guid approvalId, Guid checkerId, CancellationToken cancellationToken)
    {
        if (businessRefType != Contracts.DocumentApprovals.LegalHoldBusinessRefType || await documents.WithHold(holdId, cancellationToken) is not { } document)
        {
            return;
        }

        if (approved && document.LegalHoldReleaseApplied(holdId, approvalId))
        {
            return;
        }

        if (document.DecideLegalHoldRelease(holdId, approved, approvalId, checkerId, clock.UtcNow).IsFailure)
        {
            throw new PrerequisiteMissingException(approved ? PrerequisiteCodes.ApprovalNotApplied : PrerequisiteCodes.ApprovalEndingNotApplied,
                $"{Contracts.DocumentApprovals.LegalHoldReleaseType}:{approvalId}");
        }

        audit.Record(new AuditEntry("DOCUMENT", approved ? "ReleaseLegalHold" : "KeepLegalHold", nameof(Document), document.Id.ToString(),
            new Dictionary<string, string?> { ["hold"] = holdId.ToString(), ["approval"] = approvalId.ToString() }));
    }
}

internal sealed class DisposeDocumentHandler(IDocumentRepository documents, IRecordHoldRepository recordHolds, IDocumentStorage storage, ITenantContext tenant,
    IBusinessDate businessDate, IClock clock, IAuditTrail audit)
    : ICommandHandler<DisposeDocument, long>
{
    public async Task<Result<long>> Handle(DisposeDocument command, CancellationToken cancellationToken)
    {
        var document = await Loaded.Document(documents, command.DocumentId, cancellationToken);
        if (document.IsFailure)
        {
            return document.Error;
        }

        if (document.Value.RowVersion != command.ExpectedVersion)
        {
            return Error.PreconditionFailed(ErrorCodes.PreconditionFailed, "The document has changed since it was read.");
        }

        // D-34: a hold on the record the document is filed under (a party, policy, membership, claim or case) keeps it too.
        if (await recordHolds.AnyInForce([document.Value.BusinessRefId], cancellationToken))
        {
            return Error.Conflict(DocumentErrorCodes.OnLegalHold, $"The document's {document.Value.BusinessRefType} record is on legal hold.");
        }

        audit.Record(new AuditEntry("DOCUMENT", "DisposeDocument", nameof(Document), command.DocumentId.ToString()));
        var result = document.Value.DisposeDocument(businessDate.Today, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        // TODO(spec): disposal methods ANONYMISE and ARCHIVE are not specified beyond their names; every disposal deletes the content (OQ-056).
        await storage.Delete(tenant.RequireTenantId(), document.Value.StorageUri, cancellationToken);
        return document.Value.RowVersion;
    }
}

/// <summary>
/// A refused read of a sensitive document: one entry, operation ReadDocument, outcome Denied, with why (DOC-003, IAM-006).
/// It is written even though the command fails.
/// </summary>
internal static class DocumentReads
{
    public static AuditEntry Denied(Document doc, string reason, string? purpose) =>
        Denied(doc.Id, reason, purpose, doc.Classification);

    public static AuditEntry Denied(Guid documentId, string reason, string? purpose, string? classification = null) =>
        new("DOCUMENT", "ReadDocument", nameof(Document), documentId.ToString(),
            new Dictionary<string, string?> { ["refused"] = reason, ["purpose"] = purpose, ["classification"] = classification })
        {
            Outcome = AuditOutcome.Denied,
        };
}

internal sealed class ReadDocumentContentHandler(IDocumentRepository documents, IDocumentCatalogue catalogue, IDocumentStorage storage, IUserRoleQuery roles,
    IExecutionContext execution, ITenantContext tenant, IBusinessDate businessDate, IClock clock, IAuditTrail audit) : ICommandHandler<ReadDocumentContent, DocumentContent>
{
    public async Task<Result<DocumentContent>> Handle(ReadDocumentContent command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        var document = await Loaded.Document(documents, command.DocumentId, cancellationToken);
        if (user.IsFailure || document.IsFailure)
        {
            return user.IsFailure ? user.Error : document.Error!;
        }

        var doc = document.Value;
        if (doc.Status == DocumentStatus.Disposed)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "The document was disposed of.");
        }

        // AIA-010: an upload's content is released only once the malware scan clears it; nothing is recorded as read before then.
        if (doc.ContentAvailable() is { IsFailure: true } quarantined)
        {
            return quarantined.Error;
        }

        if (Classifications.IsSensitive(doc.Classification))
        {
            if (string.IsNullOrWhiteSpace(command.Purpose))
            {
                audit.Record(DocumentReads.Denied(doc, "PURPOSE_REQUIRED", null));
                return Error.Validation(DocumentErrorCodes.PurposeRequired, "Reading a sensitive document needs a purpose, which is recorded (DOC-003).");
            }

            if (Classifications.NeedsAllowedRole(doc.Classification))
            {
                var category = await catalogue.Category(doc.CategoryCode, businessDate.Today, cancellationToken);
                var held = await roles.EffectiveRoles(tenant.RequireTenantId(), user.Value, cancellationToken);
                if (category is null || !held.Intersect(category.Value.AllowedRoles, StringComparer.Ordinal).Any())
                {
                    audit.Record(DocumentReads.Denied(doc, "ROLE_REQUIRED", command.Purpose));
                    return Error.Forbidden(DocumentErrorCodes.RoleRequired, $"Documents of category {doc.CategoryCode} are read only by its allowed roles (DOC-004).");
                }
            }

            documents.Add(AccessRecord.Create(doc.Id, user.Value, "READ", command.Purpose, clock.UtcNow));
            audit.Record(new AuditEntry("DOCUMENT", "ReadDocument", nameof(Document), doc.Id.ToString(),
                new Dictionary<string, string?> { ["classification"] = doc.Classification, ["purpose"] = command.Purpose }));
        }

        var content = await storage.Get(tenant.RequireTenantId(), doc.StorageUri, cancellationToken);
        if (content is null || Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content)) != doc.Sha256)
        {
            return Error.Conflict(DocumentErrorCodes.ContentMismatch, "The stored content is missing or does not match its checksum.");
        }

        return new DocumentContent(content, doc.MimeType);
    }
}

internal sealed class GetDocumentHandler(IDocumentRepository documents, Workflow.Contracts.IApprovalHistory history)
    : IQueryHandler<GetDocument, DocumentView>, IQueryHandler<GetDocumentHold, DocumentHoldView>
{
    public async Task<Result<DocumentHoldView>> Handle(GetDocumentHold query, CancellationToken cancellationToken) =>
        await documents.WithHold(query.HoldId, cancellationToken) is { } document && document.Holds.SingleOrDefault(h => h.Id == query.HoldId) is { } hold
            ? new DocumentHoldView(document.Id, document.CategoryCode, document.BusinessRefType, document.BusinessRefId,
                LegalHoldView.From(hold, await history.Latest(Contracts.DocumentApprovals.LegalHoldBusinessRefType, hold.Id, cancellationToken)))
            : Error.NotFound(ErrorCodes.NotFound, "The legal hold was not found.");

    public async Task<Result<DocumentView>> Handle(GetDocument query, CancellationToken cancellationToken) =>
        await documents.Get(query.DocumentId, cancellationToken) is { } document
            ? await DocumentView.With(document, history, cancellationToken)
            : Error.NotFound(ErrorCodes.NotFound, "The document was not found.");
}

internal sealed class ListDocumentsNeedingActionHandler(IDocumentRepository documents, Workflow.Contracts.IApprovalHistory history, IBusinessDate businessDate)
    : IQueryHandler<ListDocumentsNeedingAction, IReadOnlyList<DocumentView>>
{
    public async Task<Result<IReadOnlyList<DocumentView>>> Handle(ListDocumentsNeedingAction query, CancellationToken cancellationToken)
    {
        var views = new List<DocumentView>();
        foreach (var document in await documents.NeedingAction(query.Reason, businessDate.Today, query.AfterId, query.Limit, cancellationToken))
        {
            views.Add(await DocumentView.With(document, history, cancellationToken));
        }

        return views;
    }
}

internal sealed class ListDocumentsHandler(IDocumentRepository documents, Workflow.Contracts.IApprovalHistory history) : IQueryHandler<ListDocuments, IReadOnlyList<DocumentView>>
{
    public async Task<Result<IReadOnlyList<DocumentView>>> Handle(ListDocuments query, CancellationToken cancellationToken)
    {
        var views = new List<DocumentView>();
        foreach (var document in await documents.ForBusinessRef(query.BusinessRefType, query.BusinessRefId, cancellationToken))
        {
            views.Add(await DocumentView.With(document, history, cancellationToken));
        }

        return views;
    }
}
