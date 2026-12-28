/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Sales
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

namespace Insys.Sales.Contracts;

public static class SalesPermissions
{
    public const string ProspectRead = "sales_prospect.read";
    public const string ProspectCreate = "sales_prospect.create";

    /// <summary>Assign or reassign a prospect to a sales officer and team (SAL-003).</summary>
    public const string ProspectAssign = "sales_prospect.assign";

    public const string OpportunityRead = "sales_opportunity.read";
    public const string OpportunityCreate = "sales_opportunity.create";

    /// <summary>Move an opportunity through the pipeline, and mark it lost (SAL-002, SAL-004).</summary>
    public const string OpportunityUpdate = "sales_opportunity.update";

    /// <summary>Assign or reassign an opportunity to a sales officer and team (SAL-003).</summary>
    public const string OpportunityAssign = "sales_opportunity.assign";
}

/// <summary>An opportunity was opened at the pipeline's first open stage (SAL-002); ownerUserId is null for a renewal's opportunity until it is assigned (SAL-005).</summary>
[IntegrationEvent("sales.OpportunityCreated")]
public sealed record OpportunityCreated(Guid OpportunityId, Guid PartyId, string ProductCode, decimal ExpectedPremium, string Currency, string StageCode, Guid? OwnerUserId,
    string? TeamCode) : IIntegrationEvent;

/// <summary>An opportunity moved to another stage of the pipeline (SAL-002); toStageKind is OPEN, QUOTATION, WON or LOST.</summary>
[IntegrationEvent("sales.OpportunityStageChanged")]
public sealed record OpportunityStageChanged(Guid OpportunityId, string FromStageCode, string ToStageCode, string ToStageKind) : IIntegrationEvent;

/// <summary>An opportunity reached a won stage: it is closed.</summary>
[IntegrationEvent("sales.OpportunityWon")]
public sealed record OpportunityWon(Guid OpportunityId, Guid PartyId, string ProductCode, decimal ExpectedPremium, string Currency, string StageCode) : IIntegrationEvent;

/// <summary>An opportunity reached a lost stage, with its lost reason (SAL-004): it is closed.</summary>
[IntegrationEvent("sales.OpportunityLost")]
public sealed record OpportunityLost(Guid OpportunityId, Guid PartyId, string ProductCode, string StageCode, string LostReasonCode) : IIntegrationEvent;
