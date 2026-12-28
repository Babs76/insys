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
        _ => null,
    };
}
