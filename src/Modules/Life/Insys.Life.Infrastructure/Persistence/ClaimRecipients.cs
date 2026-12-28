/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Life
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
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.Life.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Life.Infrastructure.Persistence;

/// <summary>A Life claim's notices go to its claimant (communications §6.3).</summary>
internal sealed class LifeClaimRecipients([FromKeyedServices(LifeDbContext.SchemaName)] NpgsqlDataSource dataSource) : ILifeClaimRecipients
{
    public Task<NoticeRecipient?> ForClaim(Guid tenantId, Guid claimId, CancellationToken cancellationToken) =>
        TenantReads.First(dataSource, tenantId, """
            SELECT claimant_party_id, coalesce(claim_number, ''), product_code, org_node_code FROM life.claim WHERE tenant_id = @t AND id = @id
            """, r => new NoticeRecipient(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3)),
            cancellationToken, ("t", tenantId), ("id", claimId));
}

/// <summary>IClaimLineSource (OQ-196): a Life claim is one of life.claim.</summary>
internal sealed class LifeClaimLines([FromKeyedServices(LifeDbContext.SchemaName)] NpgsqlDataSource dataSource) : ClaimsFramework.Contracts.IClaimLineSource
{
    public string Line => ClaimsFramework.Contracts.ClaimLines.Life;

    public async Task<bool> Holds(Guid tenantId, Guid claimId, CancellationToken cancellationToken) =>
        await TenantReads.First(dataSource, tenantId, "SELECT 1 FROM life.claim WHERE tenant_id = @t AND id = @id", _ => Line, cancellationToken,
            ("t", tenantId), ("id", claimId)) is not null;
}

/// <summary>ILifeSalesRecords (A-001 note (b)): a proposal, for Sales' links.</summary>
internal sealed class LifeSalesRecords([FromKeyedServices(LifeDbContext.SchemaName)] NpgsqlDataSource dataSource) : ILifeSalesRecords
{
    public Task<LifeProposalRecord?> Proposal(Guid tenantId, Guid proposalId, CancellationToken cancellationToken) =>
        TenantReads.First(dataSource, tenantId, """
            SELECT id, proposal_number, applicant_party_id, product_code, status FROM life.proposal WHERE tenant_id = @t AND id = @id
            """, r => new LifeProposalRecord(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3), r.GetString(4)),
            cancellationToken, ("t", tenantId), ("id", proposalId));
}
