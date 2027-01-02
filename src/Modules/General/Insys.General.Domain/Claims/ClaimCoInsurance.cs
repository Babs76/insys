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
using Insys.General.Domain.Policies;

namespace Insys.General.Domain.Claims;

/// <summary>
/// One participant's share of a claim figure (GEN-011): the tenant (<paramref name="PartyId"/> null) or a co-insurer, its role and share in per cent,
/// and the amount.
/// </summary>
public sealed record ClaimShare(Guid? PartyId, CoInsuranceRole Role, decimal SharePct, decimal Amount);

/// <summary>
/// Co-insurance slice 3 (GEN-011; A-001 design note (c); Ade's decisions record of 2 January 2027, row "228 slice 3"; OQ-228 slice 3, OQ-253): a claim
/// on a co-insured policy keeps its reserves, settlement and recoveries at 100%, and each participant's share of each figure is by the arrangement
/// version in effect on the loss date. TODO(spec): the loss date's version, not the notification's or the payment's (OQ-253 item 1).
/// </summary>
public static class ClaimShares
{
    /// <summary>
    /// Each participant's share of an amount at 100%, the tenant's first: every participant but the lead gets its share to the cent, half away from zero
    /// (<see cref="CoInsuranceTerms.ShareOf"/>), and the lead keeps what remains, so the shares add up to the amount exactly. TODO(spec): the lead keeps
    /// the remainder, as the tenant as lead does of each premium figure (OQ-242 item 3; OQ-253 item 3).
    /// </summary>
    public static IReadOnlyList<ClaimShare> Of(decimal amount, CoInsuranceTerms terms)
    {
        var shares = new List<ClaimShare> { new(null, terms.OwnRole, terms.OwnSharePct, 0m) };
        shares.AddRange(terms.CoInsurers.Select(c => new ClaimShare(c.PartyId, c.Role, c.SharePct, 0m)));
        var followers = shares.Select(s => s.Role == CoInsuranceRole.Lead ? s : s with { Amount = CoInsuranceTerms.ShareOf(amount, s.SharePct) }).ToList();
        var remainder = amount - followers.Where(s => s.Role != CoInsuranceRole.Lead).Sum(s => s.Amount);
        return followers.Select(s => s.Role == CoInsuranceRole.Lead ? s with { Amount = remainder } : s).ToList();
    }
}

/// <summary>
/// GEN-011 (Ade's decisions record of 2 January 2027, row "228 slice 3"): a follower's loss notice at registration, so it can reserve: the claim, its
/// loss date, the policy, the follower's share, and the reserve at 100% and the follower's share of it. Requested as CO_INSURER_LOSS_NOTICE.
/// </summary>
public sealed record CoInsurerLossNoticeDue(Guid ClaimId, string ClaimNumber, string PolicyNumber, DateOnly LossDate, Guid CoInsurerPartyId, decimal SharePct, decimal Reserve,
    decimal ReserveShare, string Currency, string? ProductCode, string? OrgNodeCode, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// GEN-011 (Ade's decisions record of 2 January 2027, row "228 slice 3"): a follower's notice at payment, with the amount it owes: the claim, its loss
/// date, the policy, the follower's share, the amount paid at 100% and the follower's share of it. Requested as CO_INSURER_CLAIM_PAID.
/// </summary>
public sealed record CoInsurerClaimPaidNoticeDue(Guid ClaimId, string ClaimNumber, string PolicyNumber, DateOnly LossDate, Guid CoInsurerPartyId, decimal SharePct,
    decimal AmountPaid, decimal AmountOwed, string Currency, DateOnly PaidOn, string? ProductCode, string? OrgNodeCode, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>GEN-011: the co-insurers' loss notices of a General claim (Ade's decisions record of 2 January 2027, row "228 slice 3").</summary>
public static class CoInsurerNotices
{
    /// <summary>
    /// The followers a claim's notices go to: each co-insurer, when the tenant leads on the loss date. TODO(spec): when the tenant follows, the lead
    /// handles the claim and tells the market, so the tenant sends none (OQ-253 item 5). None for a policy without an arrangement (GEN-014).
    /// </summary>
    public static IReadOnlyList<CoInsurerShare> Followers(CoInsuranceTerms? arrangement) =>
        arrangement is { OwnRole: CoInsuranceRole.Lead } ? arrangement.CoInsurers.Where(c => c.Role == CoInsuranceRole.Follower).ToList() : [];
}
