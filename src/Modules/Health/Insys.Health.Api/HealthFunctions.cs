/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Health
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
using Insys.Health.Contracts;

namespace Insys.Health.Api;

/// <summary>
/// The Health module's functions (ADR-026): each screen with the read operations it covers, each action with its
/// operation, by endpoint name, in the sub-domains of docs/specs/INSYS_NAVIGATION.md. Portal screens are declared once
/// per portal. The function catalogue is generated from these.
/// </summary>
internal static class HealthFunctions
{
    public static readonly IReadOnlyList<FunctionDeclaration> All =
    [
        .. new FunctionMap([Audiences.Staff], Features.Health)
        .Screen("HEALTH_CLAIMS", "HEALTH_MEDICAL_CLAIMS", "Validation", "health/claims", "HealthListClaims", "HealthGetClaim")
        .Action("HEALTH_SUBMIT_CLAIM", "HEALTH_CLAIMS", "HealthSubmitClaim")
        .Action("HEALTH_VALIDATE_CLAIM", "HEALTH_CLAIMS", "HealthValidateClaim")
        .Action("HEALTH_ADJUDICATE_CLAIM", "HEALTH_CLAIMS", "HealthAdjudicateClaim")
        .Action("HEALTH_REVIEW_PENDED_CLAIM", "HEALTH_CLAIMS", "HealthReviewPendedClaim")
        .Action("HEALTH_APPROVE_CLAIM", "HEALTH_CLAIMS", "HealthApproveClaim")
        .Action("HEALTH_REJECT_CLAIM", "HEALTH_CLAIMS", "HealthRejectClaim")
        .Action("HEALTH_REVERSE_CLAIM", "HEALTH_CLAIMS", "HealthReverseClaim")
        .Screen("HEALTH_FRAUD_CASES", "HEALTH_FRAUD_UTILISATION", "Fraud cases", "health/fraud-cases", "HealthListFraudCases", "HealthGetFraudCase")
        .Action("HEALTH_INVESTIGATE_FRAUD_CASE", "HEALTH_FRAUD_CASES", "HealthInvestigateFraudCase")
        .Action("HEALTH_CONCLUDE_FRAUD_CASE", "HEALTH_FRAUD_CASES", "HealthConcludeFraudCase")
        .Screen("HEALTH_MEMBERSHIPS", "HEALTH_MEMBERSHIP", "Enrolment", "health/memberships", "HealthListMemberships", "HealthSearchMemberships", "HealthGetMembership",
            "HealthListEligibilityDecisions")
        .Action("HEALTH_ENROL_MEMBER", "HEALTH_MEMBERSHIPS", "HealthEnrolMember")
        .Action("HEALTH_MIGRATE_MEMBERSHIPS", "HEALTH_MEMBERSHIPS", ["HealthMigrateMemberships", "HealthMigrateAccumulators"])
        .Action("HEALTH_ADD_DEPENDANT", "HEALTH_MEMBERSHIPS", "HealthAddDependant")
        .Action("HEALTH_REMOVE_DEPENDANT", "HEALTH_MEMBERSHIPS", "HealthRemoveDependant")
        .Action("HEALTH_CHANGE_PLAN", "HEALTH_MEMBERSHIPS", "HealthChangePlan")
        .Action("HEALTH_MEMBERSHIP_SUSPEND", "HEALTH_MEMBERSHIPS", "HealthMembershipSuspend")
        .Action("HEALTH_MEMBERSHIP_REINSTATE", "HEALTH_MEMBERSHIPS", "HealthMembershipReinstate")
        .Action("HEALTH_MEMBERSHIP_TERMINATE", "HEALTH_MEMBERSHIPS", "HealthMembershipTerminate")
        .Screen("HEALTH_BENEFIT_ACCUMULATORS", "HEALTH_MEMBERSHIP", "Benefit accumulators", "health/accumulators", "HealthGetAccumulators")
        .Screen("HEALTH_PAYMENT_RUNS", "HEALTH_PROVIDER_PAYMENTS", "Payment runs (second-person release)", "health/payment-runs", "HealthListRuns", "HealthGetRun", "HealthGetClaimsAwaitingRun")
        .Action("HEALTH_OPEN_RUN", "HEALTH_PAYMENT_RUNS", "HealthOpenRun")
        .Action("HEALTH_CUT_OFF_RUN", "HEALTH_PAYMENT_RUNS", "HealthCutOffRun")
        .Action("HEALTH_CALCULATE_RUN", "HEALTH_PAYMENT_RUNS", "HealthCalculateRun")
        .Action("HEALTH_RELEASE_RUN", "HEALTH_PAYMENT_RUNS", "HealthReleaseRun")
        .Action("HEALTH_REISSUE_REMITTANCE", "HEALTH_PAYMENT_RUNS", "HealthReissueRemittance")
        .Screen("HEALTH_REMITTANCES", "HEALTH_PROVIDER_PAYMENTS", "Remittance detail", "health/remittances", "HealthGetRemittance")
        .Screen("HEALTH_RECOVERIES", "HEALTH_PROVIDER_PAYMENTS", "Overpayment recoveries", "health/provider-recoveries", "HealthListRecoveries", "HealthGetRecovery")
        .Action("HEALTH_PROPOSE_RECOVERY_FINDING", "HEALTH_RECOVERIES", "HealthProposeRecoveryFinding")
        .Action("HEALTH_INVOICE_RECOVERY", "HEALTH_RECOVERIES", "HealthInvoiceRecovery")
        .Action("HEALTH_WRITE_OFF_RECOVERY", "HEALTH_RECOVERIES", "HealthWriteOffRecovery", privileged: true)
        .Action("HEALTH_REVERSE_RECOVERY", "HEALTH_RECOVERIES", "HealthReverseRecovery", privileged: true)
        .Action("HEALTH_HOLD_RECOVERY", "HEALTH_RECOVERIES", "HealthHoldRecovery")
        .Screen("HEALTH_CREDIT_NOTES", "HEALTH_PROVIDER_PAYMENTS", "Provider credit notes", "health/provider-credit-notes", "HealthListCreditNotes", "HealthGetCreditNote")
        .Action("HEALTH_SUBMIT_CREDIT_NOTE", "HEALTH_CREDIT_NOTES", "HealthSubmitCreditNote")
        .Screen("HEALTH_PREAUTHORISATIONS", "HEALTH_ACCESS_TO_CARE", "Preauthorisations", "health/preauthorisations", "HealthListAuthorisations", "HealthGetAuthorisation")
        .Action("HEALTH_REQUEST_AUTHORISATION", "HEALTH_PREAUTHORISATIONS", "HealthRequestAuthorisation")
        .Action("HEALTH_REVIEW_AUTHORISATION", "HEALTH_PREAUTHORISATIONS", "HealthReviewAuthorisation")
        .Action("HEALTH_APPROVE_AUTHORISATION", "HEALTH_PREAUTHORISATIONS", "HealthApproveAuthorisation")
        .Action("HEALTH_REJECT_AUTHORISATION", "HEALTH_PREAUTHORISATIONS", "HealthRejectAuthorisation")
        .Action("HEALTH_MODIFY_AUTHORISATION", "HEALTH_PREAUTHORISATIONS", "HealthModifyAuthorisation")
        .Action("HEALTH_CONFIRM_CONDITIONS_MET", "HEALTH_PREAUTHORISATIONS", "HealthConfirmConditionsMet")
        .Action("HEALTH_CANCEL_AUTHORISATION", "HEALTH_PREAUTHORISATIONS", "HealthCancelAuthorisation")
        .Screen("HEALTH_SCHEMES", "HEALTH_SCHEMES_PLANS", "Schemes", "health/schemes", "HealthListSchemes", "HealthGetScheme")
        .Action("HEALTH_REGISTER_SCHEME", "HEALTH_SCHEMES", "HealthRegisterScheme")
        .Action("HEALTH_SCHEME_RENEW", "HEALTH_SCHEMES", "HealthSchemeRenew")
        .Action("HEALTH_SCHEME_TERMINATE", "HEALTH_SCHEMES", "HealthSchemeTerminate")
        .Screen("HEALTH_UTILISATION_CASES", "HEALTH_FRAUD_UTILISATION", "Utilisation cases", "health/utilisation-cases", "HealthListUtilisationCases", "HealthGetUtilisationCase")
        .Action("HEALTH_OPEN_UTILISATION_CASE", "HEALTH_UTILISATION_CASES", "HealthOpenUtilisationCase")
        .Action("HEALTH_REVIEW_UTILISATION_CASE", "HEALTH_UTILISATION_CASES", "HealthReviewUtilisationCase")
        .Action("HEALTH_CONCLUDE_UTILISATION_CASE", "HEALTH_UTILISATION_CASES", "HealthConcludeUtilisationCase")
        .Action("HEALTH_CHECK_ELIGIBILITY", "HEALTH_PREAUTHORISATIONS", "HealthCheckEligibility")
        .Action("HEALTH_READ_AUTHORISATION_CLINICAL", "HEALTH_PREAUTHORISATIONS", "HealthGetAuthorisationClinical")
        .Action("HEALTH_READ_CLAIM_CLINICAL", "HEALTH_CLAIMS", "HealthReadClaimClinical")
        .Screen("HEALTH_COMPLEX_CASES", "HEALTH_FRAUD_UTILISATION", "Complex case management", "health/complex-cases", "HealthListComplexCases", "HealthGetComplexCase")
        .Action("HEALTH_OPEN_COMPLEX_CASE", "HEALTH_COMPLEX_CASES", "HealthOpenComplexCase")
        .Action("HEALTH_ASSIGN_CASE_MANAGER", "HEALTH_COMPLEX_CASES", "HealthAssignCaseManager")
        .Action("HEALTH_HOLD_COMPLEX_CASE", "HEALTH_COMPLEX_CASES", "HealthHoldComplexCase")
        .Action("HEALTH_RESUME_COMPLEX_CASE", "HEALTH_COMPLEX_CASES", "HealthResumeComplexCase")
        .Action("HEALTH_CLOSE_COMPLEX_CASE", "HEALTH_COMPLEX_CASES", "HealthCloseComplexCase")
        .Action("HEALTH_SET_CARE_PLAN", "HEALTH_COMPLEX_CASES", "HealthSetCarePlan")
        .Action("HEALTH_RECORD_CARE_PROGRESS", "HEALTH_COMPLEX_CASES", "HealthRecordCareProgress")
        .Action("HEALTH_ADD_CARE_NOTE", "HEALTH_COMPLEX_CASES", "HealthAddCareNote")
        .Action("HEALTH_READ_COMPLEX_CASE_CLINICAL", "HEALTH_COMPLEX_CASES", "HealthReadComplexCaseClinical")
        .Permission("HEALTH_CASE_MANAGER", "HEALTH_COMPLEX_CASES", HealthPermissions.ComplexCaseManage)
        .Screen("HEALTH_CHRONIC_REGISTRATIONS", "HEALTH_ACCESS_TO_CARE", "Chronic registrations", "health/chronic-registrations", "HealthListChronicRegistrations", "HealthGetChronicRegistration")
        .Action("HEALTH_REQUEST_CHRONIC_REGISTRATION", "HEALTH_CHRONIC_REGISTRATIONS", "HealthRequestChronicRegistration")
        .Action("HEALTH_APPROVE_CHRONIC_REGISTRATION", "HEALTH_CHRONIC_REGISTRATIONS", "HealthApproveChronicRegistration")
        .Action("HEALTH_DECLINE_CHRONIC_REGISTRATION", "HEALTH_CHRONIC_REGISTRATIONS", "HealthDeclineChronicRegistration")
        .Action("HEALTH_END_CHRONIC_REGISTRATION", "HEALTH_CHRONIC_REGISTRATIONS", "HealthEndChronicRegistration")
        .Action("HEALTH_READ_CHRONIC_CLINICAL", "HEALTH_CHRONIC_REGISTRATIONS", "HealthReadChronicRegistrationClinical")
        .Screen("HEALTH_PROGRAMME_ENROLMENTS", "HEALTH_ACCESS_TO_CARE", "Disease programmes", "health/programme-enrolments", "HealthListProgrammeEnrolments", "HealthGetProgrammeEnrolment")
        .Action("HEALTH_ENROL_IN_PROGRAMME", "HEALTH_PROGRAMME_ENROLMENTS", "HealthEnrolInProgramme")
        .Action("HEALTH_RECORD_PROGRAMME_REVIEW", "HEALTH_PROGRAMME_ENROLMENTS", "HealthRecordProgrammeReview")
        .Action("HEALTH_END_PROGRAMME_ENROLMENT", "HEALTH_PROGRAMME_ENROLMENTS", "HealthEndProgrammeEnrolment")
        .Action("HEALTH_READ_PROGRAMME_CLINICAL", "HEALTH_PROGRAMME_ENROLMENTS", "HealthReadProgrammeEnrolmentClinical")
        .Screen("HEALTH_REFERRALS", "HEALTH_ACCESS_TO_CARE", "Clinical referrals", "health/referrals", "HealthListReferrals", "HealthGetReferral")
        .Action("HEALTH_REQUEST_REFERRAL", "HEALTH_REFERRALS", "HealthRequestReferral")
        .Action("HEALTH_RECORD_REFERRAL_VISIT", "HEALTH_REFERRALS", "HealthRecordReferralVisit")
        .Action("HEALTH_DECIDE_REFERRAL", "HEALTH_REFERRALS", "HealthDecideReferral")
        .Action("HEALTH_RECORD_REFERRAL_CONSENT", "HEALTH_REFERRALS", "HealthRecordReferralConsent")
        .Action("HEALTH_WITHDRAW_REFERRAL_CONSENT", "HEALTH_REFERRALS", "HealthWithdrawReferralConsent")
        .Action("HEALTH_READ_REFERRAL_CLINICAL", "HEALTH_REFERRALS", "HealthReadReferralClinical")
        .Screen("HEALTH_PROVIDER_PERFORMANCE", "HEALTH_PROVIDER_MANAGEMENT", "Performance & quality monitoring", "health/providers", "HealthListProviderMeasures",
            "HealthListProviderQualityReviews")
        .Action("HEALTH_RECORD_PROVIDER_QUALITY_REVIEW", "HEALTH_PROVIDER_PERFORMANCE", "HealthRecordProviderQualityReview")
        .Screen("HEALTH_PROVIDER_STATEMENTS", "HEALTH_PROVIDER_PAYMENTS", "Provider reconciliation", "health/provider-statements", "HealthListProviderStatements",
            "HealthGetProviderStatement")
        .Action("HEALTH_SUBMIT_PROVIDER_STATEMENT", "HEALTH_PROVIDER_STATEMENTS", "HealthSubmitProviderStatement")
        .Action("HEALTH_IMPORT_PROVIDER_STATEMENT", "HEALTH_PROVIDER_STATEMENTS", "HealthImportProviderStatement")
        .Action("HEALTH_RESOLVE_STATEMENT_LINE", "HEALTH_PROVIDER_STATEMENTS", "HealthResolveStatementLine")
        .Job("HEALTH_EVENT_PROCESSING", "HEALTH_MEMBERSHIP", "Background processing")
        .Job("HEALTH_DAILY_JOBS", "HEALTH_MEMBERSHIP", "Background processing")
            .Functions,
        .. new FunctionMap([Audiences.Customer], Features.CustomerPortal)
        .Screen("CUSTOMER_PORTAL_HEALTH_MEMBERSHIPS", "CUSTOMER_PORTAL", "Membership", "portal/health/memberships", "PortalHealthListMemberships", "PortalHealthGetMembership")
        .Screen("CUSTOMER_PORTAL_HEALTH_CHRONIC", "CUSTOMER_PORTAL", "Chronic registrations", "portal/health/chronic-registrations", "PortalHealthListChronicRegistrations")
        .Screen("CUSTOMER_PORTAL_HEALTH_CLAIMS", "CUSTOMER_PORTAL", "Claims", "portal/health/claims", "PortalHealthListClaims", "PortalHealthGetClaim")
            .Functions,
        .. new FunctionMap([Audiences.Provider], Features.ProviderPortal)
        .Screen("PROVIDER_PORTAL_HEALTH_CLAIMS", "PROVIDER_PORTAL", "Claims", "portal/health/claims", "PortalHealthListClaims", "PortalHealthGetClaim")
        .Action("PROVIDER_PORTAL_HEALTH_SUBMIT_CLAIM", "PROVIDER_PORTAL_HEALTH_CLAIMS", "PortalHealthSubmitClaim")
        .Screen("PROVIDER_PORTAL_HEALTH_PREAUTHORISATIONS", "PROVIDER_PORTAL", "Preauthorisations", "portal/health/preauthorisations", "PortalHealthListPreauthorisations", "PortalHealthGetPreauthorisation")
        .Action("PROVIDER_PORTAL_HEALTH_REQUEST_AUTHORISATION", "PROVIDER_PORTAL_HEALTH_PREAUTHORISATIONS", "PortalHealthRequestAuthorisation")
        .Action("PROVIDER_PORTAL_HEALTH_REQUEST_CHRONIC", "PROVIDER_PORTAL_HEALTH_CLAIMS", "PortalHealthRequestChronicRegistration")
        // DE-041: the registrations the provider requested, again; its own screen, so the claims screen needs no chronic read.
        .Screen("PROVIDER_PORTAL_HEALTH_CHRONIC", "PROVIDER_PORTAL", "Chronic registrations", "portal/health/chronic-registrations/requested",
            "PortalHealthListRequestedChronicRegistrations", "PortalHealthGetRequestedChronicRegistration")
        .Screen("PROVIDER_PORTAL_HEALTH_REFERRALS", "PROVIDER_PORTAL", "Referrals", "portal/health/referrals", "PortalHealthListReferrals")
        .Action("PROVIDER_PORTAL_HEALTH_REQUEST_REFERRAL", "PROVIDER_PORTAL_HEALTH_REFERRALS", "PortalHealthRequestReferral")
        .Action("PROVIDER_PORTAL_HEALTH_READ_REFERRAL_CLINICAL", "PROVIDER_PORTAL_HEALTH_REFERRALS", "PortalHealthReadReferralClinical")
        .Screen("PROVIDER_PORTAL_HEALTH_REMITTANCES", "PROVIDER_PORTAL", "Remittances", "portal/health/remittances", "PortalHealthListRemittances", "PortalHealthGetRemittance")
        .Screen("PROVIDER_PORTAL_HEALTH_RECOVERIES", "PROVIDER_PORTAL", "Recoveries", "portal/health/recoveries", "PortalHealthListRecoveries")
        .Screen("PROVIDER_PORTAL_HEALTH_CREDIT_NOTES", "PROVIDER_PORTAL", "Credit notes", "portal/health/credit-notes", "PortalHealthListCreditNotes")
        .Action("PROVIDER_PORTAL_HEALTH_SUBMIT_CREDIT_NOTE", "PROVIDER_PORTAL_HEALTH_CREDIT_NOTES", "PortalHealthSubmitCreditNote")
            .Functions,
    ];
}
