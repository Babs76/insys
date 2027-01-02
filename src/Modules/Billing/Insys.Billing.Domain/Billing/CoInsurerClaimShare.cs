/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing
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

namespace Insys.Billing.Domain.Billing;

/// <summary>Who owes whom a co-insurer's share of a claim (GEN-011), by the tenant's role on the loss date (decision A-1).</summary>
public enum CoInsurerClaimShareDirection
{
    /// <summary>The tenant leads: the follower owes it its share.</summary>
    Receivable,

    /// <summary>The tenant follows: it owes the lead its own share.</summary>
    Payable,
}

/// <summary>What an entry of a co-insurer's claim share records (GEN-011).</summary>
public enum CoInsurerClaimShareEntryType
{
    /// <summary>The share of a claim payment (the gross the claim paid): owed.</summary>
    ClaimPayment,

    /// <summary>The share of a recovery (salvage, subrogation): taken off what is owed.</summary>
    Recovery,
}

/// <summary>An entry of a co-insurer's claim share was recorded (GEN-011): for the co-insurer statements (GEN-013, slice 5) and for Finance.</summary>
public sealed record CoInsurerClaimShareRecorded(Guid EntryId, Guid CoInsurerPartyId, CoInsurerClaimShareDirection Direction, CoInsurerClaimShareEntryType EntryType,
    string SourceDomain, Guid PolicyRef, Guid ClaimRef, string ClaimNumber, DateOnly LossDate, Guid SourceId, decimal SharePct, decimal AmountAt100, decimal Amount,
    string Currency, DateOnly EntryDate, Guid? InvoiceId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>The claim an entry is about, as General's events give it: its policy, number, loss date, currency and scope.</summary>
public sealed record ClaimShareRef(Guid PolicyRef, Guid ClaimRef, string ClaimNumber, DateOnly LossDate, string Currency, string? ProductCode, string? OrgNodeCode);

/// <summary>
/// Aggregate CoInsurerClaimShare (billing.co_insurer_claim_share, V0189; GEN-011; Ade's decisions record of 2 January 2027, row "228 slice 3"): a
/// General claim on a co-insured policy is kept at 100%, and each co-insurer's share of what it paid and recovered is an entry here, by the
/// arrangement version in effect on the loss date. When the tenant leads, each follower owes its share of each claim payment, invoiced to it, less its
/// share of each recovery (RECEIVABLE). When the tenant follows, it owes the lead its own share of each payment, less its own share of each recovery
/// (PAYABLE). Insert-only: a correction is an entry of its own, never a change.
/// <para>
/// Each share is rounded to the cent, half away from zero, on its own for each co-insurer (TODO(spec): OQ-253 item 3, as OQ-242 item 3), so the
/// lead, the tenant when it leads, keeps any remainder: nothing is lost between the shares. A share that rounds to nothing makes no entry.
/// </para>
/// </summary>
public sealed class CoInsurerClaimShare : AggregateRoot<Guid>
{
    private CoInsurerClaimShare()
    {
    }

    /// <summary>The follower that owes its share (RECEIVABLE), or the lead the tenant owes its own (PAYABLE).</summary>
    public Guid CoInsurerPartyId { get; private set; }

    public CoInsurerClaimShareDirection Direction { get; private set; }

    public CoInsurerClaimShareEntryType EntryType { get; private set; }

    public string SourceDomain { get; private set; } = "";

    public Guid PolicyRef { get; private set; }

    /// <summary>The General claim.</summary>
    public Guid ClaimRef { get; private set; }

    public string ClaimNumber { get; private set; } = "";

    /// <summary>The claim's loss date, whose arrangement version the share is of.</summary>
    public DateOnly LossDate { get; private set; }

    /// <summary>What caused the entry: the claim payment (the Claims Framework's movement) or the recovery (General's recovery case).</summary>
    public Guid SourceId { get; private set; }

    /// <summary>The co-insurer's share (RECEIVABLE) or the tenant's own (PAYABLE), in per cent.</summary>
    public decimal SharePct { get; private set; }

    /// <summary>The claim payment (gross) or the recovery at 100%.</summary>
    public decimal AmountAt100 { get; private set; }

    /// <summary>The share of <see cref="AmountAt100"/>: positive for a claim payment, negative for a recovery.</summary>
    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    /// <summary>The business date the entry was recorded on.</summary>
    public DateOnly EntryDate { get; private set; }

    /// <summary>The invoice to the follower for its share of a claim payment; null on every other entry.</summary>
    public Guid? InvoiceId { get; private set; }

    /// <summary>The claim's product and organisation node, for scope (F103).</summary>
    public string? ProductCode { get; private set; }

    public string? OrgNodeCode { get; private set; }

    /// <summary>An amount at a share in per cent, to the cent, half away from zero, as General's ShareOf (OQ-228 item 3).</summary>
    public static decimal ShareOf(decimal amount, decimal pct) => Math.Round(amount * pct / 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// A co-insurer's entry for a claim payment or a recovery of <paramref name="amountAt100"/> (positive) at <paramref name="sharePct"/>; a recovery's
    /// share is taken off what is owed, so its amount is negative. Null when the share rounds to nothing. A follower's share of a claim payment is
    /// invoiced to it, so it names the invoice (<paramref name="invoiceId"/>); nothing else does.
    /// </summary>
    public static Result<CoInsurerClaimShare?> Record(Guid id, CoInsurerClaimShareDirection direction, CoInsurerClaimShareEntryType type, Guid coInsurer,
        ClaimShareRef claim, Guid sourceId, decimal sharePct, decimal amountAt100, Guid? invoiceId, DateOnly day, DateTimeOffset now)
    {
        if (amountAt100 <= 0 || decimal.Round(amountAt100, 2) != amountAt100 || sharePct is <= 0 or >= 100)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A claim share is of a positive amount to the cent, at a share above 0 and below 100%.");
        }

        if ((invoiceId is not null) != Invoiced(direction, type))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A follower's share of a claim payment is invoiced to it; nothing else is.");
        }

        var share = ShareOf(amountAt100, sharePct);
        if (share == 0)
        {
            return Result<CoInsurerClaimShare?>.Success(null);
        }

        var amount = type == CoInsurerClaimShareEntryType.Recovery ? -share : share;
        var entry = new CoInsurerClaimShare
        {
            Id = id, CoInsurerPartyId = Guard.NotEmpty(coInsurer), Direction = direction, EntryType = type, SourceDomain = "GENERAL", PolicyRef = claim.PolicyRef,
            ClaimRef = claim.ClaimRef, ClaimNumber = claim.ClaimNumber, LossDate = claim.LossDate, SourceId = sourceId, SharePct = sharePct, AmountAt100 = amountAt100,
            Amount = amount, Currency = claim.Currency, EntryDate = day, InvoiceId = invoiceId, ProductCode = claim.ProductCode, OrgNodeCode = claim.OrgNodeCode,
        };
        entry.Raise(new CoInsurerClaimShareRecorded(entry.Id, coInsurer, direction, type, entry.SourceDomain, claim.PolicyRef, claim.ClaimRef, claim.ClaimNumber,
            claim.LossDate, sourceId, sharePct, amountAt100, amount, claim.Currency, day, invoiceId, now));
        return entry;
    }

    /// <summary>Whether an entry of the direction and type is invoiced: a follower's share of a claim payment, when the tenant leads.</summary>
    public static bool Invoiced(CoInsurerClaimShareDirection direction, CoInsurerClaimShareEntryType type) =>
        direction == CoInsurerClaimShareDirection.Receivable && type == CoInsurerClaimShareEntryType.ClaimPayment;
}
