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
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.BuildingBlocks.Domain.Expressions;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Rules.Application;
using Insys.Rules.Domain.Decisions;
using Insys.Rules.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;

namespace Insys.Rules.Infrastructure.Persistence;

internal sealed class RuleDecisionRepository(RulesDbContext db) : IRuleDecisionRepository
{
    public void Add(RuleDecision decision) => db.Decisions.Add(decision);
}

internal sealed class RuleDecisionQueries(RulesDbContext db) : IRuleDecisionQueries
{
    public async Task<RuleDecisionView?> Get(Guid id, CancellationToken cancellationToken) =>
        await db.Decisions.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, cancellationToken) is { } decision ? RuleDecisionViews.From(decision) : null;

    // Newest first by ID (UUIDv7, which sorts by creation time), so the cursor and the order agree (BR-025).
    public async Task<IReadOnlyList<RuleDecisionView>> ForSubject(string subjectType, Guid subjectId, Guid? beforeId, int limit, CancellationToken cancellationToken) =>
        (await db.Decisions.AsNoTracking()
            .Where(d => d.SubjectType == subjectType && d.SubjectId == subjectId && (beforeId == null || d.Id.CompareTo(beforeId.Value) < 0))
            .OrderByDescending(d => d.Id).Take(limit).ToListAsync(cancellationToken)).Select(RuleDecisionViews.From).ToList();
}

/// <summary>Builds rule sets from the rules in force: eligibility rule sets, and acceptance, referral and decline rules.</summary>
internal sealed class RuleSetReader(RulesDbContext db, ProductFactory.Contracts.IProductDomains products, ITenantContext tenant) : IRuleSetReader
{
    private static readonly IReadOnlyDictionary<string, object?> None = new Dictionary<string, object?>();

    public async Task<Result<RuleSetDefinition>> Read(RuleSetKind kind, string code, DateOnly day, CancellationToken cancellationToken)
    {
        var rules = new List<RuleDefinition>();
        if (kind == RuleSetKind.Eligibility)
        {
            var rows = await db.Set<EligibilityRuleSets>().AsNoTracking().InForce(Lifecycle<EligibilityRuleSets>(), day).Where(r => r.RulesetCode == code)
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                var condition = Parse(row.Code, row.Conditions);
                if (condition.IsFailure)
                {
                    return condition.Error;
                }

                rules.Add(new RuleDefinition(row.Code, row.Version, condition.Value, row.Outcome, null, None));
            }

            return RuleSetDefinition.Eligibility(code, rules);
        }

        // BR-113 (GAP-117): an acceptance or referral rule applies to its product, else to its domain's products, else (with
        // neither) to every product, as before V0102. A Life rule is never evaluated for a General product.
        var domain = (await products.DomainsOf(tenant.RequireTenantId(), [code], cancellationToken)).GetValueOrDefault(code);
        foreach (var row in await db.Set<AcceptanceAndReferralRules>().AsNoTracking().InForce(Lifecycle<AcceptanceAndReferralRules>(), day)
                     .Where(r => r.ProductCode == code || (r.ProductCode == null && (r.Domain == null || r.Domain == domain))).ToListAsync(cancellationToken))
        {
            var condition = Parse(row.Code, row.Condition);
            if (condition.IsFailure)
            {
                return condition.Error;
            }

            rules.Add(new RuleDefinition(row.Code, row.Version, condition.Value, row.Outcome, null, new Dictionary<string, object?> { ["threshold"] = row.Threshold }));
        }

        foreach (var row in await db.Set<DeclineConditions>().AsNoTracking().InForce(Lifecycle<DeclineConditions>(), day)
                     .Where(r => r.ProductCode == null || r.ProductCode == code).ToListAsync(cancellationToken))
        {
            var condition = Parse(row.Code, row.Expression);
            if (condition.IsFailure)
            {
                return condition.Error;
            }

            rules.Add(new RuleDefinition(row.Code, row.Version, condition.Value, "DECLINE", row.ReasonCode, None));
        }

        return RuleSetDefinition.Underwriting(code, rules);
    }

    private static Result<Expression> Parse(string ruleCode, string text)
    {
        var parsed = Expression.Parse(text);
        return parsed.IsFailure ? Error.Validation(parsed.Error.Code, $"Rule {ruleCode} has an invalid condition: {parsed.Error.Message}") : parsed;
    }

    private static StaticLifecycle Lifecycle<T>() => RulesStaticData.Descriptors.Single(d => d.EntityType == typeof(T)).Lifecycle;
}

internal sealed class RulesEventMapper : IDomainEventMapper
{
    public IIntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        Domain.Decisions.RuleDecisionRecorded e => new Contracts.RuleDecisionRecorded(e.DecisionId, e.RulesetCode, e.RulesetVersion, e.SubjectType, e.SubjectId,
            e.Outcome, e.FiredRules),
        _ => null,
    };
}
