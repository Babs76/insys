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
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Party.Contracts;
using Insys.Payments.Contracts;

namespace Insys.Billing.Application;

/// <summary>Payers' credits (billing.payer_credit, BIL-006): reads are checked against the caller's scope as they are loaded (F103); consumers are unrestricted.</summary>
public interface IPayerCreditRepository
{
    /// <summary>A credit by ID, with its movements; null outside the caller's scope unless <paramref name="unrestricted"/>.</summary>
    Task<PayerCredit?> Credit(Guid id, bool unrestricted, CancellationToken cancellationToken);

    /// <summary>The credit a payment's excess became, for consumers; unrestricted.</summary>
    Task<PayerCredit?> CreditOfPayment(Guid paymentId, CancellationToken cancellationToken);

    /// <summary>The payer's credits in a currency that still hold something, oldest first; unrestricted.</summary>
    Task<IReadOnlyList<PayerCredit>> OpenCredits(Guid payerPartyId, string currency, CancellationToken cancellationToken);

    /// <summary>Credits in the caller's scope, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<PayerCredit>> Credits(PayerCreditSearch search, Guid? afterId, int limit, CancellationToken cancellationToken);

    /// <summary>The payer's invoices in a currency that still ask for something (issued, part paid or overdue), on any of their accounts; unrestricted.</summary>
    Task<IReadOnlyList<Invoice>> OpenInvoicesOfPayer(Guid payerPartyId, string currency, CancellationToken cancellationToken);

    /// <summary>The payer's billing accounts; unrestricted.</summary>
    Task<IReadOnlyList<BillingAccount>> AccountsOfPayer(Guid payerPartyId, CancellationToken cancellationToken);

    void Add(PayerCredit credit);
}

/// <summary>What a search of credits filters on; each is optional.</summary>
/// <param name="BillingAccountId">The account a credit came from.</param>
/// <param name="Open">True for credits that still hold something, false for those that hold nothing.</param>
public sealed record PayerCreditSearch(Guid? PayerPartyId, Guid? BillingAccountId, Guid? PaymentId, string? Currency, bool? Open);

/// <summary>One movement of a payer's credit (BIL-006), oldest first.</summary>
/// <param name="Kind">
/// Allocation (paid one of the payer's invoices), AllocationReversal (the payment was reversed and the invoice reopened), Refund (held for a refund
/// request), RefundReturned (the refund ended unpaid) or Reversal (the payment was reversed and the credit taken away).
/// </param>
/// <param name="Automatic">Made by the tenant's automatic allocation to the oldest amount due, not on anyone's request.</param>
/// <param name="RequestedBy">The user who asked for it; null for an automatic one or one the system made.</param>
public sealed record PayerCreditMovementView(Guid Id, int MovementNo,
    [property: OneOf("Allocation", "AllocationReversal", "Refund", "RefundReturned", "Reversal")] string Kind, decimal Amount, string Currency, DateOnly MovementDate,
    bool Automatic, Guid? RequestedBy, Guid? InvoiceId, string? InvoiceNumber, Guid? BillingAccountId, Guid? RefundRequestId, Guid? ReversesMovementId, string? Reason);

/// <summary>A payer's credit (BIL-006): what a received payment left over once allocated, on the payer across their billing accounts. It never expires.</summary>
/// <param name="SourceBillingAccountId">The account the overpaid payment paid, which a refund of the credit is paid from.</param>
/// <param name="CreditDate">The tenant's business date it was taken on.</param>
/// <param name="Balance">What is left to allocate or refund: the amount less its movements.</param>
/// <param name="Status">Open while it holds something, Used once it holds nothing, Reversed when its payment was reversed.</param>
/// <param name="Movements">Its history, oldest first.</param>
public sealed record PayerCreditView(Guid Id, Guid PayerPartyId, Guid SourceBillingAccountId, Guid PaymentId, string PaymentRef, decimal Amount, string Currency,
    DateOnly CreditDate, decimal Balance, [property: OneOf("Open", "Used", "Reversed")] string Status, IReadOnlyList<PayerCreditMovementView> Movements)
{
    public static PayerCreditView From(PayerCredit c) => new(c.Id, c.PayerPartyId, c.SourceBillingAccountId, c.PaymentId, c.PaymentRef, c.Amount, c.Currency,
        c.CreditDate, c.Balance, c.Reversed ? "Reversed" : c.Balance > 0 ? "Open" : "Used",
        c.Movements.OrderBy(m => m.MovementNo).Select(m => new PayerCreditMovementView(m.Id, m.MovementNo, m.Kind.ToString(), m.Amount, m.Currency, m.MovementDate,
            m.Automatic, m.RequestedBy, m.InvoiceId, m.InvoiceNumber, m.BillingAccountId, m.RefundRequestId, m.ReversesMovementId, m.Reason)).ToList());
}

/// <summary>Query GetPayerCredit (BIL-006): a credit in the caller's scope, with its history.</summary>
public sealed record GetPayerCredit(Guid CreditId) : IQuery<PayerCreditView>;

/// <summary>Query ListPayerCredits (BIL-006): credits, oldest first, by payer, source account, payment, currency and whether they still hold something.</summary>
public sealed record ListPayerCredits(PayerCreditSearch Search, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<PayerCreditView>>;

/// <summary>Command AllocatePayerCredit (BIL-006): part of a credit pays an invoice of the same payer, in the same currency; without an amount, as much as both allow.</summary>
public sealed record AllocatePayerCredit(Guid CreditId, Guid InvoiceId, decimal? Amount) : ICommand<PayerCreditView>;

/// <summary>Command RefundPayerCredit (BIL-006): part of a credit refunded to the payer's verified bank account, once a second person approves (REFUND).</summary>
public sealed record RefundPayerCredit(Guid CreditId, decimal Amount, string ReasonCode, Guid BankAccountId) : ICommand<RefundView>;

public sealed class ListPayerCreditsValidator : AbstractValidator<ListPayerCredits>
{
    public ListPayerCreditsValidator() =>
        RuleFor(q => q.Search.Currency).Length(3).When(q => q.Search.Currency is not null);
}

public sealed class AllocatePayerCreditValidator : AbstractValidator<AllocatePayerCredit>
{
    public AllocatePayerCreditValidator() =>
        RuleFor(c => c.Amount!.Value).GreaterThan(0).PrecisionScale(18, 2, true).When(c => c.Amount is not null);
}

public sealed class RefundPayerCreditValidator : AbstractValidator<RefundPayerCredit>
{
    public RefundPayerCreditValidator()
    {
        RuleFor(c => c.Amount).GreaterThan(0).PrecisionScale(18, 2, true);
        RuleFor(c => c.ReasonCode).NotEmpty().MaximumLength(15);
    }
}

internal sealed class GetPayerCreditHandler(IPayerCreditRepository credits) : IQueryHandler<GetPayerCredit, PayerCreditView>,
    IQueryHandler<ListPayerCredits, IReadOnlyList<PayerCreditView>>
{
    public async Task<Result<PayerCreditView>> Handle(GetPayerCredit query, CancellationToken cancellationToken) =>
        await credits.Credit(query.CreditId, false, cancellationToken) is { } credit
            ? PayerCreditView.From(credit)
            : Error.NotFound(ErrorCodes.NotFound, "The credit was not found.");

    public async Task<Result<IReadOnlyList<PayerCreditView>>> Handle(ListPayerCredits query, CancellationToken cancellationToken) =>
        (await credits.Credits(query.Search, query.AfterId, query.Limit, cancellationToken)).Select(PayerCreditView.From).ToList();
}

/// <summary>BIL-006: a person allocates part of a payer's credit to one of the payer's invoices, on any of their accounts, in the credit's currency only.</summary>
internal sealed class AllocatePayerCreditHandler(IPayerCreditRepository credits, IBillingRepository billing, IBusinessDate businessDate, IClock clock,
    IExecutionContext execution, IAuditTrail audit) : ICommandHandler<AllocatePayerCredit, PayerCreditView>
{
    public async Task<Result<PayerCreditView>> Handle(AllocatePayerCredit command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await credits.Credit(command.CreditId, false, cancellationToken) is not { } credit)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The credit was not found.");
        }

        if (await billing.Invoice(command.InvoiceId, cancellationToken) is not { } invoice
            || await billing.Account(invoice.BillingAccountId, cancellationToken) is not { } account)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The invoice was not found.");
        }

        var allocated = credit.Allocate(invoice, account, command.Amount, automatic: false, user.Value, businessDate.Today, clock.UtcNow);
        if (allocated.IsFailure)
        {
            return allocated.Error;
        }

        audit.Record(new AuditEntry("BILLING", "AllocatePayerCredit", nameof(PayerCredit), credit.Id.ToString(),
            new Dictionary<string, string?> { ["invoice"] = invoice.InvoiceNumber, ["amount"] = allocated.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) }));
        return PayerCreditView.From(credit);
    }
}

/// <summary>
/// BIL-006 (decision A-2): part of a payer's credit is refunded with a second person's approval and paid out through Payments, as any refund (REFUND, SRS-002;
/// then billing.RefundApproved and a payout in a released payout batch). It is a refund of the account the credit came from, to the payer's own verified,
/// current bank account in the credit's currency. The amount is held on the credit until the refund is paid, or given back if it ends unpaid.
/// </summary>
internal sealed class RefundPayerCreditHandler(IPayerCreditRepository credits, IBillingRepository billing, IBankAccounts bankAccounts, ITenantContext tenant,
    IBusinessDate businessDate, IExecutionContext execution, IClock clock, IAuditTrail audit) : ICommandHandler<RefundPayerCredit, RefundView>
{
    public async Task<Result<RefundView>> Handle(RefundPayerCredit command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await credits.Credit(command.CreditId, false, cancellationToken) is not { } credit)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The credit was not found.");
        }

        var account = await Loaded.Account(billing, credit.SourceBillingAccountId, cancellationToken);
        if (account.IsFailure)
        {
            return account.Error;
        }

        // As any refund: paid from the whole account's credit, so only a caller covering the whole account asks for it (OQ-081).
        if (AccountScopes.RequireWhole(account.Value, execution) is { IsFailure: true } partly)
        {
            return partly.Error;
        }

        if (await bankAccounts.Get(tenant.RequireTenantId(), command.BankAccountId, cancellationToken) is not { IsPayable: true } bank
            || bank.PartyId != credit.PayerPartyId || bank.Currency != credit.Currency)
        {
            return Error.Validation(BillingErrorCodes.BankAccountNotPayable, "The bank account is not the payer's verified, current account in the credit's currency.");
        }

        var refund = credit.RequestRefund(Guid.CreateVersion7(), account.Value, command.Amount, command.ReasonCode, bank.Id, bank.AccountNumberHash, user.Value,
            businessDate.Today, clock.UtcNow);
        if (refund.IsFailure)
        {
            return refund.Error;
        }

        billing.Add(refund.Value);
        audit.Record(new AuditEntry("BILLING", "RefundPayerCredit", nameof(PayerCredit), credit.Id.ToString(),
            new Dictionary<string, string?> { ["refund"] = refund.Value.Id.ToString() }));
        return Views.From(refund.Value);
    }
}

/// <summary>BIL-006: a refund of a payer's credit that ends unpaid gives its amount back to the credit.</summary>
internal static class CreditRefunds
{
    public static async Task Return(RefundRequest refund, IPayerCreditRepository credits, string reason, DateOnly today, CancellationToken cancellationToken)
    {
        if (refund.PayerCreditId is { } creditId && await credits.Credit(creditId, true, cancellationToken) is { } credit)
        {
            credit.ReturnRefund(refund.Id, reason, today);
        }
    }
}

/// <summary>The prerequisites Billing's consumers park on (ADR-022).</summary>
public static class BillingPrerequisites
{
    /// <summary>
    /// BIL-006: a reversed payment's credit is refunded, or a refund of it waits, so the reversal can't take it back; the item is PAYER_CREDIT:&lt;id&gt;.
    /// A person decides what is owed (the refund's outcome, or a new invoice), then resolves the parked delivery.
    /// </summary>
    public const string PayerCreditRefunded = "PAYER_CREDIT_REFUNDED";
}

/// <summary>
/// Payers' credits (BIL-006; A-001 design note (e), decision A-2; OQ-233 slice 2). What a received payment left over once allocated becomes a credit on the
/// payer of the account it paid (payment.PaymentOverpaid); when the tenant turns it on (billing.cfg_credit_settings), a payer's credit pays their oldest
/// amounts due in its currency, when it is taken and when an invoice is issued to them. A reversed payment takes its credit back, and the allocations
/// the credit made, unless part of it is refunded or waiting to be, which parks for a person. Each event is applied once (the inbox, and the credit's
/// own key on the payment).
/// </summary>
public sealed class PayerCredits(IPayerCreditRepository credits, IBillingRepository billing, IBillingCodes codes, IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<PaymentOverpaid>,
    IIntegrationEventHandler<PaymentReversed>,
    IIntegrationEventHandler<Contracts.InvoiceIssued>
{
    public async Task Handle(PaymentOverpaid overpaid, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await credits.CreditOfPayment(overpaid.PaymentId, cancellationToken) is not null)
        {
            return;
        }

        var invoice = overpaid.BusinessRefType == PaymentReferenceTypes.Invoice ? await billing.Invoice(overpaid.BusinessRefId, cancellationToken) : null;
        var accountId = invoice?.BillingAccountId ?? (overpaid.BusinessRefType == "BILLING_ACCOUNT" ? overpaid.BusinessRefId : (Guid?)null);
        if (accountId is not { } id || await billing.Account(id, cancellationToken) is not { } account)
        {
            throw new InvalidOperationException($"Payment {overpaid.PaymentRef}'s excess names no billing account Billing has.");
        }

        // As its receipt: the scope of the invoice it paid, else of the account when it bills a single product and node.
        var scopes = account.Schedules.Select(s => (s.ProductCode, s.OrgNodeCode)).Distinct().ToList();
        var (product, node) = invoice is not null ? (invoice.ProductCode, invoice.OrgNodeCode) : scopes.Count == 1 ? scopes[0] : (null, null);
        // TODO(spec): BIL-006 puts the credit "on the payer"; it is the account's payer, even when someone else paid (OQ-247 item 2).
        var taken = PayerCredit.Take(Guid.CreateVersion7(), overpaid.PaymentId, overpaid.PaymentRef, account.PayerPartyId, account.Id, overpaid.Amount, overpaid.Currency,
            businessDate.Today, product, node);
        if (taken.IsFailure)
        {
            throw new InvalidOperationException($"Payment {overpaid.PaymentRef}'s excess could not be held as credit: {taken.Error.Code}.");
        }

        credits.Add(taken.Value);
        await AllocateToOldestDue(account.PayerPartyId, overpaid.Currency, taken.Value, cancellationToken);
    }

    /// <summary>A reversed payment's credit is taken back (BIL-012, FIN-003): its allocations reversed, then what it holds. Parks when part of it is refunded.</summary>
    public async Task Handle(PaymentReversed reversed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (reversed.Direction != "IN" || await credits.CreditOfPayment(reversed.PaymentId, cancellationToken) is not { Reversed: false } credit)
        {
            return;
        }

        if (credit.RefundHeld)
        {
            throw new PrerequisiteMissingException(BillingPrerequisites.PayerCreditRefunded, $"PAYER_CREDIT:{credit.Id}");
        }

        var invoices = new Dictionary<Guid, Invoice>();
        foreach (var invoiceId in credit.StandingAllocations.Select(a => a.InvoiceId!.Value).Distinct())
        {
            if (await billing.Invoice(invoiceId, cancellationToken) is { } invoice)
            {
                invoices[invoiceId] = invoice;
            }
        }

        var result = credit.ReversePayment(invoices, $"Payment {reversed.PaymentRef} reversed: {reversed.Reason}", businessDate.Today);
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"The credit of payment {reversed.PaymentRef} could not be reversed: {result.Error.Code}.");
        }
    }

    /// <summary>BIL-006: an invoice was issued to a payer; when the tenant turns it on, the payer's credit in its currency pays their oldest amounts due.</summary>
    public Task Handle(Contracts.InvoiceIssued issued, EventEnvelope envelope, CancellationToken cancellationToken) =>
        AllocateToOldestDue(issued.PayerPartyId, issued.Currency, null, cancellationToken);

    // TODO(spec): BIL-006 and note (e) say "to the oldest amount due" without saying when; it runs when a credit is taken and when an invoice is issued to
    // the payer, over their open invoices due or not, oldest due date first (OQ-247 item 4).
    private async Task AllocateToOldestDue(Guid payerPartyId, string currency, PayerCredit? taken, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        if (!await codes.AutoAllocateCredit(today, cancellationToken))
        {
            return;
        }

        var open = (await credits.OpenCredits(payerPartyId, currency, cancellationToken)).ToList();
        if (taken is not null && open.All(c => c.Id != taken.Id))
        {
            open.Add(taken);
        }

        if (open.Count == 0)
        {
            return;
        }

        var invoices = await credits.OpenInvoicesOfPayer(payerPartyId, currency, cancellationToken);
        var accounts = (await credits.AccountsOfPayer(payerPartyId, cancellationToken)).ToDictionary(a => a.Id);
        OldestDueFirst.Allocate(open, invoices, accounts, today, clock.UtcNow);
    }
}
