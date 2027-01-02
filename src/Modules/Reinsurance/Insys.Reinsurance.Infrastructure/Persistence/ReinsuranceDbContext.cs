/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Reinsurance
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
using Insys.Reinsurance.Domain;
using Insys.Reinsurance.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;

namespace Insys.Reinsurance.Infrastructure.Persistence;

/// <summary>The Reinsurance module's context: its own schema only, on its own database role (DBA-004).</summary>
public sealed class ReinsuranceDbContext(DbContextOptions<ReinsuranceDbContext> options, ModuleDbContextDependencies dependencies)
    : ModuleDbContext(options, dependencies)
{
    public const string SchemaName = "reinsurance";

    public override string Schema => SchemaName;

    public DbSet<Cession> Cessions => Set<Cession>();

    public DbSet<ReinsuranceRecovery> Recoveries => Set<ReinsuranceRecovery>();

    public DbSet<Bordereau> Bordereaux => Set<Bordereau>();

    public DbSet<ExcessLossClaim> LossClaims => Set<ExcessLossClaim>();

    public DbSet<LayerRecovery> LayerRecoveries => Set<LayerRecovery>();

    public DbSet<TechnicalAccount> TechnicalAccounts => Set<TechnicalAccount>();

    public DbSet<TechnicalAccountLine> AccountLines => Set<TechnicalAccountLine>();

    public DbSet<SubjectPremiumEntry> SubjectPremiums => Set<SubjectPremiumEntry>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        ReinsuranceStaticData.Configure(modelBuilder);

        // Insert-only: a recalculation is a new cession superseding the old one (REI-002). No row_version.
        modelBuilder.Entity<Cession>(cession =>
        {
            cession.ToTable("cession");
            cession.HasKey(c => new { c.TenantId, c.Id });
            cession.HasAuditColumns(updatable: false);
            cession.Ignore(c => c.DomainEvents);
            cession.Ignore(c => c.HasChanges);
            cession.Ignore(c => c.RowVersion);
            cession.Ignore(c => c.SourceDomain);
            cession.Property(c => c.TreatyCode).HasMaxLength(15);
            cession.Property(c => c.ArrangementCode).HasMaxLength(15);
            cession.Property(c => c.SourceType).HasMaxLength(20);
            cession.Property(c => c.ProductCode).HasMaxLength(15);
            cession.Property(c => c.GrossSumInsured).HasPrecision(20, 2);
            cession.Property(c => c.GrossPremium).HasPrecision(18, 2);
            cession.Property(c => c.CededShare).HasPrecision(9, 6);
            cession.Property(c => c.CededSumInsured).HasPrecision(20, 2);
            cession.Property(c => c.CededPremium).HasPrecision(18, 2);
            cession.Property(c => c.Currency).HasColumnType("char(3)");
            cession.Property(c => c.RuleCode).HasMaxLength(15);
            cession.Ignore(c => c.Shares);
            cession.HasMany(c => c.Participants).WithOne().HasForeignKey(p => new { p.TenantId, p.CessionId });
            cession.Navigation(c => c.Participants).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        // REI-004: each participant's part of a cession or recovery is never changed (V0169, insert-only).
        modelBuilder.Entity<CessionParticipant>(participant =>
        {
            participant.ToTable("cession_participant");
            participant.HasKey(p => new { p.TenantId, p.Id });
            participant.HasAuditColumns(updatable: false);
            participant.Property(p => p.Reinsurer).HasMaxLength(Participants.RecordedReinsurerMaxLength);
            participant.Property(p => p.SharePct).HasPrecision(7, 4);
            participant.Property(p => p.CededSumInsured).HasPrecision(20, 2);
            participant.Property(p => p.CededPremium).HasPrecision(18, 2);
            participant.Property(p => p.Currency).HasColumnType("char(3)");
        });

        modelBuilder.Entity<RecoveryParticipant>(participant =>
        {
            participant.ToTable("recovery_participant");
            participant.HasKey(p => new { p.TenantId, p.Id });
            participant.HasAuditColumns(updatable: false);
            participant.Property(p => p.Reinsurer).HasMaxLength(Participants.RecordedReinsurerMaxLength);
            participant.Property(p => p.SharePct).HasPrecision(7, 4);
            participant.Property(p => p.Recoverable).HasPrecision(18, 2);
            participant.Property(p => p.Currency).HasColumnType("char(3)");
        });

        modelBuilder.Entity<ReinsuranceRecovery>(recovery =>
        {
            recovery.ToTable("recovery");
            recovery.HasKey(r => new { r.TenantId, r.Id });
            recovery.HasAuditColumns();
            recovery.Ignore(r => r.DomainEvents);
            recovery.Ignore(r => r.HasChanges);
            recovery.Ignore(r => r.Difference);
            recovery.Property(r => r.ClaimNumber).HasMaxLength(25);
            recovery.Property(r => r.SourceDomain).HasMaxLength(10);
            recovery.Property(r => r.TreatyCode).HasMaxLength(15);
            recovery.Property(r => r.PaidAmount).HasPrecision(18, 2);
            recovery.Property(r => r.Recoverable).HasPrecision(18, 2);
            recovery.Property(r => r.SettledAmount).HasPrecision(18, 2);
            recovery.Property(r => r.Currency).HasColumnType("char(3)");
            recovery.Property(r => r.Status).HasConversion(new UpperCaseEnumConverter<RecoveryStatus>()).HasMaxLength(10);
            recovery.HasMany(r => r.Participants).WithOne().HasForeignKey(p => new { p.TenantId, p.RecoveryId });
            recovery.Navigation(r => r.Participants).UsePropertyAccessMode(PropertyAccessMode.Field);
            recovery.Property(r => r.OccurrenceKey).HasMaxLength(40);
            recovery.HasMany(r => r.Layers).WithOne().HasForeignKey(l => new { l.TenantId, l.RecoveryId });
            recovery.Navigation(r => r.Layers).UsePropertyAccessMode(PropertyAccessMode.Field);
            recovery.HasMany(r => r.Reinstatements).WithOne().HasForeignKey(l => new { l.TenantId, l.RecoveryId });
            recovery.Navigation(r => r.Reinstatements).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        // REI-008: the reinstatement premium due for each reinstatement a recovery uses is never changed (V0183, insert-only).
        modelBuilder.Entity<ReinstatementPremium>(line =>
        {
            line.ToTable("reinstatement_premium");
            line.HasKey(l => new { l.TenantId, l.Id });
            line.HasAuditColumns(updatable: false);
            line.Property(l => l.TreatyCode).HasMaxLength(15);
            line.Property(l => l.LayerCode).HasMaxLength(120);
            line.Property(l => l.OccurrenceKey).HasMaxLength(40);
            line.Property(l => l.AmountReinstated).HasPrecision(18, 2);
            line.Property(l => l.OccurrenceLimit).HasPrecision(18, 2);
            line.Property(l => l.RatePct).HasPrecision(9, 4);
            line.Property(l => l.LayerPremium).HasPrecision(18, 2);
            line.Property(l => l.Premium).HasPrecision(18, 2);
            line.Property(l => l.Currency).HasColumnType("char(3)");
        });

        // REI-005: an excess of loss recovery's part from each layer is never changed (V0179, insert-only).
        modelBuilder.Entity<RecoveryLayer>(layer =>
        {
            layer.ToTable("recovery_layer");
            layer.HasKey(l => new { l.TenantId, l.Id });
            layer.HasAuditColumns(updatable: false);
            layer.Property(l => l.LayerCode).HasMaxLength(120);
            layer.Property(l => l.Amount).HasPrecision(18, 2);
            layer.Property(l => l.Currency).HasColumnType("char(3)");
        });

        // REI-010: what Reinsurance knows of a claim's loss, from the claim modules' events.
        modelBuilder.Entity<ExcessLossClaim>(claim =>
        {
            claim.ToTable("xl_claim");
            claim.HasKey(c => new { c.TenantId, c.Id });
            claim.HasAuditColumns();
            claim.Ignore(c => c.DomainEvents);
            claim.Ignore(c => c.HasChanges);
            claim.Ignore(c => c.Settled);
            claim.Ignore(c => c.OccurrenceKey);
            claim.Property(c => c.SourceDomain).HasMaxLength(10);
            claim.Property(c => c.ClaimNumber).HasMaxLength(25);
            claim.Property(c => c.ProductCode).HasMaxLength(15);
            claim.Property(c => c.EventCode).HasMaxLength(15);
            claim.Property(c => c.Currency).HasColumnType("char(3)");
            claim.Property(c => c.IndemnityPaid).HasPrecision(18, 2);
            claim.Property(c => c.ExpensesPaid).HasPrecision(18, 2);
            claim.Property(c => c.SalvageRecovered).HasPrecision(18, 2);
        });

        // REI-005, REI-006: what an occurrence recovers from a layer, recalculated when its claims' figures change.
        modelBuilder.Entity<LayerRecovery>(layer =>
        {
            layer.ToTable("layer_recovery");
            layer.HasKey(l => new { l.TenantId, l.Id });
            layer.HasAuditColumns();
            layer.Ignore(l => l.DomainEvents);
            layer.Ignore(l => l.HasChanges);
            layer.Ignore(l => l.ToIdentify);
            layer.Ignore(l => l.OverRecovered);
            layer.Property(l => l.TreatyCode).HasMaxLength(15);
            layer.Property(l => l.LayerCode).HasMaxLength(120);
            layer.Property(l => l.OccurrenceKey).HasMaxLength(40);
            layer.Property(l => l.EventCode).HasMaxLength(15);
            layer.Property(l => l.Currency).HasColumnType("char(3)");
            layer.Property(l => l.UltimateNetLoss).HasPrecision(18, 2);
            layer.Property(l => l.LayerLoss).HasPrecision(18, 2);
            layer.Property(l => l.Recoverable).HasPrecision(18, 2);
            layer.Property(l => l.Identified).HasPrecision(18, 2);
            layer.Property(l => l.Basis).HasColumnType("jsonb");
        });

        // OQ-231 slice 4 (V0185): subject premium as written, and the technical accounts' lines and entries, are never changed (insert-only).
        modelBuilder.Entity<SubjectPremiumEntry>(entry =>
        {
            entry.ToTable("subject_premium");
            entry.HasKey(e => new { e.TenantId, e.Id });
            entry.HasAuditColumns(updatable: false);
            entry.Property(e => e.Kind).HasMaxLength(10);
            entry.Property(e => e.SourceDomain).HasMaxLength(10);
            entry.Property(e => e.ProductCode).HasMaxLength(15);
            entry.Property(e => e.Amount).HasPrecision(18, 2);
            entry.Property(e => e.Currency).HasColumnType("char(3)");
        });

        modelBuilder.Entity<TechnicalAccountLine>(line =>
        {
            line.ToTable("technical_account_line");
            line.HasKey(l => new { l.TenantId, l.Id });
            line.HasAuditColumns(updatable: false);
            line.Property(l => l.TreatyCode).HasMaxLength(15);
            line.Property(l => l.Reinsurer).HasMaxLength(Participants.RecordedReinsurerMaxLength);
            line.Property(l => l.Currency).HasColumnType("char(3)");
            line.Property(l => l.Kind).HasMaxLength(25);
            line.Property(l => l.Amount).HasPrecision(18, 2);
            line.Property(l => l.SourceType).HasMaxLength(20);
            line.Property(l => l.ItemKey).HasMaxLength(60);
            line.Property(l => l.LayerCode).HasMaxLength(120);
            line.Property(l => l.Basis).HasColumnType("jsonb");
        });

        modelBuilder.Entity<TechnicalAccountEntry>(entry =>
        {
            entry.ToTable("technical_account_entry");
            entry.HasKey(e => new { e.TenantId, e.Id });
            entry.HasAuditColumns(updatable: false);
        });

        modelBuilder.Entity<TechnicalAccount>(account =>
        {
            account.ToTable("technical_account");
            account.HasKey(a => new { a.TenantId, a.Id });
            account.HasAuditColumns();
            account.Ignore(a => a.DomainEvents);
            account.Ignore(a => a.HasChanges);
            account.Ignore(a => a.Totals);
            account.Ignore(a => a.NoteKindToIssue);
            account.Property(a => a.TreatyCode).HasMaxLength(15);
            account.Property(a => a.Reinsurer).HasMaxLength(Participants.RecordedReinsurerMaxLength);
            account.Property(a => a.Currency).HasColumnType("char(3)");
            account.Property(a => a.PeriodCode).HasMaxLength(7);
            account.Property(a => a.Status).HasConversion(new UpperCaseEnumConverter<TechnicalAccountStatus>()).HasMaxLength(20);
            foreach (var amount in new[] { "CededPremium", "DepositPremium", "AdjustmentPremium", "ReinstatementPremium", "Recoveries", "RecoveriesReturned", "Balance" })
            {
                account.Property<decimal>(amount).HasPrecision(18, 2);
            }

            account.Property(a => a.NoteKind).HasMaxLength(6);
            account.Property(a => a.NoteNumber).HasMaxLength(20);
            account.Property(a => a.ReversalReason).HasMaxLength(TechnicalAccount.ReasonMaxLength);
            account.Property(a => a.ReversalNoteNumber).HasMaxLength(20);
            account.HasMany(a => a.Entries).WithOne().HasForeignKey(e => new { e.TenantId, e.AccountId });
            account.Navigation(a => a.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<Bordereau>(bordereau =>
        {
            bordereau.ToTable("bordereau");
            bordereau.HasKey(b => new { b.TenantId, b.Id });
            bordereau.HasAuditColumns();
            bordereau.Ignore(b => b.DomainEvents);
            bordereau.Ignore(b => b.HasChanges);
            bordereau.Property(b => b.TreatyCode).HasMaxLength(15);
            bordereau.Property(b => b.PeriodCode).HasColumnType("char(7)");
            bordereau.Property(b => b.LayoutCode).HasMaxLength(15);
            bordereau.Property(b => b.Status).HasConversion(new UpperCaseEnumConverter<BordereauStatus>()).HasMaxLength(10);
            bordereau.Property(b => b.PartnerRef).HasMaxLength(80);
        });
    }
}
