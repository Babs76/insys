/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Sales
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
using Insys.BuildingBlocks.Contracts;

namespace Insys.Sales.Contracts;

public static class SalesPermissions
{
    public const string ProspectRead = "sales_prospect.read";
    public const string ProspectCreate = "sales_prospect.create";

    /// <summary>Assign or reassign a prospect to a sales officer and team (SAL-003).</summary>
    public const string ProspectAssign = "sales_prospect.assign";

    public const string OpportunityRead = "sales_opportunity.read";
    public const string OpportunityCreate = "sales_opportunity.create";

    /// <summary>Move an opportunity through the pipeline, and mark it lost (SAL-002, SAL-004).</summary>
    public const string OpportunityUpdate = "sales_opportunity.update";

    /// <summary>Assign or reassign an opportunity to a sales officer and team (SAL-003).</summary>
    public const string OpportunityAssign = "sales_opportunity.assign";

    public const string TenderRead = "sales_tender.read";
    public const string TenderCreate = "sales_tender.create";

    /// <summary>Change a tender's closing date and reminders, and record its outcome (SAL-006).</summary>
    public const string TenderUpdate = "sales_tender.update";

    public const string TargetRead = "sales_target.read";
    public const string TargetCreate = "sales_target.create";

    /// <summary>Amend a target's amount (SAL-007).</summary>
    public const string TargetUpdate = "sales_target.update";

    /// <summary>Read segments and their members, the cross-sell lists (SAL-009).</summary>
    public const string SegmentRead = "sales_segment.read";
    public const string SegmentCreate = "sales_segment.create";
    public const string SegmentUpdate = "sales_segment.update";

    public const string CampaignRead = "sales_campaign.read";
    public const string CampaignCreate = "sales_campaign.create";

    /// <summary>Launch a campaign, which then sends consent-checked marketing to its segment (SAL-010, SAL-012), or cancel it.</summary>
    public const string CampaignLaunch = "sales_campaign.launch";
    public const string CampaignCancel = "sales_campaign.cancel";
}

/// <summary>
/// An opportunity was opened at the pipeline's first open stage (SAL-002); ownerUserId is null for a renewal's opportunity until it is assigned (SAL-005);
/// campaignId names the campaign it is credited to, if any (SAL-010).
/// </summary>
[IntegrationEvent("sales.OpportunityCreated")]
public sealed record OpportunityCreated(Guid OpportunityId, Guid PartyId, string ProductCode, decimal ExpectedPremium, string Currency, string StageCode, Guid? OwnerUserId,
    string? TeamCode, Guid? CampaignId = null) : IIntegrationEvent;

/// <summary>An opportunity moved to another stage of the pipeline (SAL-002); toStageKind is OPEN, QUOTATION, WON or LOST.</summary>
[IntegrationEvent("sales.OpportunityStageChanged")]
public sealed record OpportunityStageChanged(Guid OpportunityId, string FromStageCode, string ToStageCode, string ToStageKind) : IIntegrationEvent;

/// <summary>An opportunity reached a won stage: it is closed.</summary>
[IntegrationEvent("sales.OpportunityWon")]
public sealed record OpportunityWon(Guid OpportunityId, Guid PartyId, string ProductCode, decimal ExpectedPremium, string Currency, string StageCode) : IIntegrationEvent;

/// <summary>An opportunity reached a lost stage, with its lost reason (SAL-004): it is closed.</summary>
[IntegrationEvent("sales.OpportunityLost")]
public sealed record OpportunityLost(Guid OpportunityId, Guid PartyId, string ProductCode, string StageCode, string LostReasonCode) : IIntegrationEvent;

/// <summary>A tender or bid was recorded for an opportunity (SAL-006), with its closing date and the business dates its reminders fall due on.</summary>
[IntegrationEvent("sales.TenderRecorded")]
public sealed record TenderRecorded(Guid TenderId, Guid OpportunityId, Guid PartyId, string ProductCode, string? TenderReference, DateOnly ClosingOn,
    IReadOnlyList<DateOnly> ReminderDates) : IIntegrationEvent;

/// <summary>An open tender's closing date or reminders changed (SAL-006).</summary>
[IntegrationEvent("sales.TenderRescheduled")]
public sealed record TenderRescheduled(Guid TenderId, Guid OpportunityId, DateOnly ClosingOn, IReadOnlyList<DateOnly> ReminderDates) : IIntegrationEvent;

/// <summary>A tender's outcome was recorded (SAL-006): WON, LOST, WITHDRAWN or CANCELLED. The tender is closed.</summary>
[IntegrationEvent("sales.TenderOutcomeRecorded")]
public sealed record TenderOutcomeRecorded(Guid TenderId, Guid OpportunityId, string Outcome, DateOnly OutcomeOn) : IIntegrationEvent;

/// <summary>A target was set (SAL-007): its dimensions (each null for every value), period and amount.</summary>
[IntegrationEvent("sales.TargetSet")]
public sealed record TargetSet(Guid TargetId, string? BranchCode, string? BusinessUnit, string? ClassCode, Guid? SalesOfficerUserId, DateOnly PeriodStart, DateOnly PeriodEnd,
    decimal Amount, string Currency) : IIntegrationEvent;

/// <summary>A target's amount was amended (SAL-007).</summary>
[IntegrationEvent("sales.TargetAmended")]
public sealed record TargetAmended(Guid TargetId, decimal PreviousAmount, decimal Amount, string Currency) : IIntegrationEvent;

/// <summary>A segment of customers was defined (SAL-009). Its criteria are read from the segment; its members are worked out when read or messaged.</summary>
[IntegrationEvent("sales.SegmentDefined")]
public sealed record SegmentDefined(Guid SegmentId, string Name) : IIntegrationEvent;

/// <summary>A segment's name or criteria changed (SAL-009).</summary>
[IntegrationEvent("sales.SegmentChanged")]
public sealed record SegmentChanged(Guid SegmentId, string Name) : IIntegrationEvent;

/// <summary>
/// A campaign was created as a draft (SAL-010, SAL-012): kind MESSAGE, SEASONAL_GREETING or BIRTHDAY_GREETING, its segment, the marketing notification type of
/// Communications it sends and that type's consent purpose, and when it sends.
/// </summary>
[IntegrationEvent("sales.CampaignCreated")]
public sealed record CampaignCreated(Guid CampaignId, string Name, string Kind, Guid SegmentId, string NotificationTypeCode, string ConsentPurpose, DateOnly StartsOn,
    DateOnly? EndsOn) : IIntegrationEvent;

/// <summary>A campaign was launched: the daily job sends it from its start date (SAL-010).</summary>
[IntegrationEvent("sales.CampaignLaunched")]
public sealed record CampaignLaunched(Guid CampaignId, DateOnly LaunchedOn) : IIntegrationEvent;

/// <summary>A campaign was cancelled: it sends nothing more.</summary>
[IntegrationEvent("sales.CampaignCancelled")]
public sealed record CampaignCancelled(Guid CampaignId, DateOnly CancelledOn) : IIntegrationEvent;

/// <summary>A campaign was sent to the end (SAL-010): how many members' messages were asked of Communications, and how many were held back for want of consent.</summary>
[IntegrationEvent("sales.CampaignCompleted")]
public sealed record CampaignCompleted(Guid CampaignId, DateOnly CompletedOn, int RequestedCount, int NoConsentCount) : IIntegrationEvent;
