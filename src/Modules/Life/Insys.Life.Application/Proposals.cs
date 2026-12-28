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
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.Distribution.Contracts;
using Insys.Life.Domain;
using Insys.Life.Domain.Proposals;
using Insys.Party.Contracts;
using Insys.ProductFactory.Contracts;
using Insys.Tenancy.Contracts;

namespace Insys.Life.Application;

/// <summary>An insured life: the party (whose date of birth gives the age next birthday at inception), role and smoker status.</summary>
public sealed record InsuredLifeInput(Guid PartyId, string LifeRole, string SmokerStatus, [property: CodeList("life.ref_occupation_classes", "occupation_code")] string? OccupationCode);

public sealed record DisclosureInput(Guid InsuredPartyId, [property: CodeList("rules.cfg_question_bank_and_questionnaires", "question_code")] string QuestionCode, int QuestionVersion, JsonElement Answer);

/// <summary>Command CaptureProposal (LIF-001): a Life product version on sale, the insured lives, covers, disclosures and nominations.</summary>
/// <param name="ChannelCode">
/// Where the tenant has channels, the request's own channel (its client's, F005 §1) is recorded instead; this is kept for
/// tenants without channels.
/// </param>
/// <param name="OrgNodeCode">
/// The organisation node (normally a branch) that owns the proposal and the policy and claims that follow from it (F103).
/// When omitted: the caller's one node, else the tenant's root legal entity.
/// </param>
public sealed record CaptureProposal([property: CodeList("product.cfg_product_definitions_and_versions", "code")] string ProductCode, int? ProductVersion, Guid ApplicantPartyId, [property: CodeList("commission.mst_intermediary_register", "intermediary_code")] string? IntermediaryCode, string ChannelCode, string Currency,
    DateOnly InceptionDate, [property: BuildingBlocks.Domain.CodeList(LifeCodeLists.Frequencies, "code")] string Frequency, [property: BuildingBlocks.Domain.CodeList(LifeCodeLists.CollectionMethods, "method_code")] string CollectionMethod, Guid? PayerPartyId, IReadOnlyList<InsuredLifeInput> Lives, IReadOnlyList<CoverRequest> Covers,
    IReadOnlyList<DisclosureInput>? Disclosures, IReadOnlyList<BeneficiaryNomination>? Nominations, [property: CodeList("tenant.mst_organisation_structure", "node_code")] string? OrgNodeCode = null) : ICommand<ProposalView>;

public sealed record SubmitLifeProposal(Guid ProposalId) : ICommand<ProposalView>;

public sealed record WithdrawLifeProposal(Guid ProposalId) : ICommand<ProposalView>;

public sealed record GetLifeProposal(Guid ProposalId) : IQuery<ProposalView>;

public sealed class CaptureProposalValidator : AbstractValidator<CaptureProposal>
{
    public CaptureProposalValidator()
    {
        RuleFor(c => c.ProductCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.ApplicantPartyId).NotEmpty();
        RuleFor(c => c.IntermediaryCode).MaximumLength(15);
        RuleFor(c => c.ChannelCode).NotEmpty().MaximumLength(12);
        RuleFor(c => c.Currency).Length(3);
        RuleFor(c => c.Frequency).NotEmpty().MaximumLength(10);
        RuleFor(c => c.CollectionMethod).NotEmpty().MaximumLength(15);
        RuleFor(c => c.Lives).NotEmpty();
        RuleForEach(c => c.Lives).ChildRules(l =>
        {
            l.RuleFor(x => x.PartyId).NotEmpty();
            l.RuleFor(x => x.LifeRole).NotEmpty().MaximumLength(10);
            l.RuleFor(x => x.SmokerStatus).NotEmpty().MaximumLength(10);
            l.RuleFor(x => x.OccupationCode).MaximumLength(10);
        });
        RuleFor(c => c.Covers).NotEmpty();
        RuleForEach(c => c.Covers).ChildRules(c =>
        {
            c.RuleFor(x => x.BenefitCode).NotEmpty().MaximumLength(20);
            c.RuleFor(x => x.SumAssured).GreaterThan(0).PrecisionScale(18, 2, true);
            c.RuleFor(x => x.TermYears).InclusiveBetween(1, 100);
        });
        RuleForEach(c => c.Disclosures).ChildRules(d => d.RuleFor(x => x.QuestionCode).NotEmpty().MaximumLength(20));
        RuleForEach(c => c.Nominations).ChildRules(n =>
        {
            n.RuleFor(x => x.PartyId).NotEmpty();
            n.RuleFor(x => x.RelationshipCode).NotEmpty().MaximumLength(15);
            n.RuleFor(x => x.SharePct).PrecisionScale(5, 2, true);
        });
    }
}

internal sealed class CaptureProposalHandler(ILifeRepository life, ILifeCodes codes, ISellableProducts products, IPersonFacts persons, IIntermediaries intermediaries,
    Party.Contracts.IDueDiligenceStatus dueDiligence, ITenantContext tenant, IBusinessDate businessDate, IAuditTrail audit, IExecutionContext execution,
    IOrganisationStructure organisation)
    : ICommandHandler<CaptureProposal, ProposalView>
{
    public async Task<Result<ProposalView>> Handle(CaptureProposal command, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var product = await Products.Sellable(products, tenantId, command.ProductCode, command.ProductVersion, businessDate.Today, cancellationToken);
        if (product.IsFailure)
        {
            return product.Error;
        }

        // §5: a quote is allowed by default; a tenant may gate it (party.cfg_due_diligence_gates).
        var cleared = await dueDiligence.ClearedFor(tenantId, command.ApplicantPartyId, Party.Contracts.DueDiligenceSteps.Quote, "LIFE", cancellationToken);
        if (!cleared.Cleared)
        {
            return DueDiligenceRefusal.For(cleared.Outstanding, false);
        }

        // F103 (addenda/access-scopes.md §2): the owning node, in the structure and, with the product, in the caller's scope.
        var nodes = await organisation.Nodes(tenantId, businessDate.Today, cancellationToken);
        var node = execution.PlaceNew(product.Value.ProductCode, command.OrgNodeCode, nodes.Select(n => n.NodeCode).ToList(), OrganisationNodes.Root(nodes));
        if (node.IsFailure)
        {
            return node.Error;
        }

        // DST-001: a proposal through an intermediary needs one that may sell the product.
        if (command.IntermediaryCode is { Length: > 0 } intermediary
            && await intermediaries.CanSell(tenantId, intermediary, product.Value.ProductCode, IntermediaryTransactions.NewBusiness, businessDate.Today, cancellationToken)
                is { } refusal)
        {
            return Error.Validation(refusal.Code, refusal.Message);
        }

        var lives = new List<InsuredLifeRequest>();
        foreach (var life in command.Lives)
        {
            if (await persons.BirthDate(tenantId, life.PartyId, cancellationToken) is not { } birthDate)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, $"Party {life.PartyId} is not a person with a date of birth.");
            }

            lives.Add(new InsuredLifeRequest(life.PartyId, life.LifeRole, Ages.NextBirthday(birthDate, command.InceptionDate), life.SmokerStatus, life.OccupationCode));
        }

        var nominations = command.Nominations ?? [];
        foreach (var relationship in nominations.Select(n => n.RelationshipCode).Distinct())
        {
            if (!await codes.Exists(LifeCode.BeneficiaryRelationship, relationship, businessDate.Today, cancellationToken))
            {
                return Error.Validation(LifeErrorCodes.CodeNotInForce, $"{relationship} is not a beneficiary relationship in force.");
            }
        }

        var disclosures = (command.Disclosures ?? []).Select(d => new DisclosureRequest(d.InsuredPartyId, d.QuestionCode, d.QuestionVersion, d.Answer.GetRawText())).ToList();
        var id = Guid.CreateVersion7();
        var proposal = LifeProposal.CaptureProposal(id, Numbers.Of("LP", id, 15), product.Value, command.ApplicantPartyId, command.IntermediaryCode, execution.ChannelCode ?? command.ChannelCode,
            command.Currency, command.InceptionDate, new ProposalBilling(command.PayerPartyId ?? command.ApplicantPartyId, command.Frequency, command.CollectionMethod),
            lives, command.Covers, disclosures, nominations, await codes.NominationRule(product.Value.ProductCode, businessDate.Today, cancellationToken));
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        proposal.Value.PlaceAt(node.Value);
        life.Add(proposal.Value);
        audit.Record(new AuditEntry("LIFE", "CaptureProposal", nameof(LifeProposal), id.ToString()));
        return ProposalView.From(proposal.Value);
    }
}

internal sealed class SubmitLifeProposalHandler(ILifeRepository life, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<SubmitLifeProposal, ProposalView>
{
    public async Task<Result<ProposalView>> Handle(SubmitLifeProposal command, CancellationToken cancellationToken)
    {
        if (await life.Proposal(command.ProposalId, cancellationToken) is not { } proposal)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The proposal was not found.");
        }

        if (proposal.Status != ProposalStatus.Quoted)
        {
            return proposal.Status is ProposalStatus.Submitted or ProposalStatus.InUnderwriting
                ? ProposalView.From(proposal)
                : Error.Conflict(ErrorCodes.InvalidStateTransition, $"Proposal {proposal.ProposalNumber} is {proposal.Status}; it is submitted once quoted.");
        }

        audit.Record(new AuditEntry("LIFE", "SubmitProposal", nameof(LifeProposal), proposal.Id.ToString()));
        var result = proposal.SubmitProposal(clock.UtcNow, StaffSubmitter.Of(execution));
        return result.IsFailure ? result.Error : ProposalView.From(proposal);
    }
}

internal sealed class WithdrawLifeProposalHandler(ILifeRepository life, IClock clock, IAuditTrail audit) : ICommandHandler<WithdrawLifeProposal, ProposalView>
{
    public async Task<Result<ProposalView>> Handle(WithdrawLifeProposal command, CancellationToken cancellationToken)
    {
        if (await life.Proposal(command.ProposalId, cancellationToken) is not { } proposal)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The proposal was not found.");
        }

        audit.Record(new AuditEntry("LIFE", "WithdrawProposal", nameof(LifeProposal), proposal.Id.ToString()));
        var result = proposal.WithdrawProposal(clock.UtcNow);
        return result.IsFailure ? result.Error : ProposalView.From(proposal);
    }
}

internal sealed class GetLifeProposalHandler(ILifeRepository life) : IQueryHandler<GetLifeProposal, ProposalView>
{
    public async Task<Result<ProposalView>> Handle(GetLifeProposal query, CancellationToken cancellationToken) =>
        await life.Proposal(query.ProposalId, cancellationToken) is { } proposal
            ? ProposalView.From(proposal) with { PolicyId = await life.PolicyIdForProposal(proposal.Id, cancellationToken) }
            : Error.NotFound(ErrorCodes.NotFound, "The proposal was not found.");
}

/// <summary>DE-045: the staff user submitting a proposal, who issues its policy once accepted; null for a portal user, a service or the platform.</summary>
internal static class StaffSubmitter
{
    public static Guid? Of(IExecutionContext execution) =>
        execution.ActorType == ActorType.User && execution.External is null && Guid.TryParse(execution.ActorId, out var id) ? id : null;
}
