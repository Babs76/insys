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

public enum PayerCreditMovementKind
{
    /// <summary>Part of the credit paid one of the payer's invoices, on request or automatically.</summary>
    Allocation,

    /// <summary>The payment was reversed: an allocation it made is taken back and its invoice reopens.</summary>
    AllocationReversal,

    /// <summary>Held for a refund request, which a second person approves and Payments pays out.</summary>
    Refund,

    /// <summary>The refund request ended unpaid (rejected, expired, withdrawn, or cancelled after its payout failed): its amount is credit again.</summary>
    RefundReturned,

    /// <summary>The payment was reversed: what the credit still holds is taken away.</summary>
    Reversal,
}

/// <summary>Entity PayerCreditMovement (billing.payer_credit_movement): one movement of a credit, numbered per credit. Insert-only.</summary>
public sealed class PayerCreditMovement : Entity<Guid>, ITenantScoped
{
    private PayerCreditMovement()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid CreditId { get; private set; }

    /// <summary>1 for the credit's first movement, then one more each: two writers of the same number can't both be saved, so a balance is never spent twice.</summary>
    public int MovementNo { get; private set; }

    public PayerCreditMovementKind Kind { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    /// <summary>The tenant's business date it was made on.</summary>
    public DateOnly MovementDate { get; private set; }

    /// <summary>Made by the tenant's automatic allocation (billing.cfg_credit_settings), not on anyone's request.</summary>
    public bool Automatic { get; private set; }

    public Guid? RequestedBy { get; private set; }

    /// <summary>For an allocation or its reversal: the invoice, its number and its account.</summary>
    public Guid? InvoiceId { get; private set; }

    public string? InvoiceNumber { get; private set; }

    public Guid? BillingAccountId { get; private set; }

    /// <summary>For a refund or its return: the refund request.</summary>
    public Guid? RefundRequestId { get; private set; }

    /// <summary>For an allocation's reversal: the allocation it reverses.</summary>
    public Guid? ReversesMovementId { get; private set; }

    public string? Reason { get; private set; }

    /// <summary>What it does to the balance: an allocation, a refund and a reversal take from it; their returns give back.</summary>
    public decimal Signed => Kind is PayerCreditMovementKind.AllocationReversal or PayerCreditMovementKind.RefundReturned ? Amount : -Amount;

    internal static PayerCreditMovement Create(Guid creditId, int number, PayerCreditMovementKind kind, decimal amount, string currency, DateOnly day, bool automatic,
        Guid? requestedBy, string? reason) => new()
    {
        Id = Guid.CreateVersion7(), CreditId = creditId, MovementNo = number, Kind = kind, Amount = amount, Currency = currency, MovementDate = day, Automatic = automatic,
        RequestedBy = automatic ? null : requestedBy, Reason = reason is null ? null : Guard.MaxLength(reason.Trim(), 500),
    };

    internal PayerCreditMovement ForInvoice(Invoice invoice)
    {
        (InvoiceId, InvoiceNumber, BillingAccountId) = (invoice.Id, Guard.MaxLength(invoice.InvoiceNumber, 20), invoice.BillingAccountId);
        return this;
    }

    internal PayerCreditMovement ForRefund(Guid refundId)
    {
        RefundRequestId = refundId;
        return this;
    }

    internal PayerCreditMovement Reversing(Guid movementId)
    {
        ReversesMovementId = movementId;
        return this;
    }
}

/// <summary>
/// The PayerCredit aggregate (billing.payer_credit): what a received payment left over once allocated, held as credit on the payer of the billing
/// account it came from, in the payment's currency (BIL-006; A-001 design note (e), decision A-2; OQ-233 slice 2). It is the payer's across all
/// their billing accounts, and remembers the account it came from, which a refund is paid from. It never expires: it stays until it is allocated
/// or refunded. A posted record: the credit and its movements are insert-only, and its balance is its amount less its movements; a movement is
/// corrected by a movement of its own (FIN-002, FIN-003).
/// </summary>
public sealed class PayerCredit : AggregateRoot<Guid>
{
    private readonly List<PayerCreditMovement> _movements = [];

    private PayerCredit()
    {
    }

    public Guid PayerPartyId { get; private set; }

    /// <summary>The billing account the overpaid payment paid: a refund of the credit is paid from it.</summary>
    public Guid SourceBillingAccountId { get; private set; }

    public Guid PaymentId { get; private set; }

    public string PaymentRef { get; private set; } = "";

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    /// <summary>The tenant's business date the credit was taken on.</summary>
    public DateOnly CreditDate { get; private set; }

    /// <summary>The product and organisation node of the record the payment paid, for scope (F103), as its receipt; null when it paid none.</summary>
    public string? ProductCode { get; private set; }

    public string? OrgNodeCode { get; private set; }

    public IReadOnlyList<PayerCreditMovement> Movements => _movements;

    /// <summary>What is left to allocate or refund.</summary>
    public decimal Balance => Amount + _movements.Sum(m => m.Signed);

    /// <summary>The payment it came from was reversed, so the credit was taken away.</summary>
    public bool Reversed => _movements.Any(m => m.Kind == PayerCreditMovementKind.Reversal);

    /// <summary>
    /// BIL-006: the excess of a received payment becomes a credit on the payer of the account it paid, in the payment's currency, on the business date.
    /// TODO(spec): nothing is posted for it: PAYMENT_RECEIVED already credited the whole payment to the receivable, so the credit is a credit balance there,
    /// and no posting rule moves it to a liability (OQ-247 item 8).
    /// </summary>
    public static Result<PayerCredit> Take(Guid id, Guid paymentId, string paymentRef, Guid payerPartyId, Guid sourceAccountId, decimal amount, string currency,
        DateOnly creditDate, string? productCode, string? orgNodeCode)
    {
        if (amount <= 0 || decimal.Round(amount, 2) != amount)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A credit is a positive amount to two decimal places.");
        }

        return new PayerCredit
        {
            Id = Guard.NotEmpty(id), PaymentId = Guard.NotEmpty(paymentId), PaymentRef = Guard.MaxLength(Guard.NotNullOrWhiteSpace(paymentRef), 25),
            PayerPartyId = Guard.NotEmpty(payerPartyId), SourceBillingAccountId = Guard.NotEmpty(sourceAccountId), Amount = amount,
            Currency = Guard.MaxLength(Guard.NotNullOrWhiteSpace(currency), 3), CreditDate = creditDate, ProductCode = productCode, OrgNodeCode = orgNodeCode,
        };
    }

    /// <summary>
    /// BIL-006: part of the credit pays an invoice of the same payer, on any of their accounts, in the credit's own currency only (OQ-233 slice 2: a credit
    /// never pays an amount due in another currency). Without an amount, as much as both the credit and the invoice allow. Never more than the credit
    /// holds, nor more than the invoice still asks for. The invoice takes it as it takes a payment's allocation.
    /// </summary>
    /// <param name="invoiceAccount">The account the invoice bills, whose payer must be the credit's.</param>
    public Result<decimal> Allocate(Invoice invoice, BillingAccount invoiceAccount, decimal? amount, bool automatic, Guid? requestedBy, DateOnly today, DateTimeOffset now)
    {
        if (Reversed)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "The payment this credit came from was reversed, so it has nothing to allocate.");
        }

        if (invoiceAccount.Id != invoice.BillingAccountId || invoiceAccount.PayerPartyId != PayerPartyId)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A credit pays only invoices of the same payer, on any of their accounts.");
        }

        if (invoice.Currency != Currency)
        {
            return Error.Validation(ErrorCodes.CurrencyMismatch, $"The credit is in {Currency} and the invoice in {invoice.Currency}; a credit never pays another currency.");
        }

        if (invoice.DocumentType != DocumentType.Invoice || invoice.Status is not (InvoiceStatus.Issued or InvoiceStatus.PartPaid or InvoiceStatus.Overdue)
            || invoice.Outstanding <= 0)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"{invoice.InvoiceNumber} asks for nothing, so no credit is allocated to it.");
        }

        var applied = amount ?? Math.Min(Balance, invoice.Outstanding);
        if (applied <= 0 || decimal.Round(applied, 2) != applied)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "An allocation is a positive amount to two decimal places.");
        }

        if (applied > Balance)
        {
            return Error.Validation(BillingErrorCodes.CreditBalanceExceeded, $"The credit has {Balance:0.00} {Currency} left; {applied:0.00} is more.");
        }

        if (applied > invoice.Outstanding)
        {
            return Error.Validation(BillingErrorCodes.CreditExceedsInvoice, $"{invoice.InvoiceNumber} asks for {invoice.Outstanding:0.00} {Currency}; {applied:0.00} is more.");
        }

        invoice.ApplyAllocation(applied, now);
        _movements.Add(Next(PayerCreditMovementKind.Allocation, applied, today, automatic, requestedBy, null).ForInvoice(invoice));
        return applied;
    }

    /// <summary>
    /// BIL-006, command RefundPayerCredit: part of the credit is refunded, with a second person's approval (REFUND, SRS-002), and paid out through Payments
    /// to the payer's verified bank account. The amount is held on the credit from the request, so it can't also be allocated; it comes back if the refund
    /// ends unpaid (<see cref="ReturnRefund"/>). The refund is of the account the credit came from, in the credit's currency.
    /// </summary>
    public Result<RefundRequest> RequestRefund(Guid refundId, BillingAccount sourceAccount, decimal amount, string reasonCode, Guid bankAccountId, string bankHash,
        Guid requestedBy, DateOnly today, DateTimeOffset now)
    {
        if (Reversed)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "The payment this credit came from was reversed, so it has nothing to refund.");
        }

        if (sourceAccount.Id != SourceBillingAccountId)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A credit is refunded from the account it came from.");
        }

        if (amount > Balance)
        {
            return Error.Validation(BillingErrorCodes.CreditBalanceExceeded, $"The credit has {Balance:0.00} {Currency} left; {amount:0.00} is more.");
        }

        var refund = RefundRequest.RequestCreditRefund(refundId, sourceAccount, Id, PayerPartyId, amount, Currency, reasonCode, bankAccountId, bankHash, requestedBy, now);
        if (refund.IsFailure)
        {
            return refund.Error;
        }

        _movements.Add(Next(PayerCreditMovementKind.Refund, amount, today, false, requestedBy, null).ForRefund(refundId));
        return refund;
    }

    /// <summary>A refund of the credit ended unpaid: its amount is credit again. Once per refund, so a redelivery changes nothing (false).</summary>
    public bool ReturnRefund(Guid refundId, string reason, DateOnly today)
    {
        var held = _movements.FirstOrDefault(m => m.Kind == PayerCreditMovementKind.Refund && m.RefundRequestId == refundId);
        if (held is null || _movements.Any(m => m.Kind == PayerCreditMovementKind.RefundReturned && m.RefundRequestId == refundId))
        {
            return false;
        }

        _movements.Add(Next(PayerCreditMovementKind.RefundReturned, held.Amount, today, false, null, reason).ForRefund(refundId));
        return true;
    }

    /// <summary>A refund of the credit is held: waiting for approval, approved, paying or paid (not returned).</summary>
    public bool RefundHeld => _movements.Any(m => m.Kind == PayerCreditMovementKind.Refund
        && !_movements.Any(r => r.Kind == PayerCreditMovementKind.RefundReturned && r.RefundRequestId == m.RefundRequestId));

    /// <summary>The allocations still standing, which a reversal of the payment takes back.</summary>
    public IReadOnlyList<PayerCreditMovement> StandingAllocations => _movements
        .Where(m => m.Kind == PayerCreditMovementKind.Allocation && !_movements.Any(r => r.ReversesMovementId == m.Id)).ToList();

    /// <summary>
    /// BIL-012, FIN-003: the payment the credit came from was reversed, so the money never was. Each allocation it made is reversed and its invoice reopens,
    /// as Payments reverses the payment's own allocations, then what the credit holds is taken away. A credit already refunded, or with a refund waiting,
    /// can't be unwound here: money has left or may leave, so this is refused and nothing changes (the caller parks it for a person). Once only.
    /// </summary>
    /// <param name="invoices">The invoices of <see cref="StandingAllocations"/>, by ID.</param>
    public Result ReversePayment(IReadOnlyDictionary<Guid, Invoice> invoices, string reason, DateOnly today)
    {
        if (Reversed)
        {
            return Result.Success();
        }

        if (RefundHeld)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "Part of this credit is refunded or waiting to be, so the payment's reversal can't take it back.");
        }

        var why = Guard.MaxLength(Guard.NotNullOrWhiteSpace(reason).Trim(), 500);
        foreach (var allocation in StandingAllocations)
        {
            if (!invoices.TryGetValue(allocation.InvoiceId!.Value, out var invoice))
            {
                return Error.NotFound(ErrorCodes.NotFound, $"Invoice {allocation.InvoiceNumber}, which the credit paid, was not found.");
            }

            invoice.ReverseAllocation(allocation.Amount, today);
            _movements.Add(Next(PayerCreditMovementKind.AllocationReversal, allocation.Amount, today, false, null, why).ForInvoice(invoice).Reversing(allocation.Id));
        }

        if (Balance > 0)
        {
            _movements.Add(Next(PayerCreditMovementKind.Reversal, Balance, today, false, null, why));
        }

        return Result.Success();
    }

    private PayerCreditMovement Next(PayerCreditMovementKind kind, decimal amount, DateOnly day, bool automatic, Guid? requestedBy, string? reason) =>
        PayerCreditMovement.Create(Id, _movements.Count == 0 ? 1 : _movements.Max(m => m.MovementNo) + 1, kind, amount, Currency, day, automatic, requestedBy, reason);
}

/// <summary>BIL-006 (OQ-233 slice 2): a payer's credit allocated automatically to their oldest amounts due, when the tenant turns it on.</summary>
public static class OldestDueFirst
{
    /// <summary>
    /// The credits, oldest first, pay the invoices, oldest due first (then oldest issued), each only in its own currency, until one or the other runs out.
    /// Each invoice must be of the credit's payer (<paramref name="accounts"/>). Returns the total allocated.
    /// </summary>
    public static decimal Allocate(IEnumerable<PayerCredit> credits, IEnumerable<Invoice> invoices, IReadOnlyDictionary<Guid, BillingAccount> accounts, DateOnly today,
        DateTimeOffset now)
    {
        var due = invoices.OrderBy(i => i.DueDate).ThenBy(i => i.IssueDate).ThenBy(i => i.Id).ToList();
        var total = 0m;
        foreach (var credit in credits.Where(c => !c.Reversed).OrderBy(c => c.CreditDate).ThenBy(c => c.Id))
        {
            foreach (var invoice in due.Where(i => i.Currency == credit.Currency && i.Outstanding > 0))
            {
                if (credit.Balance <= 0)
                {
                    break;
                }

                if (accounts.TryGetValue(invoice.BillingAccountId, out var account)
                    && credit.Allocate(invoice, account, null, automatic: true, null, today, now) is { IsSuccess: true } applied)
                {
                    total += applied.Value;
                }
            }
        }

        return total;
    }
}
