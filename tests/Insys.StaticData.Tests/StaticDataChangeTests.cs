/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : StaticData.Tests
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
using Insys.StaticData.Domain.Changes;
using Insys.Testing;

namespace Insys.StaticData.Tests;

public sealed class StaticDataChangeTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Maker = Guid.CreateVersion7();

    private static StaticDataChange Submitted(bool requiresChecker = true) =>
        StaticDataChange.SubmitChange(Guid.CreateVersion7(), "ref_currencies", "ZAR@1", "CREATE", "{}", Maker, new DateOnly(2026, 11, 1), "New", requiresChecker, "STATIC_DATA_T1", Now);

    [Fact]
    public void StaticDataChange_Lifecycle_MatchesDomainModel()
    {
        // The model's Draft state is the draft row in the owning module, and "Effective date reached" is the activation event.
        var specified = DomainModelSpec.Transitions("sdm", "StaticDataChange")
            .Where(t => !t.StartsWith("Draft-", StringComparison.Ordinal))
            .Select(t => t.Replace("Effective date reached", "ActivateVersion", StringComparison.Ordinal))
            // OQ-183 (Ade, 19 November 2026): an approved SETUP batch not in force ends Rejected when its set is abandoned.
            .Append("Approved-AbandonSetup->Rejected")
            .ToList();
        var implemented = StaticDataChange.Lifecycle.Transitions.Select(t => $"{t.From}-{t.Trigger}->{t.To}").OrderBy(t => t, StringComparer.Ordinal).ToList();

        implemented.ShouldBe(specified.OrderBy(t => t, StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void Change_ApprovedByItsMaker_IsForbidden_SDM003() =>
        Submitted().ApproveChange(Maker, requiresDifferentChecker: true, Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);

    [Fact]
    public void Change_ApprovedByAnotherUser_IsApproved_AndRaisesTheDecision_SDM003()
    {
        var change = Submitted();
        var checker = Guid.CreateVersion7();

        change.ApproveChange(checker, requiresDifferentChecker: true, Now).IsSuccess.ShouldBeTrue();

        change.Status.ShouldBe(ChangeStatus.Approved);
        change.CheckerId.ShouldBe(checker);
        change.DomainEvents.OfType<StaticDataChangeApproved>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Change_NeedingNoChecker_IsApprovedOnSubmission()
    {
        var change = Submitted(requiresChecker: false);

        change.Status.ShouldBe(ChangeStatus.Approved);
        change.CheckerId.ShouldBeNull();
    }

    [Theory]
    [InlineData(1, false, true)]
    [InlineData(1, true, true)]
    [InlineData(2, true, true)]
    [InlineData(2, false, false)]
    [InlineData(3, true, false)]
    public void MakerChecker_Tier1AlwaysOn_Tier2PerTenant_Tier3Off_SDM003(int tier, bool tier2Setting, bool expected) =>
        MakerCheckerPolicy.RequiresChecker(tier, tier2Setting).ShouldBe(expected);

    [Fact]
    public void RejectedChange_CannotBeApproved_IsInvalidStateTransition()
    {
        var change = Submitted();
        change.RejectChange(Guid.CreateVersion7(), "No", Now).IsSuccess.ShouldBeTrue();

        change.ApproveChange(Guid.CreateVersion7(), requiresDifferentChecker: true, Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public void Settings_DefaultToTier2On_AndSwitchingOnNeedsNoApproval()
    {
        var settings = TenantGovernanceSettings.Defaults(Guid.CreateVersion7());
        settings.Tier2MakerChecker.ShouldBeTrue();
        settings.SwitchTier2On().ShouldBeFalse();
    }

    [Fact]
    public void SwitchingTier2Off_WaitsForASecondPerson_OQ046()
    {
        var settings = TenantGovernanceSettings.Defaults(Guid.CreateVersion7());
        settings.RequestTier2Off(Maker, "STATIC_DATA_T1", Now).Value.ShouldBeTrue();
        settings.Tier2MakerChecker.ShouldBeTrue();
        settings.PendingTier2MakerChecker.ShouldBe(false);
        settings.DomainEvents.OfType<GovernanceChangeRequested>().Single().RequestedBy.ShouldBe(Maker);
        settings.RequestTier2Off(Maker, "STATIC_DATA_T1", Now).Error!.Code.ShouldBe(StaticDataGovernanceCodes.ChangePending);

        settings.DecidePending(approved: true, Maker).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        settings.Tier2MakerChecker.ShouldBeTrue();

        settings.DecidePending(approved: true, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        settings.Tier2MakerChecker.ShouldBeFalse();
        settings.PendingTier2MakerChecker.ShouldBeNull();
    }

    /// <summary>Wave 2 rule: an expired or withdrawn approval (no checker) rejects the change like a rejection, so the version returns to draft.</summary>
    [Fact]
    public void ExpiredOrWithdrawnChange_IsRejectedWithNoChecker()
    {
        var change = Submitted();
        change.RejectChange(change.MakerId, "No", Now).Error!.Code.ShouldBe(ErrorCodes.MakerCheckerSamePerson);
        change.RejectChange(Guid.Empty, "Expired", Now).IsSuccess.ShouldBeTrue();

        (change.Status, change.CheckerId).ShouldBe((ChangeStatus.Rejected, (Guid?)null));
        change.DomainEvents.OfType<StaticDataChangeRejected>().Single().CheckerId.ShouldBe(Guid.Empty);
        change.RejectChange(Guid.Empty, "Expired", Now).IsFailure.ShouldBeTrue("the policy treats a Rejected change as already applied");
    }

    [Fact]
    public void ExpiredOrWithdrawnSwitchOff_LeavesTier2On_AndCannotApprove()
    {
        var settings = TenantGovernanceSettings.Defaults(Guid.CreateVersion7());
        settings.RequestTier2Off(Maker, "STATIC_DATA_T1", Now);
        settings.DecidePending(approved: true, Guid.Empty).IsFailure.ShouldBeTrue("an approval has a checker");
        settings.DecidePending(approved: false, Guid.Empty).IsSuccess.ShouldBeTrue();
        (settings.Tier2MakerChecker, settings.PendingTier2MakerChecker).ShouldBe((true, (bool?)null));
    }

    [Fact]
    public void RejectedSwitchOff_LeavesTier2On()
    {
        var settings = TenantGovernanceSettings.Defaults(Guid.CreateVersion7());
        settings.RequestTier2Off(Maker, "STATIC_DATA_T1", Now);
        settings.DecidePending(approved: false, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        settings.Tier2MakerChecker.ShouldBeTrue();
        settings.PendingTier2MakerChecker.ShouldBeNull();
    }

    [Fact]
    public void AnApprovedSetupBatch_NotInForce_IsRejected_WhenItsSetIsAbandoned_OQ183()
    {
        var batch = StaticDataChange.SubmitSetupBatch(Guid.CreateVersion7(), "cfg_channel_definitions", Guid.CreateVersion7(), new string('a', 64), "{}", Maker,
            new DateOnly(2026, 11, 1), "Setup", Guid.CreateVersion7());
        var checker = Guid.CreateVersion7();
        batch.ApproveChange(checker, requiresDifferentChecker: true, Now).IsSuccess.ShouldBeTrue();

        batch.AbandonSetupBatch(checker, "Abandoned", Now).IsSuccess.ShouldBeTrue();

        batch.Status.ShouldBe(ChangeStatus.Rejected);
        batch.DomainEvents.OfType<StaticDataChangeRejected>().ShouldHaveSingleItem();
    }

    [Fact]
    public void ASetupBatchInForce_IsNotTouched_WhenItsSetIsAbandoned_OQ183()
    {
        var batch = StaticDataChange.SubmitSetupBatch(Guid.CreateVersion7(), "ref_reserve_types", Guid.CreateVersion7(), new string('b', 64), "{}", Maker,
            new DateOnly(2026, 11, 1), "Setup", Guid.CreateVersion7());
        batch.ApproveChange(Guid.CreateVersion7(), requiresDifferentChecker: true, Now).IsSuccess.ShouldBeTrue();
        batch.ActivateVersion().IsSuccess.ShouldBeTrue();

        batch.AbandonSetupBatch(Guid.CreateVersion7(), "Abandoned", Now).Error!.Code.ShouldBe(ErrorCodes.InvalidStateTransition);
        batch.Status.ShouldBe(ChangeStatus.Active);
    }
}
