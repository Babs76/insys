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
using Insys.BuildingBlocks.Contracts;

namespace Insys.Documents.Contracts;

public static class DocumentPermissions
{
    public const string DocumentRead = "document.read";
    public const string DocumentCreate = "document.create";
    public const string DocumentDeliver = "document.deliver";
    public const string DocumentDispose = "document.dispose";
    public const string LegalHoldManage = "legal_hold.manage";

    /// <summary>Reading the legal holds on records, and nothing else (DE-019, Ade, 25 November 2026): the record holds screen's.</summary>
    public const string LegalHoldRead = "legal_hold.read";
}

/// <summary>Approvals the Documents module asks Workflow for (ADR-009).</summary>
public static class DocumentApprovals
{
    /// <summary>A document's legal hold; the business reference is the hold.</summary>
    public const string LegalHoldBusinessRefType = "DOCUMENT_LEGAL_HOLD";

    /// <summary>A legal hold on a record itself (D-34): a party, policy, membership, claim or case; the business reference is the hold.</summary>
    public const string RecordHoldBusinessRefType = "RECORD_LEGAL_HOLD";

    /// <summary>Releasing a legal hold needs a second person (OQ-111, 25 October 2026); the compliance officer is the checker.</summary>
    public const string LegalHoldReleaseType = "LEGAL_HOLD_RELEASE";
}

/// <summary>A legal hold in force on a document of a record, or on the record itself.</summary>
/// <param name="HoldId">The hold, or null for a document flagged as held with no hold row in force.</param>
/// <param name="DocumentId">The held document, or null for a hold on the record itself.</param>
public sealed record RecordHold(Guid? HoldId, Guid? DocumentId, string RecordType, Guid RecordId, string? ReasonCode);

/// <summary>
/// Public query interface (D-34): the legal holds in force on records, read on the Documents module's own role, for the
/// party anonymisation check: holds on the records' documents, and holds on the records themselves (document.record_hold).
/// </summary>
public interface IRecordHolds
{
    /// <summary>The legal holds in force on the records (by ID), or on a document whose business reference is one of them.</summary>
    Task<IReadOnlyList<RecordHold>> Holds(IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken);
}

/// <summary>The business reference type of a document filed against a party (identity documents, for example).</summary>
public static class PartyDocuments
{
    public const string RefType = "PARTY";
}

/// <summary>Public query interface: whether a document is filed against a business record (its business reference), in the current tenant.</summary>
public interface IDocumentOwnership
{
    Task<bool> FiledAgainst(Guid documentId, string businessRefType, Guid businessRefId, CancellationToken cancellationToken);
}

[IntegrationEvent("document.DocumentGenerated")]
public sealed record DocumentGenerated(Guid DocumentId, string CategoryCode, string BusinessRefType, Guid BusinessRefId, string? TemplateCode, int? TemplateVersion)
    : IIntegrationEvent;

[IntegrationEvent("document.DocumentDelivered")]
public sealed record DocumentDelivered(Guid DocumentId, string Channel) : IIntegrationEvent;

[IntegrationEvent("document.DocumentDisposed")]
public sealed record DocumentDisposed(Guid DocumentId) : IIntegrationEvent;

/// <summary>An uploaded document's facts, as Documents holds them, for a module that reads it for its user (AI-1, D-16).</summary>
/// <param name="ScanStatus">NOT_REQUIRED, PENDING, CLEAN or INFECTED (AIA-010).</param>
/// <param name="Classification">PUBLIC, INTERNAL, CONFIDENTIAL, PERSONAL or HIGHLY_SENSITIVE, from the document's category.</param>
/// <param name="UploadedBy">The user who stored it (D-16: only they confirm it holds no customer personal data).</param>
public sealed record DocumentFacts(Guid DocumentId, string? FileName, string MimeType, long SizeBytes, string Sha256, string ScanStatus, string Classification,
    string? UploadedBy = null);

/// <summary>A document's content as the user read it, or the refusal's code and message as the endpoint would give them.</summary>
public sealed record DocumentRead(DocumentFacts? Facts, byte[]? Content, string? ErrorCode = null, string? Message = null)
{
    public bool Succeeded => ErrorCode is null;
}

/// <summary>
/// Reads a document for the user the scope acts for, through the same queries and command as <c>GET /documents/documents/{id}</c> and
/// <c>…/content</c>: the function and permission checked as their endpoints check them, the content released only once the malware scan clears it
/// (DOCUMENT_QUARANTINED), and a sensitive document's read recorded with its purpose (DOC-003) and audited, as the user's.
/// </summary>
public interface IDocumentReader
{
    Task<DocumentRead> Facts(Guid documentId, CancellationToken cancellationToken);

    Task<DocumentRead> Read(Guid documentId, string purpose, CancellationToken cancellationToken);
}

/// <summary>A clause's title and text in one language (DOC-007). A manuscript clause has a title and no text: its wording is the referral decider's.</summary>
public sealed record ClauseWording(string Title, string? Text);

/// <summary>
/// A clause of the library in force on a day (DOC-007; A-001 design note (i)): its code and version, its title in lists, its wording per language, the
/// products it applies to and those on whose quotes it is added by itself, and whether it is a manuscript clause (its wording written by a referral's
/// decider; Ade, 2 January 2027). A clause carries no premium of its own.
/// </summary>
public sealed record LibraryClause(string ClauseCode, int Version, string Title, IReadOnlyDictionary<string, ClauseWording> Wordings, IReadOnlyList<string> Products,
    IReadOnlyList<string> MandatoryFor, bool Manuscript)
{
    public bool AppliesTo(string productCode) => Products.Contains(productCode, StringComparer.Ordinal);

    public bool MandatoryOn(string productCode) => MandatoryFor.Contains(productCode, StringComparer.Ordinal);
}

/// <summary>
/// Public query interface: the clause library (document.cfg_clause_library) in force on a day, in the current tenant, read on the Documents module's own
/// role (DOC-007). Every line may use it; General chooses a quote's clauses from it.
/// </summary>
public interface IClauseLibrary
{
    /// <summary>The clauses in force on the day that apply to the product.</summary>
    Task<IReadOnlyList<LibraryClause>> ForProduct(string productCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The clauses in force on the day among the codes; a code with none in force is left out.</summary>
    Task<IReadOnlyList<LibraryClause>> InForce(IReadOnlyCollection<string> clauseCodes, DateOnly day, CancellationToken cancellationToken);
}
