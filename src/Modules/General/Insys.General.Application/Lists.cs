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
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.General.Domain.Claims;
using Insys.General.Domain.Policies;
using Insys.General.Domain.Underwriting;

namespace Insys.General.Application;

/// <summary>A quote in the quote list (GAP-032); open it for its risks, coverages and referrals.</summary>
public sealed record QuoteSummary(Guid Id, string QuoteNumber, int QuoteVersion, [property: CodeList("product.cfg_product_definitions_and_versions", "code")] string ProductCode, Guid ProposerPartyId, QuoteStatus Status, DateOnly ValidUntil,
    DateOnly PeriodStart, DateOnly PeriodEnd, decimal? Premium, string Currency);

/// <summary>
/// A policy in the policy list (GAP-032). The policyholder's display name and party number come from Party (BR-139), read for the page in one call;
/// both are null for a party Party doesn't return.
/// </summary>
public sealed record PolicySummary(Guid Id, string PolicyNumber, [property: CodeList("product.cfg_product_definitions_and_versions", "code")] string ProductCode, Guid PolicyholderPartyId, PolicyStatus Status, DateOnly PeriodStart,
    DateOnly PeriodEnd, decimal AnnualPremium, string Currency, string? PolicyholderName = null, string? PolicyholderNumber = null);

/// <summary>A claim in the claim list (GAP-032). ClaimNumber is null until the claim is registered.</summary>
public sealed record ClaimSummary(Guid Id, string? ClaimNumber, Guid PolicyId, [property: CodeList(CodeLists.Coverages, "code")] string CoverageCode, DateOnly LossDate, DateTimeOffset NotifiedAt, ClaimStatus Status);

/// <summary>Query ListQuotes: by proposer or quote number (every version of it), by ID with cursor paging.</summary>
public sealed record ListQuotes(Guid? ProposerPartyId, string? QuoteNumber, Guid? AfterId, int Limit, QuoteStatus? Status = null) : IQuery<IReadOnlyList<QuoteSummary>>;

/// <summary>Query ListPolicies: by policyholder or policy number, by ID with cursor paging; RenewalOfId (DE-065) finds the policy that renewed a given one.</summary>
public sealed record ListPolicies(Guid? PolicyholderPartyId, string? PolicyNumber, Guid? AfterId, int Limit, PolicyStatus? Status = null, Guid? RenewalOfId = null)
    : IQuery<IReadOnlyList<PolicySummary>>;

/// <summary>Query ListClaims: by policy or claim number, by ID with cursor paging.</summary>
/// <param name="PartyId">Claims where the party is recorded on the claim, in any role (general.claim_party), or in <paramref name="PartyRole"/> only.</param>
/// <param name="PartyRole">With <paramref name="PartyId"/>, the role it holds on the claim (general.cfg_claim_party_roles).</param>
public sealed record ListClaims(Guid? PolicyId, string? ClaimNumber, Guid? AfterId, int Limit, Guid? PartyId = null, string? PartyRole = null, ClaimStatus? Status = null)
    : IQuery<IReadOnlyList<ClaimSummary>>;

/// <summary>
/// Query ListRiskObjects (BR-034): by type, risk zone, the policy that insures them or their owner (BR-092), by ID with
/// cursor paging. A risk object belongs to no product, so it is not scoped itself; filtered by a policy, only a policy in
/// the caller's scope.
/// </summary>
public sealed record ListRiskObjects([property: CodeList(CodeLists.RiskObjectTypes, "object_type")] string? ObjectType, [property: CodeList(CodeLists.RiskZones, "zone_code")] string? RiskZone,
    Guid? PolicyId, Guid? AfterId, int Limit, Guid? OwnerPartyId = null) : IQuery<IReadOnlyList<RiskObjectView>>;

/// <summary>Query ListProposals (BR-034): by quote or status, within the caller's scope through the proposal's quote.</summary>
public sealed record ListProposals(Guid? QuoteId, ProposalStatus? Status, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<ProposalView>>;

/// <summary>Query ListPolicyEndorsements (BR-034): a policy's endorsements; the policy must be in the caller's scope.</summary>
public sealed record ListPolicyEndorsements(Guid PolicyId, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<EndorsementView>>;

/// <summary>Query ListEndorsements (DE-035): endorsements across policies, by status or policy, on policies in the caller's scope, so a Rated endorsement waiting to be submitted is on a work list.</summary>
public sealed record ListEndorsements(Guid? PolicyId, EndorsementStatus? Status, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<EndorsementView>>;

/// <summary>Query ListRecoveries (DE-054): recoveries across claims, by status or claim, on claims in the caller's scope, so open ones are on a work list.</summary>
public sealed record ListRecoveries(Guid? ClaimId, Insys.General.Domain.Claims.RecoveryStatus? Status, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<RecoveryView>>;

/// <summary>
/// Query ListAssessments (BR-034): loss assessments by claim, status or assessor, within the caller's scope through their
/// claim; with a claim, the claim must be in scope (404 otherwise).
/// </summary>
public sealed record ListAssessments(Guid? ClaimId, AssessmentStatus? Status, Guid? AssessorPartyId, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<AssessmentView>>;

public interface IGeneralLists
{
    Task<IReadOnlyList<QuoteSummary>> Quotes(ListQuotes query, CancellationToken cancellationToken);

    Task<IReadOnlyList<PolicySummary>> Policies(ListPolicies query, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClaimSummary>> Claims(ListClaims query, CancellationToken cancellationToken);

    Task<IReadOnlyList<RiskObject>> RiskObjects(ListRiskObjects query, CancellationToken cancellationToken);

    Task<IReadOnlyList<GeneralProposal>> Proposals(ListProposals query, CancellationToken cancellationToken);

    Task<IReadOnlyList<GeneralEndorsement>> Endorsements(Guid policyId, Guid? afterId, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<GeneralEndorsement>> Endorsements(ListEndorsements query, CancellationToken cancellationToken);

    Task<IReadOnlyList<LossAssessment>> Assessments(ListAssessments query, CancellationToken cancellationToken);

    /// <summary>A claim's recoveries with their salvage, by ID after <paramref name="afterId"/> (BR-032); the caller checks the claim's scope.</summary>
    Task<IReadOnlyList<Domain.Claims.RecoveryCase>> Recoveries(Guid claimId, Guid? afterId, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<Domain.Claims.RecoveryCase>> Recoveries(ListRecoveries query, CancellationToken cancellationToken);
}

internal sealed class GeneralListHandlers(IGeneralLists lists, IGeneralRepository general, Party.Contracts.IPartyDirectory parties, ITenantContext tenant) :
    IQueryHandler<ListQuotes, IReadOnlyList<QuoteSummary>>,
    IQueryHandler<ListPolicies, IReadOnlyList<PolicySummary>>,
    IQueryHandler<ListClaims, IReadOnlyList<ClaimSummary>>,
    IQueryHandler<ListRiskObjects, IReadOnlyList<RiskObjectView>>,
    IQueryHandler<ListProposals, IReadOnlyList<ProposalView>>,
    IQueryHandler<ListPolicyEndorsements, IReadOnlyList<EndorsementView>>,
    IQueryHandler<ListEndorsements, IReadOnlyList<EndorsementView>>,
    IQueryHandler<ListRecoveries, IReadOnlyList<RecoveryView>>,
    IQueryHandler<ListAssessments, IReadOnlyList<AssessmentView>>
{
    public async Task<Result<IReadOnlyList<RiskObjectView>>> Handle(ListRiskObjects query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<RiskObjectView>>((await lists.RiskObjects(query, cancellationToken)).Select(RiskObjectView.From).ToList());

    public async Task<Result<IReadOnlyList<ProposalView>>> Handle(ListProposals query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<ProposalView>>((await lists.Proposals(query, cancellationToken)).Select(ProposalView.From).ToList());

    public async Task<Result<IReadOnlyList<EndorsementView>>> Handle(ListPolicyEndorsements query, CancellationToken cancellationToken) =>
        await general.Policy(query.PolicyId, cancellationToken) is null
            ? Error.NotFound(ErrorCodes.NotFound, "The policy was not found.")
            : Result.Success<IReadOnlyList<EndorsementView>>(
                (await lists.Endorsements(query.PolicyId, query.AfterId, query.Limit, cancellationToken)).Select(EndorsementView.From).ToList());

    public async Task<Result<IReadOnlyList<EndorsementView>>> Handle(ListEndorsements query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<EndorsementView>>((await lists.Endorsements(query, cancellationToken)).Select(EndorsementView.From).ToList());

    public async Task<Result<IReadOnlyList<RecoveryView>>> Handle(ListRecoveries query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<RecoveryView>>((await lists.Recoveries(query, cancellationToken)).Select(RecoveryView.From).ToList());

    public async Task<Result<IReadOnlyList<AssessmentView>>> Handle(ListAssessments query, CancellationToken cancellationToken) =>
        query.ClaimId is { } claim && await general.Claim(claim, cancellationToken) is null
            ? Error.NotFound(ErrorCodes.NotFound, "The claim was not found.")
            : Result.Success<IReadOnlyList<AssessmentView>>((await lists.Assessments(query, cancellationToken)).Select(AssessmentView.From).ToList());

    public async Task<Result<IReadOnlyList<QuoteSummary>>> Handle(ListQuotes query, CancellationToken cancellationToken) =>
        Result.Success(await lists.Quotes(query, cancellationToken));

    public async Task<Result<IReadOnlyList<PolicySummary>>> Handle(ListPolicies query, CancellationToken cancellationToken)
    {
        var page = await lists.Policies(query, cancellationToken);
        var labels = await parties.Labels(tenant.RequireTenantId(), page.Select(p => p.PolicyholderPartyId).ToList(), cancellationToken); // BR-139
        return Result.Success<IReadOnlyList<PolicySummary>>(page
            .Select(p => labels.TryGetValue(p.PolicyholderPartyId, out var label) ? p with { PolicyholderName = label.DisplayName, PolicyholderNumber = label.PartyNumber } : p)
            .ToList());
    }

    public async Task<Result<IReadOnlyList<ClaimSummary>>> Handle(ListClaims query, CancellationToken cancellationToken) =>
        Result.Success(await lists.Claims(query, cancellationToken));
}
