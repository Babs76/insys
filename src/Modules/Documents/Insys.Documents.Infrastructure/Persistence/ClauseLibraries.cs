/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Documents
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
using System.Text.Json;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Documents.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Documents.Infrastructure.Persistence;

/// <summary>
/// The clause library in force on a day (DOC-007), in the current tenant, read on the Documents module's own connection so any module may ask
/// (General chooses a quote's clauses from it; Documents prints them).
/// </summary>
internal sealed class ClauseLibraries([FromKeyedServices(DocumentsDbContext.SchemaName)] NpgsqlDataSource dataSource, ITenantContext tenant) : IClauseLibrary
{
    private const string InForceSql = """
        SELECT DISTINCT ON (clause_code) clause_code, version, title, wordings::text, products, mandatory_products, manuscript
        FROM document.cfg_clause_library
        WHERE tenant_id = @t AND record_status = ANY(@inForce) AND effective_from <= @day AND (effective_to IS NULL OR effective_to > @day)
        """;

    public Task<IReadOnlyList<LibraryClause>> ForProduct(string productCode, DateOnly day, CancellationToken cancellationToken) =>
        Read($"{InForceSql} AND @product = ANY(products) ORDER BY clause_code, version DESC", day, cancellationToken, ("product", productCode));

    public async Task<IReadOnlyList<LibraryClause>> InForce(IReadOnlyCollection<string> clauseCodes, DateOnly day, CancellationToken cancellationToken) =>
        clauseCodes.Count == 0 ? [] : await Read($"{InForceSql} AND clause_code = ANY(@codes) ORDER BY clause_code, version DESC", day, cancellationToken, ("codes", clauseCodes.ToArray()));

    private async Task<IReadOnlyList<LibraryClause>> Read(string sql, DateOnly day, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        var tenantId = tenant.RequireTenantId();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("inForce", StaticLifecycle.Configuration.InForce);
        command.Parameters.AddWithValue("day", day);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var clauses = new List<LibraryClause>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                clauses.Add(new LibraryClause(reader.GetString(0), reader.GetInt32(1), reader.GetString(2), Wordings(reader.GetString(3)), reader.GetFieldValue<string[]>(4),
                    reader.IsDBNull(5) ? [] : reader.GetFieldValue<string[]>(5), reader.GetBoolean(6)));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return clauses;
    }

    /// <summary>The wordings by language; a language whose entry isn't a title (and text) is left out (the validator refuses it on submission).</summary>
    public static IReadOnlyDictionary<string, ClauseWording> Wordings(string json)
    {
        var wordings = new Dictionary<string, ClauseWording>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return wordings;
        }

        foreach (var language in document.RootElement.EnumerateObject())
        {
            if (language.Value.ValueKind == JsonValueKind.Object && language.Value.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
            {
                var text = language.Value.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                wordings[language.Name] = new ClauseWording(title.GetString()!, string.IsNullOrWhiteSpace(text) ? null : text);
            }
        }

        return wordings;
    }
}
