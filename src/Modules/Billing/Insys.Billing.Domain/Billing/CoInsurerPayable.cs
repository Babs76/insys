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

/// <summary>What an entry of a co-insurer's payable records (GEN-010, decision A-1).</summary>
public enum CoInsurerPayableEntryType
{
    /// <summary>The follower's share of an invoice's premium, less the lead fee on it.</summary>
    Premium,

    /// <summary>The follower's share of a credit note on such an invoice, and of its lead fee, taken back.</summary>
    PremiumCredit,

    /// <summary>The follower's share of the commission accrued on such an invoice, deducted.</summary>
    Commission,

    /// <summary>The follower's share of a clawback of that commission, given back.</summary>
    CommissionClawback,
}

/// <summary>An entry of a co-insurer's payable was recorded (GEN-010): for the co-insurer statements (GEN-013, slice 5) and for Finance.</summary>
public sealed record CoInsurerPayableRecorded(Guid EntryId, Guid CoInsurerPartyId, string SourceDomain, Guid PolicyRef, Guid InvoiceId, CoInsurerPayableEntryType EntryType,
    Guid SourceId, decimal SharePct, decimal LeadFeePct, decimal PremiumShare, decimal CommissionShare, decimal LeadFee, decimal Amount, string Currency, DateOnly EntryDate,
    DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// Aggregate CoInsurerPayable (billing.co_insurer_payable, V0178; GEN-010, decision A-1; Ade, 2 January 2027): when the tenant leads a co-insured
/// General policy it bills 100% and owes each follower its share of the premium, less its share of the commission paid on it and less the lead fee.
/// Each entry records one movement of one follower's payable, by the document that caused it; the payable is the sum of the entries' amounts.
/// Insert-only: a correction is an entry of its own (a credit note, a clawback), never a change.
/// <para>
/// Every entry's amount is its share of premium, less its share of commission, less its lead fee. A premium entry is positive, a credit entry
/// negative, a commission entry deducts and a clawback entry gives it back. Each figure is rounded to the cent, half away from zero, on its own for
/// each follower (TODO(spec): OQ-242 item 3), so the tenant, as lead, keeps any remainder: nothing is lost between the shares.
/// </para>
/// </summary>
public sealed class CoInsurerPayable : AggregateRoot<Guid>
{
    private CoInsurerPayable()
    {
    }

    /// <summary>The follower: a party holding Party's CO_INSURER role when the arrangement named it.</summary>
    public Guid CoInsurerPartyId { get; private set; }

    public string SourceDomain { get; private set; } = "";

    public Guid PolicyRef { get; private set; }

    /// <summary>The invoice the entry's premium was billed on.</summary>
    public Guid InvoiceId { get; private set; }

    public CoInsurerPayableEntryType EntryType { get; private set; }

    /// <summary>The document that caused the entry: the invoice, the credit note, the commission entitlement or the clawback.</summary>
    public Guid SourceId { get; private set; }

    /// <summary>The follower's share in per cent, of the arrangement version in effect on the invoice's due date.</summary>
    public decimal SharePct { get; private set; }

    /// <summary>The arrangement's lead fee in per cent of the follower's share of premium.</summary>
    public decimal LeadFeePct { get; private set; }

    /// <summary>The follower's share of premium: positive on a premium entry, negative on a credit entry, otherwise 0.</summary>
    public decimal PremiumShare { get; private set; }

    /// <summary>The follower's share of commission: positive on a commission entry, negative on a clawback entry, otherwise 0.</summary>
    public decimal CommissionShare { get; private set; }

    /// <summary>The lead fee on the share of premium, with the premium share's sign.</summary>
    public decimal LeadFee { get; private set; }

    /// <summary>The entry's effect on the follower's payable: <see cref="PremiumShare"/> less <see cref="CommissionShare"/> less <see cref="LeadFee"/>.</summary>
    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    /// <summary>The business date the entry was recorded on.</summary>
    public DateOnly EntryDate { get; private set; }

    /// <summary>The product and organisation node of the invoice, for scope (F103).</summary>
    public string? ProductCode { get; private set; }

    public string? OrgNodeCode { get; private set; }

    /// <summary>An amount at a share in per cent, to the cent, half away from zero, as General's ShareOf (OQ-228 item 3).</summary>
    public static decimal ShareOf(decimal amount, decimal pct) => Math.Round(amount * pct / 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// A follower's entry for a premium document: <paramref name="net"/> is the invoice's net premium (positive) or the credit note's (negative,
    /// <see cref="CoInsurerPayableEntryType.PremiumCredit"/>). The share of it, and the lead fee on that share, each to the cent.
    /// </summary>
    public static Result<CoInsurerPayable> ForPremium(Guid id, CoInsurerPayableEntryType type, Guid coInsurer, InvoiceRef invoice, Guid sourceId, decimal sharePct,
        decimal leadFeePct, decimal net, DateOnly day, DateTimeOffset now)
    {
        if (type is not (CoInsurerPayableEntryType.Premium or CoInsurerPayableEntryType.PremiumCredit) || (type == CoInsurerPayableEntryType.Premium) != (net > 0) || net == 0)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A premium entry is for an invoice's positive net premium, a credit entry for a credit note's.");
        }

        var premium = ShareOf(net, sharePct);
        var fee = Math.Sign(premium) * ShareOf(Math.Abs(premium), leadFeePct);
        return New(id, type, coInsurer, invoice, sourceId, sharePct, leadFeePct, premium, 0m, fee, day, now);
    }

    /// <summary>
    /// A follower's entry for commission on the invoice: <paramref name="commission"/> is what was accrued (positive, a deduction) or clawed back
    /// (negative, <see cref="CoInsurerPayableEntryType.CommissionClawback"/>), at the share of <paramref name="premiumEntry"/>: the invoice's premium
    /// entry for an accrual, the accrual's entry for a clawback.
    /// </summary>
    public static Result<CoInsurerPayable> ForCommission(Guid id, CoInsurerPayableEntryType type, CoInsurerPayable premiumEntry, Guid sourceId, decimal commission,
        DateOnly day, DateTimeOffset now)
    {
        var basis = type == CoInsurerPayableEntryType.Commission ? CoInsurerPayableEntryType.Premium : CoInsurerPayableEntryType.Commission;
        if (type is not (CoInsurerPayableEntryType.Commission or CoInsurerPayableEntryType.CommissionClawback) || (type == CoInsurerPayableEntryType.Commission) != (commission > 0)
            || commission == 0 || premiumEntry.EntryType != basis)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A commission entry is for commission accrued on an invoice with a premium entry, a clawback entry for commission given back.");
        }

        var invoice = new InvoiceRef(premiumEntry.InvoiceId, premiumEntry.SourceDomain, premiumEntry.PolicyRef, premiumEntry.Currency, premiumEntry.ProductCode, premiumEntry.OrgNodeCode);
        return New(id, type, premiumEntry.CoInsurerPartyId, invoice, sourceId, premiumEntry.SharePct, premiumEntry.LeadFeePct, 0m, ShareOf(commission, premiumEntry.SharePct),
            0m, day, now);
    }

    private static CoInsurerPayable New(Guid id, CoInsurerPayableEntryType type, Guid coInsurer, InvoiceRef invoice, Guid sourceId, decimal sharePct, decimal leadFeePct,
        decimal premium, decimal commission, decimal fee, DateOnly day, DateTimeOffset now)
    {
        var entry = new CoInsurerPayable
        {
            Id = id, CoInsurerPartyId = Guard.NotEmpty(coInsurer), SourceDomain = invoice.SourceDomain, PolicyRef = invoice.PolicyRef, InvoiceId = invoice.InvoiceId,
            EntryType = type, SourceId = sourceId, SharePct = sharePct, LeadFeePct = leadFeePct, PremiumShare = premium, CommissionShare = commission, LeadFee = fee,
            Amount = premium - commission - fee, Currency = invoice.Currency, EntryDate = day, ProductCode = invoice.ProductCode, OrgNodeCode = invoice.OrgNodeCode,
        };
        entry.Raise(new CoInsurerPayableRecorded(entry.Id, entry.CoInsurerPartyId, entry.SourceDomain, entry.PolicyRef, entry.InvoiceId, type, sourceId, sharePct, leadFeePct,
            premium, commission, fee, entry.Amount, entry.Currency, day, now));
        return entry;
    }
}

/// <summary>The invoice a co-insurer's payable entry belongs to: its policy, currency and scope.</summary>
public sealed record InvoiceRef(Guid InvoiceId, string SourceDomain, Guid PolicyRef, string Currency, string? ProductCode, string? OrgNodeCode);
