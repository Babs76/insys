/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Identity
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
using Insys.BuildingBlocks.Domain;

namespace Insys.Identity.Api;

/// <summary>
/// A default role template (OQ-111): the sub-domains it covers (every screen and action in them for its actor type, less
/// JOB functions, privileged functions and named exclusions), any further functions, and the privileged functions it is
/// meant to hold, named one by one. An action brings its screen. Not seeded: templates are a tenant's starting points.
/// </summary>
public sealed record RoleTemplate(string Code, string Name, string ActorType, string For, string[] SubDomains, string[]? Excluded = null,
    string[]? Extra = null, string[]? PrivilegedGrants = null, string[]? Approves = null, bool ScreensOnly = false, string? Status = null);

/// <summary>A segregation-of-duties rule: no role (and so no template) holds both functions.</summary>
public sealed record SodRule(string A, string B, string Why);

/// <summary>A function proposed as privileged in the review of the catalogue's flag, with why.</summary>
public sealed record PrivilegedProposal(string Function, string Why, bool Flagged = false);

/// <summary>
/// The default role templates and the review of the privileged flag, in one place (OQ-111): the API publishes them
/// (BR-088, <c>GET /identity/role-templates</c>), the addendum (docs/specs/addenda/role-templates.md) is generated from
/// them, and RoleTemplateTests checks every template against every segregation-of-duties rule and the privileged list.
/// </summary>
public static class RoleTemplates
{
    /// <summary>The platform baseline (OQ-197), from its one source, <see cref="Domain.Users.SegregationOfDutiesBaseline"/>.</summary>
    public static readonly IReadOnlyList<SodRule> SodRules =
        Domain.Users.SegregationOfDutiesBaseline.Rules.Select(r => new SodRule(r.FunctionA, r.FunctionB, r.Why)).ToList();

    /// <summary>
    /// The privileged functions: two flagged before the review, TERMINATE_TENANT flagged now (decided), and the rest
    /// proposed for sign-off. Flagging one makes assigning a role that holds it a PRIVILEGED_ROLE approval (IAM-004).
    /// Templates treat every one as privileged already, so none is in an everyday template.
    /// </summary>
    public static readonly IReadOnlyList<PrivilegedProposal> Privileged =
    [
        new("TENANT_SWITCH_OFF_MONEY_JOBS", "Stops a tenant's billing and payment jobs (OQ-098)", Flagged: true),
        new("ASSIST_OVERLAY_APPROVE", "Approves a country overlay for every tenant, for the named compliance lead (AI Assist addendum §5.3)", Flagged: true),
        new("ASSIST_OVERLAY_MANAGE", "Loads a starter pack version for every tenant and records the partner's review; never approves (AI Assist addendum §5.3, Ade 15 November)", Flagged: true),
        new("ASSIST_OVERLAY_APPROVE_TENANT", "Approves the tenant's own overlay for its use only, the fallback (AI Assist addendum D-19)", Flagged: true),
        new("STATIC_DATA_CHANGE_TIER2_MAKER_CHECKER", "Changes which static data changes need a second person", Flagged: true),
        new("STATIC_DATA_SETUP_ABANDON", "Asks, approves or declines abandoning an approved SETUP change set: what is in force stays, the rest is discarded (OQ-180, Ade 17 November)", Flagged: true),
        new("TERMINATE_TENANT", "Ends a tenant for good: its users lose access and its data enters retention", Flagged: true),
        new("CASE_DECIDE_APPEAL", "Decides an appeal against a case's decision (OQ-109)", Flagged: true),
        new("CASE_RECORD_REDRESS", "Records compensation or goodwill to be paid on a case (OQ-109)", Flagged: true),
        new("CASE_REOPEN", "Reopens a closed case, a complaint among them (OQ-109)", Flagged: true),
        new("SUSPEND_TENANT", "Stops every user of a tenant from working", Flagged: true),
        new("CHANGE_ISOLATION_PROFILE", "Changes where a tenant's data is held and how it is separated", Flagged: true),
        new("ASSIGN_ROLE", "Grants a user functions; the way to every other privilege", Flagged: true),
        new("REVOKE_ROLE", "Takes functions away; misuse locks people out of their work", Flagged: true),
        new("SD_IDENTITY_AND_ACCESS_MANAGEMENT_MAINTAIN", "Maintains roles and their function grants (iam.cfg_role_function_assignments)", Flagged: true),
        new("SD_IDENTITY_AND_ACCESS_MANAGEMENT_APPROVE", "Approves changes to roles and their function grants", Flagged: true),
        new("PARTY_ANONYMISE", "Irreversibly removes a person's identity (POPIA erasure)", Flagged: true),
        new("PARTY_MERGE_PARTIES", "Joins two people's records; a wrong merge exposes one person's data to another", Flagged: true),
        new("PARTY_PLACE_SEARCH_LOG_HOLD", "Keeps the party search log past its retention (legal hold)", Flagged: true),
        new("PARTY_RELEASE_SEARCH_LOG_HOLD", "Lets held search log entries be disposed of", Flagged: true),
        new("DOCUMENTS_DISPOSE", "Destroys a document", Flagged: true),
        new("DOCUMENTS_PLACE_LEGAL_HOLD", "Keeps documents past their retention (legal hold)", Flagged: true),
        new("DOCUMENTS_RELEASE_LEGAL_HOLD", "Lets held documents be disposed of", Flagged: true),
        new("DISCARD_PARKED_DELIVERY", "Drops an event a module never applied: the record stays as it was", Flagged: true),
        new("DISCARD_MESSAGE", "Drops a dead-lettered message for good", Flagged: true),
        new("PAYMENTS_ISSUE_CALLBACK_ENDPOINT", "Issues a signing secret a payment provider uses to report payments", Flagged: true),
        new("PAYMENTS_REVOKE_CALLBACK_ENDPOINT", "Stops a payment provider's reports being accepted", Flagged: true),
        new("PAYMENTS_CALLBACK_CLIENT", "Lets a token through to report payments at an endpoint requiring one: for a provider's service identity, in no template", Flagged: true),
        new("COMMUNICATIONS_ISSUE_CALLBACK_ENDPOINT", "Issues a signing secret a messaging provider uses to report deliveries", Flagged: true),
        new("COMMUNICATIONS_REVOKE_CALLBACK_ENDPOINT", "Stops a messaging provider's reports being accepted", Flagged: true),
        new("COMMUNICATIONS_CALLBACK_CLIENT", "Lets a token through to report deliveries at an endpoint requiring one: for a provider's service identity, in no template", Flagged: true),
        new("HEALTH_WRITE_OFF_RECOVERY", "Asks to write off what a provider or member owes: a second person approves", Flagged: true),
        new("HEALTH_REVERSE_RECOVERY", "Reverses a recovery raised in error; offsets taken are repaid", Flagged: true),
        new("PAYMENTS_REVERSE", "Reverses a payment already made", Flagged: true),
        new("PARTY_APPROVE_ENHANCED_DD", "Clears a politically exposed or high-risk customer: senior management's approval (FICA s21F, OQ-126)", Flagged: true),
        new("PARTY_UNBLOCK_DUE_DILIGENCE", "Lifts the block a true sanctions match placed, so the person could be paid (s26B)", Flagged: true),
    ];

    private static readonly string[] Approving = ["WORKFLOW_APPROVALS", "WORKFLOW_APPROVE", "WORKFLOW_REJECT"];

    /// <summary>Records the customer's acknowledgement of the notice shown them (proposal A).</summary>
    private static readonly string[] Acknowledging = ["INTEGRATION_DISCLOSURES", "INTEGRATION_ACKNOWLEDGE_DISCLOSURE"];

    /// <summary>
    /// What an underwriter needs to quote and issue on their own (signed by Ade, 3 November 2026, proposal A): rate the quote or proposal, evaluate the
    /// product's rules on it, and record the customer's acknowledgement. Single functions, not the RATING and RULES domains: changing rates and rules stays
    /// with the product manager. Each evaluation and calculation is audited (IAM-006), as the underwriter's own decision may follow from it.
    /// </summary>
    private static readonly string[] Quoting = ["RATING_CALCULATIONS", "RATING_CALCULATE_PREMIUM", "RULE_DECISIONS", "RULES_EVALUATE_RULE_SET", .. Acknowledging];

    /// <summary>Screens with medical information (HLT-008) and the party search log: the Health auditor's, not the auditor's (proposed).</summary>
    public static readonly string[] SensitiveReadScreens = ["HEALTH_CLAIMS", "HEALTH_PREAUTHORISATIONS", "HEALTH_FRAUD_CASES", "HEALTH_UTILISATION_CASES", "PARTY_SEARCH_LOG"];

    /// <summary>The permission that reads audit events, the party search log among them.</summary>
    public const string AuditRead = "audit_event.read";

    /// <summary>
    /// The audit roles: only they hold a function that needs audit read (decided 25 October 2026). The party search log is
    /// "for audit roles only"; the general auditor reads the audit trail but not the search log (HLT-008 decision).
    /// </summary>
    public static readonly IReadOnlySet<string> AuditRoles =
        new HashSet<string>(["AUDITOR", "HEALTH_AUDITOR", "COMPLIANCE_OFFICER", "DATA_PROTECTION_OFFICER"], StringComparer.Ordinal);

    /// <summary>
    /// The provenance report of a version AI-1 drafted (AIA-020): a read, in the product manager's template through Product Factory's sub-domain, and given to
    /// the compliance officer and the auditor (Ade, 19 November 2026). It brings the PRODUCTS screen it sits under.
    /// </summary>
    private const string AiDraftProvenance = "ASSIST_PRODUCT_DRAFT_PROVENANCE";

    /// <summary>The only AI Assist functions a template may hold (Ade, 19 November 2026): the provenance report's read, and a run's review (OQ-190).</summary>
    private static readonly HashSet<string> TemplatedAssist = new([AiDraftProvenance, "ASSIST_PRODUCT_DRAFT_REVIEW"], StringComparer.Ordinal);

    /// <summary>
    /// OQ-201 (Ade, 26 November 2026): turning broker disclosure acknowledgement on or off is the compliance officer's only, with a second person's approval
    /// (DISCLOSURE_SETTING_CHANGE). It sits in INTEGRATION_OPERATIONS, so the templates that cover that sub-domain exclude it. Its screen stays where it is.
    /// </summary>
    public const string ChangeDisclosureSetting = "CHANGE_DISCLOSURE_SETTING";

    private static readonly string[] CallbackScreens = ["PAYMENT_CALLBACK_ENDPOINTS", "COMMUNICATION_CALLBACK_ENDPOINTS"];

    /// <summary>
    /// The reports framework's functions (OQ-206 (a), proposed 29 November 2026, for Ade's approval): the Operations analyst holds all three
    /// through its Analytics sub-domain; the compliance officer and the finance manager run and export; the auditor reads and runs, not exports.
    /// Which reports each may run is still the tenant's catalogue.
    /// </summary>
    private static readonly string[] Reporting = ["REPORTS", "REPORTS_RUN", "REPORTS_EXPORT"];

    public static readonly string[] ReportsPendingTemplates = [];

    /// <summary>
    /// OQ-230 item 10 (Ade, 2 January 2027): the Sales functions only the sales manager holds (OQ-245 item 1). Reassigning prospects and opportunities
    /// to officers and teams (SAL-003), setting and amending targets (SAL-007), and defining segments and running campaigns (SAL-009, SAL-010). The
    /// officer keeps those screens, read only.
    /// </summary>
    public static readonly string[] SalesManagerOnly =
    [
        "SALES_PROSPECT_ASSIGN", "SALES_OPPORTUNITY_ASSIGN", "SALES_TARGET_CREATE", "SALES_TARGET_UPDATE", "SALES_SEGMENT_CREATE", "SALES_SEGMENT_UPDATE",
        "SALES_CAMPAIGN_CREATE", "SALES_CAMPAIGN_LAUNCH", "SALES_CAMPAIGN_CANCEL",
    ];

    /// <summary>
    /// What a sales template needs of Party to record a prospect (SAL-001; OQ-245 item 3): find and register the person or organisation, give it the
    /// PROSPECT role, keep its contact details, and record its marketing consent (SAL-010, SAL-012). Not the whole PARTIES sub-domain: no bank accounts,
    /// imports, exports, due diligence or deaths.
    /// </summary>
    private static readonly string[] ProspectParties =
    [
        "PARTIES", "PARTY_SEARCH_PARTIES", "PARTY_REGISTER_PARTY", "PARTY_ASSIGN_ROLE", "PARTY_UPDATE_INDIVIDUAL", "PARTY_UPDATE_ORGANISATION", "PARTY_ADD_ADDRESS",
        "PARTY_ADD_CONTACT_POINT", "PARTY_CONSENTS", "PARTY_GRANT_CONSENT", "PARTY_WITHDRAW_CONSENT",
    ];

    /// <summary>
    /// Due diligence: evidence and deciding are split (addenda/role-templates.md, signed off by Ade, 21 November 2026). The
    /// screen and recording checks go with onboarding (the underwriters and the membership administrator capture the
    /// evidence, as does the compliance officer); reviewing hits, completing periodic reviews, overriding the risk class, FIC
    /// reports and the privileged unblock are the compliance officer's only. The approval of enhanced due diligence is in no
    /// template: the tenant gives it to senior management one by one (FICA s21F, OQ-126).
    /// </summary>
    private static readonly string[] DueDiligenceCompliance = ["PARTY_REVIEW_SCREENING_HIT", "PARTY_COMPLETE_DUE_DILIGENCE_REVIEW", "PARTY_OVERRIDE_RISK_CLASS", "PARTY_RECORD_FIC_REPORT"];

    private static readonly string[] DueDiligenceAll = ["PARTY_DUE_DILIGENCE", "PARTY_RUN_DUE_DILIGENCE_CHECK", .. DueDiligenceCompliance];

    /// <summary>
    /// Data-subject requests (POPIA s23-25): the data protection officer's alone (DE-058, Ade, 24 November 2026), so the operational templates that cover
    /// PARTIES exclude them.
    /// </summary>
    public static readonly string[] DataSubjectRequests =
    [
        "PARTY_DATA_SUBJECT_REQUESTS", "PARTY_RECEIVE_DATA_SUBJECT_REQUEST", "PARTY_CONFIRM_DATA_SUBJECT_IDENTITY", "PARTY_APPROVE_DATA_SUBJECT_REQUEST",
        "PARTY_REFUSE_DATA_SUBJECT_REQUEST", "PARTY_EXPORT_DATA_SUBJECT_REQUEST", "PARTY_COMPLETE_DATA_SUBJECT_CORRECTION", "PARTY_EXECUTE_DATA_SUBJECT_DELETION",
    ];

    /// <summary>
    /// Functions only their named templates hold, though in sub-domains the operational templates cover (PARTIES, DOCUMENTS), so those exclude them:
    /// data-subject requests and deciding a party match (the data protection officer's, DE-058, DE-002), and reading record legal holds (the compliance
    /// officer's and the data protection officer's, DE-019; Ade, 25 November 2026).
    /// </summary>
    public static readonly string[] NamedHoldersOnly = [.. DataSubjectRequests, "PARTY_DECIDE_MATCH", "DOCUMENTS_RECORD_HOLDS"];

    /// <summary>The screen listing static data change requests: every template that maintains or approves static data holds it (DE-015, Ade, 24 November 2026).</summary>
    public const string ChangeRequestsScreen = "STATIC_DATA_CHANGE_REQUESTS";

    /// <summary>Whether a function maintains or approves a table of static data (SD_*_MAINTAIN, SD_*_APPROVE).</summary>
    public static bool ChangesStaticData(string code) =>
        code.StartsWith("SD_", StringComparison.Ordinal) && (code.EndsWith("_MAINTAIN", StringComparison.Ordinal) || code.EndsWith("_APPROVE", StringComparison.Ordinal));

    private static readonly string[] Configuration =
    [
        "CONFIG_ANALYTICS", "CONFIG_AUDIT", "CONFIG_BILLING", "CONFIG_CLAIMS_FRAMEWORK", "CONFIG_COMMUNICATIONS", "CONFIG_COMPLIANCE", "CONFIG_DISTRIBUTION",
        "CONFIG_DOCUMENTS", "CONFIG_FINANCE", "CONFIG_GENERAL", "CONFIG_HEALTH", "CONFIG_IDENTITY", "CONFIG_INTEGRATION", "CONFIG_LIFE", "CONFIG_PARTY",
        "CONFIG_PAYMENTS", "CONFIG_PRODUCT_FACTORY", "CONFIG_RATING", "CONFIG_REINSURANCE", "CONFIG_RULES", "CONFIG_SALES", "CONFIG_STATIC_DATA", "CONFIG_TENANCY",
        "CONFIG_WORKFLOW", // CONFIG_SALES: Sales' baseline too (OQ-245 item 8)
    ];

    public static readonly IReadOnlyList<RoleTemplate> All =
    [
        new("TENANT_ADMIN", "Tenant administrator", "STAFF", "Users, roles and their grants, access reviews, the tenant's static data governance and identity and tenant configuration",
            ["IDENTITY_ACCESS", "STATIC_DATA", "CONFIG_IDENTITY", "CONFIG_TENANCY", "CONFIG_STATIC_DATA", "CONFIG_WORKFLOW", "AUDIT",
                "CONFIG_COMMUNICATIONS", "CONFIG_DOCUMENTS", "CONFIG_ANALYTICS"], // DE-005 (Ade, 24 November 2026)
            // OQ-072: the second escalation of parked deliveries is its, so it lists them, read only (Ade, 25 November 2026).
            Extra: [.. Approving, "INTEGRATION_PARKED_DELIVERIES"],
            PrivilegedGrants: ["ASSIGN_ROLE", "REVOKE_ROLE", "SD_IDENTITY_AND_ACCESS_MANAGEMENT_MAINTAIN", "SD_IDENTITY_AND_ACCESS_MANAGEMENT_APPROVE"],
            Approves: ["PRIVILEGED_ROLE", "EXTERNAL_SUBJECT_LINK", "STATIC_DATA_T1", "STATIC_DATA_T2"]),
        new("PRODUCT_MANAGER", "Product manager", "STAFF", "Products, rating and rules, and their configuration",
            ["PRODUCT_FACTORY", "RATING", "RULES", "CONFIG_PRODUCT_FACTORY", "CONFIG_RATING", "CONFIG_RULES"], Extra: Approving, // DE-001
            Approves: ["PRODUCT_PUBLICATION", "STATIC_DATA_T1", "STATIC_DATA_T2"]),
        new("GENERAL_UNDERWRITER", "General underwriter", "STAFF", "Risk objects, quotes, policies, endorsements and renewals for General",
            ["GENERAL_RISK_OBJECTS", "GENERAL_QUOTATION", "GENERAL_POLICY_ADMIN", "GENERAL_RENEWALS", "PARTIES", "CONSENT_PREFERENCES", "DOCUMENTS"], // DE-003
            Excluded: ["PARTY_BANK_ACCOUNT_VERIFY", .. DueDiligenceCompliance, .. NamedHoldersOnly], Extra: [.. Quoting, .. Approving], // DE-001, DE-058
            Approves: ["ENDORSEMENT", "GENERAL_NON_RENEWAL"]), // DE-002
        new("LIFE_UNDERWRITER", "Life underwriter", "STAFF", "Proposals, underwriting cases, policies, values and group schemes for Life",
            ["LIFE_NEW_BUSINESS", "LIFE_UNDERWRITING", "LIFE_POLICY_ADMIN", "LIFE_POLICY_VALUES", "LIFE_GROUP_SCHEMES", "PARTIES", "CONSENT_PREFERENCES", "DOCUMENTS"],
            Excluded: ["PARTY_BANK_ACCOUNT_VERIFY", .. DueDiligenceCompliance, .. NamedHoldersOnly], Extra: [.. Quoting, .. Approving], Approves: ["LIFE_UNDERWRITING"]),
        new("CLAIMS_HANDLER", "Claims handler", "STAFF", "Registers, assesses and reserves General and Life claims and recoveries, and drafts payment instructions (the maker)",
            ["CLAIM_REGISTER", "CLAIM_FINANCIALS", "GENERAL_CLAIMS", "GENERAL_RECOVERIES", "LIFE_CLAIMS", "PARTIES", "DOCUMENTS", "DISPUTES_APPEALS"],
            Excluded: ["CLAIMS_RELEASE_INSTRUCTION", "PARTY_BANK_ACCOUNT_VERIFY", .. DueDiligenceAll, .. NamedHoldersOnly]),
        new("CLAIMS_MANAGER", "Claims manager", "STAFF", "Releases payment instructions and approves settlements, Life claims and claim reopens within authority; does not draft instructions",
            ["CLAIM_REGISTER", "CLAIM_FINANCIALS", "GENERAL_CLAIMS", "GENERAL_RECOVERIES", "LIFE_CLAIMS", "PARTIES", "DOCUMENTS", "DISPUTES_APPEALS", "CONFIG_CLAIMS_FRAMEWORK"],
            Extra: Approving, Excluded: ["CLAIMS_DRAFT_INSTRUCTION", "PARTY_BANK_ACCOUNT_VERIFY", .. DueDiligenceAll, .. NamedHoldersOnly],
            Approves: ["CLAIM_SETTLEMENT", "LIFE_CLAIM", "CLAIM_PAYMENT", "STATIC_DATA_T1", "STATIC_DATA_T2", "CLAIM_REOPEN"]), // DE-005; CLM-011 (OQ-232 slice 4)
        new("HEALTH_CLAIMS_ASSESSOR", "Health claims assessor", "STAFF", "Medical claims, preauthorisations, fraud and utilisation cases; providers' quality reviews, and approves overpayment findings",
            ["HEALTH_MEDICAL_CLAIMS", "HEALTH_ACCESS_TO_CARE", "HEALTH_FRAUD_UTILISATION", "PARTIES", "DOCUMENTS"], Excluded: ["PARTY_BANK_ACCOUNT_VERIFY", .. DueDiligenceAll, .. NamedHoldersOnly],
            // DE-004: the provider quality review and its screen; DE-002: the overpayment finding, decided in the inbox and opened on the recoveries screen.
            Extra: ["HEALTH_RECORD_PROVIDER_QUALITY_REVIEW", "HEALTH_PROVIDER_PERFORMANCE", "HEALTH_RECOVERIES", .. Approving], Approves: ["PROVIDER_RECOVERY_FINDING"]),
        new("HEALTH_MEMBERSHIP_ADMINISTRATOR", "Health membership administrator", "STAFF", "Schemes, plans and memberships",
            ["HEALTH_SCHEMES_PLANS", "HEALTH_MEMBERSHIP", "PARTIES", "CONSENT_PREFERENCES", "DOCUMENTS"], Excluded: ["PARTY_BANK_ACCOUNT_VERIFY", .. DueDiligenceCompliance, .. NamedHoldersOnly], Extra: Acknowledging),
        new("LINE_CONFIGURATION_MANAGER", "Line configuration manager", "STAFF",
            "Life, General and Health configuration: each line's rules, codes and parameters, under maker-checker; decides another person's change, never their own",
            ["CONFIG_LIFE", "CONFIG_GENERAL", "CONFIG_HEALTH"], Extra: Approving, Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2"]),
        new("FINANCE_OFFICER", "Finance officer", "STAFF", "Billing, journals and provider payment runs, and builds payout batches (the maker)",
            ["BILLING", "PAYMENTS", "FINANCE", "HEALTH_PROVIDER_PAYMENTS", "CONFIG_BILLING", "CONFIG_PAYMENTS", "CONFIG_FINANCE"],
            Excluded: ["PAYMENTS_RELEASE_BATCH", .. CallbackScreens], Extra: Approving, Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2"]), // DE-001
        new("FINANCE_MANAGER", "Finance manager", "STAFF", "Releases payout batches, verifies payee accounts and approves money movements within authority; does not build batches",
            ["BILLING", "PAYMENTS", "FINANCE", "HEALTH_PROVIDER_PAYMENTS", "CONFIG_BILLING", "CONFIG_PAYMENTS", "CONFIG_FINANCE"],
            Excluded: ["PAYMENTS_BUILD_BATCH", .. CallbackScreens],
            // DE-021: the screens the records it approves open on (commission statements, claim payment instructions, a redress's case), read only.
            Extra: [.. Approving, "PARTY_BANK_ACCOUNTS", "PARTY_BANK_ACCOUNT_VERIFY", "COMMISSION_STATEMENTS", "CLAIM_PAYMENT_INSTRUCTIONS", "SERVICE_COMPLAINTS", .. Reporting],
            PrivilegedGrants: ["TENANT_SWITCH_OFF_MONEY_JOBS", "PAYMENTS_REVERSE"],
            Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2", "REFUND", "CLAIM_PAYMENT", "PAYOUT_RELEASE", "PERIOD_REOPEN", "PROVIDER_PAYMENT_RUN", "COMMISSION_STATEMENT", "BANK_ACCOUNT_VERIFICATION", "CASE_REDRESS",
                "UNKNOWN_PAYMENT_RESOLUTION", "PAYOUT_RETRY", "COMMISSION_CLAWBACK_INVOICE", "CREDIT_NOTE", "DEAD_LETTER_DISCARD", // DE-008, OQ-062 (Ade, 24 November 2026)
                "PROVIDER_CREDIT_NOTE", "PROVIDER_RECOVERY_WRITE_OFF", // DE-002 (Ade, 24 November 2026)
                "PAYMENT_REVERSAL"]), // PAY-006 (OQ-233)
        new("DISTRIBUTION_ADMINISTRATOR", "Distribution administrator", "STAFF", "Intermediaries, commission and their configuration",
            ["INTERMEDIARIES", "COMMISSION", "CONFIG_DISTRIBUTION"], Extra: Approving, Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2"]), // DE-001
        // OQ-230 item 10 (Ade, 2 January 2027): the Sales templates (OQ-245). Sales raises no Workflow approval; its configuration is maker-checker static data.
        new("SALES_OFFICER", "Sales officer", "STAFF",
            "Prospects, opportunities through the pipeline, their quote links and lost reasons, and tenders; reads targets, segments and campaigns; does not reassign, set targets or run campaigns",
            ["SALES"], Excluded: SalesManagerOnly, Extra: ProspectParties),
        new("SALES_MANAGER", "Sales manager", "STAFF",
            "Everything a sales officer does; reassigns prospects and opportunities, sets targets, defines segments, runs campaigns, keeps Sales configuration under maker-checker and runs the Sales reports",
            ["SALES", "CONFIG_SALES"], Extra: [.. ProspectParties, .. Approving, .. Reporting], Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2"]),
        new("REINSURANCE_OFFICER", "Reinsurance officer", "STAFF", "Treaties, cessions and bordereaux", ["REINSURANCE", "CONFIG_REINSURANCE"],
            Extra: Approving, Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2"]), // DE-001
        new("COMPLIANCE_OFFICER", "Compliance officer", "STAFF",
            "Regulatory returns, risk limits, consent, the audit trail and the party search log; complaints, and the impartial review of appeals (PPR 18.6); customer due diligence: screening hits, risk class overrides, FIC reports and unblocking",
            ["REGULATORY_REPORTING", "RISK_LIMITS", "CONSENT_PREFERENCES", "AUDIT", "CONFIG_COMPLIANCE", "CUSTOMER_SERVICE", "CONFIG_PARTY", "CONFIG_AUDIT"], // DE-005
            // DE-019: the documents screen, read only, where a document's legal holds show and a hold's release approval opens, and the record holds screen.
            // OQ-201: the disclosure setting's switch, which brings its screen, and its approval.
            Extra: ["PARTY_SEARCH_LOG", .. DueDiligenceAll, .. Approving, AiDraftProvenance, "DOCUMENTS", "DOCUMENTS_RECORD_HOLDS", ChangeDisclosureSetting, .. Reporting], // DE-019: record holds, read only
            PrivilegedGrants: ["CASE_DECIDE_APPEAL", "PARTY_UNBLOCK_DUE_DILIGENCE"],
            Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2", "LEGAL_HOLD_RELEASE", "DUE_DILIGENCE_RISK_OVERRIDE", "DUE_DILIGENCE_UNBLOCK", "DISCLOSURE_SETTING_CHANGE"]),
        new("DATA_PROTECTION_OFFICER", "Data protection officer", "STAFF",
            "Finds parties, anonymises and merges them, handles data-subject requests, decides portal registrations' party matches, disposes of documents, and places and releases legal holds on documents and the party search log",
            ["CONSENT_PREFERENCES", "AUDIT"],
            // DE-058: data-subject requests are its alone. DE-002: deciding a party match needs party.resolve_match (PARTY_DECIDE_MATCH), no party editing.
            // DE-019: it places and releases record holds, so it reads them (DOCUMENTS_RECORD_HOLDS).
            Extra: ["PARTY_SEARCH_LOG", "PARTY_SEARCH_PARTIES", .. DataSubjectRequests, "PARTY_DECIDE_MATCH", "DOCUMENTS_RECORD_HOLDS", .. Approving],
            PrivilegedGrants: ["PARTY_ANONYMISE", "PARTY_MERGE_PARTIES", "DOCUMENTS_DISPOSE", "DOCUMENTS_PLACE_LEGAL_HOLD", "DOCUMENTS_RELEASE_LEGAL_HOLD",
                "PARTY_PLACE_SEARCH_LOG_HOLD", "PARTY_RELEASE_SEARCH_LOG_HOLD"], Approves: ["PARTY_MATCH_RESOLUTION"]),
        new("CUSTOMER_SERVICE_AGENT", "Customer service agent", "STAFF", "Looks up parties, policies and claims, and their notices and documents; handles enquiries and complaints",
            ["PARTIES", "CONSENT_PREFERENCES", "NOTIFICATIONS", "DOCUMENTS", "CUSTOMER_SERVICE"], Excluded: ["PARTY_BANK_ACCOUNT_VERIFY", .. CallbackScreens, .. DueDiligenceAll, .. NamedHoldersOnly]),
        new("OPERATIONS_ANALYST", "Operations analyst", "STAFF", "Dashboards, parked deliveries and dead letters (retry and replay), webhooks and work queues; decides no approvals and discards nothing",
            ["ANALYTICS", "INTEGRATION_OPERATIONS", "WORKFLOW"], Excluded: ["WORKFLOW_APPROVE", "WORKFLOW_REJECT", ChangeDisclosureSetting]), // OQ-201
        new("INTEGRATION_ADMINISTRATOR", "Integration administrator", "STAFF",
            "Payment and messaging providers' callback endpoints and their secrets, parking settings, and discarding deliveries and messages",
            ["INTEGRATION_OPERATIONS", "CONFIG_INTEGRATION"], Excluded: [ChangeDisclosureSetting], Extra: [.. CallbackScreens, .. Approving], // DE-001, OQ-201
            PrivilegedGrants: ["PAYMENTS_ISSUE_CALLBACK_ENDPOINT", "PAYMENTS_REVOKE_CALLBACK_ENDPOINT", "COMMUNICATIONS_ISSUE_CALLBACK_ENDPOINT",
                "COMMUNICATIONS_REVOKE_CALLBACK_ENDPOINT", "DISCARD_PARKED_DELIVERY", "DISCARD_MESSAGE"], Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2"]),
        new("AUDITOR", "Auditor (read only)", "STAFF", "Every staff screen except medical information and the party search log; no actions, except reading an AI-1 draft's provenance report", ["*"],
            Excluded: SensitiveReadScreens, ScreensOnly: true, Extra: [AiDraftProvenance, "REPORTS_RUN"]),
        new("HEALTH_AUDITOR", "Health auditor (read only)", "STAFF", "Medical information and the party search log, read only (HLT-008)",
            ["HEALTH_MEDICAL_CLAIMS", "HEALTH_ACCESS_TO_CARE", "HEALTH_FRAUD_UTILISATION", "AUDIT"], Extra: ["PARTY_SEARCH_LOG"], ScreensOnly: true),
        new("BROKER", "Broker (portal)", "BROKER", "The broker portal", ["BROKER_PORTAL"]),
        new("MEMBER", "Member (portal)", "CUSTOMER", "The customer portal", ["CUSTOMER_PORTAL"]),
        new("PROVIDER", "Provider (portal)", "PROVIDER", "The provider portal", ["PROVIDER_PORTAL"]),
        new("PLATFORM_ADMIN", "Platform administrator (operator tenant)", "PLATFORM", "Tenants and their lifecycle, first administrators, and the operator's own users",
            ["TENANTS", "IDENTITY_ACCESS", "AUDIT"], Extra: Approving,
            PrivilegedGrants: ["SUSPEND_TENANT", "TERMINATE_TENANT", "CHANGE_ISOLATION_PROFILE", "ASSIGN_ROLE", "REVOKE_ROLE"], Approves: ["TENANT_ADMINISTRATOR"]),
        new("PLATFORM_STATIC_DATA_STEWARD", "Platform static data steward (operator tenant)", "PLATFORM", "Global static data and every module's configuration baseline",
            ["STATIC_DATA", .. Configuration], Extra: Approving, Approves: ["STATIC_DATA_T1", "STATIC_DATA_T2"]),
    ];

    /// <summary>Every function code the catalogue treats, or this review proposes to treat, as privileged.</summary>
    public static IReadOnlySet<string> PrivilegedCodes(IEnumerable<CatalogueFunction> catalogue) =>
        catalogue.Where(f => f.Function.Privileged).Select(f => f.Function.Code).Concat(Privileged.Select(p => p.Function)).ToHashSet(StringComparer.Ordinal);

    /// <summary>The template's functions, from the catalogue as built.</summary>
    public static IReadOnlyList<FunctionDeclaration> Expand(RoleTemplate template, IReadOnlyList<CatalogueFunction> catalogue)
    {
        var privileged = PrivilegedCodes(catalogue);
        var byCode = catalogue.ToDictionary(f => f.Function.Code, f => f.Function, StringComparer.Ordinal);
        var excluded = (template.Excluded ?? []).ToHashSet(StringComparer.Ordinal);
        var auditRole = AuditRoles.Contains(template.Code);
        var codes = catalogue.Where(f => auditRole || !f.Permissions.Contains(AuditRead)).Select(f => f.Function)
            .Where(f => f.Kind != FunctionKind.Job && f.Audiences.Contains(template.ActorType)
                && (template.SubDomains.Contains("*") || template.SubDomains.Contains(f.SubDomain)
                    // DE-025, DE-044 (Ade, 25 November 2026): THE ONE "EVERY STAFF TEMPLATE" RULE. The caller's own tasks and requests
                    // (process area My work) are in every staff template, whatever its sub-domains; screens only for a read-only template.
                    || (template.ActorType == Audiences.Staff && f.ProcessArea == ProcessAreas.MyWork))
                // In no template: a tenant grants AI Assist's functions itself (addendum §5), wherever their screen is (BR-148 put the premium
                // Explain under RATING_CALCULATIONS), except the provenance report and a run's review (Ade, 19 November 2026; OQ-190).
                && f.SubDomain != "AI_ASSIST" && (!f.Code.StartsWith("ASSIST_", StringComparison.Ordinal) || TemplatedAssist.Contains(f.Code))
                && (!template.ScreensOnly || f.Kind == FunctionKind.Screen)
                && !privileged.Contains(f.Code) && !excluded.Contains(f.Code) && !ReportsPendingTemplates.Contains(f.Code))
            .Select(f => f.Code)
            .Concat(template.Extra ?? []).Concat(template.PrivilegedGrants ?? [])
            .ToHashSet(StringComparer.Ordinal);

        // DE-015 (Ade, 24 November 2026): who maintains or approves static data sees the change requests.
        if (codes.Any(ChangesStaticData))
        {
            codes.Add(ChangeRequestsScreen);
        }

        // An action brings the screen it acts on.
        foreach (var code in codes.ToList())
        {
            if (byCode.TryGetValue(code, out var function) && function.Parent is { } parent)
            {
                codes.Add(parent);
            }
        }

        return [.. codes.Select(c => byCode.TryGetValue(c, out var f) ? f : throw new InvalidOperationException($"{template.Code} names {c}, which is not in the catalogue."))
            .OrderBy(f => f.Code, StringComparer.Ordinal)];
    }

    /// <summary>Every template as the API lists it (BR-088), in the order above.</summary>
    public static IReadOnlyList<RoleTemplateSummary> Summaries(IReadOnlyList<CatalogueFunction> catalogue) =>
        [.. All.Select(t => (Template: t, Functions: Expand(t, catalogue))).Select(x => new RoleTemplateSummary(x.Template.Code, x.Template.Name, x.Template.ActorType,
            x.Template.For, x.Functions.Count(f => f.Kind == FunctionKind.Screen), x.Functions.Count(f => f.Kind == FunctionKind.Action)))];

    /// <summary>
    /// One template with its functions as the API returns it (BR-088), or null when no template has the code. Read for a
    /// tenant, <paramref name="refusal"/> gives why the tenant cannot hold a function (FUNCTION_DISABLED,
    /// FEATURE_NOT_ENTITLED), or null when it can, and each function is marked available or not.
    /// </summary>
    public static RoleTemplateView? View(string code, IReadOnlyList<CatalogueFunction> catalogue, Guid? tenantId = null, Func<FunctionDeclaration, string?>? refusal = null) =>
        All.FirstOrDefault(t => t.Code == code) is not { } t
            ? null
            : new RoleTemplateView(t.Code, t.Name, t.ActorType, t.For, t.SubDomains, t.PrivilegedGrants ?? [], t.Approves ?? [], tenantId,
                [.. Expand(t, catalogue).Select(f => (Function: f, Refusal: refusal?.Invoke(f))).Select(x => new RoleTemplateFunction(x.Function.Code,
                    x.Function.Kind == FunctionKind.Screen ? "SCREEN" : "ACTION", x.Function.SubDomain, x.Function.Parent, x.Function.Audiences, x.Function.Privileged,
                    x.Function.Feature, refusal is null ? null : x.Refusal is null, x.Refusal))]);
}

/// <summary>A default role template in the list (BR-088): a starting point for a tenant's own role, never seeded.</summary>
/// <param name="ActorType">Who the role is for: STAFF, PLATFORM (the operator tenant) or a portal's BROKER, CUSTOMER or PROVIDER.</param>
/// <param name="For">What the role does, in a sentence.</param>
public sealed record RoleTemplateSummary(
    string Code, string Name, [property: OneOf("STAFF", "PLATFORM", "BROKER", "CUSTOMER", "PROVIDER")] string ActorType, string For, int Screens, int Actions);

/// <summary>
/// A default role template with its functions (BR-088), expanded from the function catalogue as built. A tenant's copy
/// becomes its own role and function grants, approved like any Tier 1 change; the first-administrator request names
/// TENANT_ADMIN's functions.
/// </summary>
/// <param name="SubDomains">The sub-domains whose functions it covers; <c>*</c> for every staff screen.</param>
/// <param name="PrivilegedGrants">The privileged functions it is meant to hold, named one by one.</param>
/// <param name="Approves">The approval types its authority rows are expected to cover.</param>
/// <param name="TenantId">The tenant the functions' availability is for (the <c>tenantId</c> asked for); null when none was.</param>
public sealed record RoleTemplateView(
    string Code, string Name, [property: OneOf("STAFF", "PLATFORM", "BROKER", "CUSTOMER", "PROVIDER")] string ActorType, string For,
    IReadOnlyList<string> SubDomains, IReadOnlyList<string> PrivilegedGrants, IReadOnlyList<string> Approves, Guid? TenantId,
    IReadOnlyList<RoleTemplateFunction> Functions);

/// <summary>A function of a role template, as the catalogue declares it.</summary>
/// <param name="Parent">The screen an action acts on; null for a screen.</param>
/// <param name="Audiences">The actor types the function is for.</param>
/// <param name="Privileged">Whether assigning a role that holds it needs a PRIVILEGED_ROLE approval (IAM-004).</param>
/// <param name="Feature">The feature a tenant must be entitled to for it (OQ-091); null for the base platform.</param>
/// <param name="Available">
/// Read for a tenant: whether the tenant can hold it now (it has not disabled it and is entitled to its feature), so a
/// console prefills only these. Null when no tenant was asked for.
/// </param>
/// <param name="UnavailableReason">Why it is not available: the refusal a user holding it would get.</param>
public sealed record RoleTemplateFunction(
    string Code, [property: OneOf("SCREEN", "ACTION")] string Kind, string SubDomain, string? Parent, IReadOnlyList<string> Audiences, bool Privileged,
    [property: OneOf("LIFE", "GENERAL", "HEALTH", "REINSURANCE", "BROKER_PORTAL", "PROVIDER_PORTAL", "CUSTOMER_PORTAL")] string? Feature, bool? Available,
    [property: OneOf("FUNCTION_DISABLED", "FEATURE_NOT_ENTITLED")] string? UnavailableReason);

/// <summary>The role templates' names by code, for a role with no label of its own (front-end request, 18 November 2026).</summary>
internal sealed class RoleTemplateNames : Application.Users.IRoleTemplateNames, Contracts.IRoleTemplateCatalogue
{
    private static readonly IReadOnlyDictionary<string, string> Names = RoleTemplates.All.ToDictionary(t => t.Code, t => t.Name, StringComparer.Ordinal);

    private static readonly IReadOnlyList<Contracts.RoleTemplateEntry> Entries = [.. RoleTemplates.All.Select(t => new Contracts.RoleTemplateEntry(t.Code, t.Name))];

    public string? NameOf(string roleCode) => Names.GetValueOrDefault(roleCode);

    public IReadOnlyList<Contracts.RoleTemplateEntry> Templates => Entries;
}
