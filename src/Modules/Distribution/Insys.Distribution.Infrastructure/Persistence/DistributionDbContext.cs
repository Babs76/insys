/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Distribution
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
using Insys.Distribution.Domain.Commission;
using Insys.Distribution.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;

namespace Insys.Distribution.Infrastructure.Persistence;

/// <summary>The Distribution module's context: its own schema only, on its own database role (DBA-004).</summary>
public sealed class DistributionDbContext(DbContextOptions<DistributionDbContext> options, ModuleDbContextDependencies dependencies)
    : ModuleDbContext(options, dependencies)
{
    public const string SchemaName = "commission";

    public override string Schema => SchemaName;

    public DbSet<CommissionEntitlement> Entitlements => Set<CommissionEntitlement>();

    public DbSet<CommissionStatement> Statements => Set<CommissionStatement>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        DistributionStaticData.Configure(modelBuilder);

        modelBuilder.Entity<CommissionEntitlement>(entitlement =>
        {
            entitlement.ToTable("commission_entitlement");
            entitlement.HasKey(e => new { e.TenantId, e.Id });
            entitlement.HasAuditColumns();
            entitlement.Ignore(e => e.DomainEvents);
            entitlement.Ignore(e => e.HasChanges);
            entitlement.Ignore(e => e.Clawback);
            entitlement.Ignore(e => e.NeedsRecovery);
            entitlement.Property(e => e.IntermediaryCode).HasMaxLength(15);
            entitlement.Property(e => e.SourceType).HasMaxLength(15);
            entitlement.Property(e => e.SourceDomain).HasMaxLength(10);
            entitlement.Property(e => e.ProductCode).HasMaxLength(15);
            entitlement.Property(e => e.PlanCode).HasMaxLength(15);
            entitlement.Property(e => e.BasisAmount).HasPrecision(18, 2);
            entitlement.Property(e => e.Rate).HasPrecision(7, 4);
            entitlement.Property(e => e.Amount).HasPrecision(18, 2);
            entitlement.Property(e => e.Currency).HasColumnType("char(3)");
            entitlement.Property(e => e.Status).HasConversion(new UpperCaseEnumConverter<EntitlementStatus>()).HasMaxLength(12);
            entitlement.HasMany(e => e.Clawbacks).WithOne().HasForeignKey(c => new { c.TenantId, c.EntitlementId });

            // The statement foreign keys (V0001, V0021), mapped so a new statement is inserted before the lines that reference it.
            entitlement.HasOne<CommissionStatement>().WithMany().HasForeignKey(e => new { e.TenantId, e.StatementId });
            entitlement.Navigation(e => e.Clawbacks).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<CommissionRecovery>(recovery =>
        {
            recovery.ToTable("commission_recovery"); // B-009
            recovery.HasKey(r => new { r.TenantId, r.Id });
            recovery.HasAuditColumns();
            recovery.Ignore(r => r.DomainEvents);
            recovery.Ignore(r => r.HasChanges);
            recovery.Ignore(r => r.Owed);
            recovery.Property(r => r.IntermediaryCode).HasMaxLength(15);
            recovery.Property(r => r.Currency).HasColumnType("char(3)");
            recovery.Property(r => r.Reason).HasMaxLength(20);
            recovery.Property(r => r.Amount).HasPrecision(18, 2);
            recovery.Property(r => r.RecoveredAmount).HasPrecision(18, 2);
            recovery.Property(r => r.OnStatementAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<Clawback>(clawback =>
        {
            clawback.ToTable("clawback");
            clawback.HasKey(c => new { c.TenantId, c.Id });
            clawback.HasAuditColumns(updatable: false);
            clawback.Property(c => c.Reason).HasMaxLength(20);
            clawback.Property(c => c.Amount).HasPrecision(18, 2);
            clawback.HasOne<CommissionStatement>().WithMany().HasForeignKey(c => new { c.TenantId, c.StatementId });
        });

        modelBuilder.Entity<CommissionStatement>(statement =>
        {
            statement.ToTable("commission_statement");
            statement.HasKey(s => new { s.TenantId, s.Id });
            statement.HasAuditColumns();
            statement.Ignore(s => s.DomainEvents);
            statement.Ignore(s => s.HasChanges);
            statement.Ignore(s => s.ApprovalPending);
            statement.Ignore(s => s.SubjectHash);
            statement.Ignore(s => s.ActionSubjectHash);
            statement.Ignore(s => s.Reference);
            statement.Ignore(s => s.CarriedOwed);
            statement.Property(s => s.IntermediaryCode).HasMaxLength(15);
            statement.Property(s => s.PeriodCode).HasColumnType("char(7)");
            statement.Property(s => s.Currency).HasColumnType("char(3)");
            statement.Property(s => s.GrossAmount).HasPrecision(18, 2);
            statement.Property(s => s.TaxAmount).HasPrecision(18, 2);
            statement.Property(s => s.NetAmount).HasPrecision(18, 2);
            statement.Property(s => s.Status).HasConversion(new UpperCaseEnumConverter<StatementStatus>()).HasMaxLength(25);
            statement.Property(s => s.BankAccountHash).HasMaxLength(64);
            statement.Property(s => s.OpeningAmount).HasPrecision(18, 2); // V0152
            statement.Property(s => s.CarriedAmount).HasPrecision(18, 2);
            statement.Property(s => s.CarrySettledAmount).HasPrecision(18, 2);
            statement.Property(s => s.CarryOnStatementAmount).HasPrecision(18, 2);
            statement.Property(s => s.InvoicedAmount).HasPrecision(18, 2);
            statement.Property(s => s.FailedPaymentRef).HasMaxLength(25);
            statement.Property(s => s.PendingAction).HasMaxLength(30);
            statement.Property(s => s.PendingReason).HasMaxLength(500);

            // V0152's fk_commission_statement_carry_on, mapped so a new statement is inserted before the carried statement that names it.
            statement.HasOne<CommissionStatement>().WithMany().HasForeignKey(s => new { s.TenantId, s.CarryOnStatementId });
        });
    }
}
