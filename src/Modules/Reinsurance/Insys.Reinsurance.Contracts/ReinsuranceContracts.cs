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
using Insys.BuildingBlocks.Contracts;

namespace Insys.Reinsurance.Contracts;

public static class ReinsurancePermissions
{
    public const string CessionRead = "cession.read";
    public const string RecoveryRead = "ri_recovery.read";
    public const string RecoveryUpdate = "ri_recovery.update";
    public const string BordereauRead = "bordereau.read";
    public const string BordereauCreate = "bordereau.create";
    public const string BordereauUpdate = "bordereau.update";
}

/// <summary>
/// A cession was calculated (or recalculated, superseding <paramref name="SupersedesId"/>) from the arrangement and
/// configuration versions named (REI-002), for a policy (REI-001). Finance posts the ceded premium.
/// </summary>
[IntegrationEvent("reinsurance.CessionCalculated")]
public sealed record CessionCalculated(Guid CessionId, string TreatyCode, string SourceDomain, Guid PolicyRef, decimal CededSumInsured, decimal CededPremium,
    decimal PremiumChange, string Currency, DateOnly PeriodStart, DateOnly PeriodEnd, string RuleCode, int RuleVersion, Guid? SupersedesId) : IIntegrationEvent;

/// <summary>A recovery was billed to the reinsurer (REI-003). Finance posts the recoverable.</summary>
[IntegrationEvent("reinsurance.RecoveryBilled")]
public sealed record RecoveryBilled(Guid RecoveryId, string ClaimNumber, string TreatyCode, string SourceDomain, decimal Amount, string Currency, DateOnly BilledOn)
    : IIntegrationEvent;

/// <summary>A recovery was settled by the reinsurer; any difference from the recoverable stays visible for reconciliation (REI-003).</summary>
[IntegrationEvent("reinsurance.RecoverySettled")]
public sealed record RecoverySettled(Guid RecoveryId, string ClaimNumber, string TreatyCode, string SourceDomain, decimal Recoverable, decimal Amount, string Currency,
    DateOnly SettledOn) : IIntegrationEvent;

/// <summary>
/// REI-008: an excess of loss recovery used a layer's cover, and reinstatement premium is due to the reinsurers: the total and each reinstatement's line.
/// Recorded in reinsurance.reinstatement_premium, to be billed through the technical accounts of OQ-231 slice 4 (REI-011, REI-023); nothing consumes it yet.
/// </summary>
[IntegrationEvent("reinsurance.ReinstatementPremiumDue")]
public sealed record ReinstatementPremiumDue(Guid RecoveryId, string ClaimNumber, string TreatyCode, int TreatyVersion, string OccurrenceKey, decimal Premium,
    string Currency, IReadOnlyList<ReinstatementPremiumLine> Lines) : IIntegrationEvent;

/// <summary>One reinstatement's premium: the amount of cover reinstated, at its rate in per cent of the layer's premium.</summary>
public sealed record ReinstatementPremiumLine(string LayerCode, int LayerNo, int ReinstatementNo, decimal AmountReinstated, decimal RatePct, decimal Premium);

[IntegrationEvent("reinsurance.BordereauSent")]
public sealed record BordereauSent(Guid BordereauId, string TreatyCode, string PeriodCode, int RowCount, string? PartnerRef) : IIntegrationEvent;
