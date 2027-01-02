/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing.Tests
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
using System.Net;
using Insys.Billing.Application;
using Insys.Billing.Contracts;
using Insys.Billing.Domain.Billing;
using Insys.BuildingBlocks.Application.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Insys.Billing.Tests;

/// <summary>
/// X5 (Ade, 2 January 2027; OQ-233 item 1.3, OQ-241): invoices, credit notes and receipts are numbered in an unbroken sequence per tenant,
/// document type and year, the counter taken in the transaction that issues the document (billing.document_number_counter, V0177), against the
/// real schema on Billing's own role, so row-level security applies.
/// </summary>
public sealed class DocumentNumberingTests(PostgresServer server) : IAsyncLifetime
{
    private static readonly Guid Tenant = TestTenants.A;
    private static readonly Guid Other = TestTenants.B;
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly Type BillingDb = Type.GetType("Insys.Billing.Infrastructure.Persistence.BillingDbContext, Insys.Billing.Infrastructure", throwOnError: true)!;
    private TestDatabase _db = null!;
    private InsysApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _db = await server.CreateMigratedDatabase();
        foreach (var (tenant, code) in new[] { (Tenant, "TENA"), (Other, "TENB") })
        {
            await _db.SeedTenant(tenant, code);
            await _db.UserWithPermissions(tenant, "billing-clerk", BillingPermissions.AccountRead, BillingPermissions.AccountCreate, BillingPermissions.AccountUpdate,
                BillingPermissions.InvoiceRead, BillingPermissions.InvoiceCreate);
            await _db.SeedBillingAndPayments(tenant, Today.AddDays(-30));
        }

        _factory = new InsysApiFactory(_db);
        _client = _factory.ClientFor(Tenant, "billing-clerk");
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task InvoicesIssued_AreNumbered1_2_3_WithNoGap_X5_BIL002()
    {
        var numbers = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            numbers.Add(await InvoiceNumber((await _client.IssueInvoice(100m + i, Today)).Invoice));
        }

        numbers.ShouldBe([$"INV-{Today.Year}-000001", $"INV-{Today.Year}-000002", $"INV-{Today.Year}-000003"]);
    }

    [Fact]
    public async Task ARolledBackIssue_TakesItsNumberBackWithIt_SoTheSequenceHasNoGap_X5_BIL002_BIL005()
    {
        (await Take(Tenant, NumberedDocumentTypes.Invoice, Today, commit: false)).ShouldBe($"INV-{Today.Year}-000001");
        (await Take(Tenant, NumberedDocumentTypes.Receipt, Today, commit: false)).ShouldBe($"RCT-{Today.Year}-000001");

        (await InvoiceNumber((await _client.IssueInvoice(100m, Today)).Invoice)).ShouldBe($"INV-{Today.Year}-000001", "the rolled-back number is given again");
        (await Take(Tenant, NumberedDocumentTypes.Invoice, Today, commit: false)).ShouldBe($"INV-{Today.Year}-000002");
        (await Take(Tenant, NumberedDocumentTypes.Receipt, Today, commit: true)).ShouldBe($"RCT-{Today.Year}-000001");
        (await Take(Tenant, NumberedDocumentTypes.Invoice, Today, commit: true)).ShouldBe($"INV-{Today.Year}-000002");
    }

    [Fact]
    public async Task ConcurrentIssues_InParallelTransactions_GetDistinctConsecutiveNumbers_X5_BIL004()
    {
        // The first holds the counter's row until it commits; the second waits for it, then takes the next number.
        await using (var first = await Open(Tenant))
        {
            (await first.Numbers.Take(NumberedDocumentTypes.CreditNote, Today, CancellationToken.None)).ShouldBe($"CRN-{Today.Year}-000001");
            var second = Take(Tenant, NumberedDocumentTypes.CreditNote, Today, commit: true);
            (await Task.WhenAny(second, Task.Delay(TimeSpan.FromMilliseconds(750)))).ShouldNotBe(second, "the second waits for the first's transaction");
            await first.Transaction.CommitAsync();
            (await second).ShouldBe($"CRN-{Today.Year}-000002");
        }

        var parallel = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Take(Tenant, NumberedDocumentTypes.CreditNote, Today, commit: true))));
        parallel.Order(StringComparer.Ordinal).ShouldBe(Enumerable.Range(3, 12).Select(n => $"CRN-{Today.Year}-{n:000000}"));

        // Through the API too: invoices issued at the same time share no number and leave no gap.
        var invoices = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => _client.IssueInvoice(100m + i, Today)));
        var issued = await Task.WhenAll(invoices.Select(i => InvoiceNumber(i.Invoice)));
        issued.Order(StringComparer.Ordinal).ShouldBe(Enumerable.Range(1, 4).Select(n => $"INV-{Today.Year}-{n:000000}"));
    }

    [Fact]
    public async Task ANewYear_StartsItsSequenceAt1_X5_BIL005()
    {
        var lastDay = new DateOnly(Today.Year, 12, 31);
        (await Take(Tenant, NumberedDocumentTypes.Receipt, lastDay, commit: true)).ShouldBe($"RCT-{Today.Year}-000001");
        (await Take(Tenant, NumberedDocumentTypes.Receipt, lastDay, commit: true)).ShouldBe($"RCT-{Today.Year}-000002");

        (await Take(Tenant, NumberedDocumentTypes.Receipt, lastDay.AddDays(1), commit: true)).ShouldBe($"RCT-{Today.Year + 1}-000001");
        (await Take(Tenant, NumberedDocumentTypes.Receipt, lastDay, commit: true)).ShouldBe($"RCT-{Today.Year}-000003", "each year keeps its own sequence");
    }

    [Fact]
    public async Task EachTenant_HasItsOwnSequence_AndSeesOnlyItsOwnCounters_X5_TEN004()
    {
        (await Take(Tenant, NumberedDocumentTypes.Invoice, Today, commit: true)).ShouldBe($"INV-{Today.Year}-000001");
        (await Take(Tenant, NumberedDocumentTypes.Invoice, Today, commit: true)).ShouldBe($"INV-{Today.Year}-000002");
        (await Take(Other, NumberedDocumentTypes.Invoice, Today, commit: true)).ShouldBe($"INV-{Today.Year}-000001");

        await using var connection = new NpgsqlConnection(_db.ConnectionFor("insys_billing"));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", connection, transaction))
        {
            tenant.Parameters.AddWithValue("t", Other.ToString());
            await tenant.ExecuteScalarAsync();
        }

        await using var read = new NpgsqlCommand("SELECT string_agg(tenant_id::text || ':' || last_number, ',') FROM billing.document_number_counter", connection, transaction);
        (await read.ExecuteScalarAsync()).ShouldBe($"{Other}:1");
    }

    [Fact]
    public async Task DocumentsIssuedBefore_KeepTheirNumbers_AndTheCounterOnlyGoesUpByOne_X5_FIN002()
    {
        var (_, first) = await _client.IssueInvoice(100m, Today);
        // An invoice numbered before V0177, as it was then: the scheme's prefix and an ID-based suffix.
        var old = Guid.CreateVersion7();
        await _db.ExecuteAsOwner("""
            INSERT INTO billing.invoice
            SELECT (jsonb_populate_record(NULL::billing.invoice, to_jsonb(i) || jsonb_build_object('id', @id, 'invoice_number', 'INV-0A1B2C3D4E5F'))).*
            FROM billing.invoice i WHERE i.id = @source
            """, ("id", old), ("source", first));

        (await _client.IssueInvoice(100m, Today)).Invoice.ShouldNotBe(old);
        (await InvoiceNumber(old)).ShouldBe("INV-0A1B2C3D4E5F");
        (await _db.ScalarAsOwner<string>("SELECT string_agg(invoice_number, ',' ORDER BY invoice_number) FROM billing.invoice WHERE tenant_id = @t", ("t", Tenant)))
            .ShouldBe($"INV-0A1B2C3D4E5F,INV-{Today.Year}-000001,INV-{Today.Year}-000002");

        // Never back, never a skip, never removed, even by the owner.
        foreach (var change in new[]
                 {
                     "UPDATE billing.document_number_counter SET last_number = last_number - 1",
                     "UPDATE billing.document_number_counter SET last_number = last_number + 2",
                     "UPDATE billing.document_number_counter SET year = year + 1",
                     "DELETE FROM billing.document_number_counter",
                 })
        {
            (await Should.ThrowAsync<PostgresException>(() => _db.ExecuteAsOwner(change))).SqlState.ShouldBe("42501", change);
        }
    }

    private async Task<string> InvoiceNumber(Guid invoice)
    {
        var response = await _client.GetAsync($"/api/v1/billing/invoices/{invoice}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Json()).GetProperty("invoiceNumber").GetString()!;
    }

    /// <summary>A number taken in a transaction of Billing's own, as a handler takes it, then committed or rolled back.</summary>
    private async Task<string> Take(Guid tenant, string documentType, DateOnly issueDate, bool commit)
    {
        await using var open = await Open(tenant);
        var number = await open.Numbers.Take(documentType, issueDate, CancellationToken.None);
        if (commit)
        {
            await open.Transaction.CommitAsync();
        }
        else
        {
            await open.Transaction.RollbackAsync();
        }

        return number;
    }

    private async Task<OpenTransaction> Open(Guid tenant)
    {
        var scope = _factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ExecutionScope>().InitialiseForService(tenant, "test");
        var db = (DbContext)scope.ServiceProvider.GetRequiredService(BillingDb);
        var transaction = await db.Database.BeginTransactionAsync();
        return new OpenTransaction(scope, transaction, scope.ServiceProvider.GetRequiredService<IBillingRepository>());
    }

    private sealed record OpenTransaction(AsyncServiceScope Scope, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction Transaction, IDocumentNumbers Numbers)
        : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Transaction.DisposeAsync();
            await Scope.DisposeAsync();
        }
    }
}
