/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : General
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
using Insys.Workflow.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.General.Infrastructure.Persistence;

/// <summary>The scope of the General records approvals are about (F103): an endorsement's policy, a claim's settlement and reopen (CLM-011), and a non-renewal's policy.</summary>
internal sealed class GeneralApprovalScopes([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource) : IApprovalScopeSource
{
    public bool Covers(string businessRefType) => Sql(businessRefType) is not null;

    public async Task<RecordScope?> ScopeOf(Guid tenantId, string businessRefType, Guid businessRefId, CancellationToken cancellationToken) =>
        Sql(businessRefType) is { } sql && await RecordScopeReader.Read(dataSource, tenantId, sql, businessRefId, cancellationToken) is { } scope
            ? new RecordScope(scope.Product, scope.OrgNode)
            : null;

    private static string? Sql(string businessRefType) => businessRefType switch
    {
        Contracts.GeneralApprovals.EndorsementBusinessRefType => """
            SELECT p.product_code, p.org_node_code FROM general.endorsement e JOIN general.policy p ON p.tenant_id = e.tenant_id AND p.id = e.policy_id WHERE e.id = @id
            """,
        Contracts.GeneralApprovals.SettlementBusinessRefType or Contracts.GeneralApprovals.ReopenBusinessRefType => """
            SELECT product_code, org_node_code FROM general.claim WHERE id = @id
            """,
        // A non-renewal is about its policy (F103, OQ-176).
        // Scope batch 4 (F103): processes about a quote (a referral) and about a retention case (its policy).
        Contracts.GeneralReferrals.BusinessRefType => "SELECT product_code, org_node_code FROM general.quote WHERE id = @id",
        // DE-045: an accepted proposal's "issue the policy" task follows its quote.
        Contracts.GeneralProposalTasks.BusinessRefType => """
            SELECT q.product_code, q.org_node_code FROM general.proposal p JOIN general.quote q ON q.tenant_id = p.tenant_id AND q.id = p.quote_id WHERE p.id = @id
            """,
        "GENERAL_RETENTION_CASE" => """
            SELECT p.product_code, p.org_node_code FROM general.retention_case r JOIN general.policy p ON p.tenant_id = r.tenant_id AND p.id = r.policy_id WHERE r.id = @id
            """,
        Contracts.GeneralApprovals.NonRenewalBusinessRefType => """
            SELECT p.product_code, p.org_node_code FROM general.renewal r JOIN general.policy p ON p.tenant_id = r.tenant_id AND p.id = r.policy_id WHERE r.id = @id
            """,
        _ => null,
    };
}
