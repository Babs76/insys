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

/// <summary>A reinsurer's share of a treaty (or facultative arrangement), in per cent: one entry of the treaty's participants (REI-004).</summary>
public sealed record ParticipantShare(string Reinsurer, decimal SharePct);

/// <summary>
/// REI-004: a treaty's share is split across its participating reinsurers by percentage, totalling exactly 100%, and what it cedes and recovers is
/// calculated per participant. The participants are the treaty version's own list, in the order given; the first is the lead, as the reinsurer adapter
/// already treats it (OQ-231 slice 1).
/// TODO(spec): a share is per cent to four decimals, above 0 and at most 100, as co-insurance shares are (OQ-231 item 1.2).
/// TODO(spec): the amounts are split by the largest remainder: each participant's exact amount is cut down to the cent, and the cents left go one each to
/// the participants whose amounts lost most in the cut, the earlier listed first on a tie (so a lone cent goes to the lead on an even split). The parts
/// always total the whole and none is negative (OQ-231 item 1.3).
/// </summary>
public static class Participants
{
    /// <summary>A treaty participant is a reinsurer register code (reinsurance.mst_reinsurer_register.reinsurer_code, 15).</summary>
    public const int ReinsurerMaxLength = 15;

    /// <summary>A recorded part's reinsurer: a register code, or a facultative arrangement's reinsurer (80).</summary>
    public const int RecordedReinsurerMaxLength = 80;

    /// <summary>What is wrong with a participant list, in words, or null when it is valid.</summary>
    public static string? Problem(IReadOnlyList<ParticipantShare> participants)
    {
        if (participants.Count == 0)
        {
            return "A treaty names at least one participating reinsurer, with its share.";
        }

        foreach (var p in participants)
        {
            if (string.IsNullOrWhiteSpace(p.Reinsurer) || p.Reinsurer.Length > ReinsurerMaxLength)
            {
                return $"Each participant names its reinsurer's code, at most {ReinsurerMaxLength} characters.";
            }

            if (p.SharePct <= 0 || p.SharePct > 100 || decimal.Round(p.SharePct, 4) != p.SharePct)
            {
                return $"{p.Reinsurer}'s share is a per cent above 0 and at most 100, to four decimals at most.";
            }
        }

        if (participants.Select(p => p.Reinsurer).Distinct(StringComparer.Ordinal).Count() != participants.Count)
        {
            return "Each reinsurer participates once.";
        }

        var total = participants.Sum(p => p.SharePct);
        return total == 100m ? null : $"The participants' shares total {total:0.####}%, not exactly 100%.";
    }

    /// <summary>The participants checked: refused as a treaty that can't be applied when they are not valid (REI-004).</summary>
    public static Result<IReadOnlyList<ParticipantShare>> Checked(string treatyCode, IReadOnlyList<ParticipantShare> participants) =>
        Problem(participants) is { } problem
            ? Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, $"Treaty {treatyCode}'s participants can't be applied: {problem}")
            : Result<IReadOnlyList<ParticipantShare>>.Success(participants);

    /// <summary>
    /// <paramref name="amount"/> (to the cent, zero or more) split by the shares, which total 100%: by the largest remainder, so the parts total the amount
    /// exactly and each is within a cent of its exact share. In the participants' order.
    /// </summary>
    public static IReadOnlyList<decimal> Split(decimal amount, IReadOnlyList<ParticipantShare> participants)
    {
        if (amount < 0 || decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "An amount split across participants is zero or more, to the cent.");
        }

        var exact = participants.Select(p => amount * p.SharePct / 100m).ToArray();
        var parts = exact.Select(e => decimal.Floor(e * 100m) / 100m).ToArray();
        var cents = (int)((amount - parts.Sum()) * 100m);
        foreach (var i in Enumerable.Range(0, parts.Length).OrderByDescending(i => exact[i] - parts[i]).ThenBy(i => i).Take(cents))
        {
            parts[i] += 0.01m;
        }

        return parts;
    }
}

/// <summary>A participant's part of a cession (reinsurance.cession_participant): its share of what the cession cedes (REI-004). Never changed.</summary>
public sealed class CessionParticipant : Entity<Guid>, ITenantScoped
{
    private CessionParticipant()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid CessionId { get; private set; }

    /// <summary>The participant's place in the treaty's list, from 1; 1 is the lead.</summary>
    public int Sequence { get; private set; }

    public string Reinsurer { get; private set; } = "";

    public decimal SharePct { get; private set; }

    public decimal CededSumInsured { get; private set; }

    public decimal CededPremium { get; private set; }

    public string Currency { get; private set; } = "";

    /// <summary>The cession's ceded sum insured and premium split across the participants, in their order.</summary>
    internal static List<CessionParticipant> For(Guid cessionId, IReadOnlyList<ParticipantShare> participants, decimal cededSumInsured, decimal cededPremium,
        string currency)
    {
        var sumsInsured = Participants.Split(cededSumInsured, participants);
        var premiums = Participants.Split(cededPremium, participants);
        return participants.Select((p, i) => new CessionParticipant
        {
            Id = Guid.CreateVersion7(), CessionId = cessionId, Sequence = i + 1, Reinsurer = Guard.MaxLength(p.Reinsurer, Participants.RecordedReinsurerMaxLength),
            SharePct = p.SharePct, CededSumInsured = sumsInsured[i], CededPremium = premiums[i], Currency = currency,
        }).ToList();
    }
}

/// <summary>A participant's part of a recovery (reinsurance.recovery_participant): its share of what is recoverable (REI-004). Never changed.</summary>
public sealed class RecoveryParticipant : Entity<Guid>, ITenantScoped
{
    private RecoveryParticipant()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid RecoveryId { get; private set; }

    /// <summary>The participant's place in the list it was split by, from 1; 1 is the lead.</summary>
    public int Sequence { get; private set; }

    public string Reinsurer { get; private set; } = "";

    public decimal SharePct { get; private set; }

    public decimal Recoverable { get; private set; }

    public string Currency { get; private set; } = "";

    internal static List<RecoveryParticipant> For(Guid recoveryId, IReadOnlyList<ParticipantShare> participants, decimal recoverable, string currency)
    {
        var parts = Participants.Split(recoverable, participants);
        return participants.Select((p, i) => new RecoveryParticipant
        {
            Id = Guid.CreateVersion7(), RecoveryId = recoveryId, Sequence = i + 1, Reinsurer = Guard.MaxLength(p.Reinsurer, Participants.RecordedReinsurerMaxLength),
            SharePct = p.SharePct, Recoverable = parts[i], Currency = currency,
        }).ToList();
    }
}
