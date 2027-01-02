/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Reinsurance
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
using Insys.BuildingBlocks.Api.Functions;

namespace Insys.Reinsurance.Api;

/// <summary>
/// The Reinsurance module's functions (ADR-026): each screen with the read operations it covers, each action with its
/// operation, by endpoint name, in the sub-domains of docs/specs/INSYS_NAVIGATION.md. Portal screens are declared once
/// per portal. The function catalogue is generated from these.
/// </summary>
internal static class ReinsuranceFunctions
{
    public static readonly IReadOnlyList<FunctionDeclaration> All =
    [
        .. new FunctionMap([Audiences.Staff], Features.Reinsurance)
        .Screen("REINSURANCE_BORDEREAUX", "REINSURANCE", "Bordereaux", "reinsurance/bordereaux", "ReinsuranceListBordereaux", "ReinsuranceGetBordereau",
            "ReinsuranceGetBordereauContent")
        .Action("REINSURANCE_PREPARE_BORDEREAU", "REINSURANCE_BORDEREAUX", "ReinsurancePrepareBordereau")
        .Action("REINSURANCE_SEND_BORDEREAU", "REINSURANCE_BORDEREAUX", "ReinsuranceSendBordereau")
        .Action("REINSURANCE_AGREE_BORDEREAU", "REINSURANCE_BORDEREAUX", "ReinsuranceAgreeBordereau")
        .Screen("REINSURANCE_CESSIONS", "REINSURANCE", "Cessions", "reinsurance/cessions", "ReinsuranceListCessions", "ReinsuranceGetCession")
        .Screen("REINSURANCE_RECOVERIES", "REINSURANCE", "Recoveries", "reinsurance/recoveries", "ReinsuranceListRecoveries", "ReinsuranceGetRecovery")
        .Action("REINSURANCE_BILL_RECOVERY", "REINSURANCE_RECOVERIES", "ReinsuranceBillRecovery")
        .Action("REINSURANCE_SETTLE_RECOVERY", "REINSURANCE_RECOVERIES", "ReinsuranceSettleRecovery")
        .Screen("REINSURANCE_LAYERS", "REINSURANCE", "Excess of loss layers", "reinsurance/layers", "ReinsuranceListLayerRecoveries", "ReinsuranceGetTreatyLayers")
        .Screen("REINSURANCE_TECHNICAL_ACCOUNTS", "REINSURANCE", "Technical accounts", "reinsurance/technical-accounts", "ReinsuranceListTechnicalAccounts",
            "ReinsuranceGetTechnicalAccount", "ReinsuranceListTechnicalAccountLines", "ReinsuranceGetSubjectPremium", "ReinsuranceGetLayerPremiums")
        .Action("REINSURANCE_CLOSE_TECHNICAL_ACCOUNT", "REINSURANCE_TECHNICAL_ACCOUNTS", "ReinsuranceCloseTechnicalAccount")
        .Action("REINSURANCE_DECIDE_TECHNICAL_ACCOUNT", "REINSURANCE_TECHNICAL_ACCOUNTS", "ReinsuranceDecideTechnicalAccount")
        .Action("REINSURANCE_REVERSE_TECHNICAL_ACCOUNT", "REINSURANCE_TECHNICAL_ACCOUNTS", "ReinsuranceReverseTechnicalAccount")
        .Action("REINSURANCE_CHARGE_DEPOSIT_PREMIUM", "REINSURANCE_TECHNICAL_ACCOUNTS", "ReinsuranceChargeDepositPremium")
        .Action("REINSURANCE_ADJUST_LAYER_PREMIUM", "REINSURANCE_TECHNICAL_ACCOUNTS", "ReinsuranceAdjustLayerPremium")
        .Job("REINSURANCE_EVENT_PROCESSING", "REINSURANCE", "Background processing")
            .Functions,
    ];
}
