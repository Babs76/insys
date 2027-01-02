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
using FluentValidation;
using Insys.Billing.Contracts;
using Insys.Billing.Domain.Billing;
using Insys.BuildingBlocks.Application;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Payments.Contracts;
using Microsoft.Extensions.Logging;

namespace Insys.Billing.Application;

/// <summary>Billing's receipts (billing.receipt, BIL-005, BIL-012): reads are checked against the caller's scope as they are loaded (F103).</summary>
public interface IReceiptRepository
{
    /// <summary>A receipt or reversal by ID, with its allocations; null outside the caller's scope.</summary>
    Task<Receipt?> Receipt(Guid id, CancellationToken cancellationToken);

    /// <summary>The receipt (not a reversal) of a payment, for consumers; unrestricted.</summary>
    Task<Receipt?> ReceiptOfPayment(Guid paymentId, CancellationToken cancellationToken);

    /// <summary>The reversal of a receipt, if it was reversed.</summary>
    Task<Receipt?> ReversalOf(Guid receiptId, CancellationToken cancellationToken);

    /// <summary>The reversals of these receipts, by the receipt each reverses.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> ReversalsOf(IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken);

    /// <summary>Receipts and reversals in the caller's scope, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<Receipt>> Receipts(ReceiptSearch search, Guid? afterId, int limit, CancellationToken cancellationToken);

    /// <summary>INT-009: the tax authority's validation of a receipt that needed fiscalisation, once it was validated.</summary>
    Task<ReceiptFiscalisation?> FiscalisationOf(Guid receiptId, CancellationToken cancellationToken);

    /// <summary>INT-009: the validations of these receipts, by receipt.</summary>
    Task<IReadOnlyDictionary<Guid, ReceiptFiscalisation>> FiscalisationsOf(IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken);

    void Add(Receipt receipt);

    void Add(ReceiptFiscalisation validation);
}

/// <summary>What a search of receipts filters on; each is optional.</summary>
/// <param name="From">The first receipt date, inclusive.</param>
/// <param name="To">The last receipt date, inclusive.</param>
public sealed record ReceiptSearch(Guid? PaymentId, Guid? PayerPartyId, Guid? BillingAccountId, DateOnly? From, DateOnly? To);

/// <param name="CoverFrom">The first day of cover the invoice bills; null for an invoice of no instalment.</param>
/// <param name="CoverTo">The last day of cover the invoice bills; null for an invoice of no instalment.</param>
public sealed record ReceiptAllocationView(Guid AllocationId, Guid InvoiceId, string InvoiceNumber, [property: OneOf("LIFE", "GENERAL", "HEALTH")] string SourceDomain,
    Guid PolicyRef, decimal Amount, string Currency, DateOnly? CoverFrom, DateOnly? CoverTo);

/// <summary>A receipt (BIL-005), or the reversal of one (BIL-012).</summary>
/// <param name="Kind">Receipt, or Reversal: a receipt's reversal, numbered and dated of its own, naming the receipt it reverses.</param>
/// <param name="ReceiptDate">The tenant's business date it was issued on; never back-dated (BIL-012).</param>
/// <param name="ValueDate">When the money was received, as the provider gave it.</param>
/// <param name="CollectingBank">The provider or bank the payment came through (payment.mst_payment_provider_and_bank_register); null for none recorded.</param>
/// <param name="ReversedByReceiptId">For a receipt: the reversal that reversed it; null while it stands.</param>
/// <param name="ReversesReceiptId">For a reversal: the receipt it reverses.</param>
/// <param name="ReversalReason">For a reversal: why the payment was reversed.</param>
/// <param name="Allocations">What it was applied to, with the cover each invoice bills; a reversal repeats those it reverses.</param>
/// <param name="FiscalStatus">INT-009: NOT_REQUIRED where the tenant's jurisdiction doesn't fiscalise receipts; PENDING until the tax authority validates it, when its payer isn't told yet; VALIDATED after.</param>
/// <param name="FiscalReference">INT-009: the tax authority's reference, once it validated the receipt.</param>
public sealed record ReceiptView(Guid Id, string ReceiptNumber, [property: OneOf("Receipt", "Reversal")] string Kind, DateOnly ReceiptDate, Guid PaymentId, string PaymentRef,
    [property: OneOf(PaymentPurposes.Premium, PaymentPurposes.Refund, PaymentPurposes.ClaimPayout, PaymentPurposes.Recovery, PaymentPurposes.Commission, PaymentPurposes.CaseRedress)] string Purpose,
    [property: CodeList("payment.ref_payment_methods", "method_code")] string? MethodCode,
    [property: CodeList("payment.mst_payment_provider_and_bank_register", "provider_code")] string? CollectingBank, Guid? PayerPartyId, Guid? BillingAccountId,
    [property: KnownValues(PaymentReferenceTypes.Invoice, "BILLING_ACCOUNT")] string? BusinessRefType, Guid? BusinessRefId, decimal Amount, string Currency, DateOnly ValueDate,
    string Narration, Guid? ReversedByReceiptId, Guid? ReversesReceiptId,
    string? ReversalReason, IReadOnlyList<ReceiptAllocationView> Allocations, [property: OneOf("NOT_REQUIRED", "PENDING", "VALIDATED")] string FiscalStatus = "NOT_REQUIRED",
    [property: KnownValues(Integration.Contracts.FiscalConnectors.Stub)] string? FiscalConnectorCode = null, string? FiscalReference = null, DateTimeOffset? FiscalisedAt = null)
{
    public static ReceiptView From(Receipt r, Guid? reversedBy, ReceiptFiscalisation? fiscalisation = null) => new(r.Id, r.ReceiptNumber, r.Kind.ToString(), r.ReceiptDate, r.PaymentId,
        r.PaymentRef, r.Purpose, r.MethodCode, r.CollectingProviderCode, r.PayerPartyId, r.BillingAccountId, r.BusinessRefType, r.BusinessRefId, r.Amount, r.Currency, r.ValueDate,
        r.Narration, reversedBy, r.ReversesReceiptId, r.ReversalReason,
        r.Allocations.OrderBy(a => a.Id).Select(a => new ReceiptAllocationView(a.AllocationId, a.InvoiceId, a.InvoiceNumber, a.SourceDomain, a.PolicyRef, a.Amount,
            a.Currency, a.CoverFrom, a.CoverTo)).ToList(),
        r.FiscalConnectorCode is null ? "NOT_REQUIRED" : fiscalisation is null ? "PENDING" : "VALIDATED", r.FiscalConnectorCode, fiscalisation?.FiscalReference,
        fiscalisation?.FiscalisedAt);
}

/// <summary>Query GetReceipt (BIL-005): a receipt or reversal in the caller's scope.</summary>
public sealed record GetReceipt(Guid ReceiptId) : IQuery<ReceiptView>;

/// <summary>Query ListReceipts (BIL-005): receipts and reversals, oldest first, by payment, payer, account and receipt date.</summary>
public sealed record ListReceipts(ReceiptSearch Search, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<ReceiptView>>;

public sealed class ListReceiptsValidator : AbstractValidator<ListReceipts>
{
    public ListReceiptsValidator() =>
        RuleFor(q => q.Search).Must(s => s.From is null || s.To is null || s.From <= s.To).WithMessage("from must not be after to.");
}

internal sealed class GetReceiptHandler(IReceiptRepository receipts) : IQueryHandler<GetReceipt, ReceiptView>
{
    public async Task<Result<ReceiptView>> Handle(GetReceipt query, CancellationToken cancellationToken)
    {
        if (await receipts.Receipt(query.ReceiptId, cancellationToken) is not { } receipt)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The receipt was not found.");
        }

        var reversal = receipt.Kind == ReceiptKind.Receipt ? await receipts.ReversalOf(receipt.Id, cancellationToken) : null;
        var fiscalisation = receipt.FiscalConnectorCode is null ? null : await receipts.FiscalisationOf(receipt.Id, cancellationToken);
        return ReceiptView.From(receipt, reversal?.Id, fiscalisation);
    }
}

internal sealed class ListReceiptsHandler(IReceiptRepository receipts) : IQueryHandler<ListReceipts, IReadOnlyList<ReceiptView>>
{
    public async Task<Result<IReadOnlyList<ReceiptView>>> Handle(ListReceipts query, CancellationToken cancellationToken)
    {
        var found = await receipts.Receipts(query.Search, query.AfterId, query.Limit, cancellationToken);
        var reversals = await receipts.ReversalsOf(found.Where(r => r.Kind == ReceiptKind.Receipt).Select(r => r.Id).ToList(), cancellationToken);
        var fiscalisations = await receipts.FiscalisationsOf(found.Where(r => r.FiscalConnectorCode is not null).Select(r => r.Id).ToList(), cancellationToken);
        return found.Select(r => ReceiptView.From(r, reversals.TryGetValue(r.Id, out var by) ? by : null, fiscalisations.GetValueOrDefault(r.Id))).ToList();
    }
}

/// <summary>
/// Receipting (BIL-005, BIL-012; OQ-233 slice 1). Every payment received becomes a numbered receipt dated the tenant's business date, with its
/// narration, collecting bank and payer, who is notified; Payments' allocations of it are added to it as they are made, with the cover dates of
/// the instalments each invoice bills; a reversed payment's receipt is reversed by a reversal receipt, the original never changed. One consumer
/// takes the three events, so a payment's are applied in order (ADR-022 decision 3); each is applied once (the inbox, and the records' own keys).
/// </summary>
public sealed class Receipting(IReceiptRepository receipts, IBillingRepository billing, IBillingCodes codes, IBusinessDate businessDate, IClock clock,
    ILogger<Receipting> logger) :
    IIntegrationEventHandler<PaymentReceived>,
    IIntegrationEventHandler<PaymentAllocated>,
    IIntegrationEventHandler<PaymentReversed>
{
    public async Task Handle(PaymentReceived received, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await receipts.ReceiptOfPayment(received.PaymentId, cancellationToken) is not null)
        {
            return;
        }

        var invoice = received.BusinessRefType == PaymentReferenceTypes.Invoice && received.BusinessRefId is { } invoiceId
            ? await billing.Invoice(invoiceId, cancellationToken)
            : null;
        var accountId = invoice?.BillingAccountId ?? (received.BusinessRefType == "BILLING_ACCOUNT" ? received.BusinessRefId : null);
        var account = accountId is { } id ? await billing.Account(id, cancellationToken) : null;
        // The account's scope when it bills a single product and node; an account billing several is visible to callers who see them all.
        var scopes = account?.Schedules.Select(s => (s.ProductCode, s.OrgNodeCode)).Distinct().ToList() ?? [];
        var (product, node) = invoice is not null ? (invoice.ProductCode, invoice.OrgNodeCode) : scopes.Count == 1 ? scopes[0] : (null, null);
        var payer = received.CounterpartyPartyId ?? account?.PayerPartyId;
        var today = businessDate.Today;
        var receipt = await Receipt.Issue(Guid.CreateVersion7(), billing, new ReceivedPayment(received.PaymentId,
                received.PaymentRef, received.Purpose, received.MethodCode, received.ProviderCode, payer, account?.Id, received.BusinessRefType, received.BusinessRefId,
                received.Amount, received.Currency, received.ValueDate, received.Narration, product, node),
            today, today, clock.UtcNow, cancellationToken);
        if (receipt.IsFailure)
        {
            throw new InvalidOperationException($"Payment {received.PaymentRef} could not be receipted: {receipt.Error.Code}.");
        }

        if (payer is null)
        {
            // TODO(spec): BIL-005 notifies the payer; a payment with no counterparty and no billing account has none to notify (OQ-233 item 1.6).
            logger.LogInformation("Receipt {ReceiptNumber} has no known payer to notify", receipt.Value.ReceiptNumber);
        }

        receipts.Add(receipt.Value);
    }

    public async Task Handle(PaymentAllocated allocated, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        // A payment received before receipts (V0172) has none; nothing is made up for it.
        if (await receipts.ReceiptOfPayment(allocated.PaymentId, cancellationToken) is not { } receipt
            || receipt.Allocations.Any(a => a.AllocationId == allocated.AllocationId))
        {
            return;
        }

        if (await billing.Invoice(allocated.InvoiceId, cancellationToken) is not { } invoice)
        {
            throw new InvalidOperationException($"Allocation {allocated.AllocationId} names an invoice Billing does not have.");
        }

        var cover = await Cover(invoice, cancellationToken);
        receipt.AddAllocation(allocated.AllocationId, invoice.Id, invoice.InvoiceNumber, invoice.SourceDomain, invoice.PolicyRef, allocated.Amount, allocated.Currency,
            cover?.From, cover?.To);
    }

    public async Task Handle(PaymentReversed reversed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (reversed.Direction != "IN" || await receipts.ReceiptOfPayment(reversed.PaymentId, cancellationToken) is not { } receipt
            || await receipts.ReversalOf(receipt.Id, cancellationToken) is not null)
        {
            return;
        }

        var today = businessDate.Today;
        var reversal = await receipt.Reverse(Guid.CreateVersion7(), billing, reversed.Reason, today, cancellationToken, clock.UtcNow);
        if (reversal.IsFailure)
        {
            throw new InvalidOperationException($"Receipt {receipt.ReceiptNumber} could not be reversed: {reversal.Error.Code}.");
        }

        receipts.Add(reversal.Value);
    }

    /// <summary>The cover the invoice's instalments pay for (<see cref="ReceiptCover"/>); null for an invoice of no instalment.</summary>
    private async Task<(DateOnly From, DateOnly To)?> Cover(Invoice invoice, CancellationToken cancellationToken)
    {
        if (await billing.Account(invoice.BillingAccountId, cancellationToken) is not { } account
            || account.Schedules.FirstOrDefault(s => s.Instalments.Any(i => i.InvoiceId == invoice.Id)) is not { } schedule)
        {
            return null;
        }

        var frequency = await codes.Frequency(schedule.Frequency, businessDate.Today, cancellationToken);
        return ReceiptCover.Of(schedule.Instalments.Where(i => i.InvoiceId == invoice.Id).Select(i => i.DueDate).ToList(), frequency?.PeriodsPerYear, schedule.EndDate);
    }
}
