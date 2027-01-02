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

public enum ReceiptKind
{
    Receipt,

    /// <summary>The reversal of a receipt: a numbered record of its own, naming the receipt it reverses (BIL-012).</summary>
    Reversal,
}

/// <summary>What a payment received carries to its receipt (BIL-005), from Payments' payment.PaymentReceived.</summary>
/// <param name="PayerPartyId">The payment's counterparty, else the payer of the billing account it pays; null when neither is known.</param>
/// <param name="CollectingProviderCode">The collecting bank: the provider or bank the payment came through.</param>
public sealed record ReceivedPayment(Guid PaymentId, string PaymentRef, string Purpose, string? MethodCode, string? CollectingProviderCode, Guid? PayerPartyId,
    Guid? BillingAccountId, string? BusinessRefType, Guid? BusinessRefId, decimal Amount, string Currency, DateOnly ValueDate, string? Narration, string? ProductCode,
    string? OrgNodeCode);

/// <summary>A receipt was issued: the payer is told its number, date and amount through Communications (BIL-005). Raised only when the payer is known.</summary>
public sealed record ReceiptNoticeDue(Guid ReceiptId, string ReceiptNumber, Guid PayerPartyId, DateOnly ReceiptDate, decimal Amount, string Currency, string PaymentRef,
    string? ProductCode, string? OrgNodeCode, DateTimeOffset OccurredAt, string? FiscalReference = null) : IDomainEvent;

/// <summary>Entity ReceiptAllocation (billing.receipt_allocation): part of a receipt applied to an invoice, with the cover it pays for. Insert-only.</summary>
public sealed class ReceiptAllocation : Entity<Guid>, ITenantScoped
{
    private ReceiptAllocation()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid ReceiptId { get; private set; }

    /// <summary>Payments' allocation (payment.payment_allocation) this one records.</summary>
    public Guid AllocationId { get; private set; }

    public Guid InvoiceId { get; private set; }

    public string InvoiceNumber { get; private set; } = "";

    public string SourceDomain { get; private set; } = "";

    public Guid PolicyRef { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    /// <summary>The first day of cover the invoice bills (its earliest instalment's due date); null for an invoice of no instalment.</summary>
    public DateOnly? CoverFrom { get; private set; }

    /// <summary>The last day of cover the invoice bills; null for an invoice of no instalment.</summary>
    public DateOnly? CoverTo { get; private set; }

    internal static ReceiptAllocation Create(Guid receiptId, Guid allocationId, Guid invoiceId, string invoiceNumber, string sourceDomain, Guid policyRef, decimal amount,
        string currency, DateOnly? coverFrom, DateOnly? coverTo) => new()
    {
        Id = Guid.CreateVersion7(), ReceiptId = receiptId, AllocationId = allocationId, InvoiceId = invoiceId, InvoiceNumber = Guard.MaxLength(invoiceNumber, 20),
        SourceDomain = Guard.MaxLength(sourceDomain, 10), PolicyRef = policyRef, Amount = amount, Currency = currency, CoverFrom = coverFrom, CoverTo = coverTo,
    };
}

/// <summary>
/// The Receipt aggregate (billing.receipt): a numbered receipt for a payment received, dated the tenant's business date, with its narration,
/// collecting bank and allocations, cover dates included (BIL-005). A posted record: it is never changed or back-dated, only reversed by a
/// reversal receipt of its own and receipted again (BIL-012, FIN-002, FIN-003). Its allocations are added as Payments allocates the payment,
/// each an insert-only row; nothing on the receipt itself changes.
/// </summary>
public sealed class Receipt : AggregateRoot<Guid>
{
    private readonly List<ReceiptAllocation> _allocations = [];

    private Receipt()
    {
    }

    public string ReceiptNumber { get; private set; } = "";

    public ReceiptKind Kind { get; private set; }

    /// <summary>The tenant's business date it was issued on (BIL-012); the money's own date is <see cref="ValueDate"/>.</summary>
    public DateOnly ReceiptDate { get; private set; }

    public Guid PaymentId { get; private set; }

    public string PaymentRef { get; private set; } = "";

    public string Purpose { get; private set; } = "";

    public string? MethodCode { get; private set; }

    /// <summary>The collecting bank (BIL-005): the provider or bank the payment came through.</summary>
    public string? CollectingProviderCode { get; private set; }

    public Guid? PayerPartyId { get; private set; }

    public Guid? BillingAccountId { get; private set; }

    public string? BusinessRefType { get; private set; }

    public Guid? BusinessRefId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    public DateOnly ValueDate { get; private set; }

    public string Narration { get; private set; } = "";

    /// <summary>For a reversal: the receipt it reverses.</summary>
    public Guid? ReversesReceiptId { get; private set; }

    /// <summary>For a reversal: why the payment was reversed.</summary>
    public string? ReversalReason { get; private set; }

    /// <summary>The product and organisation node of the record it pays, for scope (F103); null when it pays none.</summary>
    public string? ProductCode { get; private set; }

    public string? OrgNodeCode { get; private set; }

    /// <summary>INT-009: the connector the receipt was sent to for fiscalisation, set when it is issued; null when receipts aren't fiscalised.</summary>
    public string? FiscalConnectorCode { get; private set; }

    public IReadOnlyList<ReceiptAllocation> Allocations => _allocations;

    /// <summary>
    /// Issues the receipt of a payment received (BIL-005), numbered in the receipts' unbroken sequence (X5) and dated <paramref name="receiptDate"/>, which must
    /// be the tenant's business date: a receipt is never back-dated, nor dated ahead (BIL-012). Without a narration, one is made from the purpose
    /// and the payment's reference. The payer, when known, is notified.
    /// </summary>
    public static async Task<Result<Receipt>> Issue(Guid id, IDocumentNumbers numbers, ReceivedPayment payment, DateOnly receiptDate, DateOnly businessDate, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (receiptDate != businessDate)
        {
            return Error.Validation(ErrorCodes.ValidationFailed,
                $"A receipt is dated the business date, {businessDate:yyyy-MM-dd}; {receiptDate:yyyy-MM-dd} is refused. A wrong receipt is reversed and receipted again.");
        }

        if (payment.Amount <= 0 || decimal.Round(payment.Amount, 2) != payment.Amount)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A receipt is for a positive amount to two decimal places.");
        }

        // X5: the number is taken once nothing can refuse the receipt.
        var receipt = New(id, await numbers.Take(NumberedDocumentTypes.Receipt, receiptDate, cancellationToken), ReceiptKind.Receipt, payment, receiptDate);
        // TODO(spec): BIL-005 names no default narration; one is made from the purpose and the payment's reference (OQ-233 item 1.4).
        receipt.Narration = string.IsNullOrWhiteSpace(payment.Narration)
            ? Guard.MaxLength($"{PurposeName(payment.Purpose)} payment {payment.PaymentRef}", 200)
            : Guard.MaxLength(payment.Narration.Trim(), 200);
        // INT-009 (Ade, 2 January 2027: receipts only where the jurisdiction requires it): the payer is told once the tax authority validated it.
        if (await numbers.Fiscalisation(NumberedDocumentTypes.Receipt, receiptDate, cancellationToken) is { } fiscal)
        {
            receipt.AwaitFiscalisation(fiscal, null, now);
            return receipt;
        }

        if (receipt.PayerPartyId is { } payer)
        {
            receipt.Raise(new ReceiptNoticeDue(receipt.Id, receipt.ReceiptNumber, payer, receiptDate, receipt.Amount, receipt.Currency, receipt.PaymentRef,
                receipt.ProductCode, receipt.OrgNodeCode, now));
        }

        return receipt;
    }

    /// <summary>
    /// BIL-005: Payments allocated part of the payment to an invoice. Recorded once per allocation, as an insert-only row; the receipt's own
    /// record is not changed. A reversal receipt takes none: what it reverses it copied when it was issued.
    /// </summary>
    public bool AddAllocation(Guid allocationId, Guid invoiceId, string invoiceNumber, string sourceDomain, Guid policyRef, decimal amount, string currency,
        DateOnly? coverFrom, DateOnly? coverTo)
    {
        if (Kind != ReceiptKind.Receipt || amount <= 0 || currency != Currency || _allocations.Any(a => a.AllocationId == allocationId))
        {
            return false;
        }

        _allocations.Add(ReceiptAllocation.Create(Id, allocationId, invoiceId, invoiceNumber, sourceDomain, policyRef, amount, currency, coverFrom, coverTo));
        return true;
    }

    /// <summary>
    /// BIL-012: the payment was reversed, so its receipt is reversed by a reversal receipt of its own, numbered and dated the business date,
    /// repeating the allocations it reverses. The receipt itself is never changed (FIN-002); a corrected receipt is a new payment's.
    /// </summary>
    public async Task<Result<Receipt>> Reverse(Guid id, IDocumentNumbers numbers, string reason, DateOnly businessDate, CancellationToken cancellationToken = default,
        DateTimeOffset? now = null)
    {
        if (Kind != ReceiptKind.Receipt)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"{ReceiptNumber} is a reversal; only a receipt is reversed.");
        }

        var why = Guard.MaxLength(Guard.NotNullOrWhiteSpace(reason).Trim(), 500);
        // X5: a reversal is a receipt, numbered in the receipts' sequence, once nothing can refuse it.
        var reversal = New(id, await numbers.Take(NumberedDocumentTypes.Receipt, businessDate, cancellationToken), ReceiptKind.Reversal, new ReceivedPayment(PaymentId, PaymentRef, Purpose, MethodCode, CollectingProviderCode, PayerPartyId,
            BillingAccountId, BusinessRefType, BusinessRefId, Amount, Currency, ValueDate, null, ProductCode, OrgNodeCode), businessDate);
        reversal.Narration = Guard.MaxLength($"Reversal of {ReceiptNumber}", 200);
        reversal.ReversesReceiptId = Id;
        reversal.ReversalReason = why;
        foreach (var allocation in _allocations)
        {
            reversal._allocations.Add(ReceiptAllocation.Create(reversal.Id, allocation.AllocationId, allocation.InvoiceId, allocation.InvoiceNumber, allocation.SourceDomain,
                allocation.PolicyRef, allocation.Amount, allocation.Currency, allocation.CoverFrom, allocation.CoverTo));
        }

        // INT-009: a reversal is a receipt, fiscalised as receipts are, naming the receipt it reverses.
        if (await numbers.Fiscalisation(NumberedDocumentTypes.Receipt, businessDate, cancellationToken) is { } fiscal)
        {
            reversal.AwaitFiscalisation(fiscal, Id, now ?? throw new ArgumentNullException(nameof(now), "A receipt's reversal that is fiscalised needs the time it is issued."));
        }

        return reversal;
    }

    /// <summary>INT-009: the receipt waits for the tax authority; the connector is asked to send it (through Integration).</summary>
    private void AwaitFiscalisation(FiscalisationRule fiscal, Guid? reverses, DateTimeOffset now)
    {
        FiscalConnectorCode = Guard.MaxLength(Guard.NotNullOrWhiteSpace(fiscal.ConnectorCode), 15);
        Raise(new FiscalisationRequested(Id, NumberedDocumentTypes.Receipt, ReceiptNumber, fiscal.Jurisdiction, FiscalConnectorCode, ReceiptDate, Currency, Amount, 0m, Amount, null,
            reverses, now));
    }

    private static Receipt New(Guid id, string number, ReceiptKind kind, ReceivedPayment payment, DateOnly receiptDate) => new()
    {
        Id = Guard.NotEmpty(id),
        ReceiptNumber = Guard.MaxLength(Guard.NotNullOrWhiteSpace(number), 20),
        Kind = kind,
        ReceiptDate = receiptDate,
        PaymentId = payment.PaymentId,
        PaymentRef = Guard.MaxLength(payment.PaymentRef, 25),
        Purpose = Guard.MaxLength(payment.Purpose, 15),
        MethodCode = payment.MethodCode is null ? null : Guard.MaxLength(payment.MethodCode, 15),
        CollectingProviderCode = payment.CollectingProviderCode is null ? null : Guard.MaxLength(payment.CollectingProviderCode, 15),
        PayerPartyId = payment.PayerPartyId,
        BillingAccountId = payment.BillingAccountId,
        BusinessRefType = payment.BusinessRefType is null ? null : Guard.MaxLength(payment.BusinessRefType, 30),
        BusinessRefId = payment.BusinessRefId,
        Amount = payment.Amount,
        Currency = Guard.MaxLength(payment.Currency, 3),
        ValueDate = payment.ValueDate,
        ProductCode = payment.ProductCode,
        OrgNodeCode = payment.OrgNodeCode,
    };

    private static string PurposeName(string purpose) => purpose switch
    {
        "PREMIUM" => "Premium",
        "RECOVERY" => "Recovery",
        _ => purpose.Length == 0 ? "Payment" : char.ToUpperInvariant(purpose[0]) + purpose[1..].ToLowerInvariant().Replace('_', ' '),
    };
}

/// <summary>
/// The tax authority's validation of a receipt that needed fiscalisation (INT-009; billing.receipt_fiscalisation). A receipt is never changed, so its
/// validation is a record of its own, insert-only. Once it exists the receipt is final and its payer is told of it, with the fiscal reference.
/// </summary>
public sealed class ReceiptFiscalisation : AggregateRoot<Guid>
{
    private ReceiptFiscalisation()
    {
    }

    public Guid ReceiptId { get; private set; }

    public string ReceiptNumber { get; private set; } = "";

    public string ConnectorCode { get; private set; } = "";

    public string FiscalReference { get; private set; } = "";

    public DateTimeOffset FiscalisedAt { get; private set; }

    /// <summary>The validation of a receipt sent to the connector; refused for a receipt that wasn't, or was sent to another.</summary>
    public static Result<ReceiptFiscalisation> Record(Receipt receipt, string connectorCode, string fiscalReference, DateTimeOffset fiscalisedAt, DateTimeOffset now)
    {
        if (receipt.FiscalConnectorCode is null || receipt.FiscalConnectorCode != connectorCode)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"{receipt.ReceiptNumber} was not sent to connector {connectorCode} for fiscalisation.");
        }

        var validation = new ReceiptFiscalisation
        {
            Id = Guid.CreateVersion7(), ReceiptId = receipt.Id, ReceiptNumber = receipt.ReceiptNumber, ConnectorCode = connectorCode,
            FiscalReference = Guard.MaxLength(Guard.NotNullOrWhiteSpace(fiscalReference), 60), FiscalisedAt = fiscalisedAt,
        };
        if (receipt.Kind == ReceiptKind.Receipt && receipt.PayerPartyId is { } payer)
        {
            validation.Raise(new ReceiptNoticeDue(receipt.Id, receipt.ReceiptNumber, payer, receipt.ReceiptDate, receipt.Amount, receipt.Currency, receipt.PaymentRef,
                receipt.ProductCode, receipt.OrgNodeCode, now, validation.FiscalReference));
        }
        else
        {
            validation.MarkChanged();
        }

        return validation;
    }
}

/// <summary>The cover an invoice's instalments pay for, shown on a receipt's allocation (BIL-005).</summary>
public static class ReceiptCover
{
    /// <summary>
    /// From the first instalment's due date to the day before the period after the last one's (twelve months over the periods a year), never past
    /// the schedule's end. TODO(spec): BIL-005 says "cover dates" without defining them; an instalment is read as covering its period (OQ-233 item 1.5).
    /// Null when the invoice bills no instalment (a recovery, a clawback, a premium brought from before migration).
    /// </summary>
    public static (DateOnly From, DateOnly To)? Of(IReadOnlyCollection<DateOnly> dueDates, int? periodsPerYear, DateOnly? scheduleEnd)
    {
        if (dueDates.Count == 0)
        {
            return null;
        }

        var from = dueDates.Min();
        var last = dueDates.Max();
        var to = periodsPerYear is > 0 and <= 12 ? last.AddMonths(12 / periodsPerYear.Value).AddDays(-1) : last;
        if (scheduleEnd is { } end && end < to)
        {
            to = end < last ? last : end;
        }

        return (from, to);
    }
}
