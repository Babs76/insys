/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Workflow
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
using Insys.BuildingBlocks.Application.Localisation;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;

namespace Insys.Workflow.Application;

/// <summary>An approval type's code and its name in the request's language (BR-138).</summary>
public sealed record ApprovalTypeName([property: BuildingBlocks.Contracts.Approvals.ApprovalTypeField] string Code, string Label);

/// <summary>Every approval type INSYS raises, named in the request's language (BR-138), in code order.</summary>
public sealed record ListApprovalTypes : IQuery<IReadOnlyList<ApprovalTypeName>>;

/// <summary>
/// The names of the approval types (BR-138): English here, in code; other languages from i18n/ beside this file (draft-ai until reviewed; docs/i18n/README.md). A type with no name in
/// a language falls back along the request's chain to English, and a type with no English name shows its code (a test keeps every declared type named).
/// </summary>
public static class ApprovalTypeNames
{
    public static readonly IReadOnlyDictionary<string, string> English = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["BANK_ACCOUNT_VERIFICATION"] = "Bank account verification",
        ["CASE_REDRESS"] = "Case redress",
        ["CLAIM_PAYMENT"] = "Claim payment",
        ["CLAIM_REOPEN"] = "Reopening of a claim",
        ["CLAIM_SETTLEMENT"] = "Claim settlement",
        ["COMMISSION_CLAWBACK_INVOICE"] = "Commission clawback invoice",
        ["COMMISSION_STATEMENT"] = "Commission statement",
        ["CREDIT_NOTE"] = "Credit note",
        ["DEAD_LETTER_DISCARD"] = "Discard of an undelivered message",
        ["DISCLOSURE_SETTING_CHANGE"] = "Disclosure setting change",
        ["DUE_DILIGENCE_ENHANCED"] = "Enhanced due diligence",
        ["DUE_DILIGENCE_RISK_OVERRIDE"] = "Due diligence risk override",
        ["DUE_DILIGENCE_UNBLOCK"] = "Due diligence unblock",
        ["ENDORSEMENT"] = "Endorsement",
        ["EXTERNAL_SUBJECT_LINK"] = "Portal user link",
        ["GENERAL_NON_RENEWAL"] = "Non-renewal of a policy",
        ["LEGAL_HOLD_RELEASE"] = "Legal hold release",
        ["LIFE_CLAIM"] = "Life claim",
        ["LIFE_UNDERWRITING"] = "Life underwriting decision",
        ["PARTY_MATCH_RESOLUTION"] = "Duplicate party decision",
        ["PAYMENT_REVERSAL"] = "Payment reversal",
        ["PAYOUT_RELEASE"] = "Payout release",
        ["PAYOUT_RETRY"] = "Payout retry",
        ["PERIOD_REOPEN"] = "Reopening of an accounting period",
        ["PRIVILEGED_ROLE"] = "Privileged role assignment",
        ["PRODUCT_PUBLICATION"] = "Product publication",
        ["PROVIDER_CREDIT_NOTE"] = "Provider credit note",
        ["PROVIDER_PAYMENT_RUN"] = "Provider payment run",
        ["PROVIDER_RECOVERY_FINDING"] = "Provider recovery finding",
        ["PROVIDER_RECOVERY_WRITE_OFF"] = "Provider recovery write-off",
        ["REFUND"] = "Refund",
        ["STATIC_DATA_T1"] = "Configuration change (tier 1)",
        ["STATIC_DATA_T2"] = "Configuration change (tier 2)",
        ["TENANT_ADMINISTRATOR"] = "Tenant administrator",
        ["UNKNOWN_PAYMENT_RESOLUTION"] = "Unidentified payment resolution",
    };

    /// <summary>The names in each other language, keyed by language then code, as the embedded translation files have them.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, (string En, string Text)>> Translations = Load();

    public static string Label(string code, IReadOnlyList<string> languages)
    {
        foreach (var language in languages)
        {
            if (language == "en")
            {
                break;
            }

            if (Translations.TryGetValue(language, out var names) && names.TryGetValue(code, out var name) && !string.IsNullOrEmpty(name.Text))
            {
                return name.Text;
            }
        }

        return English.GetValueOrDefault(code) ?? code;
    }

    private static Dictionary<string, IReadOnlyDictionary<string, (string, string)>> Load()
    {
        var all = new Dictionary<string, IReadOnlyDictionary<string, (string, string)>>(StringComparer.Ordinal);
        var assembly = typeof(ApprovalTypeNames).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.StartsWith("i18n/", StringComparison.Ordinal) && n.EndsWith("/approval-types.json", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var file = JsonDocument.Parse(stream);
            var language = file.RootElement.GetProperty("language").GetString()!;
            all[language] = file.RootElement.GetProperty("entries").EnumerateObject()
                .ToDictionary(e => e.Name, e => (e.Value.GetProperty("en").GetString() ?? "", e.Value.GetProperty(language).GetString() ?? ""), StringComparer.Ordinal);
        }

        return all;
    }
}

internal sealed class ListApprovalTypesHandler(RequestLanguage language) : IQueryHandler<ListApprovalTypes, IReadOnlyList<ApprovalTypeName>>
{
    public Task<Result<IReadOnlyList<ApprovalTypeName>>> Handle(ListApprovalTypes query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success<IReadOnlyList<ApprovalTypeName>>(
            BuildingBlocks.Contracts.Approvals.ApprovalKinds.ApprovalTypes.Select(t => new ApprovalTypeName(t, ApprovalTypeNames.Label(t, language.Chain))).ToList()));
}
