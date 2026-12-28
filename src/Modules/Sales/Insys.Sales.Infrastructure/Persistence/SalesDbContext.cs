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
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.Sales.Domain;
using Insys.Sales.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;

namespace Insys.Sales.Infrastructure.Persistence;

/// <summary>The Sales module's context: its own schema only, on its own database role (DBA-004).</summary>
public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options, ModuleDbContextDependencies dependencies)
    : ModuleDbContext(options, dependencies)
{
    public const string SchemaName = "sales";

    public override string Schema => SchemaName;

    public DbSet<Prospect> Prospects => Set<Prospect>();

    public DbSet<Opportunity> Opportunities => Set<Opportunity>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        SalesStaticData.Configure(modelBuilder);

        modelBuilder.Entity<Prospect>(prospect =>
        {
            prospect.ToTable("prospect");
            prospect.HasKey(p => new { p.TenantId, p.Id });
            prospect.HasAuditColumns();
            prospect.Ignore(p => p.DomainEvents);
            prospect.Ignore(p => p.HasChanges);
            prospect.Property(p => p.SourceCode).HasMaxLength(20);
            prospect.Property(p => p.ChannelCode).HasMaxLength(20);
            prospect.Property(p => p.TeamCode).HasMaxLength(20);
        });

        modelBuilder.Entity<Opportunity>(opportunity =>
        {
            opportunity.ToTable("opportunity");
            opportunity.HasKey(o => new { o.TenantId, o.Id });
            opportunity.HasAuditColumns();
            opportunity.Ignore(o => o.DomainEvents);
            opportunity.Ignore(o => o.HasChanges);
            opportunity.Ignore(o => o.Premium);
            opportunity.Ignore(o => o.IsClosed);
            opportunity.Property(o => o.ProductCode).HasMaxLength(20);
            opportunity.Property(o => o.ExpectedPremium).HasPrecision(18, 2);
            opportunity.Property(o => o.Currency).HasColumnType("char(3)");
            opportunity.Property(o => o.StageCode).HasMaxLength(20);
            opportunity.Property(o => o.StageKind).HasConversion(new UpperCaseEnumConverter<PipelineStageKind>()).HasMaxLength(10);
            opportunity.Property(o => o.TeamCode).HasMaxLength(20);
            opportunity.Property(o => o.LostReasonCode).HasMaxLength(20);
            opportunity.HasMany(o => o.Stages).WithOne().HasForeignKey(e => new { e.TenantId, e.OpportunityId });
            opportunity.Navigation(o => o.Stages).HasField("_stages").UsePropertyAccessMode(PropertyAccessMode.Field);
            opportunity.HasMany(o => o.Links).WithOne().HasForeignKey(l => new { l.TenantId, l.OpportunityId });
            opportunity.Navigation(o => o.Links).HasField("_links").UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        // Insert-only (module_grants.sql): a link is written once (SAL-002, SAL-005).
        modelBuilder.Entity<OpportunityLink>(link =>
        {
            link.ToTable("opportunity_link");
            link.HasKey(l => new { l.TenantId, l.Id });
            link.HasAuditColumns(updatable: false);
            link.Property(l => l.Domain).HasMaxLength(10);
            link.Property(l => l.RecordType).HasMaxLength(10);
            link.Property(l => l.RecordRef).HasMaxLength(30);
        });

        // Insert-only (module_grants.sql): an entry is written once, when the stage is entered.
        modelBuilder.Entity<OpportunityStageEntry>(entry =>
        {
            entry.ToTable("opportunity_stage_entry");
            entry.HasKey(e => new { e.TenantId, e.Id });
            entry.HasAuditColumns(updatable: false);
            entry.Property(e => e.StageCode).HasMaxLength(20);
            entry.Property(e => e.StageKind).HasConversion(new UpperCaseEnumConverter<PipelineStageKind>()).HasMaxLength(10);
        });
    }
}
