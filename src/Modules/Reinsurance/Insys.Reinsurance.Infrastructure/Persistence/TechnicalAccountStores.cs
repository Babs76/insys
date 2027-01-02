/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Reinsurance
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
using Insys.Reinsurance.Application;
using Insys.Reinsurance.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Insys.Reinsurance.Infrastructure.Persistence;

internal sealed class TechnicalAccountRepository(ReinsuranceDbContext db) : ITechnicalAccountRepository
{
    private static readonly TechnicalAccountStatus[] Standing = [TechnicalAccountStatus.PendingClose, TechnicalAccountStatus.Closed, TechnicalAccountStatus.ReversalPending];

    private IQueryable<Guid> HeldLineIds =>
        from e in db.Set<TechnicalAccountEntry>().AsNoTracking()
        join a in db.TechnicalAccounts.AsNoTracking() on e.AccountId equals a.Id
        where Standing.Contains(a.Status)
        select e.LineId;

    private IEnumerable<TechnicalAccountLine> Added => db.ChangeTracker.Entries<TechnicalAccountLine>().Where(e => e.State == EntityState.Added).Select(e => e.Entity);

    public async Task<bool> LineExists(string kind, Guid sourceId, string reinsurer, string itemKey, CancellationToken cancellationToken) =>
        Added.Any(l => l.Kind == kind && l.SourceId == sourceId && l.Reinsurer == reinsurer && l.ItemKey == itemKey)
        || await db.AccountLines.AsNoTracking().AnyAsync(l => l.Kind == kind && l.SourceId == sourceId && l.Reinsurer == reinsurer && l.ItemKey == itemKey,
            cancellationToken);

    public async Task<IReadOnlyList<TechnicalAccountLine>> LayerLines(string treatyCode, int treatyVersion, string layerCode, IReadOnlyCollection<string> kinds,
        CancellationToken cancellationToken)
    {
        var stored = await db.AccountLines.AsNoTracking()
            .Where(l => l.TreatyCode == treatyCode && l.TreatyVersion == treatyVersion && l.LayerCode == layerCode && kinds.Contains(l.Kind)).ToListAsync(cancellationToken);
        return stored.Concat(Added.Where(l => l.TreatyCode == treatyCode && l.TreatyVersion == treatyVersion && l.LayerCode == layerCode && kinds.Contains(l.Kind)))
            .ToList();
    }

    public async Task<IReadOnlyList<TechnicalAccountLine>> OpenLines(string treatyCode, string reinsurer, string currency, DateOnly upTo,
        CancellationToken cancellationToken) =>
        await db.AccountLines.AsNoTracking()
            .Where(l => l.TreatyCode == treatyCode && l.Reinsurer == reinsurer && l.Currency == currency && l.EntryDate <= upTo && !HeldLineIds.Contains(l.Id))
            .OrderBy(l => l.EntryDate).ThenBy(l => l.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<(TechnicalAccountLine Line, Guid? AccountId)>> Lines(string? treatyCode, string? reinsurer, bool openOnly, Guid? afterId, int limit,
        CancellationToken cancellationToken)
    {
        var query = db.AccountLines.AsNoTracking();
        if (treatyCode is not null)
        {
            query = query.Where(l => l.TreatyCode == treatyCode);
        }

        if (reinsurer is not null)
        {
            query = query.Where(l => l.Reinsurer == reinsurer);
        }

        if (openOnly)
        {
            query = query.Where(l => !HeldLineIds.Contains(l.Id));
        }

        if (afterId is { } after)
        {
            query = query.Where(l => l.Id.CompareTo(after) > 0);
        }

        var lines = await query.OrderBy(l => l.Id).Take(limit).ToListAsync(cancellationToken);
        var ids = lines.Select(l => l.Id).ToList();
        var held = await (from e in db.Set<TechnicalAccountEntry>().AsNoTracking()
                          join a in db.TechnicalAccounts.AsNoTracking() on e.AccountId equals a.Id
                          where Standing.Contains(a.Status) && ids.Contains(e.LineId)
                          select new { e.LineId, a.Id }).ToListAsync(cancellationToken);
        var byLine = held.ToDictionary(h => h.LineId, h => h.Id);
        return lines.Select(l => (l, byLine.TryGetValue(l.Id, out var account) ? (Guid?)account : null)).ToList();
    }

    public async Task<IReadOnlyList<TechnicalAccountLine>> LinesOf(Guid accountId, CancellationToken cancellationToken)
    {
        var added = db.ChangeTracker.Entries<TechnicalAccount>().Select(e => e.Entity).FirstOrDefault(a => a.Id == accountId && a.Entries.Count > 0);
        var ids = added is not null
            ? added.Entries.Select(e => e.LineId).ToList()
            : await db.Set<TechnicalAccountEntry>().AsNoTracking().Where(e => e.AccountId == accountId).Select(e => e.LineId).ToListAsync(cancellationToken);
        return await db.AccountLines.AsNoTracking().Where(l => ids.Contains(l.Id)).ToListAsync(cancellationToken);
    }

    public Task<TechnicalAccount?> Account(Guid id, CancellationToken cancellationToken) =>
        db.TechnicalAccounts.Include(a => a.Entries).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TechnicalAccount>> Accounts(string treatyCode, string reinsurer, string currency, CancellationToken cancellationToken) =>
        await db.TechnicalAccounts.AsNoTracking().Where(a => a.TreatyCode == treatyCode && a.Reinsurer == reinsurer && a.Currency == currency)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TechnicalAccount>> Accounts(string? treatyCode, string? reinsurer, TechnicalAccountStatus? status, string? periodCode, Guid? afterId,
        int limit, CancellationToken cancellationToken)
    {
        var query = db.TechnicalAccounts.AsNoTracking();
        if (treatyCode is not null)
        {
            query = query.Where(a => a.TreatyCode == treatyCode);
        }

        if (reinsurer is not null)
        {
            query = query.Where(a => a.Reinsurer == reinsurer);
        }

        if (status is { } s)
        {
            query = query.Where(a => a.Status == s);
        }

        if (periodCode is not null)
        {
            query = query.Where(a => a.PeriodCode == periodCode);
        }

        if (afterId is { } after)
        {
            query = query.Where(a => a.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(a => a.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SubjectPremiumEntry>> SubjectPremiums(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.SubjectPremiums.AsNoTracking().Where(e => e.WrittenOn >= from && e.WrittenOn <= to).OrderBy(e => e.WrittenOn).ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

    public void Add(TechnicalAccountLine line) => db.AccountLines.Add(line);

    public void Add(TechnicalAccount account) => db.TechnicalAccounts.Add(account);

    public void Add(SubjectPremiumEntry entry) => db.SubjectPremiums.Add(entry);
}

/// <summary>
/// OQ-249 item 9: the next number of a reinsurance debit or credit note, from the tenant's counter for the note type and the year of its date
/// (reinsurance.note_number_counter, V0185), written, and so locked, in the transaction that issues the note, as Billing numbers its fiscal documents
/// (X5, V0177): no two notes share a number, and a rolled-back issue takes its number back. RDN-2027-000001 and RCN-2027-000001.
/// </summary>
internal sealed class NoteNumbers(ReinsuranceDbContext db) : INoteNumbers
{
    private const string NextSql = """
        INSERT INTO reinsurance.note_number_counter AS c (tenant_id, note_type, year, last_number)
        VALUES (current_setting('app.tenant_id')::uuid, @note_type, @year, 1)
        ON CONFLICT (tenant_id, note_type, year) DO UPDATE SET last_number = c.last_number + 1
        RETURNING c.last_number
        """;

    public async Task<string> Take(string noteKind, DateOnly on, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not { } transaction)
        {
            throw new InvalidOperationException("A note number is taken only in the transaction that issues the note.");
        }

        var (type, prefix) = noteKind == TechnicalAccount.DebitNote ? ("DEBIT_NOTE", "RDN") : ("CREDIT_NOTE", "RCN");
        await using var command = new NpgsqlCommand(NextSql, (NpgsqlConnection)db.Database.GetDbConnection(), (NpgsqlTransaction)transaction.GetDbTransaction());
        command.Parameters.AddWithValue("note_type", type);
        command.Parameters.AddWithValue("year", on.Year);
        var next = (long)(await command.ExecuteScalarAsync(cancellationToken))!;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{prefix}-{on.Year:D4}-{next:D6}");
    }
}
