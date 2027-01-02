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
/// <param name="Reinstatements">REI-008: the layer's reinstatement terms; null until the tenant states them (A-3), and the layer then can't recover.</param>
/// <param name="PremiumTerms">REI-011, REI-012: the layer's minimum and deposit premium; null until the tenant states them whole (A-3).</param>
public sealed record TreatyLayer(string LayerCode, int LayerNo, decimal Retention, decimal OccurrenceLimit, decimal? AggregateLimit, decimal AggregateDeductible,
    string Currency, ReinstatementTerms? Reinstatements = null, LayerPremiumTerms? PremiumTerms = null);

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

        // REI-008 (OQ-231 slice 3): every layer states its reinstatement terms; no platform default (A-3).
        if (layers.FirstOrDefault(l => l.Reinstatements is null) is { } unstated)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported,
                $"Treaty {treaty.TreatyCode} version {treaty.Version}'s layer {unstated.LayerNo} doesn't state its reinstatement terms.");
        }

        // REI-007: a stability clause names its index and its franchise together.
        if (treaty.IndexationProblem is { } indexation)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, $"Treaty {treaty.TreatyCode} version {treaty.Version}: {indexation}");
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
        var capacity = Capacity(layer);
        foreach (var loss in layerLosses)
        {
            total += loss;
            var after = Math.Max(total - layer.AggregateDeductible, 0m);
            if (capacity is { } limit)
            {
                after = Math.Min(after, limit);
            }

            recoverable.Add(after - before);
            before = after;
        }

        return recoverable;
    }

    /// <summary>
    /// REI-008, REI-009: the layer's cover over the treaty period: its limit per occurrence, and once more for each reinstatement; null when reinstatements
    /// are unlimited (or not stated).
    /// </summary>
    public static decimal? Cover(TreatyLayer layer) =>
        layer.Reinstatements is { Count: { } count } ? layer.OccurrenceLimit * (1 + count) : null;

    /// <summary>REI-006, REI-009: the most the layer pays over the treaty period: its cover with reinstatements, at most its annual aggregate limit; null for neither.</summary>
    public static decimal? Capacity(TreatyLayer layer) =>
        (Cover(layer), layer.AggregateLimit) switch
        {
            ({ } cover, { } aggregate) => Math.Min(cover, aggregate),
            ({ } cover, null) => cover,
            (null, { } aggregate) => aggregate,
            _ => null,
        };

    /// <summary>
    /// REI-007 (Ade's decisions record of 2 January 2027, Reinsurance slice 3): the stability clause. When the index has moved from its value on the base
    /// date by more than the treaty's franchise, in either direction, the layer's retention and limit per occurrence are multiplied by the ratio of the index
    /// at the settlement date to the index at the base date, each rounded to the cent half away from zero; within the franchise they stay as stated.
    /// TODO(spec): the base date is the first day of the treaty period and the settlement date the date the occurrence was last paid; the aggregate limit
    /// and deductible aren't indexed; the move is measured as |ratio - 1| × 100 against the franchise, strictly beyond it (OQ-248 items 9 and 10).
    /// </summary>
    public static TreatyLayer Indexed(TreatyLayer layer, IndexationRatio? ratio) =>
        ratio is { Applies: true, Ratio: var r }
            ? layer with { Retention = TreatyMath.Money(layer.Retention * r), OccurrenceLimit = TreatyMath.Money(layer.OccurrenceLimit * r) }
            : layer;
}

/// <summary>REI-007: a treaty's stability clause: the index it follows and how far the index may move before the layers are adjusted.</summary>
public sealed record TreatyIndexation(string IndexCode, decimal FranchisePct);

/// <summary>REI-007: the index at the base and settlement dates, their ratio, and whether it moved beyond the franchise.</summary>
public sealed record IndexationRatio(string IndexCode, DateOnly BaseDate, decimal BaseValue, DateOnly SettlementDate, decimal SettlementValue, decimal FranchisePct)
{
    public decimal Ratio => SettlementValue / BaseValue;

    public bool Applies => Math.Abs(Ratio - 1m) * 100m > FranchisePct;
}

/// <summary>
/// REI-008 (Ade's decisions record of 2 January 2027, Reinsurance slice 3): a layer's reinstatement terms: how many times its cover is reinstated
/// (<paramref name="Count"/>, null for unlimited), the rate of each reinstatement in per cent of the layer's premium, in order (for unlimited
/// reinstatements the last rate applies to every later one), and whether reinstatement premium is also pro rata as to time. Pro rata as to amount always
/// applies. <paramref name="LayerPremium"/> is the layer's premium for the treaty period; null only when the layer has no reinstatement.
/// TODO(spec): the layer's premium is a new field on the layer, as stated, until minimum and deposit premium and its adjustment (REI-011, REI-012)
/// come with slice 4 (OQ-248 item 7).
/// </summary>
public sealed record ReinstatementTerms(int? Count, IReadOnlyList<decimal> RatesPct, bool ProRataTime, decimal? LayerPremium)
{
    public bool Unlimited => Count is null;

    /// <summary>The rate of the reinstatement numbered <paramref name="reinstatementNo"/> (from 1).</summary>
    public decimal RateOf(int reinstatementNo) => RatesPct[Math.Min(reinstatementNo, RatesPct.Count) - 1];

    /// <summary>
    /// The terms as stated on a layer, or why they can't be applied: no platform default (A-3). A layer with no reinstatement (0, not unlimited) needs no
    /// rate, time flag or premium.
    /// </summary>
    public static Result<ReinstatementTerms> From(int? count, bool? unlimited, IReadOnlyList<decimal>? rates, bool? proRataTime, decimal? premium)
    {
        if (Problem(count, unlimited, rates, proRataTime, premium) is { } problem)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, problem);
        }

        return count == 0 && unlimited == false
            ? new ReinstatementTerms(0, [], proRataTime ?? false, premium)
            : new ReinstatementTerms(unlimited == true ? null : count, rates!, proRataTime!.Value, premium);
    }

    /// <summary>What is wrong with a layer's reinstatement terms as stated, or null.</summary>
    public static string? Problem(int? count, bool? unlimited, IReadOnlyList<decimal>? rates, bool? proRataTime, decimal? premium)
    {
        switch (unlimited)
        {
            case null:
                return "reinstatementsUnlimited is stated (true or false).";
            case true when count is not null:
                return "reinstatements is empty when reinstatementsUnlimited is true.";
            case false when count is null:
                return "reinstatements states the number of reinstatements when they aren't unlimited.";
        }

        if (count is < 0 or > 100)
        {
            return "reinstatements is between 0 and 100.";
        }

        if (count == 0)
        {
            return rates is { Count: > 0 } ? "reinstatementRates is empty when there is no reinstatement." : null;
        }

        if (rates is null || (unlimited == true ? rates.Count == 0 : rates.Count != count))
        {
            return unlimited == true
                ? "reinstatementRates gives at least one rate; the last applies to every later reinstatement."
                : "reinstatementRates gives one rate per reinstatement, in order.";
        }

        if (rates.Any(r => r < 0 || r > 1000 || decimal.Round(r, 4) != r))
        {
            return "each reinstatement rate is a percentage of the layer's premium, from 0 to 1000, to four decimals at most.";
        }

        if (proRataTime is null)
        {
            return "reinstatementProRataTime is stated (true or false) when the layer has reinstatements.";
        }

        return premium is null or < 0 ? "premium (the layer's premium, at least 0) is stated when the layer has reinstatements." : null;
    }
}

/// <summary>REI-008: the premium due for one reinstatement a recovery uses: the amount of cover reinstated, the rate, the time factor's days and the premium.</summary>
public sealed record ReinstatementLine(int ReinstatementNo, decimal AmountReinstated, decimal RatePct, int DaysRemaining, int DaysInPeriod, decimal Premium);

/// <summary>
/// REI-008: the reinstatement premium a recovery's use of a layer's cover makes due. The layer's cover used so far over the treaty period (every
/// occurrence's identified recoveries) decides which reinstatement each amount is in: the first limit's worth of use is reinstated by the first
/// reinstatement, the next by the second, and so on up to the number; use beyond the last reinstatement isn't reinstated. Each part is premium × its own
/// rate × the part over the limit per occurrence (pro rata as to amount) and, when the layer says so, × the days from the loss date to the period's end
/// over the period's days (pro rata as to time), rounded to the cent half away from zero.
/// TODO(spec): the limit is the one stated, not indexed; both days count inclusively; the loss date is the occurrence's first (OQ-248 items 3 to 5).
/// </summary>
public static class Reinstatements
{
    public static IReadOnlyList<ReinstatementLine> Premium(TreatyLayer layer, ReinstatementTerms terms, decimal usedBefore, decimal amount, DateOnly lossDate,
        DateOnly periodFrom, DateOnly periodTo)
    {
        var lines = new List<ReinstatementLine>();
        var limit = layer.OccurrenceLimit;
        if (amount <= 0 || limit <= 0 || terms.Count == 0)
        {
            return lines;
        }

        var reinstatable = terms.Count is { } count ? limit * count : decimal.MaxValue;
        var (from, to) = (Math.Min(usedBefore, reinstatable), Math.Min(usedBefore + amount, reinstatable));
        var daysInPeriod = periodTo.DayNumber - periodFrom.DayNumber + 1;
        var daysRemaining = Math.Clamp(periodTo.DayNumber - lossDate.DayNumber + 1, 0, daysInPeriod);
        var premium = terms.LayerPremium ?? 0m;
        while (from < to)
        {
            var number = (int)decimal.Floor(from / limit) + 1;
            var part = Math.Min(to, limit * number) - from;
            var rate = terms.RateOf(number);
            var due = premium * rate / 100m * (part / limit);
            if (terms.ProRataTime)
            {
                due = due * daysRemaining / daysInPeriod;
            }

            lines.Add(new ReinstatementLine(number, part, rate, daysRemaining, daysInPeriod, TreatyMath.Money(due)));
            from += part;
        }

        return lines;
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

    /// <summary>REI-007: the date the claim was last paid (the stability clause's settlement date); null for a claim last paid before V0183.</summary>
    public DateOnly? LastPaidOn { get; private set; }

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
    public void Paid(Guid policyRef, string productCode, DateOnly lossDate, string? eventCode, decimal amount, string currency, bool expense, DateOnly paidOn)
    {
        (PolicyRef, ProductCode, LossDate, EventCode) = (policyRef, Guard.MaxLength(productCode, 15), lossDate, eventCode);
        LastPaidOn = LastPaidOn is { } last && last > paidOn ? last : paidOn;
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

        var before = OverRecovered;
        (Recoverable, CalculatedAt) = (recoverable, now);
        MarkChanged();

        // OQ-231 slice 4 (OQ-243 item 7): a change in what is over-recovered is returned, or recovered again, through the technical accounts.
        if (OverRecovered != before)
        {
            Raise(new LayerOverRecoveryChanged(Id, TreatyCode, TreatyVersion, LayerCode, LayerNo, OccurrenceKey, OverRecovered - before, OverRecovered, Currency, now));
        }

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

/// <summary>
/// REI-008: the reinstatement premium due for one reinstatement an excess of loss recovery uses (reinsurance.reinstatement_premium). Never changed: the
/// technical accounts of slice 4 bill it (REI-011, REI-023).
/// </summary>
public sealed class ReinstatementPremium : Entity<Guid>, ITenantScoped
{
    private ReinstatementPremium()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid RecoveryId { get; private set; }

    public Guid LayerRecoveryId { get; private set; }

    public string TreatyCode { get; private set; } = "";

    public int TreatyVersion { get; private set; }

    public string LayerCode { get; private set; } = "";

    public int LayerNo { get; private set; }

    public string OccurrenceKey { get; private set; } = "";

    public int ReinstatementNo { get; private set; }

    public decimal AmountReinstated { get; private set; }

    public decimal OccurrenceLimit { get; private set; }

    public decimal RatePct { get; private set; }

    public decimal LayerPremium { get; private set; }

    public bool ProRataTime { get; private set; }

    public DateOnly LossDate { get; private set; }

    public int DaysRemaining { get; private set; }

    public int DaysInPeriod { get; private set; }

    public decimal Premium { get; private set; }

    public string Currency { get; private set; } = "";

    internal static ReinstatementPremium For(Guid recoveryId, LayerRecovery layer, TreatyLayer terms, ReinstatementLine line) => new()
    {
        Id = Guid.CreateVersion7(), RecoveryId = recoveryId, LayerRecoveryId = layer.Id, TreatyCode = layer.TreatyCode, TreatyVersion = layer.TreatyVersion,
        LayerCode = layer.LayerCode, LayerNo = layer.LayerNo, OccurrenceKey = layer.OccurrenceKey, ReinstatementNo = line.ReinstatementNo,
        AmountReinstated = line.AmountReinstated, OccurrenceLimit = terms.OccurrenceLimit, RatePct = line.RatePct, LayerPremium = terms.Reinstatements!.LayerPremium ?? 0m,
        ProRataTime = terms.Reinstatements.ProRataTime, LossDate = layer.FirstLossDate, DaysRemaining = line.DaysRemaining, DaysInPeriod = line.DaysInPeriod,
        Premium = line.Premium, Currency = layer.Currency,
    };
}

/// <summary>REI-008: reinstatement premium became due when a recovery used a layer's cover; for the technical accounts of slice 4 to bill (REI-011, REI-023).</summary>
public sealed record ReinstatementPremiumDue(Guid RecoveryId, string ClaimNumber, string TreatyCode, int TreatyVersion, string OccurrenceKey, decimal Premium,
    string Currency, IReadOnlyList<ReinstatementPremiumDueLine> Lines, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>One reinstatement's premium in <see cref="ReinstatementPremiumDue"/>.</summary>
public sealed record ReinstatementPremiumDueLine(string LayerCode, int LayerNo, int ReinstatementNo, decimal AmountReinstated, decimal RatePct, decimal Premium);
