/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Tenancy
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
using System.Security.Cryptography.X509Certificates;
using Insys.BuildingBlocks.Infrastructure.Readiness;
using Insys.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Tenancy.Infrastructure.Persistence;

/// <summary>
/// DOC-005: the tenant's signing credential in force at an instant (tenant.signing_credential, V0186), read in the tenant on this module's own connection,
/// so row-level security keeps every other tenant's out: the latest approved, not withdrawn, whose certificate is valid then.
/// </summary>
internal sealed class TenantSigningCredentialsQuery([FromKeyedServices(TenancyDbContext.SchemaName)] NpgsqlDataSource dataSource) : ITenantSigningCredentials
{
    public Task<TenantSigningCredential?> InForce(Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken) =>
        ReadinessSql.InTenant<TenantSigningCredential?>(dataSource, tenantId, async (connection, transaction) =>
        {
            await using var command = new NpgsqlCommand("""
                SELECT id, key_ref, certificate FROM tenant.signing_credential
                WHERE tenant_id = @t AND status = 'APPROVED' AND not_before <= @at AND @at < not_after
                ORDER BY approved_at DESC LIMIT 1
                """, connection, transaction);
            command.Parameters.AddWithValue("t", tenantId);
            command.Parameters.AddWithValue("at", at);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            var der = reader.GetFieldValue<byte[]>(2);
            using var certificate = X509CertificateLoader.LoadCertificate(der);
            return new TenantSigningCredential(reader.GetGuid(0), reader.GetString(1), der, certificate.GetNameInfo(X509NameType.SimpleName, false));
        }, cancellationToken);
}
