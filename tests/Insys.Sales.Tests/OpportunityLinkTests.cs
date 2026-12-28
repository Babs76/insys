/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Sales.Tests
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
using Insys.Sales.Domain;

namespace Insys.Sales.Tests;

/// <summary>Slice 2 (A-001 note (b)): links to quotes and proposals, won from their policies, and renewals into the pipeline (SAL-002, SAL-005).</summary>
public sealed class OpportunityLinkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 12, 1);
    private static readonly PipelineStage Lead = new("LEAD", 1, PipelineStageKind.Open);
    private static readonly PipelineStage Quoted = new("QUOTED", 3, PipelineStageKind.Quotation);
    private static readonly PipelineStage Won = new("WON", 4, PipelineStageKind.Won);
    private static readonly PipelineStage Lost = new("LOST", 5, PipelineStageKind.Lost);

    private static Opportunity Open() =>
        Opportunity.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "GEN-MOTOR", Money.Of(1_000m, "ZAR"), Lead, Guid.CreateVersion7(), null, Now, Day).Value;

    [Fact]
    public void LinkingAQuote_MovesAnOpenOpportunity_ToTheQuotationStage_SAL002()
    {
        var opportunity = Open();
        var quote = Guid.CreateVersion7();

        opportunity.Link(LinkedDomains.General, LinkedRecordTypes.Quote, quote, "Q-1", Quoted, Now, Day).IsSuccess.ShouldBeTrue();

        opportunity.StageCode.ShouldBe("QUOTED");
        opportunity.Links.Single().RecordRef.ShouldBe("Q-1");
        opportunity.Stages.Select(s => s.StageCode).ShouldBe(["LEAD", "QUOTED"]);
        opportunity.DomainEvents.OfType<OpportunityStageChanged>().Single().ToStageKind.ShouldBe("QUOTATION");
    }

    [Fact]
    public void LinkingAQuote_WithNoQuotationStageInForce_RecordsTheLinkOnly_SAL002()
    {
        var opportunity = Open();

        opportunity.Link(LinkedDomains.Life, LinkedRecordTypes.Proposal, Guid.CreateVersion7(), "LP-1", null, Now, Day).IsSuccess.ShouldBeTrue();

        opportunity.StageCode.ShouldBe("LEAD");
        opportunity.Links.Count.ShouldBe(1);
        opportunity.DomainEvents.OfType<OpportunityStageChanged>().ShouldBeEmpty();
    }

    [Fact]
    public void ASecondQuote_KeepsAnOpportunityAtItsQuotationStage_AndARecordLinksOnce_ByIdOrNumber_SAL002()
    {
        var opportunity = Open();
        var first = Guid.CreateVersion7();
        opportunity.Link(LinkedDomains.General, LinkedRecordTypes.Quote, first, "Q-1", Quoted, Now, Day);

        opportunity.Link(LinkedDomains.General, LinkedRecordTypes.Quote, Guid.CreateVersion7(), "Q-2", Quoted, Now, Day).IsSuccess.ShouldBeTrue();
        opportunity.Stages.Count.ShouldBe(2, "already at a quotation stage, it doesn't move again");

        opportunity.Link(LinkedDomains.General, LinkedRecordTypes.Quote, first, "Q-1", Quoted, Now, Day).Error!.Code.ShouldBe(SalesErrorCodes.QuoteLinked);
        opportunity.Link(LinkedDomains.General, LinkedRecordTypes.Quote, Guid.CreateVersion7(), "Q-1", Quoted, Now, Day).Error!.Code
            .ShouldBe(SalesErrorCodes.QuoteLinked, "another version of the same quote number");
    }

    [Fact]
    public void AClosedOpportunity_TakesNoLinks_SAL002()
    {
        var opportunity = Open();
        opportunity.MoveTo(Lost, "PRICE", Now, Day);

        opportunity.Link(LinkedDomains.General, LinkedRecordTypes.Quote, Guid.CreateVersion7(), "Q-1", Quoted, Now, Day).Error!.Code
            .ShouldBe(SalesErrorCodes.OpportunityClosed);
    }

    [Fact]
    public void ALinkedQuotesPolicy_WinsTheOpportunity_AndRaisesWon_SAL002()
    {
        var opportunity = Open();
        opportunity.Link(LinkedDomains.General, LinkedRecordTypes.Quote, Guid.CreateVersion7(), "Q-1", Quoted, Now, Day);

        opportunity.Win(Won, Now.AddDays(2), Day.AddDays(2)).IsSuccess.ShouldBeTrue();

        opportunity.IsClosed.ShouldBeTrue();
        opportunity.StageCode.ShouldBe("WON");
        opportunity.DomainEvents.OfType<OpportunityWon>().Single().StageCode.ShouldBe("WON");
        opportunity.Win(Won, Now, Day).Error!.Code.ShouldBe(SalesErrorCodes.OpportunityClosed, "a won opportunity isn't won twice");
        opportunity.Win(Lost, Now, Day).IsFailure.ShouldBeTrue("only a WON stage wins");
    }

    [Fact]
    public void ARenewal_EntersThePipelineAtTheFirstOpenStage_WithNoOwner_LinkedToTheRenewal_SAL005()
    {
        var renewal = Guid.CreateVersion7();
        var party = Guid.CreateVersion7();

        var opportunity = Opportunity.OpenForRenewal(Guid.CreateVersion7(), renewal, "POL-1", party, "GEN-MOTOR", Money.Of(4_800m, "ZAR"), Lead, Now, Day).Value;

        (opportunity.PartyId, opportunity.ProductCode, opportunity.ExpectedPremium, opportunity.StageCode).ShouldBe((party, "GEN-MOTOR", 4_800m, "LEAD"));
        opportunity.OwnerUserId.ShouldBeNull("nothing records a policy's sales officer (OQ-225)");
        var link = opportunity.Links.Single();
        (link.Domain, link.RecordType, link.RecordId, link.RecordRef).ShouldBe((LinkedDomains.General, LinkedRecordTypes.Renewal, renewal, "POL-1"));
        opportunity.DomainEvents.OfType<OpportunityCreated>().Single().OwnerUserId.ShouldBeNull();
    }

    [Fact]
    public void ARenewalsOpportunity_IsAssignedLater_ToASalesOfficer_SAL003_SAL005()
    {
        var opportunity = Opportunity.OpenForRenewal(Guid.CreateVersion7(), Guid.CreateVersion7(), "POL-1", Guid.CreateVersion7(), "GEN-MOTOR", Money.Of(1m, "ZAR"), Lead,
            Now, Day).Value;
        var officer = Guid.CreateVersion7();

        opportunity.Assign(officer, "CORPORATE").IsSuccess.ShouldBeTrue();

        opportunity.OwnerUserId.ShouldBe(officer);
    }
}
