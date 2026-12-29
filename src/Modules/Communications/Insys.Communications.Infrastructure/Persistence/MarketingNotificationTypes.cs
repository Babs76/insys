/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Communications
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
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Communications.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Communications.Infrastructure.Persistence;

/// <summary>
/// The consent purpose of a marketing notification type in force (SAL-010, SAL-012), for Sales campaigns, read on Communications' own connection. It picks the
/// type's latest version in force, as the queue does (<c>CommunicationCodes.Type</c>).
/// </summary>
internal sealed class MarketingNotificationTypes([FromKeyedServices(CommunicationsDbContext.SchemaName)] NpgsqlDataSource dataSource) : IMarketingNotificationTypes
{
    public async Task<string?> ConsentPurpose(Guid tenantId, string typeCode, DateOnly day, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT CASE WHEN category = @marketing THEN consent_purpose END FROM communication.cfg_notification_types
            WHERE tenant_id = @t AND type_code = @code AND record_status = ANY(@statuses) AND effective_from <= @day AND (effective_to IS NULL OR effective_to > @day)
            ORDER BY version DESC LIMIT 1
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("code", typeCode);
        command.Parameters.AddWithValue("marketing", NotificationCategories.Marketing);
        command.Parameters.AddWithValue("statuses", StaticLifecycle.Configuration.InForce);
        command.Parameters.AddWithValue("day", day);
        var purpose = await command.ExecuteScalarAsync(cancellationToken) as string;
        await transaction.CommitAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(purpose) ? null : purpose;
    }
}
