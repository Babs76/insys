/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Assist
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
using Insys.Assist.Contracts;
using Insys.BuildingBlocks.Api.Functions;

namespace Insys.Assist.Api;

/// <summary>
/// AI Assist's ten functions (SRS §3, addendum §5 and §5.3): off by default, and eight in no role template. Five need the AI_ASSIST feature, except the
/// wizard's, whose pack-only path needs only its function (AIA-090), the three overlay functions, which use no model, and ASSIST_PRODUCT_DRAFT_PROVENANCE
/// (AIA-020), the approver's read of a drafted version's provenance, which stays readable when AI Assist is later switched off. That one is an action under
/// Product Factory's PRODUCTS screen, in the product manager's, compliance officer's and auditor's templates (Ade, 19 November 2026); and
/// ASSIST_PRODUCT_DRAFT_REVIEW, the configurator's read of a run and decisions on it, also under PRODUCTS with no feature, in the product manager's template
/// (OQ-190, Ade, 19 November 2026). Starting a run stays under ASSIST_PRODUCT_DRAFT_RUN and the feature.
/// <list type="bullet">
/// <item>ASSIST_OVERLAY_MANAGE (platform, privileged): load a pack version and record the partner's review. It never approves (Ade, 15 November).</item>
/// <item>ASSIST_OVERLAY_APPROVE (platform, privileged): the named lead's approval of a version for every tenant.</item>
/// <item>ASSIST_OVERLAY_APPROVE_TENANT (staff, privileged): the fallback, a tenant's compliance officer approving its own version (D-19).</item>
/// </list>
/// Whoever loaded or reviewed a version can't approve it, whatever functions they hold. A tenant loads its own fallback version under ASSIST_TENANT_SETUP_RUN,
/// while it is onboarding only.
/// </summary>
internal static class AssistFunctions
{
    public static readonly IReadOnlyList<FunctionDeclaration> All =
    [
        new FunctionDeclaration("ASSIST_SETTINGS_MANAGE", FunctionKind.Screen, "AI_ASSIST", "Settings", null, [Audiences.Staff], "assist/settings", Features.AiAssist, false,
            ["AssistGetSettings", "AssistGetUsage", "AssistSetSettings"], []),
        Action("ASSIST_EXPLAIN_REFUSAL", Features.AiAssist, AssistPermissions.ExplainRefusal, ["AssistExplainRefusal"]),
        // BR-148 (4 December 2026): under Rating's RATING_CALCULATIONS screen, where a premium is read, so a rating reader granted it is offered it; with that
        // screen's sub-domain and process area. Under the settings screen, only AI Assist's settings managers were offered it.
        new FunctionDeclaration("ASSIST_EXPLAIN_PREMIUM", FunctionKind.Action, "RATING", "Premium calculation", "RATING_CALCULATIONS", [Audiences.Staff], null, Features.AiAssist, false,
            ["AssistExplainPremium"], [AssistPermissions.ExplainPremium]),
        Action("ASSIST_PRODUCT_DRAFT_RUN", Features.AiAssist, AssistPermissions.ProductDraftRun, ["AssistStartProductDraft"]),
        // Ade, 19 November 2026 (OQ-190): reading a run and deciding its values need no feature, so a review can always be finished and submission's hold
        // never blocks a version for good. Under PRODUCTS, with Product Factory's sub-domain, so it is in the product manager's template, as the configurator's.
        new FunctionDeclaration("ASSIST_PRODUCT_DRAFT_REVIEW", FunctionKind.Action, "PRODUCT_FACTORY", "Definitions & versions", "PRODUCTS", [Audiences.Staff], null,
            null, false, ["AssistListProductDrafts", "AssistGetProductDraft", "AssistDecideProductDraftItem", "AssistProductDraftSimulationCases"], [AssistPermissions.ProductDraftReview]),
        // Ade, 19 November 2026: under Product Factory's PRODUCTS screen, where the approver works, so its sub-domain and process area are that screen's; no
        // feature, so a report stays readable with AI Assist off. In the product manager's, compliance officer's and auditor's templates.
        new FunctionDeclaration("ASSIST_PRODUCT_DRAFT_PROVENANCE", FunctionKind.Action, "PRODUCT_FACTORY", "Definitions & versions", "PRODUCTS", [Audiences.Staff], null,
            null, false, ["AssistGetProductDraftProvenance"], [AssistPermissions.ProductDraftProvenanceRead]),
        Action("ASSIST_TENANT_SETUP_RUN", null, AssistPermissions.TenantSetupRun, ["AssistLoadTenantPack", "AssistListTenantPacks", "AssistGetTenantPack",
            "AssistStartTenantSetup", "AssistGetTenantSetup", "AssistAnswerTenantSetup", "AssistDecideSetupItem", "AssistCheckTenantSetup", "AssistSubmitTenantSetup", "AssistWithdrawTenantSetupSubmission",
            "AssistAttachSetupDocuments", "AssistListSetupDocuments", "AssistRemoveSetupDocument", "AssistQueueSetupAiPass", "AssistListSetupAiPasses"]),
        new FunctionDeclaration("ASSIST_OVERLAY_APPROVE", FunctionKind.Screen, "AI_ASSIST", "Overlays", null, [Audiences.Platform], "assist/overlays", null, true,
            ["AssistPlatformPacksToApprove", "AssistGetPlatformPackToApprove", "AssistApprovePlatformPack"], [AssistPermissions.OverlayApprove]),
        new FunctionDeclaration("ASSIST_OVERLAY_MANAGE", FunctionKind.Screen, "AI_ASSIST", "Overlays", null, [Audiences.Platform], "assist/overlays/manage", null, true,
            ["AssistLoadPlatformPack", "AssistReviewPlatformPack", "AssistListPlatformPacks", "AssistGetPlatformPack"], [AssistPermissions.OverlayManage]),
        new FunctionDeclaration("ASSIST_OVERLAY_APPROVE_TENANT", FunctionKind.Screen, "AI_ASSIST", "Overlays", null, [Audiences.Staff], "assist/packs/approvals", null, true,
            ["AssistTenantPacksToApprove", "AssistGetTenantPackToApprove", "AssistApproveTenantPack"], [AssistPermissions.OverlayApproveTenant]),
    ];

    private static FunctionDeclaration Action(string code, string? feature, string permission, IReadOnlyList<string>? endpoints = null) =>
        new(code, FunctionKind.Action, "AI_ASSIST", "Settings", "ASSIST_SETTINGS_MANAGE", [Audiences.Staff], null, feature, false, endpoints ?? [], [permission]);
}
