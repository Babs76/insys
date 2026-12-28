/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Life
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
using System.Text.Json;
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.Life.Api.StaticData;
using Insys.Life.Application;
using Insys.Life.Contracts;
using Insys.Life.Domain.Claims;
using Insys.Life.Domain.Proposals;
using Insys.Life.Domain.Underwriting;
using Insys.Life.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Life.Api;

/// <param name="EvidenceType">The evidence asked for (a medical, a blood test, financial statements): a code of up to 20 characters; no static data table lists them yet.</param>
public sealed record EvidenceRequest([property: System.ComponentModel.DataAnnotations.MaxLength(20)] string EvidenceType, bool Mandatory);

public sealed record EvidenceReceivedRequest(Guid DocumentId);

public sealed record WaiverRequest(string Reason);

public sealed record CaseReferralRequest(string ToRole);

public sealed record CaseDecisionRequest(UnderwritingOutcome Outcome, [property: BuildingBlocks.Domain.CodeList(LifeCodeLists.UnderwritingDecisions, "code"), System.ComponentModel.DataAnnotations.MaxLength(15)] string DecisionCode,
    [property: System.ComponentModel.DataAnnotations.MaxLength(20)] string Reason, IReadOnlyList<DecisionItemRequest>? Items);

public sealed record BeneficiariesRequest(DateOnly EffectiveDate, IReadOnlyList<BeneficiaryNomination> Nominations);

public sealed record AlterationRequest([property: BuildingBlocks.Domain.CodeList(LifeCodeLists.AlterationTypes, "alteration_code")] string AlterationCode, DateOnly EffectiveDate, [property: BuildingBlocks.Domain.CodeList("commission.mst_intermediary_register", "intermediary_code")] string? IntermediaryCode);

public sealed record ReinstatementRequest(Guid? EvidenceRef);

public sealed record LoanRequest(decimal Principal, [property: BuildingBlocks.Domain.CodeList(LifeCodeLists.LoanRates, "rate_code")] string RateCode);

public sealed record RepaymentRequest(decimal Amount, Guid? PaymentRef);

public sealed record AssessmentRequest(IReadOnlyList<BenefitLineRequest> Lines);

public sealed record ClaimApprovalRequest(IReadOnlyList<PayeeInput> Payees, [property: BuildingBlocks.Domain.CodeList(LifeCodeLists.ReserveTypes, "code"), System.ComponentModel.DataAnnotations.MaxLength(15)] string ReserveType,
    [property: BuildingBlocks.Domain.CodeList(LifeCodeLists.ClaimDecisionReasons, "code"), System.ComponentModel.DataAnnotations.MaxLength(20)] string DecisionReason, string Rationale);

public sealed record ClaimDeclineRequest([property: BuildingBlocks.Domain.CodeList(LifeCodeLists.ClaimDecisionReasons, "code"), System.ComponentModel.DataAnnotations.MaxLength(20)] string DecisionReason, string Rationale);

public sealed record MemberRequest(Guid PartyId, string CategoryCode, decimal? AnnualSalary, DateOnly JoinedOn, JsonElement? Facts);

public sealed record MemberChangeRequest(string CategoryCode, decimal? AnnualSalary, JsonElement? Facts);

public sealed record MemberLeaveRequest(DateOnly LeftOn);

public sealed record SchemeTerminationRequest(DateOnly On);

/// <summary>
/// The Life module (§9): proposals and quotation, underwriting cases, policies with their benefits, beneficiaries and
/// premium schedule, lapse and reinstatement, policy loans, claims and group schemes (LIF-001 to LIF-008).
/// TODO(spec): surrender, paid-up and maturity values, loan interest and loaded premiums wait for OQ-052; automatic
/// underwriting outcomes wait for OQ-051.
/// </summary>
public sealed class LifeModule : IModule
{
    public string Name => "Life";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => LifeFunctions.All;

    /// <summary>Business commands wait for the tenant to be activated (onboarding readiness).</summary>
    public bool TransactsBusiness => true;

    /// <summary>F005: its commands create or change a customer's business, so they are checked against the request's channel.</summary>
    public bool ChannelScoped => true;

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddLifeInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        LifeStaticDataEndpoints.MapStaticData(api);
        var life = api.MapGroup("/life").WithTags(Name).ETagsFromRowVersion();
        MapLists(life);
        MapProposals(life);
        MapPolicies(life);
        MapClaims(life);
        MapSchemes(life);

        var portal = api.MapGroup("/portal/life").WithTags(Name);
        portal.MapGet("/policies", async (string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListPortalLifePolicies(after, size), ct), p => p.Id))
            .Produces<CursorPage<PortalLifePolicyView>>(StatusCodes.Status200OK)
            .WithName("PortalLifeListPolicies")
            .WithSummary("The member's Life policies (policyholder or insured life) or the broker's (its codes and its sub-brokers'), by the caller's link only (BR-091)")
            .RequirePermission(LifePermissions.PolicyRead).ForPortal(BuildingBlocks.Application.Context.ExternalSubject.Party,
                BuildingBlocks.Application.Context.ExternalSubject.Intermediary);
        portal.MapGet("/policies/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetPortalLifePolicy(id), ct)).ToHttp(Results.Ok))
            .Produces<PortalLifePolicyView>(StatusCodes.Status200OK)
            .WithName("PortalLifeGetPolicy").WithSummary("A Life policy of the member (policyholder or insured life) or broker (external-user access)")
            .RequirePermission(LifePermissions.PolicyRead).ForPortal(BuildingBlocks.Application.Context.ExternalSubject.Party,
                BuildingBlocks.Application.Context.ExternalSubject.Intermediary);
        portal.MapGet("/claims", async (string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListPortalLifeClaims(after, size), ct), c => c.Id))
            .Produces<CursorPage<PortalLifeClaimView>>(StatusCodes.Status200OK)
            .WithName("PortalLifeListClaims")
            .WithSummary("The member's Life claims (claimant, policyholder or nominated beneficiary) or the broker's (its policies)")
            .RequirePermission(LifePermissions.ClaimRead).ForPortal(BuildingBlocks.Application.Context.ExternalSubject.Party,
                BuildingBlocks.Application.Context.ExternalSubject.Intermediary);
        portal.MapGet("/claims/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetPortalLifeClaim(id), ct)).ToHttp(Results.Ok))
            .Produces<PortalLifeClaimView>(StatusCodes.Status200OK)
            .WithName("PortalLifeGetClaim").WithSummary("A Life claim of the member or broker, without its assessment, reserve or decision reasons (external-user access)")
            .RequirePermission(LifePermissions.ClaimRead).ForPortal(BuildingBlocks.Application.Context.ExternalSubject.Party,
                BuildingBlocks.Application.Context.ExternalSubject.Intermediary);
    }

    private static void MapProposals(RouteGroupBuilder life)
    {
        life.MapPost("/proposals", async (CaptureProposal r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/life/proposals/{v.Id}", v)))
            .Produces<ProposalView>(StatusCodes.Status201Created)
            .WithName("LifeCaptureProposal").WithSummary("Capture a proposal on a Life product version on sale (LIF-001)")
            .WithEventualEffects("rate it with POST /api/v1/rating/calculations and evaluate its eligibility rule set (the product version's) with "
                + "POST /api/v1/rules/decisions, each with subjectType LIFE_PROPOSAL; the proposal's quotedPremium and eligibilityOutcome appear once Life "
                + "handles rating.PremiumCalculated and rules.RuleDecisionRecorded.")
            .RequirePermission(LifePermissions.ProposalCreate).RequireIdempotencyKey();
        life.MapGet("/proposals/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetLifeProposal(id), ct)).ToHttp(Results.Ok))
            .Produces<ProposalView>(StatusCodes.Status200OK)
            .WithName("LifeGetProposal").WithSummary("Get a proposal").RequirePermission(LifePermissions.ProposalRead);
        life.MapPost("/proposals/{id:guid}/submit", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new SubmitLifeProposal(id), ct)).ToHttp(Results.Ok))
            .Produces<ProposalView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeSubmitProposal").WithSummary("Submit a quoted, eligible proposal; its content is frozen from then (LIF-001)")
            .WithEventualEffects("the underwriting case opens (GET /api/v1/life/proposals/{id}/underwriting-case) and the proposal then reads InUnderwriting; "
                + "evaluate the underwriting rule set with POST /api/v1/rules/decisions (subjectType LIFE_UNDERWRITING_CASE), and the case's ruleOutcome appears.")
            .RequirePermission(LifePermissions.ProposalUpdate);
        life.MapPost("/proposals/{id:guid}/withdraw", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new WithdrawLifeProposal(id), ct)).ToHttp(Results.Ok))
            .Produces<ProposalView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeWithdrawProposal").WithSummary("Withdraw a quoted or submitted proposal").RequirePermission(LifePermissions.ProposalUpdate);
        life.MapGet("/proposals/{id:guid}/underwriting-case", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetProposalCase(id), ct)).ToHttp(Results.Ok))
            .Produces<CaseView>(StatusCodes.Status200OK)
            .WithName("LifeGetProposalCase").WithSummary("Get the proposal's underwriting case").RequirePermission(LifePermissions.UnderwritingRead);

        life.MapGet("/underwriting-cases/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetUnderwritingCase(id), ct)).ToHttp(Results.Ok))
            .Produces<CaseView>(StatusCodes.Status200OK)
            .WithName("LifeGetUnderwritingCase").WithSummary("Get an underwriting case").RequirePermission(LifePermissions.UnderwritingRead);
        life.MapPost("/underwriting-cases/{id:guid}/evidence", async (Guid id, EvidenceRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RequestEvidence(id, r.EvidenceType, r.Mandatory), ct)).ToHttp(Results.Ok))
            .Produces<CaseView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeRequestEvidence").WithSummary("Request evidence; the case waits for it").RequirePermission(LifePermissions.UnderwritingUpdate);
        life.MapPost("/underwriting-cases/{id:guid}/evidence/{requirementId:guid}/received", async (Guid id, Guid requirementId, EvidenceReceivedRequest r, IDispatcher d,
                CancellationToken ct) => (await d.Send(new RecordEvidence(id, requirementId, r.DocumentId), ct)).ToHttp(Results.Ok))
            .Produces<CaseView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeRecordEvidence").WithSummary("Record evidence received").RequirePermission(LifePermissions.UnderwritingUpdate);
        life.MapPost("/underwriting-cases/{id:guid}/evidence/{requirementId:guid}/waive", async (Guid id, Guid requirementId, WaiverRequest r, IDispatcher d,
                CancellationToken ct) => (await d.Send(new WaiveEvidence(id, requirementId, r.Reason), ct)).ToHttp(Results.Ok))
            .Produces<CaseView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeWaiveEvidence").WithSummary("Waive evidence, by someone with that authority").RequirePermission(LifePermissions.UnderwritingWaive);
        foreach (var (route, action) in new[] { ("start-assessment", CaseAction.StartAssessment), ("answer-referral", CaseAction.AnswerReferral) })
        {
            life.MapPost($"/underwriting-cases/{{id:guid}}/{route}", async (Guid id, IDispatcher d, CancellationToken ct) =>
                    (await d.Send(new ChangeCase(id, action), ct)).ToHttp(Results.Ok))
                .Produces<CaseView>(StatusCodes.Status200OK)
                .TakesIfMatch()
                .WithName($"LifeCase{action}").WithSummary(action == CaseAction.StartAssessment ? "Start assessment when no evidence is needed" : "Return a referred case to assessment")
                .RequirePermission(LifePermissions.UnderwritingUpdate);
        }

        life.MapPost("/underwriting-cases/{id:guid}/refer", async (Guid id, CaseReferralRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ReferUnderwritingCase(id, r.ToRole), ct)).ToHttp(Results.Ok))
            .Produces<CaseView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeReferCase").WithSummary("Refer the case").RequirePermission(LifePermissions.UnderwritingUpdate);
        life.MapPost("/underwriting-cases/{id:guid}/decision", async (Guid id, CaseDecisionRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new DecideUnderwritingCase(id, r.Outcome, r.DecisionCode, r.Reason, r.Items), ct)).ToHttp(Results.Ok))
            .Produces<CaseView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeDecideCase").WithSummary("Propose the decision and terms; a second person approves them in Workflow within authority (SRS-002)")
            .WithEventualEffects("the Workflow approval appears (approvalId on the case); once it is granted the case is decided and the proposal reads "
                + "Accepted, Declined or Postponed.")
            .RequirePermission(LifePermissions.UnderwritingDecide);
    }

    private static void MapPolicies(RouteGroupBuilder life)
    {
        life.MapPost("/migration/claims", async (MigrateLifeClaims r, IDispatcher d, CancellationToken ct) => (await d.Send(r, ct)).ToHttp(Results.Ok))
            .Produces<LifeMigrationResult>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeMigrateClaims").WithSummary("Bring claims open in a source system, all or nothing, against the file's control totals; reserves are carried without posting (B-013)")
            .RequirePermission(LifePermissions.PolicyMigrate).RequireIdempotencyKey();
        life.MapPost("/migration/policies", async (MigrateLifePolicies r, IDispatcher d, CancellationToken ct) => (await d.Send(r, ct)).ToHttp(Results.Ok))
            .Produces<LifeMigrationResult>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeMigratePolicies").WithSummary("Bring in-force policies from a source system, all or nothing, against the file's control totals; every bad line is named (OQ-158)")
            .RequirePermission(LifePermissions.PolicyMigrate).RequireIdempotencyKey();
        life.MapPost("/policies", async (IssueLifePolicy r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/life/policies/{v.Id}", v)))
            .Produces<PolicyView>(StatusCodes.Status201Created)
            .WithName("LifeIssuePolicy").WithSummary("Issue a policy from an accepted proposal, on its product and rating versions (LIF-003)")
            .WithEventualEffects("the proposal reads Converted once the policy's issue event (life.LifePolicyIssued) is handled; its policyId names the policy "
                + "from the issue (BR-086).")
            .RequirePermission(LifePermissions.PolicyCreate).RequireIdempotencyKey();
        life.MapGet("/policies/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetLifePolicy(id), ct)).ToHttp(Results.Ok))
            .Produces<PolicyView>(StatusCodes.Status200OK)
            .WithName("LifeGetPolicy").WithSummary("Get a policy").RequirePermission(LifePermissions.PolicyRead);
        life.MapPost("/policies/{id:guid}/beneficiaries", async (Guid id, BeneficiariesRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ChangeBeneficiaries(id, r.EffectiveDate, r.Nominations), ct)).ToHttp(Results.Ok))
            .Produces<PolicyView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeChangeBeneficiaries").WithSummary("Change beneficiaries from a date; shares total 100%").RequirePermission(LifePermissions.PolicyUpdate);
        life.MapPost("/policies/{id:guid}/alterations", async (Guid id, AlterationRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AlterLifePolicy(id, r.AlterationCode, r.EffectiveDate, r.IntermediaryCode), ct)).ToHttp(Results.Ok))
            .Produces<PolicyView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeAlterPolicy").WithSummary("Alter the policy, checked against its state and the alteration type (LIF-004)").RequirePermission(LifePermissions.PolicyUpdate);
        life.MapPost("/policies/{id:guid}/reinstate", async (Guid id, ReinstatementRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ReinstateLifePolicy(id, r.EvidenceRef), ct)).ToHttp(Results.Ok))
            .Produces<PolicyView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeReinstatePolicy").WithSummary("Reinstate a lapsed policy within the product's window, with evidence where required (LIF-005)")
            .RequirePermission(LifePermissions.PolicyUpdate);
        foreach (var (route, action) in new[] { ("surrender", PolicyValueAction.Surrender), ("paid-up", PolicyValueAction.MakePaidUp), ("mature", PolicyValueAction.Mature) })
        {
            life.MapPost($"/policies/{{id:guid}}/{route}", async (Guid id, IDispatcher d, CancellationToken ct) =>
                    (await d.Send(new RequestPolicyValue(id, action), ct)).ToHttp(Results.Ok))
                .Produces<PolicyView>(StatusCodes.Status200OK)
                .TakesIfMatch()
                .WithName($"LifePolicy{action}").WithSummary($"{action}: refused until actuarial defines the value calculation (OQ-052)")
                .RequirePermission(LifePermissions.PolicyUpdate);
        }

        life.MapPost("/policies/{id:guid}/loans", async (Guid id, LoanRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new IssuePolicyLoan(id, r.Principal, r.RateCode), ct)).ToHttp(v => Results.Created($"/api/v1/life/loans/{v.Id}", v)))
            .Produces<LoanView>(StatusCodes.Status201Created)
            .WithName("LifeIssueLoan").WithSummary("Issue a policy loan within the product's share of the cash value (LIF-007)")
            .RequirePermission(LifePermissions.LoanCreate).RequireIdempotencyKey();
        life.MapGet("/loans/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetPolicyLoan(id), ct)).ToHttp(Results.Ok))
            .Produces<LoanView>(StatusCodes.Status200OK)
            .WithName("LifeGetLoan").WithSummary("Get a policy loan").RequirePermission(LifePermissions.LoanRead);
        life.MapPost("/loans/{id:guid}/repayments", async (Guid id, RepaymentRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RepayPolicyLoan(id, r.Amount, r.PaymentRef), ct)).ToHttp(Results.Ok))
            .Produces<LoanView>(StatusCodes.Status200OK)
            .WithName("LifeRepayLoan").WithSummary("Record a loan repayment").RequirePermission(LifePermissions.LoanUpdate).RequireIdempotencyKey();
    }

    private static void MapClaims(RouteGroupBuilder life)
    {
        life.MapPost("/claims", async (NotifyLifeClaim r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/life/claims/{v.Id}", v)))
            .Produces<LifeClaimView>(StatusCodes.Status201Created)
            .WithName("LifeNotifyClaim").WithSummary("Notify a claim on an insured life of a policy").RequirePermission(LifePermissions.ClaimCreate).RequireIdempotencyKey();
        life.MapGet("/claims/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetLifeClaim(id), ct)).ToHttp(Results.Ok))
            .Produces<LifeClaimView>(StatusCodes.Status200OK)
            .WithName("LifeGetClaim").WithSummary("Get a claim").RequirePermission(LifePermissions.ClaimRead);
        life.MapPost("/claims/{id:guid}/register", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new RegisterLifeClaim(id), ct)).ToHttp(Results.Ok))
            .Produces<LifeClaimView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeRegisterClaim").WithSummary("Register the claim: policy status, insured life, benefit, exclusions and claimant are checked (LIF-008)")
            .RequirePermission(LifePermissions.ClaimUpdate);
        life.MapPost("/claims/{id:guid}/assessment", async (Guid id, AssessmentRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AssessLifeClaim(id, r.Lines), ct)).ToHttp(Results.Ok))
            .Produces<LifeClaimView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeAssessClaim").WithSummary("Assess the benefits claimed").RequirePermission(LifePermissions.ClaimUpdate);
        life.MapPost("/claims/{id:guid}/approval", async (Guid id, ClaimApprovalRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ApproveLifeClaim(id, r.Payees, r.ReserveType, r.DecisionReason, r.Rationale), ct)).ToHttp(Results.Ok))
            .Produces<LifeClaimView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeApproveClaim").WithSummary("Propose approval and payees; a second person approves in Workflow within authority (SRS-002, CLM-003)")
            .RequirePermission(LifePermissions.ClaimDecide);
        life.MapPost("/claims/{id:guid}/decline", async (Guid id, ClaimDeclineRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new DeclineLifeClaim(id, r.DecisionReason, r.Rationale), ct)).ToHttp(Results.Ok))
            .Produces<LifeClaimView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeDeclineClaim").WithSummary("Decline the claim with its reason and rationale (CLM-003)").RequirePermission(LifePermissions.ClaimDecide);
        life.MapPost("/claims/{id:guid}/close", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CloseLifeClaim(id), ct)).ToHttp(Results.Ok))
            .Produces<LifeClaimView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeCloseClaim").WithSummary("Close a settled or declined claim").RequirePermission(LifePermissions.ClaimUpdate);
    }

    private static void MapSchemes(RouteGroupBuilder life)
    {
        life.MapPost("/group-schemes", async (SetUpGroupScheme r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(v => Results.Created($"/api/v1/life/group-schemes/{v.Id}", v)))
            .Produces<SchemeView>(StatusCodes.Status201Created)
            .WithName("LifeSetUpScheme").WithSummary("Set up a group scheme on a Life product").RequirePermission(LifePermissions.SchemeCreate).RequireIdempotencyKey();
        life.MapGet("/group-schemes/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetGroupScheme(id), ct)).ToHttp(Results.Ok))
            .Produces<SchemeView>(StatusCodes.Status200OK)
            .WithName("LifeGetScheme").WithSummary("Get a group scheme").RequirePermission(LifePermissions.SchemeRead);
        life.MapPost("/group-schemes/{id:guid}/members", async (Guid id, MemberRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new EnrolGroupMember(id, r.PartyId, r.CategoryCode, r.AnnualSalary, r.JoinedOn, r.Facts), ct)).ToHttp(Results.Ok))
            .Produces<SchemeView>(StatusCodes.Status200OK)
            .WithName("LifeEnrolMember").WithSummary("Enrol a member in a category; cover above the free cover limit needs evidence")
            .RequirePermission(LifePermissions.SchemeUpdate).RequireIdempotencyKey();
        life.MapPut("/group-schemes/{id:guid}/members/{memberId:guid}", async (Guid id, Guid memberId, MemberChangeRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ChangeGroupMember(id, memberId, r.CategoryCode, r.AnnualSalary, r.Facts), ct)).ToHttp(Results.Ok))
            .Produces<SchemeView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeChangeMember").WithSummary("Change a member's category or salary").RequirePermission(LifePermissions.SchemeUpdate);
        life.MapPost("/group-schemes/{id:guid}/members/{memberId:guid}/evidence-accepted", async (Guid id, Guid memberId, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AcceptMemberEvidence(id, memberId), ct)).ToHttp(Results.Ok))
            .Produces<SchemeView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeAcceptMemberEvidence").WithSummary("Accept a member's underwriting evidence").RequirePermission(LifePermissions.UnderwritingDecide);
        life.MapPost("/group-schemes/{id:guid}/members/{memberId:guid}/leave", async (Guid id, Guid memberId, MemberLeaveRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RemoveGroupMember(id, memberId, r.LeftOn), ct)).ToHttp(Results.Ok))
            .Produces<SchemeView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeRemoveMember").WithSummary("Remove a member from a date").RequirePermission(LifePermissions.SchemeUpdate);
        life.MapPost("/group-schemes/{id:guid}/renew", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new RenewGroupScheme(id), ct)).ToHttp(Results.Ok))
            .Produces<SchemeView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeRenewScheme").WithSummary("Renew the scheme").RequirePermission(LifePermissions.SchemeUpdate);
        life.MapPost("/group-schemes/{id:guid}/terminate", async (Guid id, SchemeTerminationRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new TerminateGroupScheme(id, r.On), ct)).ToHttp(Results.Ok))
            .Produces<SchemeView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("LifeTerminateScheme").WithSummary("Terminate the scheme; its members leave").RequirePermission(LifePermissions.SchemeUpdate);
    }

    /// <summary>GAP-040: Life's lists, by party, number and status, with cursor paging.</summary>
    private static void MapLists(RouteGroupBuilder life)
    {
        life.MapGet("/proposals", async (Guid? applicantPartyId, string? proposalNumber, ProposalStatus? status, string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListLifeProposals(applicantPartyId, proposalNumber, status, after, size), ct), p => p.Id))
            .Produces<CursorPage<LifeProposalSummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeListProposals").WithSummary("List proposals, by applicant, number or status (GAP-040)").RequirePermission(LifePermissions.ProposalRead);
        life.MapGet("/policies", async (Guid? policyholderPartyId, string? policyNumber, Domain.Policies.LifePolicyStatus? status, Guid? proposalId, string? cursor, int? limit,
                IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListLifePolicies(policyholderPartyId, policyNumber, status, after, size, proposalId), ct), p => p.Id))
            .Produces<CursorPage<LifePolicySummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeListPolicies").WithSummary("List policies, by policyholder, number, status or the proposal issued from (GAP-040, BR-075)")
            .RequirePermission(LifePermissions.PolicyRead);
        life.MapGet("/loans", async (Guid? policyId, Domain.Policies.LoanStatus? status, string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListPolicyLoans(policyId, status, after, size), ct), l => l.Id))
            .Produces<CursorPage<LifeLoanSummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeListLoans").WithSummary("List policy loans, by policy or status, in their policies' currency (BR-062, BR-063)")
            .RequirePermission(LifePermissions.LoanRead);
        life.MapGet("/underwriting-cases", async (CaseStatus? status, Guid? underwriterId, bool? decisionPending, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListUnderwritingCases(status, underwriterId, decisionPending, after, size), ct), c => c.Id))
            .Produces<CursorPage<UnderwritingCaseSummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeListUnderwritingCases")
            .WithSummary("List underwriting cases, by status, the underwriter assigned or whether a decision waits for a second person (BR-074)")
            .RequirePermission(LifePermissions.UnderwritingRead);
        life.MapGet("/claims", async (Guid? policyId, Guid? claimantPartyId, string? claimNumber, LifeClaimStatus? status, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListLifeClaims(policyId, claimantPartyId, claimNumber, status, after, size), ct), c => c.Id))
            .Produces<CursorPage<LifeClaimSummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeListClaims").WithSummary("List claims, by policy, claimant, number or status (GAP-040)").RequirePermission(LifePermissions.ClaimRead);
        life.MapGet("/group-schemes", async (Guid? employerPartyId, string? schemeNumber, Domain.Groups.SchemeStatus? status, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListGroupSchemes(employerPartyId, schemeNumber, status, after, size), ct), s => s.Id))
            .Produces<CursorPage<GroupSchemeSummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeListGroupSchemes").WithSummary("List group schemes, by employer, number or status (GAP-040)").RequirePermission(LifePermissions.SchemeRead);
        life.MapGet("/group-members", async (Guid? schemeId,
                [System.ComponentModel.Description("NOT_REQUIRED, REQUIRED (cover above the free cover limit waiting for evidence) or ACCEPTED")] string? evidenceStatus,
                [System.ComponentModel.Description("true: members who have not left; false: those who have")] bool? current, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListGroupMembers(schemeId, evidenceStatus, current, after, size), ct), m => m.Id))
            .Produces<CursorPage<GroupMemberSummary>>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("LifeListGroupMembers")
            .WithSummary("List group members across schemes, by scheme, evidence status or whether current, on schemes in the caller's scope (DE-054)")
            .WithDescription("evidenceStatus=REQUIRED&current=true lists the members whose cover waits for evidence. The salary is not listed; the scheme has it.")
            .RequirePermission(LifePermissions.SchemeRead);
    }

    private static async Task<IResult> Page<T>(string? cursor, int? limit, Func<Guid?, int, Task<BuildingBlocks.Domain.Result<IReadOnlyList<T>>>> query, Func<T, Guid> id)
    {
        if (!Cursor.TryDecode(cursor, out var after))
        {
            return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
        }

        var size = Cursor.ClampLimit(limit);
        return (await query(after, size)).ToHttp(items => Results.Ok(new CursorPage<T>(items, items.Count == size ? Cursor.Encode(id(items[^1])) : null)));
    }
}
