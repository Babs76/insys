/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Distribution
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

namespace Insys.Distribution.Api;

/// <summary>
/// The Distribution module's functions (ADR-026): each screen with the read operations it covers, each action with its
/// operation, by endpoint name, in the sub-domains of docs/specs/INSYS_NAVIGATION.md. Portal screens are declared once
/// per portal. The function catalogue is generated from these.
/// </summary>
internal static class DistributionFunctions
{
    public static readonly IReadOnlyList<FunctionDeclaration> All =
    [
        .. new FunctionMap([Audiences.Staff], null)
        .Screen("COMMISSION_ENTITLEMENTS", "COMMISSION", "Entitlements", "distribution/entitlements", "DistributionListEntitlements", "DistributionGetEntitlement", "DistributionListCommissionRecoveries")
        .Action("DISTRIBUTION_CLAW_BACK", "COMMISSION_ENTITLEMENTS", "DistributionClawBack")
        .Screen("INTERMEDIARIES", "INTERMEDIARIES", "Brokers", "distribution/intermediaries", "DistributionCheckIntermediary")
        .Screen("COMMISSION_STATEMENTS", "COMMISSION", "Statements (second person)", "distribution/statements", "DistributionListStatements", "DistributionGetStatement")
        .Action("DISTRIBUTION_PREPARE_STATEMENT", "COMMISSION_STATEMENTS", "DistributionPrepareStatement")
        .Action("DISTRIBUTION_RETRY_STATEMENT_PAYOUT", "COMMISSION_STATEMENTS", "DistributionRetryStatementPayout")
        .Action("DISTRIBUTION_INVOICE_STATEMENT_CLAWBACK", "COMMISSION_STATEMENTS", "DistributionInvoiceStatementClawback")
        .Job("DISTRIBUTION_EVENT_PROCESSING", "COMMISSION", "Background processing")
            .Functions,
        .. new FunctionMap([Audiences.Broker], Features.BrokerPortal)
        .Screen("BROKER_PORTAL_DISTRIBUTION_STATEMENTS", "BROKER_PORTAL", "Commission statements", "portal/distribution/statements", "PortalDistributionListStatements", "PortalDistributionGetStatement")
            .Functions,
    ];
}
