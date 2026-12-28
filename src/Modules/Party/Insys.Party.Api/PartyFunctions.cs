/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Party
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
using Insys.Party.Contracts;

namespace Insys.Party.Api;

/// <summary>
/// The Party module's functions (ADR-026): each screen with the read operations it covers, each action with its
/// operation, by endpoint name, in the sub-domains of docs/specs/INSYS_NAVIGATION.md. Portal screens are declared once
/// per portal. The function catalogue is generated from these.
/// </summary>
internal static class PartyFunctions
{
    public static readonly IReadOnlyList<FunctionDeclaration> All =
    [
        .. new FunctionMap([Audiences.Staff], null)
        .Screen("PARTY_BULK_JOBS", "PARTIES", "Bulk jobs", "party/bulk-jobs", "PartyListBulkJobs", "PartyGetBulkJob", "PartyDownloadExport")
        .Action("PARTY_IMPORT_PARTIES", "PARTY_BULK_JOBS", "PartyImportParties")
        // DE-059, OQ-203 (Ade, 26 November 2026): cancelling an export belongs to who asked for it, whichever export function they used, so the cancel
        // operation is shared by both export functions (the caller needs either; the handler refuses anyone but the requester). No function of its own.
        // The approver refuses it under theirs.
        .Action("PARTY_REQUEST_EXPORT", "PARTY_BULK_JOBS", ["PartyRequestExport", "PartyCancelExport"], shared: ["PartyCancelExport"])
        .Action("PARTY_REQUEST_POLICY_EXPORT", "PARTY_BULK_JOBS", ["PartyRequestPolicyExport", "PartyCancelExport"], shared: ["PartyCancelExport"])
        .Action("PARTY_APPROVE_EXPORT", "PARTY_BULK_JOBS", ["PartyApproveExport", "PartyRefuseExport"])
        .Screen("PARTY_DATA_SUBJECT_REQUESTS", "PARTIES", "Data-subject requests", "party/data-subject-requests", "PartyListDataSubjectRequests", "PartyGetDataSubjectRequest")
        .Action("PARTY_RECEIVE_DATA_SUBJECT_REQUEST", "PARTY_DATA_SUBJECT_REQUESTS", "PartyReceiveDataSubjectRequest")
        .Action("PARTY_CONFIRM_DATA_SUBJECT_IDENTITY", "PARTY_DATA_SUBJECT_REQUESTS", "PartyConfirmDataSubjectIdentity")
        .Action("PARTY_APPROVE_DATA_SUBJECT_REQUEST", "PARTY_DATA_SUBJECT_REQUESTS", "PartyApproveDataSubjectRequest")
        .Action("PARTY_REFUSE_DATA_SUBJECT_REQUEST", "PARTY_DATA_SUBJECT_REQUESTS", "PartyRefuseDataSubjectRequest")
        .Action("PARTY_EXPORT_DATA_SUBJECT_REQUEST", "PARTY_DATA_SUBJECT_REQUESTS", "PartyExportDataSubjectRequest")
        .Action("PARTY_COMPLETE_DATA_SUBJECT_CORRECTION", "PARTY_DATA_SUBJECT_REQUESTS", "PartyCompleteDataSubjectCorrection")
        .Action("PARTY_EXECUTE_DATA_SUBJECT_DELETION", "PARTY_DATA_SUBJECT_REQUESTS", "PartyExecuteDataSubjectDeletion")
        .Screen("PARTIES", "PARTIES", "Register people & organisations", "party/parties", "PartyGetParty", "PartyListIdentityChecks")
        .Action("PARTY_SEARCH_PARTIES", "PARTIES", "PartySearchParties")
        .Action("PARTY_REGISTER_PARTY", "PARTIES", "PartyRegisterParty")
        .Action("PARTY_UPDATE_INDIVIDUAL", "PARTIES", "PartyUpdateIndividual")
        .Action("PARTY_CHANGE_PREFERRED_LANGUAGE", "PARTIES", "PartyChangePreferredLanguage")
        .Action("PARTY_UPDATE_ORGANISATION", "PARTIES", "PartyUpdateOrganisation")
        .Action("PARTY_ADD_ADDRESS", "PARTIES", "PartyAddAddress")
        .Action("PARTY_ADD_CONTACT_POINT", "PARTIES", "PartyAddContactPoint")
        .Action("PARTY_ADD_IDENTIFIER", "PARTIES", "PartyAddIdentifier")
        .Action("PARTY_VERIFY_IDENTIFIER", "PARTIES", "PartyVerifyIdentifier")
        .Action("PARTY_RECORD_RELATIONSHIP", "PARTIES", "PartyRecordRelationship")
        .Action("PARTY_ASSIGN_ROLE", "PARTIES", "PartyAssignRole")
        .Action("PARTY_RECORD_DEATH", "PARTIES", "PartyRecordDeath")
        .Action("PARTY_RESOLVE_MATCH", "PARTIES", "PartyResolveMatch")
        .Permission("PARTY_DECIDE_MATCH", "PARTIES", PartyPermissions.MatchResolve) // DE-002: the checker's of PARTY_MATCH_RESOLUTION, in the Workflow inbox
        .Action("PARTY_ANONYMISE", "PARTIES", "PartyAnonymise", privileged: true)
        .Screen("PARTY_SEARCH_LOG", "PARTIES", "Search with access log", "party/search-log", "PartyListSearchLogHolds", "PartyListSearches", "PartyGetSearchLogHold")
        .Action("PARTY_PLACE_SEARCH_LOG_HOLD", "PARTY_SEARCH_LOG", "PartyPlaceSearchLogHold", privileged: true)
        .Action("PARTY_RELEASE_SEARCH_LOG_HOLD", "PARTY_SEARCH_LOG", "PartyReleaseSearchLogHold", privileged: true)
        .Action("PARTY_MERGE_PARTIES", "PARTIES", "PartyMergeParties", privileged: true)
        .Screen("PARTY_BANK_ACCOUNTS", "PARTIES", "Bank accounts", "party/bank-accounts", "PartyListBankAccounts", "PartyGetBankAccount", "PartyListBankAccountsPendingVerification")
        .Action("PARTY_ADD_BANK_ACCOUNT", "PARTY_BANK_ACCOUNTS", "PartyAddBankAccount")
        .Permission("PARTY_BANK_ACCOUNT_VERIFY", "PARTY_BANK_ACCOUNTS", PartyPermissions.BankAccountVerify)
        .Screen("PARTY_CONSENTS", "CONSENT_PREFERENCES", "Consent", "party/consents", "PartyGetConsents")
        .Action("PARTY_GRANT_CONSENT", "PARTY_CONSENTS", "PartyGrantConsent")
        .Action("PARTY_WITHDRAW_CONSENT", "PARTY_CONSENTS", "PartyWithdrawConsent")
        .Screen("PARTY_DUE_DILIGENCE", "PARTIES", "Customer due diligence", "party/due-diligence", "PartyGetDueDiligence", "PartyListDueDiligence")
        .Action("PARTY_RUN_DUE_DILIGENCE_CHECK", "PARTY_DUE_DILIGENCE", ["PartyRunDueDiligenceCheck", "PartyRecordBeneficialOwner"])
        .Action("PARTY_REVIEW_SCREENING_HIT", "PARTY_DUE_DILIGENCE", "PartyReviewScreeningHit")
        .Action("PARTY_COMPLETE_DUE_DILIGENCE_REVIEW", "PARTY_DUE_DILIGENCE", "PartyCompleteDueDiligenceReview")
        .Action("PARTY_OVERRIDE_RISK_CLASS", "PARTY_DUE_DILIGENCE", "PartyOverrideRiskClass")
        .Action("PARTY_RECORD_FIC_REPORT", "PARTY_DUE_DILIGENCE", "PartyRecordFicReport")
        .Action("PARTY_UNBLOCK_DUE_DILIGENCE", "PARTY_DUE_DILIGENCE", "PartyRequestDueDiligenceUnblock", privileged: true)
        .Permission("PARTY_APPROVE_ENHANCED_DD", "PARTY_DUE_DILIGENCE", PartyPermissions.DueDiligenceApproveEnhanced, privileged: true)
        .Job("PARTY_DUE_DILIGENCE_JOBS", "PARTIES", "Background processing")
            .Functions,
        .. new FunctionMap([Audiences.Customer], Features.CustomerPortal)
        .Screen("CUSTOMER_PORTAL_DATA_SUBJECT_REQUESTS", "CUSTOMER_PORTAL", "Your data", "portal/party/data-subject-requests", "PortalPartyListDataSubjectRequests")
        .Action("CUSTOMER_PORTAL_RAISE_DATA_SUBJECT_REQUEST", "CUSTOMER_PORTAL_DATA_SUBJECT_REQUESTS", "PortalPartyRaiseDataSubjectRequest")
            .Functions,
        .. new FunctionMap([Audiences.Broker], Features.BrokerPortal)
        .Screen("BROKER_PORTAL_PARTY_PARTIES", "BROKER_PORTAL", "Clients", "portal/party/parties", "PortalPartyListClients", "PortalPartyGetClient")
        .Action("BROKER_PORTAL_PARTY_REGISTER", "BROKER_PORTAL_PARTY_PARTIES", "PortalPartyRegister")
            .Functions,
    ];
}
