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
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Documents.Application;
using Insys.Documents.Domain.Documents;
using Insys.Documents.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;

namespace Insys.Documents.Infrastructure.Templates;

/// <summary>A template body or logo the static data names: a TEMPLATE_CONTENT document of the tenant's, read on the module's own connection.</summary>
internal static class TemplateDocuments
{
    public static Task<Document?> Find(ModuleDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.Set<Document>().AsNoTracking().SingleOrDefaultAsync(d => d.Id == id && d.CategoryCode == TemplateContent.Category && d.Status != DocumentStatus.Disposed,
            cancellationToken);
}

/// <summary>
/// A template version submitted for approval (Tier 1, SDM-003; DOC-005): a body_ref of document:{id} names a layout of the tenant's that the platform can
/// draw, and every field the layout needs is among the version's merge fields; medical and identity data (merge fields classified HIGHLY_SENSITIVE) only
/// on a document type whose category is classified for them (DOC-004). A body_ref naming no layout is a template from before layouts, drawn in the
/// default layout (OQ-238), and only its merge fields are checked.
/// </summary>
internal sealed class DocumentTemplateGuard(Application.IDocumentStorage storage) : IStaticSubmissionGuard
{
    public string Schema => "document";

    public string Table => "cfg_document_templates";

    public async Task<Result> Check(ModuleDbContext db, StaticRecord proposed, IReadOnlyList<StaticRecord> others, IReadOnlyList<StaticRecord> importLines,
        CancellationToken cancellationToken)
    {
        if (proposed is not DocumentTemplates template || template.TenantId is not { } tenantId)
        {
            return Result.Success();
        }

        IReadOnlyList<string> used = template.MergeFields;
        if (TemplateLayouts.NamesALayout(template.BodyRef))
        {
            var layout = await Layout(db, tenantId, template.BodyRef, cancellationToken);
            if (layout.IsFailure)
            {
                return layout.Error;
            }

            var fields = TemplateLayouts.FieldsOf(layout.Value);
            if (fields.Required.Except(template.MergeFields, StringComparer.Ordinal).ToList() is { Count: > 0 } undeclared)
            {
                return Error.Validation(DocumentErrorCodes.TemplateLayoutInvalid,
                    $"The layout needs {string.Join(", ", undeclared)}, which {(undeclared.Count == 1 ? "is" : "are")} not among the template's merge fields: add them, or make their blocks optional.");
            }

            used = [.. used.Concat(fields.All).Distinct(StringComparer.Ordinal)];
        }

        return await Classified(db, template, used, cancellationToken);
    }

    private async Task<Result<TemplateLayout>> Layout(ModuleDbContext db, Guid tenantId, string bodyRef, CancellationToken cancellationToken)
    {
        var document = TemplateLayouts.DocumentOf(bodyRef) is { } id ? await TemplateDocuments.Find(db, id, cancellationToken) : null;
        if (document is null || document.MimeType != TemplateLayouts.MimeType)
        {
            return Error.Validation(DocumentErrorCodes.TemplateLayoutInvalid,
                $"body_ref {bodyRef} names no template body of this tenant's: save the layout first (POST /documents/template-bodies) and use the bodyRef it returns.");
        }

        var content = await storage.Get(tenantId, document.StorageUri, cancellationToken);
        return content is null
            ? Error.Validation(DocumentErrorCodes.TemplateLayoutInvalid, $"The template body {bodyRef} can't be read.")
            : TemplateLayouts.Parse(content);
    }

    /// <summary>DOC-004, as the generator checks it: the document type's category in force from the version's start, and the dictionary's classes.</summary>
    private static async Task<Result> Classified(ModuleDbContext db, DocumentTemplates template, IReadOnlyList<string> used, CancellationToken cancellationToken)
    {
        if (used.Count == 0)
        {
            return Result.Success();
        }

        var day = template.EffectiveFrom;
        var category = await InForce<DocumentCategories>(db, day).Where(c => c.CategoryCode == template.DocumentType).OrderByDescending(c => c.TenantId != null)
            .Select(c => c.Classification).FirstOrDefaultAsync(cancellationToken);
        if (category == "HIGHLY_SENSITIVE")
        {
            return Result.Success();
        }

        var sensitive = await InForce<MergeFieldDictionary>(db, day).Where(f => used.Contains(f.FieldKey) && f.Sensitivity == "HIGHLY_SENSITIVE")
            .Select(f => f.FieldKey).Distinct().OrderBy(f => f).ToListAsync(cancellationToken);
        return sensitive.Count == 0
            ? Result.Success()
            : Error.Validation(DocumentErrorCodes.FieldNotClassified,
                $"{string.Join(", ", sensitive)} {(sensitive.Count == 1 ? "is" : "are")} medical or identity data (HIGHLY_SENSITIVE), and {template.DocumentType}'s category is classified {category ?? "nothing in force"} (DOC-004).");
    }

    private static IQueryable<T> InForce<T>(ModuleDbContext db, DateOnly day) where T : StaticRecord =>
        db.Set<T>().AsNoTracking().InForce(DocumentsStaticData.Descriptors.Single(d => d.EntityType == typeof(T)).Lifecycle, day);
}

/// <summary>The letterhead setting's logo (OQ-235 slice 1 item 2, decided by Ade on 30 December 2026: a Documents setting): a PNG or JPEG TEMPLATE_CONTENT document of the tenant's.</summary>
internal sealed class LetterheadGuard : IStaticSubmissionGuard
{
    public string Schema => "document";

    public string Table => "cfg_letterhead_settings";

    public async Task<Result> Check(ModuleDbContext db, StaticRecord proposed, IReadOnlyList<StaticRecord> others, IReadOnlyList<StaticRecord> importLines,
        CancellationToken cancellationToken)
    {
        if (proposed is not LetterheadSettings setting || setting.LogoRef is null)
        {
            return Result.Success();
        }

        var document = TemplateLayouts.DocumentOf(setting.LogoRef) is { } id ? await TemplateDocuments.Find(db, id, cancellationToken) : null;
        return document is not null && TemplateContent.LogoMimeTypes.Contains(document.MimeType)
            ? Result.Success()
            : Error.Validation(ErrorCodes.ValidationFailed,
                $"logo_ref {setting.LogoRef} names no logo of this tenant's: store a PNG or JPEG as a {TemplateContent.Category} document and use document:{{its id}}.");
    }
}

/// <summary>The letterhead's lines: at most six, each at most 120 characters, without control characters.</summary>
internal sealed class LetterheadValidator : IStaticRecordValidator
{
    public string Schema => "document";

    public string Table => "cfg_letterhead_settings";

    public string Rules =>
        "logoRef, when given, is document:{id} of a PNG or JPEG stored in the TEMPLATE_CONTENT category (checked on submission). letterheadLines: at most six lines of at most "
        + "120 characters each, printed beside the logo in a layout's header that asks for the letterhead.";

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record)
    {
        var errors = new Dictionary<string, string[]>();
        if (record is not LetterheadSettings setting)
        {
            return errors;
        }

        if (setting.LetterheadLines is { } lines && (lines.Length > 6 || lines.Any(l => l is null || l.Length > 120 || l.Any(char.IsControl))))
        {
            errors["letterheadLines"] = ["At most six lines, each at most 120 characters, without control characters."];
        }

        if (setting.LogoRef is { } logo && TemplateLayouts.DocumentOf(logo) is null)
        {
            errors["logoRef"] = ["document:{id} of a logo stored in the TEMPLATE_CONTENT category."];
        }

        return errors;
    }
}

/// <summary>A template's body_ref of document:{id} names a document well (whether it is a layout is checked on submission).</summary>
internal sealed class DocumentTemplateValidator : IStaticRecordValidator
{
    public string Schema => "document";

    public string Table => "cfg_document_templates";

    public string Rules =>
        "bodyRef is document:{id}, the bodyRef POST /documents/template-bodies returns for a saved layout; every field the layout needs is among mergeFields, "
        + "and medical or identity data (merge fields the dictionary classifies HIGHLY_SENSITIVE) only on a document type whose category is HIGHLY_SENSITIVE (DOC-004); "
        + "both checked on submission (DOCUMENT_LAYOUT_INVALID, DOCUMENT_FIELD_NOT_CLASSIFIED). Any other bodyRef is a template from before layouts, drawn in the default layout.";

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record) =>
        record is DocumentTemplates template && TemplateLayouts.NamesALayout(template.BodyRef) && TemplateLayouts.DocumentOf(template.BodyRef) is null
            ? new Dictionary<string, string[]> { ["bodyRef"] = ["document:{id}, with the id of a saved template body."] }
            : new Dictionary<string, string[]>();
}
