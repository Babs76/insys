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
using System.Globalization;
using System.Text.Json;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Domain;
using Insys.General.Domain;
using Insys.General.Domain.Claims;
using Insys.General.Domain.Policies;
using Insys.General.Domain.Underwriting;
using Insys.ProductFactory.Contracts;

namespace Insys.General.Application;

public interface IGeneralRepository
{
    /// <summary>Each risk object's zone and the zone's peril in force (F062); risk objects with no zone are left out.</summary>
    Task<IReadOnlyDictionary<Guid, (string Zone, string Peril)>> ZonesOf(IReadOnlyCollection<Guid> riskObjectIds, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The sum insured of the risks of issued and in-force policies in the zone and peril, in the currency, on the day (F062).</summary>
    Task<decimal> LiveExposure(string zone, string peril, string currency, DateOnly day, CancellationToken cancellationToken);

    /// <summary>
    /// What the policy's claims on the coverage for losses in the period have used of its aggregate (F062 §2): every claim's settlements already
    /// paid (the claim's own included, OQ-232 item 13.1), and the other claims' settlements waiting for approval or approved and not yet paid.
    /// </summary>
    Task<decimal> SettledOnCoverage(Guid policyId, string coverage, DateOnly from, DateOnly to, Guid exceptClaimId, CancellationToken cancellationToken);

    /// <summary>The zone and peril exposures of the day's snapshot (general.exposure_snapshot).</summary>
    Task<IReadOnlyList<(string Zone, string Peril, decimal SumInsured, string Currency)>> Snapshot(DateOnly day, CancellationToken cancellationToken);

    /// <summary>
    /// Records the day's alert for a zone, peril and currency and publishes AggregationLimitApproached through General's
    /// outbox (F062 §1, GAP-051); false, with nothing recorded, when that alert was already raised for the day.
    /// </summary>
    Task<bool> RecordLimitApproached(AggregationAlertView alert, string? targetRole, CancellationToken cancellationToken);

    Task<RiskObject?> RiskObject(Guid id, CancellationToken cancellationToken);

    Task<GeneralQuote?> Quote(Guid id, CancellationToken cancellationToken);

    /// <summary>The latest version of a quote number.</summary>
    Task<GeneralQuote?> LatestQuoteVersion(string quoteNumber, CancellationToken cancellationToken);

    Task<GeneralProposal?> Proposal(Guid id, CancellationToken cancellationToken);

    Task<GeneralProposal?> ProposalForQuote(Guid quoteId, CancellationToken cancellationToken);

    Task<GeneralPolicy?> Policy(Guid id, CancellationToken cancellationToken);

    /// <summary>Which of these source references a migrated policy already has.</summary>
    Task<IReadOnlyList<string>> SourceReferencesKnown(IReadOnlyCollection<string> references, CancellationToken cancellationToken);

    Task<GeneralPolicy?> PolicyFromQuote(Guid quoteId, CancellationToken cancellationToken);

    Task<GeneralPolicy?> RenewalOf(Guid policyId, CancellationToken cancellationToken);

    Task<GeneralEndorsement?> Endorsement(Guid id, CancellationToken cancellationToken);

    Task<int> EndorsementCount(Guid policyId, CancellationToken cancellationToken);

    Task<GeneralClaim?> Claim(Guid id, CancellationToken cancellationToken);

    Task<GeneralClaim?> ClaimByNumber(string claimNumber, CancellationToken cancellationToken);

    Task<LossAssessment?> Assessment(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<LossAssessment>> Assessments(Guid claimId, CancellationToken cancellationToken);

    Task<RecoveryCase?> Recovery(Guid id, CancellationToken cancellationToken);

    /// <summary>GEN-011: what the claim's recoveries recovered, in total (0 when none has).</summary>
    Task<decimal> RecoveredOnClaim(Guid claimId, CancellationToken cancellationToken);

    /// <summary>For the daily jobs: issued policies whose period has started, policies in force whose period has ended, and issued quotes past validity.</summary>
    Task<IReadOnlyList<Guid>> PoliciesToStart(DateOnly day, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> PoliciesToExpire(DateOnly day, int limit, CancellationToken cancellationToken);

    /// <summary>Policies in force whose grace ended before the day with instalments still unpaid (F006): cancelled for non-payment.</summary>
    Task<IReadOnlyList<Guid>> PoliciesPastGrace(DateOnly day, int limit, CancellationToken cancellationToken);

    /// <summary>B-001: policies whose approved broker of record change takes effect by the day.</summary>
    Task<IReadOnlyList<Guid>> PoliciesWithIntermediaryDue(DateOnly day, int limit, CancellationToken cancellationToken);

    Task<Domain.Renewals.Renewal?> Renewal(Guid id, CancellationToken cancellationToken);

    /// <summary>The renewal of a policy's period, if one was opened.</summary>
    Task<Domain.Renewals.Renewal?> RenewalOfPeriod(Guid policyId, DateOnly periodEnd, CancellationToken cancellationToken);

    /// <summary>The policy's latest renewal (its period end may since have moved: a non-renewal's extended cover, OQ-132).</summary>
    Task<Domain.Renewals.Renewal?> LatestRenewal(Guid policyId, CancellationToken cancellationToken);

    /// <summary>The renewal the policy was issued on (ON_PAYMENT: its first premium is the customer's acceptance).</summary>
    Task<Domain.Renewals.Renewal?> RenewalIssuedAs(Guid renewalPolicyId, CancellationToken cancellationToken);

    /// <summary>F026: renewals still awaiting the customer's acceptance whose period ends by <paramref name="endsBy"/>, with no open retention case.</summary>
    Task<IReadOnlyList<Guid>> RenewalsAtLapseRisk(DateOnly endsBy, int limit, CancellationToken cancellationToken);

    void Add(Domain.Retention.RetentionCase retentionCase);

    Task<Domain.Retention.RetentionCase?> RetentionCase(Guid id, CancellationToken cancellationToken);

    /// <summary>The policy's open retention case (one at a time).</summary>
    Task<Domain.Retention.RetentionCase?> OpenRetentionCase(Guid policyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Domain.Retention.RetentionCase>> RetentionCases(string? status, Guid? policyId, Guid? beforeId, int limit, CancellationToken cancellationToken);

    /// <summary>How many times the offer was made on the policy, on any of its retention cases (F026: max uses per policy).</summary>
    Task<int> RetentionOfferUses(Guid policyId, string offerCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<Domain.Renewals.Renewal>> Renewals(Domain.Renewals.RenewalStatus? status, Guid? policyId, Guid? beforeId, int limit, CancellationToken cancellationToken);

    /// <summary>Policies of the product in force, not yet reviewed for this period, whose period ends on or before the date (Wave 4 §4.2).</summary>
    Task<IReadOnlyList<Guid>> PoliciesToReview(string productCode, DateOnly lastPeriodEnd, int limit, CancellationToken cancellationToken);

    /// <summary>The claims of the policies, with what was paid on each (a settled claim's settlement).</summary>
    Task<IReadOnlyList<ClaimHistoryItem>> ClaimHistory(IReadOnlyCollection<Guid> policyIds, CancellationToken cancellationToken);

    void Add(Domain.Renewals.Renewal renewal);

    /// <summary>A policy's claims, whatever their state.</summary>
    Task<IReadOnlyList<Guid>> ClaimsOfPolicy(Guid policyId, CancellationToken cancellationToken);

    /// <summary>The policies billed on a billing account (Billing's ArrearsDetected names the account).</summary>
    Task<IReadOnlyList<Guid>> PoliciesOnAccount(Guid billingAccountRef, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> QuotesToExpire(DateOnly day, int limit, CancellationToken cancellationToken);

    /// <summary>Policies of a product in force, not yet invited to renew, whose period ends on or before the date.</summary>
    Task<IReadOnlyList<Guid>> PoliciesToInvite(string productCode, DateOnly lastPeriodEnd, int limit, CancellationToken cancellationToken);

    /// <summary>Policies of the product in force, invited to renew and not renewed, whose period ends on <paramref name="periodEnd"/> (OQ-089).</summary>
    Task<IReadOnlyList<Guid>> PoliciesToRemind(string productCode, DateOnly periodEnd, int limit, CancellationToken cancellationToken);

    /// <summary>Policies of a product in force whose period has ended by the day and that have no renewal.</summary>
    Task<IReadOnlyList<Guid>> PoliciesToRenew(string productCode, DateOnly day, int limit, CancellationToken cancellationToken);

    /// <summary>Replaces the day's exposure snapshot; returns the rows written.</summary>
    Task<int> RefreshExposure(DateOnly day, DateTimeOffset now, CancellationToken cancellationToken);

    void Add(RiskObject riskObject);

    void Add(GeneralQuote quote);

    void Add(GeneralProposal proposal);

    void Add(GeneralPolicy policy);

    /// <summary>Records a policy's effect once (BR-038); a second record of the same one changes nothing.</summary>
    Task AddEffect(PolicyEffect effect, CancellationToken cancellationToken);

    Task<IReadOnlyList<PolicyEffect>> Effects(Guid policyId, CancellationToken cancellationToken);

    void Add(GeneralEndorsement endorsement);

    void Add(GeneralClaim claim);

    /// <summary>Which of these source references a migrated claim already has.</summary>
    Task<IReadOnlyList<string>> ClaimSourceReferencesKnown(IReadOnlyCollection<string> references, CancellationToken cancellationToken);

    void Add(LossAssessment assessment);

    void Add(RecoveryCase recovery);
}

/// <summary>A risk object type's attribute schema as configured (general.cfg_risk_object_types_and_attribute_schemas).</summary>
public sealed record RiskObjectTypeDefinition([property: CodeList(CodeLists.RiskObjectTypes, "object_type")] string ObjectType, int Version, IReadOnlyList<string> Attributes,
    IReadOnlyList<string> Validation);

/// <summary>A renewal rule (general.cfg_renewal_rules).</summary>
/// <summary>A product's renewal rule (general.cfg_renewal_rules): the notice for the invitation, whether it renews by itself, and whether it is re-rated.</summary>
/// <param name="ReminderDays">Days before the period ends to remind a policyholder who has not renewed (OQ-089); empty by default.</param>
/// <param name="Acceptance">How the renewal is accepted (OQ-130): AUTOMATIC, ON_ACCEPTANCE or ON_PAYMENT.</param>
public sealed record RenewalRule(string ProductCode, int NoticeDays, bool AutoRenew, bool ReRating, string InvitationTemplate, IReadOnlyList<int>? ReminderDays = null,
    bool Review = false, string Acceptance = Domain.Renewals.RenewalAcceptance.Automatic);

/// <summary>An insurer's non-renewal reason (general.cfg_non_renewal_reasons, F025, OQ-132).</summary>
public sealed record NonRenewalReason(string ReasonCode, int NoticeDays, string CustomerWording, bool RequiresApproval);

/// <summary>What a product's renewal review checks (general.cfg_renewal_review_rules, Wave 4 §4.2).</summary>
public sealed record RenewalReviewRule(string ProductCode, string? EligibilityRuleset, bool UnderwritingRules, int ClaimsLookbackYears, int ReviewDaysBeforeInvitation);

/// <summary>
/// The tenant's renewal settings (general.cfg_renewal_settings): the worse-terms threshold (OQ-130, default 15 %) and the
/// notice a renewal with changed terms is invited with at least (Wave 4 addition 2, default 31 days).
/// </summary>
/// <param name="LapseRiskDays">F026: a renewal awaiting acceptance this many days before its end opens a LAPSE_RISK case; null: none is opened.</param>
public sealed record RenewalTermsSettings(decimal WorseTermsPct, int ChangedTermsNoticeDays, int? LapseRiskDays = null)
{
    public static readonly RenewalTermsSettings Default = new(15m, 31);
}

/// <summary>A claim as a renewal review reads it: its loss date, state and what was paid on it (the gross).</summary>
public sealed record ClaimHistoryItem(Guid ClaimId, Guid PolicyId, DateOnly LossDate, Domain.Claims.ClaimStatus Status, decimal Paid);

public enum GeneralCode
{
    ReferralReason,
    UnderwritingDecision,
    LossCause,
    Peril,
    CatastropheEvent,
    RecoveryType,
    ValuationBasis,
    SalvageDisposal,
    ClaimPartyRole,
}

/// <summary>The General module's static data in force.</summary>
public interface IGeneralCodes
{
    /// <summary>The zone and peril limits in force (F062).</summary>
    Task<IReadOnlyList<ZoneLimit>> ZoneLimits(DateOnly day, CancellationToken cancellationToken);

    /// <summary>The coverage's aggregate claims limit in force, if any (F062).</summary>
    Task<AggregateLimit?> AggregateLimit(string coverage, DateOnly day, CancellationToken cancellationToken);

    Task<RiskObjectTypeDefinition?> RiskObjectType(string objectType, DateOnly day, CancellationToken cancellationToken);

    Task<int?> QuoteValidityDays(string productCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>
    /// The instalment loading in per cent when the product allows the billing frequency on the day (general.cfg_product_billing_frequencies;
    /// 0 when it sets none); null when it does not allow it.
    /// </summary>
    Task<decimal?> FrequencyLoading(string productCode, string frequency, DateOnly day, CancellationToken cancellationToken);

    /// <summary>
    /// The loss codes in force for a line of business (BR-093): the perils of the line (general.ref_peril_codes.line), and
    /// the loss causes of those perils (general.ref_loss_cause_codes.peril), each with its label, in code order.
    /// </summary>
    Task<(IReadOnlyList<(string Code, string Label)> Perils, IReadOnlyList<(string Code, string Peril, string Label)> Causes)> LossCodes(string line, DateOnly day,
        CancellationToken cancellationToken);

    /// <summary>The policy number prefix (general.cfg_policy_numbering_schemes, product line General).</summary>
    Task<string?> PolicyNumberPrefix(DateOnly day, CancellationToken cancellationToken);

    /// <summary>The reason's refund rule, with its short-period scale's bands when it names one (OQ-133).</summary>
    Task<CancellationRule?> CancellationRule(string reasonCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The product's grace for a billing frequency (general.cfg_grace_period_rules, F006); null when none is in force.</summary>
    Task<GraceTerms?> GraceTerms(string productCode, string frequency, DateOnly day, CancellationToken cancellationToken);

    Task<EndorsementType?> EndorsementType(string code, DateOnly day, CancellationToken cancellationToken);

    Task<RenewalRule?> RenewalRule(string productCode, DateOnly day, CancellationToken cancellationToken);

    Task<IReadOnlyList<RenewalRule>> RenewalRules(DateOnly day, CancellationToken cancellationToken);

    Task<RenewalReviewRule?> RenewalReviewRule(string productCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The claims experience factor for the claims count and loss ratio (OQ-131): the first band that holds both; 1.0 when none does.</summary>
    Task<decimal> ClaimsFactor(string productCode, int claimsCount, decimal? lossRatio, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The tenant's renewal settings in force, else the defaults.</summary>
    Task<RenewalTermsSettings> RenewalSettings(DateOnly day, CancellationToken cancellationToken);

    Task<NonRenewalReason?> NonRenewalReason(string reasonCode, DateOnly day, CancellationToken cancellationToken);

    Task<Domain.Retention.RetentionOfferTerms?> RetentionOffer(string offerCode, DateOnly day, CancellationToken cancellationToken);

    Task<bool> Exists(GeneralCode kind, string code, DateOnly day, CancellationToken cancellationToken);

    /// <summary>REI-005: the dates of an event in force in the catastrophe event register (date_from, date_to), or null.</summary>
    Task<(DateOnly From, DateOnly To)?> CatastropheEventDates(string eventCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>An assessor (or repairer) on an active approved panel for the line (GEN-007).</summary>
    Task<bool> OnPanel(Guid partyId, string line, bool repairer, DateOnly day, CancellationToken cancellationToken);
}

internal static class Users
{
    public static Result<Guid> Require(IExecutionContext execution) =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "This is done by an identified user.");
}

/// <summary>Product Factory's product versions as General sees them.</summary>
internal static class Products
{
    public static ProductTerms Terms(SellableProduct product) =>
        new(product.ProductCode, product.Version, product.Line, product.Coverages,
            product.Limits.Select(l => new CoverageLimit(l.ScheduleCode, l.CoverageCode, l.LimitType, l.Amount, l.Percentage, l.Rule, l.Currency)).ToList(),
            product.CoverStartsOn);

    public static async Task<Result<ProductTerms>> Sellable(ISellableProducts products, Guid tenantId, string productCode, int? version, DateOnly day,
        CancellationToken cancellationToken) =>
        await products.Sellable(tenantId, productCode, version, day, cancellationToken) is { Domain: "GENERAL" } product
            ? Terms(product)
            : Error.Validation(GeneralErrorCodes.ProductNotAvailable, $"{productCode}{(version is null ? "" : $" v{version}")} is not a General product on sale on {day:yyyy-MM-dd}.");

    /// <summary>The version a policy was issued on, whether or not it is still on sale.</summary>
    public static async Task<Result<ProductTerms>> Issued(ISellableProducts products, Guid tenantId, string productCode, int version, DateOnly day,
        CancellationToken cancellationToken) =>
        await products.Version(tenantId, productCode, version, day, cancellationToken) is { } product
            ? Terms(product)
            : Error.Validation(GeneralErrorCodes.ProductNotAvailable, $"{productCode} v{version} is not a published product version.");
}

/// <summary>Risk attributes from JSON: numbers as decimals, strings, booleans and nulls; nothing nested.</summary>
internal static class Attributes
{
    public static Result<IReadOnlyDictionary<string, object?>> Read(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            return Error.Validation(GeneralErrorCodes.AttributesInvalid, "Attributes are a JSON object.");
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in json.EnumerateObject())
        {
            object? value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number when property.Value.TryGetDecimal(out var d) => d,
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => Invalid,
            };
            if (ReferenceEquals(value, Invalid))
            {
                return Error.Validation(GeneralErrorCodes.AttributesInvalid, $"{property.Name} is not a string, number, boolean or null.");
            }

            values[property.Name] = value;
        }

        return values;
    }

    private static readonly object Invalid = new();

    public static string Format(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public sealed record CoverageView([property: CodeList(CodeLists.Coverages, "code")] string CoverageCode, decimal SumInsured, [property: CodeList("product.cfg_limit_and_deductible_schedules", "schedule_code")] string? ExcessScheduleCode, decimal? Premium);

public sealed record RiskView(Guid RiskObjectId, decimal SumInsured, DateOnly? AttachedFrom, DateOnly? DetachedOn, IReadOnlyList<CoverageView> Coverages);

/// <summary>A coverage's sum insured (its limit) and premium at the tenant's share (GEN-010); the premium is null on a quote, rated as a whole.</summary>
public sealed record CoverageShareView(Guid RiskObjectId, [property: CodeList(CodeLists.Coverages, "code")] string CoverageCode, decimal SumInsured, decimal? Premium);

/// <summary>
/// The figures at the tenant's share (GEN-010): its share in per cent (100 without co-insurance, GEN-014), and the annual premium, the sum insured
/// and each coverage's sum insured and premium at that share, each to the cent (OQ-228 item 3). The record's own figures stay at 100%, as rated.
/// </summary>
/// <param name="AnnualPremium">The annual premium at the share; null on a quote not yet rated.</param>
/// <param name="SumInsured">The sum insured of the risks insured at the share (on a policy, those not detached).</param>
public sealed record OwnShareView(decimal SharePct, decimal? AnnualPremium, decimal SumInsured, IReadOnlyList<CoverageShareView> Coverages)
{
    public static OwnShareView Of(GeneralQuote q) => new(q.OwnSharePct, q.Premium is { } premium ? CoInsuranceTerms.ShareOf(premium, q.OwnSharePct) : null,
        CoInsuranceTerms.ShareOf(q.Risks.Sum(r => r.SumInsured), q.OwnSharePct),
        q.Risks.SelectMany(r => r.Coverages.Select(c => new CoverageShareView(r.RiskObjectId, c.CoverageCode, CoInsuranceTerms.ShareOf(c.SumInsured, q.OwnSharePct), null))).ToList());

    public static OwnShareView Of(GeneralPolicy p, DateOnly on)
    {
        var share = p.OwnSharePctOn(on);
        var risks = p.Risks.Where(r => r.DetachedOn is null).ToList();
        return new(share, CoInsuranceTerms.ShareOf(p.AnnualPremium, share), CoInsuranceTerms.ShareOf(risks.Sum(r => r.SumInsured), share),
            risks.SelectMany(r => r.Coverages.Select(c => new CoverageShareView(r.RiskObjectId, c.CoverageCode, CoInsuranceTerms.ShareOf(c.SumInsured, share),
                CoInsuranceTerms.ShareOf(c.Premium, share)))).ToList());
    }
}

/// <summary>
/// A version of the policy's co-insurance arrangement (GEN-009), in effect from <paramref name="EffectiveFrom"/> until the next version's; of two
/// from the same day, the higher sequence. The first is the quote's, from the period start; each later one is a CO_INSURANCE endorsement's.
/// </summary>
/// <param name="EndorsementId">The CO_INSURANCE endorsement that made it; null for the arrangement the policy was issued or renewed with.</param>
/// <param name="LeadFeePct">The lead fee, a per cent of each follower's share of premium deducted from its payable when the tenant leads; 0 otherwise.</param>
/// <param name="CommissionOnOwnShare">When the tenant follows, whether it pays commission on its own share (GEN-010).</param>
public sealed record PolicyCoInsuranceView(int Sequence, DateOnly EffectiveFrom, Guid? EndorsementId, CoInsuranceRole OwnRole, decimal OwnSharePct,
    IReadOnlyList<CoInsurerShare> CoInsurers, decimal LeadFeePct = 0m, bool CommissionOnOwnShare = false)
{
    public static IReadOnlyList<PolicyCoInsuranceView> Of(GeneralPolicy p) => p.CoInsuranceVersions.OrderBy(v => v.EffectiveFrom).ThenBy(v => v.Sequence)
        .Select(v => new PolicyCoInsuranceView(v.Sequence, v.EffectiveFrom, v.EndorsementId, v.OwnRole, v.OwnSharePct, v.Terms.CoInsurers, v.LeadFeePct,
            v.CommissionOnOwnShare)).ToList();
}

/// <param name="ValuationCurrency">The valuation's currency (BR-033): present whenever there is a valuation.</param>
/// <param name="OwnerPartyId">The client the item belongs to (BR-092); null when not known.</param>
public sealed record RiskObjectView(Guid Id, [property: CodeList(CodeLists.RiskObjectTypes, "object_type")] string ObjectType, JsonElement Attributes, int AttributeSchemaVersion,
    decimal? Valuation, [property: CodeList(CodeLists.ValuationBases, "code")] string? ValuationBasis,
    string? ValuationCurrency, string? Subdivision, string? PostalCode, [property: CodeList(CodeLists.RiskZones, "zone_code")] string? RiskZone, RiskObjectStatus Status,
    long RowVersion, Guid? OwnerPartyId = null)
{
    public static RiskObjectView From(RiskObject r) => new(r.Id, r.ObjectType, JsonDocument.Parse(r.Attributes).RootElement.Clone(), r.AttributeSchemaVersion, r.Valuation,
        r.ValuationBasis, r.ValuationCurrency, r.Subdivision, r.PostalCode, r.RiskZone, r.Status, r.RowVersion, r.OwnerPartyId);
}

/// <param name="SpecialConditions">The clause library codes the decision names (DOC-007); a decision from before the library may hold free text.</param>
/// <param name="ManuscriptWordings">The wording the decider wrote for each manuscript clause the decision names, by code; null when none.</param>
public sealed record ReferralView(Guid Id, [property: CodeList(CodeLists.ReferralReasons, "code")] string ReasonCode, [property: OneOf("OPEN", "APPROVED",
    "DECLINED")] string Status, Guid? ReferredBy, Guid? DecidedBy, [property: CodeList(CodeLists.UnderwritingDecisions, "code")] string? DecisionCode,
    IReadOnlyList<string> SpecialConditions,
    string? DeclineReason, IReadOnlyDictionary<string, string>? ManuscriptWordings = null);

/// <summary>A clause on a quote or a policy (DOC-007): its library code, where it came from, and a manuscript clause's wording (the referral decider's).</summary>
public sealed record ClauseView([property: CodeList(CodeLists.Clauses, "clause_code")] string Code,
    [property: OneOf(ClauseSources.Underwriter, ClauseSources.Mandatory, ClauseSources.Referral, ClauseSources.Endorsement)] string Source, string? Wording)
{
    public static IReadOnlyList<ClauseView> Of(IReadOnlyList<CoverClause> clauses) => [.. clauses.Select(c => new ClauseView(c.Code, c.Source, c.Wording))];
}

/// <summary>A version of a policy's clauses (DOC-007): the whole set from its date, made at issue or renewal (no endorsement) or by an endorsement.</summary>
public sealed record PolicyClauseVersionView(int Sequence, DateOnly EffectiveFrom, Guid? EndorsementId, IReadOnlyList<ClauseView> Clauses);

/// <summary>Why a quote priced as it is made could not be rated (BR-095): Rating's error code, and the reason in words.</summary>
public sealed record RatingIssueView(string Code, string Reason)
{
    public static RatingIssueView? Of(GeneralQuote q) => q.RatingIssueCode is { } code ? new RatingIssueView(code, q.RatingIssue!) : null;
}

/// <param name="Premium">The annual premium Rating gave.</param>
/// <param name="PremiumFrequency">The frequency the quote is priced in: the one chosen when the product allows it, otherwise <c>ANNUAL</c>.</param>
/// <param name="InstalmentPremium">Each instalment in <paramref name="PremiumFrequency"/>: the annual premium over the periods per year, with the product's instalment loading for the frequency; the premium itself when annual. Null until rated.</param>
/// <param name="TotalPayable">When a loading applies: what the instalments come to over the year (the annual premium with the loading), as Billing charges it. Null otherwise.</param>
/// <param name="PricedOnCreation">Priced as it is made (a broker's portal quote and its later versions, BR-095): nobody requests its calculation.</param>
/// <param name="RatingIssue">Why it could not be priced, while it stays Draft (BR-095); null otherwise.</param>
public sealed record QuoteView(Guid Id, string QuoteNumber, int QuoteVersion, [property: CodeList("product.cfg_product_definitions_and_versions", "code")] string ProductCode, int ProductVersion, Guid ProposerPartyId, [property: CodeList("commission.mst_intermediary_register", "intermediary_code")] string? IntermediaryCode,
    QuoteStatus Status, DateOnly ValidUntil, DateOnly PeriodStart, DateOnly PeriodEnd, decimal? Premium, string Currency, Guid? RatingRequestId, int? RatingVersion,
    IReadOnlyList<RiskView> Risks, IReadOnlyList<ReferralView> Referrals, long RowVersion, [property: CodeList("tenant.mst_organisation_structure", "node_code")] string? OrgNodeCode = null, Guid? ProposalId = null,
    bool PricedOnCreation = false, RatingIssueView? RatingIssue = null, string PremiumFrequency = QuotePricing.Annual, decimal? InstalmentPremium = null,
    decimal? TotalPayable = null, [property: BuildingBlocks.Contracts.AlwaysPresent] CoInsuranceTerms? CoInsurance = null, OwnShareView? OwnShare = null,
    IReadOnlyList<ClauseView>? Clauses = null)
{
    public static QuoteView From(GeneralQuote q) => new(q.Id, q.QuoteNumber, q.QuoteVersion, q.ProductCode, q.ProductVersion, q.ProposerPartyId, q.IntermediaryCode,
        q.Status, q.ValidUntil, q.PeriodStart, q.PeriodEnd, q.Premium, q.Currency, q.RatingRequestId, q.RatingVersion,
        q.Risks.Select(r => new RiskView(r.RiskObjectId, r.SumInsured, null, null,
            r.Coverages.Select(c => new CoverageView(c.CoverageCode, c.SumInsured, c.ExcessScheduleCode, null)).ToList())).ToList(),
        q.Referrals.Select(r => new ReferralView(r.Id, r.ReasonCode, r.Status, r.ReferredBy, r.DecidedBy, r.DecisionCode, r.SpecialConditions ?? [], r.DeclineReason,
            r.ManuscriptWordings)).ToList(),
        q.RowVersion, q.OrgNodeCode, PricedOnCreation: q.PricedOnCreation, RatingIssue: RatingIssueView.Of(q), PremiumFrequency: q.PremiumFrequency ?? QuotePricing.Annual,
        InstalmentPremium: q.InstalmentPremium ?? q.Premium, TotalPayable: q.TotalPayable, CoInsurance: q.CoInsurance, OwnShare: OwnShareView.Of(q), Clauses: ClauseView.Of(q.Clauses));
}

/// <param name="PolicyId">The policy issued from the proposal's quote (BR-035), on the read; null until it is issued, and on lists.</param>
public sealed record ProposalView(Guid Id, Guid QuoteId, ProposalStatus Status, DateTimeOffset SubmittedAt, JsonElement Declarations, long RowVersion, Guid? PolicyId = null)
{
    public static ProposalView From(GeneralProposal p) => new(p.Id, p.QuoteId, p.Status, p.SubmittedAt, JsonDocument.Parse(p.Declarations).RootElement.Clone(), p.RowVersion);
}

public sealed record CancellationView([property: CodeList(CodeLists.CancellationReasons, "reason_code")] string ReasonCode, DateOnly EffectiveDate, decimal RefundAmount,
    [property: OneOf("PRO_RATA", "SHORT_PERIOD", "NONE")] string RefundBasis, decimal Fee, DateTimeOffset? CancelledAt,
    DateTimeOffset? ReinstatedAt);

/// <summary>
/// What the policy's issue set off in other modules, as it arrives (BR-038): its billing account, and the invoices,
/// documents and reinsurance cessions made for it, each recorded from its event. On the policy read only.
/// </summary>
public sealed record PolicyEffectsView(Guid BillingAccountRef, IReadOnlyList<Guid> InvoiceIds, IReadOnlyList<Guid> DocumentIds, IReadOnlyList<Guid> CessionIds)
{
    public static PolicyEffectsView From(GeneralPolicy policy, IReadOnlyList<PolicyEffect> effects)
    {
        IReadOnlyList<Guid> Of(string type) => [.. effects.Where(e => e.EffectType == type).OrderBy(e => e.Id).Select(e => e.RecordId)];
        return new(policy.BillingAccountRef, Of(PolicyEffect.Invoice), Of(PolicyEffect.Document), Of(PolicyEffect.Cession));
    }
}

/// <summary>
/// A policy in grace (F006): the first unpaid instalment's due date, how many are unpaid, the last day of grace (cancelled
/// for non-payment after it if still unpaid), and whether cover continues in grace. Null on the policy when none is unpaid.
/// </summary>
public sealed record PolicyGraceView(DateOnly ArrearsSince, int UnpaidInstalments, DateOnly GraceUntil, bool CoverDuringGrace);

public sealed record PolicyView(Guid Id, string PolicyNumber, [property: CodeList("product.cfg_product_definitions_and_versions", "code")] string ProductCode, int ProductVersion, int RatingVersion, Guid PolicyholderPartyId, PolicyStatus Status,
    DateOnly PeriodStart, DateOnly PeriodEnd, string Currency, decimal AnnualPremium, Guid BillingAccountRef,
    [property: CodeList(CodeLists.BillingFrequencies, "code")] string? BillingFrequency, [property: CodeList(CodeLists.CollectionMethods, "method_code")] string? CollectionMethod,
    Guid? RenewalOfId, [property: OneOf("ISSUE", "FIRST_PAYMENT")] string CoverStartsOn, DateOnly? FirstPaidOn, IReadOnlyList<RiskView> Risks,
    IReadOnlyList<CancellationView> Cancellations, long RowVersion,
    Guid? QuoteId = null, Guid? ProposalId = null, PolicyEffectsView? Effects = null, decimal? InstalmentLoadingPct = null, PolicyGraceView? Grace = null,
    [property: OneOf(PolicyExpiryReasons.NotRenewedByInsurer, PolicyExpiryReasons.DeclinedByCustomer, PolicyExpiryReasons.Lapsed)] string? ExpiryReason = null,
    string? PolicyholderName = null, string? PolicyholderNumber = null, IReadOnlyList<PolicyCoInsuranceView>? CoInsurance = null, OwnShareView? OwnShare = null,
    IReadOnlyList<ClauseView>? Clauses = null, IReadOnlyList<PolicyClauseVersionView>? ClauseVersions = null)
{
    /// <param name="on">The business date: <c>ownShare</c> is at the share in effect on it (GEN-010), and <c>clauses</c> are those in effect on it (DOC-007).</param>
    public static PolicyView From(GeneralPolicy p, DateOnly on) => new(p.Id, p.PolicyNumber, p.ProductCode, p.ProductVersion, p.RatingVersion, p.PolicyholderPartyId, p.Status,
        p.PeriodStart, p.PeriodEnd, p.Currency, p.AnnualPremium, p.BillingAccountRef, p.BillingFrequency, p.CollectionMethod, p.RenewalOfId, p.CoverStartsOn, p.FirstPaidOn,
        p.Risks.Select(r => new RiskView(r.RiskObjectId, r.SumInsured, r.AttachedFrom, r.DetachedOn,
            r.Coverages.Select(c => new CoverageView(c.CoverageCode, c.SumInsured, c.ExcessScheduleCode, c.Premium)).ToList())).ToList(),
        p.Cancellations.Select(c => new CancellationView(c.ReasonCode, c.EffectiveDate, c.RefundAmount, c.RefundBasis, c.Fee, c.CancelledAt, c.ReinstatedAt)).ToList(),
        p.RowVersion, p.QuoteId, InstalmentLoadingPct: p.InstalmentLoadingPct,
        Grace: p.ArrearsSince is { } since ? new PolicyGraceView(since, p.ArrearsCount, p.GraceUntil!.Value, p.CoverDuringGrace ?? false) : null, ExpiryReason: p.ExpiryReason,
        CoInsurance: PolicyCoInsuranceView.Of(p), OwnShare: OwnShareView.Of(p, on), Clauses: ClauseView.Of(p.ClausesOn(on)),
        ClauseVersions: [.. p.ClauseVersions.Select(v => new PolicyClauseVersionView(v.Sequence, v.EffectiveFrom, v.EndorsementId, ClauseView.Of(v.Clauses)))]);
}

public sealed record EndorsementView(Guid Id, string EndorsementNumber, Guid PolicyId, [property: CodeList(CodeLists.EndorsementTypes, "code")] string EndorsementType,
    DateOnly EffectiveDate, EndorsementStatus Status,
    decimal PremiumDelta, decimal? NewAnnualPremium, string Currency, Guid? RatingRequestId, Guid? DocumentId, IReadOnlyList<EndorsementChange> Changes, long RowVersion,
    Workflow.Contracts.LatestRejection? LatestRejection = null, [property: BuildingBlocks.Contracts.AlwaysPresent] [property: CodeList("commission.mst_intermediary_register", "intermediary_code")] string? NewIntermediaryCode = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] Guid? AppointmentLetterId = null, decimal? AdjustmentPct = null, [property: CodeList(CodeLists.BillingFrequencies, "code")] string? NewBillingFrequency = null,
    CoInsuranceTerms? NewCoInsurance = null, ClauseChanges? ClauseChanges = null)
{
    public static EndorsementView From(GeneralEndorsement e) => new(e.Id, e.EndorsementNumber, e.PolicyId, e.EndorsementType, e.EffectiveDate, e.Status,
        e.PremiumDelta, e.NewAnnualPremium, e.Currency, e.RatingRequestId, e.DocumentId, e.Changes, e.RowVersion, null, e.NewIntermediaryCode, e.AppointmentLetterId, e.AdjustmentPct, e.NewBillingFrequency,
        e.NewCoInsurance, e.ClauseChanges);
}

public sealed record ClaimPartyView(Guid PartyId, [property: CodeList(CodeLists.ClaimPartyRoles, "code")] string Role, string? InsurerRef);

/// <param name="ClaimedAmount">What the settlement is measured against (OQ-102): the accepted assessment less the excess, in the settlement's
/// currency. A settlement below it is a partial approval.</param>
/// <param name="RequestedBy">Who requested the settlement's approval (BR-035).</param>
/// <param name="BankAccountId">The payee's bank account the settlement is paid to (BR-035).</param>
public sealed record SettlementView(decimal Amount, string Currency, Guid PayeePartyId, [property: CodeList(CodeLists.ReserveTypes, "code")] string ReserveType, bool Pending,
    Guid? ApprovalId, decimal? ClaimedAmount = null,
    Guid? RequestedBy = null, Guid? BankAccountId = null);

public sealed record ClaimView(Guid Id, string? ClaimNumber, Guid PolicyId, Guid? RiskObjectId, [property: CodeList(CodeLists.Coverages, "code")] string CoverageCode, DateOnly LossDate, DateTimeOffset NotifiedAt,
    [property: CodeList(CodeLists.LossCauses, "cause_code")] string CauseCode, [property: CodeList(CodeLists.Perils, "peril_code")] string PerilCode,
    [property: CodeList(CodeLists.CatastropheEvents, "event_code")] string? CatEventCode, ClaimStatus Status,
    [property: CodeList(CodeLists.ClaimDecisionReasons, "code")] string? DecisionCode, string? DecisionRationale, SettlementView? Settlement,
    IReadOnlyList<ClaimPartyView> Parties, long RowVersion,
    [property: OneOf(ClaimDecisionOutcomes.Approved, ClaimDecisionOutcomes.PartlyApproved, ClaimDecisionOutcomes.Declined), BuildingBlocks.Contracts.AlwaysPresent] string? Outcome = null,
    Workflow.Contracts.LatestRejection? LatestRejection = null, string? LossDescription = null, Guid? DecidedBy = null, DateTimeOffset? DecidedAt = null,
    ClaimPaymentSplitView? PaymentSplit = null, [property: BuildingBlocks.Contracts.AlwaysPresent] ClaimReopenView? Reopen = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] ClaimFiguresView? Figures = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] ClaimCoInsuranceView? CoInsurance = null)
{
    public static ClaimView From(GeneralClaim c) => new(c.Id, c.ClaimNumber, c.PolicyId, c.RiskObjectId, c.CoverageCode, c.LossDate, c.NotifiedAt, c.CauseCode, c.PerilCode,
        c.CatEventCode, c.Status, c.DecisionCode, c.DecisionRationale,
        c.SettlementAmount is { } amount ? new SettlementView(amount, c.SettlementCurrency!, c.SettlementPayeePartyId!.Value, c.SettlementReserveType!, c.SettlementPending,
            c.SettlementApprovalId, c.ClaimedAmount, c.SettlementRequestedBy, c.SettlementBankAccountId) : null,
        c.Parties.Select(p => new ClaimPartyView(p.PartyId, p.Role, p.InsurerRef)).ToList(), c.RowVersion, c.DecisionOutcome, null, c.Description, c.DecidedBy, c.DecidedAt,
        c.PremiumOffset > 0 && c.SettlementAmount is { } gross ? new ClaimPaymentSplitView(gross, c.PremiumOffset, gross - c.PremiumOffset) : null,
        new ClaimReopenView(c.ReopenPending, c.ReopenRequestedBy, c.ReopenRequestedAt));
}

/// <summary>
/// CLM-011: reopening the claim, which needs a second person's approval (CLAIM_REOPEN). While it waits the claim stays closed or declined.
/// </summary>
/// <param name="Pending">A reopen waits for approval; a second one is refused until it ends.</param>
/// <param name="RequestedBy">Who asked for the waiting reopen; null when none waits.</param>
/// <param name="LatestRejection">How the claim's latest reopen approval ended without being granted (OQ-113), on GET /general/claims/{id} only.</param>
public sealed record ClaimReopenView(bool Pending, Guid? RequestedBy, DateTimeOffset? RequestedAt, Workflow.Contracts.LatestRejection? LatestRejection = null);

/// <summary>
/// CLM-013: the figures the claim screen shows, read on GET /general/claims/{id} only (null on every other response). Each figure is null when it
/// can't be read (the product's terms aren't issued, the coverage has no aggregate). Amounts are in <paramref name="Currency"/>, the policy's.
/// </summary>
/// <param name="PremiumPosition">The policy's arrears, from Billing (its instalments past due and unpaid); zeros when nothing is overdue.</param>
/// <param name="CoverageLimit">The most a settlement of the claim can be under the coverage's sum insured, limits and sublimits (GEN-008), as the settlement applies them.</param>
/// <param name="AggregateLimit">The coverage's aggregate claims limit for the period (F062 §2); null when it has none.</param>
/// <param name="AggregateRemaining">What remains of it after the settlements of the policy's other claims on the coverage in the period and what this claim was already paid, as a settlement of this claim is checked against.</param>
/// <param name="RemainingLimit">The lesser of <paramref name="CoverageLimit"/> less what the claim was already paid (OQ-232 item 13.1) and <paramref name="AggregateRemaining"/>: the most this claim can still be settled at.</param>
public sealed record ClaimFiguresView(string Currency, ClaimPremiumPositionView PremiumPosition, decimal? CoverageLimit, decimal? AggregateLimit, decimal? AggregateRemaining,
    decimal? RemainingLimit);

/// <summary>
/// GEN-011 (OQ-228 slice 3): a claim on a co-insured policy, read on GET /general/claims/{id} only (null on every other response, and for a policy
/// without an arrangement, GEN-014). Its figures are kept at 100% (<paramref name="AtHundred"/>); <paramref name="Shares"/> gives each participant's share
/// of each, the tenant's first, by the arrangement version in effect on the loss date (<paramref name="EffectiveFrom"/>). Every participant but the lead
/// has its share to the cent, half away from zero; the lead keeps what remains, so the shares add up to each figure. Amounts are in
/// <paramref name="Currency"/>, the policy's.
/// </summary>
/// <param name="Sequence">The arrangement version in effect on the loss date, as the policy's coInsurance lists it.</param>
public sealed record ClaimCoInsuranceView(int Sequence, DateOnly EffectiveFrom, CoInsuranceRole OwnRole, decimal OwnSharePct, string Currency, ClaimCoInsuranceFigures AtHundred,
    IReadOnlyList<ClaimCoInsurerShareView> Shares)
{
    public static ClaimCoInsuranceView Of(PolicyCoInsurance arrangement, string currency, decimal reserve, decimal paid, decimal recovered)
    {
        var terms = arrangement.Terms;
        var reserves = ClaimShares.Of(reserve, terms);
        var payments = ClaimShares.Of(paid, terms);
        var recoveries = ClaimShares.Of(recovered, terms);
        return new(arrangement.Sequence, arrangement.EffectiveFrom, terms.OwnRole, terms.OwnSharePct, currency, new ClaimCoInsuranceFigures(reserve, paid, recovered, paid - recovered),
            reserves.Select((r, i) => new ClaimCoInsurerShareView(r.PartyId, r.Role, r.SharePct,
                new ClaimCoInsuranceFigures(r.Amount, payments[i].Amount, recoveries[i].Amount, payments[i].Amount - recoveries[i].Amount))).ToList());
    }
}

/// <summary>GEN-011: a claim's figures, at 100% or at one participant's share.</summary>
/// <param name="Reserve">The outstanding reserve, every reserve type together (the Claims Framework's reserves less payments).</param>
/// <param name="Paid">What the claim's settlements paid, gross (with any premium deducted, OQ-137).</param>
/// <param name="Recovered">What its recoveries recovered (salvage, subrogation).</param>
/// <param name="Net">Paid less recovered: at a follower's share when the tenant leads, what the follower owes on the claim.</param>
public sealed record ClaimCoInsuranceFigures(decimal Reserve, decimal Paid, decimal Recovered, decimal Net);

/// <summary>GEN-011: one participant's share of a claim: the tenant (<paramref name="PartyId"/> null) or a co-insurer, its role and share, and its figures.</summary>
public sealed record ClaimCoInsurerShareView(Guid? PartyId, CoInsuranceRole Role, decimal SharePct, ClaimCoInsuranceFigures Figures);

/// <summary>CLM-013: the policy's premium position (Billing's IPolicyArrears): instalments past due whose invoice is unpaid, the oldest due date, and what remains unpaid.</summary>
public sealed record ClaimPremiumPositionView(int OverdueInstalments, DateOnly? OldestDueDate, decimal Outstanding);

/// <summary>A settlement paid less the policy's arrears (F006, OQ-137): the gross the claim pays, the premium deducted, and the net the payee receives.</summary>
public sealed record ClaimPaymentSplitView(decimal Gross, decimal PremiumDeducted, decimal Net);

public sealed record EstimateView(Guid Id, Guid RepairerPartyId, decimal Amount, string Currency, [property: OneOf("SUBMITTED", "ACCEPTED", "REJECTED")] string Status);

/// <param name="Currency">Of the assessed amount, the excess and every estimate: the claim's policy's (BR-033).</param>
public sealed record AssessmentView(Guid Id, Guid ClaimId, Guid AssessorPartyId, AssessmentStatus Status, decimal? AssessedAmount, decimal? ExcessApplied, string Currency,
    Guid? ReportDocumentId, DateTimeOffset? AssessedAt, IReadOnlyList<EstimateView> Estimates, long RowVersion)
{
    public static AssessmentView From(LossAssessment a) => new(a.Id, a.ClaimId, a.AssessorPartyId, a.Status, a.AssessedAmount, a.ExcessApplied, a.Currency,
        a.ReportDocumentId, a.AssessedAt, a.Estimates.Select(e => new EstimateView(e.Id, e.RepairerPartyId, e.Amount, a.Currency, e.Status)).ToList(), a.RowVersion);
}

public sealed record SalvageView(Guid Id, string Description, [property: CodeList(CodeLists.DisposalMethods, "code")] string? DisposalMethod, decimal? Proceeds, string Currency);

/// <param name="Currency">Of the expected and recovered amounts and every salvage item's proceeds: the claim's policy's (BR-033).</param>
public sealed record RecoveryView(Guid Id, Guid ClaimId, [property: CodeList(CodeLists.RecoveryTypes, "code")] string RecoveryType, Guid? CounterpartyPartyId,
    decimal ExpectedAmount, decimal RecoveredAmount, string Currency,
    RecoveryStatus Status, IReadOnlyList<SalvageView> Salvage, long RowVersion)
{
    public static RecoveryView From(RecoveryCase r) => new(r.Id, r.ClaimId, r.RecoveryType, r.CounterpartyPartyId, r.ExpectedAmount, r.RecoveredAmount, r.Currency, r.Status,
        r.Salvage.Select(s => new SalvageView(s.Id, s.Description, s.DisposalMethod, s.Proceeds, r.Currency)).ToList(), r.RowVersion);
}
