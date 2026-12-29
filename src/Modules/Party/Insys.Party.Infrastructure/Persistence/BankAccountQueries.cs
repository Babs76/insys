/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Party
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
using Insys.BuildingBlocks.Application.Security;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.Party.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Party.Infrastructure.Persistence;

/// <summary>Bank accounts, birth dates and preferred languages for other modules, on the Party module's own connection: status, hash and last four digits.</summary>
internal sealed class BankAccountQueries([FromKeyedServices(PartyDbContext.SchemaName)] NpgsqlDataSource dataSource, IFieldProtector protector)
    : IBankAccounts, IBankAccountDetails, IPersonFacts, IPartyLanguage, IPartyDirectory, IPartyContacts, IPartyConsent, IPartySegments
{
    private const string Columns =
        "id, party_id, currency, status, account_number_hash, account_number_last4, account_number_enc, bank_code, branch_code, account_holder_name, account_type";

    public async Task<BankAccountRef?> Get(Guid tenantId, Guid bankAccountId, CancellationToken cancellationToken) =>
        await Read(tenantId, bankAccountId, r => new BankAccountRef(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)),
            cancellationToken);

    public async Task<PayeeAccountDetails?> ForPayment(Guid tenantId, Guid bankAccountId, CancellationToken cancellationToken) =>
        await Read(tenantId, bankAccountId, r => r.GetString(3) == "ACTIVE"
            ? new PayeeAccountDetails(protector.Unprotect(r.GetFieldValue<byte[]>(6)), r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8), r.GetString(9),
                r.GetString(10), r.GetString(2))
            : null, cancellationToken);

    public async Task<BankAccountRef?> Current(Guid tenantId, Guid partyId, string currency, CancellationToken cancellationToken) =>
        await Query(tenantId, $"SELECT {Columns} FROM party.bank_account WHERE tenant_id = @t AND party_id = @id AND currency = @c AND status = 'ACTIVE'", partyId,
            r => new BankAccountRef(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)), cancellationToken, ("c", currency));

    public async Task<DateOnly?> BirthDate(Guid tenantId, Guid partyId, CancellationToken cancellationToken) =>
        (await Query(tenantId, "SELECT birth_date FROM party.individual WHERE tenant_id = @t AND party_id = @id", partyId,
            r => (object)r.GetFieldValue<DateOnly>(0), cancellationToken)) as DateOnly?;

    public async Task<string?> GenderCode(Guid tenantId, Guid partyId, CancellationToken cancellationToken) =>
        await Query(tenantId, "SELECT gender_code FROM party.individual WHERE tenant_id = @t AND party_id = @id AND gender_code IS NOT NULL", partyId,
            r => (object)r.GetString(0), cancellationToken) as string;

    public async Task<bool> Exists(Guid tenantId, Guid partyId, CancellationToken cancellationToken) =>
        await Query(tenantId, "SELECT id FROM party.party WHERE tenant_id = @t AND id = @id AND merged_into_id IS NULL", partyId, r => (object)r.GetGuid(0),
            cancellationToken) is not null;

    public async Task<bool> HoldsRole(Guid tenantId, Guid partyId, string roleCode, DateOnly day, CancellationToken cancellationToken) =>
        await Query(tenantId, """
            SELECT r.id FROM party.party_role r JOIN party.party p ON p.tenant_id = r.tenant_id AND p.id = r.party_id AND p.merged_into_id IS NULL
            WHERE r.tenant_id = @t AND r.party_id = @id AND r.role_code = @role AND r.valid_from <= @day AND (r.valid_to IS NULL OR r.valid_to > @day)
            LIMIT 1
            """, partyId, r => (object)r.GetGuid(0), cancellationToken, ("role", roleCode), ("day", day)) is not null;

    public async Task<string?> CountryOf(Guid tenantId, Guid partyId, CancellationToken cancellationToken) =>
        (await Query(tenantId, """
            SELECT coalesce((SELECT a.country FROM party.address a WHERE a.tenant_id = @t AND a.party_id = @id AND a.valid_to IS NULL ORDER BY a.valid_from DESC, a.id DESC LIMIT 1),
                            (SELECT i.nationality FROM party.individual i WHERE i.tenant_id = @t AND i.party_id = @id))
            """, partyId, r => r.IsDBNull(0) ? null : r.GetString(0).Trim(), cancellationToken)) is { Length: > 0 } country ? country : null;

    public async Task<string?> RegisteredBy(Guid tenantId, Guid partyId, CancellationToken cancellationToken) =>
        await Query(tenantId, "SELECT registered_by FROM party.party WHERE tenant_id = @t AND id = @id", partyId, r => r.IsDBNull(0) ? null : r.GetString(0),
            cancellationToken);

    public async Task<Guid?> MergedInto(Guid tenantId, Guid partyId, CancellationToken cancellationToken) =>
        await Query(tenantId, "SELECT merged_into_id FROM party.party WHERE tenant_id = @t AND id = @id", partyId, r => r.IsDBNull(0) ? null : r.GetGuid(0).ToString(),
            cancellationToken) is { } survivor ? Guid.Parse(survivor) : null;

    public async Task<string?> DisplayName(Guid tenantId, Guid partyId, CancellationToken cancellationToken) =>
        await Query(tenantId, "SELECT display_name FROM party.party WHERE tenant_id = @t AND id = @id", partyId, r => r.GetString(0), cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, PartyLabel>> Labels(Guid tenantId, IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken)
    {
        var labels = new Dictionary<Guid, PartyLabel>();
        if (partyIds.Count == 0)
        {
            return labels;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using (var command = new NpgsqlCommand("SELECT id, display_name, party_number FROM party.party WHERE tenant_id = @t AND id = ANY(@ids)", connection, transaction))
        {
            command.Parameters.AddWithValue("t", tenantId);
            command.Parameters.AddWithValue("ids", partyIds.Distinct().ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                labels[reader.GetGuid(0)] = new PartyLabel(reader.GetString(1), reader.GetString(2));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return labels;
    }

    /// <summary>SAL-009, SAL-012: a party may be sent marketing when it isn't merged away, anonymised or deceased.</summary>
    private const string Marketable = """
        p.tenant_id = @t AND p.id = ANY(@ids) AND p.merged_into_id IS NULL AND p.status_code NOT IN ('MERGED', 'ANONYMISED', 'DECEASED') AND i.deceased_date IS NULL
        """;

    public async Task<IReadOnlyDictionary<Guid, PartySegmentFacts>> Facts(Guid tenantId, IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken)
    {
        var facts = new Dictionary<Guid, PartySegmentFacts>();
        await ForEach(tenantId, partyIds, $"""
            SELECT p.id, p.party_kind,
                   coalesce((SELECT a.country FROM party.address a WHERE a.tenant_id = p.tenant_id AND a.party_id = p.id AND a.valid_to IS NULL
                             ORDER BY a.valid_from DESC, a.id DESC LIMIT 1), i.nationality)
            FROM party.party p LEFT JOIN party.individual i ON i.tenant_id = p.tenant_id AND i.party_id = p.id
            WHERE {Marketable}
            """, r => facts[r.GetGuid(0)] = new PartySegmentFacts(r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2).Trim() is { Length: > 0 } c ? c : null),
            cancellationToken);
        return facts;
    }

    public async Task<IReadOnlySet<Guid>> BirthdaysOn(Guid tenantId, IReadOnlyCollection<Guid> partyIds, DateOnly day, CancellationToken cancellationToken)
    {
        var parties = new HashSet<Guid>();
        // A birthday on 29 February falls on 28 February in a common year.
        var leapDayToo = day is { Month: 2, Day: 28 } && !DateTime.IsLeapYear(day.Year);
        await ForEach(tenantId, partyIds, $"""
            SELECT p.id FROM party.party p JOIN party.individual i ON i.tenant_id = p.tenant_id AND i.party_id = p.id
            WHERE {Marketable}
              AND ((extract(month FROM i.birth_date) = @m AND extract(day FROM i.birth_date) = @d)
                   OR (@leap AND extract(month FROM i.birth_date) = 2 AND extract(day FROM i.birth_date) = 29))
            """, r => parties.Add(r.GetGuid(0)), cancellationToken, ("m", day.Month), ("d", day.Day), ("leap", leapDayToo));
        return parties;
    }

    private async Task ForEach(Guid tenantId, IReadOnlyCollection<Guid> partyIds, string sql, Action<NpgsqlDataReader> read, CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        if (partyIds.Count == 0)
        {
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        {
            command.Parameters.AddWithValue("t", tenantId);
            command.Parameters.AddWithValue("ids", partyIds.Distinct().ToArray());
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value);
            }

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                read(reader);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<string?> PreferredLanguage(Guid tenantId, Guid partyId, CancellationToken cancellationToken) =>
        (await Query(tenantId, "SELECT preferred_language FROM party.individual WHERE tenant_id = @t AND party_id = @id", partyId,
            r => r.IsDBNull(0) ? null : r.GetString(0).Trim(), cancellationToken)) is { Length: > 0 } language ? language : null;

    public async Task<string?> Primary(Guid tenantId, Guid partyId, string channelType, CancellationToken cancellationToken) =>
        await Query(tenantId, """
            SELECT value FROM party.contact_point WHERE tenant_id = @t AND party_id = @id AND channel_type = @type AND is_primary
            ORDER BY id DESC LIMIT 1
            """, partyId, r => r.GetString(0), cancellationToken, ("type", channelType));

    public async Task<bool> IsGranted(Guid tenantId, Guid partyId, string purposeCode, CancellationToken cancellationToken) =>
        await Query(tenantId, """
            SELECT granted FROM party.consent_record WHERE tenant_id = @t AND party_id = @id AND purpose_code = @purpose
            ORDER BY captured_at DESC, id DESC LIMIT 1
            """, partyId, r => r.GetBoolean(0) ? "Y" : null, cancellationToken, ("purpose", purposeCode)) is not null;

    public async Task<Guid?> GrantingRecord(Guid tenantId, Guid partyId, string purposeCode, CancellationToken cancellationToken) =>
        await Query(tenantId, """
            SELECT id::text FROM (SELECT id, granted FROM party.consent_record WHERE tenant_id = @t AND party_id = @id AND purpose_code = @purpose
                                  ORDER BY captured_at DESC, id DESC LIMIT 1) latest
            WHERE granted
            """, partyId, r => r.GetString(0), cancellationToken, ("purpose", purposeCode)) is { } id ? Guid.Parse(id) : null;

    private Task<T?> Read<T>(Guid tenantId, Guid bankAccountId, Func<NpgsqlDataReader, T?> map, CancellationToken cancellationToken) where T : class =>
        Query(tenantId, $"SELECT {Columns} FROM party.bank_account WHERE tenant_id = @t AND id = @id", bankAccountId, map, cancellationToken);

    private async Task<T?> Query<T>(Guid tenantId, string sql, Guid id, Func<NpgsqlDataReader, T?> map, CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters) where T : class
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("id", id);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        T? result = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (await reader.ReadAsync(cancellationToken))
            {
                result = map(reader);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
