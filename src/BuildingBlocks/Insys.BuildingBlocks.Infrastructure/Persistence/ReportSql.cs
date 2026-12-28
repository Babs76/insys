/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Infrastructure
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
using Insys.BuildingBlocks.Contracts.Reports;
using Npgsql;

namespace Insys.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// A module's report query (Ade, 28 November 2026): on the module's own connection and role, in a read-only transaction with the tenant set,
/// as any of its reads. The SQL selects the report's columns in order and ends with LIMIT @max; each value comes back as text, a long, a decimal,
/// a date or null, as the contract carries them.
/// </summary>
public static class ReportSql
{
    public static async Task<ReportRows> Rows(NpgsqlDataSource dataSource, ReportQuery query, string sql, Action<NpgsqlCommand> parameters, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
        {
            await readOnly.ExecuteNonQueryAsync(cancellationToken);
        }

        await TenantSession.SetTenant(connection, transaction, query.TenantId, cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("t", query.TenantId);
        command.Parameters.AddWithValue("max", query.MaxRows);
        parameters(command);
        var rows = new List<IReadOnlyList<object?>>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new object?[reader.FieldCount];
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    // By the column's database type, not the provider's default CLR type: a module's data source may map dates to another
                    // library's types (NodaTime), which would not serialise as yyyy-MM-dd.
                    // The type's name without its modifiers: Npgsql gives numeric(18,2) and character varying(30).
                    var type = reader.GetDataTypeName(i) is var name && name.IndexOf('(', StringComparison.Ordinal) is var at and >= 0 ? name[..at] : reader.GetDataTypeName(i);
                    row[i] = reader.IsDBNull(i) ? null : type switch
                    {
                        "date" => reader.GetFieldValue<DateOnly>(i),
                        "timestamp with time zone" => reader.GetFieldValue<DateTimeOffset>(i),
                        "smallint" or "integer" or "bigint" => reader.GetFieldValue<long>(i),
                        "numeric" => reader.GetFieldValue<decimal>(i),
                        "boolean" => reader.GetFieldValue<bool>(i),
                        _ => reader.GetFieldValue<string>(i).Trim(),
                    };
                }

                rows.Add(row);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new ReportRows(rows);
    }
}
