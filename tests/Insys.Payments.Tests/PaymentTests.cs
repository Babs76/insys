/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Payments.Tests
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
using Insys.Payments.Domain.Payments;
using Insys.Testing;

namespace Insys.Payments.Tests;

public sealed class PaymentTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 21);

    private static Payment New(Direction direction = Direction.In, decimal amount = 100m) =>
        Payment.InitiatePayment(Guid.CreateVersion7(), "KEY-" + Guid.NewGuid(), direction, "PREMIUM", "EFT", "SIMULATOR", amount, "ZAR", null, "INVOICE", Guid.CreateVersion7(),
            Now).Value;

    [Fact]
    public void Payment_Lifecycle_MatchesDomainModel()
    {
        var specified = DomainModelSpec.Transitions("payments", "Payment")
            .Select(t => t.Replace("Sent to provider", "SentToProvider", StringComparison.Ordinal).Replace("Provider confirms", "ProviderConfirms", StringComparison.Ordinal)
                .Replace("Provider rejects", "ProviderRejects", StringComparison.Ordinal).Replace("No or ambiguous response", "NoOrAmbiguousResponse", StringComparison.Ordinal))
            .OrderBy(t => t, StringComparer.Ordinal).ToList();
        Payment.Lifecycle.Transitions.Select(t => $"{t.From}-{t.Trigger.ToString().Replace("ResolveUnknownSucceeded", "ResolveUnknown").Replace("ResolveUnknownFailed", "ResolveUnknown")}->{t.To}")
            .OrderBy(t => t, StringComparer.Ordinal).ToList().ShouldBe(specified);
    }

    [Fact]
    public void PayoutBatch_Lifecycle_MatchesDomainModel()
    {
        // D-1 (Wave 2 batch 1, V0056) adds "Built-RejectBatch->Rejected", not yet in domain-model.json.
        var specified = DomainModelSpec.Transitions("payments", "PayoutBatch").Select(t => t.Replace("All payments final", "AllPaymentsFinal", StringComparison.Ordinal))
            .Append("Built-RejectBatch->Rejected").OrderBy(t => t, StringComparer.Ordinal).ToList();
        PayoutBatch.Lifecycle.Transitions.Select(t => $"{t.From}-{t.Trigger}->{t.To}").OrderBy(t => t, StringComparer.Ordinal).ToList().ShouldBe(specified);
    }

    [Fact]
    public void UnknownOutcome_IsNeverSucceeded_PAY005()
    {
        var payment = New();
        payment.Sent(ProviderOutcome.Unknown, null, null, Today, Now).IsSuccess.ShouldBeTrue();

        payment.Status.ShouldBe(PaymentStatus.Unknown);
        payment.DomainEvents.OfType<PaymentConfirmed>().ShouldBeEmpty();
        payment.DomainEvents.OfType<PaymentOutcomeUnknown>().ShouldHaveSingleItem();
        payment.ValueDate.ShouldBeNull();

        // A later callback does not settle it either: only a person, from evidence, does.
        payment.RecordCallback(ProviderOutcome.Succeeded, null, Today, Now).IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Unknown);
        payment.AllocatePayment([(Guid.CreateVersion7(), 10m)], "OLDEST_FIRST", Now).IsFailure.ShouldBeTrue();
        payment.ReversePayment("no", Today, Now).IsFailure.ShouldBeTrue();

        payment.ResolveUnknown(true, "Bank statement line 42", Today, Now).IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.History.Last().Source.ShouldBe("OPERATOR");
    }

    [Fact]
    public void Timeout_MakesAPendingPaymentUnknown_NotSucceeded()
    {
        var payment = New();
        payment.Sent(ProviderOutcome.Pending, "EXT-1", null, Today, Now);

        payment.MarkUnknown(Today.AddDays(1), Now.AddDays(1)).IsSuccess.ShouldBeTrue();

        payment.Status.ShouldBe(PaymentStatus.Unknown);
        payment.DomainEvents.OfType<PaymentConfirmed>().ShouldBeEmpty();
    }

    [Fact]
    public void EveryStatusChange_IsKeptInHistory_PAY002()
    {
        var payment = New();
        payment.Sent(ProviderOutcome.Pending, "EXT-1", null, Today, Now);
        payment.RecordCallback(ProviderOutcome.Succeeded, null, Today, Now);
        payment.RecordCallback(ProviderOutcome.Failed, "late", Today, Now);

        payment.History.Select(h => (h.FromStatus, h.ToStatus)).ShouldBe([(PaymentStatus.Initiated, PaymentStatus.Pending), (PaymentStatus.Pending, PaymentStatus.Succeeded)]);
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.DomainEvents.OfType<PaymentConfirmed>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Allocation_NeverExceedsTheAmountReceived_BIL003()
    {
        var payment = New(amount: 100m);
        payment.Sent(ProviderOutcome.Succeeded, "EXT", null, Today, Now);

        payment.AllocatePayment([(Guid.CreateVersion7(), 60m)], "OLDEST_FIRST", Now).IsSuccess.ShouldBeTrue();
        payment.AllocatePayment([(Guid.CreateVersion7(), 40.01m)], "OLDEST_FIRST", Now).Error!.Code.ShouldBe(PaymentErrorCodes.OverAllocated);
        payment.Allocated.ShouldBe(60m);
    }

    [Fact]
    public void Reversal_ReversesItsAllocations()
    {
        var payment = New();
        payment.Sent(ProviderOutcome.Succeeded, "EXT", null, Today, Now);
        payment.AllocatePayment([(Guid.CreateVersion7(), 70m)], "OLDEST_FIRST", Now);

        payment.ReversePayment("Dishonoured", Today, Now).IsSuccess.ShouldBeTrue();

        payment.Allocated.ShouldBe(0m);
        payment.DomainEvents.OfType<PaymentReversed>().Single().Allocations.Sum(a => a.Amount).ShouldBe(70m);
    }

    [Fact]
    public void ReversingAPayment_NeedsASecondPersonsApproval_PAY006()
    {
        var payment = New();
        payment.Sent(ProviderOutcome.Succeeded, "EXT", null, Today, Now);
        payment.AllocatePayment([(Guid.CreateVersion7(), 70m)], "OLDEST_FIRST", Now);
        var maker = Guid.CreateVersion7();

        payment.RequestReversal(maker, "Cheque returned", Now).IsSuccess.ShouldBeTrue();

        // Only asked for: still Succeeded, its allocations standing, and the approval asked for once.
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.Allocated.ShouldBe(70m);
        var requested = payment.DomainEvents.OfType<PaymentReversalRequested>().Single();
        requested.SubjectHash.ShouldBe(payment.ReversalSubjectHash);
        payment.RequestReversal(Guid.CreateVersion7(), "Again", Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);

        // The requester never decides it; another person's grant reverses it, once.
        var approval = Guid.CreateVersion7();
        payment.DecideReversal(true, approval, maker, requested.SubjectHash, Today, Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.DecideReversal(true, approval, Guid.CreateVersion7(), requested.SubjectHash, Today, Now).IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Reversed);
        payment.Allocated.ShouldBe(0m);
        payment.ReversalApplied(approval).ShouldBeTrue();
        payment.ReversalPending.ShouldBeFalse();
        payment.DomainEvents.OfType<PaymentReversed>().Single().Reason.ShouldBe("Cheque returned");
    }

    [Fact]
    public void AReversalNotGranted_LeavesThePaymentSucceeded_AndAnotherRequestedSubjectIsRefused_PAY006()
    {
        var payment = New();
        payment.Sent(ProviderOutcome.Succeeded, "EXT", null, Today, Now);
        payment.RequestReversal(Guid.CreateVersion7(), "Duplicate", Now);

        payment.DecideReversal(true, Guid.CreateVersion7(), Guid.CreateVersion7(), "another subject", Today, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        payment.DecideReversal(false, Guid.CreateVersion7(), Guid.CreateVersion7(), payment.ReversalSubjectHash, Today, Now).IsSuccess.ShouldBeTrue();

        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.ReversalPending.ShouldBeFalse();
        payment.DomainEvents.OfType<PaymentReversed>().ShouldBeEmpty();
        New().RequestReversal(Guid.CreateVersion7(), "Not received", Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public void AReceivedPayment_CarriesItsNarrationMethodAndProvider_ToItsReceipt_BIL005()
    {
        var payment = Payment.InitiatePayment(Guid.CreateVersion7(), "KEY-" + Guid.NewGuid(), Direction.In, "PREMIUM", "EFT", "SIMULATOR", 100m, "ZAR", null, "INVOICE",
            Guid.CreateVersion7(), Now, narration: "  Premium for May  ").Value;
        payment.Sent(ProviderOutcome.Succeeded, "EXT", null, Today, Now);

        var confirmed = payment.DomainEvents.OfType<PaymentConfirmed>().Single();
        (confirmed.Narration, confirmed.MethodCode, confirmed.ProviderCode).ShouldBe(("Premium for May", "EFT", "SIMULATOR"));
        Payment.InitiatePayment(Guid.CreateVersion7(), "KEY-" + Guid.NewGuid(), Direction.Out, "REFUND", "EFT", "SIMULATOR", 100m, "ZAR", null, null, null, Now,
            narration: "Ignored").Value.Narration.ShouldBeNull();
    }

    [Fact]
    public void PayoutBatch_IsApprovedByAnotherPerson_BeforeRelease_SRS002()
    {
        var builder = Guid.CreateVersion7();
        var payments = new[] { New(Direction.Out, 10m), New(Direction.Out, 15m) };
        var batch = PayoutBatch.BuildBatch(Guid.CreateVersion7(), "CLAIM_PAYOUT", "ZAR", payments, builder, Now).Value;

        batch.TotalAmount.ShouldBe(25m);
        payments.ShouldAllBe(p => p.PayoutBatchId == batch.Id);
        batch.ReleaseBatch(builder, payments, Now).IsFailure.ShouldBeTrue();
        batch.ApproveBatch(builder).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        batch.Status.ShouldBe(BatchStatus.Built);

        batch.ApproveBatch(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        batch.ReleaseBatch(builder, payments, Now).IsSuccess.ShouldBeTrue();
        batch.Settle(allPaymentsFinal: false);
        batch.Status.ShouldBe(BatchStatus.Released);
        batch.Settle(allPaymentsFinal: true);
        batch.Status.ShouldBe(BatchStatus.Settled);
    }

    [Fact]
    public void ABatchWhosePaymentsChangedAfterApproval_IsNotReleased()
    {
        var payments = new[] { Payout(10m), Payout(15m) };
        var batch = PayoutBatch.BuildBatch(Guid.CreateVersion7(), "REFUND", "ZAR", payments, Guid.CreateVersion7(), Now).Value;
        batch.SubjectHash.ShouldNotBeNull();
        batch.ApproveBatch(Guid.CreateVersion7(), batch.SubjectHash).IsSuccess.ShouldBeTrue();

        // A payment more, or one fewer, than was approved: refused, and the batch stays approved.
        batch.ReleaseBatch(Guid.CreateVersion7(), [.. payments, Payout(5m)], Now).Error!.Code.ShouldBe(PaymentErrorCodes.PayoutBatchChanged);
        batch.ReleaseBatch(Guid.CreateVersion7(), [payments[0]], Now).Error!.Code.ShouldBe(PaymentErrorCodes.PayoutBatchChanged);
        batch.Status.ShouldBe(BatchStatus.Approved);

        // Exactly the approved payments, in any order: released.
        batch.ReleaseBatch(Guid.CreateVersion7(), [payments[1], payments[0]], Now).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AGrantForAnotherSubject_DoesNotApproveTheBatch()
    {
        var batch = PayoutBatch.BuildBatch(Guid.CreateVersion7(), "REFUND", "ZAR", [Payout()], Guid.CreateVersion7(), Now).Value;

        batch.ApproveBatch(Guid.CreateVersion7(), new string('0', 64)).Error!.Code.ShouldBe(PaymentErrorCodes.PayoutBatchChanged);
        batch.Status.ShouldBe(BatchStatus.Built);
    }

    private static Payment UnknownPayment()
    {
        var payment = New();
        payment.Sent(ProviderOutcome.Unknown, null, null, Today, Now).IsSuccess.ShouldBeTrue();
        return payment;
    }

    [Fact]
    public void ResolvingAsSucceeded_WithoutAStatementLine_WaitsForASecondPerson_WhoIsNotTheRequester_BR042()
    {
        var payment = UnknownPayment();
        var requester = Guid.CreateVersion7();
        payment.RequestSucceededResolution(requester, "Provider report 17", Now).IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Unknown);
        var requested = payment.DomainEvents.OfType<UnknownPaymentResolutionRequested>().ShouldHaveSingleItem();
        requested.SubjectHash.ShouldBe(payment.ResolutionSubjectHash);

        // While it waits, nobody resolves it another way, nor asks again.
        payment.ResolveUnknown(false, "Bounced", Today, Now).Error!.Code.ShouldBe(PaymentErrorCodes.ResolutionPending);
        payment.RequestSucceededResolution(Guid.CreateVersion7(), "Again", Now).Error!.Code.ShouldBe(PaymentErrorCodes.ResolutionPending);

        var approval = Guid.CreateVersion7();
        payment.DecideSucceededResolution(true, approval, requester, requested.SubjectHash, Today, Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        payment.DecideSucceededResolution(true, approval, Guid.CreateVersion7(), new string('0', 64), Today, Now).Error!.Code.ShouldBe(PaymentErrorCodes.ResolutionChanged);
        payment.Status.ShouldBe(PaymentStatus.Unknown);

        payment.DecideSucceededResolution(true, approval, Guid.CreateVersion7(), requested.SubjectHash, Today, Now).IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.ResolutionPending.ShouldBeFalse();
        payment.ResolutionApplied(approval).ShouldBeTrue();
        payment.DomainEvents.OfType<PaymentConfirmed>().ShouldHaveSingleItem();
    }

    [Fact]
    public void ARejectedResolution_LeavesThePaymentUnknown_AndOnePersonMayResolveItAsFailed_BR042()
    {
        var payment = UnknownPayment();
        payment.RequestSucceededResolution(Guid.CreateVersion7(), "Provider report 18", Now).IsSuccess.ShouldBeTrue();

        payment.DecideSucceededResolution(false, Guid.CreateVersion7(), Guid.CreateVersion7(), payment.ResolutionSubjectHash, Today, Now).IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Unknown);
        payment.ResolutionPending.ShouldBeFalse();

        payment.ResolveUnknown(false, "Returned unpaid", Today, Now).IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Failed);
    }

    [Fact]
    public void EmptyBatch_IsRefused() =>
        PayoutBatch.BuildBatch(Guid.CreateVersion7(), "REFUND", "ZAR", [], Guid.CreateVersion7(), Now).Error!.Code.ShouldBe(PaymentErrorCodes.BatchEmpty);

    private static Payment Payout(decimal amount = 100m) =>
        Payment.InitiatePayment(Guid.CreateVersion7(), "KEY-" + Guid.NewGuid(), Direction.Out, "REFUND", "EFT", "SIMULATOR", amount, "ZAR", null, "REFUND", Guid.CreateVersion7(),
            Now, Guid.CreateVersion7()).Value;

    [Fact]
    public void RejectedPayoutBatch_EndsRejected_AndReleasesItsUnsentPaymentsForTheNextBatch_D1()
    {
        var waiting = Payout();
        var other = Payout(50m);
        var batch = PayoutBatch.BuildBatch(Guid.CreateVersion7(), "REFUND", "ZAR", [waiting, other], Guid.CreateVersion7(), Now).Value;
        var moved = Payout(25m);
        moved.AssignToBatch(Guid.CreateVersion7(), Now);

        var released = batch.RejectBatch([waiting, other, moved]);

        released.IsSuccess.ShouldBeTrue();
        batch.Status.ShouldBe(BatchStatus.Rejected);
        released.Value.ShouldBe([waiting.Id, other.Id], ignoreOrder: true);
        foreach (var payment in new[] { waiting, other, moved })
        {
            payment.LeaveBatch(batch.Id);
        }

        (waiting.PayoutBatchId, other.PayoutBatchId).ShouldBe((null, null));
        moved.PayoutBatchId.ShouldNotBeNull();
        PayoutBatch.BuildBatch(Guid.CreateVersion7(), "REFUND", "ZAR", [waiting, other], Guid.CreateVersion7(), Now).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void OnlyABatchNotYetApproved_CanBeRejected_SoNoPaymentIsPaidTwice_D1()
    {
        var builder = Guid.CreateVersion7();
        var payment = Payout();
        var batch = PayoutBatch.BuildBatch(Guid.CreateVersion7(), "REFUND", "ZAR", [payment], builder, Now).Value;
        batch.ApproveBatch(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();

        batch.RejectBatch([payment]).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        batch.Status.ShouldBe(BatchStatus.Approved);
        payment.PayoutBatchId.ShouldBe(batch.Id);
    }

    [Fact]
    public void ABatchApprovedByTheChecker_IsGrantedByThem_SoARedeliveredGrantChangesNothing_D5()
    {
        var checker = Guid.CreateVersion7();
        var batch = PayoutBatch.BuildBatch(Guid.CreateVersion7(), "REFUND", "ZAR", [Payout()], Guid.CreateVersion7(), Now).Value;
        batch.GrantedBy(checker).ShouldBeFalse();

        batch.ApproveBatch(checker).IsSuccess.ShouldBeTrue();
        (batch.GrantedBy(checker), batch.GrantedBy(Guid.CreateVersion7())).ShouldBe((true, false));
        batch.ApproveBatch(checker).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void ASentPayment_NeverLeavesItsBatch_D1()
    {
        var payment = Payout();
        var batch = PayoutBatch.BuildBatch(Guid.CreateVersion7(), "REFUND", "ZAR", [payment], Guid.CreateVersion7(), Now).Value;
        payment.Sent(ProviderOutcome.Pending, "EXT-1", null, Today, Now).IsSuccess.ShouldBeTrue();

        batch.RejectBatch([payment]).Value.ShouldBeEmpty();
        payment.LeaveBatch(batch.Id).ShouldBeFalse();
        payment.PayoutBatchId.ShouldBe(batch.Id);
    }

    [Fact]
    public void AFailedPayoutException_IsResolvedByOutcome_FromOpenOrInvestigating_OnceAndWithItsReason_DE008()
    {
        var now = DateTimeOffset.UtcNow;
        var open = ReconciliationException.RaiseException(Guid.CreateVersion7(), ReconciliationException.PaymentFailed, Guid.CreateVersion7(), null, 41.50m, now);
        open.ResolveByOutcome("Paid by a later attempt, payment PAY-2.", now).IsSuccess.ShouldBeTrue();
        (open.Status, open.Resolution, open.ResolvedAt).ShouldBe((ExceptionStatus.Resolved, "Paid by a later attempt, payment PAY-2.", now));
        open.ResolveByOutcome("A redelivery.", now.AddMinutes(1)).IsSuccess.ShouldBeTrue();
        open.Resolution.ShouldBe("Paid by a later attempt, payment PAY-2.");

        var investigating = ReconciliationException.RaiseException(Guid.CreateVersion7(), ReconciliationException.PaymentFailed, Guid.CreateVersion7(), null, 10m, now);
        investigating.AssignException(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        investigating.ResolveByOutcome("Payout given up: cancelled.", now).IsSuccess.ShouldBeTrue();
        investigating.Status.ShouldBe(ExceptionStatus.Resolved);
    }

    [Fact]
    public void WhatAReceivedPaymentLeavesOverOnceAllocated_IsHandedToBillingAsCreditOnce_AndNeverAllocatedAgain_BIL006()
    {
        var payment = New(amount: 100m);
        payment.Sent(ProviderOutcome.Succeeded, "EXT", null, Today, Now);
        payment.AllocatePayment([(Guid.CreateVersion7(), 60m)], "OLDEST_FIRST", Now).IsSuccess.ShouldBeTrue();

        payment.HoldExcessAsCredit(Now).ShouldBe(40m);
        payment.HoldExcessAsCredit(Now).ShouldBe(0m);

        (payment.CreditedAmount, payment.Unallocated).ShouldBe((40m, 0m));
        var overpaid = payment.DomainEvents.OfType<PaymentOverpaid>().Single();
        (overpaid.Amount, overpaid.Currency, overpaid.BusinessRefType).ShouldBe((40m, "ZAR", "INVOICE"));
        payment.AllocatePayment([(Guid.CreateVersion7(), 0.01m)], "OLDEST_FIRST", Now).Error!.Code.ShouldBe(PaymentErrorCodes.OverAllocated);
    }

    [Fact]
    public void APayout_OrAPaymentForNoInvoiceOrAccount_LeavesNoCredit_BIL006()
    {
        var payout = New(Direction.Out);
        payout.Sent(ProviderOutcome.Succeeded, "EXT", null, Today, Now);
        var other = Payment.InitiatePayment(Guid.CreateVersion7(), "KEY-" + Guid.NewGuid(), Direction.In, "PREMIUM", "EFT", "SIMULATOR", 100m, "ZAR", null, "CASE_REDRESS",
            Guid.CreateVersion7(), Now).Value;
        other.Sent(ProviderOutcome.Succeeded, "EXT", null, Today, Now);
        var pending = New();

        payout.HoldExcessAsCredit(Now).ShouldBe(0m);
        other.HoldExcessAsCredit(Now).ShouldBe(0m);
        pending.HoldExcessAsCredit(Now).ShouldBe(0m);
        new[] { payout, other, pending }.SelectMany(p => p.DomainEvents).OfType<PaymentOverpaid>().ShouldBeEmpty();
    }
}
