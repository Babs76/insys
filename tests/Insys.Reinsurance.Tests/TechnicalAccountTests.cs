/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Reinsurance.Tests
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
using Insys.Reinsurance.Domain;

namespace Insys.Reinsurance.Tests;

/// <summary>
/// REI-011, REI-012, REI-016, REI-023 (A-001; OQ-231 slice 4; Ade's decisions record of 2 January 2027): a layer's minimum and deposit premium is stated
/// whole or not at all, its instalments total the deposit, its adjustment is the rate on subject premium at least the minimum; subject premium is written,
/// less returns, less inuring reinsurance; amounts split across participants by the largest remainder; an account is closed and reversed only by a second
/// person, into a debit or credit note by its balance's sign.
/// </summary>
public sealed class TechnicalAccountTests
{
    private static readonly Guid Maker = Guid.CreateVersion7();
    private static readonly Guid Checker = Guid.CreateVersion7();

    private static IReadOnlyList<(DateOnly?, decimal?)> Schedule(params (string Due, decimal Pct)[] instalments) =>
        instalments.Select(i => ((DateOnly?)DateOnly.Parse(i.Due, System.Globalization.CultureInfo.InvariantCulture), (decimal?)i.Pct)).ToList();

    [Fact]
    public void DepositInstalments_TotalTheDepositExactly_ByTheLargestRemainder_REI011()
    {
        var terms = LayerPremiumTerms.From(100_000.01m, 90_000m, 1.25m, Schedule(("2027-01-01", 33.3333m), ("2027-05-01", 33.3333m), ("2027-09-01", 33.3334m))).Value;

        // 100 000.01 × 33.3333% = 33 333.303333..., × 33.3334% = 33 333.403334...: cut to 33 333.30, 33 333.30 and 33 333.40, and the cent left goes to
        // the largest remainder, the third's.
        terms.InstalmentAmounts().ShouldBe([33_333.30m, 33_333.30m, 33_333.41m]);
        terms.InstalmentAmounts().Sum().ShouldBe(100_000.01m);
    }

    [Fact]
    public void TheAdjustedPremium_IsTheRateOnSubjectPremium_AtLeastTheMinimum_RoundedToTheCent_REI012()
    {
        var terms = LayerPremiumTerms.From(120_000m, 100_000m, 1.2345m, Schedule(("2027-01-01", 100m))).Value;

        // 12 345 678.91 × 1.2345% = 152 407.406... → 152 407.41.
        terms.Adjusted(12_345_678.91m).ShouldBe(152_407.41m);
        // 5 000 000.00 × 1.2345% = 61 725.00, below the minimum.
        terms.Adjusted(5_000_000m).ShouldBe(100_000m);
        terms.Adjusted(-10m).ShouldBe(100_000m, "subject premium below 0 adjusts to the minimum");
    }

    [Fact]
    public void PremiumTerms_AreStatedWhole_WithInstalmentsInOrder_Totalling100_NoPlatformDefault_A3_REI011()
    {
        LayerPremiumTerms.Problem(100m, null, 1m, Schedule(("2027-01-01", 100m))).ShouldNotBeNull();
        LayerPremiumTerms.Problem(100m, 100m, 1m, Schedule(("2027-01-01", 60m), ("2027-06-01", 30m)))!.ShouldContain("not exactly 100");
        LayerPremiumTerms.Problem(100m, 100m, 1m, Schedule(("2027-06-01", 50m), ("2027-01-01", 50m)))!.ShouldContain("order of due date");
        LayerPremiumTerms.Problem(100m, 100m, 1m, []).ShouldNotBeNull();
        LayerPremiumTerms.Problem(100.001m, 100m, 1m, Schedule(("2027-01-01", 100m))).ShouldNotBeNull();
        LayerPremiumTerms.Problem(100m, 100m, 1001m, Schedule(("2027-01-01", 100m))).ShouldNotBeNull();
        LayerPremiumTerms.Problem(100m, 100m, 1m, Schedule(("2027-01-01", 100m))).ShouldBeNull();
    }

    [Fact]
    public void SubjectPremium_IsWritten_LessReturns_LessInuringReinsurance_OnlyWhenTheTreatyDeductsIt_REI012()
    {
        var policy = Guid.CreateVersion7();
        SubjectPremiumEntry Entry(string kind, decimal amount) =>
            SubjectPremiumEntry.For(Guid.CreateVersion7(), kind, "GENERAL", policy, "GEN-P", new DateOnly(2027, 3, 1), amount, "ZAR");
        IReadOnlyList<SubjectPremiumEntry> entries =
            [Entry(SubjectPremiumKinds.Written, 1_000_000.10m), Entry(SubjectPremiumKinds.Written, 250_000.05m), Entry(SubjectPremiumKinds.Returned, 50_000.03m),
             Entry(SubjectPremiumKinds.Inuring, 100_000.01m), Entry(SubjectPremiumKinds.Inuring, -20_000m)];

        SubjectPremium.Of(entries, deductInuring: true).ShouldBe(new SubjectPremium(1_250_000.15m, 50_000.03m, 80_000.01m, 1_120_000.11m, 5));
        SubjectPremium.Of(entries, deductInuring: false).Net.ShouldBe(1_200_000.12m);
    }

    [Fact]
    public void ASignedAmount_IsSplitByShares_ByTheLargestRemainder_AndTotalsExactly_REI004_REI008()
    {
        IReadOnlyList<ParticipantShare> shares = [new("RE-A", 33.3333m), new("RE-B", 33.3333m), new("RE-C", 33.3334m)];

        TechnicalAccountLine.Split(1_000.00m, shares).ShouldBe([333.33m, 333.33m, 333.34m]);
        // 0.02 is 0.006666..., 0.006666... and 0.0066667: none a cent, so one each to the largest remainder (the third), then the earlier listed.
        TechnicalAccountLine.Split(-0.02m, shares).ShouldBe([-0.01m, 0m, -0.01m]);
        TechnicalAccountLine.Split(27_226.03m, [new("RE-A", 60m), new("RE-B", 40m)]).ShouldBe([16_335.62m, 10_890.41m]);
    }

    [Fact]
    public void AccountPeriods_AreMonthsQuartersHalvesAndYears_REI016()
    {
        AccountPeriods.Parse("2027-02").Value.ShouldBe((new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)));
        AccountPeriods.Parse("2027-Q3").Value.ShouldBe((new DateOnly(2027, 7, 1), new DateOnly(2027, 9, 30)));
        AccountPeriods.Parse("2027-H2").Value.ShouldBe((new DateOnly(2027, 7, 1), new DateOnly(2027, 12, 31)));
        AccountPeriods.Parse("2027").Value.ShouldBe((new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31)));
        AccountPeriods.Parse("2027-Q5").Error!.Code.ShouldBe(ReinsuranceErrorCodes.PeriodInvalid);
    }

    [Fact]
    public void AnAccount_IsClosedByASecondPerson_IntoADebitOrCreditNoteByItsBalance_AndReversedOnlyByASecondPerson_SRS002_REI023_FIN003()
    {
        var premium = TechnicalAccountLine.For("XL-1", 1, "RE-A", "ZAR", new DateOnly(2027, 1, 1), AccountLineKinds.DepositPremium, 60_000m, "TREATY_LAYER",
            Guid.CreateVersion7(), "I1", "XL-1-L1");
        var recovery = TechnicalAccountLine.For("XL-1", null, "RE-A", "ZAR", new DateOnly(2027, 2, 1), AccountLineKinds.Recovery, -90_000m, "RI_RECOVERY",
            Guid.CreateVersion7(), "-");
        var account = TechnicalAccount.RequestClose(Guid.CreateVersion7(), "XL-1", "RE-A", "ZAR", "2027-Q1", new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31),
            [premium, recovery], Maker, DateTimeOffset.UtcNow);
        (account.Balance, account.DepositPremium, account.Recoveries, account.Entries.Count).ShouldBe((-30_000m, 60_000m, -90_000m, 2));
        account.NoteKindToIssue.ShouldBe(TechnicalAccount.DebitNote, "the reinsurer owes the tenant");

        account.Close(Maker, "RDN-2027-000001", new DateOnly(2027, 4, 2), DateTimeOffset.UtcNow).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        account.Close(Checker, "RDN-2027-000001", new DateOnly(2027, 4, 2), DateTimeOffset.UtcNow).IsSuccess.ShouldBeTrue();
        (account.Status, account.NoteKind, account.NoteNumber).ShouldBe((TechnicalAccountStatus.Closed, "DEBIT", "RDN-2027-000001"));
        account.DomainEvents.OfType<TechnicalAccountClosed>().Single().Totals.Balance.ShouldBe(-30_000m);

        account.RequestReversal("Closed before the quarter's recoveries were agreed", Checker, DateTimeOffset.UtcNow).IsSuccess.ShouldBeTrue();
        account.NoteKindToIssue.ShouldBe(TechnicalAccount.CreditNote, "a debit note is reversed by a credit note");
        account.Reverse(Checker, "RCN-2027-000001", new DateOnly(2027, 4, 3), DateTimeOffset.UtcNow).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        account.Reverse(Maker, "RCN-2027-000001", new DateOnly(2027, 4, 3), DateTimeOffset.UtcNow).IsSuccess.ShouldBeTrue();
        TechnicalAccount.Stands(account.Status).ShouldBeFalse("its lines are free for a new account");
        account.RequestReversal("again", Maker, DateTimeOffset.UtcNow).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void ARejectedClose_FreesItsLines_AndABalanceOfZeroIsACreditNote_SRS002()
    {
        var account = TechnicalAccount.RequestClose(Guid.CreateVersion7(), "QS-1", "RE-A", "ZAR", "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), [],
            Maker, DateTimeOffset.UtcNow);
        account.NoteKindToIssue.ShouldBe(TechnicalAccount.CreditNote);
        account.Reject(Maker, DateTimeOffset.UtcNow).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        account.Reject(Checker, DateTimeOffset.UtcNow).IsSuccess.ShouldBeTrue();
        (account.Status, TechnicalAccount.Stands(account.Status)).ShouldBe((TechnicalAccountStatus.Rejected, false));
    }
}
