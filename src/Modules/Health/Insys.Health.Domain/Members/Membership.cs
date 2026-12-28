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
using Insys.BuildingBlocks.Domain;
using Insys.Health.Domain.Adjudication;

namespace Insys.Health.Domain.Members;

/// <summary>States from domain-model.json (health › HealthScheme).</summary>
public enum SchemeStatus
{
    Registered,
    Active,
    Terminated,
}

public enum SchemeTrigger
{
    StartDateReached,
    RenewScheme,
    TerminateScheme,
}

/// <summary>States from domain-model.json (health › HealthMembership).</summary>
public enum MembershipStatus
{
    Pending,
    Active,
    Suspended,
    Terminated,
}

public enum MembershipTrigger
{
    StartDateReached,
    SuspendMembership,
    ReinstateMembership,
    TerminateMembership,
}

/// <summary>
/// A scheme's contribution grace (health.cfg_contribution_grace_rules, F006): grace days, suspension after, the notice
/// before termination, and whether paying the arrears reinstates a membership suspended for them (a tenant setting, on by default).
/// </summary>
public sealed record ContributionGrace(int GraceDays, int SuspendAfterDays, int TerminateNoticeDays, bool ReinstateOnPayment = true);

/// <summary>A membership was suspended for unpaid contributions (F006): the member is told, with the date a person may terminate it from.</summary>
public sealed record MembershipSuspendedForArrears(Guid MembershipId, string MemberNumber, Guid PrincipalPartyId, DateOnly SuspendedFrom, DateOnly TerminationNoticeEnds,
    DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>The termination notice ran out with contributions still unpaid: a person decides whether to terminate (F006; never automatic).</summary>
public sealed record MembershipTerminationDue(Guid MembershipId, string MemberNumber, DateOnly ArrearsSince, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>The contributions in arrears were paid: held claims are released and any termination task is closed (F006).</summary>
public sealed record MembershipArrearsCleared(Guid MembershipId, string MemberNumber, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Value object PlanOption: a plan and option (health.cfg_plans_and_options) and the version enrolled on.</summary>
public sealed record PlanOption(string PlanCode, string OptionCode, int PlanVersion);

/// <summary>How contributions are billed: the payer, the account and the monthly contribution (health.cfg_contribution_rules), when known.</summary>
public sealed record ContributionBilling(Guid PayerPartyId, Guid BillingAccountRef, string CollectionMethod, ContributionRate? Rate);

/// <summary>
/// A scheme category's monthly contribution per member (health.cfg_contribution_rules): the employer's share (a
/// percentage, billed to the scheme's sponsor) and the rest (billed to the payer). The employer's part per member is
/// rounded half away from zero to cents; the member's part is the remainder (Phase 5 review, item 5).
/// </summary>
public sealed record ContributionRate(decimal PerMember, decimal EmployerSharePct, Guid? SponsorPartyId)
{
    public decimal EmployerPerMember => Math.Round(PerMember * EmployerSharePct / 100m, 2, MidpointRounding.AwayFromZero);

    public decimal MemberPerMember => PerMember - EmployerPerMember;
}

/// <summary>A dependant type's age limit (health.cfg_dependant_types_and_age_limits).</summary>
public sealed record DependantRule(string TypeCode, int MaxAge, int? StudentExtensionAge);

public sealed record HealthSchemeRenewed(Guid SchemeId, string SchemeNumber, DateOnly RenewalDate, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>A scheme's renewal is near (Wave 4 §4.5): the sponsor is told, by the scheme's renewal rule's notice.</summary>
public sealed record HealthSchemeRenewalNoticeDue(Guid SchemeId, string SchemeNumber, Guid SponsorPartyId, DateOnly RenewalDate, string ReRatingBasis,
    DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>A membership brought from a source system (OQ-158).</summary>
public sealed record HealthMembershipMigrated(Guid MembershipId, string MemberNumber, string PlanCode, string OptionCode, DateOnly StartDate, Guid PayerPartyId, Guid BillingAccountRef, string CollectionMethod, string Currency, decimal MonthlyContribution,
    decimal EmployerContribution, Guid? SponsorPartyId, string? ProductCode, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record HealthMemberEnrolled(Guid MembershipId, string MemberNumber, Guid PrincipalPartyId, Guid? SchemeId, string PlanCode, string OptionCode,
    DateOnly StartDate, Guid PayerPartyId, Guid BillingAccountRef, string CollectionMethod, string Currency, decimal? MonthlyContribution, decimal? EmployerContribution,
    Guid? SponsorPartyId, DateTimeOffset OccurredAt, string? OrgNodeCode = null, string? ProductCode = null)
    : IDomainEvent;

/// <summary>The membership's status or its members changed; <paramref name="MonthlyContribution"/> is the contribution from <paramref name="EffectiveDate"/>.</summary>
public sealed record HealthMemberStatusChanged(Guid MembershipId, string MemberNumber, string Status, DateOnly EffectiveDate, decimal? MonthlyContribution,
    decimal? EmployerContribution, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>The membership is now on a product: its plan's, given later, or another plan's (addenda/health-plan-products.md).</summary>
public sealed record MembershipProductAssigned(Guid MembershipId, string MemberNumber, string ProductCode, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record DependantAdded(Guid MembershipId, string MemberNumber, Guid DependantId, Guid PartyId, string Suffix, DateOnly StartDate, decimal? MonthlyContribution,
    decimal? EmployerContribution, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The HealthScheme aggregate (health.scheme): a sponsor's scheme. Its member categories, each mapped to a plan, are
/// static data (health.cfg_scheme_member_categories). TODO(spec): the scheme term on renewal is one year here (OQ-061).
/// </summary>
public sealed class HealthScheme : AggregateRoot<Guid>
{
    public static readonly StateMachine<SchemeStatus, SchemeTrigger> Lifecycle = new StateMachine<SchemeStatus, SchemeTrigger>()
        .Allow(SchemeStatus.Registered, SchemeTrigger.StartDateReached, SchemeStatus.Active)
        .Allow(SchemeStatus.Active, SchemeTrigger.RenewScheme, SchemeStatus.Active)
        .Allow(SchemeStatus.Active, SchemeTrigger.TerminateScheme, SchemeStatus.Terminated);

    private HealthScheme()
    {
    }

    public string SchemeNumber { get; private set; } = "";

    public string SponsorCode { get; private set; } = "";

    public SchemeStatus Status { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly RenewalDate { get; private set; }

    public string? Currency { get; private set; }

    public static Result<HealthScheme> RegisterScheme(Guid id, string schemeNumber, string sponsorCode, DateOnly startDate, DateOnly renewalDate, string currency,
        DateOnly today)
    {
        if (renewalDate <= startDate)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The renewal date is after the start date.");
        }

        var scheme = new HealthScheme
        {
            Id = id, SchemeNumber = Guard.MaxLength(schemeNumber, 12), SponsorCode = Guard.MaxLength(sponsorCode, 15), Status = SchemeStatus.Registered,
            StartDate = startDate, RenewalDate = renewalDate, Currency = currency,
        };
        if (startDate <= today)
        {
            scheme.Status = SchemeStatus.Active;
        }

        scheme.MarkChanged();
        return scheme;
    }

    public Result Activate(DateOnly today) =>
        Status == SchemeStatus.Registered && StartDate <= today ? Fire(SchemeTrigger.StartDateReached)
            : Error.Conflict(ErrorCodes.InvalidStateTransition, $"Scheme {SchemeNumber} is {Status}, from {StartDate:yyyy-MM-dd}.");

    public Result RenewScheme(DateTimeOffset now)
    {
        var result = Fire(SchemeTrigger.RenewScheme);
        if (result.IsSuccess)
        {
            RenewalDate = RenewalDate.AddYears(1);
            Raise(new HealthSchemeRenewed(Id, SchemeNumber, RenewalDate, now));
        }

        return result;
    }

    public Result TerminateScheme() => Fire(SchemeTrigger.TerminateScheme);

    /// <summary>The scheme year the renewal notice was sent for (its renewal date), so it is sent once a year.</summary>
    public DateOnly? RenewalNoticeSentFor { get; private set; }

    /// <summary>
    /// Command NoticeSchemeRenewal (Wave 4 §4.5): the scheme's renewal rule's notice days before its renewal date, the sponsor
    /// is told, with the next year's contribution table the tenant loads. Once per scheme year.
    /// </summary>
    public Result NoticeRenewal(int noticeDays, Guid sponsorPartyId, string reRatingBasis, DateOnly today, DateTimeOffset now)
    {
        if (Status != SchemeStatus.Active || RenewalNoticeSentFor == RenewalDate || today < RenewalDate.AddDays(-noticeDays))
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Scheme {SchemeNumber}'s renewal notice is not due.");
        }

        RenewalNoticeSentFor = RenewalDate;
        MarkChanged();
        Raise(new HealthSchemeRenewalNoticeDue(Id, SchemeNumber, Guard.NotEmpty(sponsorPartyId), RenewalDate, reRatingBasis, now));
        return Result.Success();
    }

    private Result Fire(SchemeTrigger trigger)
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

/// <summary>Entity Dependant (health.member_dependant): a person covered under the principal's membership, with a suffix.</summary>
public sealed class Dependant : Entity<Guid>, ITenantScoped
{
    public const string ActiveStatus = "ACTIVE";
    public const string Removed = "REMOVED";

    private Dependant()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid MembershipId { get; private set; }

    public Guid PartyId { get; private set; }

    public string DependantType { get; private set; } = "";

    public string Suffix { get; private set; } = "";

    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    public string Status { get; private set; } = ActiveStatus;

    public long RowVersion { get; private set; }

    public bool CoveredOn(DateOnly day) => StartDate <= day && (EndDate is null || day <= EndDate);

    internal static Dependant Create(Guid membershipId, Guid partyId, string type, string suffix, DateOnly start) => new()
    {
        Id = Guid.CreateVersion7(), MembershipId = membershipId, PartyId = partyId, DependantType = Guard.MaxLength(type, 10), Suffix = suffix, StartDate = start,
    };

    internal void Remove(DateOnly lastDay)
    {
        Status = Removed;
        EndDate = lastDay;
    }
}

/// <summary>Entity MembershipEvent (health.membership_event): lifecycle history. Insert-only.</summary>
public sealed class MembershipEvent : Entity<Guid>, ITenantScoped
{
    private MembershipEvent()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid MembershipId { get; private set; }

    public string EventType { get; private set; } = "";

    public DateOnly EffectiveDate { get; private set; }

    public string Reason { get; private set; } = "";

    internal static MembershipEvent Create(Guid membershipId, string eventType, DateOnly effectiveDate, string reason) => new()
    {
        Id = Guid.CreateVersion7(), MembershipId = membershipId, EventType = Guard.MaxLength(eventType, 15), EffectiveDate = effectiveDate,
        Reason = Guard.MaxLength(reason, 30),
    };
}

/// <summary>
/// The HealthMembership aggregate (health.membership, member_dependant, membership_event): a principal and dependants
/// on one plan option at a time (HLT-002). Dependants stay within their type's age limit; waiting periods are fixed at
/// enrolment. A scheme member's contribution is split by the category's employer share: the employer's part is billed
/// to the scheme's sponsor, the rest to the payer named at enrolment.
/// </summary>
public sealed class HealthMembership : AggregateRoot<Guid>
{
    public const string PrincipalSuffix = "00";

    public static readonly StateMachine<MembershipStatus, MembershipTrigger> Lifecycle = new StateMachine<MembershipStatus, MembershipTrigger>()
        .Allow(MembershipStatus.Pending, MembershipTrigger.StartDateReached, MembershipStatus.Active)
        .Allow(MembershipStatus.Active, MembershipTrigger.SuspendMembership, MembershipStatus.Suspended)
        .Allow(MembershipStatus.Suspended, MembershipTrigger.ReinstateMembership, MembershipStatus.Active)
        .Allow(MembershipStatus.Active, MembershipTrigger.TerminateMembership, MembershipStatus.Terminated)
        .Allow(MembershipStatus.Suspended, MembershipTrigger.TerminateMembership, MembershipStatus.Terminated);

    private readonly List<Dependant> _dependants = [];
    private readonly List<MembershipEvent> _events = [];

    private HealthMembership()
    {
    }

    /// <summary>
    /// The organisation node (normally a branch) that owns the membership (F103, addenda/access-scopes.md §2). Its
    /// preauthorisations, medical claims and cases follow it.
    /// </summary>
    public string? OrgNodeCode { get; private set; }

    /// <summary>The channel the record was created through (F005, addenda/channel-permissions.md §3); null when the tenant has no channels.</summary>
    public string? ChannelCode { get; private set; }

    /// <summary>Records the channel of the command that created the record, once (F005).</summary>
    public void RecordChannel(string? channelCode)
    {
        ChannelCode ??= channelCode is null ? null : Guard.MaxLength(channelCode, 12);
    }

    public string MemberNumber { get; private set; } = "";

    public Guid PrincipalPartyId { get; private set; }

    public Guid? SchemeId { get; private set; }

    /// <summary>
    /// The Product Factory product and version the membership is on: its plan's (addenda/health-plan-products.md §3). It
    /// scopes the membership and what follows it (F103). Null for a plan that names no product yet (OQ-080 fail-safe).
    /// </summary>
    public string? ProductCode { get; private set; }

    public int? ProductVersion { get; private set; }

    /// <summary>
    /// The product the membership is on, from a plan change, or from its plan once the plan names one. A change is
    /// announced (MembershipProductAssigned), so Billing gives the membership's schedules the same product.
    /// </summary>
    public void UseProduct(string? productCode, int? version, DateTimeOffset now)
    {
        var changed = productCode != ProductCode;
        ProductCode = productCode is null ? null : Guard.MaxLength(productCode, 15);
        ProductVersion = productCode is null ? null : version;
        if (changed && ProductCode is not null)
        {
            Raise(new MembershipProductAssigned(Id, MemberNumber, ProductCode, now));
        }

        MarkChanged();
    }

    public string PlanCode { get; private set; } = "";

    public string OptionCode { get; private set; } = "";

    public int PlanVersion { get; private set; }

    public MembershipStatus Status { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    public List<WaitingPeriod> WaitingPeriods { get; private set; } = [];

    public Guid? PayerPartyId { get; private set; }

    public Guid? BillingAccountRef { get; private set; }

    public string? MemberCategory { get; private set; }

    public string? Currency { get; private set; }

    public IReadOnlyList<Dependant> Dependants => _dependants;

    /// <summary>The first contribution unpaid past its due date (Billing, BR-103); null when none is.</summary>
    public DateOnly? ArrearsSince { get; private set; }

    /// <summary>The last day of grace: claims with a service date from <see cref="ArrearsSince"/> are held until paid (F006).</summary>
    public DateOnly? GraceUntil { get; private set; }

    /// <summary>The day the membership is suspended for arrears if they are still unpaid.</summary>
    public DateOnly? SuspendOn { get; private set; }

    /// <summary>When the membership was suspended for arrears; null if it was not, or was reinstated.</summary>
    public DateOnly? SuspendedForArrearsOn { get; private set; }

    /// <summary>The last day of the termination notice after suspension for arrears.</summary>
    public DateOnly? TerminationNoticeEnds { get; private set; }

    /// <summary>Whether the termination task was asked for once the notice ran out.</summary>
    public bool TerminationDueRaised { get; private set; }

    /// <summary>
    /// DE-057: suspended for arrears that have since been paid, where the grace rule does not reinstate on payment: staff decide whether to reinstate (F006).
    /// </summary>
    public bool AwaitingReinstatement => Status == MembershipStatus.Suspended && SuspendedForArrearsOn is not null && ArrearsSince is null;

    /// <summary>Whether a claim for a service on the day waits for the contributions in arrears (F006): held in grace, not declined.</summary>
    public bool HeldForArrears(DateOnly serviceDate) => ArrearsSince is { } since && serviceDate >= since && SuspendedForArrearsOn is null;

    public IReadOnlyList<MembershipEvent> Events => _events;

    /// <summary>The people covered on a day: the principal, and dependants within their dates.</summary>
    public int MembersOn(DateOnly day) => 1 + _dependants.Count(d => d.CoveredOn(day));

    /// <summary>Whether a person is covered on a day: the membership active then, and the principal or a dependant whose dates include it.</summary>
    public bool Covers(Guid partyId, DateOnly day) =>
        Status == MembershipStatus.Active && StartDate <= day && (EndDate is null || day <= EndDate)
        && (partyId == PrincipalPartyId || _dependants.Any(d => d.PartyId == partyId && d.CoveredOn(day)));

    public string? SuffixOf(Guid partyId) => partyId == PrincipalPartyId ? PrincipalSuffix : _dependants.FirstOrDefault(d => d.PartyId == partyId)?.Suffix;

    public Guid? PartyFor(string suffix) => suffix == PrincipalSuffix ? PrincipalPartyId : _dependants.FirstOrDefault(d => d.Suffix == suffix)?.PartyId;

    /// <summary>Command EnrolMember: the principal on a plan option, with the waiting periods in force now, fixed from here.</summary>
    public string? MigrationBatch { get; private set; }

    public string? SourceReference { get; private set; }

    /// <summary>OQ-158: a membership already in force in the source system: its waiting periods were served there. Billing schedules what remains.</summary>
    public static HealthMembership Migrate(Guid id, string memberNumber, string batch, string sourceReference, Guid principal, Guid? schemeId, string? category, PlanOption plan, DateOnly start, Guid payer, Guid billingAccountRef,
        string collectionMethod, string currency, decimal memberContribution, decimal employerContribution, Guid? sponsor, IReadOnlyList<(Guid PartyId, string Type)> dependants, string? productCode, int? productVersion, DateOnly today, DateTimeOffset now)
    {
        var membership = new HealthMembership
        {
            ProductCode = productCode, ProductVersion = productCode is null ? null : productVersion, Id = id, MemberNumber = Guard.MaxLength(memberNumber, 12), PrincipalPartyId = principal, SchemeId = schemeId, MemberCategory = category,
            PlanCode = Guard.MaxLength(plan.PlanCode, 15), OptionCode = Guard.MaxLength(plan.OptionCode, 10), PlanVersion = plan.PlanVersion, Status = MembershipStatus.Pending, StartDate = start, WaitingPeriods = [],
            PayerPartyId = payer, BillingAccountRef = billingAccountRef, Currency = currency, MigrationBatch = Guard.MaxLength(batch, 30), SourceReference = Guard.MaxLength(sourceReference, 40),
        };
        membership._events.Add(MembershipEvent.Create(id, "ENROL", start, "MIGRATION"));
        var suffix = 0;
        foreach (var (party, type) in dependants)
        {
            membership._dependants.Add(Dependant.Create(id, party, type, (++suffix).ToString("D2", System.Globalization.CultureInfo.InvariantCulture), start));
        }

        membership.Raise(new HealthMembershipMigrated(id, membership.MemberNumber, plan.PlanCode, plan.OptionCode, start, payer, billingAccountRef, collectionMethod, currency, memberContribution, employerContribution, sponsor, productCode, now));
        if (start <= today)
        {
            membership.Fire(MembershipTrigger.StartDateReached);
        }

        return membership;
    }

    public static Result<HealthMembership> EnrolMember(Guid id, string memberNumber, Guid principalPartyId, Guid? schemeId, string? memberCategory, PlanOption plan,
        DateOnly startDate, IReadOnlyList<WaitingPeriod> waitingPeriods, ContributionBilling billing, string currency, DateOnly today, DateTimeOffset now,
        string? orgNodeCode = null, string? productCode = null, int? productVersion = null)
    {
        var membership = new HealthMembership
        {
            OrgNodeCode = orgNodeCode is null ? null : Guard.MaxLength(orgNodeCode, 15),
            ProductCode = productCode is null ? null : Guard.MaxLength(productCode, 15),
            ProductVersion = productCode is null ? null : productVersion,
            Id = id, MemberNumber = Guard.MaxLength(memberNumber, 12), PrincipalPartyId = Guard.NotEmpty(principalPartyId), SchemeId = schemeId,
            MemberCategory = memberCategory, PlanCode = Guard.MaxLength(plan.PlanCode, 15), OptionCode = Guard.MaxLength(plan.OptionCode, 10),
            PlanVersion = plan.PlanVersion, Status = MembershipStatus.Pending, StartDate = startDate, WaitingPeriods = [.. waitingPeriods],
            PayerPartyId = billing.PayerPartyId, BillingAccountRef = billing.BillingAccountRef, Currency = currency,
        };
        membership._events.Add(MembershipEvent.Create(id, "ENROL", startDate, "ENROLMENT"));
        membership.Raise(new HealthMemberEnrolled(id, membership.MemberNumber, principalPartyId, schemeId, plan.PlanCode, plan.OptionCode, startDate,
            billing.PayerPartyId, billing.BillingAccountRef, billing.CollectionMethod, currency, billing.Rate?.MemberPerMember, billing.Rate?.EmployerPerMember,
            billing.Rate?.SponsorPartyId, now, membership.OrgNodeCode, membership.ProductCode));
        if (startDate <= today)
        {
            membership.Fire(MembershipTrigger.StartDateReached);
        }

        return membership;
    }

    public Result Activate(DateOnly today) =>
        Status == MembershipStatus.Pending && StartDate <= today ? Fire(MembershipTrigger.StartDateReached)
            : Error.Conflict(ErrorCodes.InvalidStateTransition, $"Membership {MemberNumber} is {Status}, from {StartDate:yyyy-MM-dd}.");

    /// <summary>Command AddDependant: within the type's age limit on the start date (the student extension where it applies).</summary>
    public Result<Dependant> AddDependant(Guid partyId, DependantRule rule, DateOnly birthDate, bool student, DateOnly startDate, ContributionRate? rate,
        DateTimeOffset now)
    {
        if (Status is MembershipStatus.Terminated || startDate < StartDate)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Membership {MemberNumber} is {Status}; dependants join on or after its start.");
        }

        if (partyId == PrincipalPartyId || _dependants.Any(d => d.PartyId == partyId && d.Status == Dependant.ActiveStatus))
        {
            return Error.Conflict(ErrorCodes.DuplicateRecord, "The person is already covered by the membership.");
        }

        var age = startDate.Year - birthDate.Year - (birthDate.AddYears(startDate.Year - birthDate.Year) > startDate ? 1 : 0);
        var limit = student && rule.StudentExtensionAge is { } extended ? extended : rule.MaxAge;
        if (age > limit)
        {
            return Error.Validation(HealthErrorCodes.DependantNotEligible, $"A {rule.TypeCode} dependant is at most {limit}; this person is {age}.");
        }

        var next = _dependants.Count == 0 ? 1 : _dependants.Max(d => int.Parse(d.Suffix, System.Globalization.CultureInfo.InvariantCulture)) + 1;
        if (next > 99)
        {
            return Error.Validation(HealthErrorCodes.DependantNotEligible, "A membership has at most 99 dependants.");
        }

        var dependant = Dependant.Create(Id, partyId, rule.TypeCode, next.ToString("D2", System.Globalization.CultureInfo.InvariantCulture), startDate);
        _dependants.Add(dependant);
        _events.Add(MembershipEvent.Create(Id, "ADD_DEPENDANT", startDate, dependant.Suffix));
        Raise(new DependantAdded(Id, MemberNumber, dependant.Id, partyId, dependant.Suffix, startDate, rate?.MemberPerMember * MembersOn(startDate),
            rate?.EmployerPerMember * MembersOn(startDate), now));
        return dependant;
    }

    public Result RemoveDependant(Guid dependantId, DateOnly lastDay, ContributionRate? rate, DateTimeOffset now)
    {
        if (_dependants.SingleOrDefault(d => d.Id == dependantId) is not { Status: Dependant.ActiveStatus } dependant || lastDay < dependant.StartDate)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A covered dependant is removed on or after joining.");
        }

        dependant.Remove(lastDay);
        _events.Add(MembershipEvent.Create(Id, "REMOVE_DEPENDANT", lastDay, dependant.Suffix));
        var from = lastDay.AddDays(1);
        Raise(new HealthMemberStatusChanged(Id, MemberNumber, Status.ToString(), from, rate?.MemberPerMember * MembersOn(from), rate?.EmployerPerMember * MembersOn(from), now));
        return Result.Success();
    }

    /// <summary>Command ChangePlan from a date: one plan option at a time, the change kept in the history.</summary>
    public Result ChangePlan(PlanOption plan, DateOnly effectiveDate, string reason)
    {
        if (Status is not (MembershipStatus.Active or MembershipStatus.Pending) || effectiveDate < StartDate)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Membership {MemberNumber} is {Status}.");
        }

        PlanCode = Guard.MaxLength(plan.PlanCode, 15);
        OptionCode = Guard.MaxLength(plan.OptionCode, 10);
        PlanVersion = plan.PlanVersion;
        _events.Add(MembershipEvent.Create(Id, "CHANGE_PLAN", effectiveDate, reason));
        MarkChanged();
        return Result.Success();
    }

    public Result SuspendMembership(DateOnly effectiveDate, string reason, DateTimeOffset now) => Change(MembershipTrigger.SuspendMembership, "SUSPEND", effectiveDate, reason, now);

    /// <summary>The reason recorded when a membership is suspended, or reinstated, for unpaid contributions.</summary>
    public const string ArrearsReason = "ARREARS";

    /// <summary>
    /// Command RecordMissedContribution (F006): the contributions Billing finds unpaid past their due date, as of its
    /// detection date (BR-103). The first starts grace from the oldest unpaid due date, with suspension after the rule's
    /// days. None left (a payment) clears it: held claims are released and any termination task is closed. A membership
    /// suspended for arrears is reinstated from the day where the tenant's rule says so (the default); otherwise it stays
    /// suspended for staff to reinstate. Claims declined during the suspension stay declined unless staff reopen them.
    /// </summary>
    public Result RecordArrears(int overdueContributions, DateOnly? oldestDue, ContributionGrace grace, DateOnly today, DateTimeOffset now)
    {
        if (Status is not (MembershipStatus.Active or MembershipStatus.Suspended) || (Status == MembershipStatus.Suspended && SuspendedForArrearsOn is null && ArrearsSince is null))
        {
            return Result.Success();
        }

        if (overdueContributions <= 0 || oldestDue is not { } since)
        {
            if (ArrearsSince is null)
            {
                return Result.Success();
            }

            ArrearsSince = null;
            GraceUntil = null;
            SuspendOn = null;
            if (SuspendedForArrearsOn is not null && Status == MembershipStatus.Suspended)
            {
                if (!grace.ReinstateOnPayment)
                {
                    // Paid: no termination for arrears is asked for, but staff decide whether to reinstate.
                    TerminationDueRaised = true;
                    MarkChanged();
                    Raise(new MembershipArrearsCleared(Id, MemberNumber, now));
                    return Result.Success();
                }

                var reinstated = ReinstateMembership(today, ArrearsReason, now);
                if (reinstated.IsFailure)
                {
                    return reinstated;
                }
            }

            SuspendedForArrearsOn = null;
            TerminationNoticeEnds = null;
            TerminationDueRaised = false;
            MarkChanged();
            Raise(new MembershipArrearsCleared(Id, MemberNumber, now));
            return Result.Success();
        }

        if (ArrearsSince == since || SuspendedForArrearsOn is not null)
        {
            return Result.Success();
        }

        ArrearsSince = since;
        GraceUntil = since.AddDays(grace.GraceDays);
        SuspendOn = since.AddDays(grace.SuspendAfterDays);
        TerminationNoticeEnds = null;
        MarkChanged();
        return Result.Success();
    }

    /// <summary>
    /// Command SuspendForArrears (F006): the contributions are still unpaid on the suspension day, so the membership is
    /// suspended (reason ARREARS), held claims are declined with the scheme's arrears reason, and the member is told; a
    /// person may terminate after the notice.
    /// </summary>
    public Result SuspendForArrears(ContributionGrace grace, DateOnly today, DateTimeOffset now)
    {
        if (Status != MembershipStatus.Active || ArrearsSince is null || SuspendOn is not { } suspendOn || suspendOn > today)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Membership {MemberNumber} is not due to be suspended for arrears.");
        }

        var suspended = SuspendMembership(today, ArrearsReason, now);
        if (suspended.IsSuccess)
        {
            SuspendedForArrearsOn = today;
            TerminationNoticeEnds = today.AddDays(grace.TerminateNoticeDays);
            Raise(new MembershipSuspendedForArrears(Id, MemberNumber, PrincipalPartyId, today, TerminationNoticeEnds.Value, now));
        }

        return suspended;
    }

    /// <summary>The termination notice ran out with the arrears unpaid: Workflow opens a task for a person to decide (F006). Once only.</summary>
    public Result RaiseTerminationDue(DateOnly today, DateTimeOffset now)
    {
        if (Status != MembershipStatus.Suspended || SuspendedForArrearsOn is null || TerminationNoticeEnds is not { } ends || ends >= today || TerminationDueRaised)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Membership {MemberNumber}'s termination notice has not run out.");
        }

        TerminationDueRaised = true;
        MarkChanged();
        Raise(new MembershipTerminationDue(Id, MemberNumber, ArrearsSince!.Value, now));
        return Result.Success();
    }

    public Result ReinstateMembership(DateOnly effectiveDate, string reason, DateTimeOffset now) =>
        Change(MembershipTrigger.ReinstateMembership, "REINSTATE", effectiveDate, reason, now);

    public Result TerminateMembership(DateOnly lastDay, string reason, DateTimeOffset now)
    {
        var result = Change(MembershipTrigger.TerminateMembership, "TERMINATE", lastDay, reason, now);
        if (result.IsSuccess)
        {
            EndDate = lastDay;
        }

        return result;
    }

    private Result Change(MembershipTrigger trigger, string eventType, DateOnly effectiveDate, string reason, DateTimeOffset now)
    {
        var result = Fire(trigger);
        if (result.IsSuccess)
        {
            _events.Add(MembershipEvent.Create(Id, eventType, effectiveDate, reason));
            Raise(new HealthMemberStatusChanged(Id, MemberNumber, Status.ToString(), effectiveDate, null, null, now));
        }

        return result;
    }

    private Result Fire(MembershipTrigger trigger)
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
