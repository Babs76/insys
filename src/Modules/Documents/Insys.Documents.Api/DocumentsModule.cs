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
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.Documents.Api.StaticData;
using Insys.Documents.Application;
using Insys.Documents.Contracts;
using Insys.Documents.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Documents.Api;

/// <param name="Data">The merge field values, by field key (for example "policy.number").</param>
public sealed record GenerateDocumentRequest([property: BuildingBlocks.Domain.CodeList("document.cfg_document_templates", "template_code")] string TemplateCode, string Language, [property: BuildingBlocks.Domain.CodeList("document.ref_document_categories", "category_code")] string CategoryCode, string BusinessRefType, Guid BusinessRefId,
    string? ProductVersionRef, string? Jurisdiction, JsonElement Data);

/// <param name="ContentBase64">The file, base64-encoded; at most 10 MB.</param>
/// <param name="FileName">The uploaded file's name, kept on the document (BR-027); any path before it is dropped. At most 255 characters.</param>
public sealed record StoreDocumentRequest([property: BuildingBlocks.Domain.CodeList("document.ref_document_categories", "category_code")] string CategoryCode, string BusinessRefType,
    Guid BusinessRefId, string MimeType, string ContentBase64, string? ProductVersionRef, string? Jurisdiction, string? FileName = null);

/// <param name="Channel">A channel the tenant has configured (document.cfg_delivery_channel_settings); others are refused with CODE_NOT_IN_FORCE.</param>
public sealed record DeliverDocumentRequest(
    [property: BuildingBlocks.Domain.OneOf(DeliveryChannels.Email, DeliveryChannels.Sms, DeliveryChannels.Post, DeliveryChannels.Portal),
               BuildingBlocks.Domain.CodeList(DeliveryChannels.Settings, "channel")] string Channel, string Recipient);

/// <param name="Layout">The layout, in the platform's format (layout/1): page, header, footer and blocks (HEADING, TEXT, FIELDS, TABLE, CLAUSES, SIGNATURE), with merge fields written {field}.</param>
public sealed record SaveTemplateBodyRequest(JsonElement Layout);

/// <param name="BodyRef">A saved template body (document:{id}); or give layout instead.</param>
/// <param name="Layout">A layout not yet saved; or give bodyRef instead.</param>
/// <param name="DocumentType">The document type the template is for; POLICY_SCHEDULE when not given.</param>
/// <param name="MergeFields">The template version's merge fields, given sample values too.</param>
/// <param name="Data">Values to show instead of the samples, by field; a list as a JSON array of objects.</param>
/// <param name="Language">The template's language (en, fr): amounts, dates and "Page n of m" print in it (OQ-238 item 6); en when not given.</param>
public sealed record PreviewTemplateRequest(string? BodyRef, JsonElement? Layout,
    [property: BuildingBlocks.Domain.CodeList("document.ref_document_categories", "category_code")] string? DocumentType, IReadOnlyList<string>? MergeFields, JsonElement? Data,
    string? Language = null);

public sealed record LegalHoldRequest([property: BuildingBlocks.Domain.CodeList(DeliveryChannels.LegalHoldReasons, "code")] string ReasonCode);

/// <param name="Reason">Why the hold may be released (at most 200 characters); the checker sees it.</param>
/// <summary>A legal hold on a record itself (D-34).</summary>
/// <param name="ScopeType">The record's kind: PARTY, LIFE_POLICY, GENERAL_POLICY, HEALTH_MEMBERSHIP, LIFE_CLAIM, GENERAL_CLAIM, HEALTH_CLAIM or CASE. A payment is held through its policy or claim.</param>
/// <param name="ScopeId">The record's ID.</param>
/// <param name="ReasonCode">A legal hold reason in force (documents/static/legal-hold-reason-codes).</param>
public sealed record RecordHoldRequest(
    [property: Insys.BuildingBlocks.Domain.OneOf("PARTY", "LIFE_POLICY", "GENERAL_POLICY", "HEALTH_MEMBERSHIP", "LIFE_CLAIM", "GENERAL_CLAIM", "HEALTH_CLAIM", "CASE")]
    string ScopeType, Guid ScopeId, [property: Insys.BuildingBlocks.Domain.CodeList(DeliveryChannels.LegalHoldReasons, "code")] string ReasonCode);

public sealed record LegalHoldReleaseRequest([property: System.ComponentModel.DataAnnotations.MinLength(1), System.ComponentModel.DataAnnotations.MaxLength(200)] string Reason);

/// <summary>The Documents module: generation, storage, delivery, retention and audited access (DOC-001 to DOC-004).</summary>
public sealed class DocumentsModule : IModule
{
    public string Name => "Documents";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => DocumentsFunctions.All;

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddDocumentsInfrastructure(configuration);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        DocumentsStaticDataEndpoints.MapStaticData(api);
        var documents = api.MapGroup("/documents/documents").WithTags(Name);

        documents.MapPost("/generate", async (GenerateDocumentRequest r, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new GenerateDocument(r.TemplateCode, r.Language, r.CategoryCode, r.BusinessRefType, r.BusinessRefId, r.ProductVersionRef,
                    r.Jurisdiction, r.Data), ct)).ToHttp(view => Created(http, view)))
            .Produces<DocumentView>(StatusCodes.Status201Created)
            .WithName("DocumentsGenerate")
            .WithSummary("Generate a document from the template version in force")
            .WithDescription("A PDF (application/pdf) drawn from the template's layout (DOC-005); it records the template version and product version it was generated "
                + "from (DOC-002). Every merge field of the template, and every field its layout needs, must be supplied; a list is a JSON array of objects "
                + "(DOCUMENT_MERGE_FIELD_MISSING). Medical or identity data only on a document type classified for it (DOCUMENT_FIELD_NOT_CLASSIFIED, DOC-004).")
            .RequirePermission(DocumentPermissions.DocumentCreate)
            .RequireIdempotencyKey();

        documents.MapPost("/", async (StoreDocumentRequest r, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                byte[] content;
                try
                {
                    content = Convert.FromBase64String(r.ContentBase64);
                }
                catch (FormatException)
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "contentBase64 is not base64.", StatusCodes.Status422UnprocessableEntity);
                }

                return (await dispatcher.Send(new StoreDocument(r.CategoryCode, r.BusinessRefType, r.BusinessRefId, r.MimeType, content, r.ProductVersionRef,
                    r.Jurisdiction, r.FileName), ct)).ToHttp(view => Created(http, view));
            })
            .Produces<DocumentView>(StatusCodes.Status201Created)
            .WithName("DocumentsStore")
            .WithSummary("Store an uploaded document in tenant-scoped storage (DOC-001)")
            .RequirePermission(DocumentPermissions.DocumentCreate)
            .RequireIdempotencyKey();

        documents.MapGet("/", async (string businessRefType, Guid businessRefId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListDocuments(businessRefType, businessRefId), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<DocumentView>>(StatusCodes.Status200OK)
            .WithName("DocumentsList")
            .WithKnownValues("businessRefType", DocumentReferenceTypes.Known,
                "The business reference the documents are filed under. OFTSure UIP files the documents it generates under the known values (x-known-values); "
                + "a document stored or generated through the API may carry another type (at most 30 characters).")
            .WithSummary("List the documents of a business reference")
            .RequirePermission(DocumentPermissions.DocumentRead);

        documents.MapGet("/needing-action", async ([System.ComponentModel.Description("RETENTION_ENDED: past the retention date with no legal hold, ready to dispose of; SCAN_FAILED: an upload the scanner failed on five times, kept in quarantine")]
                string reason, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var after))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var size = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListDocumentsNeedingAction(reason, after, size), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<DocumentView>(items, items.Count == size ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<DocumentView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("DocumentsListNeedingAction")
            .WithSummary("Documents across business records that need someone: retention ended, or an upload that failed its scan (DE-033, DE-034)")
            .WithDescription("By the business date, in id order, a page at a time (pass nextCursor back as cursor); within the caller's scope. A document past its "
                + "retention is disposed of with DocumentsDispose. An upload that failed its scan stays in quarantine: its content is never released.")
            .RequirePermission(DocumentPermissions.DocumentRead);

        documents.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetDocument(id), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                }))
            .Produces<DocumentView>(StatusCodes.Status200OK)
            .WithName("DocumentsGet")
            .WithSummary("Get a document's record (not its content)")
            .RequirePermission(DocumentPermissions.DocumentRead);

        // DE-020: a document's legal hold by the ID its release approval carries.
        api.MapGet("/documents/document-legal-holds/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetDocumentHold(id), ct)).ToHttp(Results.Ok))
            .WithTags(Name)
            .Produces<DocumentHoldView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("DocumentsGetDocumentHold")
            .WithSummary("A legal hold on a document, by the businessRefId of its LEGAL_HOLD_RELEASE approval, with the document it is on (DE-020)")
            .WithDescription("Its release is asked for on the document: POST /documents/documents/{documentId}/legal-holds/{id}/release.")
            .RequirePermission(DocumentPermissions.DocumentRead);

        documents.MapGet("/{id:guid}/content", async (Guid id,
                [System.ComponentModel.Description("Why the content is read. Required for a CONFIDENTIAL, PERSONAL or HIGHLY_SENSITIVE document (the view's purposeRequired); recorded in its access log (DOC-003)")]
                string? purpose, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReadDocumentContent(id, purpose), ct)).ToHttp(content => Results.File(content.Content, content.MimeType)))
            .Produces(StatusCodes.Status200OK, typeof(Stream), "application/octet-stream")
            .WithName("DocumentsReadContent")
            .WithSummary("Read a document's content")
            .WithDescription("Reading a confidential, personal or highly sensitive document needs a purpose and is recorded (DOC-003); a highly sensitive "
                + "one also needs one of its category's allowed roles (DOC-004).")
            .RequirePermission(DocumentPermissions.DocumentRead);

        documents.MapPost("/{id:guid}/deliveries", async (Guid id, DeliverDocumentRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeliverDocument(id, r.Channel, r.Recipient), ct)).ToHttp(Results.Ok))
            .Produces<DeliveryView>(StatusCodes.Status200OK)
            .WithName("DocumentsDeliver")
            .WithSummary("Deliver a document by a configured channel; every attempt is recorded")
            .RequirePermission(DocumentPermissions.DocumentDeliver)
            .RequireIdempotencyKey();

        documents.MapPost("/{id:guid}/legal-holds", async (Guid id, LegalHoldRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PlaceLegalHold(id, r.ReasonCode), ct)).ToHttp(holdId => Results.Ok(new CreatedId(holdId))))
            .Produces<CreatedId>(StatusCodes.Status200OK)
            .WithName("DocumentsPlaceLegalHold")
            .WithSummary("Place a legal hold; the document cannot be disposed of while it holds")
            .RequirePermission(DocumentPermissions.LegalHoldManage);

        documents.MapPost("/{id:guid}/legal-holds/{holdId:guid}/release", async (Guid id, Guid holdId, LegalHoldReleaseRequest r, IDispatcher dispatcher,
                CancellationToken ct) =>
                (await dispatcher.Send(new RequestLegalHoldRelease(id, holdId, r.Reason), ct)).ToHttp(view => Results.Accepted(null, view)))
            .Produces<LegalHoldView>(StatusCodes.Status202Accepted)
            .WithName("DocumentsReleaseLegalHold")
            .WithSummary("Ask for a legal hold to be released; a second person approves it (LEGAL_HOLD_RELEASE)")
            .WithDescription("Releasing a hold needs a second person (OQ-111), so no one person can release a hold and dispose of what it protected. "
                + "The request is recorded on the hold and waits for a LEGAL_HOLD_RELEASE approval; the hold stays in force until it is approved. "
                + "A rejected, expired or withdrawn approval clears the request, and the hold stays (its latestRejection says how it ended). "
                + "409 INVALID_STATE_TRANSITION when a release already waits for approval or the hold is released.")
            .RequirePermission(DocumentPermissions.LegalHoldManage);

        documents.MapPost("/{id:guid}/dispose", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var expected = Concurrency.ExpectedVersion(http.Request);
                return expected.IsFailure
                    ? Problems.For(expected.Error)
                    : (await dispatcher.Send(new DisposeDocument(id, expected.Value), ct)).ToHttp(version =>
                    {
                        Concurrency.SetETag(http, version);
                        return Results.NoContent();
                    });
            })
            .Produces(StatusCodes.Status204NoContent)
            .WithName("DocumentsDispose")
            .WithSummary("Dispose of a document after its retention date, when no legal hold applies")
            .RequirePermission(DocumentPermissions.DocumentDispose);

        // The portals (external-user access §2): documents of a record in the caller's relationship, in categories whose
        // allowed roles include the caller's.
        string[] everyone = [ExternalSubject.Party, ExternalSubject.Intermediary, ExternalSubject.Provider];
        // D-34: legal holds on a record itself. They keep its documents (and a held case) from disposal and block the
        // anonymisation of the party they are on or whose record they are on; releasing one needs a second person (OQ-111).
        var holds = api.MapGroup("/documents/legal-holds").WithTags(Name);
        holds.MapPost("/", async (RecordHoldRequest r, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new PlaceRecordHold(r.ScopeType, r.ScopeId, r.ReasonCode), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Created($"/api/v1/documents/legal-holds/{view.Id}", view);
                }))
            .Produces<RecordHoldView>(StatusCodes.Status201Created)
            .WithName("DocumentsPlaceRecordHold")
            .WithSummary("Place a legal hold on a party, policy, membership, claim or case")
            .WithDescription("The record must exist (404) and be in the caller's scope (403 OUT_OF_SCOPE, F103); the reason must be in force. While the hold is "
                + "in force, the record's documents are not disposed of (409 DOCUMENT_ON_LEGAL_HOLD), a held case is not disposed of, and the party it is on, or whose "
                + "policy, membership or claim it is on, is not anonymised (409 PARTY_ANONYMISATION_BLOCKED, reason LEGAL_HOLD). A payment is held through its "
                + "policy or claim.")
            .RequirePermission(DocumentPermissions.LegalHoldManage)
            .RequireIdempotencyKey();

        holds.MapGet("/", async (string? scopeType, Guid? scopeId, bool? inForce, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListRecordHolds(scopeType, scopeId, inForce, afterId, pageSize), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<RecordHoldView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<RecordHoldView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("DocumentsListRecordHolds")
            .WithSummary("The legal holds on records, oldest first")
            .WithDescription("Filter by the record (scopeType, scopeId) and whether the hold is in force. Holds on records outside the caller's scope are left out.")
            .RequirePermission(DocumentPermissions.LegalHoldRead);

        holds.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetRecordHold(id), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                }))
            .Produces<RecordHoldView>(StatusCodes.Status200OK)
            .WithName("DocumentsGetRecordHold")
            .WithSummary("Get a legal hold on a record")
            .RequirePermission(DocumentPermissions.LegalHoldRead);

        holds.MapPost("/{id:guid}/release", async (Guid id, LegalHoldReleaseRequest r, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var expected = Concurrency.ExpectedVersion(http.Request);
                return expected.IsFailure
                    ? Problems.For(expected.Error)
                    : (await dispatcher.Send(new RequestRecordHoldRelease(id, r.Reason, expected.Value), ct)).ToHttp(view =>
                    {
                        Concurrency.SetETag(http, view.RowVersion);
                        return Results.Accepted(null, view);
                    });
            })
            .Produces<RecordHoldView>(StatusCodes.Status202Accepted)
            .RequireIfMatch()
            .WithName("DocumentsReleaseRecordHold")
            .WithSummary("Ask for a record's legal hold to be released; a second person approves it (LEGAL_HOLD_RELEASE)")
            .WithDescription("As for a document's hold (OQ-111): the request waits for a LEGAL_HOLD_RELEASE approval, and the hold stays in force until it is "
                + "approved. A rejected, expired or withdrawn approval clears the request (latestRejection says how it ended). 409 INVALID_STATE_TRANSITION when "
                + "a release already waits or the hold is released.")
            .RequirePermission(DocumentPermissions.LegalHoldManage);

        // DOC-005 (A-001 design note (i)): template bodies (layouts) and their preview, for the tenant's document administrators. A body is used once a
        // template version names it in body_ref and that version is approved under maker-checker (Tier 1, SDM-003).
        var bodies = api.MapGroup("/documents/template-bodies").WithTags(Name);
        bodies.MapPost("/", async (SaveTemplateBodyRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SaveTemplateBody(r.Layout), ct)).ToHttp(view => Results.Created($"/api/v1/documents/template-bodies/{view.DocumentId}", view)))
            .Produces<TemplateBodyView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("DocumentsSaveTemplateBody")
            .WithSummary("Save a template layout as a template body (DOC-005)")
            .WithDescription("Checks the layout (DOCUMENT_LAYOUT_INVALID names each problem with its place) and stores it as a TEMPLATE_CONTENT document. "
                + "The bodyRef returned is put in a new version of the template (documents/static/document-templates), with every field in requiredFields among its "
                + "mergeFields; that version is approved by a second person before it is used (Tier 1, SDM-003). A saved body is never changed: a change is a new body "
                + "and a new template version.")
            .RequirePermission(BuildingBlocks.Api.StaticData.StaticDataPermissions.Create)
            .RequireIdempotencyKey();

        bodies.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetTemplateBody(id), ct)).ToHttp(Results.Ok))
            .Produces<TemplateBodyContent>(StatusCodes.Status200OK)
            .WithName("DocumentsGetTemplateBody")
            .WithSummary("Read a saved template body: its layout and the fields it uses")
            .RequirePermission(BuildingBlocks.Api.StaticData.StaticDataPermissions.Read);

        api.MapPost("/documents/template-previews", async (PreviewTemplateRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new PreviewTemplate(r.BodyRef, r.Layout, r.DocumentType, r.MergeFields, r.Data, r.Language), ct))
                .ToHttp(content => Results.File(content.Content, content.MimeType)))
            .WithTags(Name)
            .Produces(StatusCodes.Status200OK, typeof(Stream), "application/pdf")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("DocumentsPreviewTemplate")
            .WithSummary("Preview a template layout as a PDF, with sample data and the tenant's letterhead (DOC-005)")
            .WithDescription("Each field the layout uses shows as [field] and each list as two sample items, unless data gives a value. Nothing is stored, and no "
                + "record's data is read.")
            .RequirePermission(BuildingBlocks.Api.StaticData.StaticDataPermissions.Read);

        var portal = api.MapGroup("/portal/documents").WithTags(Name);
        portal.MapGet("/", async (string businessRefType, Guid businessRefId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListPortalDocuments(businessRefType, businessRefId), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<PortalDocumentView>>(StatusCodes.Status200OK)
            .WithName("PortalDocumentsList")
            .WithSummary("The documents of a record in your relationship (a policy, endorsement, invoice, statement or remittance)")
            .WithDescription("Only documents in categories whose allowed roles include one of yours: each tenant names its portal roles on the categories its "
                + "portals may show. A record outside your relationship is not found.")
            .RequirePermission(DocumentPermissions.DocumentRead).ForPortal(everyone);
        portal.MapGet("/{id:guid}/content", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReadPortalDocumentContent(id), ct)).ToHttp(content => Results.File(content.Content, content.MimeType)))
            .Produces(StatusCodes.Status200OK, typeof(Stream), "application/octet-stream")
            .WithName("PortalDocumentsReadContent")
            .WithSummary("Read a document's content; every read is recorded in its access log with purpose PORTAL (DOC-003)")
            .RequirePermission(DocumentPermissions.DocumentRead).ForPortal(everyone);
    }

    private static IResult Created(HttpContext http, DocumentView view)
    {
        Concurrency.SetETag(http, 1);
        return Results.Created($"/api/v1/documents/documents/{view.Id}", view with { RowVersion = 1 });
    }
}
