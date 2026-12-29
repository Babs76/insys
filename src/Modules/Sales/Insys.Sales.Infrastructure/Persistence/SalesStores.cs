/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Sales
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
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Sales.Application;
using Insys.Sales.Domain;
using Insys.Sales.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;

namespace Insys.Sales.Infrastructure.Persistence;

internal sealed class SalesRepository(SalesDbContext db) : ISalesRepository
{
    public Task<Prospect?> Prospect(Guid id, CancellationToken cancellationToken) => db.Prospects.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<bool> ProspectExistsFor(Guid partyId, CancellationToken cancellationToken) =>
        db.ChangeTracker.Entries<Prospect>().Any(e => e.Entity.PartyId == partyId) || await db.Prospects.AnyAsync(p => p.PartyId == partyId, cancellationToken);

    public async Task<IReadOnlyList<Prospect>> Prospects(ListProspects q, CancellationToken cancellationToken)
    {
        var rows = db.Prospects.AsNoTracking();
        if (q.OwnerUserId is { } owner) rows = rows.Where(p => p.OwnerUserId == owner);
        if (q.TeamCode is { } team) rows = rows.Where(p => p.TeamCode == team);
        if (q.PartyId is { } party) rows = rows.Where(p => p.PartyId == party);
        if (q.AfterId is { } after) rows = rows.Where(p => p.Id.CompareTo(after) > 0);
        return await rows.OrderBy(p => p.Id).Take(q.Limit).ToListAsync(cancellationToken);
    }

    public void Add(Prospect prospect) => db.Prospects.Add(prospect);

    public Task<Opportunity?> Opportunity(Guid id, CancellationToken cancellationToken) =>
        db.Opportunities.Include(o => o.Stages).Include(o => o.Links).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Opportunity>> LinkedTo(string domain, string recordType, Guid recordId, string? recordRef, CancellationToken cancellationToken)
    {
        bool Names(Opportunity o) => o.Links.Any(l => l.Domain == domain && l.RecordType == recordType && (l.RecordId == recordId || (recordRef != null && l.RecordRef == recordRef)));
        var added = db.ChangeTracker.Entries<Opportunity>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).Where(Names).ToList();
        var stored = await db.Opportunities.Include(o => o.Stages).Include(o => o.Links)
            .Where(o => o.Links.Any(l => l.Domain == domain && l.RecordType == recordType && (l.RecordId == recordId || (recordRef != null && l.RecordRef == recordRef))))
            .ToListAsync(cancellationToken);
        return [.. added, .. stored];
    }

    public async Task<IReadOnlyList<OpportunitySummary>> Opportunities(ListOpportunities q, AccessScope scope, CancellationToken cancellationToken)
    {
        // F103: product scope; an opportunity has no organisation node, so a grant limited to nodes covers none (OQ-224 item 5).
        var rows = db.Opportunities.AsNoTracking().InScope(scope, o => o.ProductCode, o => null);
        if (q.OwnerUserId is { } owner) rows = rows.Where(o => o.OwnerUserId == owner);
        if (q.TeamCode is { } team) rows = rows.Where(o => o.TeamCode == team);
        if (q.PartyId is { } party) rows = rows.Where(o => o.PartyId == party);
        if (q.StageCode is { } stage) rows = rows.Where(o => o.StageCode == stage);
        if (q.Open is { } open)
        {
            rows = open
                ? rows.Where(o => o.StageKind != PipelineStageKind.Won && o.StageKind != PipelineStageKind.Lost)
                : rows.Where(o => o.StageKind == PipelineStageKind.Won || o.StageKind == PipelineStageKind.Lost);
        }

        if (q.AfterId is { } after) rows = rows.Where(o => o.Id.CompareTo(after) > 0);
        // The summary's days in stage are counted by the caller from the business date the current stage was entered on.
        return await rows.OrderBy(o => o.Id).Take(q.Limit)
            .Select(o => new OpportunitySummary(o.Id, o.PartyId, o.ProductCode, o.ExpectedPremium, o.Currency, o.StageCode,
                o.StageKind == PipelineStageKind.Open ? "OPEN" : o.StageKind == PipelineStageKind.Quotation ? "QUOTATION" : o.StageKind == PipelineStageKind.Won ? "WON" : "LOST",
                o.OwnerUserId, o.TeamCode, o.LostReasonCode, o.Stages.OrderByDescending(e => e.EnteredAt).ThenByDescending(e => e.Id).Select(e => e.EnteredOn).First(), 0,
                o.RowVersion))
            .ToListAsync(cancellationToken);
    }

    public void Add(Opportunity opportunity) => db.Opportunities.Add(opportunity);
}

internal sealed class SalesTenders(SalesDbContext db) : ISalesTenders
{
    public Task<Tender?> Tender(Guid id, CancellationToken cancellationToken) => db.Tenders.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Tender>> Tenders(ListTenders q, DateOnly today, AccessScope scope, CancellationToken cancellationToken)
    {
        // F103: product scope, as the tender's opportunity has it (OQ-224 item 5).
        var rows = db.Tenders.AsNoTracking().InScope(scope, t => t.ProductCode, t => null);
        if (q.OpportunityId is { } opportunity) rows = rows.Where(t => t.OpportunityId == opportunity);
        if (q.Open is { } open) rows = open ? rows.Where(t => t.Outcome == null) : rows.Where(t => t.Outcome != null);
        if (q.ReminderDue is { } due)
        {
            // The reminder dates are kept in order, so the first is the earliest (OQ-226 item 1).
            rows = due
                ? rows.Where(t => t.Outcome == null && t.ClosingOn >= today && t.ReminderDates.Count > 0 && t.ReminderDates[0] <= today)
                : rows.Where(t => !(t.Outcome == null && t.ClosingOn >= today && t.ReminderDates.Count > 0 && t.ReminderDates[0] <= today));
        }

        if (q.AfterId is { } after) rows = rows.Where(t => t.Id.CompareTo(after) > 0);
        return await rows.OrderBy(t => t.Id).Take(q.Limit).ToListAsync(cancellationToken);
    }

    public void Add(Tender tender) => db.Tenders.Add(tender);
}

internal sealed class SalesTargets(SalesDbContext db) : ISalesTargets
{
    public Task<Target?> Target(Guid id, CancellationToken cancellationToken) => db.Targets.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Target>> Targets(ListTargets q, CancellationToken cancellationToken)
    {
        var rows = db.Targets.AsNoTracking();
        if (q.BranchCode is { } branch) rows = rows.Where(t => t.BranchCode == branch);
        if (q.BusinessUnit is { } unit) rows = rows.Where(t => t.BusinessUnit == unit);
        if (q.ClassCode is { } classCode) rows = rows.Where(t => t.ClassCode == classCode);
        if (q.SalesOfficerUserId is { } officer) rows = rows.Where(t => t.SalesOfficerUserId == officer);
        if (q.ActiveOn is { } day) rows = rows.Where(t => t.PeriodStart <= day && t.PeriodEnd >= day);
        if (q.AfterId is { } after) rows = rows.Where(t => t.Id.CompareTo(after) > 0);
        return await rows.OrderBy(t => t.Id).Take(q.Limit).ToListAsync(cancellationToken);
    }

    public Task<bool> Overlaps(TargetDimensions d, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken) =>
        db.Targets.AnyAsync(t => t.BranchCode == d.BranchCode && t.BusinessUnit == d.BusinessUnit && t.ClassCode == d.ClassCode && t.SalesOfficerUserId == d.SalesOfficerUserId
                                 && t.PeriodStart <= periodEnd && t.PeriodEnd >= periodStart, cancellationToken);

    public void Add(Target target) => db.Targets.Add(target);
}

internal sealed class SalesProduction(SalesDbContext db) : ISalesProduction
{
    public Task<bool> Recorded(Guid eventId, CancellationToken cancellationToken) => db.Production.AnyAsync(e => e.EventId == eventId, cancellationToken);

    public Task<ProductionEntry?> IssuedEntry(string businessUnit, Guid policyId, CancellationToken cancellationToken) =>
        db.Production.AsNoTracking().Where(e => e.BusinessUnit == businessUnit && e.PolicyId == policyId && e.EntryKind == ProductionEntryKinds.Issued)
            .OrderBy(e => e.ProducedOn).ThenBy(e => e.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<decimal> Actual(TargetDimensions d, IReadOnlySet<string>? branchNodes, DateOnly periodStart, DateOnly periodEnd, string currency,
        CancellationToken cancellationToken)
    {
        // TODO(spec): only production in the target's own currency counts; other currencies are not converted (OQ-226 item 5).
        var rows = db.Production.AsNoTracking().Where(e => e.ProducedOn >= periodStart && e.ProducedOn <= periodEnd && e.Currency == currency);
        if (d.BusinessUnit is { } unit) rows = rows.Where(e => e.BusinessUnit == unit);
        if (d.ClassCode is { } classCode) rows = rows.Where(e => e.ClassCode == classCode);
        if (d.SalesOfficerUserId is { } officer) rows = rows.Where(e => e.SalesOfficerUserId == officer);
        if (branchNodes is not null)
        {
            var nodes = branchNodes.ToArray();
            rows = rows.Where(e => e.OrgNodeCode != null && nodes.Contains(e.OrgNodeCode));
        }

        return await rows.SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0m;
    }

    public void Add(ProductionEntry entry) => db.Production.Add(entry);
}

internal sealed class SalesCodes(SalesDbContext db) : ISalesCodes
{
    public async Task<PipelineStage?> Stage(string stageCode, DateOnly day, CancellationToken cancellationToken) =>
        (await Stages(day, cancellationToken)).FirstOrDefault(s => s.Code == stageCode);

    public async Task<IReadOnlyList<PipelineStage>> Stages(DateOnly day, CancellationToken cancellationToken) =>
        (await InForce<PipelineStages>(day).Select(s => new { s.StageCode, s.StageOrder, s.StageKind }).ToListAsync(cancellationToken))
        .Select(s => new PipelineStage(s.StageCode, s.StageOrder, Enum.Parse<PipelineStageKind>(s.StageKind, ignoreCase: true)))
        .DistinctBy(s => s.Code).OrderBy(s => s.Order).ThenBy(s => s.Code, StringComparer.Ordinal).ToList();

    public Task<bool> InForce(string list, string code, DateOnly day, CancellationToken cancellationToken) => list switch
    {
        SalesCodeLists.LostReasons => InForce<LostReasons>(day).AnyAsync(r => r.ReasonCode == code, cancellationToken),
        SalesCodeLists.ProspectSources => InForce<ProspectSources>(day).AnyAsync(r => r.SourceCode == code, cancellationToken),
        SalesCodeLists.SalesChannels => InForce<SalesChannels>(day).AnyAsync(r => r.ChannelCode == code, cancellationToken),
        SalesCodeLists.SalesTeams => InForce<SalesTeams>(day).AnyAsync(r => r.TeamCode == code, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(list), list, "Not a Sales code list."),
    };

    private IQueryable<T> InForce<T>(DateOnly day) where T : StaticRecord =>
        db.Set<T>().AsNoTracking().InForce(SalesStaticData.Descriptors.Single(d => d.EntityType == typeof(T)).Lifecycle, day);
}

internal sealed class SalesEventMapper : IDomainEventMapper
{
    public IIntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        Domain.OpportunityCreated e => new Contracts.OpportunityCreated(e.OpportunityId, e.PartyId, e.ProductCode, e.ExpectedPremium, e.Currency, e.StageCode, e.OwnerUserId,
            e.TeamCode),
        Domain.OpportunityStageChanged e => new Contracts.OpportunityStageChanged(e.OpportunityId, e.FromStageCode, e.ToStageCode, e.ToStageKind),
        Domain.OpportunityWon e => new Contracts.OpportunityWon(e.OpportunityId, e.PartyId, e.ProductCode, e.ExpectedPremium, e.Currency, e.StageCode),
        Domain.OpportunityLost e => new Contracts.OpportunityLost(e.OpportunityId, e.PartyId, e.ProductCode, e.StageCode, e.LostReasonCode),
        Domain.TenderRecorded e => new Contracts.TenderRecorded(e.TenderId, e.OpportunityId, e.PartyId, e.ProductCode, e.TenderReference, e.ClosingOn, e.ReminderDates),
        Domain.TenderRescheduled e => new Contracts.TenderRescheduled(e.TenderId, e.OpportunityId, e.ClosingOn, e.ReminderDates),
        Domain.TenderOutcomeRecorded e => new Contracts.TenderOutcomeRecorded(e.TenderId, e.OpportunityId, e.Outcome, e.OutcomeOn),
        Domain.TargetSet e => new Contracts.TargetSet(e.TargetId, e.BranchCode, e.BusinessUnit, e.ClassCode, e.SalesOfficerUserId, e.PeriodStart, e.PeriodEnd, e.Amount,
            e.Currency),
        Domain.TargetAmended e => new Contracts.TargetAmended(e.TargetId, e.PreviousAmount, e.Amount, e.Currency),
        _ => null,
    };
}
