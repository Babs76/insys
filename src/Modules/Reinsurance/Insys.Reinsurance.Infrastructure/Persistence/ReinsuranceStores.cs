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
using System.Text.Json;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Reinsurance.Application;
using Insys.Reinsurance.Domain;
using Insys.Reinsurance.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;

namespace Insys.Reinsurance.Infrastructure.Persistence;

internal sealed class ReinsuranceRepository(ReinsuranceDbContext db, IBusinessDate businessDate) : IReinsuranceRepository
{
    public async Task<IReadOnlyList<Cession>> CurrentCessions(string sourceType, Guid policyRef, CancellationToken cancellationToken)
    {
        var all = await CessionsFor(sourceType, policyRef, cancellationToken);
        var superseded = all.Where(c => c.SupersedesId is not null).Select(c => c.SupersedesId!.Value).ToHashSet();
        return all.Where(c => !superseded.Contains(c.Id)).ToList();
    }

    public async Task<IReadOnlyList<Cession>> CessionsFor(string sourceType, Guid policyRef, CancellationToken cancellationToken)
    {
        var stored = await db.Cessions.AsNoTracking().Include(c => c.Participants).Where(c => c.SourceType == sourceType && c.SourceId == policyRef)
            .ToListAsync(cancellationToken);

        // Cessions added in this unit of work count too.
        var added = db.ChangeTracker.Entries<Cession>().Where(e => e.State == EntityState.Added && e.Entity.SourceType == sourceType && e.Entity.SourceId == policyRef)
            .Select(e => e.Entity);
        return stored.Concat(added).OrderBy(c => c.CalculatedAt).ThenBy(c => c.Id).ToList();
    }

    public async Task<IReadOnlyList<Cession>> CessionsCalculated(string treatyCode, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        // The tenant's business days, not UTC days: a cession at 23:30 UTC on the 31st is the next month's in Johannesburg.
        var (start, end) = (StartOf(from), StartOf(to.AddDays(1)));
        return await db.Cessions.AsNoTracking().Where(c => c.TreatyCode == treatyCode && c.CalculatedAt >= start && c.CalculatedAt < end)
            .OrderBy(c => c.CalculatedAt).ThenBy(c => c.Id).ToListAsync(cancellationToken);
    }

    /// <summary>The instant a business day starts in the tenant's time zone (ADR-025).</summary>
    private DateTimeOffset StartOf(DateOnly day) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), businessDate.Zone), TimeSpan.Zero);

    public Task<ReinsuranceRecovery?> Recovery(Guid id, CancellationToken cancellationToken) =>
        db.Recoveries.Include(r => r.Participants).Include(r => r.Layers).Include(r => r.Reinstatements).AsSplitQuery().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    /// <summary>A claim's recovery under a proportional treaty (or one identified before V0179): one per claim and treaty.</summary>
    public async Task<ReinsuranceRecovery?> Recovery(string claimNumber, string treatyCode, CancellationToken cancellationToken) =>
        db.ChangeTracker.Entries<ReinsuranceRecovery>().Select(e => e.Entity)
            .FirstOrDefault(r => r.ClaimNumber == claimNumber && r.TreatyCode == treatyCode && r.OccurrenceKey == null)
        ?? await db.Recoveries.SingleOrDefaultAsync(r => r.ClaimNumber == claimNumber && r.TreatyCode == treatyCode && r.OccurrenceKey == null, cancellationToken);

    public async Task<IReadOnlyList<ReinstatementPremium>> ReinstatementPremiums(string treatyCode, int treatyVersion, string layerCode,
        CancellationToken cancellationToken) =>
        await db.Set<ReinstatementPremium>().AsNoTracking().Where(r => r.TreatyCode == treatyCode && r.TreatyVersion == treatyVersion && r.LayerCode == layerCode)
            .ToListAsync(cancellationToken);

    public Task<Cession?> CessionById(Guid id, CancellationToken cancellationToken) =>
        db.Cessions.AsNoTracking().Include(c => c.Participants).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Cession>> Cessions(CessionSearch search, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var query = db.Cessions.AsNoTracking().Include(c => c.Participants).AsSplitQuery();
        if (search.SourceDomain is { } domain && search.PolicyRef is { } policy)
        {
            var sourceType = Cession.SourceTypeOf(domain);
            query = query.Where(c => c.SourceType == sourceType && c.SourceId == policy);
        }

        if (search.TreatyCode is { } treaty)
        {
            query = query.Where(c => c.TreatyCode == treaty);
        }

        if (search.PeriodCode is { } period && DateOnly.TryParseExact(period + "-01", "yyyy-MM-dd", out var first))
        {
            var (start, end) = (StartOf(first), StartOf(first.AddMonths(1)));
            query = query.Where(c => c.CalculatedAt >= start && c.CalculatedAt < end);
        }

        if (afterId is { } after)
        {
            query = query.Where(c => c.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(c => c.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Bordereau>> Bordereaux(string? treatyCode, string? periodCode, BordereauStatus? status, Guid? afterId, int limit,
        CancellationToken cancellationToken)
    {
        var query = db.Bordereaux.AsNoTracking();
        if (treatyCode is not null)
        {
            query = query.Where(b => b.TreatyCode == treatyCode);
        }

        if (periodCode is not null)
        {
            query = query.Where(b => b.PeriodCode == periodCode);
        }

        if (status is { } s)
        {
            query = query.Where(b => b.Status == s);
        }

        if (afterId is { } after)
        {
            query = query.Where(b => b.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(b => b.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReinsuranceRecovery>> Recoveries(string? claimNumber, RecoveryStatus? status, Guid? afterId, int limit,
        CancellationToken cancellationToken)
    {
        var query = db.Recoveries.AsNoTracking().Include(r => r.Participants).Include(r => r.Layers).Include(r => r.Reinstatements).AsSplitQuery();
        if (claimNumber is not null)
        {
            query = query.Where(r => r.ClaimNumber == claimNumber);
        }

        if (status is { } s)
        {
            query = query.Where(r => r.Status == s);
        }

        if (afterId is { } after)
        {
            query = query.Where(r => r.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(r => r.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public Task<Bordereau?> Bordereau(Guid id, CancellationToken cancellationToken) => db.Bordereaux.SingleOrDefaultAsync(b => b.Id == id, cancellationToken);

    public Task<Bordereau?> Bordereau(string treatyCode, string periodCode, CancellationToken cancellationToken) =>
        db.Bordereaux.SingleOrDefaultAsync(b => b.TreatyCode == treatyCode && b.PeriodCode == periodCode, cancellationToken);

    public void Add(Cession cession) => db.Cessions.Add(cession);

    public void Add(ReinsuranceRecovery recovery) => db.Recoveries.Add(recovery);

    public void Add(Bordereau bordereau) => db.Bordereaux.Add(bordereau);

    public async Task<ExcessLossClaim?> LossClaim(Guid claimId, CancellationToken cancellationToken) =>
        db.ChangeTracker.Entries<ExcessLossClaim>().Select(e => e.Entity).FirstOrDefault(c => c.ClaimId == claimId)
        ?? await db.LossClaims.SingleOrDefaultAsync(c => c.ClaimId == claimId, cancellationToken);

    public async Task<IReadOnlyList<ExcessLossClaim>> LossClaimsOfEvent(string eventCode, CancellationToken cancellationToken)
    {
        // Tracked claims win over what is saved: a claim whose event code changed in this unit of work is where it is now.
        var stored = await db.LossClaims.Where(c => c.EventCode == eventCode).ToListAsync(cancellationToken);
        var tracked = db.ChangeTracker.Entries<ExcessLossClaim>().Select(e => e.Entity).ToList();
        return stored.Concat(tracked).DistinctBy(c => c.Id).Where(c => c.EventCode == eventCode).OrderBy(c => c.ClaimNumber, StringComparer.Ordinal).ToList();
    }

    public async Task<decimal> FacultativeRecovered(Guid claimId, CancellationToken cancellationToken) =>
        await (from r in db.Recoveries.AsNoTracking()
               join c in db.Cessions.AsNoTracking() on r.CessionId equals c.Id
               where r.ClaimId == claimId && c.ArrangementCode != null
               select r.Recoverable).SumAsync(cancellationToken);

    public async Task<IReadOnlyList<LayerRecovery>> LayerRecoveries(string treatyCode, int treatyVersion, string layerCode, CancellationToken cancellationToken)
    {
        var stored = await db.LayerRecoveries.Where(r => r.TreatyCode == treatyCode && r.TreatyVersion == treatyVersion && r.LayerCode == layerCode)
            .ToListAsync(cancellationToken);
        var added = db.ChangeTracker.Entries<LayerRecovery>().Where(e => e.State == EntityState.Added).Select(e => e.Entity)
            .Where(r => r.TreatyCode == treatyCode && r.TreatyVersion == treatyVersion && r.LayerCode == layerCode);
        return stored.Concat(added).DistinctBy(r => r.Id).ToList();
    }

    public async Task<IReadOnlyList<LayerRecovery>> LayerRecoveries(string? treatyCode, int? treatyVersion, string? occurrenceKey, Guid? afterId, int limit,
        CancellationToken cancellationToken)
    {
        var query = db.LayerRecoveries.AsNoTracking();
        if (treatyCode is not null)
        {
            query = query.Where(r => r.TreatyCode == treatyCode);
        }

        if (treatyVersion is { } version)
        {
            query = query.Where(r => r.TreatyVersion == version);
        }

        if (occurrenceKey is not null)
        {
            query = query.Where(r => r.OccurrenceKey == occurrenceKey);
        }

        if (afterId is { } after)
        {
            query = query.Where(r => r.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(r => r.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public void Add(ExcessLossClaim claim) => db.LossClaims.Add(claim);

    public void Add(LayerRecovery recovery) => db.LayerRecoveries.Add(recovery);
}

internal sealed class ReinsuranceCodes(ReinsuranceDbContext db) : IReinsuranceCodes
{
    public async Task<IReadOnlyList<(CessionRule Rule, TreatyTerms Treaty)>> ArrangementsFor(string productCode, DateOnly day, CancellationToken cancellationToken)
    {
        var rules = await InForce<CessionRules>(day).Where(r => r.Products.Contains(productCode)).OrderBy(r => r.RuleCode).ToListAsync(cancellationToken);
        var arrangements = new List<(CessionRule, TreatyTerms)>();
        foreach (var rule in rules)
        {
            if (await Treaty(rule.Treaty, day, cancellationToken) is { } treaty)
            {
                arrangements.Add((new CessionRule(rule.RuleCode, rule.Version, rule.Treaty, rule.Products, rule.AllocationBasis), treaty));
            }
        }

        return arrangements;
    }

    public async Task<TreatyTerms?> Treaty(string treatyCode, DateOnly day, CancellationToken cancellationToken) =>
        await InForce<TreatyDefinitions>(day).Where(t => t.TreatyCode == treatyCode).OrderByDescending(t => t.Version).FirstOrDefaultAsync(cancellationToken) is { } t
            ? Terms(t)
            : null;

    public async Task<TreatyTerms?> TreatyVersion(string treatyCode, int version, CancellationToken cancellationToken) =>
        await db.Set<TreatyDefinitions>().AsNoTracking().Where(t => t.TreatyCode == treatyCode && t.Version == version).FirstOrDefaultAsync(cancellationToken) is { } t
            ? Terms(t)
            : null;

    public Task<FacultativeArrangement?> FacultativeVersion(string arrangementCode, int version, CancellationToken cancellationToken) =>
        db.Set<FacultativeArrangements>().AsNoTracking().Where(f => f.ArrangementCode == arrangementCode && f.Version == version)
            .Select(f => new FacultativeArrangement(f.ArrangementCode, f.Version, f.RiskReference, f.Reinsurer, f.Share)).FirstOrDefaultAsync(cancellationToken);

    /// <summary>REI-010: the net loss definition only when the treaty states all three flags; there is no platform default (A-3).</summary>
    private static TreatyTerms Terms(TreatyDefinitions t) =>
        new(t.TreatyCode, t.Version, t.Type, t.Retention, t.Capacity, t.PeriodFrom, t.PeriodTo, TreatyParticipants.Read(t.Participants) ?? [],
            t is { DeductFacultative: { } facultative, DeductSalvageSubrogation: { } salvage, IncludeLossAdjustmentExpenses: { } expenses }
                ? new NetLossTerms(facultative, salvage, expenses)
                : null,
            t.IndexCode, t.IndexFranchisePct);

    public async Task<IReadOnlyList<TreatyLayer>> Layers(string treatyCode, int treatyVersion, DateOnly day, CancellationToken cancellationToken) =>
        (await InForce<TreatyLayers>(day).Where(l => l.Treaty == treatyCode && l.TreatyVersion == treatyVersion).ToListAsync(cancellationToken))
        .GroupBy(l => l.Code).Select(g => g.OrderByDescending(l => l.Version).First())
        .Select(l => new TreatyLayer(l.Code, l.LayerNo, l.Retention, l.OccurrenceLimit, l.AggregateLimit, l.AggregateDeductible, l.Currency,
            LayerReinstatements.Read(l) is { IsSuccess: true } terms ? terms.Value : null, LayerPremiums.Read(l) is { IsSuccess: true } premium ? premium.Value : null))
        .OrderBy(l => l.LayerNo).ToList();

    /// <summary>TODO(spec): of two values in force for one index and date, the later version's, then the higher code (OQ-248 item 10).</summary>
    public async Task<decimal?> IndexValue(string indexCode, DateOnly day, CancellationToken cancellationToken) =>
        await InForce<TreatyIndexValues>(day).Where(v => v.IndexCode == indexCode && v.ValueDate <= day)
            .OrderByDescending(v => v.ValueDate).ThenByDescending(v => v.EffectiveFrom).ThenByDescending(v => v.Code).Select(v => (decimal?)v.IndexValue)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<FacultativeArrangement?> Facultative(string riskReference, DateOnly day, CancellationToken cancellationToken) =>
        await InForce<FacultativeArrangements>(day).Where(f => f.RiskReference == riskReference).OrderBy(f => f.ArrangementCode)
            .Select(f => new FacultativeArrangement(f.ArrangementCode, f.Version, f.RiskReference, f.Reinsurer, f.Share)).FirstOrDefaultAsync(cancellationToken);

    public async Task<BordereauLayout?> Layout(string layoutCode, DateOnly day, CancellationToken cancellationToken) =>
        await InForce<BordereauxLayouts>(day).Where(l => l.LayoutCode == layoutCode).OrderByDescending(l => l.Version)
            .Select(l => new BordereauLayout(l.LayoutCode, l.Treaty, l.Fields, l.Frequency)).FirstOrDefaultAsync(cancellationToken);

    private IQueryable<T> InForce<T>(DateOnly day) where T : StaticRecord =>
        db.Set<T>().AsNoTracking().InForce(ReinsuranceStaticData.Descriptors.Single(d => d.EntityType == typeof(T)).Lifecycle, day);
}

/// <summary>
/// REI-004: a treaty version's participants as stored ([{"reinsurer": "RE-1", "share": 60}, ...]), in order: the first is the lead, the reinsurer adapter's
/// partner. Null when the JSON is not that shape (a share that isn't a number, say); the shares' own rules are <see cref="Participants.Problem"/>.
/// </summary>
internal static class TreatyParticipants
{
    public static IReadOnlyList<ParticipantShare>? Read(JsonElement participants)
    {
        if (participants.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var shares = new List<ParticipantShare>();
        foreach (var entry in participants.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("reinsurer", out var reinsurer) || reinsurer.ValueKind != JsonValueKind.String
                || !entry.TryGetProperty("share", out var share) || share.ValueKind != JsonValueKind.Number || !share.TryGetDecimal(out var pct))
            {
                return null;
            }

            shares.Add(new ParticipantShare(reinsurer.GetString()!, pct));
        }

        return shares;
    }
}

/// <summary>
/// REI-004: a treaty version names at least one participating reinsurer, each once, with a share above 0 and at most 100% to four decimals, and the shares
/// total exactly 100%. Checked when a draft is created or edited and on import, so the version that would be refused at cession is refused at setup;
/// approval is maker-checker as for any tier 1 static data.
/// TODO(spec): a participant isn't checked against the reinsurer register, or its status there (OQ-231 item 1.5).
/// </summary>
internal sealed class TreatyParticipantsValidator : IStaticRecordValidator
{
    public string Schema => ReinsuranceDbContext.SchemaName;

    public string Table => "cfg_treaty_definitions";

    public string Rules =>
        "participants is a list of {\"reinsurer\": code, \"share\": per cent}, the lead first: at least one, each reinsurer once (a code of at most 15 characters), "
        + "each share above 0 and at most 100 to four decimals, and the shares total exactly 100 (REI-004).";

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record)
    {
        if (record is not TreatyDefinitions treaty)
        {
            return new Dictionary<string, string[]>();
        }

        var problem = TreatyParticipants.Read(treaty.Participants) is { } shares
            ? Participants.Problem(shares)
            : "participants is a list of {\"reinsurer\": code, \"share\": per cent}.";
        return problem is null ? new Dictionary<string, string[]>() : new Dictionary<string, string[]> { ["participants"] = [problem] };
    }
}

/// <summary>REI-008: a layer's reinstatement terms as stored; the rates are a JSON list of percentages ([100, 50]).</summary>
internal static class LayerReinstatements
{
    public static IReadOnlyList<decimal>? Rates(JsonElement? rates)
    {
        if (rates is not { ValueKind: JsonValueKind.Array } list)
        {
            return rates is null or { ValueKind: JsonValueKind.Null } ? null : [-1m];
        }

        var read = new List<decimal>();
        foreach (var rate in list.EnumerateArray())
        {
            read.Add(rate.ValueKind == JsonValueKind.Number && rate.TryGetDecimal(out var pct) ? pct : -1m);
        }

        return read;
    }

    public static Result<ReinstatementTerms> Read(TreatyLayers layer) =>
        ReinstatementTerms.From(layer.Reinstatements, layer.ReinstatementsUnlimited, Rates(layer.ReinstatementRates), layer.ReinstatementProRataTime, layer.Premium);
}

/// <summary>
/// REI-008: a layer's reinstatement terms, when any is stated, are whole and consistent: the number of reinstatements or unlimited, one rate per
/// reinstatement (at least one when unlimited), the time flag and the layer's premium when it has reinstatements. Checked when a draft is created or
/// edited and on import; a layer that states none is accepted as a draft but parks when it would recover (A-3). Approval is maker-checker (tier 1).
/// </summary>
internal sealed class TreatyLayerReinstatementsValidator : IStaticRecordValidator
{
    public string Schema => ReinsuranceDbContext.SchemaName;

    public string Table => "cfg_treaty_layers";

    public string Rules =>
        "reinstatementsUnlimited is true or false; reinstatements is the number (0 to 100) when not unlimited, empty when unlimited; reinstatementRates is a list of "
        + "percentages of the layer's premium (0 to 1000, four decimals), one per reinstatement in order, or at least one when unlimited, the last applying to "
        + "every later reinstatement; reinstatementProRataTime and premium are stated when the layer has reinstatements (REI-008).";

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record)
    {
        if (record is not TreatyLayers layer
            || layer is { Reinstatements: null, ReinstatementsUnlimited: null, ReinstatementRates: null, ReinstatementProRataTime: null, Premium: null })
        {
            return new Dictionary<string, string[]>();
        }

        var terms = LayerReinstatements.Read(layer);
        return terms.IsSuccess ? new Dictionary<string, string[]>() : new Dictionary<string, string[]> { ["reinstatements"] = [terms.Error.Message] };
    }
}

/// <summary>REI-011, REI-012: a layer's minimum and deposit premium as stored; the instalments are a JSON list of {"dueDate", "pct"}.</summary>
internal static class LayerPremiums
{
    public static IReadOnlyList<(DateOnly? DueDate, decimal? Pct)>? Instalments(JsonElement? instalments)
    {
        if (instalments is not { ValueKind: JsonValueKind.Array } list)
        {
            return instalments is null or { ValueKind: JsonValueKind.Null } ? null : [(null, null)];
        }

        var read = new List<(DateOnly?, decimal?)>();
        foreach (var entry in list.EnumerateArray())
        {
            DateOnly? due = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("dueDate", out var d) && d.ValueKind == JsonValueKind.String
                            && DateOnly.TryParseExact(d.GetString(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                                System.Globalization.DateTimeStyles.None, out var date)
                ? date
                : null;
            decimal? pct = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("pct", out var p) && p.ValueKind == JsonValueKind.Number
                           && p.TryGetDecimal(out var value)
                ? value
                : null;
            read.Add((due, pct));
        }

        return read;
    }

    public static Result<LayerPremiumTerms> Read(TreatyLayers layer) =>
        LayerPremiumTerms.From(layer.DepositPremium, layer.MinimumPremium, layer.AdjustableRatePct, Instalments(layer.DepositInstalments));
}

/// <summary>
/// REI-011, REI-012: a layer's minimum and deposit premium, when any of it is stated, is whole and consistent: the deposit, the minimum, the adjustable
/// rate and an instalment schedule whose percentages total 100. Checked when a draft is created or edited and on import; a layer that states none is
/// accepted, and its premium can't be charged or adjusted until it does (A-3). Approval is maker-checker (tier 1).
/// </summary>
internal sealed class TreatyLayerPremiumValidator : IStaticRecordValidator
{
    public string Schema => ReinsuranceDbContext.SchemaName;

    public string Table => "cfg_treaty_layers";

    public string Rules =>
        "depositPremium and minimumPremium (amounts of at least 0), adjustableRatePct (0 to 1000, four decimals) and depositInstalments (a list of "
        + "{\"dueDate\": yyyy-MM-dd, \"pct\"} in order of due date, the percentages totalling 100) are stated together, or none of them (REI-011, REI-012).";

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record)
    {
        if (record is not TreatyLayers layer
            || layer is { DepositPremium: null, MinimumPremium: null, AdjustableRatePct: null, DepositInstalments: null })
        {
            return new Dictionary<string, string[]>();
        }

        var terms = LayerPremiums.Read(layer);
        return terms.IsSuccess ? new Dictionary<string, string[]>() : new Dictionary<string, string[]> { ["depositPremium"] = [terms.Error.Message] };
    }
}

/// <summary>REI-007: a treaty's stability clause names its index and its franchise percentage together, or neither.</summary>
internal sealed class TreatyIndexationValidator : IStaticRecordValidator
{
    public string Schema => ReinsuranceDbContext.SchemaName;

    public string Table => "cfg_treaty_definitions";

    public string Rules => "indexCode and indexFranchisePct (0 to 100) are given together for a stability clause, or neither (REI-007).";

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record) =>
        record is TreatyDefinitions treaty
        && new TreatyTerms(treaty.TreatyCode, treaty.Version, treaty.Type, treaty.Retention, treaty.Capacity, treaty.PeriodFrom, treaty.PeriodTo, [], null,
            treaty.IndexCode, treaty.IndexFranchisePct).IndexationProblem is { } problem
            ? new Dictionary<string, string[]> { ["indexCode"] = [problem] }
            : new Dictionary<string, string[]>();
}

internal sealed class ReinsuranceEventMapper : IDomainEventMapper
{
    private static Contracts.TechnicalAccountTotals Totals(AccountTotals t) =>
        new(t.CededPremium, t.DepositPremium, t.AdjustmentPremium, t.ReinstatementPremium, t.Recoveries, t.RecoveriesReturned, t.Balance);

    public IIntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        Domain.CessionCalculated e => new Contracts.CessionCalculated(e.CessionId, e.TreatyCode, e.SourceDomain, e.PolicyRef, e.CededSumInsured, e.CededPremium,
            e.PremiumChange, e.Currency, e.PeriodStart, e.PeriodEnd, e.RuleCode, e.RuleVersion, e.SupersedesId),
        Domain.RecoveryBilled e => new Contracts.RecoveryBilled(e.RecoveryId, e.ClaimNumber, e.TreatyCode, e.SourceDomain, e.Amount, e.Currency, e.BilledOn),
        Domain.RecoverySettled e => new Contracts.RecoverySettled(e.RecoveryId, e.ClaimNumber, e.TreatyCode, e.SourceDomain, e.Recoverable, e.Amount, e.Currency,
            e.SettledOn),
        Domain.BordereauSent e => new Contracts.BordereauSent(e.BordereauId, e.TreatyCode, e.PeriodCode, e.RowCount, e.PartnerRef),
        Domain.ReinstatementPremiumDue e => new Contracts.ReinstatementPremiumDue(e.RecoveryId, e.ClaimNumber, e.TreatyCode, e.TreatyVersion, e.OccurrenceKey,
            e.Premium, e.Currency, e.Lines.Select(l => new Contracts.ReinstatementPremiumLine(l.LayerCode, l.LayerNo, l.ReinstatementNo, l.AmountReinstated, l.RatePct,
                l.Premium)).ToList()),
        Domain.TechnicalAccountClosed e => new Contracts.TechnicalAccountClosed(e.AccountId, e.NoteNumber, e.NoteKind, e.TreatyCode, e.Reinsurer, e.PeriodCode,
            e.NoteDate, e.Currency, Totals(e.Totals)),
        Domain.TechnicalAccountReversed e => new Contracts.TechnicalAccountReversed(e.AccountId, e.NoteNumber, e.ReversalNoteNumber, e.TreatyCode, e.Reinsurer,
            e.PeriodCode, e.ReversedOn, e.Currency, Totals(e.Totals)),
        Domain.LayerOverRecoveryChanged e => new Contracts.LayerOverRecoveryChanged(e.LayerRecoveryId, e.TreatyCode, e.TreatyVersion, e.LayerCode, e.LayerNo,
            e.OccurrenceKey, e.Change, e.OverRecovered, e.Currency),
        _ => null,
    };
}
