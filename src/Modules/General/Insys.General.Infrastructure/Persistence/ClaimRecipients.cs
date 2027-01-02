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
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.General.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.General.Infrastructure.Persistence;

/// <summary>A General claim's notices go to its policy's policyholder (communications §6.3).</summary>
internal sealed class GeneralClaimRecipients([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource) : IGeneralClaimRecipients
{
    public Task<NoticeRecipient?> ForClaim(Guid tenantId, Guid claimId, CancellationToken cancellationToken) =>
        TenantReads.First(dataSource, tenantId, """
            SELECT p.policyholder_party_id, coalesce(c.claim_number, ''), coalesce(c.product_code, p.product_code), c.org_node_code
            FROM general.claim c JOIN general.policy p ON p.tenant_id = c.tenant_id AND p.id = c.policy_id
            WHERE c.tenant_id = @t AND c.id = @id
            """, r => new NoticeRecipient(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3)),
            cancellationToken, ("t", tenantId), ("id", claimId));
}

/// <summary>IClaimLineSource (OQ-196): a General claim is one of general.claim.</summary>
internal sealed class GeneralClaimLines([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource) : ClaimsFramework.Contracts.IClaimLineSource
{
    public string Line => ClaimsFramework.Contracts.ClaimLines.General;

    public async Task<bool> Holds(Guid tenantId, Guid claimId, CancellationToken cancellationToken) =>
        await TenantReads.First(dataSource, tenantId, "SELECT 1 FROM general.claim WHERE tenant_id = @t AND id = @id", _ => Line, cancellationToken,
            ("t", tenantId), ("id", claimId)) is not null;
}

/// <summary>IGeneralSalesRecords (A-001 note (b)): a quote version and a policy with the quote it was issued from, for Sales' links.</summary>
internal sealed class GeneralSalesRecords([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource) : IGeneralSalesRecords
{
    public Task<GeneralQuoteRecord?> Quote(Guid tenantId, Guid quoteId, CancellationToken cancellationToken) =>
        TenantReads.First(dataSource, tenantId, """
            SELECT id, quote_number, quote_version, proposer_party_id, product_code, status FROM general.quote WHERE tenant_id = @t AND id = @id
            """, r => new GeneralQuoteRecord(r.GetGuid(0), r.GetString(1), r.GetInt16(2), r.GetGuid(3), r.GetString(4), r.GetString(5)),
            cancellationToken, ("t", tenantId), ("id", quoteId));

    public Task<GeneralPolicyRecord?> Policy(Guid tenantId, Guid policyId, CancellationToken cancellationToken) =>
        TenantReads.First(dataSource, tenantId, """
            SELECT p.id, p.policy_number, p.policyholder_party_id, p.product_code, p.annual_premium, p.currency, p.quote_id, q.quote_number
            FROM general.policy p LEFT JOIN general.quote q ON q.tenant_id = p.tenant_id AND q.id = p.quote_id
            WHERE p.tenant_id = @t AND p.id = @id
            """, r => new GeneralPolicyRecord(r.GetGuid(0), r.GetString(1), r.GetGuid(2), r.GetString(3), r.GetDecimal(4), r.GetString(5).Trim(),
                r.IsDBNull(6) ? null : r.GetGuid(6), r.IsDBNull(7) ? null : r.GetString(7)),
            cancellationToken, ("t", tenantId), ("id", policyId));
}

/// <summary>IGeneralCoInsurance (A-001 note (c), GEN-009): a policy's co-insurance versions with their co-insurers, read in the tenant on General's own connection.</summary>
internal sealed class GeneralCoInsuranceRecords([FromKeyedServices(GeneralDbContext.SchemaName)] NpgsqlDataSource dataSource) : IGeneralCoInsurance
{
    public async Task<IReadOnlyList<GeneralCoInsurance>> Versions(Guid tenantId, Guid policyId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT v.id, v.effective_from, v.own_role, v.own_share_pct, v.endorsement_id, v.sequence, c.party_id, c.role, c.share_pct, v.lead_fee_pct,
                   v.commission_on_own_share
            FROM general.policy_co_insurance v JOIN general.policy_co_insurer c ON c.tenant_id = v.tenant_id AND c.arrangement_id = v.id
            WHERE v.tenant_id = @t AND v.policy_id = @p
            ORDER BY v.effective_from, v.sequence, (c.role = 'LEAD') DESC, c.share_pct DESC, c.party_id
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("p", policyId);
        var versions = new List<(Guid Id, GeneralCoInsurance Version, List<GeneralCoInsurer> CoInsurers)>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                if (versions.Count == 0 || versions[^1].Id != id)
                {
                    var coInsurers = new List<GeneralCoInsurer>();
                    versions.Add((id, new GeneralCoInsurance(reader.GetFieldValue<DateOnly>(1), reader.GetString(2), reader.GetDecimal(3), coInsurers,
                        reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetInt32(5), reader.GetDecimal(9), reader.GetBoolean(10)), coInsurers));
                }

                versions[^1].CoInsurers.Add(new GeneralCoInsurer(reader.GetGuid(6), reader.GetString(7), reader.GetDecimal(8)));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return versions.Select(v => v.Version).ToList();
    }

    public async Task<GeneralCoInsurance?> InEffect(Guid tenantId, Guid policyId, DateOnly day, CancellationToken cancellationToken) =>
        GeneralCoInsurance.InEffectOn(await Versions(tenantId, policyId, cancellationToken), day);
}
