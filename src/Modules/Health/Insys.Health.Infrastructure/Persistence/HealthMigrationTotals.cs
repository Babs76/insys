/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Health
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
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Health.Infrastructure.Persistence;

/// <summary>What this module loaded of a migration batch (B-013).</summary>
internal sealed class HealthMigrationTotals([FromKeyedServices(HealthDbContext.SchemaName)] NpgsqlDataSource dataSource) : IMigrationTotals
{
    public Task<IReadOnlyList<MigrationTotal>> For(Guid tenantId, string batchCode, CancellationToken cancellationToken) =>
        MigrationTotalsReader.Read(dataSource, tenantId, batchCode, """
        SELECT 'HEALTH_MEMBERSHIP', count(*), NULL::numeric, NULL::text FROM health.membership WHERE migration_batch = @batch HAVING count(*) > 0
        UNION ALL SELECT 'HEALTH_ACCUMULATOR', count(*), sum(a.used_amount), m.currency::text FROM health.benefit_accumulator a JOIN health.membership m ON m.tenant_id = a.tenant_id AND m.id = a.membership_id WHERE a.migration_batch = @batch GROUP BY m.currency
        UNION ALL SELECT 'HEALTH_OPEN_CLAIM', count(*), sum(total_claimed), currency::text FROM health.medical_claim WHERE migration_batch = @batch GROUP BY currency
        """, cancellationToken);
}

/// <summary>This module's policies, for an approved export (OQ-158).</summary>
internal sealed class HealthPolicyExport([FromKeyedServices(HealthDbContext.SchemaName)] NpgsqlDataSource dataSource) : IPolicyExportRows
{
    public string Domain => "HEALTH";

    public Task<IReadOnlyList<PolicyExportRow>> All(Guid tenantId, AccessScope scope, CancellationToken cancellationToken) =>
        PolicyExportReader.Read(dataSource, tenantId, Domain, "SELECT member_number, product_code, principal_party_id, status, start_date, end_date, currency FROM health.membership", "product_code", "org_node_code", scope, cancellationToken);
}
