/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing.Tests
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
using Insys.Billing.Domain.Billing;
using Insys.BuildingBlocks.Domain;
using Insys.Testing;

namespace Insys.Billing.Tests;

/// <summary>
/// Payers' credits (BIL-006; A-001 design note (e), decision A-2; OQ-233 slice 2): an overpayment is a credit on the payer across their accounts, remembering
/// the account it came from; allocated on request or to the oldest amount due, never in another currency; refunded with a second person's approval; a
/// reversed payment takes it back; it never expires, and it is insert-only.
/// </summary>
public sealed class PayerCreditTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 2);
    private static readonly BillingFrequency Monthly = new("MONTHLY", 12);

    private static (BillingAccount Account, Invoice Invoice) Billed(Guid payer, decimal instalment, string currency = "ZAR", DateOnly? start = null)
    {
        var account = BillingAccount.OpenAccount(Guid.CreateVersion7(), payer, currency, "DEBIT_ORDER", null, Now);
        var from = start ?? Today;
        var schedule = account.CreateSchedule("GENERAL", Guid.CreateVersion7(), "MOTOR-v1", Monthly, from, null, instalment).Value;
        var invoice = Invoice.IssueInvoice(Guid.CreateVersion7(), TestNumbers.Instance, account, schedule, account.DueInstalments(from).Select(d => d.Instalment).ToList(),
            "DEBIT_ORDER", from, Now).Done().Value;
        return (account, invoice);
    }

    private static PayerCredit Credit(Guid payer, Guid source, decimal amount, string currency = "ZAR", DateOnly? on = null) =>
        PayerCredit.Take(Guid.CreateVersion7(), Guid.CreateVersion7(), "PAY-0000000000000042", payer, source, amount, currency, on ?? Today, "MOTOR", "HQ").Value;

    [Fact]
    public void AnOverpayment_IsACreditOnThePayer_RememberingTheAccountItCameFrom_AndNeverExpires_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (source, _) = Billed(payer, 100m);

        var credit = Credit(payer, source.Id, 150m, on: Today.AddYears(-3));

        (credit.PayerPartyId, credit.SourceBillingAccountId, credit.Amount, credit.Currency, credit.Balance).ShouldBe((payer, source.Id, 150m, "ZAR", 150m));
        credit.Reversed.ShouldBeFalse();
        // Three years on it still holds its whole amount: a credit has no expiry, only allocations, refunds and reversals move it.
        typeof(PayerCredit).GetProperties().Select(p => p.Name).ShouldNotContain(n => n.Contains("Expir", StringComparison.Ordinal));
        PayerCredit.Take(Guid.CreateVersion7(), Guid.CreateVersion7(), "PAY-1", payer, source.Id, 0m, "ZAR", Today, null, null).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void ACredit_IsAllocatedOnRequest_ToAnotherAccountOfTheSamePayer_NeverMoreThanItHoldsOrTheInvoiceAsks_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (source, _) = Billed(payer, 100m);
        var (other, invoice) = Billed(payer, 80m);
        var credit = Credit(payer, source.Id, 150m);
        var user = Guid.CreateVersion7();

        credit.Allocate(invoice, other, 200m, automatic: false, user, Today, Now).Error!.Code.ShouldBe(BillingErrorCodes.CreditBalanceExceeded);
        credit.Allocate(invoice, other, 90m, automatic: false, user, Today, Now).Error!.Code.ShouldBe(BillingErrorCodes.CreditExceedsInvoice);
        credit.Allocate(invoice, other, 30m, automatic: false, user, Today, Now).Value.ShouldBe(30m);
        // Without an amount, as much as both allow.
        credit.Allocate(invoice, other, null, automatic: false, user, Today, Now).Value.ShouldBe(50m);

        (credit.Balance, invoice.Status, invoice.Outstanding).ShouldBe((70m, InvoiceStatus.Paid, 0m));
        credit.Movements.Select(m => (m.MovementNo, m.Kind, m.Amount, m.InvoiceId, m.BillingAccountId, m.Automatic, m.RequestedBy))
            .ShouldBe([(1, PayerCreditMovementKind.Allocation, 30m, (Guid?)invoice.Id, (Guid?)other.Id, false, (Guid?)user),
                (2, PayerCreditMovementKind.Allocation, 50m, invoice.Id, other.Id, false, user)]);
        credit.Allocate(invoice, other, 1m, automatic: false, user, Today, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public void ACredit_NeverPaysAnotherPayersInvoice_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (source, _) = Billed(payer, 100m);
        var (stranger, invoice) = Billed(Guid.CreateVersion7(), 80m);
        var credit = Credit(payer, source.Id, 150m);

        credit.Allocate(invoice, stranger, null, automatic: false, Guid.CreateVersion7(), Today, Now).Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        (credit.Balance, invoice.Outstanding).ShouldBe((150m, 80m));
    }

    [Fact]
    public void ACredit_NeverPaysAnAmountDueInAnotherCurrency_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (source, _) = Billed(payer, 100m);
        var (usd, invoice) = Billed(payer, 80m, "USD");
        var credit = Credit(payer, source.Id, 150m);

        credit.Allocate(invoice, usd, 10m, automatic: false, Guid.CreateVersion7(), Today, Now).Error!.Code.ShouldBe(ErrorCodes.CurrencyMismatch);
        OldestDueFirst.Allocate([credit], [invoice], new Dictionary<Guid, BillingAccount> { [usd.Id] = usd }, Today, Now).ShouldBe(0m);
        (credit.Balance, invoice.Outstanding).ShouldBe((150m, 80m));
    }

    [Fact]
    public void AutomaticAllocation_PaysThePayersOldestAmountDueFirst_AcrossTheirAccounts_InTheCreditsCurrencyOnly_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (source, current) = Billed(payer, 100m);
        var (older, oldest) = Billed(payer, 60m, start: Today.AddDays(-20));
        var (usd, dollars) = Billed(payer, 10m, "USD", Today.AddDays(-40));
        var credit = Credit(payer, source.Id, 120m);
        var accounts = new[] { source, older, usd }.ToDictionary(a => a.Id);

        OldestDueFirst.Allocate([credit], [current, oldest, dollars], accounts, Today, Now).ShouldBe(120m);

        (oldest.Outstanding, current.Outstanding, dollars.Outstanding, credit.Balance).ShouldBe((0m, 40m, 10m, 0m));
        credit.Movements.Select(m => (m.InvoiceId, m.Amount, m.Automatic, m.RequestedBy)).ShouldBe([((Guid?)oldest.Id, 60m, true, (Guid?)null), (current.Id, 60m, true, null)]);
    }

    [Fact]
    public void ARefundOfACredit_IsARefundRequestForASecondPerson_HeldOnTheCredit_AndReturnedIfItEndsUnpaid_BIL006_SRS002()
    {
        var payer = Guid.CreateVersion7();
        var (source, invoice) = Billed(payer, 100m);
        var credit = Credit(payer, source.Id, 150m);
        var requester = Guid.CreateVersion7();

        credit.RequestRefund(Guid.CreateVersion7(), source, 151m, "OVERPAID", Guid.CreateVersion7(), "hash", requester, Today, Now).Error!.Code
            .ShouldBe(BillingErrorCodes.CreditBalanceExceeded);
        var refund = credit.RequestRefund(Guid.CreateVersion7(), source, 100m, "OVERPAID", Guid.CreateVersion7(), "hash", requester, Today, Now).Value;

        (refund.PayerCreditId, refund.BillingAccountId, refund.PayerPartyId, refund.Amount, refund.Currency, refund.Status)
            .ShouldBe(((Guid?)credit.Id, source.Id, payer, 100m, "ZAR", RefundStatus.Requested));
        // A second person approves it in Workflow (REFUND); the requester never does.
        refund.DomainEvents.OfType<RefundRequested>().Single().RequestedBy.ShouldBe(requester);
        refund.Decide(true, requester, refund.SubjectHash, Now).IsFailure.ShouldBeTrue();
        // Held: it can't also be allocated.
        credit.Balance.ShouldBe(50m);
        credit.Allocate(invoice, source, 60m, automatic: false, requester, Today, Now).Error!.Code.ShouldBe(BillingErrorCodes.CreditBalanceExceeded);

        refund.Decide(false, Guid.CreateVersion7(), refund.SubjectHash, Now).IsSuccess.ShouldBeTrue();
        credit.ReturnRefund(refund.Id, "Refund not approved", Today).ShouldBeTrue();
        credit.ReturnRefund(refund.Id, "Redelivered", Today).ShouldBeFalse();
        credit.Balance.ShouldBe(150m);
        credit.Movements.Select(m => (m.Kind, m.Amount, m.RefundRequestId)).ShouldBe([(PayerCreditMovementKind.Refund, 100m, (Guid?)refund.Id),
            (PayerCreditMovementKind.RefundReturned, 100m, refund.Id)]);
    }

    [Fact]
    public void ACredit_IsRefundedOnlyFromTheAccountItCameFrom_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (source, _) = Billed(payer, 100m);
        var (other, _) = Billed(payer, 100m);
        var credit = Credit(payer, source.Id, 150m);

        credit.RequestRefund(Guid.CreateVersion7(), other, 10m, "OVERPAID", Guid.CreateVersion7(), "hash", Guid.CreateVersion7(), Today, Now).Error!.Code
            .ShouldBe(ErrorCodes.ValidationFailed);
        credit.Balance.ShouldBe(150m);
    }

    [Fact]
    public void AReversedPayment_ReversesItsCreditsAllocations_ReopeningTheInvoices_ThenTakesTheCreditAway_BIL012_FIN003()
    {
        var payer = Guid.CreateVersion7();
        var (source, _) = Billed(payer, 100m);
        var (other, invoice) = Billed(payer, 80m);
        var credit = Credit(payer, source.Id, 150m);
        credit.Allocate(invoice, other, null, automatic: false, Guid.CreateVersion7(), Today, Now).IsSuccess.ShouldBeTrue();

        credit.ReversePayment(new Dictionary<Guid, Invoice> { [invoice.Id] = invoice }, "Cheque returned", Today).IsSuccess.ShouldBeTrue();

        (credit.Reversed, credit.Balance, invoice.Status, invoice.Outstanding).ShouldBe((true, 0m, InvoiceStatus.Issued, 80m));
        var allocation = credit.Movements[0];
        credit.Movements.Skip(1).Select(m => (m.Kind, m.Amount, m.ReversesMovementId)).ShouldBe([(PayerCreditMovementKind.AllocationReversal, 80m, (Guid?)allocation.Id),
            (PayerCreditMovementKind.Reversal, 150m, null)]);
        // Once only; and nothing is allocated or refunded from it afterwards.
        credit.ReversePayment(new Dictionary<Guid, Invoice>(), "Again", Today).IsSuccess.ShouldBeTrue();
        credit.Movements.Count.ShouldBe(3);
        credit.Allocate(invoice, other, null, automatic: false, Guid.CreateVersion7(), Today, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        credit.RequestRefund(Guid.CreateVersion7(), source, 1m, "OVERPAID", Guid.CreateVersion7(), "hash", Guid.CreateVersion7(), Today, Now).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void APaymentsReversal_CantTakeBackACreditThatIsRefundedOrWaitingToBe_SoNothingChanges_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (source, _) = Billed(payer, 100m);
        var credit = Credit(payer, source.Id, 150m);
        credit.RequestRefund(Guid.CreateVersion7(), source, 50m, "OVERPAID", Guid.CreateVersion7(), "hash", Guid.CreateVersion7(), Today, Now).IsSuccess.ShouldBeTrue();

        credit.RefundHeld.ShouldBeTrue();
        credit.ReversePayment(new Dictionary<Guid, Invoice>(), "Cheque returned", Today).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        (credit.Reversed, credit.Balance, credit.Movements.Count).ShouldBe((false, 100m, 1));
    }
}
