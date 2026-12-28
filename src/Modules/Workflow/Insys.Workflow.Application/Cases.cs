/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Workflow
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
using System.ComponentModel.DataAnnotations;
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Workflow.Contracts;
using Insys.Workflow.Domain.Cases;
using Insys.Workflow.Domain.Processes;
using Microsoft.Extensions.Logging;

namespace Insys.Workflow.Application;

// Cases (docs/specs/addenda/cases.md, signed off with OQ-101 to OQ-110): enquiries, complaints, disputes and appeals.
// Free text (summary, messages, complainant name and contact, reasons) is never logged, audited in detail or put in an
// event or an exception message (§9).

/// <summary>The privileged functions a handler requires (OQ-109), as TENANT_SWITCH_OFF_MONEY_JOBS is required (OQ-098).</summary>
public static class CaseFunctions
{
    /// <summary>Deciding a case of family APPEAL (403 FUNCTION_NOT_GRANTED without it).</summary>
    public const string DecideAppeal = "CASE_DECIDE_APPEAL";

    /// <summary>The JOB function of the case timeline (overdue) and retention jobs.</summary>
    public const string Timelines = "CASE_TIMELINES";
}

/// <summary>The dashboard figures cases serve (§8, docs/specs/addenda/dashboard-figures.md).</summary>
public static class CaseFigures
{
    public const string CasesOpen = "CASES_OPEN";
    public const string CasesOverdue = "CASES_OVERDUE";
    public const string ComplaintsReceived = "COMPLAINTS_RECEIVED";
    public const string ComplaintsUpheld = "COMPLAINTS_UPHELD";
    public const string ComplaintsRejected = "COMPLAINTS_REJECTED";
    public const string ComplaintsReferredToOmbud = "COMPLAINTS_REFERRED_TO_OMBUD";
    public const string RedressPaid = "REDRESS_PAID";

    public static readonly string[] All = [CasesOpen, CasesOverdue, ComplaintsReceived, ComplaintsUpheld, ComplaintsRejected, ComplaintsReferredToOmbud, RedressPaid];
}

/// <summary>A case type in force (workflow.cfg_case_types).</summary>
public sealed record CaseTypeConfig(string Code, string Family, string ProcessCode, string? DefaultQueueCode, IReadOnlyList<string> LinkTypes,
    IReadOnlyList<string> PortalAudiences, bool RequiresCategory, string? ReviewCaseTypeCode, string AppealRoute, IReadOnlyList<string> OmbudSchemeCodes)
{
    public CaseTypeRules Rules => new(Code, Family, LinkTypes, RequiresCategory);
}

/// <summary>A step's timeline in force (workflow.cfg_case_timelines).</summary>
public sealed record CaseTimeline(string Step, string Duration, string Basis, string? CalendarCode, bool ExtensionAllowed, string? MaxExtension);

/// <summary>An ombud scheme in force (workflow.ref_ombud_schemes): what a rejection notice and portal decision show (PPR 18.9-18.10).</summary>
public sealed record OmbudSchemeInfo(string Code, string Name, string? Contact, string ReferralInformation);

public interface ICaseConfiguration
{
    Task<CaseTypeConfig?> Type(string caseTypeCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The dispute case types in force that a claim may be linked to (family DISPUTE, link type CLAIM).</summary>
    Task<IReadOnlyList<CaseTypeConfig>> ClaimDisputeTypes(DateOnly day, CancellationToken cancellationToken);

    /// <summary>The routes in force that claims on this line prefer (workflow.ref_appeal_routes); a tenant's own row before a global one.</summary>
    Task<IReadOnlyList<string>> PreferredAppealRoutes(string line, DateOnly day, CancellationToken cancellationToken);

    Task<IReadOnlyList<CaseTimeline>> Timelines(string caseTypeCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The case type's query window (workflow.cfg_case_reportability), or null.</summary>
    Task<string?> QueryWindow(string caseTypeCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>How long a closed case of the family is kept (workflow.cfg_case_retention), or null for the default.</summary>
    Task<string?> RetainFor(string family, DateOnly day, CancellationToken cancellationToken);

    Task<IReadOnlyList<OmbudSchemeInfo>> OmbudSchemes(IReadOnlyCollection<string> schemeCodes, DateOnly day, CancellationToken cancellationToken);

    /// <summary>Whether the category is in force for the tenant (global or its own).</summary>
    /// <summary>The family of a category in force (a tenant's own first), or null when it isn't in force.</summary>
    Task<string?> CategoryFamily(string categoryCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>BR-099: the case types a portal's audience may raise, with their wording, and the categories in force.</summary>
    Task<PortalCaseOptions> PortalOptions(string audience, DateOnly day, CancellationToken cancellationToken);
}

public interface ICaseRepository
{
    /// <summary>The case with its links, or null.</summary>
    Task<ServiceCase?> Get(Guid id, CancellationToken cancellationToken);

    /// <summary>The tenant's next case number, from workflow.case_number_counter in this transaction ("CASE-000001").</summary>
    Task<string> NextCaseNumber(CancellationToken cancellationToken);

    void Add(ServiceCase serviceCase);

    void Remove(ServiceCase serviceCase);

    Task<CaseRedress?> Redress(Guid id, CancellationToken cancellationToken);

    void Add(CaseRedress redress);

    Task<int> CountHistory(Guid caseId, string eventType, CancellationToken cancellationToken);

    /// <summary>Open cases past their expected date that the complainant has not been told of yet.</summary>
    Task<IReadOnlyList<Guid>> Overdue(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>Closed cases past their retention date and not under a legal hold (OQ-106).</summary>
    Task<IReadOnlyList<Guid>> DueForDisposal(DateOnly today, int limit, CancellationToken cancellationToken);

    /// <summary>Cases with a CLAIM link whose line isn't recorded yet (OQ-196 B), for the CASE_TIMELINES job to fill in: by case id, after <paramref name="after"/>.</summary>
    Task<IReadOnlyList<Guid>> WithUnknownClaimLines(Guid? after, int limit, CancellationToken cancellationToken);

    /// <summary>How many cases still have a CLAIM link whose line isn't recorded (OQ-196 B).</summary>
    Task<int> CountWithUnknownClaimLines(CancellationToken cancellationToken);
}

public sealed record CaseLinkView([property: AllowedValues("POLICY", "CLAIM", "MEMBERSHIP", "PAYMENT", "INVOICE", "BILLING_ACCOUNT", "PARTY", "PROVIDER", "REMITTANCE", "PAYMENT_RUN", "INTERMEDIARY")]
    string LinkType, Guid RecordId, string Reference, DateTimeOffset AddedAt);

/// <param name="Detail">What happened, in codes and references (never the case's own text, except a reason staff gave for the step).</param>
public sealed record CaseHistoryView([property: AllowedValues("RECEIVED", "ACKNOWLEDGED", "ASSIGNED", "UPDATED", "LINKED", "MESSAGE_SENT", "MESSAGE_RECEIVED",
    "EXTENDED", "ESCALATED", "AWAITING_COMPLAINANT", "RESUMED", "DECIDED", "REDRESS_REQUESTED", "REDRESS_APPROVED", "REDRESS_REJECTED", "REDRESS_PAID",
    "REDRESS_PAYMENT_FAILED", "REDRESS_RETRY_REQUESTED", "REDRESS_RETRY_APPROVED", "REDRESS_RETRY_REJECTED", "REFERRED_TO_OMBUD", "OMBUD_OUTCOME", "SHARED_WITH_BROKER", "REOPENED", "WITHDRAWN", "CLOSED", "LEGAL_HOLD_PLACED", "LEGAL_HOLD_RELEASED")] string EventType,
    DateTimeOffset OccurredAt, string Actor, string? Detail);

public sealed record CaseMessageView(Guid Id, [property: AllowedValues("IN", "OUT")] string Direction, [property: AllowedValues("STAFF", "CUSTOMER", "BROKER", "PROVIDER")] string AuthorAudience,
    string Body, DateTimeOffset SentAt);

/// <param name="LatestRejection">How the redress's approval last ended without being granted (OQ-113), or null.</param>
/// <param name="FailedPaymentRef">DE-008: the last failed payment's reference, what paying the redress again asks the person to type.</param>
/// <param name="Attempt">The payout attempt: 1 for the first, 2 or more for each retry.</param>
/// <param name="PayoutBankAccountId">The account the latest retry pays.</param>
/// <param name="RetryPending">A retry is waiting for a second person's approval (PAYOUT_RETRY).</param>
public sealed record CaseRedressView(Guid Id, Guid CaseId, [property: AllowedValues("COMPENSATION", "GOODWILL")] string RedressType, decimal Amount, string Currency,
    Guid PayeePartyId, Guid? BankAccountId, RedressStatus Status, Guid RequestedBy, DateTimeOffset RequestedAt, Guid? DecidedBy, DateTimeOffset? DecidedAt,
    DateTimeOffset? PaidAt, Guid? PaymentId, long RowVersion, LatestRejection? LatestRejection = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] string? FailedPaymentRef = null, [property: BuildingBlocks.Contracts.AlwaysPresent] string? FailureReason = null, int Attempt = 1,
    [property: BuildingBlocks.Contracts.AlwaysPresent] Guid? PayoutBankAccountId = null, bool RetryPending = false)
{
    public static CaseRedressView Of(CaseRedress r, LatestRejection? latest = null) =>
        new(r.Id, r.CaseId, r.RedressType, r.Amount, r.Currency, r.PayeePartyId, r.BankAccountId, r.Status, r.RequestedBy, r.RequestedAt, r.DecidedBy, r.DecidedAt,
            r.PaidAt, r.PaymentId, r.RowVersion, latest, r.FailedPaymentRef, r.FailureReason, r.Attempt, r.PayoutBankAccountId, r.RetryRequestedBy is not null);
}

/// <summary>A case as staff see it (§1, §4). Overdue: open and past its expected date.</summary>
/// <param name="LegalHold">A legal hold keeps the case past its retention: a record hold on it or on one of its documents (D-34, POST /documents/legal-holds).</param>
/// <summary>BR-102: a case's received channel is open-ended, so the contract says what it takes.</summary>
public static class CaseChannels
{
    public const string Description = "How it came in: a communication.ref_channels code, or PORTAL, PHONE, WALK_IN, LETTER or OMBUD.";
}

public sealed record CaseView(Guid Id, string CaseNumber, [property: CodeList("workflow.cfg_case_types", "case_type_code")] string CaseTypeCode, [property: AllowedValues("ENQUIRY", "COMPLAINT", "DISPUTE", "APPEAL")] string Family,
    CaseStatus Status, [property: AllowedValues("UPHELD", "PARTLY_UPHELD", "REJECTED", "WITHDRAWN", "ANSWERED")] string? Outcome, DateTimeOffset ReceivedAt,
    [property: System.ComponentModel.Description(CaseChannels.Description)] string ReceivedChannel, Guid? ComplainantPartyId, string? ComplainantName, string? ComplainantContact, Guid? OnBehalfOfPartyId,
    [property: AllowedValues("STAFF", "CUSTOMER", "BROKER", "PROVIDER")] string RaisedByAudience, Guid? RaisedByUserId, [property: CodeList("commission.mst_intermediary_register", "intermediary_code")] string? RaisedByIntermediaryCode,
    string? RaisedByProviderId, bool SharedWithBroker, [property: CodeList("workflow.ref_case_categories", "category_code")] string? CategoryCode, string Summary, bool UpheldAtReceipt, bool? Reportable, string? DecisionReasons,
    Guid? DecidedBy, DateTimeOffset? DecidedAt, Guid? ParentCaseId, Guid? ProcessInstanceId, [property: CodeList("product.cfg_product_definitions_and_versions", "code")] string? ProductCode, [property: CodeList("tenant.mst_organisation_structure", "node_code")] string? OrgNodeCode, DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? ExpectedBy, bool Overdue, DateTimeOffset? ClosedAt, DateOnly? RetainUntil, bool LegalHold, [property: CodeList("workflow.ref_ombud_schemes", "scheme_code")] string? OmbudSchemeCode, string? OmbudReference,
    DateTimeOffset? OmbudReferredAt, [property: AllowedValues("UPHELD", "PARTLY_UPHELD", "REJECTED", "SETTLED", "DISMISSED")] string? OmbudOutcome,
    DateTimeOffset? OmbudOutcomeAt, IReadOnlyList<CaseLinkView> Links, IReadOnlyList<CaseHistoryView> History, IReadOnlyList<CaseMessageView> Messages,
    IReadOnlyList<CaseRedressView> Redress, long RowVersion,
    [property: AllowedValues("ACKNOWLEDGE", "RESOLVE", "REVIEW"), BuildingBlocks.Contracts.AlwaysPresent] string? CurrentStep = null, int Extensions = 0);

/// <summary>A case in a list: no free text.</summary>
public sealed record CaseSummaryView(Guid Id, string CaseNumber, [property: CodeList("workflow.cfg_case_types", "case_type_code")] string CaseTypeCode, [property: AllowedValues("ENQUIRY", "COMPLAINT", "DISPUTE", "APPEAL")] string Family,
    CaseStatus Status, [property: AllowedValues("UPHELD", "PARTLY_UPHELD", "REJECTED", "WITHDRAWN", "ANSWERED")] string? Outcome, [property: CodeList("workflow.ref_case_categories", "category_code")] string? CategoryCode,
    DateTimeOffset ReceivedAt, DateTimeOffset? ExpectedBy, bool Overdue, Guid? ComplainantPartyId, Guid? ParentCaseId, long RowVersion);

/// <summary>The list filters of GET /workflow/cases (§11). Screen, when set, is a case screen's own read (BR-100): only its cases.</summary>
public sealed record CaseFilter(string? Family, string? CaseTypeCode, CaseStatus? Status, string? CategoryCode, bool? Overdue, string? LinkType, Guid? LinkId,
    CaseScreenFilter? Screen = null);

/// <summary>
/// The cases one case screen reads (BR-100, OQ-196, Ade 20 November 2026: each case family has its own read endpoints; option B, by the case's
/// line): its family and, for the claim, Health and provider screens, a link of one of LinkTypes, a CLAIM link whose line is one of ClaimLines
/// (or, with UnknownClaimLine, whose line isn't known), or (RaisedByProvider) a case a provider raised. The screens are those of addenda/cases.md §9.
/// </summary>
public sealed record CaseScreenFilter(string Screen, string Family, IReadOnlyList<string>? LinkTypes = null, bool RaisedByProvider = false,
    IReadOnlyList<string>? ClaimLines = null, bool UnknownClaimLine = false)
{
    /// <summary>Whether the screen reads only some of its family's cases.</summary>
    public bool Restricted => LinkTypes is not null || ClaimLines is not null;

    public bool Matches(string family, IEnumerable<CaseLink> links, string? raisedByProviderId) =>
        family == Family && (!Restricted || (RaisedByProvider && raisedByProviderId is not null) || links.Any(l =>
            (LinkTypes?.Contains(l.LinkType) ?? false)
            || (l.LinkType == CaseLinkTypes.Claim && (l.ClaimLine is { } line ? ClaimLines?.Contains(line) ?? false : UnknownClaimLine))));
}

/// <summary>The case screens other than complaints, each with the cases it reads (BR-100). The complaints screen keeps the unfiltered reads.</summary>
public static class CaseScreens
{
    /// <summary>The lines of the claim screens (OQ-196 B): a claim of these lines is not Health.</summary>
    public static readonly IReadOnlyList<string> GeneralAndLife = [ClaimsFramework.Contracts.ClaimLines.General, ClaimsFramework.Contracts.ClaimLines.Life];

    public static readonly CaseScreenFilter Enquiries = new("SERVICE_ENQUIRIES", CaseFamilies.Enquiry);
    public static readonly CaseScreenFilter Disputes = new("SERVICE_DISPUTES", CaseFamilies.Dispute);
    public static readonly CaseScreenFilter Appeals = new("SERVICE_APPEALS", CaseFamilies.Appeal);

    /// <summary>Disputes linked to a General or Life claim (OQ-196 B).</summary>
    // TODO(spec): OQ-196, a dispute linked only to a Health claim (no provider link, not raised by a provider) is under no claim or Health screen.
    public static readonly CaseScreenFilter ClaimDisputes = new("CLAIM_DISPUTES", CaseFamilies.Dispute, ClaimLines: GeneralAndLife);

    /// <summary>Appeals linked to a General or Life claim (OQ-196 B).</summary>
    public static readonly CaseScreenFilter ClaimAppeals = new("CLAIM_APPEALS", CaseFamilies.Appeal, ClaimLines: GeneralAndLife);

    /// <summary>Appeals linked to a Health claim or one whose line isn't known (fail closed), or with a Health link, or raised by a provider (OQ-196 B).</summary>
    public static readonly CaseScreenFilter HealthClaimAppeals = new("HEALTH_CLAIM_APPEALS", CaseFamilies.Appeal, CaseAccess.HealthLinkTypes, RaisedByProvider: true,
        ClaimLines: [ClaimsFramework.Contracts.ClaimLines.Health], UnknownClaimLine: true);
    public static readonly CaseScreenFilter ProviderDisputes =
        new("PROVIDER_DISPUTES", CaseFamilies.Dispute, [CaseLinkTypes.Provider, CaseLinkTypes.Remittance, CaseLinkTypes.PaymentRun], RaisedByProvider: true);

    public static readonly IReadOnlyList<CaseScreenFilter> All = [Enquiries, Disputes, Appeals, ClaimDisputes, ClaimAppeals, HealthClaimAppeals, ProviderDisputes];
}

/// <summary>Case reading for staff: within the caller's scope (F103) and, for a Health-linked case, with medical_claim.read.</summary>
public interface ICaseQueries
{
    Task<IReadOnlyList<CaseSummaryView>> List(CaseFilter filter, Guid? afterId, int limit, CancellationToken cancellationToken);

    Task<CaseView?> Get(Guid id, CancellationToken cancellationToken, CaseScreenFilter? screen = null);

    Task<BuildingBlocks.Application.DashboardSummary> Summary(CancellationToken cancellationToken);

    Task<ComplaintsReport> ComplaintsReport(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <summary>Money by currency (amounts in different currencies are never added together).</summary>
public sealed record CurrencyAmount(string Currency, long Count, decimal Amount);

/// <summary>One category's PPR 18.8.3 figures over the period.</summary>
public sealed record ComplaintCategoryFigures([property: CodeList("workflow.ref_case_categories", "category_code")] string CategoryCode, string? PprCategory, long Received, long Upheld, long PartlyUpheld, long Rejected,
    IReadOnlyList<string> RejectionReasons, long Escalated, long ReferredToOmbud, IReadOnlyList<BuildingBlocks.Application.FigurePart> OmbudOutcomes,
    IReadOnlyList<CurrencyAmount> Compensation, IReadOnlyList<CurrencyAmount> Goodwill, long Outstanding, long Reportable, long WithinTimelines);

/// <summary>The complaints report (§8, PPR 18.8.3): complaints received in the period, per category. The Authority's format is open (OQ-105).</summary>
public sealed record ComplaintsReport(DateOnly From, DateOnly To, DateTimeOffset AsOf, IReadOnlyList<ComplaintCategoryFigures> Categories);

// ---------------------------------------------------------------------------------------------------------------------
// Commands and queries
// ---------------------------------------------------------------------------------------------------------------------

public sealed record CaseLinkInput([property: AllowedValues("POLICY", "CLAIM", "MEMBERSHIP", "PAYMENT", "INVOICE", "BILLING_ACCOUNT", "PARTY", "PROVIDER", "REMITTANCE", "PAYMENT_RUN", "INTERMEDIARY")] string LinkType, Guid RecordId, string Reference);

/// <param name="ReceivedAt">When it was received, if earlier than now (a letter, a phone call taken earlier).</param>
/// <param name="ParentCaseId">For an appeal: the case whose decision it appeals; its type is that case type's review type.</param>
public sealed record OpenCase(string CaseTypeCode, string ReceivedChannel, DateTimeOffset? ReceivedAt, Guid? ComplainantPartyId, string? ComplainantName,
    string? ComplainantContact, Guid? OnBehalfOfPartyId, string? CategoryCode, string Summary, bool UpheldAtReceipt, Guid? ParentCaseId,
    IReadOnlyList<CaseLinkInput>? Links) : ICommand<OpenedCase>;

/// <summary>What opening a case committed: its id, number and status. The answer to a caller who can't read the case is built from it alone (OQ-196).</summary>
public sealed record OpenedCase(Guid Id, string CaseNumber, CaseStatus Status);

/// <summary>
/// The answer to POST /workflow/cases when the caller can't read the case they just opened (OQ-196, Ade 21 November 2026): a Health case to staff
/// without medical_claim.read (cases.md §9), or one outside their scope. Only its id, number and status, so a retry with a new key isn't needed to
/// learn the case was opened, and nothing else of the case is shown. Readable is always false; a caller who can read the case gets the CaseView.
/// </summary>
/// <param name="Readable">Always false: the caller can't read the case (GET answers 404), which tells this answer apart from a CaseView.</param>
public sealed record CaseOpenedReceipt(Guid Id, string CaseNumber, CaseStatus Status,
    [property: System.ComponentModel.Description("Always false: the caller can't read the case (GET answers 404). A CaseView never carries it.")] bool Readable)
{
    public static CaseOpenedReceipt Of(OpenedCase opened) => new(opened.Id, opened.CaseNumber, opened.Status, Readable: false);
}

public sealed record AcknowledgeCase(Guid CaseId, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record AddCaseMessage(Guid CaseId, string Body, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record LinkCaseRecord(Guid CaseId, string LinkType, Guid RecordId, string Reference, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

/// <param name="ExtendBy">An ISO 8601 duration, counted as the step's timeline is (business or calendar).</param>
public sealed record ExtendCaseTimeline(Guid CaseId, string ExtendBy, string Reason, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record EscalateCase(Guid CaseId, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public enum CaseWork
{
    Start,
    AwaitComplainant,
    Resume,
}

public sealed record ProgressCase(Guid CaseId, CaseWork Work, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record DecideCase(Guid CaseId, string Outcome, string? Reasons, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record CloseCase(Guid CaseId, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record WithdrawCase(Guid CaseId, string Reason, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record ReopenCase(Guid CaseId, string Reason, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record ReferCaseToOmbud(Guid CaseId, string SchemeCode, string? OmbudReference, DateTimeOffset? ReferredAt, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record RecordCaseOmbudOutcome(Guid CaseId, string Outcome, DateTimeOffset? At, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record ShareCaseWithBroker(Guid CaseId, long ExpectedVersion) : ICommand<long>, IVersionedCommand;


public sealed record RecordCaseRedress(Guid CaseId, string RedressType, decimal Amount, string Currency, Guid PayeePartyId, Guid? BankAccountId) : ICommand<Guid>;

/// <summary>
/// DE-008: pay a redress whose payout failed again. <paramref name="PaymentRef"/> is the failed payment's reference, typed by the person;
/// <paramref name="BankAccountId"/>, when given, another verified (ACTIVE) account of the payee in the redress's currency.
/// </summary>
public sealed record RetryRedressPayout(Guid CaseId, Guid RedressId, string PaymentRef, string Reason, Guid? BankAccountId, long ExpectedVersion) : ICommand<long>, IVersionedCommand;

public sealed record ListCases(CaseFilter Filter, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<CaseSummaryView>>;

/// <param name="Screen">A case screen's own read (BR-100): a case the screen does not read is not found.</param>
public sealed record GetCase(Guid CaseId, CaseScreenFilter? Screen = null) : IQuery<CaseView>;

public sealed record GetCaseRedress(Guid CaseId, Guid RedressId) : IQuery<CaseRedressView>;

/// <summary>DE-022: a redress by its ID alone, the ID its CASE_REDRESS approval carries; the view names its case. The case's access rules apply.</summary>
public sealed record GetRedress(Guid RedressId) : IQuery<CaseRedressView>;

public sealed record CasesSummary : IQuery<BuildingBlocks.Application.DashboardSummary>;

public sealed record GetComplaintsReport(DateOnly From, DateOnly To) : IQuery<ComplaintsReport>;

/// <summary>The timeline job: the overdue cases of the tenant now, and the closed cases due for disposal today.</summary>
public sealed record CasesDue(DateTimeOffset Now) : IQuery<CasesDueView>;

public sealed record CasesDueView(IReadOnlyList<Guid> Overdue, IReadOnlyList<Guid> ForDisposal);

public sealed record MarkCaseOverdue(Guid CaseId) : ICommand<bool>;

/// <summary>Disposes of a closed case past its retention (OQ-106), unless it is under a legal hold.</summary>
public sealed record DisposeCase(Guid CaseId) : ICommand<bool>;

/// <summary>The CASE_TIMELINES job's fill-in (OQ-196 B): the cases whose CLAIM links have no line yet, by case id after <see cref="After"/>.</summary>
public sealed record CasesWithUnknownClaimLines(Guid? After, int Limit) : IQuery<IReadOnlyList<Guid>>;

/// <summary>How many cases still have a CLAIM link with no line (OQ-196 B): the count the CASE_TIMELINES job logs after each run.</summary>
public sealed record CountCasesWithUnknownClaimLines : IQuery<int>;

/// <summary>Records the line of each of a case's CLAIM links that has none, from the claim modules (OQ-196 B). True when one was recorded.</summary>
public sealed record ResolveCaseClaimLines(Guid CaseId) : ICommand<bool>;

public sealed class OpenCaseValidator : AbstractValidator<OpenCase>
{
    public OpenCaseValidator()
    {
        RuleFor(c => c.CaseTypeCode).NotEmpty().MaximumLength(30);
        RuleFor(c => c.ReceivedChannel).NotEmpty().MaximumLength(20);
        RuleFor(c => c.Summary).NotEmpty().MaximumLength(20_000);
        RuleFor(c => c.ComplainantName).MaximumLength(200);
        RuleFor(c => c.ComplainantContact).MaximumLength(200);
        RuleFor(c => c.CategoryCode).MaximumLength(30);
        RuleForEach(c => c.Links).ChildRules(l =>
        {
            l.RuleFor(x => x.LinkType).NotEmpty().MaximumLength(20);
            l.RuleFor(x => x.RecordId).NotEmpty();
            l.RuleFor(x => x.Reference).NotEmpty().MaximumLength(60);
        });
    }
}

public sealed class AddCaseMessageValidator : AbstractValidator<AddCaseMessage>
{
    public AddCaseMessageValidator() => RuleFor(c => c.Body).NotEmpty().MaximumLength(20_000);
}

public sealed class LinkCaseRecordValidator : AbstractValidator<LinkCaseRecord>
{
    public LinkCaseRecordValidator()
    {
        RuleFor(c => c.LinkType).NotEmpty().MaximumLength(20);
        RuleFor(c => c.RecordId).NotEmpty();
        RuleFor(c => c.Reference).NotEmpty().MaximumLength(60);
    }
}

public sealed class ExtendCaseTimelineValidator : AbstractValidator<ExtendCaseTimeline>
{
    public ExtendCaseTimelineValidator()
    {
        RuleFor(c => c.ExtendBy).NotEmpty().Must(IsoDurations.IsValid).WithMessage("An ISO 8601 duration, such as P5D.");
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(1_000);
    }
}

public sealed class DecideCaseValidator : AbstractValidator<DecideCase>
{
    public DecideCaseValidator()
    {
        RuleFor(c => c.Outcome).NotEmpty().MaximumLength(14);
        RuleFor(c => c.Reasons).MaximumLength(10_000);
    }
}

public sealed class WithdrawCaseValidator : AbstractValidator<WithdrawCase>
{
    public WithdrawCaseValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(1_000);
}

public sealed class ReopenCaseValidator : AbstractValidator<ReopenCase>
{
    public ReopenCaseValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(1_000);
}

public sealed class ReferCaseToOmbudValidator : AbstractValidator<ReferCaseToOmbud>
{
    public ReferCaseToOmbudValidator()
    {
        RuleFor(c => c.SchemeCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.OmbudReference).MaximumLength(60);
    }
}

public sealed class RetryRedressPayoutValidator : AbstractValidator<RetryRedressPayout>
{
    public RetryRedressPayoutValidator()
    {
        RuleFor(c => c.PaymentRef).NotEmpty().MaximumLength(25);
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(500);
    }
}

public sealed class RecordCaseRedressValidator : AbstractValidator<RecordCaseRedress>
{
    public RecordCaseRedressValidator()
    {
        RuleFor(c => c.RedressType).NotEmpty();
        RuleFor(c => c.Amount).GreaterThan(0);
        RuleFor(c => c.Currency).NotEmpty().Length(3);
        RuleFor(c => c.PayeePartyId).NotEmpty();
    }
}

public sealed class GetComplaintsReportValidator : AbstractValidator<GetComplaintsReport>
{
    public GetComplaintsReportValidator() => RuleFor(c => c.To).GreaterThanOrEqualTo(c => c.From);
}

// ---------------------------------------------------------------------------------------------------------------------
// Shared services
// ---------------------------------------------------------------------------------------------------------------------

/// <summary>
/// Case timelines and dates (ADR-025): a BUSINESS step on its calendar (business days and hours, IBusinessTime), a
/// CALENDAR step in calendar time; retention from the closure's business date; reportability at closure (§6.2).
/// </summary>
public sealed class CaseTimes(ICaseConfiguration configuration, Contracts.IBusinessTime businessTime, ITenantContext tenant, IBusinessDate businessDate)
{
    /// <summary>OQ-106: five years after closure when no retention is in force for the family.</summary>
    public const string DefaultRetention = "P5Y";

    public Task<IReadOnlyList<CaseTimeline>> Timelines(string caseTypeCode, CancellationToken cancellationToken) =>
        configuration.Timelines(caseTypeCode, businessDate.Today, cancellationToken);

    public Task<DateTimeOffset> Add(CaseTimeline timeline, DateTimeOffset start, string duration, CancellationToken cancellationToken) =>
        timeline.Basis == "BUSINESS"
            ? businessTime.Add(tenant.RequireTenantId(), timeline.CalendarCode, start, duration, cancellationToken)
            : Task.FromResult(IsoDurations.Add(start, duration));

    /// <summary>When the step is due for a case received (or reopened) at <paramref name="start"/>, or null when the type has no timeline for it.</summary>
    public async Task<DateTimeOffset?> Due(IReadOnlyList<CaseTimeline> timelines, string step, DateTimeOffset start, CancellationToken cancellationToken) =>
        timelines.FirstOrDefault(t => t.Step == step) is { } timeline ? await Add(timeline, start, timeline.Duration, cancellationToken) : null;

    /// <summary>The date a case closed today is kept until (OQ-106).</summary>
    public async Task<DateOnly> RetainUntil(string family, CancellationToken cancellationToken)
    {
        var retainFor = await configuration.RetainFor(family, businessDate.Today, cancellationToken);
        return IsoDurations.Add(businessDate.Today, IsoDurations.IsValid(retainFor) ? retainFor! : DefaultRetention);
    }

    /// <summary>
    /// §6.2 (PPR 18.1): a complaint is not reportable when upheld by the person who received it, or upheld through the
    /// ordinary query process within the case type's query window (business time from receipt); everything else is.
    /// </summary>
    public async Task<bool?> Reportable(ServiceCase serviceCase, CancellationToken cancellationToken)
    {
        if (serviceCase.Family != CaseFamilies.Complaint)
        {
            return null;
        }

        if (serviceCase.Outcome != CaseOutcomes.Upheld)
        {
            return true;
        }

        if (serviceCase.UpheldAtReceipt)
        {
            return false;
        }

        var window = await configuration.QueryWindow(serviceCase.CaseTypeCode, businessDate.Today, cancellationToken);
        if (!IsoDurations.IsValid(window) || serviceCase.DecidedAt is not { } decided)
        {
            return true;
        }

        var calendar = (await Timelines(serviceCase.CaseTypeCode, cancellationToken)).FirstOrDefault(t => t.Step == CaseSteps.Resolve)?.CalendarCode;
        var end = await businessTime.Add(tenant.RequireTenantId(), calendar, serviceCase.ReceivedAt, window!, cancellationToken);
        return decided > end;
    }
}

/// <summary>Who may read and change a case (§9): staff within their F103 scope, and Health-linked cases only with medical_claim.read.</summary>
public sealed class CaseAccess(IExecutionContext execution)
{
    /// <summary>The links that make a case Health's: a membership, a provider, a remittance or a provider payment run.</summary>
    public static readonly IReadOnlyList<string> HealthLinkTypes = [CaseLinkTypes.Membership, CaseLinkTypes.Provider, CaseLinkTypes.Remittance, CaseLinkTypes.PaymentRun];

    /// <summary>
    /// Health's: raised by a provider, or a Health link, or a CLAIM link to a Health claim or to one whose line isn't known (OQ-196 B, fail closed:
    /// cases.md §9, readable only by those who may read Health claims).
    /// </summary>
    public static bool IsHealth(ServiceCase c) => c.RaisedByProviderId is not null || c.Links.Any(l => HealthLinkTypes.Contains(l.LinkType) || IsHealthClaim(l));

    /// <summary>A CLAIM link to a Health claim, or one whose line isn't known (OQ-196 B).</summary>
    public static bool IsHealthClaim(CaseLink l) =>
        l.LinkType == CaseLinkTypes.Claim && (l.ClaimLine is null || l.ClaimLine == ClaimsFramework.Contracts.ClaimLines.Health);

    public bool MayReadHealth => execution.HasPermission(Health.Contracts.HealthPermissions.ClaimRead);

    public bool InScope(ServiceCase c) => (c.ProductCode is null && c.OrgNodeCode is null) || execution.CurrentScope.Allows(c.ProductCode, c.OrgNodeCode);

    /// <summary>Loads a case for a staff change: not found when unreadable, 403 OUT_OF_SCOPE outside the scope, 412 when stale.</summary>
    public async Task<Result<ServiceCase>> Load(ICaseRepository cases, Guid id, long? expectedVersion, CancellationToken cancellationToken)
    {
        var c = await cases.Get(id, cancellationToken);
        if (c is null || (IsHealth(c) && !MayReadHealth))
        {
            return Error.NotFound(ErrorCodes.NotFound, "The case was not found.");
        }

        if (!InScope(c))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The case is outside your scope.");
        }

        return expectedVersion is { } expected && c.RowVersion != expected
            ? Error.PreconditionFailed(ErrorCodes.PreconditionFailed, "The case has changed since it was read. Read it again and retry.")
            : c;
    }

    public string Actor => execution.ActorId;

    public Guid UserId => Guid.TryParse(execution.ActorId, out var id) && execution.ActorType == ActorType.User ? id : Guid.Empty;
}

/// <summary>
/// A claim's line (OQ-196 B, Ade 20 November 2026), through each claim module's public query (ClaimsFramework.Contracts.IClaimLineSource): the line
/// of the module that holds the claim. Null when none does or a query fails, so the link counts as Health (fail closed). Logs carry no claim data.
/// </summary>
public sealed class CaseClaimLines(IEnumerable<ClaimsFramework.Contracts.IClaimLineSource> sources, ITenantContext tenant, ILogger<CaseClaimLines> logger)
{
    public async Task<string?> LineOf(Guid claimId, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        foreach (var source in sources)
        {
            try
            {
                if (await source.Holds(tenantId, claimId, cancellationToken))
                {
                    return source.Line;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("The {Line} claim line query failed ({ExceptionType}); the link counts as Health until its line is known", source.Line, ex.GetType().Name);
            }
        }

        return null;
    }
}

/// <summary>
/// Opens a case: its number from the tenant's counter, its timelines (ACKNOWLEDGE, else the resolution step) as the
/// expected date, and its case type's process started on the case (§1), so tasks, queues, SLAs and escalation run it.
/// A case raised by a person is never refused for missing timelines; one raised from an event parks (ADR-022).
/// </summary>
public sealed class CaseOpening(ICaseRepository cases, ICaseConfiguration configuration, CaseTimes times, IWorkflowConfiguration workflow, IProcessRepository processes,
    IEnumerable<BuildingBlocks.Contracts.IBusinessRecordScopes> recordScopes, ITenantContext tenant, IBusinessDate businessDate, IClock clock, IAuditTrail audit,
    CaseClaimLines claimLines, ILogger<CaseOpening> logger)
{
    public const string BusinessRefType = CaseApprovals.CaseBusinessRefType;

    /// <summary>The queue routing gives a task type no queue maps (WorkflowOptions.DefaultQueue).</summary>
    private const string UnroutedQueue = "DEFAULT";

    /// <param name="inheritedCategory">BR-126: an appeal's parent's category. It carries over from another family, and even after it stops being in force.</param>
    public async Task<Result<ServiceCase>> Open(CaseTypeConfig type, string channel, DateTimeOffset? receivedAt, Complainant complainant, CaseRaiser raiser, string? categoryCode,
        string summary, bool upheldAtReceipt, Guid? parentCaseId, IReadOnlyList<CaseLinkInput> links, string actor, bool raisedFromEvent, CancellationToken cancellationToken,
        string? inheritedCategory = null)
    {
        var now = clock.UtcNow;
        var received = receivedAt is { } at && at < now ? at : now;
        if (categoryCode is { Length: > 0 } category && category != inheritedCategory)
        {
            if (await configuration.CategoryFamily(category, businessDate.Today, cancellationToken) is not { } family)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, $"Category {category} is not in force.");
            }

            if (family != type.Family)
            {
                return Error.Validation(CaseErrorCodes.CategoryNotAllowed, $"Category {category} belongs to the {family} family, not to {type.Code}'s family, {type.Family}.");
            }
        }

        var timelines = await times.Timelines(type.Code, cancellationToken);
        if (timelines.Count == 0 && raisedFromEvent)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.CaseTimelineNotConfigured, type.Code);
        }

        var expectedBy = await times.Due(timelines, CaseSteps.Acknowledge, received, cancellationToken)
                         ?? await times.Due(timelines, ServiceCase.ResolutionStep(type.Family), received, cancellationToken);
        var opened = ServiceCase.Open(Guid.CreateVersion7(), await cases.NextCaseNumber(cancellationToken), type.Rules, received, channel, complainant, raiser, categoryCode,
            summary, upheldAtReceipt, parentCaseId, expectedBy, actor, now);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var serviceCase = opened.Value;
        foreach (var link in links)
        {
            var linked = await Link(serviceCase, type, link, actor, cancellationToken);
            if (linked.IsFailure)
            {
                return linked.Error;
            }
        }

        var definition = await workflow.Definition(type.ProcessCode, null, businessDate.Today, cancellationToken);
        if (definition.IsSuccess)
        {
            var route = await workflow.Routing(businessDate.Today, now, cancellationToken);
            var process = ProcessRecordTypes.Start(Guid.CreateVersion7(), definition.Value, BusinessRefType, serviceCase.Id,
                taskType => route(taskType) is var r && r.QueueCode == UnroutedQueue && type.DefaultQueueCode is { } queue ? r with { QueueCode = queue } : r, now);
            if (process.IsSuccess)
            {
                await processes.Add(process.Value, cancellationToken);
                serviceCase.RunBy(process.Value.Id);
            }
        }
        else
        {
            // The readiness check names the gap; the case still opens, so a complaint is never lost (§3).
            logger.LogWarning("Case type {CaseType} names process {Process}, which is not in force; the case opens without one", type.Code, type.ProcessCode);
        }

        serviceCase.AnnounceOpened(now);
        cases.Add(serviceCase);
        audit.Record(new AuditEntry("CASE", "OpenCase", nameof(ServiceCase), serviceCase.Id.ToString(),
            new Dictionary<string, string?> { ["caseType"] = type.Code, ["number"] = serviceCase.CaseNumber, ["audience"] = raiser.Audience }));
        return serviceCase;
    }

    /// <summary>
    /// Links a record: only types the case type allows; the record's product and node (F103) when its module tells them; a claim's line
    /// (OQ-196 B) from the claim modules, or none when they can't tell it, so the case counts as Health until the CASE_TIMELINES job does.
    /// </summary>
    public async Task<Result> Link(ServiceCase serviceCase, CaseTypeConfig type, CaseLinkInput link, string actor, CancellationToken cancellationToken)
    {
        var claimLine = link.LinkType == CaseLinkTypes.Claim && type.Rules.LinkTypes.Contains(link.LinkType)
            ? await claimLines.LineOf(link.RecordId, cancellationToken)
            : null;
        var linked = serviceCase.LinkRecord(type.Rules, link.LinkType, link.RecordId, link.Reference, actor, clock.UtcNow, claimLine);
        if (linked.IsFailure)
        {
            return linked;
        }

        // TODO(spec): §1 checks a link through the record's module's public query; only the record types a module answers
        // for (IBusinessRecordScopes: invoices, billing accounts, remittances) are checked and placed (F103) today.
        if (ScopeRefType(link.LinkType) is { } refType && recordScopes.FirstOrDefault(s => s.Covers(refType)) is { } source)
        {
            var scopes = await source.ScopesOf(tenant.RequireTenantId(), refType, link.RecordId, cancellationToken);
            if (scopes is null)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, $"The {link.LinkType} record was not found.");
            }

            if (scopes.FirstOrDefault(s => s.ProductCode is not null || s.OrgNodeCode is not null) is { } first)
            {
                serviceCase.PlaceAt(first.ProductCode, first.OrgNodeCode);
            }
        }

        return Result.Success();
    }

    private static string? ScopeRefType(string linkType) => linkType switch
    {
        CaseLinkTypes.Invoice => "INVOICE",
        CaseLinkTypes.BillingAccount => "BILLING_ACCOUNT",
        CaseLinkTypes.Remittance => "HEALTH_REMITTANCE",
        _ => null,
    };
}

// ---------------------------------------------------------------------------------------------------------------------
// Staff handlers
// ---------------------------------------------------------------------------------------------------------------------

internal sealed class CaseCommandHandlers(ICaseRepository cases, ICaseConfiguration configuration, CaseOpening opening, CaseTimes times, CaseAccess access,
    ExecutionScope scope, IBusinessDate businessDate, IClock clock, IAuditTrail audit) :
    ICommandHandler<OpenCase, OpenedCase>,
    ICommandHandler<AcknowledgeCase, long>,
    ICommandHandler<AddCaseMessage, long>,
    ICommandHandler<LinkCaseRecord, long>,
    ICommandHandler<ExtendCaseTimeline, long>,
    ICommandHandler<EscalateCase, long>,
    ICommandHandler<ProgressCase, long>,
    ICommandHandler<DecideCase, long>,
    ICommandHandler<CloseCase, long>,
    ICommandHandler<WithdrawCase, long>,
    ICommandHandler<ReopenCase, long>,
    ICommandHandler<ReferCaseToOmbud, long>,
    ICommandHandler<RecordCaseOmbudOutcome, long>,
    ICommandHandler<ShareCaseWithBroker, long>,
    ICommandHandler<RecordCaseRedress, Guid>
{
    private DateOnly Today => businessDate.Today;

    public async Task<Result<OpenedCase>> Handle(OpenCase command, CancellationToken cancellationToken)
    {
        if (await configuration.Type(command.CaseTypeCode, Today, cancellationToken) is not { } type)
        {
            return Error.Validation(CaseErrorCodes.TypeNotInForce, $"Case type {command.CaseTypeCode} is not in force.");
        }

        string? inheritedCategory = null;
        if (command.ParentCaseId is { } parentId)
        {
            var parent = await access.Load(cases, parentId, null, cancellationToken);
            if (parent.IsFailure)
            {
                return parent.Error;
            }

            inheritedCategory = parent.Value.CategoryCode;

            var appealable = await Appealable(parent.Value, type, cancellationToken);
            if (appealable.IsFailure)
            {
                return appealable.Error;
            }
        }
        else if (type.Family == CaseFamilies.Appeal)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "An appeal names the case whose decision it appeals (parentCaseId).");
        }

        var opened = await opening.Open(type, command.ReceivedChannel, command.ReceivedAt,
            new Complainant(command.ComplainantPartyId, command.ComplainantName, command.ComplainantContact, command.OnBehalfOfPartyId),
            new CaseRaiser(CaseAudiences.Staff, access.UserId == Guid.Empty ? null : access.UserId, null, null), command.CategoryCode ?? inheritedCategory, command.Summary,
            command.UpheldAtReceipt, command.ParentCaseId, command.Links ?? [], access.Actor, raisedFromEvent: false, cancellationToken, inheritedCategory);
        return opened.IsFailure ? opened.Error : new OpenedCase(opened.Value.Id, opened.Value.CaseNumber, opened.Value.Status);
    }

    /// <summary>An appeal is of the appealed case's review type, about a decided case (PPR 18.6).</summary>
    internal async Task<Result> Appealable(ServiceCase parent, CaseTypeConfig appealType, CancellationToken cancellationToken)
    {
        if (parent.DecidedAt is null || parent.Outcome is null or CaseOutcomes.Withdrawn)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "Only a decided case is appealed.");
        }

        var parentType = await configuration.Type(parent.CaseTypeCode, Today, cancellationToken);
        return parentType?.ReviewCaseTypeCode == appealType.Code
            ? Result.Success()
            : Error.Validation(CaseErrorCodes.TypeNotInForce, $"Case {parent.CaseNumber} is appealed as its type's review type, not {appealType.Code}.");
    }

    public Task<Result<long>> Handle(AcknowledgeCase command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "Acknowledge", async c =>
        {
            var timelines = await times.Timelines(c.CaseTypeCode, cancellationToken);
            return c.Acknowledge(await times.Due(timelines, ServiceCase.ResolutionStep(c.Family), c.ReceivedAt, cancellationToken), access.Actor, clock.UtcNow);
        }, cancellationToken);

    public Task<Result<long>> Handle(AddCaseMessage command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "AddMessage", c =>
            Task.FromResult(c.AddMessage(CaseMessage.Out, CaseAudiences.Staff, access.UserId == Guid.Empty ? null : access.UserId, command.Body, access.Actor, clock.UtcNow)),
            cancellationToken);

    public Task<Result<long>> Handle(LinkCaseRecord command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "LinkRecord", async c =>
            await configuration.Type(c.CaseTypeCode, Today, cancellationToken) is { } type
                ? await opening.Link(c, type, new CaseLinkInput(command.LinkType, command.RecordId, command.Reference), access.Actor, cancellationToken)
                : Error.Validation(CaseErrorCodes.TypeNotInForce, $"Case type {c.CaseTypeCode} is not in force."), cancellationToken);

    /// <summary>
    /// §4: a timeline is extended only if its step allows it, by at most its maximum extension from the step's own date,
    /// with a reason; the complainant is told the new date (PPR 18.9).
    /// </summary>
    public Task<Result<long>> Handle(ExtendCaseTimeline command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "ExtendTimeline", async c =>
        {
            var open = c.EnsureOpen();
            if (open.IsFailure)
            {
                return open;
            }

            var step = c.CurrentStep;
            var timelines = await times.Timelines(c.CaseTypeCode, cancellationToken);
            if (timelines.FirstOrDefault(t => t.Step == step) is not { ExtensionAllowed: true } timeline || !IsoDurations.IsValid(timeline.MaxExtension)
                || c.ExpectedBy is not { } current)
            {
                return Error.Validation(CaseErrorCodes.TimelineNotExtendable, $"The {step} timeline of {c.CaseTypeCode} does not allow an extension.");
            }

            var original = await times.Add(timeline, c.ReceivedAt, timeline.Duration, cancellationToken);
            var limit = await times.Add(timeline, original, timeline.MaxExtension!, cancellationToken);
            var extended = await times.Add(timeline, current, command.ExtendBy, cancellationToken);
            if (extended > limit)
            {
                return Error.Validation(CaseErrorCodes.TimelineNotExtendable,
                    $"The {step} timeline may be extended by at most {timeline.MaxExtension} in all.");
            }

            return c.Extend(step, command.ExtendBy, extended, command.Reason, access.Actor, clock.UtcNow);
        }, cancellationToken);

    public Task<Result<long>> Handle(EscalateCase command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "Escalate", async c =>
            c.Escalate(await cases.CountHistory(c.Id, CaseEventTypes.Escalated, cancellationToken) + 1, access.Actor, clock.UtcNow), cancellationToken);

    public Task<Result<long>> Handle(ProgressCase command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, command.Work.ToString(), c => Task.FromResult(command.Work switch
        {
            CaseWork.Start => c.EnsureOpen() is { IsFailure: true } closed ? closed : c.Start(access.Actor, clock.UtcNow),
            CaseWork.AwaitComplainant => c.AwaitComplainant(true, access.Actor, clock.UtcNow),
            _ => c.AwaitComplainant(false, access.Actor, clock.UtcNow),
        }), cancellationToken);

    /// <summary>
    /// Decide (§4). An appeal is decided only with the privileged function CASE_DECIDE_APPEAL (OQ-109; 403
    /// FUNCTION_NOT_GRANTED), and by someone other than the person who decided the case appealed (CASE_DECIDER_SAME_PERSON).
    /// </summary>
    public Task<Result<long>> Handle(DecideCase command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "Decide", async c =>
        {
            Guid? appealedDecidedBy = null;
            if (c.Family == CaseFamilies.Appeal)
            {
                if (scope.Functions is { } functions && !functions.Usable.Contains(CaseFunctions.DecideAppeal))
                {
                    return Error.Forbidden(ErrorCodes.FunctionNotGranted, $"Deciding an appeal needs the privileged function {CaseFunctions.DecideAppeal} (OQ-109).");
                }

                if (c.ParentCaseId is { } parentId)
                {
                    appealedDecidedBy = (await cases.Get(parentId, cancellationToken))?.DecidedBy;
                }
            }

            return c.Decide(command.Outcome, command.Reasons, access.UserId, appealedDecidedBy, clock.UtcNow);
        }, cancellationToken, details: new Dictionary<string, string?> { ["outcome"] = command.Outcome });

    public Task<Result<long>> Handle(CloseCase command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "Close", async c =>
        {
            var open = c.EnsureOpen();
            if (open.IsFailure)
            {
                return open;
            }

            return c.Close(await times.Reportable(c, cancellationToken), await times.RetainUntil(c.Family, cancellationToken),
                access.UserId == Guid.Empty ? null : access.UserId, access.Actor, clock.UtcNow);
        }, cancellationToken);

    public Task<Result<long>> Handle(WithdrawCase command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "Withdraw", async c =>
            c.Withdraw(command.Reason, await times.RetainUntil(c.Family, cancellationToken), access.Actor, clock.UtcNow), cancellationToken);

    public Task<Result<long>> Handle(ReopenCase command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "Reopen", async c =>
        {
            var timelines = await times.Timelines(c.CaseTypeCode, cancellationToken);
            var now = clock.UtcNow;
            return c.Reopen(command.Reason, await times.Due(timelines, ServiceCase.ResolutionStep(c.Family), now, cancellationToken), access.Actor, now);
        }, cancellationToken);

    public Task<Result<long>> Handle(ReferCaseToOmbud command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "ReferToOmbud", async c =>
        {
            var type = await configuration.Type(c.CaseTypeCode, Today, cancellationToken);
            if (type is null || !type.OmbudSchemeCodes.Contains(command.SchemeCode))
            {
                return Error.Validation(ErrorCodes.ValidationFailed, $"Case type {c.CaseTypeCode} does not name ombud scheme {command.SchemeCode}.");
            }

            var now = clock.UtcNow;
            return c.ReferToOmbud(command.SchemeCode, command.OmbudReference, command.ReferredAt is { } at && at <= now ? at : now, access.Actor, now);
        }, cancellationToken, details: new Dictionary<string, string?> { ["scheme"] = command.SchemeCode });

    public Task<Result<long>> Handle(RecordCaseOmbudOutcome command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "RecordOmbudOutcome", c =>
        {
            var now = clock.UtcNow;
            return Task.FromResult(c.RecordOmbudOutcome(command.Outcome, command.At is { } at && at <= now ? at : now, access.Actor, now));
        }, cancellationToken, details: new Dictionary<string, string?> { ["outcome"] = command.Outcome });

    public Task<Result<long>> Handle(ShareCaseWithBroker command, CancellationToken cancellationToken) =>
        Change(command.CaseId, command.ExpectedVersion, "ShareWithBroker", c => Task.FromResult(c.ShareWithBroker(access.Actor, clock.UtcNow)), cancellationToken);

    /// <summary>OQ-104: redress is recorded REQUESTED and asks Workflow for a second person's approval (CASE_REDRESS), with its amount.</summary>
    public async Task<Result<Guid>> Handle(RecordCaseRedress command, CancellationToken cancellationToken)
    {
        var loaded = await access.Load(cases, command.CaseId, null, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var redress = CaseRedress.Request(Guid.CreateVersion7(), loaded.Value, command.RedressType, command.Amount, command.Currency, command.PayeePartyId,
            command.BankAccountId, access.UserId, clock.UtcNow);
        if (redress.IsFailure)
        {
            return redress.Error;
        }

        cases.Add(redress.Value);
        audit.Record(new AuditEntry("CASE", "RecordRedress", nameof(CaseRedress), redress.Value.Id.ToString(),
            new Dictionary<string, string?> { ["case"] = loaded.Value.Id.ToString(), ["type"] = command.RedressType, ["currency"] = redress.Value.Currency }));
        return redress.Value.Id;
    }

    private async Task<Result<long>> Change(Guid caseId, long expectedVersion, string operation, Func<ServiceCase, Task<Result>> change, CancellationToken cancellationToken,
        Dictionary<string, string?>? details = null)
    {
        var loaded = await access.Load(cases, caseId, expectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        audit.Record(new AuditEntry("CASE", operation, nameof(ServiceCase), caseId.ToString(), details));
        var result = await change(loaded.Value);
        return result.IsFailure ? result.Error : loaded.Value.RowVersion;
    }
}

internal sealed class CaseQueryHandlers(ICaseQueries queries, ICaseRepository cases, CaseAccess access, IApprovalHistory approvals, IBusinessDate businessDate) :
    IQueryHandler<ListCases, IReadOnlyList<CaseSummaryView>>,
    IQueryHandler<GetCase, CaseView>,
    IQueryHandler<GetCaseRedress, CaseRedressView>,
    IQueryHandler<GetRedress, CaseRedressView>,
    IQueryHandler<CasesSummary, BuildingBlocks.Application.DashboardSummary>,
    IQueryHandler<GetComplaintsReport, ComplaintsReport>,
    IQueryHandler<CasesDue, CasesDueView>,
    IQueryHandler<CasesWithUnknownClaimLines, IReadOnlyList<Guid>>,
    IQueryHandler<CountCasesWithUnknownClaimLines, int>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(CasesWithUnknownClaimLines query, CancellationToken cancellationToken) =>
        Result.Success(await cases.WithUnknownClaimLines(query.After, query.Limit, cancellationToken));

    public async Task<Result<int>> Handle(CountCasesWithUnknownClaimLines query, CancellationToken cancellationToken) =>
        Result.Success(await cases.CountWithUnknownClaimLines(cancellationToken));

    public async Task<Result<IReadOnlyList<CaseSummaryView>>> Handle(ListCases query, CancellationToken cancellationToken) =>
        Result.Success(await queries.List(query.Filter, query.AfterId, query.Limit, cancellationToken));

    public async Task<Result<CaseView>> Handle(GetCase query, CancellationToken cancellationToken) =>
        await queries.Get(query.CaseId, cancellationToken, query.Screen) is { } view ? view : Error.NotFound(ErrorCodes.NotFound, "The case was not found.");

    public async Task<Result<CaseRedressView>> Handle(GetCaseRedress query, CancellationToken cancellationToken)
    {
        var loaded = await access.Load(cases, query.CaseId, null, cancellationToken);
        if (loaded.IsFailure || await cases.Redress(query.RedressId, cancellationToken) is not { } redress || redress.CaseId != query.CaseId)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The redress was not found.");
        }

        return CaseRedressView.Of(redress, await approvals.Latest(CaseApprovals.RedressBusinessRefType, redress.Id, cancellationToken));
    }

    public async Task<Result<CaseRedressView>> Handle(GetRedress query, CancellationToken cancellationToken) =>
        await cases.Redress(query.RedressId, cancellationToken) is { } redress
            ? await Handle(new GetCaseRedress(redress.CaseId, redress.Id), cancellationToken)
            : Error.NotFound(ErrorCodes.NotFound, "The redress was not found.");

    public async Task<Result<BuildingBlocks.Application.DashboardSummary>> Handle(CasesSummary query, CancellationToken cancellationToken) =>
        await queries.Summary(cancellationToken);

    public async Task<Result<ComplaintsReport>> Handle(GetComplaintsReport query, CancellationToken cancellationToken) =>
        await queries.ComplaintsReport(query.From, query.To, cancellationToken);

    public async Task<Result<CasesDueView>> Handle(CasesDue query, CancellationToken cancellationToken) =>
        new CasesDueView(await cases.Overdue(query.Now, 500, cancellationToken),
            await cases.DueForDisposal(businessDate.Today, 500, cancellationToken));
}

/// <summary>The CASE_TIMELINES job's work on one case (a service identity, one case per transaction).</summary>
internal sealed class CaseJobHandlers(ICaseRepository cases, Documents.Contracts.IRecordHolds holds, CaseClaimLines claimLines, IBusinessDate businessDate, IClock clock,
    IAuditTrail audit) :
    ICommandHandler<MarkCaseOverdue, bool>,
    ICommandHandler<DisposeCase, bool>,
    ICommandHandler<ResolveCaseClaimLines, bool>
{
    public const string Actor = "case-timelines";

    public async Task<Result<bool>> Handle(ResolveCaseClaimLines command, CancellationToken cancellationToken)
    {
        if (await cases.Get(command.CaseId, cancellationToken) is not { } c)
        {
            return false;
        }

        var recorded = false;
        foreach (var link in c.Links.Where(l => l.ClaimLineUnknown).ToList())
        {
            if (await claimLines.LineOf(link.RecordId, cancellationToken) is { } line)
            {
                recorded |= c.RecordClaimLine(link.RecordId, line);
            }
        }

        return recorded;
    }

    public async Task<Result<bool>> Handle(MarkCaseOverdue command, CancellationToken cancellationToken) =>
        await cases.Get(command.CaseId, cancellationToken) is { } c && c.MarkOverdue(Actor, clock.UtcNow).IsSuccess;

    public async Task<Result<bool>> Handle(DisposeCase command, CancellationToken cancellationToken)
    {
        if (await cases.Get(command.CaseId, cancellationToken) is not { IsOpen: false, RetainUntil: { } until } c || until >= businessDate.Today)
        {
            return false;
        }

        // D-34: a legal hold on the case itself (its only hold since V0068), or on one of its documents, keeps it past its retention.
        if ((await holds.Holds([c.Id], cancellationToken)).Count > 0)
        {
            return false;
        }

        audit.Record(new AuditEntry("CASE", "DisposeCase", nameof(ServiceCase), c.Id.ToString(),
            new Dictionary<string, string?> { ["number"] = c.CaseNumber, ["retainUntil"] = until.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }));
        cases.Remove(c);
        return true;
    }
}
