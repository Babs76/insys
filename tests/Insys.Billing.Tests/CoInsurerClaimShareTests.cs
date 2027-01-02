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

/// <summary>
/// Co-insurance slice 3 (GEN-011; Ade's decisions record of 2 January 2027; OQ-228, OQ-253): each co-insurer's share of a claim payment and of a
/// recovery, to the cent, half away from zero; a follower's share of a payment is invoiced to it, and its share of a recovery taken off what it owes.
/// </summary>
public sealed class CoInsurerClaimShareTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 2);
    private static readonly Guid CoInsurer = Guid.CreateVersion7();
    private static readonly ClaimShareRef Claim = new(Guid.CreateVersion7(), Guid.CreateVersion7(), "GEN-00000001", new DateOnly(2026, 12, 20), "ZAR", "CI-GMOT", "HQ");

    private static Result<CoInsurerClaimShare?> Record(CoInsurerClaimShareDirection direction, CoInsurerClaimShareEntryType type, decimal sharePct, decimal amount, Guid? invoice) =>
        CoInsurerClaimShare.Record(Guid.CreateVersion7(), direction, type, CoInsurer, Claim, Guid.CreateVersion7(), sharePct, amount, invoice, Today, Now);

    [Fact]
    public void AFollowersShareOfAClaimPayment_IsOwedAndInvoiced_AndOfARecovery_IsTakenOff_EachToTheCent_GEN011()
    {
        var invoice = Guid.CreateVersion7();
        var paid = Record(CoInsurerClaimShareDirection.Receivable, CoInsurerClaimShareEntryType.ClaimPayment, 25m, 35_000.02m, invoice).Value!;
        (paid.Amount, paid.AmountAt100, paid.InvoiceId, paid.ClaimNumber, paid.LossDate, paid.SourceDomain).ShouldBe((8_750.01m, 35_000.02m, (Guid?)invoice, "GEN-00000001",
            new DateOnly(2026, 12, 20), "GENERAL"), "25% of 35,000.02 is 8,750.005, half away from zero");
        paid.DomainEvents.OfType<CoInsurerClaimShareRecorded>().Single().ShouldSatisfyAllConditions(e => e.Amount.ShouldBe(8_750.01m), e => e.InvoiceId.ShouldBe(invoice),
            e => e.Direction.ShouldBe(CoInsurerClaimShareDirection.Receivable));

        var recovered = Record(CoInsurerClaimShareDirection.Receivable, CoInsurerClaimShareEntryType.Recovery, 25m, 2_000.02m, null).Value!;
        recovered.Amount.ShouldBe(-500.01m, "its share of the recovery, 500.005, taken off what it owes");
        (paid.Amount + recovered.Amount).ShouldBe(8_250.00m);
    }

    [Fact]
    public void Following_TheOwnShareIsOwedToTheLead_AndNothingIsInvoiced_AndAShareOfNothingRecordsNothing_GEN011()
    {
        var owed = Record(CoInsurerClaimShareDirection.Payable, CoInsurerClaimShareEntryType.ClaimPayment, 30m, 100.05m, null).Value!;
        (owed.Direction, owed.Amount, owed.InvoiceId).ShouldBe((CoInsurerClaimShareDirection.Payable, 30.02m, (Guid?)null));
        Record(CoInsurerClaimShareDirection.Payable, CoInsurerClaimShareEntryType.Recovery, 30m, 10m, null).Value!.Amount.ShouldBe(-3m);

        Record(CoInsurerClaimShareDirection.Payable, CoInsurerClaimShareEntryType.ClaimPayment, 30m, 100m, Guid.CreateVersion7()).IsFailure.ShouldBeTrue("only a follower's share of a payment is invoiced");
        Record(CoInsurerClaimShareDirection.Receivable, CoInsurerClaimShareEntryType.ClaimPayment, 25m, 100m, null).IsFailure.ShouldBeTrue("a follower's share of a payment is invoiced");
        Record(CoInsurerClaimShareDirection.Receivable, CoInsurerClaimShareEntryType.Recovery, 25m, 100m, Guid.CreateVersion7()).IsFailure.ShouldBeTrue();
        Record(CoInsurerClaimShareDirection.Receivable, CoInsurerClaimShareEntryType.Recovery, 25m, 0m, null).IsFailure.ShouldBeTrue("a positive amount");
        Record(CoInsurerClaimShareDirection.Receivable, CoInsurerClaimShareEntryType.Recovery, 100m, 10m, null).IsFailure.ShouldBeTrue("a share below 100%");
        var nothing = Record(CoInsurerClaimShareDirection.Receivable, CoInsurerClaimShareEntryType.Recovery, 0.0001m, 10m, null);
        (nothing.IsSuccess, nothing.Value).ShouldBe((true, (CoInsurerClaimShare?)null), "0.0001% of 10.00 rounds to nothing, so no entry");
    }
}
