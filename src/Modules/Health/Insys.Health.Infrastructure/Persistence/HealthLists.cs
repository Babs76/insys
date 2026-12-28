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
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.Health.Application;
using Microsoft.EntityFrameworkCore;

namespace Insys.Health.Infrastructure.Persistence;

/// <summary>
/// Health's record lists (GAP-040): filters are exact matches, ordered by ID for cursor paging, over the records in the
/// caller's scope (F103): memberships by their node, and preauthorisations, claims and cases by their membership's.
/// </summary>
internal sealed class HealthLists(HealthDbContext db, IExecutionContext execution) : IHealthLists
{
    private IQueryable<Guid> MembershipsInScope => db.Memberships.AsNoTracking().InScope(execution.CurrentScope, m => m.ProductCode, m => m.OrgNodeCode).Select(m => m.Id);

    public async Task<IReadOnlyList<MembershipSummary>> Memberships(ListMemberships q, CancellationToken cancellationToken)
    {
        var rows = db.Memberships.AsNoTracking().InScope(execution.CurrentScope, m => m.ProductCode, m => m.OrgNodeCode);
        if (q.PrincipalPartyId is { } party) rows = rows.Where(m => m.PrincipalPartyId == party);
        if (q.MemberNumber is { } number) rows = rows.Where(m => m.MemberNumber == number);
        if (q.SchemeId is { } scheme) rows = rows.Where(m => m.SchemeId == scheme);
        if (q.Status is { } status) rows = rows.Where(m => m.Status == status);
        if (q.AwaitingReinstatement is { } awaiting)
        {
            // DE-057: as HealthMembership.AwaitingReinstatement, in the query so paging holds.
            rows = awaiting
                ? rows.Where(m => m.Status == Insys.Health.Domain.Members.MembershipStatus.Suspended && m.SuspendedForArrearsOn != null && m.ArrearsSince == null)
                : rows.Where(m => !(m.Status == Insys.Health.Domain.Members.MembershipStatus.Suspended && m.SuspendedForArrearsOn != null && m.ArrearsSince == null));
        }

        if (q.AfterId is { } after) rows = rows.Where(m => m.Id.CompareTo(after) > 0);
        return await rows.OrderBy(m => m.Id).Take(q.Limit)
            .Select(m => new MembershipSummary(m.Id, m.MemberNumber, m.PrincipalPartyId, m.SchemeId, m.PlanCode, m.OptionCode, m.Status, m.StartDate, m.EndDate))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PreauthorisationSummary>> Preauthorisations(ListPreauthorisations q, CancellationToken cancellationToken)
    {
        var rows = db.Preauthorisations.AsNoTracking();
        if (!execution.CurrentScope.IsUnrestricted) rows = rows.Where(p => MembershipsInScope.Contains(p.MembershipId));
        if (q.MembershipId is { } membership) rows = rows.Where(p => p.MembershipId == membership);
        if (q.PatientPartyId is { } party) rows = rows.Where(p => p.PatientPartyId == party);
        if (q.AuthNumber is { } number) rows = rows.Where(p => p.AuthNumber == number);
        if (q.Status is { } status) rows = rows.Where(p => p.Status == status);
        if (q.AfterId is { } after) rows = rows.Where(p => p.Id.CompareTo(after) > 0);
        return await rows.OrderBy(p => p.Id).Take(q.Limit)
            .Select(p => new PreauthorisationSummary(p.Id, p.AuthNumber, p.MembershipId, p.PatientPartyId, p.ProviderId, p.Status, p.RequestedAmount, p.AuthorisedAmount,
                p.ValidFrom, p.ValidTo, db.Memberships.Where(m => m.Id == p.MembershipId).Select(m => m.Currency).FirstOrDefault())) // BR-130
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MedicalClaimSummary>> Claims(ListMedicalClaims q, CancellationToken cancellationToken)
    {
        var rows = db.Claims.AsNoTracking();
        if (!execution.CurrentScope.IsUnrestricted) rows = rows.Where(c => MembershipsInScope.Contains(c.MembershipId));
        if (q.MembershipId is { } membership) rows = rows.Where(c => c.MembershipId == membership);
        if (q.PatientPartyId is { } party) rows = rows.Where(c => c.PatientPartyId == party);
        if (q.ClaimNumber is { } number) rows = rows.Where(c => c.ClaimNumber == number);
        if (q.Status is { } status) rows = rows.Where(c => c.Status == status);
        if (q.AfterId is { } after) rows = rows.Where(c => c.Id.CompareTo(after) > 0);
        return await rows.OrderBy(c => c.Id).Take(q.Limit)
            .Select(c => new MedicalClaimSummary(c.Id, c.ClaimNumber, c.MembershipId, c.PatientPartyId, c.ProviderId, c.ServiceDate, c.Status, c.TotalClaimed, c.TotalPaid,
                c.Currency))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UtilisationCaseSummary>> UtilisationCases(ListUtilisationCases q, CancellationToken cancellationToken)
    {
        var rows = db.UtilisationCases.AsNoTracking();
        if (!execution.CurrentScope.IsUnrestricted) rows = rows.Where(c => MembershipsInScope.Contains(c.MembershipId));
        if (q.MembershipId is { } membership) rows = rows.Where(c => c.MembershipId == membership);
        if (q.ClaimId is { } claim) rows = rows.Where(c => c.ClaimId == claim);
        if (q.Status is { } status) rows = rows.Where(c => c.Status == status);
        if (q.AfterId is { } after) rows = rows.Where(c => c.Id.CompareTo(after) > 0);
        return await rows.OrderBy(c => c.Id).Take(q.Limit)
            .Select(c => new UtilisationCaseSummary(c.Id, c.MembershipId, c.RuleCode, c.Status, c.ClaimId, c.OpenedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FraudCaseSummary>> FraudCases(ListFraudCases q, CancellationToken cancellationToken)
    {
        var rows = db.FraudCases.AsNoTracking();
        if (!execution.CurrentScope.IsUnrestricted)
        {
            var claimsInScope = db.Claims.AsNoTracking().Where(c => MembershipsInScope.Contains(c.MembershipId)).Select(c => c.ClaimNumber);
            rows = rows.Where(c => c.SubjectType != "CLAIM" || claimsInScope.Contains(c.SubjectRef));
        }

        if (q.ClaimNumber is { } number) rows = rows.Where(c => c.SubjectType == "CLAIM" && c.SubjectRef == number);
        if (q.Status is { } status) rows = rows.Where(c => c.Status == status);
        if (q.AfterId is { } after) rows = rows.Where(c => c.Id.CompareTo(after) > 0);
        return (await rows.OrderBy(c => c.Id).Take(q.Limit).ToListAsync(cancellationToken))
            .Select(c => new FraudCaseSummary(c.Id, c.SubjectType, c.SubjectRef, c.IndicatorCodes, c.Status, c.OpenedAt)).ToList();
    }

    public async Task<IReadOnlyList<PaymentRunSummary>> Runs(ListPaymentRuns q, CancellationToken cancellationToken)
    {
        var rows = db.Runs.AsNoTracking();
        if (q.RunCode is { } code) rows = rows.Where(r => r.RunCode == code);
        if (q.Status is { } status) rows = rows.Where(r => r.Status == status);
        if (q.AfterId is { } after) rows = rows.Where(r => r.Id.CompareTo(after) > 0);
        if (execution.CurrentScope.IsUnrestricted)
        {
            return await rows.OrderBy(r => r.Id).Take(q.Limit)
                .Select(r => new PaymentRunSummary(r.Id, r.RunCode, r.CutOff, r.ClaimCount, r.TotalAmount, r.Status, r.Currency))
                .ToListAsync(cancellationToken);
        }

        // F103: a run partly in scope counts only its remittances in scope; one with none in scope is left out. Scope batch 5: the runs with a claim in
        // scope (or no remittances yet) are chosen in the query, so a page is full and paging holds.
        var inScope = db.Memberships.AsNoTracking().InScope(execution.CurrentScope, m => m.ProductCode, m => m.OrgNodeCode).Select(m => m.Id);
        rows = rows.Where(r => !r.Remittances.Any() || db.Claims.Any(c => c.PaymentRunId == r.Id && inScope.Contains(c.MembershipId)));
        var summaries = new List<PaymentRunSummary>();
        foreach (var run in await rows.Include(r => r.Remittances).OrderBy(r => r.Id).Take(q.Limit).ToListAsync(cancellationToken))
        {
            var claims = await db.Claims.AsNoTracking().Where(c => c.PaymentRunId == run.Id).ToListAsync(cancellationToken);
            var ids = claims.Select(c => c.MembershipId).Distinct().ToList();
            var memberships = await db.Memberships.AsNoTracking().Where(m => ids.Contains(m.Id))
                .ToDictionaryAsync(m => m.Id, m => new MembershipScope(m.MemberNumber, m.ProductCode, m.OrgNodeCode), cancellationToken);
            var (visible, partly) = RunVisibility.Of(run.Remittances, claims, memberships, execution.CurrentScope);
            if (visible.Count > 0 || run.Remittances.Count == 0)
            {
                summaries.Add(new PaymentRunSummary(run.Id, run.RunCode, run.CutOff, partly ? visible.Sum(r => r.ClaimCount) : run.ClaimCount,
                    partly ? visible.Sum(r => r.Amount) : run.TotalAmount, run.Status, run.Currency, partly));
            }
        }

        return summaries;
    }

    /// <summary>BR-067: schemes are the sponsors' arrangements, not scoped by product or node (as their read).</summary>
    public async Task<IReadOnlyList<SchemeSummary>> Schemes(ListHealthSchemes q, CancellationToken cancellationToken)
    {
        var rows = db.Schemes.AsNoTracking();
        if (q.SchemeNumber is { } number) rows = rows.Where(s => s.SchemeNumber == number);
        if (q.SponsorCode is { } sponsor) rows = rows.Where(s => s.SponsorCode == sponsor);
        if (q.Status is { } status) rows = rows.Where(s => s.Status == status);
        if (q.AfterId is { } after) rows = rows.Where(s => s.Id.CompareTo(after) > 0);
        return await rows.OrderBy(s => s.Id).Take(q.Limit)
            .Select(s => new SchemeSummary(s.Id, s.SchemeNumber, s.SponsorCode, s.Status, s.StartDate, s.RenewalDate, s.Currency))
            .ToListAsync(cancellationToken);
    }

    /// <summary>BR-072: decisions about members of memberships in the caller's scope (F103), by member number.</summary>
    public async Task<IReadOnlyList<EligibilityDecisionSummary>> EligibilityDecisions(ListEligibilityDecisions q, CancellationToken cancellationToken)
    {
        var numbers = db.Memberships.AsNoTracking().InScope(execution.CurrentScope, m => m.ProductCode, m => m.OrgNodeCode).Select(m => m.MemberNumber);
        var rows = db.EligibilityDecisions.AsNoTracking().Where(e => numbers.Contains(e.MemberNumber));
        if (q.MemberNumber is { } number) rows = rows.Where(e => e.MemberNumber == number);
        if (q.DependantSuffix is { } suffix) rows = rows.Where(e => e.DependantSuffix == suffix);
        if (q.AfterId is { } after) rows = rows.Where(e => e.Id.CompareTo(after) > 0);
        return await rows.OrderBy(e => e.Id).Take(q.Limit)
            .Select(e => new EligibilityDecisionSummary(e.Id, e.MemberNumber, e.DependantSuffix, e.ProviderId, e.ServiceType, e.ResponseCode, e.DecidedAt))
            .ToListAsync(cancellationToken);
    }

}

/// <summary>A member's memberships and claims, and a provider's own claims and remittances, for the portals (external-user access §2).</summary>
internal sealed class HealthPortalQueries(HealthDbContext db, IExecutionContext execution) : IHealthPortalQueries
{
    public async Task<IReadOnlyList<Domain.Members.HealthMembership>> MemberMemberships(Guid partyId, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var memberships = db.Memberships.AsNoTracking().Include(m => m.Dependants).AsSplitQuery()
            .InScope(execution.CurrentScope, m => m.ProductCode, m => m.OrgNodeCode)
            .Where(m => m.PrincipalPartyId == partyId || m.Dependants.Any(d => d.PartyId == partyId));
        if (afterId is { } after)
        {
            memberships = memberships.Where(m => m.Id.CompareTo(after) > 0);
        }

        return await memberships.OrderBy(m => m.Id).Take(limit).ToListAsync(cancellationToken);
    }

    /// <summary>The memberships the caller's scope allows (F103), as a subquery.</summary>
    private IQueryable<Guid> ScopedMemberships => db.Memberships.AsNoTracking().InScope(execution.CurrentScope, m => m.ProductCode, m => m.OrgNodeCode).Select(m => m.Id);

    public async Task<IReadOnlyList<Domain.Care.MedicalClaim>> ProviderClaims(string providerId, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        // F103 (scope batch 5): the relationship, and the product and node scope the single read applies, both in the query.
        var claims = db.Claims.AsNoTracking().Include(c => c.Lines).Where(c => c.ProviderId == providerId && ScopedMemberships.Contains(c.MembershipId));
        if (afterId is { } after)
        {
            claims = claims.Where(c => c.Id.CompareTo(after) > 0);
        }

        return await claims.OrderBy(c => c.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Domain.Care.MedicalClaim>> MemberClaims(Guid partyId, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var claims = db.Claims.AsNoTracking().Include(c => c.Lines)
            .Where(c => c.PatientPartyId == partyId || db.Memberships.Any(m => m.Id == c.MembershipId && m.PrincipalPartyId == partyId))
            .Where(c => ScopedMemberships.Contains(c.MembershipId)); // scope batch 5, as the single read
        if (afterId is { } after)
        {
            claims = claims.Where(c => c.Id.CompareTo(after) > 0);
        }

        return await claims.OrderBy(c => c.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PortalRemittanceView>> ProviderRemittances(string providerId, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var runs = db.Runs.AsNoTracking().SelectMany(r => r.Remittances.Where(x => x.ProviderId == providerId),
            (r, x) => new { x.Id, r.RunCode, x.Amount, x.ClaimCount, r.Currency, x.PaymentId, x.PaidOn });
        if (afterId is { } after)
        {
            runs = runs.Where(x => x.Id.CompareTo(after) > 0);
        }

        return (await runs.OrderBy(x => x.Id).Take(limit).ToListAsync(cancellationToken))
            .Select(x => new PortalRemittanceView(x.Id, x.RunCode, x.Amount, x.ClaimCount, x.Currency, x.PaymentId, x.PaidOn)).ToList();
    }
}
