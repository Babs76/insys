/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Integration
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
namespace Insys.Integration.Contracts;

/// <summary>The display points OQ-157 makes mandatory. A claim decision has no step for the member to acknowledge, so its copy goes by the existing notices and nothing is gated.</summary>
public static class DisclosurePoints
{
    public const string Quote = "QUOTE";
    public const string Inception = "ISSUE";
    public const string Renewal = "RENEWAL";
    public const string ClaimDecision = "CLAIM";
}

/// <summary>
/// Public query interface (F060): which disclosures in force at a display point the party hasn't acknowledged, for this business record if one is named. With no text in force at the point, none:
/// the tenant hasn't adopted it, and the step runs as before. Each is named with the jurisdiction, language and text version to open (DE-039), by notice type then jurisdiction.
/// </summary>
public interface IDisclosureGate
{
    Task<IReadOnlyList<BuildingBlocks.Contracts.DisclosureNotice>> Outstanding(Guid tenantId, Guid partyId, string displayPoint, string? businessRefType, Guid? businessRefId, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>
/// Public query interface (DE-039, OQ-201; Ade, 26 November 2026): the party a business record that a broker's disclosure acknowledgement names is for, so
/// Integration can check it belongs to the client it is recorded for. Each module that owns a reference type the disclosure gate names answers for its own
/// (General: GENERAL_QUOTE, GENERAL_RENEWAL; Life: LIFE_PROPOSAL), on its own role; a type no module answers for is refused. The party is as the record names it:
/// Integration follows Party's merges (a party merged into the client counts as the client's; Ade, 26 November 2026).
/// </summary>
public interface IDisclosureRecordParties
{
    /// <summary>The business reference types this module answers for.</summary>
    IReadOnlyCollection<string> BusinessRefTypes { get; }

    /// <summary>The party the record names (a quote's proposer, a renewal's policyholder, a proposal's applicant); null when the record isn't found.</summary>
    Task<Guid?> PartyOf(Guid tenantId, string businessRefType, Guid businessRefId, CancellationToken cancellationToken);
}
