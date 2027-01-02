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
using Insys.General.Domain.Underwriting;

namespace Insys.General.Domain.Policies;

/// <summary>States from domain-model.json (general › GeneralEndorsement).</summary>
public enum EndorsementStatus
{
    Draft,
    Rated,
    PendingApproval,
    Approved,
    Rejected,
    Applied,
}

public enum EndorsementTrigger
{
    RateEndorsement,
    SubmitEndorsement,
    ApproveEndorsement,
    RejectEndorsement,
    PolicyUpdated,
}

public enum EndorsementAction
{
    AttachRisk,
    DetachRisk,
    ChangeRisk,
}

/// <summary>
/// One change of an endorsement's change set: attach a risk object with its coverages, detach one, or change one's sum
/// insured and coverages (a coverage with sum insured 0 is removed).
/// </summary>
public sealed record EndorsementChange(EndorsementAction Action, Guid RiskObjectId, decimal? SumInsured, IReadOnlyList<CoverageRequest> Coverages);

/// <summary>An endorsement type (general.cfg_endorsement_types): how its premium change is charged.</summary>
public sealed record EndorsementType(string Code, string PremiumMethod, IReadOnlyList<string> Documents, bool RequiresUnderwriting);

/// <summary>Asks Workflow for a second person's approval (SRS-002, ADR-009).</summary>
/// <param name="ExceededLimit">The zone and peril limit the endorsement's added sum insured would exceed (F062 §1), for the approver.</param>
public sealed record EndorsementSubmitted(Guid EndorsementId, string EndorsementNumber, Guid RequestedBy, decimal PremiumDelta, string Currency, DateTimeOffset OccurredAt,
    string? ExceededLimit = null)
    : IDomainEvent;

public sealed record GeneralEndorsementApproved(Guid EndorsementId, Guid PolicyId, Guid ApprovalId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The GeneralEndorsement aggregate (general.endorsement): effective within the policy period (GEN-003); its premium
/// change comes from a rating request; it changes the policy only after approval.
/// </summary>
public sealed class GeneralEndorsement : AggregateRoot<Guid>
{
    public static readonly StateMachine<EndorsementStatus, EndorsementTrigger> Lifecycle = new StateMachine<EndorsementStatus, EndorsementTrigger>()
        .Allow(EndorsementStatus.Draft, EndorsementTrigger.RateEndorsement, EndorsementStatus.Rated)
        .Allow(EndorsementStatus.Rated, EndorsementTrigger.SubmitEndorsement, EndorsementStatus.PendingApproval)
        .Allow(EndorsementStatus.PendingApproval, EndorsementTrigger.ApproveEndorsement, EndorsementStatus.Approved)
        .Allow(EndorsementStatus.PendingApproval, EndorsementTrigger.RejectEndorsement, EndorsementStatus.Rejected)
        .Allow(EndorsementStatus.Approved, EndorsementTrigger.PolicyUpdated, EndorsementStatus.Applied);

    private List<EndorsementChange> _changes = [];

    private GeneralEndorsement()
    {
    }

    public string EndorsementNumber { get; private set; } = "";

    /// <summary>The currency of the premium change and new annual premium: the policy's (BR-033).</summary>
    public string Currency { get; private set; } = "";

    public Guid PolicyId { get; private set; }

    public string EndorsementType { get; private set; } = "";

    public DateOnly EffectiveDate { get; private set; }

    /// <summary>The premium charged for the rest of the period by the type's premium method.</summary>
    public decimal PremiumDelta { get; private set; }

    public decimal? NewAnnualPremium { get; private set; }

    public EndorsementStatus Status { get; private set; }

    public IReadOnlyList<EndorsementChange> Changes
    {
        get => _changes;
        private set => _changes = value.ToList();
    }

    public Guid? DocumentId { get; private set; }

    public Guid? RatingRequestId { get; private set; }

    public Guid? RequestedBy { get; private set; }

    public Guid? ApprovalId { get; private set; }

    public Guid? DecidedBy { get; private set; }

    /// <summary>B-001: the intermediary an INTERMEDIARY endorsement moves the policy to, from its effective date.</summary>
    public string? NewIntermediaryCode { get; private set; }

    /// <summary>B-001, Wave 4 addition 3: the policyholder's broker appointment letter, a document filed against the endorsement.</summary>
    public Guid? AppointmentLetterId { get; private set; }

    /// <summary>B-001: an endorsement that moves the policy to another intermediary (a broker of record change).</summary>
    public bool ChangesIntermediary => NewIntermediaryCode is not null;

    /// <summary>The endorsement type of a broker of record change (B-001, addendum §4.8).</summary>
    public const string IntermediaryType = "INTERMEDIARY";

    /// <summary>
    /// B-001: a broker of record change. It changes nothing in the cover, so it is rated at once at the current premium (no
    /// change); it needs the policyholder's appointment letter before it is submitted, and a second person's approval (OQ-134).
    /// </summary>
    public static Result<GeneralEndorsement> DraftIntermediaryChange(Guid id, string number, GeneralPolicy policy, EndorsementType type, DateOnly effectiveDate,
        string newIntermediaryCode, Guid requestedBy)
    {
        if (type.Code != IntermediaryType)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"A broker of record change is an {IntermediaryType} endorsement.");
        }

        if (newIntermediaryCode == policy.IntermediaryCode)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"Policy {policy.PolicyNumber} is already with {newIntermediaryCode}.");
        }

        if (policy.Status is not (PolicyStatus.Issued or PolicyStatus.InForce))
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Policy {policy.PolicyNumber} is {policy.Status}.");
        }

        if (effectiveDate < policy.PeriodStart || effectiveDate > policy.PeriodEnd)
        {
            return Error.Validation(GeneralErrorCodes.OutsidePolicyPeriod,
                $"{effectiveDate:yyyy-MM-dd} is outside the policy period {policy.PeriodStart:yyyy-MM-dd} to {policy.PeriodEnd:yyyy-MM-dd} (GEN-003).");
        }

        var endorsement = new GeneralEndorsement
        {
            Id = Guard.NotEmpty(id), EndorsementNumber = Guard.MaxLength(number, 20), PolicyId = policy.Id, EndorsementType = type.Code, EffectiveDate = effectiveDate,
            RequestedBy = requestedBy, Status = EndorsementStatus.Draft, Currency = policy.Currency, NewIntermediaryCode = Guard.MaxLength(newIntermediaryCode, 15),
            NewAnnualPremium = policy.AnnualPremium, PremiumDelta = 0m,
        };
        var rated = endorsement.Fire(EndorsementTrigger.RateEndorsement);
        if (rated.IsFailure)
        {
            return rated.Error;
        }

        endorsement.MarkChanged();
        return endorsement;
    }

    /// <summary>B-007: the per cent a PREMIUM_ADJUSTMENT endorsement moves the annual premium by; negative for a discount.</summary>
    public decimal? AdjustmentPct { get; private set; }

    /// <summary>B-008: the frequency a BILLING_FREQUENCY endorsement moves the policy to.</summary>
    public string? NewBillingFrequency { get; private set; }

    /// <summary>B-008: that frequency's instalment loading, from the product on the draft's day.</summary>
    public decimal? NewLoadingPct { get; private set; }

    public const string PremiumAdjustmentType = "PREMIUM_ADJUST";

    /// <summary>GEN-009 (decided): the endorsement type that changes the co-insurance arrangement after issue, from its effective date.</summary>
    public const string CoInsuranceType = "CO_INSURANCE";

    /// <summary>GEN-009: the arrangement a CO_INSURANCE endorsement puts in effect from its effective date, in full.</summary>
    public CoInsuranceTerms? NewCoInsurance { get; private set; }

    /// <summary>
    /// GEN-009 (decided): the policy's co-insurance shares change by endorsement, effective-dated. The new arrangement is stated in full and checked
    /// as at issue. Rating is at 100% (GEN-010), so the cover and the annual premium don't change and it is rated at once; it needs a second
    /// person's approval like any endorsement (SRS-002).
    /// </summary>
    public static Result<GeneralEndorsement> DraftCoInsuranceChange(Guid id, string number, GeneralPolicy policy, EndorsementType type, DateOnly effectiveDate,
        CoInsuranceTerms terms, Guid requestedBy)
    {
        if (type.Code != CoInsuranceType)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"A co-insurance change is a {CoInsuranceType} endorsement.");
        }

        if (terms.Check() is { IsFailure: true } shares)
        {
            return shares.Error;
        }

        var open = Rated(id, number, policy, type, effectiveDate, requestedBy);
        if (open.IsFailure)
        {
            return open;
        }

        open.Value.NewCoInsurance = terms;
        return open;
    }

    public const string BillingFrequencyType = "BILLING_FREQ";

    /// <summary>
    /// B-007: the annual premium moved by a per cent from the effective date, without re-rating the risk, so it is rated at once. What it charges or gives back
    /// is the change for the days left in the period. Instalments already invoiced aren't changed.
    /// </summary>
    public static Result<GeneralEndorsement> DraftPremiumAdjustment(Guid id, string number, GeneralPolicy policy, EndorsementType type, DateOnly effectiveDate, decimal percent, Guid requestedBy)
    {
        if (type.Code != PremiumAdjustmentType || percent == 0 || percent <= -100)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"A premium adjustment is a {PremiumAdjustmentType} endorsement, with a per cent above -100 that isn't 0.");
        }

        var open = Rated(id, number, policy, type, effectiveDate, requestedBy);
        if (open.IsFailure)
        {
            return open;
        }

        var endorsement = open.Value;
        endorsement.AdjustmentPct = percent;
        endorsement.NewAnnualPremium = Math.Round(policy.AnnualPremium * (1 + percent / 100m), 2, MidpointRounding.AwayFromZero);
        var left = policy.PeriodEnd.DayNumber - effectiveDate.DayNumber + 1;
        var whole = policy.PeriodEnd.DayNumber - policy.PeriodStart.DayNumber + 1;
        endorsement.PremiumDelta = Math.Round((endorsement.NewAnnualPremium.Value - policy.AnnualPremium) * left / whole, 2, MidpointRounding.AwayFromZero);
        return endorsement;
    }

    /// <summary>B-008: the policy billed at another frequency the product allows, with that frequency's loading. The cover and annual premium don't change.</summary>
    public static Result<GeneralEndorsement> DraftFrequencyChange(Guid id, string number, GeneralPolicy policy, EndorsementType type, DateOnly effectiveDate, string frequency, decimal loadingPct, Guid requestedBy)
    {
        if (type.Code != BillingFrequencyType || frequency == policy.BillingFrequency)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"A frequency change is a {BillingFrequencyType} endorsement, to a frequency the policy isn't on.");
        }

        var open = Rated(id, number, policy, type, effectiveDate, requestedBy);
        if (open.IsFailure)
        {
            return open;
        }

        open.Value.NewBillingFrequency = Guard.MaxLength(frequency, 15);
        open.Value.NewLoadingPct = loadingPct;
        return open;
    }

    private static Result<GeneralEndorsement> Rated(Guid id, string number, GeneralPolicy policy, EndorsementType type, DateOnly effectiveDate, Guid requestedBy)
    {
        if (policy.Status is not (PolicyStatus.Issued or PolicyStatus.InForce))
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Policy {policy.PolicyNumber} is {policy.Status}.");
        }

        if (effectiveDate < policy.PeriodStart || effectiveDate > policy.PeriodEnd)
        {
            return Error.Validation(GeneralErrorCodes.OutsidePolicyPeriod, $"{effectiveDate:yyyy-MM-dd} is outside the policy period {policy.PeriodStart:yyyy-MM-dd} to {policy.PeriodEnd:yyyy-MM-dd} (GEN-003).");
        }

        var endorsement = new GeneralEndorsement
        {
            Id = Guard.NotEmpty(id), EndorsementNumber = Guard.MaxLength(number, 20), PolicyId = policy.Id, EndorsementType = type.Code, EffectiveDate = effectiveDate, RequestedBy = requestedBy,
            Status = EndorsementStatus.Draft, Currency = policy.Currency, NewAnnualPremium = policy.AnnualPremium, PremiumDelta = 0m,
        };
        var rated = endorsement.Fire(EndorsementTrigger.RateEndorsement);
        if (rated.IsFailure)
        {
            return rated.Error;
        }

        endorsement.MarkChanged();
        return endorsement;
    }

    /// <summary>B-001, addition 3: the appointment letter, before the change is submitted.</summary>
    public Result RecordAppointmentLetter(Guid documentId)
    {
        if (!ChangesIntermediary || Status is not (EndorsementStatus.Draft or EndorsementStatus.Rated))
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "An appointment letter is recorded on a broker of record change before it is submitted.");
        }

        AppointmentLetterId = Guard.NotEmpty(documentId);
        MarkChanged();
        return Result.Success();
    }

    /// <summary>
    /// The clauses the endorsement adds and removes from its effective date (DOC-007: a policy's clauses change only by endorsement, effective-dated).
    /// It is rated like any cover change: rating may read which clauses the policy has, though a clause carries no premium of its own (Ade).
    /// </summary>
    public ClauseChanges? ClauseChanges { get; private set; }

    /// <summary>Command DraftEndorsement: effective within the policy period (GEN-003), with at least one change of the cover or of its clauses.</summary>
    /// <param name="clauseChanges">The clauses it adds (checked against the library by the caller) and removes; a mandatory clause is never removed.</param>
    public static Result<GeneralEndorsement> DraftEndorsement(Guid id, string number, GeneralPolicy policy, EndorsementType type, DateOnly effectiveDate,
        IReadOnlyList<EndorsementChange> changes, Guid requestedBy, ClauseChanges? clauseChanges = null)
    {
        if (policy.Status is not (PolicyStatus.Issued or PolicyStatus.InForce))
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Policy {policy.PolicyNumber} is {policy.Status}.");
        }

        if (effectiveDate < policy.PeriodStart || effectiveDate > policy.PeriodEnd)
        {
            return Error.Validation(GeneralErrorCodes.OutsidePolicyPeriod,
                $"{effectiveDate:yyyy-MM-dd} is outside the policy period {policy.PeriodStart:yyyy-MM-dd} to {policy.PeriodEnd:yyyy-MM-dd} (GEN-003).");
        }

        if (changes.Count == 0 && clauseChanges is null or { IsEmpty: true })
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "An endorsement changes something.");
        }

        if (clauseChanges is { IsEmpty: false })
        {
            var clauses = policy.ClausesOn(effectiveDate);
            var remove = clauseChanges.Remove ?? [];
            if (remove.Any(code => clauses.All(c => c.Code != code)) || clauses.Any(c => c.Source == ClauseSources.Mandatory && remove.Contains(c.Code, StringComparer.Ordinal))
                || (clauseChanges.Add ?? []).Any(a => remove.Contains(a.Code, StringComparer.Ordinal)))
            {
                return Error.Validation(ErrorCodes.ValidationFailed,
                    $"An endorsement removes only clauses policy {policy.PolicyNumber} has on {effectiveDate:yyyy-MM-dd}, never a mandatory one, and doesn't add a clause it removes.");
            }
        }

        var endorsement = new GeneralEndorsement
        {
            Id = Guard.NotEmpty(id), EndorsementNumber = Guard.MaxLength(number, 20), PolicyId = policy.Id, EndorsementType = Guard.MaxLength(type.Code, 15),
            EffectiveDate = effectiveDate, _changes = changes.ToList(), RequestedBy = requestedBy, Status = EndorsementStatus.Draft, Currency = policy.Currency,
            ClauseChanges = clauseChanges is { IsEmpty: false } ? clauseChanges : null,
        };
        endorsement.MarkChanged();
        return endorsement;
    }

    /// <summary>
    /// Command RateEndorsement, from Rating's PremiumCalculated: the new annual premium of the endorsed policy. The
    /// premium change for the rest of the period follows the type's method: pro rata, flat (the whole annual change) or
    /// none. TODO(spec): the short-period scale is not specified (OQ-059).
    /// </summary>
    public Result RateEndorsement(Guid calculationId, decimal newAnnualPremium, GeneralPolicy policy, EndorsementType type)
    {
        if (RatingRequestId == calculationId)
        {
            return Result.Success();
        }

        var change = newAnnualPremium - policy.AnnualPremium;
        decimal? delta = type.PremiumMethod switch
        {
            "PRO_RATA" => Math.Round(change * policy.DaysFrom(EffectiveDate) / policy.PeriodDays, 2, MidpointRounding.AwayFromZero),
            "FLAT" => change,
            "NONE" => 0m,
            _ => null,
        };
        if (delta is null)
        {
            return Error.Validation(GeneralErrorCodes.RuleNotSpecified, $"The {type.PremiumMethod} premium method has no scale configured.");
        }

        var result = Fire(EndorsementTrigger.RateEndorsement);
        if (result.IsSuccess)
        {
            RatingRequestId = calculationId;
            NewAnnualPremium = newAnnualPremium;
            PremiumDelta = delta.Value;
        }

        return result;
    }

    /// <summary>Command SubmitEndorsement: Workflow asks a second person to approve it.</summary>
    public Result SubmitEndorsement(Guid submittedBy, string currency, DateTimeOffset now, string? exceededLimit = null)
    {
        if (ChangesIntermediary && AppointmentLetterId is null)
        {
            return Error.Validation(GeneralErrorCodes.AppointmentLetterRequired, "A broker of record change needs the policyholder's appointment letter first (B-001).");
        }

        var result = Fire(EndorsementTrigger.SubmitEndorsement);
        if (result.IsSuccess)
        {
            RequestedBy = submittedBy;
            Raise(new EndorsementSubmitted(Id, EndorsementNumber, submittedBy, PremiumDelta, currency, now, exceededLimit));
        }

        return result;
    }

    /// <summary>
    /// Commands ApproveEndorsement and RejectEndorsement, from Workflow's decision. The checker is never the maker. Every
    /// ending other than approval (rejected, expired, withdrawn) rejects it; an expired or withdrawn approval has no
    /// checker (Guid.Empty), so nobody is recorded as having decided it.
    /// </summary>
    public Result Decide(bool approved, Guid approvalId, Guid checkerId, DateTimeOffset now)
    {
        if (checkerId != Guid.Empty && checkerId == RequestedBy)
        {
            return MakerChecker.EnsureDifferentPeople(RequestedBy.ToString()!, checkerId.ToString());
        }

        if (approved && checkerId == Guid.Empty)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "An endorsement is approved by a checker.");
        }

        var result = Fire(approved ? EndorsementTrigger.ApproveEndorsement : EndorsementTrigger.RejectEndorsement);
        if (result.IsSuccess)
        {
            ApprovalId = approvalId;
            DecidedBy = checkerId == Guid.Empty ? null : checkerId;
            if (approved)
            {
                Raise(new GeneralEndorsementApproved(Id, PolicyId, approvalId, now));
            }
        }

        return result;
    }

    /// <summary>Whether this approval's grant is already applied (approved, and applied to the policy since): a redelivery changes nothing.</summary>
    public bool ApprovalApplied(Guid approvalId) => Status is (EndorsementStatus.Approved or EndorsementStatus.Applied) && ApprovalId == approvalId;

    /// <summary>Whether this approval's ending (not granted) is already applied: a redelivery changes nothing.</summary>
    public bool EndingApplied(Guid approvalId) => Status == EndorsementStatus.Rejected && ApprovalId == approvalId;

    /// <summary>Transition "Policy updated": the policy has applied the changes.</summary>
    public Result MarkApplied() => Status == EndorsementStatus.Applied ? Result.Success() : Fire(EndorsementTrigger.PolicyUpdated);

    /// <summary>The endorsement document, once Documents has generated it (GEN-003).</summary>
    public void AttachDocument(Guid documentId)
    {
        DocumentId = documentId;
        MarkChanged();
    }

    private Result Fire(EndorsementTrigger trigger)
    {
        var next = Lifecycle.Fire(Status, trigger);
        if (next.IsFailure)
        {
            return next.Error;
        }

        Status = next.Value;
        MarkChanged();
        return Result.Success();
    }
}
