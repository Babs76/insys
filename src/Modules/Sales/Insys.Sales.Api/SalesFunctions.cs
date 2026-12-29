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
using Insys.BuildingBlocks.Api.Functions;

namespace Insys.Sales.Api;

/// <summary>
/// The Sales module's functions (ADR-026): each screen with the read operations it covers, each action with its operation, by endpoint name, in the
/// SALES sub-domain of DISTRIBUTION. The function catalogue is generated from these. Its event consumers run under its JOB function.
/// </summary>
internal static class SalesFunctions
{
    public static readonly IReadOnlyList<FunctionDeclaration> All =
    [
        .. new FunctionMap([Audiences.Staff], null)
        .Screen("SALES_PROSPECTS", "SALES", "Prospects", "sales/prospects", "SalesListProspects", "SalesGetProspect")
        .Action("SALES_PROSPECT_CREATE", "SALES_PROSPECTS", "SalesCreateProspect")
        .Action("SALES_PROSPECT_ASSIGN", "SALES_PROSPECTS", "SalesAssignProspect")
        .Screen("SALES_OPPORTUNITIES", "SALES", "Opportunities", "sales/opportunities", "SalesListOpportunities", "SalesGetOpportunity")
        .Action("SALES_OPPORTUNITY_CREATE", "SALES_OPPORTUNITIES", "SalesCreateOpportunity")
        .Action("SALES_OPPORTUNITY_STAGE_UPDATE", "SALES_OPPORTUNITIES", "SalesMoveOpportunityStage")
        .Action("SALES_MARK_OPPORTUNITY_LOST", "SALES_OPPORTUNITIES", "SalesMarkOpportunityLost")
        .Action("SALES_OPPORTUNITY_ASSIGN", "SALES_OPPORTUNITIES", "SalesAssignOpportunity")
        .Action("SALES_OPPORTUNITY_QUOTE_LINK", "SALES_OPPORTUNITIES", "SalesLinkOpportunityQuote")
        .Screen("SALES_TENDERS", "SALES", "Tenders", "sales/tenders", "SalesListTenders", "SalesGetTender")
        .Action("SALES_TENDER_CREATE", "SALES_TENDERS", "SalesRecordTender")
        .Action("SALES_TENDER_SCHEDULE_UPDATE", "SALES_TENDERS", "SalesRescheduleTender")
        .Action("SALES_TENDER_OUTCOME_UPDATE", "SALES_TENDERS", "SalesRecordTenderOutcome")
        .Screen("SALES_TARGETS", "SALES", "Targets", "sales/targets", "SalesListTargets", "SalesGetTarget")
        .Action("SALES_TARGET_CREATE", "SALES_TARGETS", "SalesSetTarget")
        .Action("SALES_TARGET_UPDATE", "SALES_TARGETS", "SalesAmendTarget")
        .Screen("SALES_SEGMENTS", "SALES", "Segments", "sales/segments", "SalesListSegments", "SalesGetSegment", "SalesListSegmentMembers")
        .Action("SALES_SEGMENT_CREATE", "SALES_SEGMENTS", "SalesDefineSegment")
        .Action("SALES_SEGMENT_UPDATE", "SALES_SEGMENTS", "SalesChangeSegment")
        .Screen("SALES_CAMPAIGNS", "SALES", "Campaigns", "sales/campaigns", "SalesListCampaigns", "SalesGetCampaign", "SalesGetCampaignAttribution",
            "SalesListCampaignPolicies")
        .Action("SALES_CAMPAIGN_CREATE", "SALES_CAMPAIGNS", "SalesCreateCampaign")
        .Action("SALES_CAMPAIGN_LAUNCH", "SALES_CAMPAIGNS", "SalesLaunchCampaign")
        .Action("SALES_CAMPAIGN_CANCEL", "SALES_CAMPAIGNS", "SalesCancelCampaign")
        .Job("SALES_EVENT_PROCESSING", "SALES", "Background processing")
        .Job("SALES_CAMPAIGN_JOBS", "SALES", "Background processing")
            .Functions,
    ];
}
