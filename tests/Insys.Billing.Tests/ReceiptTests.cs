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

namespace Insys.Billing.Tests;

/// <summary>Receipts (BIL-005, BIL-012; OQ-233 slice 1): numbered, dated the business date, never changed, corrected by reversal.</summary>
public sealed class ReceiptTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 30);

    private static ReceivedPayment Payment(Guid? payer = null, string? narration = "Premium for January", decimal amount = 254.17m) =>
        new(Guid.CreateVersion7(), "PAY-0000000000000123", "PREMIUM", "EFT", "SIMULATOR", payer, Guid.CreateVersion7(), "INVOICE", Guid.CreateVersion7(), amount, "ZAR",
            Today.AddDays(-2), narration, "MOTOR", "HQ");

    [Fact]
    public void APaymentReceived_BecomesANumberedReceipt_WithNarrationCollectingBankAndPayer_AndThePayerIsNotified_BIL005()
    {
        var payer = Guid.CreateVersion7();
        var receipt = Receipt.Issue(Guid.CreateVersion7(), TestNumbers.Instance, Payment(payer), Today, Today, Now).Done().Value;

        receipt.ReceiptNumber.ShouldStartWith("RCT-");
        (receipt.Kind, receipt.ReceiptDate, receipt.ValueDate).ShouldBe((ReceiptKind.Receipt, Today, Today.AddDays(-2)));
        (receipt.Narration, receipt.CollectingProviderCode, receipt.PayerPartyId, receipt.Amount, receipt.Currency).ShouldBe(("Premium for January", "SIMULATOR", payer, 254.17m, "ZAR"));
        var notice = receipt.DomainEvents.OfType<ReceiptNoticeDue>().Single();
        (notice.PayerPartyId, notice.ReceiptNumber, notice.ReceiptDate, notice.Amount).ShouldBe((payer, receipt.ReceiptNumber, Today, 254.17m));
    }

    [Fact]
    public void AReceiptWithoutANarration_GetsOneFromItsPurposeAndPayment_AndWithoutAPayerNotifiesNoOne_BIL005()
    {
        var receipt = Receipt.Issue(Guid.CreateVersion7(), TestNumbers.Instance, Payment(narration: " "), Today, Today, Now).Done().Value;

        receipt.Narration.ShouldBe("Premium payment PAY-0000000000000123");
        receipt.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void AReceiptDatedOtherThanTheBusinessDate_IsRefused_BIL012(int days)
    {
        var refused = Receipt.Issue(Guid.CreateVersion7(), TestNumbers.Instance, Payment(), Today.AddDays(days), Today, Now).Done();

        refused.Error!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        refused.Error.Message.ShouldContain("reversed and receipted again");
    }

    [Fact]
    public void ARefusedReceiptOrReversal_TakesNoNumber_SoTheSequenceHasNoGap_X5_BIL005()
    {
        var numbers = new TestNumbers();
        Receipt.Issue(Guid.CreateVersion7(), numbers, Payment(), Today.AddDays(-1), Today, Now).Done().IsFailure.ShouldBeTrue();
        Receipt.Issue(Guid.CreateVersion7(), numbers, Payment(amount: 0.001m), Today, Today, Now).Done().IsFailure.ShouldBeTrue();
        numbers.Taken.ShouldBe(0);

        var receipt = Receipt.Issue(Guid.CreateVersion7(), numbers, Payment(), Today, Today, Now).Done().Value;
        var reversal = receipt.Reverse(Guid.CreateVersion7(), numbers, "Cheque returned", Today).Done().Value;
        reversal.Reverse(Guid.CreateVersion7(), numbers, "Again", Today).Done().IsFailure.ShouldBeTrue();

        // A reversal is a receipt: the next number of the receipts' sequence.
        (receipt.ReceiptNumber, reversal.ReceiptNumber).ShouldBe(($"RCT-{Today.Year}-000001", $"RCT-{Today.Year}-000002"));
        numbers.Taken.ShouldBe(2);
    }

    [Fact]
    public void AReceiptsAllocations_AreAddedOnce_InItsCurrency_BIL005()
    {
        var receipt = Receipt.Issue(Guid.CreateVersion7(), TestNumbers.Instance, Payment(), Today, Today, Now).Done().Value;
        var allocation = Guid.CreateVersion7();

        receipt.AddAllocation(allocation, Guid.CreateVersion7(), "INV-1", "GENERAL", Guid.CreateVersion7(), 254.17m, "ZAR", Today, Today.AddMonths(1).AddDays(-1)).ShouldBeTrue();
        receipt.AddAllocation(allocation, Guid.CreateVersion7(), "INV-1", "GENERAL", Guid.CreateVersion7(), 254.17m, "ZAR", null, null).ShouldBeFalse();
        receipt.AddAllocation(Guid.CreateVersion7(), Guid.CreateVersion7(), "INV-2", "GENERAL", Guid.CreateVersion7(), 10m, "USD", null, null).ShouldBeFalse();

        receipt.Allocations.Single().ShouldSatisfyAllConditions(a => a.CoverFrom.ShouldBe(Today), a => a.CoverTo.ShouldBe(new DateOnly(2027, 1, 29)));
    }

    [Fact]
    public void AWrongReceipt_IsCorrectedByAReversalOfItsOwn_TheOriginalUnchanged_BIL012_FIN002()
    {
        var receipt = Receipt.Issue(Guid.CreateVersion7(), TestNumbers.Instance, Payment(Guid.CreateVersion7()), Today.AddDays(-5), Today.AddDays(-5), Now).Done().Value;
        receipt.AddAllocation(Guid.CreateVersion7(), Guid.CreateVersion7(), "INV-1", "GENERAL", Guid.CreateVersion7(), 254.17m, "ZAR", null, null);

        var reversal = receipt.Reverse(Guid.CreateVersion7(), TestNumbers.Instance, "Cheque returned", Today).Done().Value;

        (reversal.Kind, reversal.ReversesReceiptId, reversal.ReversalReason, reversal.ReceiptDate).ShouldBe((ReceiptKind.Reversal, receipt.Id, "Cheque returned", Today));
        reversal.ReceiptNumber.ShouldNotBe(receipt.ReceiptNumber);
        reversal.Narration.ShouldBe($"Reversal of {receipt.ReceiptNumber}");
        (reversal.Amount, reversal.PaymentId).ShouldBe((receipt.Amount, receipt.PaymentId));
        reversal.Allocations.Single().Amount.ShouldBe(254.17m);
        reversal.DomainEvents.ShouldBeEmpty();
        receipt.ReceiptDate.ShouldBe(Today.AddDays(-5));
        reversal.Reverse(Guid.CreateVersion7(), TestNumbers.Instance, "Again", Today).Done().Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        reversal.AddAllocation(Guid.CreateVersion7(), Guid.CreateVersion7(), "INV-2", "GENERAL", Guid.CreateVersion7(), 1m, "ZAR", null, null).ShouldBeFalse();
    }

    [Theory]
    [InlineData(12, "2026-11-01", "2026-11-01", null, "2026-11-30")]
    [InlineData(4, "2026-11-01", "2026-11-01", null, "2027-01-31")]
    [InlineData(12, "2026-11-01", "2026-12-01", null, "2026-12-31")]
    [InlineData(1, "2026-11-01", "2026-11-01", "2027-03-31", "2027-03-31")]
    public void AnAllocationsCoverDates_RunOverThePeriodsItsInvoiceBills_ToTheSchedulesEnd_BIL005(int periodsPerYear, string first, string last, string? end, string to)
    {
        var cover = ReceiptCover.Of([DateOnly.Parse(first), DateOnly.Parse(last)], periodsPerYear, end is null ? null : DateOnly.Parse(end));

        cover.ShouldBe((DateOnly.Parse(first), DateOnly.Parse(to)));
        ReceiptCover.Of([], 12, null).ShouldBeNull();
    }
}
