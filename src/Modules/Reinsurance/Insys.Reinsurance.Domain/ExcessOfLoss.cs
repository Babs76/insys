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
using Insys.BuildingBlocks.Domain;

namespace Insys.Reinsurance.Domain;

/// <summary>
/// REI-010: a treaty's net loss definition, its own flags (Ade's decisions record of 2 January 2027, Reinsurance slice 2). Co-insurers' shares are always
/// deducted, since the tenant cedes only its own share (OQ-229). There is no platform default (A-3): a treaty that doesn't state all three doesn't recover.
/// </summary>
public sealed record NetLossTerms(bool DeductFacultative, bool DeductSalvageAndSubrogation, bool IncludeLossAdjustmentExpenses);

/// <summary>REI-005, REI-006: one layer of an excess of loss treaty version (reinsurance.cfg_treaty_layers), its amounts in its currency.</summary>
/// <param name="AggregateLimit">What the layer pays at most over the treaty period; null when the treaty sets no annual aggregate limit.</param>
public sealed record TreatyLayer(string LayerCode, int LayerNo, decimal Retention, decimal OccurrenceLimit, decimal? AggregateLimit, decimal AggregateDeductible,
    string Currency);

/// <summary>
/// One claim of an occurrence, with the figures its net loss is calculated from: what it paid as indemnity and under expense reserve types, the salvage
/// and subrogation recovered on it (all at 100%, as General holds a claim), what facultative reinsurance recovers on it (already on the tenant's share), and
/// the tenant's own share of the policy in per cent (100 when it isn't co-insured).
/// </summary>
public sealed record OccurrenceClaim(string ClaimNumber, DateOnly LossDate, decimal Indemnity, decimal Expenses, decimal SalvageAndSubrogation, decimal Facultative,
    decimal OwnSharePct);

/// <summary>An occurrence's claims and its ultimate net loss under one treaty.</summary>
public sealed record OccurrenceLoss(string OccurrenceKey, string? EventCode, IReadOnlyList<(OccurrenceClaim Claim, decimal NetLoss)> Claims, decimal UltimateNetLoss)
{
    public DateOnly FirstLossDate => Claims.Min(c => c.Claim.LossDate);
}

/// <summary>
/// The excess of loss arithmetic (REI-005, REI-006, REI-010; OQ-231 slice 2). An occurrence is the claims sharing an event code, or one claim with none
/// (Ade's decisions record of 2 January 2027). Its ultimate net loss is the sum of its claims' net losses; each layer takes what it exceeds the layer's
/// retention by, at most the layer's limit per occurrence; over the treaty period the layer's losses are reduced by its aggregate deductible and capped at
/// its annual aggregate limit, taken in the order the occurrences happened.
/// TODO(spec): a claim's net loss is its own share of (indemnity, plus expenses when included, less salvage and subrogation when deducted), rounded to the
/// cent half away from zero, less the facultative recovery when deducted, and never below zero (OQ-243 item 3).
/// TODO(spec): the aggregate deductible and limit take the occurrences in order of their first loss date, then their key (OQ-243 item 5).
/// </summary>
public static class ExcessOfLoss
{
    public const string EventPrefix = "EVENT:";
    public const string ClaimPrefix = "CLAIM:";

    /// <summary>The occurrence a claim belongs to: its event's, or its own when it names none.</summary>
    public static string OccurrenceKey(string? eventCode, string claimNumber) =>
        string.IsNullOrWhiteSpace(eventCode) ? ClaimPrefix + claimNumber : EventPrefix + eventCode;

    /// <summary>The treaty's net loss flags and its layers, or why it can't recover: no platform default for either (A-3).</summary>
    public static Result<(NetLossTerms NetLoss, IReadOnlyList<TreatyLayer> Layers)> Terms(TreatyTerms treaty, IReadOnlyList<TreatyLayer> layers)
    {
        if (treaty.Type != TreatyTypes.ExcessOfLoss)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, $"Treaty {treaty.TreatyCode} is not an excess of loss treaty.");
        }

        if (treaty.NetLoss is not { } netLoss)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported,
                $"Treaty {treaty.TreatyCode} version {treaty.Version} doesn't state its net loss definition (deduct facultative, deduct salvage and subrogation, include loss adjustment expenses).");
        }

        if (layers.Count == 0)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, $"Treaty {treaty.TreatyCode} version {treaty.Version} has no layers in force.");
        }

        if (layers.GroupBy(l => l.LayerNo).Any(g => g.Count() > 1) || layers.Select(l => l.Currency).Distinct(StringComparer.Ordinal).Count() > 1)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported,
                $"Treaty {treaty.TreatyCode} version {treaty.Version}'s layers each have their own number, in one currency.");
        }

        return (netLoss, layers.OrderBy(l => l.LayerNo).ToList());
    }

    /// <summary>A claim's net loss under the treaty's definition (REI-010); co-insurers' shares always deducted.</summary>
    public static decimal NetLoss(OccurrenceClaim claim, NetLossTerms terms)
    {
        var gross = claim.Indemnity + (terms.IncludeLossAdjustmentExpenses ? claim.Expenses : 0m) - (terms.DeductSalvageAndSubrogation ? claim.SalvageAndSubrogation : 0m);
        var own = TreatyMath.Money(gross * claim.OwnSharePct / 100m);
        return Math.Max(own - (terms.DeductFacultative ? claim.Facultative : 0m), 0m);
    }

    /// <summary>An occurrence's claims and ultimate net loss.</summary>
    public static OccurrenceLoss Occurrence(string occurrenceKey, string? eventCode, IReadOnlyList<OccurrenceClaim> claims, NetLossTerms terms)
    {
        var net = claims.OrderBy(c => c.LossDate).ThenBy(c => c.ClaimNumber, StringComparer.Ordinal).Select(c => (c, NetLoss(c, terms))).ToList();
        return new OccurrenceLoss(occurrenceKey, eventCode, net, net.Sum(n => n.Item2));
    }

    /// <summary>What an occurrence's ultimate net loss puts into the layer: above the retention, at most the limit per occurrence (REI-005).</summary>
    public static decimal LayerLoss(decimal ultimateNetLoss, TreatyLayer layer) => Math.Min(Math.Max(ultimateNetLoss - layer.Retention, 0m), layer.OccurrenceLimit);

    /// <summary>
    /// REI-006: what each occurrence recovers from the layer, given the layer's losses in the order the occurrences happened: the running total less the
    /// aggregate deductible, at most the annual aggregate limit; each occurrence recovers what its loss adds to that.
    /// </summary>
    public static IReadOnlyList<decimal> Allocate(TreatyLayer layer, IReadOnlyList<decimal> layerLosses)
    {
        var (total, before) = (0m, 0m);
        var recoverable = new List<decimal>(layerLosses.Count);
        foreach (var loss in layerLosses)
        {
            total += loss;
            var after = Math.Max(total - layer.AggregateDeductible, 0m);
            if (layer.AggregateLimit is { } limit)
            {
                after = Math.Min(after, limit);
            }

            recoverable.Add(after - before);
            before = after;
        }

        return recoverable;
    }
}

/// <summary>
/// What Reinsurance knows of a claim's loss (reinsurance.xl_claim), from the claim modules' events only: what it paid as indemnity and under expense reserve
/// types, the salvage and subrogation recovered on it, its loss date and its event code (REI-010). Figures at 100%, as the claim module holds them.
/// </summary>
public sealed class ExcessLossClaim : AggregateRoot<Guid>
{
    private ExcessLossClaim()
    {
    }

    public string SourceDomain { get; private set; } = "";

    public Guid ClaimId { get; private set; }

    public string ClaimNumber { get; private set; } = "";

    public Guid? PolicyRef { get; private set; }

    public string? ProductCode { get; private set; }

    public DateOnly? LossDate { get; private set; }

    public string? EventCode { get; private set; }

    public string? Currency { get; private set; }

    public decimal IndemnityPaid { get; private set; }

    public decimal ExpensesPaid { get; private set; }

    public decimal SalvageRecovered { get; private set; }

    /// <summary>The claim has been paid at least once, so its policy, product and loss date are known.</summary>
    public bool Settled => PolicyRef is not null && LossDate is not null && ProductCode is not null;

    public string OccurrenceKey => ExcessOfLoss.OccurrenceKey(EventCode, ClaimNumber);

    public static ExcessLossClaim For(Guid id, string sourceDomain, Guid claimId, string claimNumber)
    {
        var claim = new ExcessLossClaim
        {
            Id = Guard.NotEmpty(id), SourceDomain = Guard.MaxLength(sourceDomain, 10), ClaimId = Guard.NotEmpty(claimId), ClaimNumber = Guard.MaxLength(claimNumber, 25),
        };
        claim.MarkChanged();
        return claim;
    }

    /// <summary>A settlement paid: indemnity, or an expense when its reserve type is of the EXPENSE category. The event code is the claim's as paid.</summary>
    public void Paid(Guid policyRef, string productCode, DateOnly lossDate, string? eventCode, decimal amount, string currency, bool expense)
    {
        (PolicyRef, ProductCode, LossDate, EventCode) = (policyRef, Guard.MaxLength(productCode, 15), lossDate, eventCode);
        Currency ??= Guard.MaxLength(currency, 3);
        if (expense)
        {
            ExpensesPaid += amount;
        }
        else
        {
            IndemnityPaid += amount;
        }

        MarkChanged();
    }

    /// <summary>The claim's event code changed in General (set, changed or cleared).</summary>
    public void EventChanged(string? eventCode)
    {
        EventCode = string.IsNullOrWhiteSpace(eventCode) ? null : Guard.MaxLength(eventCode, 15);
        MarkChanged();
    }

    /// <summary>Salvage or subrogation recovered on the claim (GEN-007).</summary>
    public void Recovered(decimal amount, string currency)
    {
        Currency ??= Guard.MaxLength(currency, 3);
        SalvageRecovered += amount;
        MarkChanged();
    }
}

/// <summary>
/// What one occurrence recovers from one layer of an excess of loss treaty version (reinsurance.layer_recovery; REI-005, REI-006, REI-009): its ultimate net
/// loss, the layer's loss, what is recoverable after the aggregate deductible and limit, and what has been identified as recoveries so far. Recalculated
/// when any of its claims' figures change (REI-010), with the basis it was calculated on (REI-002).
/// TODO(spec): when a recalculation lowers what is recoverable below what was identified, the difference is shown (<see cref="OverRecovered"/>) and
/// returned through the technical accounts of slice 4 (REI-023), not by changing a recovery (OQ-243 item 7).
/// </summary>
public sealed class LayerRecovery : AggregateRoot<Guid>
{
    private LayerRecovery()
    {
    }

    public string TreatyCode { get; private set; } = "";

    public int TreatyVersion { get; private set; }

    public string LayerCode { get; private set; } = "";

    public int LayerNo { get; private set; }

    public string OccurrenceKey { get; private set; } = "";

    public string? EventCode { get; private set; }

    public DateOnly FirstLossDate { get; private set; }

    public string Currency { get; private set; } = "";

    public decimal UltimateNetLoss { get; private set; }

    public decimal LayerLoss { get; private set; }

    public decimal Recoverable { get; private set; }

    public decimal Identified { get; private set; }

    /// <summary>The claims and figures it was calculated from, and the treaty's flags, as JSON.</summary>
    public string Basis { get; private set; } = "{}";

    public DateTimeOffset CalculatedAt { get; private set; }

    /// <summary>What is recoverable and not yet identified as a recovery.</summary>
    public decimal ToIdentify => Math.Max(Recoverable - Identified, 0m);

    /// <summary>What was identified beyond what is now recoverable, after a recalculation lowered it.</summary>
    public decimal OverRecovered => Math.Max(Identified - Recoverable, 0m);

    public static LayerRecovery Start(Guid id, string treatyCode, int treatyVersion, TreatyLayer layer, string occurrenceKey, DateOnly firstLossDate)
    {
        var recovery = new LayerRecovery
        {
            Id = Guard.NotEmpty(id), TreatyCode = Guard.MaxLength(treatyCode, 15), TreatyVersion = treatyVersion, LayerCode = Guard.MaxLength(layer.LayerCode, 120),
            LayerNo = layer.LayerNo, OccurrenceKey = Guard.MaxLength(occurrenceKey, 40), FirstLossDate = firstLossDate, Currency = layer.Currency,
        };
        recovery.MarkChanged();
        return recovery;
    }

    /// <summary>The occurrence's loss recalculated: its ultimate net loss and what it puts into the layer.</summary>
    public void Recalculate(OccurrenceLoss occurrence, decimal layerLoss, string basis, DateTimeOffset now)
    {
        if (occurrence.Claims.Count > 0)
        {
            FirstLossDate = occurrence.FirstLossDate;
        }

        (EventCode, UltimateNetLoss, LayerLoss, Basis, CalculatedAt) = (occurrence.EventCode, occurrence.UltimateNetLoss, layerLoss, basis, now);
        MarkChanged();
    }

    /// <summary>What the occurrence recovers from the layer after the aggregate deductible and limit (REI-006).</summary>
    public bool Allocate(decimal recoverable, DateTimeOffset now)
    {
        if (recoverable == Recoverable)
        {
            return false;
        }

        (Recoverable, CalculatedAt) = (recoverable, now);
        MarkChanged();
        return true;
    }

    /// <summary>What a recovery identified for the occurrence takes from the layer.</summary>
    public void Identify(decimal amount)
    {
        Identified += amount;
        MarkChanged();
    }
}

/// <summary>An excess of loss recovery's part from one layer of its occurrence (reinsurance.recovery_layer; REI-005). Never changed.</summary>
public sealed class RecoveryLayer : Entity<Guid>, ITenantScoped
{
    private RecoveryLayer()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid RecoveryId { get; private set; }

    public Guid LayerRecoveryId { get; private set; }

    public string LayerCode { get; private set; } = "";

    public int LayerNo { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    internal static RecoveryLayer For(Guid recoveryId, LayerRecovery layer, decimal amount) => new()
    {
        Id = Guid.CreateVersion7(), RecoveryId = recoveryId, LayerRecoveryId = layer.Id, LayerCode = layer.LayerCode, LayerNo = layer.LayerNo, Amount = amount,
        Currency = layer.Currency,
    };
}
