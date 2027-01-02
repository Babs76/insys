/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : General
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

namespace Insys.General.Domain.Policies;

// Co-insurance slice 1 (A-001 design note (c)) records the arrangement on the policy and its figures at the tenant's share. The rest follows in
// later slices (OQ-228, slice plan):
// Slice 2 (GEN-010, decision A-1; Ade, 2 January 2027): Billing bills 100% when the tenant leads and records each follower's payable (its share
// less its share of commission and the lead fee); it bills the tenant's own share only when it follows. Distribution's commission follows the billed
// basis, and when the tenant follows it is paid only if the arrangement says so (CommissionOnOwnShare). OQ-242.
// Slice 3 (GEN-011; Ade, 2 January 2027): claims are kept at 100% with each share by the arrangement on the loss date (Claims.ClaimShares); leading,
// each follower's share of a payment, less its share of recoveries, is owed and invoiced to it (Billing), and it is told at registration and at
// payment; following, the tenant owes the lead its own share. OQ-253.
// Reinsurance cedes only the tenant's share (GEN-012) from the arrangement on the issue and endorsement events (slice 4; OQ-229).
// TODO(spec): co-insurer statements per co-insurer and period (GEN-013).

/// <summary>A participant's role in a co-insurance arrangement (GEN-009): the one lead insurer, or a follower.</summary>
public enum CoInsuranceRole
{
    Lead,
    Follower,
}

/// <summary>A co-insurer's participation (GEN-009): a party holding the CO_INSURER role in Party, its role and its share in per cent.</summary>
public sealed record CoInsurerShare(Guid PartyId, CoInsuranceRole Role, decimal SharePct);

/// <summary>
/// A co-insurance arrangement as a quote or an endorsement states it (GEN-009, A-001 design note (c)): the tenant's own role and share, and every
/// other co-insurer with its role and share. The tenant is the lead or one of the followers; exactly one participant leads.
/// </summary>
/// <param name="LeadFeePct">
/// The lead fee (GEN-010; Ade, 2 January 2027): a per cent of each follower's share of premium the tenant keeps when it leads, deducted from the
/// follower's payable. Default 0. TODO(spec): a per cent of the follower's share of premium, not of 100% (OQ-242 item 2); only when the tenant leads.
/// </param>
/// <param name="CommissionOnOwnShare">
/// When the tenant follows, whether it pays the intermediary commission on its own share (GEN-010; Ade, 2 January 2027): the lead normally pays it,
/// so the default is no. Not set when the tenant leads, as it then pays commission on 100%.
/// </param>
public sealed record CoInsuranceTerms(CoInsuranceRole OwnRole, decimal OwnSharePct, IReadOnlyList<CoInsurerShare> CoInsurers, decimal LeadFeePct = 0m,
    bool CommissionOnOwnShare = false)
{
    /// <summary>
    /// Shares are per cent with at most four decimals (numeric(7,4), as every per cent General stores; OQ-228 item 2). TODO(spec): the scale
    /// isn't specified.
    /// </summary>
    public const int ShareScale = 4;

    /// <summary>The lead's share: the tenant's when it leads, otherwise the lead co-insurer's.</summary>
    public decimal LeadSharePct => OwnRole == CoInsuranceRole.Lead ? OwnSharePct : CoInsurers.Where(c => c.Role == CoInsuranceRole.Lead).Select(c => c.SharePct).FirstOrDefault();

    /// <summary>
    /// The checks of GEN-009: one lead among the tenant and the co-insurers, each co-insurer once, every share above 0 and below 100 with at most
    /// four decimals; the shares total exactly 100%; and no follower's share, the tenant's included when it follows, exceeds the lead's.
    /// </summary>
    public Result Check()
    {
        if (CoInsurers is null)
        {
            return Error.Validation(GeneralErrorCodes.CoInsuranceInvalid, "A co-insurance arrangement names its co-insurers (GEN-009).");
        }

        var shares = CoInsurers.Select(c => c.SharePct).Append(OwnSharePct).ToList();
        var leads = CoInsurers.Count(c => c.Role == CoInsuranceRole.Lead) + (OwnRole == CoInsuranceRole.Lead ? 1 : 0);
        if (CoInsurers.Count == 0 || leads != 1 || CoInsurers.Any(c => c.PartyId == Guid.Empty) || CoInsurers.Select(c => c.PartyId).Distinct().Count() != CoInsurers.Count
            || shares.Any(s => s <= 0 || s >= 100 || decimal.Round(s, ShareScale) != s))
        {
            return Error.Validation(GeneralErrorCodes.CoInsuranceInvalid,
                "A co-insurance arrangement has the tenant and at least one co-insurer, each co-insurer once, exactly one of them the lead, and every share above 0 and below 100%, to at most four decimals (GEN-009).");
        }

        // TODO(spec): a lead fee only when the tenant leads, and commission on its own share only when it follows (OQ-242 item 1).
        if (LeadFeePct < 0 || LeadFeePct >= 100 || decimal.Round(LeadFeePct, ShareScale) != LeadFeePct || (LeadFeePct != 0 && OwnRole != CoInsuranceRole.Lead)
            || (CommissionOnOwnShare && OwnRole != CoInsuranceRole.Follower))
        {
            return Error.Validation(GeneralErrorCodes.CoInsuranceInvalid,
                "A lead fee is a per cent from 0 to below 100, to at most four decimals, kept only when the tenant leads; commission on the tenant's own share is chosen only when it follows (GEN-010).");
        }

        if (shares.Sum() != 100m)
        {
            return Error.Validation(GeneralErrorCodes.CoInsuranceSharesNotWhole, $"The shares total {shares.Sum():0.####}%; they total exactly 100% (GEN-009).");
        }

        var lead = LeadSharePct;
        var followers = CoInsurers.Where(c => c.Role == CoInsuranceRole.Follower).Select(c => c.SharePct).ToList();
        if (OwnRole == CoInsuranceRole.Follower)
        {
            followers.Add(OwnSharePct);
        }

        return followers.Any(f => f > lead)
            ? Error.Validation(GeneralErrorCodes.CoInsuranceFollowerAboveLead, $"A follower's share is above the lead's {lead:0.####}%; no follower's share exceeds the lead's (GEN-009).")
            : Result.Success();
    }

    /// <summary>An amount at a share (GEN-010): to the cent, half away from zero. TODO(spec): the rounding isn't specified (OQ-228 item 3).</summary>
    public static decimal ShareOf(decimal amount, decimal sharePct) => Math.Round(amount * sharePct / 100m, 2, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Entity PolicyCoInsurance (general.policy_co_insurance, V0168): one version of the policy's co-insurance arrangement, in effect from its date until
/// the next version's (GEN-009). The first comes from the quote at issue; each later one from an approved CO_INSURANCE endorsement. Versions are
/// never changed. A policy without any is 100% own share (GEN-014).
/// </summary>
public sealed class PolicyCoInsurance : Entity<Guid>, ITenantScoped
{
    private readonly List<PolicyCoInsurer> _coInsurers = [];

    private PolicyCoInsurance()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid PolicyId { get; private set; }

    /// <summary>The version's order on the policy, from 1: of two versions from the same date, the later one is in effect.</summary>
    public int Sequence { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    /// <summary>The CO_INSURANCE endorsement that made this version; null for the arrangement the policy was issued or renewed with.</summary>
    public Guid? EndorsementId { get; private set; }

    public CoInsuranceRole OwnRole { get; private set; }

    public decimal OwnSharePct { get; private set; }

    /// <summary>The lead fee in per cent of each follower's share of premium (V0178; GEN-010): 0 unless the tenant leads.</summary>
    public decimal LeadFeePct { get; private set; }

    /// <summary>When the tenant follows, whether it pays commission on its own share (V0178; GEN-010).</summary>
    public bool CommissionOnOwnShare { get; private set; }

    public IReadOnlyList<PolicyCoInsurer> CoInsurers => _coInsurers;

    public CoInsuranceTerms Terms => new(OwnRole, OwnSharePct, _coInsurers.OrderBy(c => c.Role).ThenByDescending(c => c.SharePct).ThenBy(c => c.PartyId)
        .Select(c => new CoInsurerShare(c.PartyId, c.Role, c.SharePct)).ToList(), LeadFeePct, CommissionOnOwnShare);

    internal static PolicyCoInsurance Create(Guid policyId, int sequence, DateOnly effectiveFrom, Guid? endorsementId, CoInsuranceTerms terms)
    {
        var version = new PolicyCoInsurance
        {
            Id = Guid.CreateVersion7(), PolicyId = policyId, Sequence = sequence, EffectiveFrom = effectiveFrom, EndorsementId = endorsementId, OwnRole = terms.OwnRole,
            OwnSharePct = terms.OwnSharePct, LeadFeePct = terms.LeadFeePct, CommissionOnOwnShare = terms.CommissionOnOwnShare,
        };
        version._coInsurers.AddRange(terms.CoInsurers.Select(c => PolicyCoInsurer.Create(version.Id, c)));
        return version;
    }
}

/// <summary>Entity PolicyCoInsurer (general.policy_co_insurer, V0168): a co-insurer of one version of the arrangement, with its role and share.</summary>
public sealed class PolicyCoInsurer : Entity<Guid>, ITenantScoped
{
    private PolicyCoInsurer()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid ArrangementId { get; private set; }

    public Guid PartyId { get; private set; }

    public CoInsuranceRole Role { get; private set; }

    public decimal SharePct { get; private set; }

    internal static PolicyCoInsurer Create(Guid arrangementId, CoInsurerShare share) => new()
    {
        Id = Guid.CreateVersion7(), ArrangementId = arrangementId, PartyId = Guard.NotEmpty(share.PartyId), Role = share.Role, SharePct = share.SharePct,
    };
}
