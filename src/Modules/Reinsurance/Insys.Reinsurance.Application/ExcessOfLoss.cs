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
using System.Text.Json;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.General.Contracts;
using Insys.Reinsurance.Domain;

namespace Insys.Reinsurance.Application;

/// <summary>
/// REI-005, REI-006, REI-010 (OQ-231 slice 2; Ade's decisions record of 2 January 2027): a claim's change recalculates its occurrence, and the one it left,
/// under each excess of loss treaty its product is ceded to on its loss date, and what the occurrence's layers have become recoverable for is identified as
/// a recovery on that claim. A treaty without its net loss flags or layers is parked as configuration (ADR-022), as a treaty whose participants don't total
/// 100% is (OQ-231 item 1.8): no platform default (A-3).
/// TODO(spec): the treaty version is the one in force on the claim's loss date, and applies to losses occurring in its period (OQ-243 item 4).
/// TODO(spec): a claim in a currency other than the layers' parks until exchange rates apply (X1; OQ-243 item 6).
/// REI-007, REI-008 (OQ-231 slice 3): a treaty with a stability clause adjusts each layer's retention and limit per occurrence by the index, and a layer's
/// cover used by a recovery makes reinstatement premium due, recorded with the recovery and raised for the technical accounts of slice 4. A layer without
/// its reinstatement terms parks as configuration, and so does an occurrence whose index has no value on a date it needs (OQ-248).
/// </summary>
internal sealed class ExcessOfLossRecoveries(IReinsuranceRepository repository, IReinsuranceCodes codes, IGeneralCoInsurance coInsurance, ITenantContext tenant,
    IClock clock)
{
    private readonly Dictionary<(string Product, DateOnly Day), IReadOnlyList<(CessionRule Rule, TreatyTerms Treaty)>> _arrangements = [];

    /// <param name="previousOccurrence">The occurrence the claim left (its event code changed), recalculated too; null when it stayed.</param>
    /// <param name="pendingFacultative">What facultative arrangements recover on the claim in this unit of work, not saved yet.</param>
    public async Task<IReadOnlyList<ReinsuranceRecovery>> Recalculate(ExcessLossClaim trigger, string? previousOccurrence, decimal pendingFacultative,
        CancellationToken cancellationToken)
    {
        if (!trigger.Settled)
        {
            return [];
        }

        var found = new List<ReinsuranceRecovery>();
        var lossDate = trigger.LossDate!.Value;
        foreach (var (_, treaty) in await Arrangements(trigger.ProductCode!, lossDate, cancellationToken))
        {
            if (treaty.Type != TreatyTypes.ExcessOfLoss || lossDate < treaty.PeriodFrom || lossDate > treaty.PeriodTo)
            {
                continue;
            }

            var terms = ExcessOfLoss.Terms(treaty, await codes.Layers(treaty.TreatyCode, treaty.Version, lossDate, cancellationToken));
            if (terms.IsFailure)
            {
                throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyNotApplicable, terms.Error.Code);
            }

            var (netLoss, layers) = terms.Value;
            if (layers[0].Currency != trigger.Currency)
            {
                throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyNotApplicable, ReinsuranceErrorCodes.TreatyNotSupported);
            }

            var now = clock.UtcNow;
            foreach (var key in new[] { trigger.OccurrenceKey, previousOccurrence }.OfType<string>().Distinct(StringComparer.Ordinal))
            {
                var (occurrence, settledOn) = await Occurrence(key, trigger, treaty, netLoss, pendingFacultative, cancellationToken);
                var ratio = occurrence.Claims.Count > 0 && treaty.Indexation is { } indexation
                    ? await Ratio(indexation, treaty.PeriodFrom, settledOn!.Value, cancellationToken)
                    : null;
                foreach (var layer in layers)
                {
                    var rows = await repository.LayerRecoveries(treaty.TreatyCode, treaty.Version, layer.LayerCode, cancellationToken);
                    var row = rows.FirstOrDefault(r => r.OccurrenceKey == key);
                    if (row is null)
                    {
                        if (occurrence.Claims.Count == 0)
                        {
                            continue;
                        }

                        row = LayerRecovery.Start(Guid.CreateVersion7(), treaty.TreatyCode, treaty.Version, layer, key, occurrence.FirstLossDate);
                        repository.Add(row);
                    }

                    var indexed = ExcessOfLoss.Indexed(layer, ratio);
                    row.Recalculate(occurrence, ExcessOfLoss.LayerLoss(occurrence.UltimateNetLoss, indexed), Basis(occurrence, netLoss, ratio, indexed), now);
                }
            }

            // REI-006: the aggregate deductible and limit over every occurrence of the treaty version, in the order they happened.
            var parts = new List<(LayerRecovery Layer, decimal Amount)>();
            var reinstated = new List<(LayerRecovery Layer, TreatyLayer Terms, IReadOnlyList<ReinstatementLine> Lines)>();
            foreach (var layer in layers)
            {
                var rows = (await repository.LayerRecoveries(treaty.TreatyCode, treaty.Version, layer.LayerCode, cancellationToken))
                    .OrderBy(r => r.FirstLossDate).ThenBy(r => r.OccurrenceKey, StringComparer.Ordinal).ToList();
                var recoverable = ExcessOfLoss.Allocate(layer, rows.Select(r => r.LayerLoss).ToList());
                for (var i = 0; i < rows.Count; i++)
                {
                    rows[i].Allocate(recoverable[i], now);
                }

                if (rows.FirstOrDefault(r => r.OccurrenceKey == trigger.OccurrenceKey) is { ToIdentify: > 0 } mine)
                {
                    // REI-008: the cover used so far over the period, every occurrence's identified recoveries, decides which reinstatements this part uses.
                    parts.Add((mine, mine.ToIdentify));
                    reinstated.Add((mine, layer, Reinstatements.Premium(layer, layer.Reinstatements!, rows.Sum(r => r.Identified), mine.ToIdentify, mine.FirstLossDate,
                        treaty.PeriodFrom, treaty.PeriodTo)));
                }
            }

            if (parts.Count > 0)
            {
                var claim = new SettledClaim(trigger.SourceDomain, trigger.ClaimId, trigger.ClaimNumber, trigger.PolicyRef!.Value, trigger.IndemnityPaid + trigger.ExpensesPaid,
                    trigger.Currency!);
                var recovery = ReinsuranceRecovery.Occurrence(Guid.CreateVersion7(), claim, treaty, trigger.OccurrenceKey, parts);
                if (recovery.IsFailure)
                {
                    throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyNotApplicable, recovery.Error.Code);
                }

                recovery.Value.ReinstatementsDue(reinstated.Where(r => r.Lines.Count > 0).ToList(), now);
                found.Add(recovery.Value);
            }
        }

        return found;
    }

    /// <summary>
    /// An occurrence's claims under a treaty version: the claims sharing its event (or the one claim), settled, in the treaty's currency, whose product is
    /// ceded to the same treaty version on their own loss date.
    /// </summary>
    /// <returns>The occurrence, and its settlement date for the stability clause: the latest date any of its claims was last paid (its loss date for a
    /// claim last paid before V0183); null when it has no claims.</returns>
    private async Task<(OccurrenceLoss Occurrence, DateOnly? SettledOn)> Occurrence(string key, ExcessLossClaim trigger, TreatyTerms treaty, NetLossTerms netLoss,
        decimal pendingFacultative, CancellationToken cancellationToken)
    {
        DateOnly? settledOn = null;
        IReadOnlyList<ExcessLossClaim> members = key.StartsWith(ExcessOfLoss.EventPrefix, StringComparison.Ordinal)
            ? await repository.LossClaimsOfEvent(key[ExcessOfLoss.EventPrefix.Length..], cancellationToken)
            : key == trigger.OccurrenceKey ? [trigger] : [];
        var claims = new List<OccurrenceClaim>();
        foreach (var member in members.Where(m => m.Settled && m.Currency == trigger.Currency && m.OccurrenceKey == key))
        {
            var applies = (await Arrangements(member.ProductCode!, member.LossDate!.Value, cancellationToken))
                .Any(a => a.Treaty.TreatyCode == treaty.TreatyCode && a.Treaty.Version == treaty.Version);
            if (!applies)
            {
                continue;
            }

            var facultative = await repository.FacultativeRecovered(member.ClaimId, cancellationToken) + (member.ClaimId == trigger.ClaimId ? pendingFacultative : 0m);
            var paidOn = member.LastPaidOn ?? member.LossDate.Value;
            settledOn = settledOn is { } latest && latest > paidOn ? latest : paidOn;
            claims.Add(new OccurrenceClaim(member.ClaimNumber, member.LossDate.Value, member.IndemnityPaid, member.ExpensesPaid, member.SalvageRecovered, facultative,
                await OwnShare(member, cancellationToken)));
        }

        var eventCode = key.StartsWith(ExcessOfLoss.EventPrefix, StringComparison.Ordinal) ? key[ExcessOfLoss.EventPrefix.Length..] : null;
        return (ExcessOfLoss.Occurrence(key, eventCode, claims, netLoss), settledOn);
    }

    /// <summary>
    /// REI-007: the index at the base date (the treaty period's first day) and at the settlement date, each the latest value dated on or before the day; a
    /// missing value parks the delivery until the tenant enters it (ADR-022).
    /// </summary>
    private async Task<IndexationRatio> Ratio(TreatyIndexation indexation, DateOnly baseDate, DateOnly settledOn, CancellationToken cancellationToken)
    {
        async Task<decimal> ValueOn(DateOnly day) =>
            await codes.IndexValue(indexation.IndexCode, day, cancellationToken)
            ?? throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyIndexValueMissing,
                $"{indexation.IndexCode}:{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");

        return new IndexationRatio(indexation.IndexCode, baseDate, await ValueOn(baseDate), settledOn, await ValueOn(settledOn), indexation.FranchisePct);
    }

    /// <summary>The tenant's share of a General policy on the loss date (GEN-012, OQ-229); 100% when it isn't co-insured, and for Life.</summary>
    private async Task<decimal> OwnShare(ExcessLossClaim claim, CancellationToken cancellationToken) =>
        claim.SourceDomain == GeneralRatingSubjects.SourceDomain
        && await coInsurance.InEffect(tenant.RequireTenantId(), claim.PolicyRef!.Value, claim.LossDate!.Value, cancellationToken) is { } arrangement
            ? arrangement.OwnSharePct
            : 100m;

    private async Task<IReadOnlyList<(CessionRule Rule, TreatyTerms Treaty)>> Arrangements(string product, DateOnly day, CancellationToken cancellationToken)
    {
        if (!_arrangements.TryGetValue((product, day), out var arrangements))
        {
            arrangements = await codes.ArrangementsFor(product, day, cancellationToken);
            _arrangements[(product, day)] = arrangements;
        }

        return arrangements;
    }

    /// <summary>What the occurrence was calculated from (REI-002): the treaty's flags and each claim's figures.</summary>
    private static string Basis(OccurrenceLoss occurrence, NetLossTerms terms, IndexationRatio? ratio, TreatyLayer layer) => JsonSerializer.Serialize(new
    {
        netLoss = new
        {
            deductFacultative = terms.DeductFacultative, deductSalvageSubrogation = terms.DeductSalvageAndSubrogation,
            includeLossAdjustmentExpenses = terms.IncludeLossAdjustmentExpenses,
        },
        claims = occurrence.Claims.Select(c => new
        {
            claimNumber = c.Claim.ClaimNumber, lossDate = c.Claim.LossDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), indemnity = c.Claim.Indemnity,
            expenses = c.Claim.Expenses, salvageAndSubrogation = c.Claim.SalvageAndSubrogation, facultative = c.Claim.Facultative, ownSharePct = c.Claim.OwnSharePct,
            netLoss = c.NetLoss,
        }),
        ultimateNetLoss = occurrence.UltimateNetLoss,
        indexation = ratio is null
            ? null
            : new
            {
                indexCode = ratio.IndexCode, baseDate = ratio.BaseDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), baseValue = ratio.BaseValue,
                settlementDate = ratio.SettlementDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), settlementValue = ratio.SettlementValue,
                ratio = decimal.Round(ratio.Ratio, 10, MidpointRounding.AwayFromZero), franchisePct = ratio.FranchisePct, applied = ratio.Applies,
            },
        retention = layer.Retention,
        occurrenceLimit = layer.OccurrenceLimit,
    });
}
