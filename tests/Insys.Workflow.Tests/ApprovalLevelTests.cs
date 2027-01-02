/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Workflow.Tests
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
using Insys.Workflow.Domain.Approvals;

namespace Insys.Workflow.Tests;

/// <summary>Multi-level approvals (WFL-006, WFL-007, CLM-007; A-001 design note (g); OQ-232).</summary>
public sealed class ApprovalLevelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Maker = Guid.CreateVersion7();
    private static readonly Guid First = Guid.CreateVersion7();
    private static readonly Guid Second = Guid.CreateVersion7();
    private static readonly Guid Third = Guid.CreateVersion7();
    private static readonly AuthorityGrant[] Authority = [new("CLAIMS_MANAGER", "CLAIM_SETTLEMENT", 1_000_000m)];

    private static Approval Requested(int levels, decimal? amount = 50_000m, string? category = null) =>
        Approval.RequestApproval(Guid.CreateVersion7(), "GENERAL_CLAIM", Guid.CreateVersion7(), "CLAIM_SETTLEMENT", Maker, amount, "ZAR", "Settle", Now, Now.AddDays(14),
            requiredLevels: levels, category: category);

    [Fact]
    public void AnApprovalOfOneLevel_IsGrantedByItsFirstApproval_AsBefore_WFL006()
    {
        var approval = Requested(1);
        approval.Approve(First, Authority, Now, reason: "Fine").IsSuccess.ShouldBeTrue();

        approval.Status.ShouldBe(ApprovalStatus.Approved);
        approval.CheckerId.ShouldBe(First);
        approval.DomainEvents.OfType<ApprovalGranted>().Single().CheckerId.ShouldBe(First);
        approval.Levels.Single().ShouldSatisfyAllConditions(l => l.Level.ShouldBe(1), l => l.CheckerId.ShouldBe(First), l => l.Decision.ShouldBe("APPROVED"),
            l => l.Reason.ShouldBe("Fine"));
    }

    [Fact]
    public void AnApprovalOfSeveralLevels_StaysPendingUntilItsLastLevelApproves_EachByAnotherPerson_WFL006()
    {
        var approval = Requested(3);

        approval.Approve(First, Authority, Now).IsSuccess.ShouldBeTrue();
        approval.Status.ShouldBe(ApprovalStatus.Requested);
        approval.CheckerId.ShouldBeNull();
        approval.DomainEvents.OfType<ApprovalGranted>().ShouldBeEmpty();
        // WFL-007 (OQ-232 slice 2): the level's outcome is announced, so the requester and the next level's approvers are emailed.
        approval.DomainEvents.OfType<ApprovalLevelDecided>().Single().ShouldSatisfyAllConditions(e => e.Level.ShouldBe(1), e => e.RequiredLevels.ShouldBe(3),
            e => e.CheckerId.ShouldBe(First), e => e.MakerId.ShouldBe(Maker));
        approval.DomainEvents.OfType<ApprovalOpened>().Single().RequiredLevels.ShouldBe(3, "its approvers are emailed when it is opened");
        (approval.ApprovedLevels, approval.CurrentLevel).ShouldBe((1, 2));

        // Neither the maker nor the first level's checker decides the second level, whether approving or rejecting (SRS-002).
        approval.Approve(Maker, Authority, Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        approval.Approve(First, Authority, Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        approval.Reject(First, "Changed my mind", Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        approval.CanApprove(First, Authority, Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        approval.CanApprove(Second, Authority, Now).IsSuccess.ShouldBeTrue();

        approval.Approve(Second, Authority, Now).IsSuccess.ShouldBeTrue();
        approval.Status.ShouldBe(ApprovalStatus.Requested);
        approval.Approve(Second, Authority, Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);

        approval.Approve(Third, Authority, Now, reason: "Last").IsSuccess.ShouldBeTrue();
        approval.Status.ShouldBe(ApprovalStatus.Approved);
        approval.CheckerId.ShouldBe(Third);
        approval.DecisionReason.ShouldBe("Last");
        approval.DomainEvents.OfType<ApprovalGranted>().Single().CheckerId.ShouldBe(Third);
        approval.Levels.Select(l => (l.Level, l.CheckerId, l.Decision)).ShouldBe([(1, First, "APPROVED"), (2, Second, "APPROVED"), (3, Third, "APPROVED")]);
    }

    [Fact]
    public void EachLevel_NeedsAuthorityCoveringTheAmount_WFL006_WFL004()
    {
        var approval = Requested(2, amount: 50_000m);
        approval.Approve(First, [new AuthorityGrant("JUNIOR", "CLAIM_SETTLEMENT", 10_000m)], Now).Error!.Code.ShouldBe(WorkflowErrorCodes.AuthorityExceeded);
        approval.Levels.ShouldBeEmpty();
        approval.Approve(First, Authority, Now).IsSuccess.ShouldBeTrue();
        approval.Approve(Second, [new AuthorityGrant("OTHER", "OTHER_TYPE", 1_000_000m)], Now).Error!.Code.ShouldBe(WorkflowErrorCodes.AuthorityMissing);
        approval.ApprovedLevels.ShouldBe(1);
    }

    [Fact]
    public void ARejectionAtAnyLevel_EndsTheApproval_AndIsThatLevelsOwnRecord_WFL006()
    {
        var approval = Requested(3);
        approval.Approve(First, Authority, Now).IsSuccess.ShouldBeTrue();
        approval.Reject(Second, "Not supported by the assessment", Now).IsSuccess.ShouldBeTrue();

        approval.Status.ShouldBe(ApprovalStatus.Rejected);
        approval.CheckerId.ShouldBe(Second);
        approval.DomainEvents.OfType<ApprovalRejected>().Single().CheckerId.ShouldBe(Second);
        approval.Levels.Select(l => (l.Level, l.Decision)).ShouldBe([(1, "APPROVED"), (2, "REJECTED")]);
        approval.Approve(Third, Authority, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public void AnApprovalWaitingForItsNextLevel_StillExpiresAndIsWithdrawn_AsBefore_WFL006()
    {
        var expiring = Requested(2);
        expiring.Approve(First, Authority, Now).IsSuccess.ShouldBeTrue();
        expiring.Expire(Now.AddDays(15)).IsSuccess.ShouldBeTrue();
        expiring.Status.ShouldBe(ApprovalStatus.Expired);
        expiring.Levels.Count.ShouldBe(1);

        var withdrawn = Requested(2);
        withdrawn.Approve(First, Authority, Now).IsSuccess.ShouldBeTrue();
        withdrawn.WithdrawByRequester(Maker, "No longer needed", Now).IsSuccess.ShouldBeTrue();
        withdrawn.Status.ShouldBe(ApprovalStatus.Withdrawn);
    }

    [Fact]
    public void AnApproval_NeedsOneToFiveLevels_WFL006() =>
        Should.Throw<ArgumentOutOfRangeException>(() => Requested(6));

    private static readonly ApprovalLevelBand[] Bands =
    [
        new(null, 0m, 1), new(null, 100_000m, 2), new(null, 1_000_000m, 3),
        new("CASH_IN_LIEU", 0m, 2), new("CASH_IN_LIEU", 50_000m, 3),
    ];

    [Theory]
    [InlineData(null, "99999.99", 1)]
    [InlineData(null, "100000", 2)]
    [InlineData(null, "2500000", 3)]
    [InlineData("REPAIR_AUTHORISATION", "150000", 2)]
    [InlineData("CASH_IN_LIEU", "10", 2)]
    [InlineData("CASH_IN_LIEU", "50000", 3)]
    public void TheBand_IsTheHighestAtOrBelowTheAmount_InTheCategorysOwnBandsWhereItHasAny_WFL006_CLM007(string? category, string amount, int levels) =>
        ApprovalLevelBands.Required(Bands, category, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(levels);

    [Fact]
    public void NoBand_MeansOneLevel_SoExistingApprovalTypesAreUnchanged_WFL006()
    {
        ApprovalLevelBands.Required([], null, 5_000_000m).ShouldBe(1);
        ApprovalLevelBands.Required([], "CASH_IN_LIEU", null).ShouldBe(1);
        ApprovalLevelBands.Required([new("CASH_IN_LIEU", 0m, 3)], null, 5_000_000m).ShouldBe(1, "a category's bands are for that category only");
        ApprovalLevelBands.Required([new(null, 100_000m, 2)], null, 50_000m).ShouldBe(1, "below every band");
    }

    /// <summary>OQ-232 item 1.5: no rate is offered through a contract yet, so an amount not in the base currency takes the most levels of its bands.</summary>
    [Fact]
    public void AnAmountNotInTheBaseCurrency_TakesTheMostLevelsOfItsBands_FailingClosed_OQ232()
    {
        ApprovalLevelBands.Required(Bands, null, null).ShouldBe(3);
        ApprovalLevelBands.Required(Bands, "CASH_IN_LIEU", null).ShouldBe(3);
        ApprovalLevelBands.Required([new(null, 0m, 1)], null, null).ShouldBe(1);
    }
}
