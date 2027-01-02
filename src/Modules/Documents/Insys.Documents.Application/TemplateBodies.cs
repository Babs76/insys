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
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.Documents.Domain.Documents;

namespace Insys.Documents.Application;

/// <summary>
/// Template content (A-001 design note (i)): a template's layout and the tenant's logo are documents of the internal category TEMPLATE_CONTENT (V0173),
/// named by document:{id} in a template's body_ref and in the letterhead setting's logo_ref.
/// </summary>
public sealed class TemplateContent(IDocumentRepository documents, IDocumentStorage storage, IDocumentCatalogue catalogue, ITenantContext tenant)
{
    public const string Category = "TEMPLATE_CONTENT";

    /// <summary>The business reference a saved layout is filed under (its own document id).</summary>
    public const string BodyRefType = "DOCUMENT_TEMPLATE_BODY";

    public static readonly IReadOnlyList<string> LogoMimeTypes = ["image/png", "image/jpeg"];

    /// <summary>A template's layout: the one its body names, or the default layout for a body that names none (OQ-238).</summary>
    public async Task<Result<TemplateLayout>> Layout(TemplateDefinition template, IReadOnlyDictionary<string, JsonElement> data, CancellationToken cancellationToken) =>
        TemplateLayouts.NamesALayout(template.BodyRef)
            ? await Layout(template.BodyRef, cancellationToken)
            : TemplateLayouts.Default(template, data);

    /// <summary>The layout a body_ref names (document:{id}): a TEMPLATE_CONTENT document of the tenant's, not disposed of, whose content is a layout.</summary>
    public async Task<Result<TemplateLayout>> Layout(string bodyRef, CancellationToken cancellationToken)
    {
        if (TemplateLayouts.DocumentOf(bodyRef) is not { } id)
        {
            return Error.Validation(DocumentErrorCodes.TemplateLayoutInvalid, $"{bodyRef} does not name a template body: document:{{id}}.");
        }

        var content = await Content(id, cancellationToken);
        return content is null
            ? Error.Validation(DocumentErrorCodes.TemplateLayoutInvalid, $"{bodyRef} is not a template body of this tenant's (a {Category} document).")
            : TemplateLayouts.Parse(content);
    }

    /// <summary>The tenant's letterhead in force; the logo only once its scan has cleared it (AIA-010), and none when it can't be read.</summary>
    public async Task<Letterhead> Letterhead(DateOnly day, CancellationToken cancellationToken)
    {
        if (await catalogue.Letterhead(day, cancellationToken) is not { } setting)
        {
            return Application.Letterhead.None;
        }

        var logo = TemplateLayouts.DocumentOf(setting.LogoRef) is { } id ? await Content(id, cancellationToken, LogoMimeTypes) : null;
        return new Letterhead(logo, setting.Lines);
    }

    /// <summary>
    /// DOC-004: a template may use medical or identity data (fields the merge field dictionary classifies HIGHLY_SENSITIVE) only on a document type whose
    /// category is classified HIGHLY_SENSITIVE. TODO(spec): that HIGHLY_SENSITIVE is the class meant by "medical and identity data" is the default (OQ-238).
    /// </summary>
    public async Task<Result> CheckClassification(IReadOnlyCollection<string> fields, string classification, string documentType, DateOnly day, CancellationToken cancellationToken)
    {
        if (classification == "HIGHLY_SENSITIVE" || fields.Count == 0)
        {
            return Result.Success();
        }

        var sensitive = await catalogue.HighlySensitiveFields(fields.Distinct(StringComparer.Ordinal).ToList(), day, cancellationToken);
        return sensitive.Count == 0
            ? Result.Success()
            : Error.Validation(DocumentErrorCodes.FieldNotClassified,
                $"{string.Join(", ", sensitive)} {(sensitive.Count == 1 ? "is" : "are")} medical or identity data (HIGHLY_SENSITIVE), and {documentType}'s category is classified {classification} (DOC-004).");
    }

    /// <summary>A TEMPLATE_CONTENT document's content, when it is the tenant's, not disposed of, cleared by its scan and (when given) of one of the types.</summary>
    public async Task<byte[]?> Content(Guid documentId, CancellationToken cancellationToken, IReadOnlyList<string>? mimeTypes = null)
    {
        var document = await documents.Get(documentId, cancellationToken);
        if (document is null || document.CategoryCode != Category || document.Status == DocumentStatus.Disposed || document.ContentAvailable().IsFailure
            || (mimeTypes is not null && !mimeTypes.Contains(document.MimeType)))
        {
            return null;
        }

        return await storage.Get(tenant.RequireTenantId(), document.StorageUri, cancellationToken);
    }
}

/// <summary>A saved layout: the body_ref a template version names it by, and the fields it uses (those it needs belong in the version's merge_fields).</summary>
/// <param name="RequiredFields">The fields the layout needs: each is one of the template's merge fields, which the owning module must send.</param>
/// <param name="OptionalFields">The fields only its optional blocks use: a block is left out when the data lacks one.</param>
/// <param name="ListFields">Its tables' lists, each with the item fields its columns show.</param>
public sealed record TemplateBodyView(Guid DocumentId, string BodyRef, IReadOnlyList<string> RequiredFields, IReadOnlyList<string> OptionalFields,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ListFields)
{
    public static TemplateBodyView Of(Guid documentId, TemplateLayout layout)
    {
        var fields = TemplateLayouts.FieldsOf(layout);
        return new TemplateBodyView(documentId, TemplateLayouts.BodyRef(documentId), fields.Required, fields.Optional, fields.Lists);
    }
}

/// <summary>A saved layout with its content, for the template editor.</summary>
public sealed record TemplateBodyContent(Guid DocumentId, string BodyRef, JsonElement Layout, IReadOnlyList<string> RequiredFields, IReadOnlyList<string> OptionalFields,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ListFields);

/// <summary>Command SaveTemplateBody: a layout, checked and stored as a TEMPLATE_CONTENT document, to be named by a new template version's body_ref.</summary>
public sealed record SaveTemplateBody(JsonElement Layout) : ICommand<TemplateBodyView>;

public sealed record GetTemplateBody(Guid DocumentId) : IQuery<TemplateBodyContent>;

/// <summary>
/// A preview for a document administrator (DOC-005): a layout (given, or a saved body by its body_ref) drawn as a PDF with sample data and the tenant's
/// letterhead. Nothing is stored.
/// </summary>
/// <param name="DocumentType">The document type it is for: its heading in the default layout; POLICY_SCHEDULE when not given.</param>
/// <param name="MergeFields">The template version's merge fields, given sample values too.</param>
/// <param name="Data">Values to use instead of the samples, by field; a list as a JSON array of objects.</param>
/// <param name="Language">The template's language, which its values and page numbers print in (OQ-238 item 6); en when not given.</param>
public sealed record PreviewTemplate(string? BodyRef, JsonElement? Layout, string? DocumentType, IReadOnlyList<string>? MergeFields, JsonElement? Data,
    string? Language = null) : IQuery<DocumentContent>;

internal sealed class SaveTemplateBodyHandler(IDocumentRepository documents, IDocumentCatalogue catalogue, IDocumentStorage storage, ITenantContext tenant,
    IBusinessDate businessDate, IClock clock) : ICommandHandler<SaveTemplateBody, TemplateBodyView>
{
    public async Task<Result<TemplateBodyView>> Handle(SaveTemplateBody command, CancellationToken cancellationToken)
    {
        var layout = TemplateLayouts.Parse(command.Layout);
        if (layout.IsFailure)
        {
            return layout.Error;
        }

        if (await catalogue.Category(TemplateContent.Category, businessDate.Today, cancellationToken) is not { } category)
        {
            return Error.Validation(DocumentErrorCodes.CodeNotInForce, $"{TemplateContent.Category} is not a document category in force.");
        }

        var id = Guid.CreateVersion7();
        var stored = await storage.Put(tenant.RequireTenantId(), id, TemplateLayouts.Serialize(layout.Value), TemplateLayouts.MimeType, cancellationToken);
        documents.Add(Document.Create(id, TemplateContent.Category, category.Classification, stored, null, null, TemplateContent.BodyRefType, id, null, clock.UtcNow));
        return TemplateBodyView.Of(id, layout.Value);
    }
}

internal sealed class GetTemplateBodyHandler(TemplateContent content) : IQueryHandler<GetTemplateBody, TemplateBodyContent>
{
    public async Task<Result<TemplateBodyContent>> Handle(GetTemplateBody query, CancellationToken cancellationToken)
    {
        var layout = await content.Layout(TemplateLayouts.BodyRef(query.DocumentId), cancellationToken);
        if (layout.IsFailure)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The template body was not found.");
        }

        var view = TemplateBodyView.Of(query.DocumentId, layout.Value);
        return new TemplateBodyContent(view.DocumentId, view.BodyRef, TemplateLayouts.ToJson(layout.Value), view.RequiredFields, view.OptionalFields, view.ListFields);
    }
}

internal sealed class PreviewTemplateHandler(TemplateContent content, IDocumentRenderer renderer, IBusinessDate businessDate)
    : IQueryHandler<PreviewTemplate, DocumentContent>
{
    public async Task<Result<DocumentContent>> Handle(PreviewTemplate query, CancellationToken cancellationToken)
    {
        if ((query.BodyRef is null) == (query.Layout is null))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Give either bodyRef (a saved template body) or layout, not both.");
        }

        if (query.Data is { ValueKind: not JsonValueKind.Object })
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "data must be a JSON object of merge field values.");
        }

        var layout = query.Layout is { } inline ? TemplateLayouts.Parse(inline) : await content.Layout(query.BodyRef!, cancellationToken);
        if (layout.IsFailure)
        {
            return layout.Error;
        }

        var fields = query.MergeFields ?? [];
        var template = new TemplateDefinition("PREVIEW", 0, query.Language is { Length: 2 } language ? language.ToLowerInvariant() : "en", query.DocumentType ?? "POLICY_SCHEDULE", query.BodyRef ?? "", fields);
        var values = query.Data?.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal) ?? [];
        var plan = TemplateMerge.Plan(template, layout.Value, await content.Letterhead(businessDate.Today, cancellationToken),
            TemplateMerge.Sample(layout.Value, fields, values), TemplateMerge.SampleClauses(layout.Value));
        if (plan.IsFailure)
        {
            return plan.Error;
        }

        var rendered = await renderer.Render(plan.Value, null, cancellationToken);
        return new DocumentContent(rendered.Content, rendered.MimeType);
    }
}
