/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Rules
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
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Rules.Domain.Decisions;

namespace Insys.Rules.Application;

/// <summary>Reads the rules in force for a rule set from the Rules module's static data.</summary>
public interface IRuleSetReader
{
    Task<Result<RuleSetDefinition>> Read(RuleSetKind kind, string code, DateOnly day, CancellationToken cancellationToken);
}

public interface IRuleDecisionRepository
{
    void Add(RuleDecision decision);
}

/// <param name="SubjectType">What the rules decided on: the values INSYS's own modules send are listed (BR-025).</param>
/// <param name="Outcome">The decision: an eligibility rule set's ELIGIBLE, REFER or INELIGIBLE, an underwriting one's ACCEPT, REFER or DECLINE (BR-025).</param>
public sealed record RuleDecisionView(Guid Id, string RulesetCode, int RulesetVersion,
    [property: BuildingBlocks.Domain.KnownValues("LIFE_PROPOSAL", "LIFE_UNDERWRITING_CASE")] string SubjectType, Guid SubjectId, JsonElement Inputs,
    [property: BuildingBlocks.Domain.KnownValues("ELIGIBLE", "REFER", "INELIGIBLE", "ACCEPT", "DECLINE")] string Outcome,
    IReadOnlyList<string> FiredRules, DateTimeOffset EvaluatedAt);

public interface IRuleDecisionQueries
{
    Task<RuleDecisionView?> Get(Guid id, CancellationToken cancellationToken);

    /// <summary>A subject's decisions, newest first, those before <paramref name="beforeId"/> when it is given (BR-025).</summary>
    Task<IReadOnlyList<RuleDecisionView>> ForSubject(string subjectType, Guid subjectId, Guid? beforeId, int limit, CancellationToken cancellationToken);
}

/// <param name="Code">The ruleset_code for eligibility, or the product code for underwriting.</param>
/// <param name="Inputs">A JSON object of named values; names are the variables the conditions read.</param>
public sealed record EvaluateRuleSet(RuleSetKind Kind, string Code, string SubjectType, Guid SubjectId, JsonElement Inputs) : ICommand<RuleDecisionView>;

public sealed record GetRuleDecision(Guid Id) : IQuery<RuleDecisionView>;

public sealed record ListRuleDecisions(string SubjectType, Guid SubjectId, Guid? BeforeId, int Limit) : IQuery<IReadOnlyList<RuleDecisionView>>;

public sealed class EvaluateRuleSetValidator : AbstractValidator<EvaluateRuleSet>
{
    public EvaluateRuleSetValidator()
    {
        RuleFor(c => c.Code).NotEmpty().MaximumLength(15);
        RuleFor(c => c.SubjectType).NotEmpty().MaximumLength(30);
        RuleFor(c => c.SubjectId).NotEmpty();
        RuleFor(c => c.Inputs.ValueKind).Equal(JsonValueKind.Object).WithMessage("Inputs must be a JSON object.");
    }
}

/// <summary>
/// A rule set evaluated on the inputs its caller gives. Audited (IAM-006): an underwriter who evaluates the rules may also decide the case (role templates, A),
/// so who evaluated what, and the outcome, is on the audit trail. The inputs stay on the decision, not in the audit entry: they can be medical facts.
/// </summary>
internal sealed class EvaluateRuleSetHandler(IRuleSetReader reader, IRuleDecisionRepository decisions, IBusinessDate businessDate, IClock clock, IAuditTrail audit) : ICommandHandler<EvaluateRuleSet, RuleDecisionView>
{
    public async Task<Result<RuleDecisionView>> Handle(EvaluateRuleSet command, CancellationToken cancellationToken)
    {
        var ruleSet = await reader.Read(command.Kind, command.Code, businessDate.Today, cancellationToken);
        if (ruleSet.IsFailure)
        {
            return ruleSet.Error;
        }

        var inputs = command.Inputs.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone(), StringComparer.Ordinal);
        var json = command.Inputs.GetRawText();
        var decision = RuleDecision.EvaluateRuleSet(Guid.CreateVersion7(), ruleSet.Value, command.SubjectType, command.SubjectId, json, inputs, clock.UtcNow);
        if (decision.IsFailure)
        {
            return decision.Error;
        }

        decisions.Add(decision.Value);
        audit.Record(new AuditEntry("RULES", "EvaluateRuleSet", nameof(RuleDecision), decision.Value.Id.ToString(), new Dictionary<string, string?>
        {
            ["ruleset"] = $"{decision.Value.RulesetCode} v{decision.Value.RulesetVersion}", ["subjectType"] = decision.Value.SubjectType,
            ["subjectId"] = decision.Value.SubjectId.ToString(), ["outcome"] = decision.Value.Outcome,
        }));
        return RuleDecisionViews.From(decision.Value);
    }
}

internal sealed class GetRuleDecisionHandler(IRuleDecisionQueries queries) : IQueryHandler<GetRuleDecision, RuleDecisionView>
{
    public async Task<Result<RuleDecisionView>> Handle(GetRuleDecision query, CancellationToken cancellationToken) =>
        await queries.Get(query.Id, cancellationToken) is { } view ? view : Error.NotFound(ErrorCodes.NotFound, "The rule decision was not found.");
}

internal sealed class ListRuleDecisionsHandler(IRuleDecisionQueries queries) : IQueryHandler<ListRuleDecisions, IReadOnlyList<RuleDecisionView>>
{
    public async Task<Result<IReadOnlyList<RuleDecisionView>>> Handle(ListRuleDecisions query, CancellationToken cancellationToken) =>
        Result.Success(await queries.ForSubject(query.SubjectType, query.SubjectId, query.BeforeId, query.Limit, cancellationToken));
}

public static class RuleDecisionViews
{
    public static RuleDecisionView From(RuleDecision d)
    {
        using var inputs = JsonDocument.Parse(d.Inputs);
        return new RuleDecisionView(d.Id, d.RulesetCode, d.RulesetVersion, d.SubjectType, d.SubjectId, inputs.RootElement.Clone(), d.Outcome, d.FiredRules, d.EvaluatedAt);
    }
}

/// <summary>
/// A module's request to evaluate a rule set (Wave 4, a renewal review): recorded and announced as any decision is. A rule
/// set not in force parks the delivery (ADR-022) for the tenant to configure it, never dropped.
/// </summary>
public sealed class EvaluateRequestedRuleSet(IRuleSetReader reader, IRuleDecisionRepository decisions, IBusinessDate businessDate, IClock clock)
    : IIntegrationEventHandler<Contracts.RuleEvaluationRequested>
{
    public async Task Handle(Contracts.RuleEvaluationRequested requested, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var kind = requested.Kind == Contracts.RuleSetKinds.Underwriting ? RuleSetKind.Underwriting : RuleSetKind.Eligibility;
        var ruleSet = await reader.Read(kind, requested.Code, businessDate.Today, cancellationToken);
        if (ruleSet.IsFailure)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.RuleSetNotInForce, $"{requested.Kind}:{requested.Code}");
        }

        var inputs = requested.Inputs.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone(), StringComparer.Ordinal);
        var decision = RuleDecision.EvaluateRuleSet(Guid.CreateVersion7(), ruleSet.Value, requested.SubjectType, requested.SubjectId, requested.Inputs.GetRawText(), inputs,
            clock.UtcNow);
        if (decision.IsFailure)
        {
            throw new InvalidOperationException($"Rule set {requested.Kind}:{requested.Code} could not be evaluated: {decision.Error.Code}");
        }

        decisions.Add(decision.Value);
    }
}

