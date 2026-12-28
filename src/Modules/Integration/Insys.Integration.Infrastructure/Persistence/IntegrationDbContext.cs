/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Integration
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
using Insys.Integration.Domain.DeadLetters;
using Insys.Integration.Domain.Webhooks;
using Insys.Integration.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;

namespace Insys.Integration.Infrastructure.Persistence;

/// <summary>
/// The Integration module's context. Maps only the integration schema. The platform tables in this schema used by
/// every module (idempotency_key and inbox_message) are written by the building blocks with SQL, not mapped here.
/// </summary>
public sealed class IntegrationDbContext(DbContextOptions<IntegrationDbContext> options, ModuleDbContextDependencies dependencies)
    : ModuleDbContext(options, dependencies)
{
    public const string SchemaName = "integration";

    public override string Schema => SchemaName;

    /// <summary>The integration schema and the portal and partner channel configuration (channel), which has no module of its own (ADR-002).</summary>
    public override IReadOnlyCollection<string> OwnedSchemas => [SchemaName, "channel"];

    public DbSet<DeadLetter> DeadLetters => Set<DeadLetter>();

    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        IntegrationStaticData.Configure(modelBuilder);
        modelBuilder.Entity<DeadLetter>(entity =>
        {
            entity.ToTable("dead_letter_message");
            entity.HasKey(d => new { d.TenantId, d.Id });
            entity.HasAuditColumns();
            entity.Ignore(d => d.DomainEvents);
            entity.Ignore(d => d.HasChanges);
            entity.Property(d => d.Source).HasColumnName("source").HasMaxLength(60)
                .HasConversion(v => v.Value, v => new Source(v));
            entity.Property(d => d.MessageRef).HasColumnName("message_id").HasMaxLength(80)
                .HasConversion(v => v.Value, v => new MessageRef(v));
            entity.Property(d => d.Payload).HasColumnType("jsonb");
            entity.Property(d => d.Error).HasColumnName("error")
                .HasConversion(v => v.Value, v => new DeliveryError(v));
            entity.Ignore(d => d.Status);

            // DE-007 (V0154): the discard's reason, and a money message's request for a second person's approval.
            entity.Property(d => d.DiscardReason).HasColumnName("discard_reason").HasMaxLength(DeadLetter.MaxReasonLength);
            entity.Property(d => d.DiscardRequestedBy).HasColumnName("discard_requested_by");
            entity.Property(d => d.DiscardRequestedAt).HasColumnName("discard_requested_at");
            entity.Property(d => d.DiscardSubjectHash).HasColumnName("discard_subject_hash").HasMaxLength(64);
            entity.Property(d => d.DiscardApprovedBy).HasColumnName("discard_approved_by");

            // Stored as upper-case codes (the schema's enum convention); NULL while dead-lettered.
            entity.Property(d => d.Resolution).HasColumnName("resolution").HasMaxLength(20)
                .HasConversion(v => v == DeadLetterResolution.Replayed ? "REPLAYED" : "DISCARDED",
                               v => v == "REPLAYED" ? DeadLetterResolution.Replayed : DeadLetterResolution.Discarded);
        });

        modelBuilder.Entity<WebhookDelivery>(entity =>
        {
            entity.ToTable("webhook_delivery");
            entity.HasKey(d => new { d.TenantId, d.Id });
            entity.HasAuditColumns();
            entity.Ignore(d => d.DomainEvents);
            entity.Ignore(d => d.HasChanges);
            entity.Ignore(d => d.LastAttempt);
            entity.Property(d => d.SubscriptionId).HasMaxLength(20);
            entity.Property(d => d.EventType).HasMaxLength(80);
            entity.Property(d => d.Payload).HasColumnType("jsonb");
            entity.Property(d => d.Attempt).HasColumnType("smallint");
            entity.Property(d => d.HttpStatus).HasColumnType("smallint");
            entity.Property(d => d.Status).HasConversion(new UpperCaseEnumConverter<WebhookDeliveryStatus>()).HasMaxLength(12);
        });
    }
}
