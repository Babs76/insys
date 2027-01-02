/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing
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
using Insys.Billing.Domain.Billing;
using Insys.Billing.Infrastructure.StaticData;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Insys.Billing.Infrastructure.Persistence;

/// <summary>The Billing module's context: its own schema only, on its own database role (DBA-004).</summary>
public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options, ModuleDbContextDependencies dependencies)
    : ModuleDbContext(options, dependencies)
{
    public const string SchemaName = "billing";

    public override string Schema => SchemaName;

    public DbSet<BillingAccount> Accounts => Set<BillingAccount>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<RefundRequest> Refunds => Set<RefundRequest>();

    public DbSet<Receipt> Receipts => Set<Receipt>();

    public DbSet<PayerCredit> PayerCredits => Set<PayerCredit>();

    public DbSet<CoInsurerPayable> CoInsurerPayables => Set<CoInsurerPayable>();

    public DbSet<CoInsurerClaimShare> CoInsurerClaimShares => Set<CoInsurerClaimShare>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        BillingStaticData.Configure(modelBuilder);

        modelBuilder.Entity<BillingAccount>(account =>
        {
            account.ToTable("billing_account");
            account.HasKey(a => new { a.TenantId, a.Id });
            account.HasAuditColumns();
            account.Ignore(a => a.DomainEvents);
            account.Ignore(a => a.HasChanges);
            account.Property(a => a.AccountNumber).HasMaxLength(15);
            account.Property(a => a.Currency).HasColumnType("char(3)");
            account.Property(a => a.CollectionMethod).HasMaxLength(15);
            account.Property(a => a.MandateRef).HasMaxLength(60);
            account.Property(a => a.Status).HasConversion(new UpperCaseEnumConverter<AccountStatus>()).HasMaxLength(12);
            account.HasMany(a => a.Schedules).WithOne().HasForeignKey(s => new { s.TenantId, s.BillingAccountId });
            account.Navigation(a => a.Schedules).UsePropertyAccessMode(PropertyAccessMode.Field);
            account.HasMany(a => a.Arrears).WithOne().HasForeignKey(r => new { r.TenantId, r.BillingAccountId });
            account.Navigation(a => a.Arrears).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<PremiumSchedule>(schedule =>
        {
            schedule.ToTable("premium_schedule");
            schedule.Property(s => s.ProductCode).HasMaxLength(15);
            schedule.Property(s => s.OrgNodeCode).HasMaxLength(15);
            schedule.HasKey(s => new { s.TenantId, s.Id });
            schedule.HasAuditColumns();
            schedule.Property(s => s.SourceDomain).HasMaxLength(10);
            schedule.Property(s => s.Frequency).HasMaxLength(10);
            schedule.Property(s => s.InstalmentAmount).HasPrecision(18, 2);
            schedule.Property(s => s.AnnualPremium).HasPrecision(18, 2);
            schedule.Property(s => s.LoadingPct).HasPrecision(7, 4);
            schedule.Property(s => s.Currency).HasColumnType("char(3)");
            schedule.Property(s => s.ProductVersionRef).HasMaxLength(30);
            schedule.HasMany(s => s.Instalments).WithOne().HasForeignKey(i => new { i.TenantId, i.ScheduleId });
            schedule.Navigation(s => s.Instalments).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<Instalment>(instalment =>
        {
            instalment.ToTable("premium_instalment");
            instalment.HasKey(i => new { i.TenantId, i.Id });
            instalment.HasAuditColumns();
            instalment.Property(i => i.Amount).HasPrecision(18, 2);
            instalment.Property(i => i.Status).HasConversion(new UpperCaseEnumConverter<InstalmentStatus>()).HasMaxLength(12);
        });

        modelBuilder.Entity<ArrearsCase>(arrears =>
        {
            arrears.ToTable("arrears_case");
            arrears.HasKey(a => new { a.TenantId, a.Id });
            arrears.HasAuditColumns();
            arrears.Property(a => a.BucketCode).HasMaxLength(10);
            arrears.Property(a => a.AmountOverdue).HasPrecision(18, 2);
            arrears.Property(a => a.Currency).HasColumnType("char(3)");
            arrears.Property(a => a.NextAction).HasMaxLength(15);
            arrears.Property(a => a.Status).HasMaxLength(10);
        });

        modelBuilder.Entity<Invoice>(invoice =>
        {
            invoice.ToTable("invoice");
            invoice.Property(i => i.ProductCode).HasMaxLength(15);
            invoice.Property(i => i.OrgNodeCode).HasMaxLength(15);
            invoice.HasKey(i => new { i.TenantId, i.Id });
            invoice.HasAuditColumns();
            invoice.Ignore(i => i.DomainEvents);
            invoice.Ignore(i => i.HasChanges);
            invoice.Ignore(i => i.Outstanding);
            invoice.Ignore(i => i.Credited);
            invoice.Property(i => i.InvoiceNumber).HasMaxLength(20);
            invoice.Property(i => i.DocumentType).HasConversion(new UpperCaseEnumConverter<DocumentType>()).HasMaxLength(12);
            invoice.Property(i => i.SourceDomain).HasMaxLength(10);
            invoice.Property(i => i.ProductVersionRef).HasMaxLength(30);
            invoice.Property(i => i.Currency).HasColumnType("char(3)");
            invoice.Property(i => i.NetAmount).HasPrecision(18, 2);
            invoice.Property(i => i.TaxAmount).HasPrecision(18, 2);
            invoice.Property(i => i.CreditedTax).HasPrecision(18, 2);
            invoice.Property(i => i.TotalAmount).HasPrecision(18, 2);
            invoice.Property(i => i.AllocatedAmount).HasPrecision(18, 2);
            invoice.Property(i => i.Status).HasConversion(new UpperCaseEnumConverter<InvoiceStatus>()).HasMaxLength(12);
            invoice.HasMany(i => i.Lines).WithOne().HasForeignKey(l => new { l.TenantId, l.InvoiceId });
            invoice.Navigation(i => i.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
            invoice.HasMany(i => i.Adjustments).WithOne().HasForeignKey(a => new { a.TenantId, a.InvoiceId });
            invoice.Navigation(i => i.Adjustments).UsePropertyAccessMode(PropertyAccessMode.Field);
            invoice.HasMany(i => i.CreditNoteRequests).WithOne().HasForeignKey(r => new { r.TenantId, r.InvoiceId });
            invoice.Navigation(i => i.CreditNoteRequests).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        // DE-010 (V0150): a credit note waiting for its CREDIT_NOTE approval.
        modelBuilder.Entity<CreditNoteRequest>(request =>
        {
            request.ToTable("credit_note_request");
            request.HasKey(r => new { r.TenantId, r.Id });
            request.HasAuditColumns();
            request.Ignore(r => r.SubjectHash);
            request.Property(r => r.Amount).HasPrecision(18, 2);
            request.Property(r => r.CreditedAmount).HasPrecision(18, 2);
            request.Property(r => r.Currency).HasColumnType("char(3)");
            request.Property(r => r.ReasonCode).HasMaxLength(15);
            request.Property(r => r.Ending).HasMaxLength(12);
            request.Property(r => r.Status).HasConversion(new UpperCaseEnumConverter<CreditNoteRequestStatus>()).HasMaxLength(10);

            // So the credit note is inserted before the request that names it (fk_credit_note_request_credit_note).
            request.HasOne<Invoice>().WithMany().HasForeignKey(r => new { r.TenantId, r.CreditNoteId });
        });

        modelBuilder.Entity<InvoiceLine>(line =>
        {
            line.ToTable("invoice_line");
            line.HasKey(l => new { l.TenantId, l.Id });
            line.HasAuditColumns();
            line.Property(l => l.ChargeType).HasMaxLength(20);
            line.Property(l => l.Description).HasMaxLength(200);
            line.Property(l => l.Amount).HasPrecision(18, 2);
            line.Property(l => l.TaxCode).HasMaxLength(15);
            line.Property(l => l.TaxAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<Adjustment>(adjustment =>
        {
            adjustment.ToTable("adjustment");
            adjustment.HasKey(a => new { a.TenantId, a.Id });
            adjustment.HasAuditColumns(updatable: false);
            adjustment.Property(a => a.ReasonCode).HasMaxLength(15);
            adjustment.Property(a => a.Amount).HasPrecision(18, 2);
            adjustment.Property(a => a.Currency).HasColumnType("char(3)");

            // So the credit note is inserted before the adjustment that names it (fk_adjustment_credit_note_id).
            adjustment.HasOne<Invoice>().WithMany().HasForeignKey(a => new { a.TenantId, a.CreditNoteId });
        });

        // BIL-005, BIL-012 (V0172): receipts and their allocations, insert-only (no row version, no update columns).
        modelBuilder.Entity<Receipt>(receipt =>
        {
            receipt.ToTable("receipt");
            receipt.HasKey(r => new { r.TenantId, r.Id });
            receipt.HasAuditColumns(updatable: false);
            receipt.Ignore(r => r.DomainEvents);
            receipt.Ignore(r => r.HasChanges);
            receipt.Ignore(r => r.RowVersion);
            receipt.Property(r => r.ReceiptNumber).HasMaxLength(20);
            receipt.Property(r => r.Kind).HasConversion(new UpperCaseEnumConverter<ReceiptKind>()).HasMaxLength(10);
            receipt.Property(r => r.PaymentRef).HasMaxLength(25);
            receipt.Property(r => r.Purpose).HasMaxLength(15);
            receipt.Property(r => r.MethodCode).HasMaxLength(15);
            receipt.Property(r => r.CollectingProviderCode).HasMaxLength(15);
            receipt.Property(r => r.BusinessRefType).HasMaxLength(30);
            receipt.Property(r => r.Amount).HasPrecision(18, 2);
            receipt.Property(r => r.Currency).HasColumnType("char(3)");
            receipt.Property(r => r.Narration).HasMaxLength(200);
            receipt.Property(r => r.ReversalReason).HasMaxLength(500);
            receipt.Property(r => r.ProductCode).HasMaxLength(15);
            receipt.Property(r => r.OrgNodeCode).HasMaxLength(15);
            receipt.HasMany(r => r.Allocations).WithOne().HasForeignKey(a => new { a.TenantId, a.ReceiptId });
            receipt.Navigation(r => r.Allocations).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<ReceiptAllocation>(allocation =>
        {
            allocation.ToTable("receipt_allocation");
            allocation.HasKey(a => new { a.TenantId, a.Id });
            allocation.HasAuditColumns(updatable: false);
            allocation.Property(a => a.InvoiceNumber).HasMaxLength(20);
            allocation.Property(a => a.SourceDomain).HasMaxLength(10);
            allocation.Property(a => a.Amount).HasPrecision(18, 2);
            allocation.Property(a => a.Currency).HasColumnType("char(3)");
        });

        // BIL-006 (V0182): payers' credits and their movements, insert-only (no row version, no update columns).
        modelBuilder.Entity<PayerCredit>(credit =>
        {
            credit.ToTable("payer_credit");
            credit.HasKey(c => new { c.TenantId, c.Id });
            credit.HasAuditColumns(updatable: false);
            credit.Ignore(c => c.DomainEvents);
            credit.Ignore(c => c.HasChanges);
            credit.Ignore(c => c.RowVersion);
            credit.Ignore(c => c.Balance);
            credit.Ignore(c => c.Reversed);
            credit.Ignore(c => c.RefundHeld);
            credit.Ignore(c => c.StandingAllocations);
            credit.Property(c => c.SourceBillingAccountId).HasColumnName("source_billing_account_id");
            credit.Property(c => c.PaymentRef).HasMaxLength(25);
            credit.Property(c => c.Amount).HasPrecision(18, 2);
            credit.Property(c => c.Currency).HasColumnType("char(3)");
            credit.Property(c => c.ProductCode).HasMaxLength(15);
            credit.Property(c => c.OrgNodeCode).HasMaxLength(15);
            credit.HasMany(c => c.Movements).WithOne().HasForeignKey(m => new { m.TenantId, m.CreditId });
            credit.Navigation(c => c.Movements).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<PayerCreditMovement>(movement =>
        {
            movement.ToTable("payer_credit_movement");
            movement.HasKey(m => new { m.TenantId, m.Id });
            movement.HasAuditColumns(updatable: false);
            movement.Ignore(m => m.Signed);
            movement.Property(m => m.Kind).HasConversion(new UpperCaseEnumConverter<PayerCreditMovementKind>()).HasMaxLength(20);
            movement.Property(m => m.Amount).HasPrecision(18, 2);
            movement.Property(m => m.Currency).HasColumnType("char(3)");
            movement.Property(m => m.InvoiceNumber).HasMaxLength(20);
            movement.Property(m => m.Reason).HasMaxLength(500);

            // So the refund request is inserted before the movement that holds its amount (fk_payer_credit_movement_refund).
            movement.HasOne<RefundRequest>().WithMany().HasForeignKey(m => new { m.TenantId, m.RefundRequestId });
        });

        // GEN-010 (V0178): co-insurers' payable entries, insert-only (no row version, no update columns).
        // GEN-011 (V0189): co-insurers' claim shares, insert-only (no row version, no update columns).
        modelBuilder.Entity<CoInsurerClaimShare>(entry =>
        {
            entry.ToTable("co_insurer_claim_share");
            entry.HasKey(e => new { e.TenantId, e.Id });
            // The follower's invoice is issued in the same transaction, so EF inserts it first.
            entry.HasOne<Invoice>().WithMany().HasForeignKey(e => new { e.TenantId, e.InvoiceId }).IsRequired(false);
            entry.HasAuditColumns(updatable: false);
            entry.Ignore(e => e.DomainEvents);
            entry.Ignore(e => e.HasChanges);
            entry.Ignore(e => e.RowVersion);
            entry.Property(e => e.Direction).HasConversion(new UpperCaseEnumConverter<CoInsurerClaimShareDirection>()).HasMaxLength(12);
            entry.Property(e => e.EntryType).HasConversion(new UpperCaseEnumConverter<CoInsurerClaimShareEntryType>()).HasMaxLength(15);
            entry.Property(e => e.SourceDomain).HasMaxLength(10);
            entry.Property(e => e.ClaimNumber).HasMaxLength(25);
            entry.Property(e => e.SharePct).HasPrecision(7, 4);
            entry.Property(e => e.AmountAt100).HasColumnName("amount_at_100").HasPrecision(18, 2);
            entry.Property(e => e.Amount).HasPrecision(18, 2);
            entry.Property(e => e.Currency).HasColumnType("char(3)");
            entry.Property(e => e.ProductCode).HasMaxLength(15);
            entry.Property(e => e.OrgNodeCode).HasMaxLength(15);
        });

        modelBuilder.Entity<CoInsurerPayable>(entry =>
        {
            entry.ToTable("co_insurer_payable");
            entry.HasKey(e => new { e.TenantId, e.Id });
            entry.HasAuditColumns(updatable: false);
            entry.Ignore(e => e.DomainEvents);
            entry.Ignore(e => e.HasChanges);
            entry.Ignore(e => e.RowVersion);
            entry.Property(e => e.SourceDomain).HasMaxLength(10);
            entry.Property(e => e.EntryType).HasConversion(new UpperCaseEnumConverter<CoInsurerPayableEntryType>()).HasMaxLength(20);
            entry.Property(e => e.SharePct).HasPrecision(7, 4);
            entry.Property(e => e.LeadFeePct).HasPrecision(7, 4);
            entry.Property(e => e.PremiumShare).HasPrecision(18, 2);
            entry.Property(e => e.CommissionShare).HasPrecision(18, 2);
            entry.Property(e => e.LeadFee).HasPrecision(18, 2);
            entry.Property(e => e.Amount).HasPrecision(18, 2);
            entry.Property(e => e.Currency).HasColumnType("char(3)");
            entry.Property(e => e.ProductCode).HasMaxLength(15);
            entry.Property(e => e.OrgNodeCode).HasMaxLength(15);
        });

        modelBuilder.Entity<RefundRequest>(refund =>
        {
            refund.ToTable("refund_request");
            refund.HasKey(r => new { r.TenantId, r.Id });
            refund.HasAuditColumns();
            refund.Ignore(r => r.DomainEvents);
            refund.Ignore(r => r.HasChanges);
            refund.Property(r => r.Amount).HasPrecision(18, 2);
            refund.Property(r => r.Currency).HasColumnType("char(3)");
            refund.Property(r => r.ReasonCode).HasMaxLength(15);
            refund.Property(r => r.PayeeBankHash).HasMaxLength(64);
            refund.Ignore(r => r.SubjectHash);
            refund.Ignore(r => r.RetrySubjectHash);
            refund.Property(r => r.FailedPaymentRef).HasMaxLength(25);
            refund.Property(r => r.FailureReason).HasMaxLength(200);
            refund.Property(r => r.RetryPayeeBankHash).HasMaxLength(64);
            refund.Property(r => r.RetryReason).HasMaxLength(200);
            refund.Property(r => r.CancelReason).HasMaxLength(200);
            refund.Property(r => r.Status).HasConversion(new UpperCaseEnumConverter<RefundStatus>()).HasMaxLength(15);
        });
    }
}
