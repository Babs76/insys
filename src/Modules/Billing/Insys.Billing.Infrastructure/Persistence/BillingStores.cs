/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing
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
using Insys.Billing.Application;
using Insys.Billing.Contracts;
using Insys.Billing.Domain.Billing;
using Insys.Billing.Infrastructure.StaticData;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.BuildingBlocks.Application.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Billing.Infrastructure.Persistence;

/// <summary>
/// Billing's records, checked against the caller's scope for the endpoint's permission as they are loaded (F103,
/// addenda/access-scopes.md §1, §4; OQ-081): an invoice by its product and node; an account when any of its schedules is
/// in scope (its view then shows only that part); a refund only when all of them are. Outside it, a read finds nothing (404) and an action is refused (403 OUT_OF_SCOPE). Jobs and
/// consumers are unrestricted.
/// </summary>
internal sealed class BillingRepository(BillingDbContext db, IExecutionContext execution, Tenancy.Contracts.ITenantFormatting locale, ITenantContext tenant) : IBillingRepository
{
    public async Task<BillingAccount?> Account(Guid id, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.Include(a => a.Schedules).ThenInclude(s => s.Instalments).Include(a => a.Arrears).AsSplitQuery()
            .SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        return account is null || execution.CurrentScope.IsUnrestricted || account.Schedules.Any(s => execution.CurrentScope.Allows(s.ProductCode, s.OrgNodeCode))
            ? account
            : execution.InScope(account, null, null);
    }

    public async Task<Invoice?> Invoice(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.Include(i => i.Lines).Include(i => i.Adjustments).Include(i => i.CreditNoteRequests).SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
        return execution.InScope(invoice, invoice?.ProductCode, invoice?.OrgNodeCode);
    }

    public async Task<Invoice?> InvoiceOfCreditNoteRequest(Guid requestId, CancellationToken cancellationToken)
    {
        var invoiceId = await db.Set<CreditNoteRequest>().AsNoTracking().Where(r => r.Id == requestId).Select(r => (Guid?)r.InvoiceId).SingleOrDefaultAsync(cancellationToken);
        return invoiceId is { } id ? await Invoice(id, cancellationToken) : null;
    }

    public async Task<IReadOnlyList<Invoice>> PolicyInvoices(string sourceDomain, Guid policyRef, CancellationToken cancellationToken) =>
        await db.Invoices.Include(i => i.Lines).Include(i => i.Adjustments).Include(i => i.CreditNoteRequests).Where(i => i.SourceDomain == sourceDomain && i.PolicyRef == policyRef)
            .OrderBy(i => i.DueDate).ThenBy(i => i.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Invoice>> Invoices(Guid accountId, CancellationToken cancellationToken) =>
        await db.Invoices.Include(i => i.Lines).Include(i => i.Adjustments).Include(i => i.CreditNoteRequests).Where(i => i.BillingAccountId == accountId).OrderBy(i => i.DueDate).ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);

    public async Task<RefundRequest?> Refund(Guid id, CancellationToken cancellationToken)
    {
        var refund = await db.Refunds.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (refund is null || execution.CurrentScope.IsUnrestricted)
        {
            return refund;
        }

        // A refund is paid from the whole account's credit: only a caller covering every schedule on the account sees it (OQ-081).
        var schedules = db.Set<PremiumSchedule>().AsNoTracking().Where(s => s.BillingAccountId == refund.BillingAccountId);
        // Scope batch 5: an account with no schedules is covered by no scoped caller, as the list and Payments already decide (OQ-081).
        var count = await schedules.CountAsync(cancellationToken);
        var whole = count > 0 && count == await schedules.InScope(execution.CurrentScope, s => s.ProductCode, s => s.OrgNodeCode).CountAsync(cancellationToken);
        return whole ? refund : execution.InScope(refund, null, null);
    }

    public async Task<IReadOnlyList<BillingAccount>> Accounts(Guid? payerPartyId, Guid? policyRef, AccountStatus? status, Guid? afterId, int limit,
        CancellationToken cancellationToken)
    {
        var accounts = db.Accounts.AsNoTracking().Include(a => a.Schedules).ThenInclude(s => s.Instalments).Include(a => a.Arrears).AsSplitQuery();
        if (!execution.CurrentScope.IsUnrestricted)
        {
            var inScope = db.Set<PremiumSchedule>().AsNoTracking().InScope(execution.CurrentScope, s => s.ProductCode, s => s.OrgNodeCode);
            accounts = accounts.Where(a => inScope.Any(s => s.BillingAccountId == a.Id));
        }

        if (payerPartyId is { } payer)
        {
            accounts = accounts.Where(a => a.PayerPartyId == payer);
        }

        if (policyRef is { } policy)
        {
            accounts = accounts.Where(a => a.Schedules.Any(s => s.PolicyRef == policy));
        }

        if (status is { } s)
        {
            accounts = accounts.Where(a => a.Status == s);
        }

        if (afterId is { } after)
        {
            accounts = accounts.Where(a => a.Id.CompareTo(after) > 0);
        }

        return await accounts.OrderBy(a => a.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefundRequest>> Refunds(Guid? accountId, RefundStatus? status, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var refunds = db.Refunds.AsNoTracking();
        if (!execution.CurrentScope.IsUnrestricted)
        {
            // A refund is paid from the whole account's credit: only accounts all of whose schedules are in scope (OQ-081).
            var schedules = db.Set<PremiumSchedule>().AsNoTracking();
            var inScope = schedules.InScope(execution.CurrentScope, s => s.ProductCode, s => s.OrgNodeCode);
            refunds = refunds.Where(r => schedules.Count(s => s.BillingAccountId == r.BillingAccountId) == inScope.Count(s => s.BillingAccountId == r.BillingAccountId)
                                         && schedules.Any(s => s.BillingAccountId == r.BillingAccountId));
        }

        if (accountId is { } account)
        {
            refunds = refunds.Where(r => r.BillingAccountId == account);
        }

        if (status is { } s)
        {
            refunds = refunds.Where(r => r.Status == s);
        }

        if (afterId is { } after)
        {
            refunds = refunds.Where(r => r.Id.CompareTo(after) > 0);
        }

        return await refunds.OrderBy(r => r.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> InvoiceSourceReferencesKnown(IReadOnlyCollection<string> references, CancellationToken cancellationToken) =>
        await db.Set<Invoice>().AsNoTracking().Where(i => i.SourceReference != null && references.Contains(i.SourceReference)).Select(i => i.SourceReference!).ToListAsync(cancellationToken);

    public async Task<BillingAccount?> AccountForPolicy(string sourceDomain, Guid policyRef, CancellationToken cancellationToken) =>
        await db.Set<PremiumSchedule>().AsNoTracking().Where(s => s.SourceDomain == sourceDomain && s.PolicyRef == policyRef).Select(s => (Guid?)s.BillingAccountId)
            .FirstOrDefaultAsync(cancellationToken) is { } id ? await Account(id, cancellationToken) : null;

    public async Task<BillingAccount?> OpenAccountOf(Guid payerPartyId, string currency, CancellationToken cancellationToken) =>
        await db.Set<BillingAccount>().AsNoTracking().Where(a => a.PayerPartyId == payerPartyId && a.Currency == currency && a.Status != AccountStatus.Closed)
            .OrderBy(a => a.Id).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(cancellationToken) is { } id ? await Account(id, cancellationToken) : null;

    public async Task<IReadOnlyList<Guid>> AccountsWithDueInstalments(DateOnly day, int limit, CancellationToken cancellationToken) =>
        await db.Set<Instalment>().AsNoTracking().Where(i => i.Status == InstalmentStatus.Scheduled && i.DueDate <= day)
            .Join(db.Set<PremiumSchedule>(), i => i.ScheduleId, s => s.Id, (i, s) => s.BillingAccountId).Distinct().Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> AccountsToAge(DateOnly day, int limit, CancellationToken cancellationToken) =>
        await db.Invoices.AsNoTracking()
            .Where(i => i.DocumentType == DocumentType.Invoice && i.DueDate < day && (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartPaid || i.Status == InvoiceStatus.Overdue))
            .Select(i => i.BillingAccountId)
            .Union(db.Accounts.AsNoTracking().Where(a => a.Status == AccountStatus.InArrears).Select(a => a.Id))
            .Distinct().Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BillingAccount>> InArrears(CancellationToken cancellationToken) =>
        await db.Accounts.AsNoTracking().Include(a => a.Schedules).Include(a => a.Arrears).AsSplitQuery()
            .Where(a => a.Arrears.Any(c => c.Status == "OPEN")).ToListAsync(cancellationToken);

    public void Add(BillingAccount account) => db.Accounts.Add(account);

    public async Task<CreditAtIssue?> CreditAtIssue(BillingAccount account, DateOnly today, CancellationToken cancellationToken)
    {
        var (payerPartyId, currency) = (account.PayerPartyId, account.Currency);
        var credits = (await db.PayerCredits.Include(c => c.Movements).Where(c => c.PayerPartyId == payerPartyId && c.Currency == currency)
            .OrderBy(c => c.CreditDate).ThenBy(c => c.Id).ToListAsync(cancellationToken)).Where(c => !c.Reversed && c.Balance > 0).ToList();
        if (credits.Count == 0)
        {
            return null;
        }

        // The invoice's own account too, which may be new in this transaction (a policy billed for the first time).
        var accounts = await db.Accounts.Where(a => a.PayerPartyId == payerPartyId).ToDictionaryAsync(a => a.Id, cancellationToken);
        accounts[account.Id] = account;
        return new CreditAtIssue(credits, accounts, today);
    }

    public void Add(Invoice invoice) => db.Invoices.Add(invoice);

    public void Add(RefundRequest refund) => db.Refunds.Add(refund);

    public Task<string> Take(string documentType, DateOnly issueDate, CancellationToken cancellationToken) =>
        DocumentNumbers.Take(db, documentType, issueDate, cancellationToken);

    /// <summary>
    /// INT-009 (OQ-252): the tenant's fiscalisation rule in force on the issue date for its jurisdiction, the country of its locale defaults in force then,
    /// and the document type, when it requires fiscalisation. TODO(spec): a tenant with no locale in force has no jurisdiction, so its documents are final
    /// when issued; with two rules in force for the same jurisdiction and type, the first by code applies (OQ-252 items 1 and 2).
    /// </summary>
    public async Task<FiscalisationRule?> Fiscalisation(string documentType, DateOnly issueDate, CancellationToken cancellationToken)
    {
        if (await locale.Formatting(tenant.RequireTenantId(), issueDate, cancellationToken) is not { Country: { Length: > 0 } country })
        {
            return null;
        }

        var jurisdiction = country.Trim().ToUpperInvariant();
        var rule = await db.Set<FiscalisationRules>().AsNoTracking()
            .InForce(BillingStaticData.Descriptors.Single(d => d.EntityType == typeof(FiscalisationRules)).Lifecycle, issueDate)
            .Where(r => r.JurisdictionCode == jurisdiction && r.DocumentType == documentType).OrderBy(r => r.Code)
            .Select(r => new { r.FiscalisationRequired, r.ConnectorCode }).FirstOrDefaultAsync(cancellationToken);
        return rule is { FiscalisationRequired: true, ConnectorCode: { Length: > 0 } connector } ? new FiscalisationRule(jurisdiction, connector) : null;
    }
}

/// <summary>
/// X5 (Ade, 2 January 2027; OQ-233 item 1.3, OQ-241): the next number of an invoice, credit note or receipt, from the tenant's counter for the
/// document type and the year of its issue date (<c>billing.document_number_counter</c>, V0177). The counter's row is written, and so locked,
/// in the transaction that issues the document: a concurrent issue waits for it to commit or roll back, so no two documents share a number, and
/// one that rolls back takes its number back with it, so none is skipped. Outside a transaction it is refused, as the number would be kept
/// whether or not the document was. The number is the scheme's prefix (billing.cfg_document_numbering_schemes, in force on the issue date), the
/// year and the counter in at least the scheme's <c>sequence_length</c> digits: <c>INV-2027-000123</c>.
/// TODO(spec): the year is the calendar year of the issue date, and the scheme's reset_rule is not read, as X5 fixes a yearly reset (OQ-241 items 1 to 3).
/// </summary>
internal static class DocumentNumbers
{
    /// <summary>The digits when the tenant has no scheme for the document type (OQ-241 item 2).</summary>
    public const int DefaultDigits = 6;

    /// <summary>billing.invoice.invoice_number and billing.receipt.receipt_number are varchar(20).</summary>
    public const int MaxLength = 20;

    private const string NextSql = """
        INSERT INTO billing.document_number_counter AS c (tenant_id, document_type, year, last_number)
        VALUES (current_setting('app.tenant_id')::uuid, @document_type, @year, 1)
        ON CONFLICT (tenant_id, document_type, year) DO UPDATE SET last_number = c.last_number + 1
        RETURNING c.last_number
        """;

    public static async Task<string> Take(BillingDbContext db, string documentType, DateOnly issueDate, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not { } transaction)
        {
            throw new InvalidOperationException($"X5: a {documentType} number is taken only in the transaction that issues the document.");
        }

        var scheme = await db.Set<DocumentNumberingSchemes>().AsNoTracking()
            .InForce(BillingStaticData.Descriptors.Single(d => d.EntityType == typeof(DocumentNumberingSchemes)).Lifecycle, issueDate)
            .Where(s => s.DocumentType == documentType).Select(s => new { s.Prefix, s.SequenceLength }).FirstOrDefaultAsync(cancellationToken);
        await using var command = new NpgsqlCommand(NextSql, (NpgsqlConnection)db.Database.GetDbConnection(), (NpgsqlTransaction)transaction.GetDbTransaction());
        command.Parameters.AddWithValue("document_type", documentType);
        command.Parameters.AddWithValue("year", issueDate.Year);
        var next = (long)(await command.ExecuteScalarAsync(cancellationToken))!;
        return Format(scheme?.Prefix ?? DefaultPrefix(documentType), issueDate.Year, next, scheme?.SequenceLength);
    }

    /// <summary>The prefix, the year and the counter, zero-padded to the scheme's length, cut so the whole fits the column.</summary>
    public static string Format(string prefix, int year, long value, int? sequenceLength)
    {
        var head = $"{prefix.Trim().TrimEnd('-')}-{year:D4}-";
        var digits = Math.Clamp(sequenceLength ?? DefaultDigits, 1, MaxLength - head.Length);
        var number = head + value.ToString(new string('0', digits), System.Globalization.CultureInfo.InvariantCulture);
        return number.Length <= MaxLength
            ? number
            : throw new InvalidOperationException($"X5: {prefix} numbers for {year} have run past {MaxLength} characters.");
    }

    public static string DefaultPrefix(string documentType) => documentType switch
    {
        NumberedDocumentTypes.CreditNote => "CRN",
        NumberedDocumentTypes.Receipt => "RCT",
        _ => "INV",
    };
}

internal sealed class BillingCodes(BillingDbContext db, Rating.Contracts.IProductTaxRates taxRates, ITenantContext tenant) : IBillingCodes
{
    public async Task<InvoiceTax?> InvoiceTax(string productCode, DateOnly day, CancellationToken cancellationToken) =>
        await taxRates.ForProduct(tenant.RequireTenantId(), productCode, day, cancellationToken) is { } rate ? new InvoiceTax(rate.TaxCode, rate.Rate) : null;

    public async Task<BillingFrequency?> Frequency(string code, DateOnly day, CancellationToken cancellationToken) =>
        await InForce<BillingFrequencies>(day).Where(f => f.Code == code).Select(f => new BillingFrequency(f.Code, f.PeriodsPerYear)).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> CollectionMethodExists(string code, DateOnly day, CancellationToken cancellationToken) =>
        InForce<CollectionMethods>(day).AnyAsync(m => m.MethodCode == code, cancellationToken);

    public Task<string?> PaymentMethodOf(string collectionMethod, DateOnly day, CancellationToken cancellationToken) =>
        InForce<CollectionMethods>(day).Where(m => m.MethodCode == collectionMethod).Select(m => (string?)m.PaymentMethod).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AgeingBucket>> AgeingBuckets(DateOnly day, CancellationToken cancellationToken) =>
        await InForce<ArrearsAgeingBuckets>(day).OrderBy(b => b.DaysFrom).Select(b => new AgeingBucket(b.BucketCode, b.DaysFrom, b.DaysTo, b.Action))
            .ToListAsync(cancellationToken);

    public async Task<AdjustmentReason?> AdjustmentReason(string code, DateOnly day, CancellationToken cancellationToken) =>
        await InForce<AdjustmentAndReversalReasonCodes>(day).Where(r => r.Code == code).Select(r => new AdjustmentReason(r.Code, r.RequiresApproval))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> AutoAllocateCredit(DateOnly day, CancellationToken cancellationToken) =>
        InForce<CreditSettings>(day).OrderBy(s => s.Code).Select(s => s.AutoAllocateCredit).FirstOrDefaultAsync(cancellationToken);

    private IQueryable<T> InForce<T>(DateOnly day) where T : StaticRecord =>
        db.Set<T>().AsNoTracking().InForce(BillingStaticData.Descriptors.Single(d => d.EntityType == typeof(T)).Lifecycle, day);
}

/// <summary>
/// The allocation plan for a received amount (BIL-003), read on Billing's own connection: the invoice it was for
/// first, then overdue invoices oldest first, then current ones by due date. TODO(spec): the allocation rules'
/// priority categories (fees, arrears, current, advance), tolerance and overpayment handling are not applied beyond
/// that order; an amount left over is not allocated (OQ-058).
/// </summary>
internal sealed class AllocationPlanner([FromKeyedServices(BillingDbContext.SchemaName)] NpgsqlDataSource dataSource) : IAllocationPlanner
{
    public async Task<IReadOnlyList<PlannedAllocation>> Plan(Guid tenantId, Guid? billingAccountId, Guid? invoiceId, decimal amount, string currency, DateOnly day,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT i.id, i.due_date, i.total_amount - i.allocated_amount - coalesce((SELECT sum(a.amount) FROM billing.adjustment a WHERE a.tenant_id = i.tenant_id AND a.invoice_id = i.id), 0)
            FROM billing.invoice i
            WHERE i.tenant_id = @t AND i.currency = @currency AND i.document_type = 'INVOICE'
              AND i.billing_account_id = coalesce(@account, (SELECT x.billing_account_id FROM billing.invoice x WHERE x.tenant_id = @t AND x.id = @invoice))
              AND i.status IN ('ISSUED', 'PART_PAID', 'OVERDUE')
            ORDER BY (i.id = @invoice) DESC, (i.due_date < @day) DESC, i.due_date, i.id
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.Add(new NpgsqlParameter<Guid?>("account", NpgsqlTypes.NpgsqlDbType.Uuid) { TypedValue = billingAccountId });
        command.Parameters.AddWithValue("currency", currency);
        command.Parameters.AddWithValue("invoice", invoiceId ?? Guid.Empty);
        command.Parameters.AddWithValue("day", day);
        var plan = new List<PlannedAllocation>();
        var remaining = amount;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (remaining > 0 && await reader.ReadAsync(cancellationToken))
            {
                var outstanding = reader.GetDecimal(2);
                if (outstanding > 0)
                {
                    var applied = Math.Min(outstanding, remaining);
                    plan.Add(new PlannedAllocation(reader.GetGuid(0), applied));
                    remaining -= applied;
                }
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return plan;
    }
}

/// <summary>
/// A policy's invoiced instalments past their own due date whose invoice is not paid (issued, part paid or overdue). An
/// invoice can hold several instalments (a backdated policy), so instalments are counted, not invoices.
/// </summary>
internal sealed class PolicyArrearsQuery([FromKeyedServices(BillingDbContext.SchemaName)] NpgsqlDataSource dataSource) : IPolicyArrears
{
    public async Task<int?> PeriodsPerYear(Guid tenantId, string frequencyCode, DateOnly day, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT periods_per_year FROM billing.ref_billing_frequencies
            WHERE (tenant_id = @t OR tenant_id IS NULL) AND code = @code AND record_status = ANY(@statuses) AND effective_from <= @day
              AND (effective_to IS NULL OR effective_to > @day)
            ORDER BY tenant_id NULLS LAST, version DESC LIMIT 1
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("code", frequencyCode);
        command.Parameters.AddWithValue("statuses", BuildingBlocks.Infrastructure.StaticData.StaticLifecycle.Reference.InForce);
        command.Parameters.AddWithValue("day", day);
        var periods = await command.ExecuteScalarAsync(cancellationToken) as int?;
        await transaction.CommitAsync(cancellationToken);
        return periods;
    }

    public async Task<PolicyArrears> For(Guid tenantId, string sourceDomain, Guid policyRef, DateOnly asOf, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await TenantSession.SetTenant(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("""
            WITH overdue AS (
              SELECT i.due_date, v.id AS invoice_id,
                     v.total_amount - v.allocated_amount - coalesce((SELECT sum(a.amount) FROM billing.adjustment a WHERE a.tenant_id = v.tenant_id AND a.invoice_id = v.id), 0) AS outstanding
              FROM billing.premium_instalment i
              JOIN billing.premium_schedule s ON s.tenant_id = i.tenant_id AND s.id = i.schedule_id
              JOIN billing.invoice v ON v.tenant_id = i.tenant_id AND v.id = i.invoice_id
              WHERE i.tenant_id = @t AND s.source_domain = @domain AND s.policy_ref = @policy AND i.status = 'INVOICED'
                AND v.status IN ('ISSUED', 'PART_PAID', 'OVERDUE') AND i.due_date < @day
              -- A premium owed before migration is an invoice with no instalment: one missed premium, due when the invoice was.
              UNION ALL
              SELECT v.due_date, v.id,
                     v.total_amount - v.allocated_amount - coalesce((SELECT sum(a.amount) FROM billing.adjustment a WHERE a.tenant_id = v.tenant_id AND a.invoice_id = v.id), 0)
              FROM billing.invoice v
              WHERE v.tenant_id = @t AND v.source_domain = @domain AND v.policy_ref = @policy AND v.migration_batch IS NOT NULL
                AND v.status IN ('ISSUED', 'PART_PAID', 'OVERDUE') AND v.due_date < @day
                AND NOT EXISTS (SELECT 1 FROM billing.premium_instalment i WHERE i.tenant_id = v.tenant_id AND i.invoice_id = v.id))
            SELECT count(*), min(due_date), (SELECT coalesce(sum(outstanding), 0) FROM (SELECT DISTINCT invoice_id, outstanding FROM overdue) o) FROM overdue
            """, connection, transaction);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("domain", sourceDomain);
        command.Parameters.AddWithValue("policy", policyRef);
        command.Parameters.AddWithValue("day", asOf);
        PolicyArrears arrears;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            await reader.ReadAsync(cancellationToken);
            arrears = new PolicyArrears((int)reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetFieldValue<DateOnly>(1), reader.GetDecimal(2));
        }

        await transaction.CommitAsync(cancellationToken);
        return arrears;
    }
}

internal sealed class BillingEventMapper : IDomainEventMapper
{
    private static Dictionary<string, string> ReceiptNoticeFields(ReceiptNoticeDue e)
    {
        var fields = new Dictionary<string, string>
        {
            ["receipt_number"] = e.ReceiptNumber, ["receipt_date"] = e.ReceiptDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["amount"] = e.Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), ["currency"] = e.Currency, ["payment_ref"] = e.PaymentRef,
        };
        if (e.FiscalReference is { } reference)
        {
            fields["fiscal_reference"] = reference;
        }

        return fields;
    }

    public IIntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        Domain.Billing.BillingAccountOpened e => new Contracts.BillingAccountOpened(e.AccountId, e.AccountNumber, e.PayerPartyId, e.Currency),
        Domain.Billing.InvoiceIssued e => new Contracts.InvoiceIssued(e.InvoiceId, e.InvoiceNumber, e.BillingAccountId, e.PayerPartyId, e.PaymentMethod, e.SourceDomain, e.PolicyRef, e.ProductVersionRef,
            e.IssueDate, e.DueDate, e.Currency, e.NetAmount, e.TaxAmount, e.TotalAmount, e.TaxCode, e.FiscalReference, e.AmountToCollect),
        Domain.Billing.CreditNoteIssued e => new Contracts.CreditNoteIssued(e.CreditNoteId, e.CreditNoteNumber, e.InvoiceId, e.BillingAccountId, e.SourceDomain,
            e.PolicyRef, e.IssueDate, e.Currency, e.TotalAmount, e.ReasonCode, e.TaxAmount, e.TaxCode, e.InvoiceOutstanding, e.FiscalReference),
        // DE-010: a credit note whose reason requires approval asks Workflow for a CREDIT_NOTE approval.
        CreditNoteApprovalRequested e => new BuildingBlocks.Contracts.Approvals.ApprovalRequested(BillingApprovals.CreditNoteBusinessRefType, e.RequestId,
            BillingApprovals.CreditNoteApprovalType, e.RequestedBy, e.Amount, e.Currency, $"Credit note for {e.InvoiceNumber} ({e.ReasonCode})", e.SubjectHash),
        // DE-008: a refund's failed payout is paid again on a PAYOUT_RETRY approval, or abandoned when the refund is cancelled.
        RefundPayoutRetryRequested e => new BuildingBlocks.Contracts.Approvals.ApprovalRequested(BillingApprovals.RefundBusinessRefType, e.RefundId,
            Payments.Contracts.PaymentApprovals.PayoutRetryApprovalType, e.RequestedBy, e.Amount, e.Currency,
            $"Refund payout retry, attempt {e.Attempt}, after {e.FailedPaymentRef} failed", e.SubjectHash),
        RefundPayoutRetryGranted e => new Payments.Contracts.PayoutRequested(BillingApprovals.RefundBusinessRefType, e.RefundId, e.Attempt, Payments.Contracts.PaymentPurposes.Refund,
            e.Amount, e.Currency, e.PayerPartyId, e.BankAccountId, Gated: true),
        RefundCancelled e => new Payments.Contracts.PayoutAbandoned(BillingApprovals.RefundBusinessRefType, e.RefundId, e.Reason),
        Domain.Billing.InvoiceSettled e => new Contracts.InvoiceSettled(e.InvoiceId, e.BillingAccountId, e.SourceDomain, e.PolicyRef),
        Domain.Billing.InvoiceOverdue e => new Contracts.InvoiceOverdue(e.InvoiceId, e.BillingAccountId, e.SourceDomain, e.PolicyRef, e.DueDate, e.Outstanding, e.Currency),
        Domain.Billing.ArrearsAgeingBlocked e => new Contracts.ArrearsAgeingBlocked(e.AccountId, e.BucketCode, e.DaysOverdue),
        Domain.Billing.ArrearsDetected e => new Contracts.ArrearsDetected(e.AccountId, e.BucketCode, e.DaysOverdue, e.AmountOverdue, e.Currency, e.AccountNumber,
            e.PayerPartyId, e.NextAction, e.ProductCode, e.OrgNodeCode, e.DetectedOn, e.OverdueInvoices),
        Domain.Billing.RefundApproved e => new Contracts.RefundApproved(e.RefundId, e.BillingAccountId, e.PayerPartyId, e.BankAccountId, e.Amount, e.Currency),
        // BIL-005 (OQ-233): the payer is told of the receipt through Communications; business references only, never the narration. INT-009: a fiscalised
        // receipt's notice also carries its fiscal reference, as merge field fiscal_reference.
        ReceiptNoticeDue e => new Communications.Contracts.NotificationRequested(Communications.Contracts.NotificationTypes.ReceiptNotice, e.PayerPartyId, "BILLING_RECEIPT",
            e.ReceiptId, ReceiptNoticeFields(e), e.ProductCode, e.OrgNodeCode),
        // INT-009: a document that needs fiscalisation is sent to the tax authority through Integration.
        Domain.Billing.FiscalisationRequested e => new Integration.Contracts.FiscalisationRequested(Application.Fiscalisation.Requester, e.DocumentType, e.DocumentId, e.DocumentNumber,
            e.Jurisdiction, e.ConnectorCode, e.IssueDate, e.Currency, e.NetAmount, e.TaxAmount, e.TotalAmount, e.TaxCode, e.CorrectsDocumentId),
        Domain.Billing.CoInsurerPayableRecorded e => new Contracts.CoInsurerPayableRecorded(e.EntryId, e.CoInsurerPartyId, e.SourceDomain, e.PolicyRef, e.InvoiceId,
            CoInsurerPayableEntries.Code(e.EntryType), e.SourceId, e.SharePct, e.LeadFeePct, e.PremiumShare, e.CommissionShare, e.LeadFee, e.Amount, e.Currency, e.EntryDate),
        RefundRequested e => new BuildingBlocks.Contracts.Approvals.ApprovalRequested(BillingApprovals.RefundBusinessRefType, e.RefundId, BillingApprovals.RefundApprovalType,
            e.RequestedBy, e.Amount, e.Currency, $"Refund ({e.ReasonCode})", e.SubjectHash),
        _ => null,
    };
}

/// <summary>Billing's receipts (BIL-005), checked against the caller's scope by the record each pays (F103); consumers and jobs are unrestricted.</summary>
internal sealed class ReceiptRepository(BillingDbContext db, IExecutionContext execution) : IReceiptRepository
{
    public async Task<Receipt?> Receipt(Guid id, CancellationToken cancellationToken)
    {
        var receipt = await db.Receipts.Include(r => r.Allocations).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        return execution.InScope(receipt, receipt?.ProductCode, receipt?.OrgNodeCode);
    }

    public Task<Receipt?> ReceiptOfPayment(Guid paymentId, CancellationToken cancellationToken) =>
        db.Receipts.Include(r => r.Allocations).SingleOrDefaultAsync(r => r.PaymentId == paymentId && r.Kind == ReceiptKind.Receipt, cancellationToken);

    public Task<Receipt?> ReversalOf(Guid receiptId, CancellationToken cancellationToken) =>
        db.Receipts.AsNoTracking().SingleOrDefaultAsync(r => r.ReversesReceiptId == receiptId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Guid>> ReversalsOf(IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken) =>
        receiptIds.Count == 0
            ? new Dictionary<Guid, Guid>()
            : await db.Receipts.AsNoTracking().Where(r => r.ReversesReceiptId != null && receiptIds.Contains(r.ReversesReceiptId.Value))
                .ToDictionaryAsync(r => r.ReversesReceiptId!.Value, r => r.Id, cancellationToken);

    public async Task<IReadOnlyList<Receipt>> Receipts(ReceiptSearch search, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var receipts = db.Receipts.AsNoTracking().Include(r => r.Allocations).AsQueryable();
        if (!execution.CurrentScope.IsUnrestricted)
        {
            receipts = receipts.InScope(execution.CurrentScope, r => r.ProductCode, r => r.OrgNodeCode);
        }

        if (search.PaymentId is { } payment)
        {
            receipts = receipts.Where(r => r.PaymentId == payment);
        }

        if (search.PayerPartyId is { } payer)
        {
            receipts = receipts.Where(r => r.PayerPartyId == payer);
        }

        if (search.BillingAccountId is { } account)
        {
            receipts = receipts.Where(r => r.BillingAccountId == account);
        }

        if (search.From is { } from)
        {
            receipts = receipts.Where(r => r.ReceiptDate >= from);
        }

        if (search.To is { } to)
        {
            receipts = receipts.Where(r => r.ReceiptDate <= to);
        }

        if (afterId is { } after)
        {
            receipts = receipts.Where(r => r.Id.CompareTo(after) > 0);
        }

        return await receipts.OrderBy(r => r.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public void Add(Receipt receipt) => db.Receipts.Add(receipt);

    public Task<ReceiptFiscalisation?> FiscalisationOf(Guid receiptId, CancellationToken cancellationToken) =>
        db.Set<ReceiptFiscalisation>().AsNoTracking().SingleOrDefaultAsync(f => f.ReceiptId == receiptId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, ReceiptFiscalisation>> FiscalisationsOf(IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken) =>
        receiptIds.Count == 0
            ? new Dictionary<Guid, ReceiptFiscalisation>()
            : await db.Set<ReceiptFiscalisation>().AsNoTracking().Where(f => receiptIds.Contains(f.ReceiptId)).ToDictionaryAsync(f => f.ReceiptId, cancellationToken);

    public void Add(ReceiptFiscalisation validation) => db.Set<ReceiptFiscalisation>().Add(validation);
}

/// <summary>Payers' credits (BIL-006), checked against the caller's scope by the record the payment paid, as receipts are (F103); consumers are unrestricted.</summary>
internal sealed class PayerCreditRepository(BillingDbContext db, IExecutionContext execution) : IPayerCreditRepository
{
    private static readonly InvoiceStatus[] Open = [InvoiceStatus.Issued, InvoiceStatus.PartPaid, InvoiceStatus.Overdue];

    public async Task<PayerCredit?> Credit(Guid id, bool unrestricted, CancellationToken cancellationToken)
    {
        var credit = await db.PayerCredits.Include(c => c.Movements).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        return unrestricted ? credit : execution.InScope(credit, credit?.ProductCode, credit?.OrgNodeCode);
    }

    public Task<PayerCredit?> CreditOfPayment(Guid paymentId, CancellationToken cancellationToken) =>
        db.PayerCredits.Include(c => c.Movements).SingleOrDefaultAsync(c => c.PaymentId == paymentId, cancellationToken);

    public async Task<IReadOnlyList<PayerCredit>> OpenCredits(Guid payerPartyId, string currency, CancellationToken cancellationToken) =>
        (await db.PayerCredits.Include(c => c.Movements).Where(c => c.PayerPartyId == payerPartyId && c.Currency == currency).OrderBy(c => c.CreditDate).ThenBy(c => c.Id)
            .ToListAsync(cancellationToken)).Where(c => !c.Reversed && c.Balance > 0).ToList();

    public async Task<IReadOnlyList<PayerCredit>> Credits(PayerCreditSearch search, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var credits = db.PayerCredits.AsNoTracking().Include(c => c.Movements).AsQueryable();
        if (!execution.CurrentScope.IsUnrestricted)
        {
            credits = credits.InScope(execution.CurrentScope, c => c.ProductCode, c => c.OrgNodeCode);
        }

        if (search.PayerPartyId is { } payer)
        {
            credits = credits.Where(c => c.PayerPartyId == payer);
        }

        if (search.BillingAccountId is { } account)
        {
            credits = credits.Where(c => c.SourceBillingAccountId == account);
        }

        if (search.PaymentId is { } payment)
        {
            credits = credits.Where(c => c.PaymentId == payment);
        }

        if (search.Currency is { } currency)
        {
            credits = credits.Where(c => c.Currency == currency);
        }

        if (search.Open is { } open)
        {
            // The balance is the amount plus the movements' signed amounts (returns give back, the rest take).
            credits = credits.Where(c => (c.Amount + c.Movements.Sum(m => m.Kind == PayerCreditMovementKind.AllocationReversal || m.Kind == PayerCreditMovementKind.RefundReturned
                ? m.Amount : -m.Amount) > 0) == open);
        }

        if (afterId is { } after)
        {
            credits = credits.Where(c => c.Id.CompareTo(after) > 0);
        }

        return await credits.OrderBy(c => c.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Invoice>> OpenInvoicesOfPayer(Guid payerPartyId, string currency, CancellationToken cancellationToken) =>
        await db.Invoices.Include(i => i.Lines).Include(i => i.Adjustments).Include(i => i.CreditNoteRequests).AsSplitQuery()
            .Where(i => i.DocumentType == DocumentType.Invoice && i.Currency == currency && Open.Contains(i.Status)
                && db.Accounts.Any(a => a.Id == i.BillingAccountId && a.PayerPartyId == payerPartyId))
            .OrderBy(i => i.DueDate).ThenBy(i => i.IssueDate).ThenBy(i => i.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BillingAccount>> AccountsOfPayer(Guid payerPartyId, CancellationToken cancellationToken) =>
        await db.Accounts.Include(a => a.Schedules).ThenInclude(s => s.Instalments).Include(a => a.Arrears).AsSplitQuery()
            .Where(a => a.PayerPartyId == payerPartyId).ToListAsync(cancellationToken);

    public void Add(PayerCredit credit) => db.PayerCredits.Add(credit);
}

/// <summary>Co-insurers' payable entries (GEN-010, V0178), checked against the caller's scope by the invoice's product and node (F103); consumers are unrestricted.</summary>
internal sealed class CoInsurerPayableRepository(BillingDbContext db, IExecutionContext execution) : ICoInsurerPayables
{
    public async Task<IReadOnlyList<CoInsurerPayable>> ForSource(CoInsurerPayableEntryType type, Guid sourceId, CancellationToken cancellationToken) =>
        await db.CoInsurerPayables.Where(e => e.EntryType == type && e.SourceId == sourceId).OrderBy(e => e.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CoInsurerPayable>> List(CoInsurerPayableSearch search, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var entries = db.CoInsurerPayables.AsNoTracking();
        if (!execution.CurrentScope.IsUnrestricted)
        {
            entries = entries.InScope(execution.CurrentScope, e => e.ProductCode, e => e.OrgNodeCode);
        }

        if (search.CoInsurerPartyId is { } party)
        {
            entries = entries.Where(e => e.CoInsurerPartyId == party);
        }

        if (search.PolicyRef is { } policy)
        {
            entries = entries.Where(e => e.PolicyRef == policy);
        }

        if (search.InvoiceId is { } invoice)
        {
            entries = entries.Where(e => e.InvoiceId == invoice);
        }

        if (afterId is { } after)
        {
            entries = entries.Where(e => e.Id.CompareTo(after) > 0);
        }

        return await entries.OrderBy(e => e.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public void Add(CoInsurerPayable entry) => db.CoInsurerPayables.Add(entry);
}
