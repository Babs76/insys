/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Finance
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
using Insys.Finance.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Finance.Infrastructure.Persistence;

/// <summary>
/// X1 (Ade, 2 January 2027): the spot rate in force on a business date, for other modules, on Finance's own connection and role, under the
/// tenant's row-level security (a tenant sees the platform's rows and its own, never another tenant's). The same rule as posting's rate
/// (PostingConfiguration.Rate): the versions in force on the day, the latest rate date on or before it, a tenant's row first on a tie. Direct only (OQ-239).
/// </summary>
internal sealed class ExchangeRates([FromKeyedServices(FinanceDbContext.SchemaName)] NpgsqlDataSource dataSource) : IExchangeRates
{
    public async Task<SpotRate?> Spot(Guid tenantId, string fromCurrency, string toCurrency, DateOnly businessDate, CancellationToken cancellationToken)
    {
        if (string.Equals(fromCurrency, toCurrency, StringComparison.Ordinal))
        {
            return new SpotRate(fromCurrency, toCurrency, 1m, businessDate, "IDENTITY");
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT rate, rate_date, source FROM finance.ref_exchange_rates_and_rate_types
            WHERE rate_type = 'SPOT' AND from_currency = @from AND to_currency = @to AND rate_date <= @day
              AND (tenant_id IS NULL OR tenant_id = @t)
              AND record_status = ANY(@inForce) AND effective_from <= @day AND (effective_to IS NULL OR effective_to > @day)
            ORDER BY rate_date DESC, (tenant_id IS NOT NULL) DESC
            LIMIT 1
            """, connection, transaction);
        command.Parameters.AddWithValue("from", fromCurrency);
        command.Parameters.AddWithValue("to", toCurrency);
        command.Parameters.AddWithValue("day", businessDate);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("inForce", StaticLifecycle.Reference.InForce);
        SpotRate? rate = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                rate = new SpotRate(fromCurrency, toCurrency, reader.GetDecimal(0), reader.GetFieldValue<DateOnly>(1), reader.GetString(2));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return rate;
    }

    public async Task<ConvertedAmount?> Convert(Guid tenantId, decimal amount, string fromCurrency, string toCurrency, DateOnly businessDate,
        CancellationToken cancellationToken) =>
        await Spot(tenantId, fromCurrency, toCurrency, businessDate, cancellationToken) is { } rate
            ? new ConvertedAmount(amount * rate.Rate, toCurrency, rate)
            : null;
}
