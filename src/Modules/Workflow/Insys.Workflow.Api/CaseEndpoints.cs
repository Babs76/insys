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
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.Workflow.Application;
using Insys.Workflow.Domain.Cases;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Insys.Workflow.Contracts;

namespace Insys.Workflow.Api;

/// <param name="ReceivedChannel">How it came in: a communication.ref_channels code, or PORTAL, PHONE, WALK_IN, LETTER, OMBUD.</param>
/// <param name="ReceivedAt">When it was received, if before now; otherwise now.</param>
/// <param name="ComplainantPartyId">The complainant, when a party; otherwise complainantName (and complainantContact).</param>
/// <param name="CategoryCode">workflow/static/case-categories; required when the case type requires a category (PPR 18.5.3).</param>
/// <param name="UpheldAtReceipt">Upheld at once by the person who received it (PPR 18.1): such a complaint is not reportable.</param>
/// <param name="ParentCaseId">For an appeal: the decided case it appeals; the type is that case type's review type.</param>
public sealed record OpenCaseRequest([property: CodeList("workflow.cfg_case_types", "case_type_code")] string CaseTypeCode,
    [property: System.ComponentModel.Description(CaseChannels.Description)] string ReceivedChannel, DateTimeOffset? ReceivedAt, Guid? ComplainantPartyId, string? ComplainantName,
    string? ComplainantContact, Guid? OnBehalfOfPartyId, [property: CodeList("workflow.ref_case_categories", "category_code")] string? CategoryCode, string Summary, bool? UpheldAtReceipt, Guid? ParentCaseId,
    IReadOnlyList<CaseLinkInput>? Links = null);

public sealed record CaseMessageRequest(string Body);

public sealed record CaseLinkRequest([property: System.ComponentModel.DataAnnotations.AllowedValues("POLICY", "CLAIM", "MEMBERSHIP", "PAYMENT", "INVOICE", "BILLING_ACCOUNT", "PARTY", "PROVIDER", "REMITTANCE", "PAYMENT_RUN", "INTERMEDIARY")] string LinkType, Guid RecordId, string Reference);

/// <param name="ExtendBy">An ISO 8601 duration (P5D), counted as the step's timeline is (business or calendar days).</param>
/// <param name="Reason">Told to the complainant with the new date (PPR 18.9).</param>
public sealed record ExtendCaseRequest(string ExtendBy, string Reason);

/// <param name="Outcome">ANSWERED for an enquiry; UPHELD, PARTLY_UPHELD or REJECTED otherwise.</param>
/// <param name="Reasons">Required for REJECTED and PARTLY_UPHELD (PPR 18.7.2).</param>
public sealed record DecideCaseRequest([property: System.ComponentModel.DataAnnotations.AllowedValues("UPHELD", "PARTLY_UPHELD", "REJECTED", "ANSWERED")] string Outcome,
    string? Reasons);

public sealed record CaseReasonRequest(string Reason);

/// <param name="RedressType">COMPENSATION or GOODWILL.</param>
/// <param name="BankAccountId">The payee's verified bank account Payments pays into.</param>
public sealed record CaseRedressRequest([property: System.ComponentModel.DataAnnotations.AllowedValues("COMPENSATION", "GOODWILL")] string RedressType, decimal Amount, string Currency, Guid PayeePartyId, Guid? BankAccountId);

/// <param name="PaymentRef">The failed payment's reference, typed by the person (DE-008).</param>
/// <param name="BankAccountId">Another verified, ACTIVE account of the payee in the redress's currency; omitted, the account the last payout went to.</param>
public sealed record RetryRedressPayoutRequest(string PaymentRef, string Reason, Guid? BankAccountId = null);

/// <param name="SchemeCode">One of the ombud schemes the case type names (workflow/static/ombud-schemes).</param>
public sealed record OmbudReferralRequest([property: CodeList("workflow.ref_ombud_schemes", "scheme_code")] string SchemeCode, string? OmbudReference, DateTimeOffset? ReferredAt);

/// <param name="Outcome">UPHELD, PARTLY_UPHELD, REJECTED, SETTLED or DISMISSED.</param>
public sealed record OmbudOutcomeRequest(
    [property: System.ComponentModel.DataAnnotations.AllowedValues("UPHELD", "PARTLY_UPHELD", "REJECTED", "SETTLED", "DISMISSED")] string Outcome, DateTimeOffset? At);

/// <param name="OnBehalfOfPartyId">A broker's complaint for a client: the client, whose policy (one the broker brokers) the case links.</param>
public sealed record PortalCaseRequest([property: CodeList("workflow.cfg_case_types", "case_type_code")] string CaseTypeCode, [property: CodeList("workflow.ref_case_categories", "category_code")] string? CategoryCode, string Summary, Guid? OnBehalfOfPartyId, IReadOnlyList<CaseLinkInput>? Links = null);

public sealed record PortalAppealRequest(string Summary);

/// <summary>Cases (docs/specs/addenda/cases.md §11): staff at /workflow/cases, portal users at /portal/cases.</summary>
internal static class CaseEndpoints
{
    private const string Effects = "the case's events reach Communications (the complainant's notice) and, for a decided dispute or appeal upheld, the claim's "
        + "module (reassessment); read the case again for its own state.";

    public static void Map(IEndpointRouteBuilder api, string tag)
    {
        var cases = api.MapGroup("/workflow/cases").WithTags(tag).RefuseOperatorTenant();
        MapReads(cases);
        MapRedress(api.MapGroup("/workflow/case-redress").WithTags(tag).RefuseOperatorTenant());
        MapScreenReads(cases);
        MapChanges(cases);
        MapPortal(api.MapGroup("/portal/cases").WithTags(tag).RefuseOperatorTenant());
    }

    private static void MapReads(RouteGroupBuilder cases)
    {
        cases.MapGet("/", async (string? family, string? type, string? status, string? category, bool? overdue, string? linkType, Guid? linkId, string? cursor, int? limit,
                IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                CaseStatus? parsed = null;
                if (status is not null)
                {
                    if (!Enum.TryParse<CaseStatus>(status.Replace("_", "", StringComparison.Ordinal), ignoreCase: true, out var value))
                    {
                        return Problems.For(ErrorCodes.ValidationFailed, "status is not a case status.", StatusCodes.Status422UnprocessableEntity);
                    }

                    parsed = value;
                }

                var size = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListCases(new CaseFilter(family, type, parsed, category, overdue, linkType, linkId), afterId, size), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<CaseSummaryView>(items, items.Count == size ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<CaseSummaryView>>(StatusCodes.Status200OK)
            .WithName("WorkflowListCases")
            .WithSummary("List cases: by family, type, status, category, overdue, or a linked record (linkType, linkId)")
            .WithDescription("Within the caller's scope (F103): a case is in scope when its product and node are, and a case with no scoped record is tenant-wide. "
                + "A Health-linked case (a membership, provider, remittance or payment run, a Health claim or a claim whose line is not known, or raised by a provider) is listed only to callers with medical_claim.read. "
                + "status is a case status (Received, Acknowledged, InProgress, AwaitingComplainant, Decided, Closed, Withdrawn, Reopened; any case is accepted); overdue means open and past its expected date. Oldest first by ID, cursor paged.")
            .AlsoChecks(Health.Contracts.HealthPermissions.ClaimRead, "a case is Health-linked: without it the case is left out")
            .WithKnownValues("family", [CaseFamilies.Enquiry, CaseFamilies.Complaint, CaseFamilies.Dispute, CaseFamilies.Appeal], "The case family.")
            .WithKnownValues("type", [], "A case type code (workflow/static/case-types).")
            .WithKnownValues("category", [], "A case category code (workflow/static/case-categories).")
            .WithKnownValues("linkType", [CaseLinkTypes.Policy, CaseLinkTypes.Claim, CaseLinkTypes.Membership, CaseLinkTypes.Payment, CaseLinkTypes.Invoice,
                CaseLinkTypes.BillingAccount, CaseLinkTypes.Party, CaseLinkTypes.Provider, CaseLinkTypes.Remittance, CaseLinkTypes.PaymentRun, CaseLinkTypes.Intermediary],
                "With linkId: the cases that link that record.")
            .WithKnownValues("status", ["Received", "Acknowledged", "InProgress", "AwaitingComplainant", "Decided", "Closed", "Withdrawn", "Reopened"], "The case status.")
            .RequirePermission(CasePermissions.Read);

        cases.MapGet("/summary", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Query(new CasesSummary(), ct)).ToHttp(Results.Ok))
            .Produces<BuildingBlocks.Application.DashboardSummary>(StatusCodes.Status200OK)
            .WithName("WorkflowCasesSummary")
            .WithSummary("Case figures (§8): open by family and status, overdue, complaints received, upheld, rejected, referred to an ombud, redress paid per currency")
            .WithDescription("CASES_OPEN is broken down by FAMILY:STATUS; COMPLAINTS_UPHELD by UPHELD and PARTLY_UPHELD. Complaint figures count every complaint the "
                + "caller may see (F103, and Health-linked cases only with medical_claim.read); REDRESS_PAID is the paid redress per currency.")
            .RequirePermission(CasePermissions.Read);

        cases.MapGet("/complaints-report", async (DateOnly from, DateOnly to, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetComplaintsReport(from, to), ct)).ToHttp(Results.Ok))
            .Produces<ComplaintsReport>(StatusCodes.Status200OK)
            .WithName("WorkflowComplaintsReport")
            .WithSummary("The PPR 18.8.3 complaints report: complaints received from..to (business dates), per category")
            .WithDescription("Per category: received, upheld, partly upheld, rejected (with the reasons given), escalated, referred to an ombud with the ombuds' "
                + "outcomes, compensation and goodwill approved or paid (number and amount per currency), outstanding, reportable (§6.2) and within their timelines "
                + "(never overdue). The format of the return to the Authority is open (OQ-105).")
            .RequirePermission(CasePermissions.ReportRead);

        cases.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetCase(id), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                }))
            .Produces<CaseView>(StatusCodes.Status200OK)
            .WithName("WorkflowGetCase")
            .WithSummary("A case with its links, history, messages and redress")
            .AlsoChecks(Health.Contracts.HealthPermissions.ClaimRead, "the case is Health-linked: without it the case is not found")
            .RequirePermission(CasePermissions.Read);

        cases.MapGet("/{id:guid}/redress/{redressId:guid}", async (Guid id, Guid redressId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetCaseRedress(id, redressId), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                }))
            .Produces<CaseRedressView>(StatusCodes.Status200OK)
            .WithName("WorkflowGetCaseRedress")
            .WithSummary("A redress on a case, with how its approval last ended without being granted (latestRejection, OQ-113)")
            .RequirePermission(CasePermissions.Read);
    }

    /// <summary>DE-022: a redress by its ID alone, the ID its approval carries; the case's access rules are the same.</summary>
    private static void MapRedress(RouteGroupBuilder redress)
    {
        redress.MapGet("/{redressId:guid}", async (Guid redressId, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetRedress(redressId), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                }))
            .Produces<CaseRedressView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("WorkflowGetRedress")
            .WithSummary("A redress by its ID, the businessRefId of its CASE_REDRESS approval, without its case's ID (DE-022)")
            .WithDescription("The view names its case (caseId). As for the case: not found when the case is outside the caller's scope or Health-linked without health.claim.read.")
            .AlsoChecks(Health.Contracts.HealthPermissions.ClaimRead, "the case is Health-linked: without it the redress is not found")
            .RequirePermission(CasePermissions.Read);
    }

    /// <summary>
    /// Each case screen's own reads (BR-100, OQ-196, Ade 20 November 2026): a list and a case, under that screen's function alone (ADR-026 unchanged), with
    /// only the cases the screen reads. Endpoint names are WorkflowList{Plural} and WorkflowGet{Singular}.
    /// </summary>
    public static readonly IReadOnlyList<(CaseScreenFilter Screen, string Path, string Plural, string Singular, string Reads)> ScreenReads =
    [
        (CaseScreens.Enquiries, "enquiries", "Enquiries", "Enquiry", "enquiries (family ENQUIRY)"),
        (CaseScreens.Disputes, "disputes", "Disputes", "Dispute", "disputes (family DISPUTE)"),
        (CaseScreens.Appeals, "appeals", "Appeals", "Appeal", "appeals (family APPEAL)"),
        (CaseScreens.ClaimDisputes, "claim-disputes", "ClaimDisputes", "ClaimDispute", "disputes that link a General or Life claim"),
        (CaseScreens.ClaimAppeals, "claim-appeals", "ClaimAppeals", "ClaimAppeal", "appeals that link a General or Life claim"),
        (CaseScreens.HealthClaimAppeals, "health-claim-appeals", "HealthClaimAppeals", "HealthClaimAppeal",
            "Health appeals (a Health claim or one whose line is not known, a membership, provider, remittance or payment run link, or raised by a provider)"),
        (CaseScreens.ProviderDisputes, "provider-disputes", "ProviderDisputes", "ProviderDispute",
            "provider disputes (a provider, remittance or payment run link, or raised by a provider)"),
    ];

    private static void MapScreenReads(RouteGroupBuilder cases)
    {
        foreach (var (screen, path, plural, singular, reads) in ScreenReads)
        {
            cases.MapGet($"/{path}", async (string? type, string? status, string? category, bool? overdue, string? linkType, Guid? linkId, string? cursor, int? limit,
                    IDispatcher dispatcher, CancellationToken ct) =>
                {
                    if (!Cursor.TryDecode(cursor, out var afterId))
                    {
                        return Problems.For(ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                    }

                    CaseStatus? parsed = null;
                    if (status is not null)
                    {
                        if (!Enum.TryParse<CaseStatus>(status.Replace("_", "", StringComparison.Ordinal), ignoreCase: true, out var value))
                        {
                            return Problems.For(ErrorCodes.ValidationFailed, "status is not a case status.", StatusCodes.Status422UnprocessableEntity);
                        }

                        parsed = value;
                    }

                    var size = Cursor.ClampLimit(limit);
                    return (await dispatcher.Query(new ListCases(new CaseFilter(null, type, parsed, category, overdue, linkType, linkId, screen), afterId, size), ct))
                        .ToHttp(items => Results.Ok(new CursorPage<CaseSummaryView>(items, items.Count == size ? Cursor.Encode(items[^1].Id) : null)));
                })
                .Produces<CursorPage<CaseSummaryView>>(StatusCodes.Status200OK)
                .WithName($"WorkflowList{plural}")
                .WithSummary($"The {screen.Screen} screen's cases: {reads} (BR-100)")
                .WithDescription($"As GET /workflow/cases, limited to {reads}, under {screen.Screen} alone. Within the caller's scope (F103); a Health-linked case only "
                    + "with medical_claim.read. The filters narrow it further. Oldest first by ID, cursor paged.")
                .AlsoChecks(Health.Contracts.HealthPermissions.ClaimRead, "a case is Health-linked: without it the case is left out")
                .WithKnownValues("type", [], "A case type code (workflow/static/case-types).")
                .WithKnownValues("category", [], "A case category code (workflow/static/case-categories).")
                .WithKnownValues("linkType", [CaseLinkTypes.Policy, CaseLinkTypes.Claim, CaseLinkTypes.Membership, CaseLinkTypes.Payment, CaseLinkTypes.Invoice,
                    CaseLinkTypes.BillingAccount, CaseLinkTypes.Party, CaseLinkTypes.Provider, CaseLinkTypes.Remittance, CaseLinkTypes.PaymentRun, CaseLinkTypes.Intermediary],
                    "With linkId: the cases that link that record.")
                .WithKnownValues("status", ["Received", "Acknowledged", "InProgress", "AwaitingComplainant", "Decided", "Closed", "Withdrawn", "Reopened"], "The case status.")
                .RequirePermission(CasePermissions.Read);

            cases.MapGet($"/{path}/{{id:guid}}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                    (await dispatcher.Query(new GetCase(id, screen), ct)).ToHttp(view =>
                    {
                        Concurrency.SetETag(http, view.RowVersion);
                        return Results.Ok(view);
                    }))
                .Produces<CaseView>(StatusCodes.Status200OK)
                .WithName($"WorkflowGet{singular}")
                .WithSummary($"A case of the {screen.Screen} screen, with its links, history and messages (BR-100)")
                .WithDescription($"As GET /workflow/cases/{{id}}, under {screen.Screen} alone: 404 for a case that isn't one of its {reads}.")
                .AlsoChecks(Health.Contracts.HealthPermissions.ClaimRead, "the case is Health-linked: without it the case is not found")
                .RequirePermission(CasePermissions.Read);
        }
    }

    private static void MapChanges(RouteGroupBuilder cases)
    {
        cases.MapPost("/", async (OpenCaseRequest r, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var opened = await dispatcher.Send(new OpenCase(r.CaseTypeCode, r.ReceivedChannel, r.ReceivedAt, r.ComplainantPartyId, r.ComplainantName, r.ComplainantContact,
                    r.OnBehalfOfPartyId, r.CategoryCode, r.Summary, r.UpheldAtReceipt == true, r.ParentCaseId, r.Links), ct);
                if (opened.IsFailure)
                {
                    return Problems.For(opened.Error);
                }

                // The case is read back as the caller. One they can't read (a Health case without medical_claim.read, cases.md §9) still opened, so
                // the answer is 201 with its id, number and status alone, from what the command committed, never a 404 (OQ-196, Ade 21 November 2026).
                var location = $"/api/v1/workflow/cases/{opened.Value.Id}";
                var read = await dispatcher.Query(new GetCase(opened.Value.Id), ct);
                if (read.IsFailure && read.Error.Kind == ErrorKind.NotFound)
                {
                    return Results.Created(location, CaseOpenedReceipt.Of(opened.Value));
                }

                return read.ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Created(location, view);
                });
            })
            .Produces<CaseView>(StatusCodes.Status201Created)
            .ProducesAlternative<CaseOpenedReceipt, RouteHandlerBuilder>(StatusCodes.Status201Created)
            .WithName("WorkflowOpenCase")
            .WithSummary("Open (receive) a case: numbered, its case type's process started, its first timeline as the expected date")
            .WithDescription("201 with the CaseView and its ETag when the caller can read the case. When they can't (a Health-linked case without "
                + "medical_claim.read, cases.md §9, or one outside their scope), 201 with a CaseOpenedReceipt instead: only the case's id, caseNumber and status, "
                + "and readable false, with no ETag; GET of the case answers them 404 (OQ-196). Location names the case either way, and a retry with the same "
                + "Idempotency-Key returns the same answer. 422 CASE_TYPE_NOT_IN_FORCE for a type not in force; CASE_CATEGORY_REQUIRED when the type requires a "
                + "category; CASE_LINK_NOT_ALLOWED for a link type the case type does not allow. A case raised by a person is never refused for missing "
                + "timelines: it opens without an expected date. An appeal names parentCaseId, a decided case whose type's review type is this type.")
            .WithEventualEffects("workflow.CaseOpened reaches Communications and other modules; the case type's process has its first task in its queue.")
            .RequirePermission(CasePermissions.Create)
            .RequireIdempotencyKey();

        Versioned(cases, "/{id:guid}/acknowledge", "WorkflowAcknowledgeCase", "Acknowledge the case to the complainant (CASE_ACKNOWLEDGED, OQ-107)",
            CasePermissions.Update, (id, v) => new AcknowledgeCase(id, v),
            "The expected date becomes the resolution step's (RESOLVE; REVIEW for an appeal) from receipt.")
            .WithEventualEffects("workflow.CaseAcknowledged: Communications sends CASE_ACKNOWLEDGED.");
        Versioned<CaseMessageRequest>(cases, "/{id:guid}/messages", "WorkflowAddCaseMessage", "Send the complainant a message on the case",
            CasePermissions.Update, (id, r, v) => new AddCaseMessage(id, r.Body, v), "While the case is open; the portal shows it (§5).");
        Versioned<CaseLinkRequest>(cases, "/{id:guid}/links", "WorkflowLinkCaseRecord", "Link a record to the case",
            CasePermissions.Update, (id, r, v) => new LinkCaseRecord(id, r.LinkType, r.RecordId, r.Reference, v),
            "422 CASE_LINK_NOT_ALLOWED for a link type the case type does not allow. An invoice, billing account or remittance is checked with its module, "
            + "and places the case in that record's product and node (F103).");
        Versioned<ExtendCaseRequest>(cases, "/{id:guid}/extend", "WorkflowExtendCaseTimeline", "Extend the current step's timeline, with a reason",
            CasePermissions.Update, (id, r, v) => new ExtendCaseTimeline(id, r.ExtendBy, r.Reason, v),
            "422 CASE_TIMELINE_NOT_EXTENDABLE when the step's timeline does not allow an extension, or the new date would be more than its maxExtension after "
            + "the step's own date.")
            .WithEventualEffects("workflow.CaseUpdated (EXTENDED): Communications tells the complainant the new date (CASE_UPDATE).");
        Versioned(cases, "/{id:guid}/escalate", "WorkflowEscalateCase", "Escalate the case to the next level", CasePermissions.Update, (id, v) => new EscalateCase(id, v), null)
            .WithEventualEffects("workflow.CaseEscalated reaches Communications.");
        Versioned(cases, "/{id:guid}/start", "WorkflowStartCase", "Start work on an acknowledged or reopened case (InProgress)", CasePermissions.Update,
            (id, v) => new ProgressCase(id, CaseWork.Start, v), null);
        Versioned(cases, "/{id:guid}/await-complainant", "WorkflowCaseAwaitComplainant", "Wait for the complainant (AwaitingComplainant)", CasePermissions.Update,
            (id, v) => new ProgressCase(id, CaseWork.AwaitComplainant, v), null);
        Versioned(cases, "/{id:guid}/resume", "WorkflowResumeCase", "Resume work after the complainant answered (InProgress)", CasePermissions.Update,
            (id, v) => new ProgressCase(id, CaseWork.Resume, v), null);
        Versioned<DecideCaseRequest>(cases, "/{id:guid}/decide", "WorkflowDecideCase", "Decide the case, with reasons", CasePermissions.Decide,
            (id, r, v) => new DecideCase(id, r.Outcome, r.Reasons, v),
            "An appeal is decided only by a holder of the privileged function CASE_DECIDE_APPEAL (403 FUNCTION_NOT_GRANTED, OQ-109) and by someone other than "
            + "the person who decided the case appealed (409 CASE_DECIDER_SAME_PERSON, PPR 18.6). 422 CASE_REASONS_REQUIRED for a rejection without reasons.")
            .WithEventualEffects(Effects);
        Versioned(cases, "/{id:guid}/close", "WorkflowCloseCase", "Close a decided case (or answer an enquiry straight from Received)", CasePermissions.Update,
            (id, v) => new CloseCase(id, v),
            "A complaint's reportable flag is computed now (§6.2); retainUntil is set from the family's retention (5 years when none is in force, OQ-106). A case "
            + "referred to an ombud stays open for the ombud's outcome.")
            .WithEventualEffects("workflow.CaseClosed reaches Communications.");
        Versioned<CaseReasonRequest>(cases, "/{id:guid}/withdraw", "WorkflowWithdrawCase", "Withdraw the case, with a reason", CasePermissions.Update,
            (id, r, v) => new WithdrawCase(id, r.Reason, v), "From any open status; kept as a closed case is (OQ-106).")
            .WithEventualEffects("workflow.CaseClosed (outcome WITHDRAWN).");
        Versioned<CaseReasonRequest>(cases, "/{id:guid}/reopen", "WorkflowReopenCase", "Reopen a closed case, with a reason (privileged, OQ-109)", CasePermissions.Update,
            (id, r, v) => new ReopenCase(id, r.Reason, v), "Its decision is cleared (the history keeps it) and its retention date removed.")
            .WithEventualEffects("workflow.CaseReopened reaches Communications.");
        Versioned<OmbudReferralRequest>(cases, "/{id:guid}/ombud-referral", "WorkflowReferCaseToOmbud", "Record that a decided case was referred to an ombud",
            CasePermissions.Update, (id, r, v) => new ReferCaseToOmbud(id, r.SchemeCode, r.OmbudReference, r.ReferredAt, v),
            "The scheme is one the case type names; the case stays open for the ombud's outcome.")
            .WithEventualEffects("workflow.CaseReferredToOmbud reaches Communications.");
        Versioned<OmbudOutcomeRequest>(cases, "/{id:guid}/ombud-outcome", "WorkflowRecordCaseOmbudOutcome", "Record the ombud's outcome on the referral",
            CasePermissions.Update, (id, r, v) => new RecordCaseOmbudOutcome(id, r.Outcome, r.At, v), null);
        Versioned(cases, "/{id:guid}/share-with-broker", "WorkflowShareCaseWithBroker", "Let the broker of the case's policies see it (OQ-108)", CasePermissions.Update,
            (id, v) => new ShareCaseWithBroker(id, v), "A broker sees the cases it raised; a shared case is also seen by the broker of a policy the case links.");
        // The case's own single-person legal hold is retired (V0068): a case is held by a record hold with scope CASE
        // (POST /documents/legal-holds), whose release a second person approves.

        cases.MapPost("/{id:guid}/redress", async (Guid id, CaseRedressRequest r, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var recorded = await dispatcher.Send(new RecordCaseRedress(id, r.RedressType, r.Amount, r.Currency, r.PayeePartyId, r.BankAccountId), ct);
                return recorded.IsFailure
                    ? Problems.For(recorded.Error)
                    : (await dispatcher.Query(new GetCaseRedress(id, recorded.Value), ct)).ToHttp(view =>
                    {
                        Concurrency.SetETag(http, view.RowVersion);
                        return Results.Created($"/api/v1/workflow/cases/{id}/redress/{view.Id}", view);
                    });
            })
            .Produces<CaseRedressView>(StatusCodes.Status201Created)
            .WithName("WorkflowRecordCaseRedress")
            .WithSummary("Record compensation or goodwill on an open case, for a second person's approval (privileged, OQ-104, OQ-109)")
            .WithDescription("Recorded REQUESTED with an approval of type CASE_REDRESS for its amount; approved by someone else (APPROVED) it is paid through "
                + "Payments (PAID); rejected, expired or withdrawn it is REJECTED.")
            .WithEventualEffects("the approval appears in Workflow's approvals; once approved, workflow.CaseRedressApproved reaches Payments, which pays it; read the "
                + "redress again for its status.")
            .RequirePermission(CasePermissions.Redress)
            .RequireIdempotencyKey();

        cases.MapPost("/{id:guid}/redress/{redressId:guid}/retry-payout", async (Guid id, Guid redressId, RetryRedressPayoutRequest r, IDispatcher dispatcher, HttpContext http,
                CancellationToken ct) =>
            {
                var expected = Concurrency.ExpectedVersion(http.Request);
                if (expected.IsFailure)
                {
                    return Problems.For(expected.Error);
                }

                var sent = await dispatcher.Send(new RetryRedressPayout(id, redressId, r.PaymentRef, r.Reason, r.BankAccountId, expected.Value), ct);
                return sent.IsFailure
                    ? Problems.For(sent.Error)
                    : (await dispatcher.Query(new GetCaseRedress(id, redressId), ct)).ToHttp(view =>
                    {
                        Concurrency.SetETag(http, view.RowVersion);
                        return Results.Ok(view);
                    });
            })
            .Produces<CaseRedressView>(StatusCodes.Status200OK)
            .RequireIfMatch()
            .WithName("WorkflowRetryCaseRedressPayout")
            .WithSummary("Pay a redress whose payout failed again, with the failed payment's reference typed, for a second person's approval (DE-008)")
            .WithDescription("Only a PAYMENT_FAILED redress. paymentRef is the failed payment's reference as the redress shows it (failedPaymentRef): anything else is "
                + "refused with 422 TYPED_REFERENCE_MISMATCH and nothing changes. bankAccountId, when given, is another verified, ACTIVE account of the payee in "
                + "the redress's currency (422 VALIDATION_FAILED otherwise); without it the account the last payout went to is paid again. A reason is required. "
                + "The redress stays PAYMENT_FAILED (retryPending true) while an approval of type PAYOUT_RETRY for its amount waits; one already waiting is "
                + "refused (409). A failed redress cannot be cancelled (not decided). If-Match is the redress's ETag.")
            .WithEventualEffects("the PAYOUT_RETRY approval appears in Workflow's approvals; once someone other than the requester grants it the redress reads "
                + "APPROVED with its attempt raised, and payment.PayoutRequested reaches Payments, whose payout waits for a payout batch; rejected, expired or "
                + "withdrawn it stays PAYMENT_FAILED. Read the redress again for its status.")
            .RequirePermission(CasePermissions.Redress);
    }

    private static void MapPortal(RouteGroupBuilder portal)
    {
        string[] all = [ExternalSubject.Party, ExternalSubject.Intermediary, ExternalSubject.Provider];
        portal.MapGet("/", async (string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var size = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListPortalCases(afterId, size), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<PortalCaseSummaryView>(items, items.Count == size ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<PortalCaseSummaryView>>(StatusCodes.Status200OK)
            .WithName("PortalListCases")
            .WithSummary("The portal user's cases: a member's own, a provider's own, a broker's raised or shared with it (OQ-108)")
            .RequirePermission(CasePermissions.Read).ForPortal(all);

        portal.MapGet("/options", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Query(new GetPortalCaseOptions(), ct)).ToHttp(Results.Ok))
            .Produces<PortalCaseOptions>(StatusCodes.Status200OK)
            .WithName("PortalGetCaseOptions")
            .WithSummary("The case types this portal may raise, and the categories in force (BR-099)")
            .RequirePermission(CasePermissions.Read).ForPortal(all);

        portal.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Query(new GetPortalCase(id), ct)).ToHttp(Results.Ok))
            .Produces<PortalCaseView>(StatusCodes.Status200OK)
            .WithName("PortalGetCase")
            .WithSummary("A case of the portal user: status, dates, messages, the decision with reasons and the review and ombud options")
            .RequirePermission(CasePermissions.Read).ForPortal(all);

        portal.MapPost("/", async (PortalCaseRequest r, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var raised = await dispatcher.Send(new RaisePortalCase(r.CaseTypeCode, r.CategoryCode, r.Summary, r.OnBehalfOfPartyId, r.Links), ct);
                return raised.IsFailure
                    ? Problems.For(raised.Error)
                    : (await dispatcher.Query(new GetPortalCase(raised.Value), ct)).ToHttp(view => Results.Created($"/api/v1/portal/cases/{view.Id}", view));
            })
            .Produces<PortalCaseView>(StatusCodes.Status201Created)
            .WithName("PortalRaiseCase")
            .WithSummary("Raise a case: a case type whose portal audiences name this portal, about records of the user's own")
            .WithDescription("403 OUT_OF_SCOPE when a linked record is not the user's (§5). A broker's complaint for a client gives onBehalfOfPartyId and links "
                + "the client's policy that the broker brokers.")
            .WithEventualEffects("workflow.CaseOpened reaches Communications.")
            .RequirePermission(CasePermissions.Create).RequireIdempotencyKey().ForPortal(all);

        portal.MapPost("/{id:guid}/messages", async (Guid id, CaseMessageRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AddPortalCaseMessage(id, r.Body), ct)).ToHttp(_ => Results.NoContent()))
            .Produces(StatusCodes.Status204NoContent)
            .WithName("PortalAddCaseMessage")
            .WithSummary("Send a message on one's own open case")
            .WithDescription("A repeat with the same Idempotency-Key does not post the message twice. Another user's case, or one outside the user's "
                + "relationship, is 404, never 403, so a case's existence is not revealed (§5).")
            .RequirePermission(CasePermissions.Create).RequireIdempotencyKey().ForPortal(all);

        portal.MapPost("/{id:guid}/appeal", async (Guid id, PortalAppealRequest r, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var appealed = await dispatcher.Send(new AppealPortalCase(id, r.Summary), ct);
                return appealed.IsFailure
                    ? Problems.For(appealed.Error)
                    : (await dispatcher.Query(new GetPortalCase(appealed.Value), ct)).ToHttp(view => Results.Created($"/api/v1/portal/cases/{view.Id}", view));
            })
            .Produces<PortalCaseView>(StatusCodes.Status201Created)
            .WithName("PortalAppealCase")
            .WithSummary("Appeal one's own decided case: an internal review of its type's review type (PPR 18.6)")
            .WithEventualEffects("workflow.CaseOpened reaches Communications.")
            .RequirePermission(CasePermissions.Create).RequireIdempotencyKey().ForPortal(all);
    }

    /// <summary>Every change but a legal hold refuses a closed case.</summary>
    private const string ClosedRule = "A closed case refuses the change (409 CASE_CLOSED); If-Match is the case's ETag, its rowVersion in double quotes (\"3\").";

    private static RouteHandlerBuilder Versioned(RouteGroupBuilder group, string pattern, string name, string summary, string permission,
        Func<Guid, long, ICommand<long>> command, string? description)
    {
        var builder = group.MapPost(pattern, (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Send(http, version => dispatcher.Send(command(id, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName(name)
            .WithSummary(summary)
            .RequirePermission(permission);
        return builder.WithDescription((description is null ? "" : description + " ") + ClosedRule);
    }

    private static RouteHandlerBuilder Versioned<TRequest>(RouteGroupBuilder group, string pattern, string name, string summary, string permission,
        Func<Guid, TRequest, long, ICommand<long>> command, string? description)
    {
        var builder = group.MapPost(pattern, (Guid id, TRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                Send(http, version => dispatcher.Send(command(id, request, version), ct)))
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName(name)
            .WithSummary(summary)
            .RequirePermission(permission);
        return builder.WithDescription((description is null ? "" : description + " ") + ClosedRule);
    }

    private static async Task<IResult> Send(HttpContext http, Func<long, Task<Result<long>>> send)
    {
        var expected = Concurrency.ExpectedVersion(http.Request);
        if (expected.IsFailure)
        {
            return Problems.For(expected.Error);
        }

        return (await send(expected.Value)).ToHttp(version =>
        {
            Concurrency.SetETag(http, version);
            return Results.NoContent();
        });
    }
}
