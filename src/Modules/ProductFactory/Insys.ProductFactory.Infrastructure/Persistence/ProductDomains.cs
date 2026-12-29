/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : ProductFactory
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
using Insys.ProductFactory.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.ProductFactory.Infrastructure.Persistence;

/// <summary>Each product code's domain, by its latest version in any status, read on the Product Factory's own connection.</summary>
internal sealed class ProductDomains([FromKeyedServices(ProductFactoryDbContext.SchemaName)] NpgsqlDataSource dataSource) : IProductDomains
{
    public async Task<IReadOnlyDictionary<string, string>> DomainsOf(Guid tenantId, IReadOnlyCollection<string> productCodes, CancellationToken cancellationToken)
    {
        var domains = new Dictionary<string, string>(StringComparer.Ordinal);
        if (productCodes.Count == 0)
        {
            return domains;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT DISTINCT ON (product_code) product_code, domain FROM product.cfg_product_definitions_and_versions
            WHERE (tenant_id = @t OR tenant_id IS NULL) AND product_code = ANY(@codes) ORDER BY product_code, version DESC
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("codes", productCodes.ToArray());
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                domains[reader.GetString(0)] = reader.GetString(1);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return domains;
    }
}

/// <summary>The product taxonomy's classes and each product version's class (SAL-007), read on the Product Factory's own connection.</summary>
internal sealed class ProductClasses([FromKeyedServices(ProductFactoryDbContext.SchemaName)] NpgsqlDataSource dataSource) : IProductClasses
{
    public async Task<bool> InTaxonomy(Guid tenantId, string classCode, DateOnly day, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT 1 FROM product.ref_product_taxonomy
                           WHERE tenant_id = @t AND (class_code = @c OR family_code = @c) AND record_status = ANY(@statuses)
                             AND effective_from <= @day AND (effective_to IS NULL OR effective_to > @day))
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("c", classCode);
        command.Parameters.AddWithValue("statuses", BuildingBlocks.Infrastructure.StaticData.StaticLifecycle.Reference.InForce);
        command.Parameters.AddWithValue("day", day);
        var found = (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
        await transaction.CommitAsync(cancellationToken);
        return found;
    }

    public async Task<string?> ClassOf(Guid tenantId, string productCode, int version, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT coalesce(class_code, family_code, domain) FROM product.cfg_product_definitions_and_versions
            WHERE tenant_id = @t AND code = @c AND version = @v LIMIT 1
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("c", productCode);
        command.Parameters.AddWithValue("v", version);
        var line = await command.ExecuteScalarAsync(cancellationToken) as string;
        await transaction.CommitAsync(cancellationToken);
        return line;
    }
}
