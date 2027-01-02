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
using FluentValidation;
using Insys.Billing.Contracts;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.ClaimsFramework.Contracts;
using Insys.Distribution.Contracts;
using Insys.General.Contracts;
using Insys.Integration.Contracts;
using Insys.Life.Contracts;
using Insys.Reinsurance.Domain;
using Microsoft.Extensions.Logging;

namespace Insys.Reinsurance.Application;

public interface IReinsuranceRepository
{
    /// <summary>The cessions in effect for a policy: the latest per treaty (one superseded is no longer in effect).</summary>
    Task<IReadOnlyList<Cession>> CurrentCessions(string sourceType, Guid policyRef, CancellationToken cancellationToken);

    Task<IReadOnlyList<Cession>> CessionsFor(string sourceType, Guid policyRef, CancellationToken cancellationToken);

    /// <summary>Cessions under a treaty calculated in a period (bordereaux).</summary>
    Task<IReadOnlyList<Cession>> CessionsCalculated(string treatyCode, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<ReinsuranceRecovery?> Recovery(Guid id, CancellationToken cancellationToken);

    Task<ReinsuranceRecovery?> Recovery(string claimNumber, string treatyCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReinsuranceRecovery>> Recoveries(string? claimNumber, RecoveryStatus? status, Guid? afterId, int limit, CancellationToken cancellationToken);

    /// <summary>BR-048: cessions by policy, treaty or the month they were calculated in, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<Cession>> Cessions(CessionSearch search, Guid? afterId, int limit, CancellationToken cancellationToken);

    /// <summary>DE-066: one cession, superseded or not.</summary>
    Task<Cession?> CessionById(Guid id, CancellationToken cancellationToken);

    /// <summary>BR-047: bordereaux by treaty, period and status, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<Bordereau>> Bordereaux(string? treatyCode, string? periodCode, BordereauStatus? status, Guid? afterId, int limit, CancellationToken cancellationToken);

    Task<Bordereau?> Bordereau(Guid id, CancellationToken cancellationToken);

    Task<Bordereau?> Bordereau(string treatyCode, string periodCode, CancellationToken cancellationToken);

    void Add(Cession cession);

    void Add(ReinsuranceRecovery recovery);

    void Add(Bordereau bordereau);

    /// <summary>REI-010: what Reinsurance knows of a claim's loss, tracked; added ones in this unit of work count.</summary>
    Task<ExcessLossClaim?> LossClaim(Guid claimId, CancellationToken cancellationToken);

    /// <summary>REI-005: the claims naming an event code, tracked; added ones in this unit of work count.</summary>
    Task<IReadOnlyList<ExcessLossClaim>> LossClaimsOfEvent(string eventCode, CancellationToken cancellationToken);

    /// <summary>REI-010: what facultative arrangements recover on a claim, saved: recoveries on cessions under a facultative arrangement.</summary>
    Task<decimal> FacultativeRecovered(Guid claimId, CancellationToken cancellationToken);

    /// <summary>REI-006: every occurrence's recovery from a layer of a treaty version, tracked; added ones count.</summary>
    Task<IReadOnlyList<LayerRecovery>> LayerRecoveries(string treatyCode, int treatyVersion, string layerCode, CancellationToken cancellationToken);

    /// <summary>REI-009: occurrences' layer recoveries by treaty and occurrence, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<LayerRecovery>> LayerRecoveries(string? treatyCode, int? treatyVersion, string? occurrenceKey, Guid? afterId, int limit,
        CancellationToken cancellationToken);

    /// <summary>REI-008: the reinstatement premium lines recorded on a layer of a treaty version, saved.</summary>
    Task<IReadOnlyList<ReinstatementPremium>> ReinstatementPremiums(string treatyCode, int treatyVersion, string layerCode, CancellationToken cancellationToken);

    void Add(ExcessLossClaim claim);

    void Add(LayerRecovery recovery);
}

/// <summary>The Reinsurance module's static data in force.</summary>
public interface IReinsuranceCodes
{
    /// <summary>The cession rules naming the product, each with its treaty version in force on the day.</summary>
    Task<IReadOnlyList<(CessionRule Rule, TreatyTerms Treaty)>> ArrangementsFor(string productCode, DateOnly day, CancellationToken cancellationToken);

    Task<TreatyTerms?> Treaty(string treatyCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>REI-004: one version of a treaty, whether in force or not, for a cession calculated under it before its parts were recorded.</summary>
    Task<TreatyTerms?> TreatyVersion(string treatyCode, int version, CancellationToken cancellationToken);

    /// <summary>REI-004: one version of a facultative arrangement, for a cession calculated under it before its parts were recorded.</summary>
    Task<FacultativeArrangement?> FacultativeVersion(string arrangementCode, int version, CancellationToken cancellationToken);

    /// <summary>A facultative arrangement in force for a risk reference (the policy number).</summary>
    Task<FacultativeArrangement?> Facultative(string riskReference, DateOnly day, CancellationToken cancellationToken);

    Task<BordereauLayout?> Layout(string layoutCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>REI-005: a treaty version's layers in force on the day (reinsurance.cfg_treaty_layers), lowest first.</summary>
    Task<IReadOnlyList<TreatyLayer>> Layers(string treatyCode, int treatyVersion, DateOnly day, CancellationToken cancellationToken);

    /// <summary>REI-007: an index's value on a day: the latest value dated on or before it, in force (reinsurance.cfg_treaty_index_values); null for none.</summary>
    Task<decimal?> IndexValue(string indexCode, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>A search of cessions (BR-048): a policy's (sourceDomain and policyRef together), a treaty's, or those calculated in a month; each optional.</summary>
public sealed record CessionSearch(string? SourceDomain, Guid? PolicyRef, string? TreatyCode, string? PeriodCode);

/// <summary>REI-004: a participant's part of a cession: its reinsurer (the lead first), its share in per cent and what it takes of the ceded amounts.</summary>
public sealed record CessionParticipantView(int Sequence, string Reinsurer, decimal SharePct, decimal CededSumInsured, decimal CededPremium, string Currency)
{
    public static CessionParticipantView From(CessionParticipant p) => new(p.Sequence, p.Reinsurer, p.SharePct, p.CededSumInsured, p.CededPremium, p.Currency);
}

/// <summary>REI-004: a participant's part of a recovery: its reinsurer (the lead first), its share in per cent and what is recoverable from it.</summary>
public sealed record RecoveryParticipantView(int Sequence, string Reinsurer, decimal SharePct, decimal Recoverable, string Currency)
{
    public static RecoveryParticipantView From(RecoveryParticipant p) => new(p.Sequence, p.Reinsurer, p.SharePct, p.Recoverable, p.Currency);
}

/// <param name="SourceType">The kind of record ceded: a policy of the domain (BR-048).</param>
/// <param name="Participants">REI-004: each participating reinsurer's part, the lead first; their amounts total the cession's. Empty for a cession calculated before REI-004.</param>
public sealed record CessionView(Guid Id, [property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, int? TreatyVersion, [property: CodeList("reinsurance.mst_facultative_arrangements", "arrangement_code")] string? ArrangementCode,
    [property: OneOf("GENERAL_POLICY", "LIFE_POLICY", "HEALTH_POLICY")] string SourceType, Guid PolicyRef, [property: CodeList("product.cfg_product_definitions_and_versions", "code")] string ProductCode,
    DateOnly PeriodStart, DateOnly PeriodEnd, decimal GrossSumInsured, decimal GrossPremium, decimal CededShare, decimal CededSumInsured, decimal CededPremium,
    string Currency, string RuleCode, int RuleVersion, DateTimeOffset CalculatedAt, Guid? SupersedesId, IReadOnlyList<CessionParticipantView> Participants,
    string? PeriodCode = null)
{
    public static CessionView From(Cession c) => new(c.Id, c.TreatyCode, c.TreatyVersion, c.ArrangementCode, c.SourceType, c.SourceId, c.ProductCode, c.PeriodStart,
        c.PeriodEnd, c.GrossSumInsured, c.GrossPremium, c.CededShare, c.CededSumInsured, c.CededPremium, c.Currency, c.RuleCode, c.RuleVersion, c.CalculatedAt,
        c.SupersedesId, c.Participants.OrderBy(p => p.Sequence).Select(CessionParticipantView.From).ToList());
}

/// <param name="BilledBy">The user who billed it (BR-049); null when billed automatically when identified.</param>
/// <param name="SettledBy">The user who recorded the reinsurer's settlement (BR-049).</param>
/// <summary>REI-005: an excess of loss recovery's part from one layer of its occurrence.</summary>
public sealed record RecoveryLayerView([property: CodeList("reinsurance.cfg_treaty_layers", "code")] string LayerCode, int LayerNo, Guid LayerRecoveryId, decimal Amount,
    string Currency)
{
    public static RecoveryLayerView From(RecoveryLayer l) => new(l.LayerCode, l.LayerNo, l.LayerRecoveryId, l.Amount, l.Currency);
}

/// <summary>REI-008: the reinstatement premium due for one reinstatement an excess of loss recovery used.</summary>
/// <param name="AmountReinstated">The layer's cover this reinstatement restores for the recovery; the premium is pro rata to it over the limit per occurrence.</param>
/// <param name="DaysRemaining">The days from the loss date to the end of the treaty period, both counted; the premium is pro rata to them over the period's days when the layer is pro rata as to time.</param>
public sealed record ReinstatementPremiumView([property: CodeList("reinsurance.cfg_treaty_layers", "code")] string LayerCode, int LayerNo, int ReinstatementNo,
    decimal AmountReinstated, decimal OccurrenceLimit, decimal RatePct, decimal LayerPremium, bool ProRataTime, DateOnly LossDate, int DaysRemaining, int DaysInPeriod,
    decimal Premium, string Currency)
{
    public static ReinstatementPremiumView From(ReinstatementPremium r) => new(r.LayerCode, r.LayerNo, r.ReinstatementNo, r.AmountReinstated, r.OccurrenceLimit,
        r.RatePct, r.LayerPremium, r.ProRataTime, r.LossDate, r.DaysRemaining, r.DaysInPeriod, r.Premium, r.Currency);
}

/// <param name="Participants">REI-004: each participating reinsurer's part of the recoverable, the lead first; they total it. Empty for a recovery identified before REI-004, or on a cession calculated before it whose shares can't be found.</param>
/// <param name="OccurrenceKey">REI-005: the occurrence an excess of loss recovery is for (EVENT:code for the claims sharing an event, CLAIM:number for a claim with none); null for a proportional recovery, and for one identified before V0179.</param>
/// <param name="Layers">REI-005: an excess of loss recovery's part from each layer of its occurrence, lowest first; they total it. Empty for a proportional recovery.</param>
/// <param name="Reinstatements">REI-008: the reinstatement premium due for each reinstatement the recovery used, by layer then reinstatement; to be billed through the technical accounts of OQ-231 slice 4. Empty for a proportional recovery, and when no reinstatement was used.</param>
public sealed record RecoveryView(Guid Id, string ClaimNumber, Guid ClaimId, [property: OneOf("GENERAL", "LIFE", "HEALTH")] string SourceDomain, Guid PolicyRef,
    [property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, Guid? CessionId, decimal PaidAmount, decimal Recoverable, string Currency, RecoveryStatus Status, DateOnly? BilledOn, decimal? SettledAmount,
    DateOnly? SettledOn, decimal? Difference, long RowVersion, IReadOnlyList<RecoveryParticipantView> Participants, string? OccurrenceKey,
    IReadOnlyList<RecoveryLayerView> Layers, IReadOnlyList<ReinstatementPremiumView> Reinstatements, Guid? BilledBy = null, Guid? SettledBy = null)
{
    public static RecoveryView From(ReinsuranceRecovery r) => new(r.Id, r.ClaimNumber, r.ClaimId, r.SourceDomain, r.PolicyRef, r.TreatyCode, r.CessionId, r.PaidAmount,
        r.Recoverable, r.Currency, r.Status, r.BilledOn, r.SettledAmount, r.SettledOn, r.Difference, r.RowVersion,
        r.Participants.OrderBy(p => p.Sequence).Select(RecoveryParticipantView.From).ToList(), r.OccurrenceKey,
        r.Layers.OrderBy(l => l.LayerNo).Select(RecoveryLayerView.From).ToList(),
        r.Reinstatements.OrderBy(l => l.LayerNo).ThenBy(l => l.ReinstatementNo).Select(ReinstatementPremiumView.From).ToList(), r.BilledBy, r.SettledBy);
}

/// <summary>
/// REI-005, REI-006, REI-009: what one occurrence recovers from one layer: its ultimate net loss (REI-010), what it puts into the layer, what is
/// recoverable after the aggregate deductible and limit, and what has been identified as recoveries; recalculated when its claims' figures change.
/// </summary>
/// <param name="OverRecovered">What was identified beyond what is now recoverable, after a recalculation lowered it; returned through technical accounts (REI-023, slice 4).</param>
/// <param name="Basis">The claims and figures it was calculated from, and the treaty's net loss flags (REI-002).</param>
public sealed record LayerRecoveryView(Guid Id, [property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, int TreatyVersion,
    [property: CodeList("reinsurance.cfg_treaty_layers", "code")] string LayerCode, int LayerNo, string OccurrenceKey,
    [property: CodeList("general.mst_catastrophe_event_register", "event_code")] string? EventCode, DateOnly FirstLossDate, string Currency, decimal UltimateNetLoss,
    decimal LayerLoss, decimal Recoverable, decimal Identified, decimal OverRecovered, System.Text.Json.JsonElement Basis, DateTimeOffset CalculatedAt, long RowVersion)
{
    public static LayerRecoveryView From(LayerRecovery r) => new(r.Id, r.TreatyCode, r.TreatyVersion, r.LayerCode, r.LayerNo, r.OccurrenceKey, r.EventCode, r.FirstLossDate,
        r.Currency, r.UltimateNetLoss, r.LayerLoss, r.Recoverable, r.Identified, r.OverRecovered, System.Text.Json.JsonDocument.Parse(r.Basis).RootElement.Clone(),
        r.CalculatedAt, r.RowVersion);
}

/// <summary>
/// REI-009: a layer of a treaty version and its remaining capacity after recoveries and reinstatements: its terms, the occurrences that reached it, their
/// losses in the layer, how much of the aggregate deductible they used, what they recover, what remains of the annual aggregate limit (null when the
/// treaty sets none), and (REI-008) its reinstatements: the cover they give, what of it recoveries have used, and the premium due for them.
/// TODO(spec): the layer's capacity is its limit per occurrence once and again for each reinstatement, at most the annual aggregate limit; with unlimited
/// reinstatements and no aggregate limit it has none (OQ-248 item 2).
/// </summary>
/// <param name="Reinstatements">The number of reinstatements; null when unlimited or not stated.</param>
/// <param name="ReinstatementsUnlimited">Null until the layer states its reinstatement terms; the layer then doesn't recover (no platform default, A-3).</param>
/// <param name="Capacity">The most the layer pays over the treaty period after reinstatements and the aggregate limit; null when nothing limits it.</param>
/// <param name="RemainingCapacity">The capacity less what is recoverable; null when nothing limits it.</param>
/// <param name="Reinstated">The cover reinstatements have restored so far: what recoveries identified, up to the number of reinstatements times the limit.</param>
/// <param name="ReinstatementPremium">The reinstatement premium due so far on the layer's recoveries, to be billed through the technical accounts of OQ-231 slice 4.</param>
public sealed record LayerCapacityView([property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, int TreatyVersion,
    [property: CodeList("reinsurance.cfg_treaty_layers", "code")] string LayerCode, int LayerNo, decimal Retention, decimal OccurrenceLimit, decimal? AggregateLimit,
    decimal AggregateDeductible, string Currency, int Occurrences, decimal LayerLosses, decimal DeductibleUsed, decimal Recoverable, decimal Identified,
    decimal? RemainingAggregate, int? Reinstatements, bool? ReinstatementsUnlimited, IReadOnlyList<decimal> ReinstatementRates, bool? ReinstatementProRataTime,
    decimal? Premium, decimal? Capacity, decimal? RemainingCapacity, decimal Reinstated, decimal ReinstatementPremium);

/// <summary>REI-009: occurrences' recoveries from layers, by treaty (and version) and occurrence, oldest first.</summary>
public sealed record ListLayerRecoveries(string? TreatyCode, int? TreatyVersion, string? OccurrenceKey, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<LayerRecoveryView>>;

/// <summary>REI-009: a treaty version's layers and the capacity each has left; the version in force on the business date when none is given.</summary>
public sealed record GetTreatyLayers(string TreatyCode, int? TreatyVersion) : IQuery<IReadOnlyList<LayerCapacityView>>;

public sealed class ListLayerRecoveriesValidator : AbstractValidator<ListLayerRecoveries>
{
    public ListLayerRecoveriesValidator()
    {
        RuleFor(q => q.TreatyCode).MaximumLength(15);
        RuleFor(q => q.TreatyCode).NotEmpty().When(q => q.TreatyVersion is not null).WithMessage("treatyVersion is given with treatyCode.");
        RuleFor(q => q.OccurrenceKey).MaximumLength(40);
    }
}

internal sealed class LayerQueries(IReinsuranceRepository repository, IReinsuranceCodes codes, IBusinessDate businessDate) :
    IQueryHandler<ListLayerRecoveries, IReadOnlyList<LayerRecoveryView>>,
    IQueryHandler<GetTreatyLayers, IReadOnlyList<LayerCapacityView>>
{
    public async Task<Result<IReadOnlyList<LayerRecoveryView>>> Handle(ListLayerRecoveries query, CancellationToken cancellationToken) =>
        (await repository.LayerRecoveries(query.TreatyCode, query.TreatyVersion, query.OccurrenceKey, query.AfterId, Math.Clamp(query.Limit, 1, 200), cancellationToken))
        .Select(LayerRecoveryView.From).ToList();

    public async Task<Result<IReadOnlyList<LayerCapacityView>>> Handle(GetTreatyLayers query, CancellationToken cancellationToken)
    {
        var treaty = query.TreatyVersion is { } v
            ? await codes.TreatyVersion(query.TreatyCode, v, cancellationToken)
            : await codes.Treaty(query.TreatyCode, businessDate.Today, cancellationToken);
        if (treaty is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The treaty version was not found.");
        }

        var views = new List<LayerCapacityView>();
        foreach (var layer in await codes.Layers(treaty.TreatyCode, treaty.Version, businessDate.Today, cancellationToken))
        {
            var rows = await repository.LayerRecoveries(treaty.TreatyCode, treaty.Version, layer.LayerCode, cancellationToken);
            var (losses, recoverable, identified) = (rows.Sum(r => r.LayerLoss), rows.Sum(r => r.Recoverable), rows.Sum(r => r.Identified));
            var terms = layer.Reinstatements;
            var capacity = ExcessOfLoss.Capacity(layer);
            var reinstated = terms switch
            {
                null => 0m,
                { Count: { } count } => Math.Min(identified, layer.OccurrenceLimit * count),
                _ => identified,
            };
            var premium = (await repository.ReinstatementPremiums(treaty.TreatyCode, treaty.Version, layer.LayerCode, cancellationToken)).Sum(r => r.Premium);
            views.Add(new LayerCapacityView(treaty.TreatyCode, treaty.Version, layer.LayerCode, layer.LayerNo, layer.Retention, layer.OccurrenceLimit, layer.AggregateLimit,
                layer.AggregateDeductible, layer.Currency, rows.Count(r => r.LayerLoss > 0), losses, Math.Min(losses, layer.AggregateDeductible), recoverable,
                identified, layer.AggregateLimit - recoverable, terms?.Count, terms?.Unlimited, terms?.RatesPct ?? [], terms?.ProRataTime, terms?.LayerPremium, capacity,
                capacity - recoverable, reinstated, premium));
        }

        return views;
    }
}

/// <param name="FileName">The name the content is downloaded under (BR-047): bordereau-{treaty}-{period}.csv.</param>
public sealed record BordereauView(Guid Id, [property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, string PeriodCode, [property: CodeList("reinsurance.cfg_bordereaux_layouts", "layout_code")] string LayoutCode, int RowCount, BordereauStatus Status, string Content, string? PartnerRef,
    long RowVersion, string FileName = "")
{
    public static BordereauView From(Bordereau b) => new(b.Id, b.TreatyCode, b.PeriodCode, b.LayoutCode, b.RowCount, b.Status, b.Content, b.PartnerRef,
        b.RowVersion, FileNameOf(b));

    public static string FileNameOf(Bordereau b) => $"bordereau-{b.TreatyCode}-{b.PeriodCode}.csv".ToLowerInvariant();
}

public sealed record ListCessions(CessionSearch Search, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<CessionView>>;

/// <summary>DE-066: one cession by its id, so a recalculated one can open the one it supersedes.</summary>
public sealed record GetCession(Guid CessionId) : IQuery<CessionView>;

/// <summary>BR-047: bordereaux by treaty, period and status, oldest first.</summary>
public sealed record ListBordereaux(string? TreatyCode, string? PeriodCode, BordereauStatus? Status, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<BordereauView>>;

public sealed class ListCessionsValidator : AbstractValidator<ListCessions>
{
    public ListCessionsValidator()
    {
        RuleFor(q => q.Search).Must(s => (s.SourceDomain is null) == (s.PolicyRef is null)).WithMessage("sourceDomain and policyRef are given together, or neither.");
        RuleFor(q => q.Search.SourceDomain).Must(d => d is null or "GENERAL" or "LIFE" or "HEALTH").WithMessage("sourceDomain is GENERAL, LIFE or HEALTH.");
        RuleFor(q => q.Search.PeriodCode).Matches(@"^\d{4}-\d{2}$").When(q => q.Search.PeriodCode is not null).WithMessage("periodCode is yyyy-MM.");
    }
}

public sealed record GetRecovery(Guid RecoveryId) : IQuery<RecoveryView>;

public sealed record ListRecoveries(string? ClaimNumber, RecoveryStatus? Status, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<RecoveryView>>;

public sealed record GetBordereau(Guid BordereauId) : IQuery<BordereauView>;

/// <summary>Command BillRecovery, by a person, for a recovery the reinsurer adapter did not accept when it was identified.</summary>
public sealed record BillRecovery(Guid RecoveryId) : ICommand<RecoveryView>;

/// <summary>Command SettleRecovery: what the reinsurer paid (REI-003).</summary>
public sealed record SettleRecovery(Guid RecoveryId, decimal Amount, DateOnly SettledOn) : ICommand<RecoveryView>;

/// <summary>Command PrepareBordereau for a layout and a period (yyyy-MM, or yyyy-Qn for a quarterly layout); one per treaty and period.</summary>
public sealed record PrepareBordereau([property: CodeList("reinsurance.cfg_bordereaux_layouts", "layout_code")] string LayoutCode, string PeriodCode) : ICommand<BordereauView>;

public sealed record SendBordereau(Guid BordereauId) : ICommand<BordereauView>;

public sealed record AgreeBordereau(Guid BordereauId) : ICommand<BordereauView>;

public sealed class SettleRecoveryValidator : AbstractValidator<SettleRecovery>
{
    public SettleRecoveryValidator() => RuleFor(c => c.Amount).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
}

public sealed class PrepareBordereauValidator : AbstractValidator<PrepareBordereau>
{
    public PrepareBordereauValidator()
    {
        RuleFor(c => c.LayoutCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.PeriodCode).Length(7);
    }
}

internal sealed class ReinsuranceQueries(IReinsuranceRepository repository, IBusinessDate businessDate) :
    IQueryHandler<ListCessions, IReadOnlyList<CessionView>>,
    IQueryHandler<GetCession, CessionView>,
    IQueryHandler<GetRecovery, RecoveryView>,
    IQueryHandler<ListRecoveries, IReadOnlyList<RecoveryView>>,
    IQueryHandler<GetBordereau, BordereauView>,
    IQueryHandler<ListBordereaux, IReadOnlyList<BordereauView>>
{
    public async Task<Result<IReadOnlyList<CessionView>>> Handle(ListCessions query, CancellationToken cancellationToken) =>
        (await repository.Cessions(query.Search, query.AfterId, query.Limit, cancellationToken)).Select(View).ToList();

    public async Task<Result<CessionView>> Handle(GetCession query, CancellationToken cancellationToken) =>
        await repository.CessionById(query.CessionId, cancellationToken) is { } c ? View(c) : Error.NotFound(ErrorCodes.NotFound, "The cession was not found.");

    // BR-125: the month the periodCode filter finds it in: calculatedAt's, in the tenant's time zone.
    private CessionView View(Cession c) =>
        CessionView.From(c) with { PeriodCode = businessDate.DateOf(c.CalculatedAt).ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) };

    public async Task<Result<IReadOnlyList<BordereauView>>> Handle(ListBordereaux query, CancellationToken cancellationToken) =>
        (await repository.Bordereaux(query.TreatyCode, query.PeriodCode, query.Status, query.AfterId, query.Limit, cancellationToken)).Select(BordereauView.From).ToList();

    public async Task<Result<RecoveryView>> Handle(GetRecovery query, CancellationToken cancellationToken) =>
        await repository.Recovery(query.RecoveryId, cancellationToken) is { } r ? RecoveryView.From(r) : Error.NotFound(ErrorCodes.NotFound, "The recovery was not found.");

    public async Task<Result<IReadOnlyList<RecoveryView>>> Handle(ListRecoveries query, CancellationToken cancellationToken) =>
        (await repository.Recoveries(query.ClaimNumber, query.Status, query.AfterId, Math.Clamp(query.Limit, 1, 200), cancellationToken)).Select(RecoveryView.From).ToList();

    public async Task<Result<BordereauView>> Handle(GetBordereau query, CancellationToken cancellationToken) =>
        await repository.Bordereau(query.BordereauId, cancellationToken) is { } b ? BordereauView.From(b) : Error.NotFound(ErrorCodes.NotFound, "The bordereau was not found.");
}

internal sealed class RecoveryHandlers(IReinsuranceRepository repository, IReinsuranceCodes codes, IReinsurerAdapter reinsurers, ITenantContext tenant, IBusinessDate businessDate, IClock clock,
    IAuditTrail audit, IExecutionContext execution) :
    ICommandHandler<BillRecovery, RecoveryView>,
    ICommandHandler<SettleRecovery, RecoveryView>
{
    public async Task<Result<RecoveryView>> Handle(BillRecovery command, CancellationToken cancellationToken)
    {
        if (await repository.Recovery(command.RecoveryId, cancellationToken) is not { } recovery)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The recovery was not found.");
        }

        audit.Record(new AuditEntry("REINSURANCE", "BillRecovery", nameof(ReinsuranceRecovery), recovery.Id.ToString()));
        var billed = await Recoveries.Bill(recovery, codes, reinsurers, tenant, clock, businessDate, cancellationToken, UserId());
        return billed.IsFailure ? billed.Error : RecoveryView.From(recovery);
    }

    public async Task<Result<RecoveryView>> Handle(SettleRecovery command, CancellationToken cancellationToken)
    {
        if (await repository.Recovery(command.RecoveryId, cancellationToken) is not { } recovery)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The recovery was not found.");
        }

        audit.Record(new AuditEntry("REINSURANCE", "SettleRecovery", nameof(ReinsuranceRecovery), recovery.Id.ToString(),
            new Dictionary<string, string?> { ["amount"] = command.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture) }));
        var settled = recovery.SettleRecovery(command.Amount, command.SettledOn, clock.UtcNow, UserId());
        return settled.IsFailure ? settled.Error : RecoveryView.From(recovery);
    }

    /// <summary>The user acting, for who billed or settled (BR-049); null for a service.</summary>
    private Guid? UserId() => execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id) ? id : null;
}

internal sealed class BordereauHandlers(IReinsuranceRepository repository, IReinsuranceCodes codes, IReinsurerAdapter reinsurers, ITenantContext tenant, IBusinessDate businessDate, IClock clock,
    IAuditTrail audit) :
    ICommandHandler<PrepareBordereau, BordereauView>,
    ICommandHandler<SendBordereau, BordereauView>,
    ICommandHandler<AgreeBordereau, BordereauView>
{
    public async Task<Result<BordereauView>> Handle(PrepareBordereau command, CancellationToken cancellationToken)
    {
        if (await codes.Layout(command.LayoutCode, businessDate.Today, cancellationToken) is not { } layout)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"{command.LayoutCode} is not a bordereaux layout in force.");
        }

        var period = Bordereau.Period(command.PeriodCode, layout.Frequency);
        if (period.IsFailure)
        {
            return period.Error;
        }

        if (await repository.Bordereau(layout.TreatyCode, command.PeriodCode, cancellationToken) is not null)
        {
            return Error.Conflict(ReinsuranceErrorCodes.BordereauExists, $"Treaty {layout.TreatyCode} has a bordereau for {command.PeriodCode} already.");
        }

        var cessions = await repository.CessionsCalculated(layout.TreatyCode, period.Value.From, period.Value.To, cancellationToken);
        var bordereau = Bordereau.PrepareBordereau(Guid.CreateVersion7(), layout, command.PeriodCode, cessions);
        if (bordereau.IsFailure)
        {
            return bordereau.Error;
        }

        repository.Add(bordereau.Value);
        audit.Record(new AuditEntry("REINSURANCE", "PrepareBordereau", nameof(Bordereau), bordereau.Value.Id.ToString()));
        return BordereauView.From(bordereau.Value);
    }

    public Task<Result<BordereauView>> Handle(SendBordereau command, CancellationToken cancellationToken) =>
        Apply(command.BordereauId, "SendBordereau", async bordereau =>
        {
            var treaty = await codes.Treaty(bordereau.TreatyCode, businessDate.Today, cancellationToken);
            var sent = await reinsurers.SendBordereau(tenant.RequireTenantId(), treaty?.LeadReinsurer ?? bordereau.TreatyCode, bordereau.TreatyCode, bordereau.PeriodCode,
                bordereau.Content, cancellationToken);
            return sent.Accepted
                ? bordereau.SendBordereau(sent.PartnerRef, clock.UtcNow)
                : Error.Conflict(ErrorCodes.InvalidStateTransition, $"The reinsurer did not accept the bordereau: {sent.Error}");
        }, cancellationToken);

    public Task<Result<BordereauView>> Handle(AgreeBordereau command, CancellationToken cancellationToken) =>
        Apply(command.BordereauId, "AgreeBordereau", b => Task.FromResult(b.AgreeBordereau()), cancellationToken);

    private async Task<Result<BordereauView>> Apply(Guid id, string operation, Func<Bordereau, Task<Result>> change, CancellationToken cancellationToken)
    {
        if (await repository.Bordereau(id, cancellationToken) is not { } bordereau)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The bordereau was not found.");
        }

        audit.Record(new AuditEntry("REINSURANCE", operation, nameof(Bordereau), bordereau.Id.ToString()));
        var result = await change(bordereau);
        return result.IsFailure ? result.Error : BordereauView.From(bordereau);
    }
}

internal static class Recoveries
{
    /// <summary>BillRecovery through the reinsurer adapter (the treaty's lead reinsurer); only an accepted bill is billed.</summary>
    public static async Task<Result> Bill(ReinsuranceRecovery recovery, IReinsuranceCodes codes, IReinsurerAdapter reinsurers, ITenantContext tenant, IClock clock,
        IBusinessDate businessDate, CancellationToken cancellationToken, Guid? by = null)
    {
        if (recovery.Status != RecoveryStatus.Identified)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"The recovery on {recovery.ClaimNumber} is {recovery.Status}.");
        }

        var treaty = await codes.Treaty(recovery.TreatyCode, businessDate.Today, cancellationToken);
        var billed = await reinsurers.BillRecovery(tenant.RequireTenantId(), treaty?.LeadReinsurer ?? recovery.TreatyCode, recovery.TreatyCode, recovery.ClaimNumber,
            recovery.Recoverable, recovery.Currency, cancellationToken);
        return billed.Accepted
            ? recovery.BillRecovery(businessDate.Today, clock.UtcNow, by)
            : Error.Conflict(ErrorCodes.InvalidStateTransition, $"The reinsurer did not accept the recovery bill: {billed.Error}");
    }
}

/// <summary>
/// GEN-012 (A-001 design note (c); OQ-229): Reinsurance cedes only the tenant's share of a co-insured risk. General rates and holds a policy's sum
/// insured and premium at 100%, and its events carry the co-insurance arrangement in effect (null for 100% own share, GEN-014). The risk a treaty or
/// facultative arrangement applies to is the tenant's share of each figure, by General's own <see cref="GeneralCoInsurance.ShareOf"/>; the treaty
/// arithmetic, retention and capacity then apply to that share as to any risk.
/// TODO(spec): the retention and capacity apply to the tenant's share, not to 100% (OQ-229 item 1).
/// TODO(spec): a facultative arrangement's share is of the tenant's share (OQ-229 item 2).
/// TODO(spec): each figure is rounded to the cent on its own before the treaty arithmetic (OQ-229 item 3).
/// </summary>
public static class CoInsuredRisks
{
    /// <summary>The risk at the tenant's share in <paramref name="coInsurance"/>; with no arrangement, the risk itself, unchanged (GEN-014).</summary>
    public static PolicyRisk OwnShare(PolicyRisk risk, GeneralCoInsurance? coInsurance) =>
        coInsurance is null
            ? risk
            : risk with
            {
                SumInsured = GeneralCoInsurance.ShareOf(risk.SumInsured, coInsurance.OwnSharePct),
                Premium = GeneralCoInsurance.ShareOf(risk.Premium, coInsurance.OwnSharePct),
            };
}

/// <summary>
/// Reinsurance's policies (domain-model.json: reinsurance consumes; "General quote to cash": CalculateCession; "Life
/// proposal to policy": CalculateCession where cover exceeds retention; "General claim to settlement": IdentifyRecovery
/// and BillRecovery). A policy is ceded under the proportional treaties whose cession rules name its product, or under
/// a facultative arrangement for its policy number instead; an endorsement recalculates its cessions; a settled claim
/// recovers the ceded share of what it paid, and what an excess of loss treaty covers above its retention.
/// TODO(spec): Health claims are not ceded until a treaty names Health products; MedicalClaimSettled is not consumed (OQ-063).
/// </summary>
public sealed class ReinsurancePolicies(IReinsuranceRepository repository, IReinsuranceCodes codes, IReinsurerAdapter reinsurers, IPolicyArrears billing,
    IEnumerable<IPolicyDistribution> policies, IGeneralCoInsurance coInsurance, IClaimReserveTypes reserveTypes, ITenantContext tenant, IBusinessDate businessDate,
    IClock clock, ILogger<ReinsurancePolicies> logger) :
    IIntegrationEventHandler<GeneralPolicyIssued>,
    IIntegrationEventHandler<GeneralPolicyEndorsed>,
    IIntegrationEventHandler<LifePolicyIssued>,
    IIntegrationEventHandler<GeneralClaimSettled>,
    IIntegrationEventHandler<LifeClaimSettled>,
    IIntegrationEventHandler<GeneralClaimEventChanged>,
    IIntegrationEventHandler<RecoveryRecorded>
{
    /// <summary>GEN-012: a co-insured policy cedes only the tenant's share of its sum insured and premium (the arrangement on its period start).</summary>
    public Task Handle(GeneralPolicyIssued issued, EventEnvelope envelope, CancellationToken cancellationToken) =>
        issued.SumInsured is not { } sumInsured
            ? Task.CompletedTask
            : Cede(CoInsuredRisks.OwnShare(new PolicyRisk(GeneralRatingSubjects.SourceDomain, issued.PolicyId, issued.PolicyNumber, issued.ProductCode, sumInsured,
                issued.AnnualPremium, issued.Currency, issued.PeriodStart, issued.PeriodEnd), issued.CoInsurance), issued.PeriodStart, cancellationToken);

    /// <summary>
    /// RecalculateCession: each cession in effect is recalculated on the new sum insured and premium, under the arrangement in force on the effective
    /// date. GEN-012: at the tenant's share in the co-insurance arrangement in effect on that date, so a CO_INSURANCE endorsement that changes the share
    /// re-cedes from its date; the superseded cession stays as it was (REI-002).
    /// </summary>
    public async Task Handle(GeneralPolicyEndorsed endorsed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (endorsed.NewSumInsured is not { } sumInsured)
        {
            return;
        }

        foreach (var current in await repository.CurrentCessions(Cession.SourceTypeOf(GeneralRatingSubjects.SourceDomain), endorsed.PolicyId, cancellationToken))
        {
            var risk = CoInsuredRisks.OwnShare(new PolicyRisk(GeneralRatingSubjects.SourceDomain, endorsed.PolicyId, endorsed.PolicyNumber, endorsed.ProductCode,
                sumInsured, endorsed.NewAnnualPremium, endorsed.Currency, current.PeriodStart, current.PeriodEnd), endorsed.CoInsurance);
            Result<Cession> recalculated;
            if (current.ArrangementCode is { } arrangementCode)
            {
                // A missing arrangement or rule is configuration: parked until it is published (ADR-022), never dead-lettered.
                recalculated = await codes.Facultative(endorsed.PolicyNumber, endorsed.EffectiveDate, cancellationToken) is { } arrangement
                               && arrangement.ArrangementCode == arrangementCode
                    ? Cession.CalculateFacultative(Guid.CreateVersion7(), risk, arrangement, current, clock.UtcNow)
                    : throw new PrerequisiteMissingException(PrerequisiteCodes.FacultativeArrangementNotInForce, arrangementCode);
            }
            else
            {
                var arrangement = (await codes.ArrangementsFor(endorsed.ProductCode, endorsed.EffectiveDate, cancellationToken))
                    .FirstOrDefault(a => a.Treaty.TreatyCode == current.TreatyCode);
                recalculated = arrangement.Rule is null
                    ? throw new PrerequisiteMissingException(PrerequisiteCodes.CessionRuleNotInForce, $"{endorsed.ProductCode}:{current.TreatyCode}")
                    : Cession.CalculateCession(Guid.CreateVersion7(), risk, arrangement.Treaty, arrangement.Rule, current, clock.UtcNow);
            }

            if (recalculated.IsFailure)
            {
                // As on issue: a treaty that cannot be applied is configuration, parked until it is fixed (ADR-022).
                throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyNotApplicable, recalculated.Error.Code);
            }

            repository.Add(recalculated.Value);
        }
    }

    /// <summary>A Life policy's annual premium is its instalment × the frequency's periods per year (Billing).</summary>
    public async Task Handle(LifePolicyIssued issued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var periods = await billing.PeriodsPerYear(tenant.RequireTenantId(), issued.BillingFrequency, issued.InceptionDate, cancellationToken)
                      ?? throw new PrerequisiteMissingException(PrerequisiteCodes.BillingFrequencyNotInForce, issued.BillingFrequency);
        await Cede(new PolicyRisk(LifeSubjects.SourceDomain, issued.PolicyId, issued.PolicyNumber, issued.ProductCode, issued.SumAssured, issued.Premium * periods,
            issued.Currency, issued.InceptionDate, issued.TermEndDate ?? issued.InceptionDate.AddYears(1).AddDays(-1)), issued.InceptionDate, cancellationToken);
    }

    /// <summary>
    /// A settled General claim recovers under its proportional cessions, and its occurrence under each excess of loss treaty for its product (REI-005). The
    /// settlement's reserve type tells indemnity from a loss adjustment expense (its category EXPENSE; REI-010); the event code is the claim's as paid.
    /// </summary>
    public async Task Handle(GeneralClaimSettled settled, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (settled.PolicyId is not { } policy)
        {
            return;
        }

        var claim = new SettledClaim(GeneralRatingSubjects.SourceDomain, settled.ClaimId, settled.ClaimNumber, policy, settled.Amount, settled.Currency);
        var expense = settled.ReserveType is { } reserveType
                      && await reserveTypes.Category(tenant.RequireTenantId(), reserveType, settled.PaidOn, cancellationToken) == "EXPENSE";
        await Recover(claim, settled.LossDate ?? settled.PaidOn, settled.PaidOn, settled.ProductCode, settled.EventCode, expense, cancellationToken);
    }

    public Task Handle(LifeClaimSettled settled, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Recover(new SettledClaim(LifeSubjects.SourceDomain, settled.ClaimId, settled.ClaimNumber, settled.PolicyId, settled.Amount, settled.Currency), settled.PaidOn,
            settled.PaidOn, null, null, false, cancellationToken);

    /// <summary>
    /// REI-005, REI-010: a claim's event code changed in General. A settled claim's old and new occurrences are recalculated under each excess of loss
    /// treaty; one not yet settled is recalculated when it is, with the event code it is paid with.
    /// </summary>
    public async Task Handle(GeneralClaimEventChanged changed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await repository.LossClaim(changed.ClaimId, cancellationToken) is not { } loss)
        {
            return;
        }

        var previous = loss.OccurrenceKey;
        loss.EventChanged(changed.EventCode);
        await Identify(await ExcessOfLossRecoveries().Recalculate(loss, previous, 0m, cancellationToken), cancellationToken);
    }

    /// <summary>REI-010: salvage or subrogation recovered on a General claim (GEN-007); its occurrence is recalculated once the claim is settled.</summary>
    public async Task Handle(RecoveryRecorded recovered, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var loss = await repository.LossClaim(recovered.ClaimId, cancellationToken);
        if (loss is null)
        {
            loss = ExcessLossClaim.For(Guid.CreateVersion7(), GeneralRatingSubjects.SourceDomain, recovered.ClaimId, recovered.ClaimNumber);
            repository.Add(loss);
        }

        loss.Recovered(recovered.Amount, recovered.Currency);
        await Identify(await ExcessOfLossRecoveries().Recalculate(loss, null, 0m, cancellationToken), cancellationToken);
    }

    private ExcessOfLossRecoveries ExcessOfLossRecoveries() => new(repository, codes, coInsurance, tenant, clock);

    /// <summary>CalculateCession under each proportional treaty in force on the start date, or the facultative arrangement for the policy.</summary>
    private async Task Cede(PolicyRisk risk, DateOnly day, CancellationToken cancellationToken)
    {
        if ((await repository.CessionsFor(Cession.SourceTypeOf(risk.SourceDomain), risk.PolicyRef, cancellationToken)).Count > 0)
        {
            return;
        }

        if (await codes.Facultative(risk.PolicyNumber, day, cancellationToken) is { } facultative)
        {
            Add(Cession.CalculateFacultative(Guid.CreateVersion7(), risk, facultative, null, clock.UtcNow), risk);
            return;
        }

        foreach (var (rule, treaty) in await codes.ArrangementsFor(risk.ProductCode, day, cancellationToken))
        {
            if (TreatyTypes.IsProportional(treaty.Type) && treaty.PeriodFrom <= day && day <= treaty.PeriodTo)
            {
                Add(Cession.CalculateCession(Guid.CreateVersion7(), risk, treaty, rule, null, clock.UtcNow), risk);
            }
        }
    }

    private void Add(Result<Cession> cession, PolicyRisk risk)
    {
        if (cession.IsSuccess)
        {
            repository.Add(cession.Value);
        }
        else if (cession.Error.Code != ReinsuranceErrorCodes.NothingCeded)
        {
            // A treaty that cannot be applied is a configuration error: parked until the treaty is fixed (ADR-022).
            throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyNotApplicable, cession.Error.Code);
        }
    }

    /// <summary>
    /// IdentifyRecovery on each cession in effect, then on the claim's occurrence under each excess of loss treaty for the product (REI-005), then
    /// BillRecovery.
    /// TODO(spec): a co-insured policy's claims are paid at 100% until claims carry each co-insurer's share (GEN-011, slice 3), so a proportional recovery
    /// is still the ceded share of the full amount paid (OQ-229 item 7); an excess of loss recovery takes the tenant's share of the loss (REI-010).
    /// </summary>
    private async Task Recover(SettledClaim claim, DateOnly lossDate, DateOnly paidOn, string? productCode, string? eventCode, bool expense,
        CancellationToken cancellationToken)
    {
        var found = new List<ReinsuranceRecovery>();
        var facultative = 0m;
        foreach (var cession in await repository.CurrentCessions(Cession.SourceTypeOf(claim.SourceDomain), claim.PolicyRef, cancellationToken))
        {
            if (cession.CededShare > 0 && await repository.Recovery(claim.ClaimNumber, cession.TreatyCode, cancellationToken) is null)
            {
                var recovery = ReinsuranceRecovery.Proportional(Guid.CreateVersion7(), claim, cession.Id, cession.TreatyCode, cession.CededShare,
                    await SharesOf(cession, cancellationToken));
                Keep(recovery, found);
                facultative += cession.ArrangementCode is not null && recovery.IsSuccess ? recovery.Value.Recoverable : 0m;
            }
        }

        productCode ??= policies.FirstOrDefault(p => p.SourceDomain == claim.SourceDomain) is { } domain
                        && await domain.For(tenant.RequireTenantId(), claim.PolicyRef, cancellationToken) is { } policy
            ? policy.ProductCode
            : null;
        foreach (var recovery in found)
        {
            repository.Add(recovery);
        }

        if (productCode is not null)
        {
            var loss = await repository.LossClaim(claim.ClaimId, cancellationToken);
            if (loss is null)
            {
                loss = ExcessLossClaim.For(Guid.CreateVersion7(), claim.SourceDomain, claim.ClaimId, claim.ClaimNumber);
                repository.Add(loss);
            }

            var previous = loss.Settled ? loss.OccurrenceKey : null;
            loss.Paid(claim.PolicyRef, productCode, lossDate, claim.SourceDomain == GeneralRatingSubjects.SourceDomain ? eventCode : null, claim.Paid, claim.Currency, expense,
                paidOn);
            var excess = await ExcessOfLossRecoveries().Recalculate(loss, previous == loss.OccurrenceKey ? null : previous, facultative, cancellationToken);
            found.AddRange(excess);
        }

        await Identify(found, cancellationToken);
    }

    /// <summary>Adds the excess of loss recoveries (proportional ones are added already), then bills each through the reinsurer adapter.</summary>
    private async Task Identify(IReadOnlyList<ReinsuranceRecovery> recoveries, CancellationToken cancellationToken)
    {
        foreach (var recovery in recoveries)
        {
            if (recovery.OccurrenceKey is not null)
            {
                repository.Add(recovery);
            }

            var billed = await Recoveries.Bill(recovery, codes, reinsurers, tenant, clock, businessDate, cancellationToken);
            if (billed.IsFailure)
            {
                logger.LogWarning("Recovery on {ClaimNumber} under {TreatyCode} identified but not billed: {Code}", recovery.ClaimNumber, recovery.TreatyCode, billed.Error.Code);
            }
        }
    }

    /// <summary>
    /// REI-004: the shares a proportional recovery is split by: those the cession was split by. A cession calculated before REI-004 has no parts, so its
    /// shares are those of the very treaty or facultative arrangement version it was calculated under, as that version names them; none when they can't be
    /// found or aren't valid, and the recovery is then unsplit, as before.
    /// TODO(spec): a recovery takes the cession's shares, not those of the treaty in force on the payment date (OQ-231 item 1.6).
    /// </summary>
    private async Task<IReadOnlyList<ParticipantShare>> SharesOf(Cession cession, CancellationToken cancellationToken)
    {
        if (cession.Participants.Count > 0)
        {
            return cession.Shares;
        }

        IReadOnlyList<ParticipantShare> shares = cession.ArrangementCode is { } arrangementCode
            ? await codes.FacultativeVersion(arrangementCode, cession.RuleVersion, cancellationToken) is { } arrangement ? Cession.FacultativeShares(arrangement) : []
            : cession.TreatyVersion is { } version && await codes.TreatyVersion(cession.TreatyCode, version, cancellationToken) is { } treaty ? treaty.Participants : [];
        return Participants.Problem(shares) is null ? shares : [];
    }

    private static void Keep(Result<ReinsuranceRecovery> recovery, List<ReinsuranceRecovery> found)
    {
        if (recovery.IsSuccess)
        {
            found.Add(recovery.Value);
        }
        else if (recovery.Error.Code == ReinsuranceErrorCodes.TreatyNotSupported)
        {
            // REI-004: a treaty whose participants can't be applied is configuration, parked until it is fixed (ADR-022), as on a cession.
            throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyNotApplicable, recovery.Error.Code);
        }
        else if (recovery.Error.Code != ReinsuranceErrorCodes.NothingRecoverable)
        {
            throw new InvalidOperationException(recovery.Error.Message);
        }
    }
}
