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

    public DbSet<Tender> Tenders => Set<Tender>();

    public DbSet<Target> Targets => Set<Target>();

    public DbSet<ProductionEntry> Production => Set<ProductionEntry>();

    public DbSet<Segment> Segments => Set<Segment>();

    public DbSet<Campaign> Campaigns => Set<Campaign>();

    public DbSet<CampaignRecipient> Recipients => Set<CampaignRecipient>();

    public DbSet<CustomerHolding> Holdings => Set<CustomerHolding>();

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

        modelBuilder.Entity<Tender>(tender =>
        {
            tender.ToTable("tender");
            tender.HasKey(t => new { t.TenantId, t.Id });
            tender.HasAuditColumns();
            tender.Ignore(t => t.DomainEvents);
            tender.Ignore(t => t.HasChanges);
            tender.Ignore(t => t.IsOpen);
            tender.Property(t => t.ProductCode).HasMaxLength(20);
            tender.Property(t => t.TenderReference).HasMaxLength(60);
            tender.Property(t => t.ReminderDates).HasColumnName("reminder_dates").HasColumnType("date[]");
            tender.Property(t => t.Outcome).HasMaxLength(10);
        });

        modelBuilder.Entity<Target>(target =>
        {
            target.ToTable("target");
            target.HasKey(t => new { t.TenantId, t.Id });
            target.HasAuditColumns();
            target.Ignore(t => t.DomainEvents);
            target.Ignore(t => t.HasChanges);
            target.Ignore(t => t.Dimensions);
            target.Property(t => t.BranchCode).HasMaxLength(15);
            target.Property(t => t.BusinessUnit).HasMaxLength(10);
            target.Property(t => t.ClassCode).HasMaxLength(40);
            target.Property(t => t.Amount).HasPrecision(18, 2);
            target.Property(t => t.Currency).HasColumnType("char(3)");
        });

        // Insert-only (module_grants.sql): one entry per policy event (SAL-007).
        modelBuilder.Entity<ProductionEntry>(entry =>
        {
            entry.ToTable("production_entry");
            entry.HasKey(e => new { e.TenantId, e.Id });
            entry.HasAuditColumns(updatable: false);
            entry.Property(e => e.EntryKind).HasMaxLength(10);
            entry.Property(e => e.BusinessUnit).HasMaxLength(10);
            entry.Property(e => e.PolicyNumber).HasMaxLength(30);
            entry.Property(e => e.ProductCode).HasMaxLength(20);
            entry.Property(e => e.ClassCode).HasMaxLength(40);
            entry.Property(e => e.OrgNodeCode).HasMaxLength(15);
            entry.Property(e => e.Amount).HasPrecision(18, 2);
            entry.Property(e => e.Currency).HasColumnType("char(3)");
        });

        modelBuilder.Entity<Segment>(segment =>
        {
            segment.ToTable("segment");
            segment.HasKey(s => new { s.TenantId, s.Id });
            segment.HasAuditColumns();
            segment.Ignore(s => s.DomainEvents);
            segment.Ignore(s => s.HasChanges);
            segment.Ignore(s => s.Criteria);
            segment.Property(s => s.Name).HasMaxLength(100);
            segment.Property(s => s.PartyKind).HasMaxLength(12);
            segment.Property(s => s.CountryCodes).HasColumnName("country_codes").HasColumnType("text[]");
            segment.Property(s => s.ValueCurrency).HasColumnType("char(3)");
            segment.Property(s => s.ValueFrom).HasPrecision(18, 2);
            segment.Property(s => s.ValueTo).HasPrecision(18, 2);
            segment.Property(s => s.HoldsBusinessUnit).HasMaxLength(10);
            segment.Property(s => s.LacksBusinessUnit).HasMaxLength(10);
        });

        modelBuilder.Entity<Campaign>(campaign =>
        {
            campaign.ToTable("campaign");
            campaign.HasKey(c => new { c.TenantId, c.Id });
            campaign.HasAuditColumns();
            campaign.Ignore(c => c.DomainEvents);
            campaign.Ignore(c => c.HasChanges);
            campaign.Ignore(c => c.IsBirthday);
            campaign.Ignore(c => c.TakesAttribution);
            campaign.Property(c => c.Name).HasMaxLength(100);
            campaign.Property(c => c.Kind).HasMaxLength(20);
            campaign.Property(c => c.NotificationTypeCode).HasMaxLength(30);
            campaign.Property(c => c.ConsentPurpose).HasMaxLength(20);
            campaign.Property(c => c.Status).HasMaxLength(10);
        });

        // Insert-only (module_grants.sql): once per campaign, party and day (SAL-010).
        modelBuilder.Entity<CampaignRecipient>(recipient =>
        {
            recipient.ToTable("campaign_recipient");
            recipient.HasKey(r => new { r.TenantId, r.Id });
            recipient.HasAuditColumns(updatable: false);
            recipient.Property(r => r.Outcome).HasMaxLength(12);
        });

        modelBuilder.Entity<CustomerHolding>(holding =>
        {
            holding.ToTable("customer_holding");
            holding.HasKey(h => new { h.TenantId, h.Id });
            holding.HasAuditColumns();
            holding.Ignore(h => h.DomainEvents);
            holding.Ignore(h => h.HasChanges);
            holding.Property(h => h.BusinessUnit).HasMaxLength(10);
            holding.Property(h => h.PolicyNumber).HasMaxLength(30);
            holding.Property(h => h.ProductCode).HasMaxLength(20);
            holding.Property(h => h.AnnualPremium).HasPrecision(18, 2);
            holding.Property(h => h.Currency).HasColumnType("char(3)");
            holding.Property(h => h.Status).HasMaxLength(10);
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
