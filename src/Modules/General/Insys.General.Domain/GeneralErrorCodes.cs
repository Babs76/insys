/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : General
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

namespace Insys.General.Domain;

public static class GeneralErrorCodes
{
    /// <summary>F062 §2: the settlement is more than what remains of the coverage's aggregate claims limit (GEN-008).</summary>
    [ErrorCode(422, "error.general.aggregate_limit_exceeded")]
    public const string AggregateLimitExceeded = "AGGREGATE_LIMIT_EXCEEDED";

    [ErrorCode(422, "error.general.attribute_schema_invalid")]
    public const string AttributeSchemaInvalid = "ATTRIBUTE_SCHEMA_INVALID";

    [ErrorCode(422, "error.general.attributes_invalid")]
    public const string AttributesInvalid = "RISK_ATTRIBUTES_INVALID";

    [ErrorCode(422, "error.general.valuation_basis_required")]
    public const string ValuationBasisRequired = "VALUATION_BASIS_REQUIRED";

    [ErrorCode(422, "error.general.valuation_currency_required")]
    public const string ValuationCurrencyRequired = "VALUATION_CURRENCY_REQUIRED";

    [ErrorCode(422, "error.general.outside_product_limits")]
    public const string OutsideProductLimits = "OUTSIDE_PRODUCT_LIMITS";

    [ErrorCode(422, "error.general.rating_mismatch")]
    public const string RatingMismatch = "RATING_MISMATCH";

    /// <summary>
    /// A referral decided by someone whose roles hold no underwriting authority (rules.cfg_authority_matrices) for the quote's
    /// product, covering its total sum insured and the decision code.
    /// </summary>
    [ErrorCode(403, "error.general.underwriting_authority_exceeded")]
    public const string UnderwritingAuthorityExceeded = "GENERAL_UW_AUTHORITY_EXCEEDED";

    /// <summary>A loss notified with a peril or cause not valid for the policy's product line, or a cause of another peril (the BR-093 list).</summary>
    [ErrorCode(422, "error.general.loss_code_not_for_line")]
    public const string LossCodeNotForLine = "GENERAL_LOSS_CODE_NOT_FOR_LINE";

    /// <summary>A policy billed in another frequency than the one its quote was priced in (and loaded for).</summary>
    [ErrorCode(422, "error.general.frequency_not_quoted")]
    public const string FrequencyNotQuoted = "GENERAL_FREQUENCY_NOT_QUOTED";

    /// <summary>A quote priced as it is made (BR-095) whose risk objects give different values for the same rating input; it stays Draft.</summary>
    [ErrorCode(422, "error.general.rating_inputs_differ")]
    public const string RatingInputsDiffer = "RATING_INPUTS_DIFFER";

    [ErrorCode(409, "error.general.quote_expired")]
    public const string QuoteExpired = "QUOTE_EXPIRED";

    [ErrorCode(409, "error.general.quote_not_accepted")]
    public const string QuoteNotAccepted = "QUOTE_NOT_ACCEPTED";

    [ErrorCode(422, "error.general.product_not_available")]
    public const string ProductNotAvailable = "PRODUCT_NOT_AVAILABLE";

    [ErrorCode(422, "error.general.outside_policy_period")]
    public const string OutsidePolicyPeriod = "OUTSIDE_POLICY_PERIOD";

    /// <summary>Wave 4 §4.2: a reviewed product's policy renews once its review offered terms.</summary>
    [ErrorCode(409, "error.general.renewal_not_offered")]
    public const string RenewalNotOffered = "GENERAL_RENEWAL_NOT_OFFERED";

    /// <summary>F026: a retention offer made on the policy as often as its uses allow.</summary>
    /// <summary>B-001, Wave 4 addition 3: a broker of record change is submitted only with the policyholder's appointment letter.</summary>
    [ErrorCode(422, "error.general.appointment_letter_required")]
    public const string AppointmentLetterRequired = "APPOINTMENT_LETTER_REQUIRED";

    [ErrorCode(409, "error.general.retention_offer_used_up")]
    public const string RetentionOfferUsedUp = "RETENTION_OFFER_USED_UP";

    /// <summary>F026: the retention offer's authority role is not one of the caller's roles.</summary>
    [ErrorCode(403, "error.general.retention_offer_not_permitted")]
    public const string RetentionOfferAuthority = "RETENTION_OFFER_NOT_PERMITTED";

    [ErrorCode(422, "error.general.rule_not_specified")]
    public const string RuleNotSpecified = "GENERAL_RULE_NOT_SPECIFIED";

    [ErrorCode(409, "error.general.reinstatement_not_permitted")]
    public const string ReinstatementNotPermitted = "REINSTATEMENT_NOT_PERMITTED";

    [ErrorCode(422, "error.general.not_covered")]
    public const string NotCovered = "LOSS_NOT_COVERED";

    [ErrorCode(422, "error.general.endorsement_change_invalid")]
    public const string EndorsementChangeInvalid = "ENDORSEMENT_CHANGE_INVALID";

    [ErrorCode(422, "error.general.rationale_required")]
    public const string RationaleRequired = "DECISION_RATIONALE_REQUIRED";

    [ErrorCode(422, "error.general.nothing_to_settle")]
    public const string NothingToSettle = "NOTHING_TO_SETTLE";

    [ErrorCode(422, "error.general.assessor_not_on_panel")]
    public const string AssessorNotOnPanel = "ASSESSOR_NOT_ON_PANEL";

    [ErrorCode(422, "error.general.code_not_in_force")]
    public const string CodeNotInForce = "GENERAL_CODE_NOT_IN_FORCE";

    [ErrorCode(422, "error.general.renewal_needs_rating")]
    public const string RenewalNeedsRating = "RENEWAL_NEEDS_RATING";

    [ErrorCode(422, "error.general.bank_account_not_payable")]
    public const string BankAccountNotPayable = "BANK_ACCOUNT_NOT_PAYABLE";

    [ErrorCode(409, "error.general.approval_subject_changed")]
    public const string ApprovalSubjectChanged = "SETTLEMENT_SUBJECT_CHANGED";

    [ErrorCode(409, "error.general.assessment_not_accepted")]
    public const string AssessmentNotAccepted = "ASSESSMENT_NOT_ACCEPTED";

    /// <summary>GEN-009: an arrangement without exactly one lead, with a co-insurer twice, or with a share at or below 0, at or above 100%, or past four decimals.</summary>
    [ErrorCode(422, "error.general.co_insurance_invalid", Means = "A co-insurance arrangement names at least one co-insurer, each once, exactly one lead among you and the co-insurers, and every share above 0 and below 100%, to at most four decimals.",
        Remedy = "Correct the roles and shares, then save again.")]
    public const string CoInsuranceInvalid = "GENERAL_COINSURANCE_INVALID";

    /// <summary>GEN-009: the shares of an arrangement don't total exactly 100%.</summary>
    [ErrorCode(422, "error.general.co_insurance_shares_not_whole", Means = "The shares of the co-insurance arrangement, yours included, don't total exactly 100%.",
        Remedy = "Change the shares so they total 100%, then save again.")]
    public const string CoInsuranceSharesNotWhole = "GENERAL_COINSURANCE_NOT_100";

    /// <summary>GEN-009: a follower's share, the tenant's included when it follows, is above the lead's.</summary>
    [ErrorCode(422, "error.general.co_insurance_follower_above_lead", Means = "A follower's share is larger than the lead insurer's share; no follower's share may exceed the lead's.",
        Remedy = "Lower that follower's share, or make the insurer with the largest share the lead.")]
    public const string CoInsuranceFollowerAboveLead = "GENERAL_COINSURANCE_ABOVE_LEAD";

    /// <summary>GEN-009, A-001 note (c): a co-insurer named who doesn't hold Party's CO_INSURER role today.</summary>
    [ErrorCode(422, "error.general.co_insurer_role_missing", Means = "A party named as a co-insurer doesn't hold the CO_INSURER role today.",
        Remedy = "Give the party the CO_INSURER role in Parties, or choose another co-insurer.")]
    public const string CoInsurerRoleMissing = "GENERAL_COINSURER_ROLE_MISSING";
}
