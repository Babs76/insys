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

    /// <summary>REI-016 (OQ-231 slice 4): technical accounts, their lines, subject premium and layers' premium.</summary>
    public const string AccountRead = "ri_account.read";

    /// <summary>Request an account's close or reversal; charge deposit premium and the adjustment.</summary>
    public const string AccountCreate = "ri_account.create";

    /// <summary>Decide a close or reversal another person requested (SRS-002).</summary>
    public const string AccountApprove = "ri_account.approve";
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
/// Recorded in reinsurance.reinstatement_premium; the technical accounts (OQ-231 slice 4) bill it to the participants by their shares and post it when the account is closed (REI-023).
/// </summary>
[IntegrationEvent("reinsurance.ReinstatementPremiumDue")]
public sealed record ReinstatementPremiumDue(Guid RecoveryId, string ClaimNumber, string TreatyCode, int TreatyVersion, string OccurrenceKey, decimal Premium,
    string Currency, IReadOnlyList<ReinstatementPremiumLine> Lines) : IIntegrationEvent;

/// <summary>One reinstatement's premium: the amount of cover reinstated, at its rate in per cent of the layer's premium.</summary>
public sealed record ReinstatementPremiumLine(string LayerCode, int LayerNo, int ReinstatementNo, decimal AmountReinstated, decimal RatePct, decimal Premium);

[IntegrationEvent("reinsurance.BordereauSent")]
public sealed record BordereauSent(Guid BordereauId, string TreatyCode, string PeriodCode, int RowCount, string? PartnerRef) : IIntegrationEvent;

/// <summary>
/// REI-016, REI-023 (OQ-231 slice 4): the totals of a technical account by kind of line, each signed from the participant's side (above 0 is due to the
/// reinsurer, below 0 due from it); they sum to the balance. Ceded premium and recoveries were posted by Finance when ceded and billed
/// (PREMIUM_CEDED, RI_RECOVERABLE); the others are posted when the note is issued.
/// </summary>
public sealed record TechnicalAccountTotals(decimal CededPremium, decimal DepositPremium, decimal AdjustmentPremium, decimal ReinstatementPremium,
    decimal Recoveries, decimal RecoveriesReturned, decimal Balance);

/// <summary>
/// REI-016, REI-023: a second person closed a treaty's technical account with one participant into its debit note (the participant owes the tenant) or
/// credit note (the tenant owes the participant). Finance posts what wasn't posted before through versioned posting rules.
/// </summary>
[IntegrationEvent("reinsurance.TechnicalAccountClosed")]
public sealed record TechnicalAccountClosed(Guid AccountId, string NoteNumber, string NoteKind, string TreatyCode, string Reinsurer, string PeriodCode,
    DateOnly NoteDate, string Currency, TechnicalAccountTotals Totals) : IIntegrationEvent;

/// <summary>FIN-003: a second person approved a closed account's reversal, by a note of the other kind. Finance reverses the account's journals.</summary>
[IntegrationEvent("reinsurance.TechnicalAccountReversed")]
public sealed record TechnicalAccountReversed(Guid AccountId, string NoteNumber, string ReversalNoteNumber, string TreatyCode, string Reinsurer, string PeriodCode,
    DateOnly ReversedOn, string Currency, TechnicalAccountTotals Totals) : IIntegrationEvent;

/// <summary>
/// OQ-243 item 7: a recalculation changed what an occurrence has over-recovered from a layer (identified beyond what is now recoverable) by
/// <paramref name="Change"/>. Reinsurance returns it to the participants through their technical accounts (below 0: recovered again).
/// </summary>
[IntegrationEvent("reinsurance.LayerOverRecoveryChanged")]
public sealed record LayerOverRecoveryChanged(Guid LayerRecoveryId, string TreatyCode, int TreatyVersion, string LayerCode, int LayerNo, string OccurrenceKey,
    decimal Change, decimal OverRecovered, string Currency) : IIntegrationEvent;
