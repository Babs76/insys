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
using System.Globalization;
using Insys.BuildingBlocks.Domain;

namespace Insys.Reinsurance.Domain;

public static class TreatyTypes
{
    public const string QuotaShare = "QUOTA_SHARE";
    public const string Surplus = "SURPLUS";
    public const string ExcessOfLoss = "EXCESS_OF_LOSS";
    public const string StopLoss = "STOP_LOSS";

    /// <summary>Proportional treaties cede sum insured and premium; non-proportional ones only recover claims.</summary>
    public static bool IsProportional(string type) => type is QuotaShare or Surplus;
}

public static class AllocationBases
{
    public const string SumInsured = "SUM_INSURED";
    public const string Premium = "PREMIUM";
    public const string ProbableMaximumLoss = "PROBABLE_MAXIMUM_LOSS";
}

/// <summary>
/// A treaty version in force (reinsurance.cfg_treaty_definitions), with its participating reinsurers and their shares in the version's order (REI-004);
/// empty when the version's participants can't be read. <see cref="LeadReinsurer"/> is the first participant. <paramref name="NetLoss"/> is its net loss
/// definition (REI-010), null until the treaty states all three flags. <paramref name="IndexCode"/> and <paramref name="IndexFranchisePct"/> are its
/// stability clause (REI-007), both empty when it has none.
/// </summary>
public sealed record TreatyTerms(string TreatyCode, int Version, string Type, string Retention, decimal Capacity, DateOnly PeriodFrom, DateOnly PeriodTo,
    IReadOnlyList<ParticipantShare> Participants, NetLossTerms? NetLoss = null, string? IndexCode = null, decimal? IndexFranchisePct = null)
{
    public string? LeadReinsurer => Participants.Count > 0 ? Participants[0].Reinsurer : null;

    /// <summary>REI-007: the treaty's stability clause; null when it names no index (or the clause is incomplete, <see cref="IndexationProblem"/>).</summary>
    public TreatyIndexation? Indexation =>
        IndexCode is { Length: > 0 } code && IndexFranchisePct is { } franchise ? new TreatyIndexation(code, franchise) : null;

    /// <summary>REI-007: an index named without its franchise, or a franchise without its index; no platform default (A-3).</summary>
    public string? IndexationProblem =>
        (string.IsNullOrWhiteSpace(IndexCode), IndexFranchisePct is null) switch
        {
            (false, true) => "its stability clause names the index without a franchise percentage.",
            (true, false) => "its stability clause gives a franchise percentage without naming the index.",
            _ => null,
        };
}

/// <summary>A cession rule version in force (reinsurance.cfg_cession_rules): the treaty for its products.</summary>
public sealed record CessionRule(string RuleCode, int Version, string TreatyCode, IReadOnlyList<string> Products, string AllocationBasis);

/// <summary>A facultative arrangement (reinsurance.mst_facultative_arrangements) for one risk, by its reference (the policy number).</summary>
public sealed record FacultativeArrangement(string ArrangementCode, int Version, string RiskReference, string Reinsurer, decimal SharePct);

/// <summary>What a policy puts at risk: its sum insured and annual premium over its period.</summary>
public sealed record PolicyRisk(string SourceDomain, Guid PolicyRef, string PolicyNumber, string ProductCode, decimal SumInsured, decimal Premium, string Currency,
    DateOnly PeriodStart, DateOnly PeriodEnd);

public sealed record CessionCalculated(Guid CessionId, string TreatyCode, string SourceDomain, Guid PolicyRef, decimal CededSumInsured, decimal CededPremium,
    decimal PremiumChange, string Currency, DateOnly PeriodStart, DateOnly PeriodEnd, string RuleCode, int RuleVersion, Guid? SupersedesId, DateTimeOffset OccurredAt)
    : IDomainEvent;

/// <summary>
/// The treaty arithmetic (OQ-063 item 1, pending business sign-off). QUOTA_SHARE: the retention is the retained percent;
/// the ceded sum insured is the rest, at most the capacity. SURPLUS: the retention is an amount; the ceded sum insured is
/// what exceeds it, at most the capacity. The ceded premium takes the same share of the premium (SUM_INSURED and PREMIUM
/// bases alike). PROBABLE_MAXIMUM_LOSS has no data and is refused. Amounts round half away from zero to cents. EXCESS_OF_LOSS recovers per occurrence and
/// layer (<see cref="ExcessOfLoss"/>, REI-005).
/// </summary>
public static class TreatyMath
{
    public static Result<decimal> CededShare(TreatyTerms treaty, string allocationBasis, decimal sumInsured)
    {
        if (allocationBasis == AllocationBases.ProbableMaximumLoss)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, "Cession on probable maximum loss is not supported: there is no PML data (OQ-063).");
        }

        if (!decimal.TryParse(treaty.Retention.Replace("%", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal), NumberStyles.Number,
                CultureInfo.InvariantCulture, out var retention) || retention < 0)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, $"Treaty {treaty.TreatyCode}'s retention {treaty.Retention} is not a number.");
        }

        if (sumInsured <= 0)
        {
            return 0m;
        }

        decimal ceded;
        switch (treaty.Type)
        {
            case TreatyTypes.QuotaShare when retention <= 100:
                ceded = Math.Min(sumInsured * (100m - retention) / 100m, treaty.Capacity);
                break;
            case TreatyTypes.Surplus:
                ceded = Math.Min(Math.Max(sumInsured - retention, 0m), treaty.Capacity);
                break;
            default:
                return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, $"Treaty {treaty.TreatyCode} ({treaty.Type}, retention {treaty.Retention}) does not cede proportionally.");
        }

        return Math.Round(ceded / sumInsured, 6, MidpointRounding.AwayFromZero);
    }

    public static decimal Money(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}

/// <summary>
/// The Cession aggregate (reinsurance.cession): one policy's share ceded under one treaty (or facultative arrangement).
/// Immutable once written: a recalculation is a new cession superseding it (RecalculateCession). It is reproducible
/// from the treaty, rule and arrangement versions and the gross amounts it records (REI-002), and linked to its policy
/// (REI-001). REI-004: what it cedes is split across the treaty's participants (or given to the facultative arrangement's reinsurer), each part recorded
/// with it and never changed either. A cession calculated before REI-004 has no parts.
/// </summary>
public sealed class Cession : AggregateRoot<Guid>
{
    private readonly List<CessionParticipant> _participants = [];

    private Cession()
    {
    }

    /// <summary>REI-004: each participant's part, in the treaty's order (the lead first); empty for a cession calculated before REI-004.</summary>
    public IReadOnlyList<CessionParticipant> Participants => _participants;

    /// <summary>The shares the cession was split by, to split its recoveries the same way (REI-004); empty before REI-004.</summary>
    public IReadOnlyList<ParticipantShare> Shares => _participants.OrderBy(p => p.Sequence).Select(p => new ParticipantShare(p.Reinsurer, p.SharePct)).ToList();

    public string TreatyCode { get; private set; } = "";

    public int? TreatyVersion { get; private set; }

    public string? ArrangementCode { get; private set; }

    public string SourceType { get; private set; } = "";

    public Guid SourceId { get; private set; }

    public string ProductCode { get; private set; } = "";

    public DateOnly PeriodStart { get; private set; }

    public DateOnly PeriodEnd { get; private set; }

    public decimal GrossSumInsured { get; private set; }

    public decimal GrossPremium { get; private set; }

    public decimal CededShare { get; private set; }

    public decimal CededSumInsured { get; private set; }

    public decimal CededPremium { get; private set; }

    public string Currency { get; private set; } = "";

    public string RuleCode { get; private set; } = "";

    public int RuleVersion { get; private set; }

    public DateTimeOffset CalculatedAt { get; private set; }

    public Guid? SupersedesId { get; private set; }

    /// <summary>The policy's domain, as the cession's source type (GENERAL_POLICY, LIFE_POLICY).</summary>
    public string SourceDomain => SourceType.Split('_')[0];

    public static string SourceTypeOf(string sourceDomain) => sourceDomain + "_POLICY";

    /// <summary>
    /// Command CalculateCession under a treaty, through its cession rule; nothing is ceded when the share is zero. REI-004: split across the treaty
    /// version's participants, which total exactly 100%; a version whose participants don't is a treaty that can't be applied.
    /// </summary>
    public static Result<Cession> CalculateCession(Guid id, PolicyRisk risk, TreatyTerms treaty, CessionRule rule, Cession? superseded, DateTimeOffset now)
    {
        var share = TreatyMath.CededShare(treaty, rule.AllocationBasis, risk.SumInsured);
        if (share.IsFailure)
        {
            return share.Error;
        }

        var participants = Domain.Participants.Checked(treaty.TreatyCode, treaty.Participants);
        return participants.IsFailure
            ? participants.Error
            : Create(id, risk, treaty.TreatyCode, treaty.Version, null, rule.RuleCode, rule.Version, share.Value, participants.Value, superseded, now);
    }

    /// <summary>
    /// A facultative arrangement for the risk cedes its share instead of the treaty (OQ-063 item 1). REI-004: the arrangement names one reinsurer, which
    /// takes all of it. TODO(spec): several participants on a facultative placement come with REI-019 (OQ-231 slice 9).
    /// </summary>
    public static Result<Cession> CalculateFacultative(Guid id, PolicyRisk risk, FacultativeArrangement arrangement, Cession? superseded, DateTimeOffset now) =>
        Create(id, risk, arrangement.ArrangementCode, null, arrangement.ArrangementCode, "FACULTATIVE", arrangement.Version, arrangement.SharePct / 100m,
            FacultativeShares(arrangement), superseded, now);

    /// <summary>A facultative arrangement's one participant: its reinsurer, at 100% of what it cedes.</summary>
    public static IReadOnlyList<ParticipantShare> FacultativeShares(FacultativeArrangement arrangement) => [new ParticipantShare(arrangement.Reinsurer, 100m)];

    private static Result<Cession> Create(Guid id, PolicyRisk risk, string treatyCode, int? treatyVersion, string? arrangementCode, string ruleCode, int ruleVersion,
        decimal share, IReadOnlyList<ParticipantShare> participants, Cession? superseded, DateTimeOffset now)
    {
        var cededSumInsured = TreatyMath.Money(risk.SumInsured * share);
        var cededPremium = TreatyMath.Money(risk.Premium * share);
        if (cededSumInsured <= 0 && superseded is null)
        {
            return Error.Conflict(ReinsuranceErrorCodes.NothingCeded, $"Nothing of {risk.PolicyNumber} is ceded under {treatyCode}.");
        }

        var cession = new Cession
        {
            Id = Guard.NotEmpty(id), TreatyCode = Guard.MaxLength(treatyCode, 15), TreatyVersion = treatyVersion, ArrangementCode = arrangementCode,
            SourceType = SourceTypeOf(risk.SourceDomain), SourceId = risk.PolicyRef, ProductCode = Guard.MaxLength(risk.ProductCode, 15), PeriodStart = risk.PeriodStart,
            PeriodEnd = risk.PeriodEnd, GrossSumInsured = risk.SumInsured, GrossPremium = risk.Premium, CededShare = share, CededSumInsured = cededSumInsured,
            CededPremium = cededPremium, Currency = risk.Currency, RuleCode = Guard.MaxLength(ruleCode, 15), RuleVersion = ruleVersion, CalculatedAt = now,
            SupersedesId = superseded?.Id,
        };
        cession._participants.AddRange(CessionParticipant.For(cession.Id, participants, cededSumInsured, cededPremium, risk.Currency));
        cession.Raise(new CessionCalculated(cession.Id, cession.TreatyCode, risk.SourceDomain, risk.PolicyRef, cededSumInsured, cededPremium,
            cededPremium - (superseded?.CededPremium ?? 0m), risk.Currency, risk.PeriodStart, risk.PeriodEnd, cession.RuleCode, ruleVersion, superseded?.Id, now));
        return cession;
    }
}
