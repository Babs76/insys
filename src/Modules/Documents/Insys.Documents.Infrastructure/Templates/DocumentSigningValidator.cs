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
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Documents.Application;
using Insys.Documents.Infrastructure.StaticData;

namespace Insys.Documents.Infrastructure.Templates;

/// <summary>
/// A document type's signing setting (DOC-005; OQ-235 slice 4, decided by Ade on 2 January 2027): the pro forma invoice is always signed (BIL-010), so its
/// row can't turn signing off.
/// </summary>
internal sealed class DocumentSigningValidator : IStaticRecordValidator
{
    public string Schema => "document";

    public string Table => "cfg_document_signing";

    public string Rules =>
        $"A type with no row in force is not signed; {DocumentSigningRules.ProFormaInvoice} is always signed (BIL-010), so its signed is true. One code a document "
        + "type: a type another code's row already covers is refused when submitted. visibleSignature shows who signed it and when in the layout's SIGNATURE block; "
        + "the console offers it on.";

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record)
    {
        var errors = new Dictionary<string, string[]>();
        if (record is not DocumentSigning setting)
        {
            return errors;
        }

        if (setting.DocumentType == DocumentSigningRules.ProFormaInvoice && !setting.Signed)
        {
            errors["signed"] = ["The pro forma invoice is always signed (BIL-010)."];
        }

        return errors;
    }
}

/// <summary>One code a document type (DOC-005): a setting for a type that another code's row in force already covers is refused, so a type has one setting.</summary>
internal sealed class DocumentSigningSetGuard : IStaticSetGuard
{
    public string Schema => "document";

    public string Table => "cfg_document_signing";

    public Result Check(StaticRecord proposed, IReadOnlyList<StaticRecord> others) =>
        proposed is DocumentSigning setting && others.OfType<DocumentSigning>().FirstOrDefault(o => o.DocumentType == setting.DocumentType && o.Code != setting.Code) is { } other
            ? Error.Validation(ErrorCodes.ValidationFailed, $"Document type {setting.DocumentType} already has a signing setting, {other.Code}; change that one instead.")
            : Result.Success();
}
