/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : IntegrationTests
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
using System.Text.Json;
using Insys.Billing.Contracts;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.Integration.Contracts;
using Insys.Integration.Infrastructure.Fiscalisation;
using Insys.Integration.Infrastructure.Parking;
using Insys.Payments.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// INT-009 (decision A-8; A-001 design note (e); OQ-233 slice 11; OQ-252), end to end through the API, the outbox and Integration's STUB connector. Tenant A's
/// jurisdiction fiscalises invoices, credit notes and receipts (billing.cfg_fiscalisation_rules); tenant B has no rule, so its documents are final when
/// issued, as before. A pending document isn't collected or posted; a rejection or an unavailable connector parks and a retry completes it.
/// </summary>
public sealed class FiscalisationTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid A = DatabaseFixture.TenantA;
    private static readonly Guid B = DatabaseFixture.TenantB;
    private static readonly DateOnly Today = TestClock.Today;
    private const string IntegrationConsumer = "integration.FiscalisationRequests.Fiscalisation";

    private static readonly string[] Permissions =
    [
        BillingPermissions.AccountRead, BillingPermissions.AccountCreate, BillingPermissions.AccountUpdate, BillingPermissions.InvoiceRead, BillingPermissions.InvoiceCreate,
        PaymentPermissions.PaymentRead, PaymentPermissions.CallbackEndpointRead, PaymentPermissions.CallbackEndpointUpdate,
    ];

    private InsysApiFactory _factory = null!;
    private HttpClient _a = null!;
    private HttpClient _b = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        foreach (var tenant in new[] { A, B })
        {
            await fixture.Database.SeedBillingAndPayments(tenant, Today.AddDays(-30));
            await fixture.Database.UserWithPermissions(tenant, "fiscal-clerk", Permissions);
            await fixture.Database.SeedStatic(tenant, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", Today.AddDays(-30),
                ("tenant", tenant == A ? "A" : "B"), ("base_currency", "ZAR"), ("languages", new[] { "en" }), ("default_language", "en"), ("time_zone", "Africa/Johannesburg"),
                ("country", "ZA"));
        }

        // Tenant A's jurisdiction requires fiscalisation of all three document types, through the STUB connector; tenant B has no rule.
        foreach (var type in new[] { "INVOICE", "CREDIT_NOTE", "RECEIPT" })
        {
            await fixture.Database.SeedStatic(A, "billing.cfg_fiscalisation_rules", "EFFECTIVE", $"FIS-{type}", Today.AddDays(-30),
                ("jurisdiction_code", "ZA"), ("document_type", type), ("fiscalisation_required", true), ("connector_code", FiscalConnectors.Stub));
        }

        _a = _factory.ClientFor(A, "fiscal-clerk");
        _b = _factory.ClientFor(B, "fiscal-clerk");
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Validate);
    }

    public ValueTask DisposeAsync()
    {
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Validate);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AnInvoiceWhereTheJurisdictionRequiresFiscalisation_StaysPendingAndUncollected_ThenIsFinalWithItsFiscalReference_INT009()
    {
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Unavailable);
        var (_, invoice) = await _a.IssueInvoice(300m, Today);

        var pending = await Invoice(_a, invoice);
        pending.GetProperty("status").GetString().ShouldBe("PendingFiscalisation");
        pending.GetProperty("fiscalConnectorCode").GetString().ShouldBe("STUB");
        var number = pending.GetProperty("invoiceNumber").GetString()!;
        number.ShouldMatch(@"^INV-\d{4}-\d{6}$");
        await _factory.DrainOutbox();

        // The connector was unavailable: parked, still pending, not collected, not issued to the platform (so not posted either).
        (await Parked(invoice)).ShouldBe($"{PrerequisiteCodes.FiscalConnectorUnavailable} STUB");
        (await Invoice(_a, invoice)).GetProperty("status").GetString().ShouldBe("PendingFiscalisation");
        (await Collections(A, invoice)).ShouldBe(0L);
        (await Outbox(A, "billing.InvoiceIssued", invoice)).ShouldBeEmpty();

        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Validate);
        await Retry(invoice);

        var final = await Invoice(_a, invoice);
        final.GetProperty("status").GetString().ShouldBe("Issued");
        final.GetProperty("invoiceNumber").GetString().ShouldBe(number, "the number taken at issue stands (X5)");
        final.GetProperty("fiscalReference").GetString().ShouldBe($"STUB-{number}");
        final.TryGetProperty("fiscalisedAt", out var at).ShouldBeTrue();
        at.ValueKind.ShouldBe(JsonValueKind.String);
        // Final: issued to the platform with its fiscal reference (the merge field of its documents), and collected.
        var issued = (await Outbox(A, "billing.InvoiceIssued", invoice)).Single();
        issued.GetProperty("fiscalReference").GetString().ShouldBe($"STUB-{number}");
        (await Collections(A, invoice)).ShouldBe(1L);
    }

    [Fact]
    public async Task ARejectionParks_AndARetryAfterTheCauseIsPutRightMakesTheInvoiceFinal_INT009_ADR022()
    {
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Reject);
        var (_, invoice) = await _a.IssueInvoice(120m, Today);
        var number = (await Invoice(_a, invoice)).GetProperty("invoiceNumber").GetString()!;
        await _factory.DrainOutbox();

        (await Parked(invoice)).ShouldBe($"{PrerequisiteCodes.FiscalisationRejected} STUB:{number}");
        (await Invoice(_a, invoice)).GetProperty("status").GetString().ShouldBe("PendingFiscalisation");
        (await Collections(A, invoice)).ShouldBe(0L);

        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Validate);
        await Retry(invoice);

        (await Invoice(_a, invoice)).GetProperty("fiscalReference").GetString().ShouldBe($"STUB-{number}");
        (await fixture.Database.ScalarAsOwner<string>("SELECT status FROM integration.parked_delivery WHERE aggregate_id = @i AND consumer = @c",
            ("i", invoice), ("c", IntegrationConsumer))).ShouldBe("RESOLVED");
        (await Collections(A, invoice)).ShouldBe(1L);
    }

    [Fact]
    public async Task WithoutARuleForTheJurisdiction_AnInvoiceIsFinalWhenIssued_AsBefore_AndTenantsDontSeeEachOthers_INT009()
    {
        var (_, invoice) = await _b.IssueInvoice(200m, Today);

        var view = await Invoice(_b, invoice);
        view.GetProperty("status").GetString().ShouldBe("Issued");
        view.GetProperty("fiscalConnectorCode").ValueKind.ShouldBe(JsonValueKind.Null);
        view.GetProperty("fiscalReference").ValueKind.ShouldBe(JsonValueKind.Null);
        (await Outbox(B, "integration.FiscalisationRequested", invoice)).ShouldBeEmpty();
        (await Outbox(B, "billing.InvoiceIssued", invoice)).Single().GetProperty("fiscalReference").ValueKind.ShouldBe(JsonValueKind.Null);
        await _factory.DrainOutbox();
        (await Collections(B, invoice)).ShouldBe(1L);

        // Cross-tenant: tenant A's pending invoice is not found from tenant B, nor B's from A; B's rule table holds nothing of A's.
        var (_, aInvoice) = await _a.IssueInvoice(80m, Today);
        (await _b.GetAsync($"/api/v1/billing/invoices/{aInvoice}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _a.GetAsync($"/api/v1/billing/invoices/{invoice}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM billing.cfg_fiscalisation_rules WHERE tenant_id = @t", ("t", B))).ShouldBe(0L);
        await _factory.DrainOutbox();
    }

    [Fact]
    public async Task ACreditNote_IsRefusedWhileItsInvoiceIsPending_AndIsItselfPendingUntilValidated_INT009()
    {
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Unavailable);
        var (_, invoice) = await _a.IssueInvoice(500m, Today);
        var refused = await _a.Send(HttpMethod.Post, $"/api/v1/billing/invoices/{invoice}/credit-notes", new { amount = 50m, reasonCode = "GOODWILL" }, idempotent: true);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await refused.Code()).ShouldBe(Insys.BuildingBlocks.Domain.ErrorCodes.InvalidStateTransition);

        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Validate);
        await _factory.DrainOutbox();
        await Retry(invoice);
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Unavailable);

        var raised = await _a.Send(HttpMethod.Post, $"/api/v1/billing/invoices/{invoice}/credit-notes", new { amount = 50m, reasonCode = "GOODWILL" }, idempotent: true);
        raised.StatusCode.ShouldBe(HttpStatusCode.Created, await raised.Content.ReadAsStringAsync());
        var credit = await raised.Json();
        var creditNote = credit.GetProperty("id").GetGuid();
        credit.GetProperty("status").GetString().ShouldBe("PendingFiscalisation");
        await _factory.DrainOutbox();
        (await Outbox(A, "billing.CreditNoteIssued", creditNote)).ShouldBeEmpty();

        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Validate);
        await Retry(creditNote);

        var final = await Invoice(_a, creditNote);
        final.GetProperty("status").GetString().ShouldBe("Issued");
        var number = final.GetProperty("invoiceNumber").GetString()!;
        final.GetProperty("fiscalReference").GetString().ShouldBe($"STUB-{number}");
        var issued = (await Outbox(A, "billing.CreditNoteIssued", creditNote)).Single();
        (issued.GetProperty("fiscalReference").GetString(), issued.GetProperty("reasonCode").GetString(), issued.GetProperty("invoiceOutstanding").GetDecimal())
            .ShouldBe(($"STUB-{number}", "GOODWILL", 450m));
    }

    [Fact]
    public async Task AReceiptIsFiscalisedOnlyWhereConfigured_AndItsNoticeCarriesTheFiscalReference_INT009_BIL005()
    {
        var receipts = new Dictionary<Guid, Guid>();
        foreach (var (tenant, client) in new[] { (A, _a), (B, _b) })
        {
            var (_, invoice) = await client.IssueInvoice(90m, Today);
            await _factory.DrainOutbox();
            var payment = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM payment.payment WHERE tenant_id = @t AND business_ref_id = @i", ("t", tenant), ("i", invoice));
            (await client.SimulatorCallback(_factory, fixture.Database, payment, "PAID")).StatusCode.ShouldBe(HttpStatusCode.OK);
            await _factory.DrainOutbox();
            receipts[tenant] = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM billing.receipt WHERE tenant_id = @t AND payment_id = @p", ("t", tenant), ("p", payment));
        }

        // Tenant B doesn't fiscalise receipts: the receipt is final at once and its notice has no fiscal reference.
        var plain = (await Outbox(B, "communication.NotificationRequested", receipts[B])).Single();
        plain.GetProperty("mergeValues").TryGetProperty("fiscal_reference", out _).ShouldBeFalse();
        (await fixture.Database.ScalarAsOwner<string>("SELECT fiscal_connector_code FROM billing.receipt WHERE id = @r", ("r", receipts[B]))).ShouldBeNull();

        // Tenant A does: validated by the stub, recorded insert-only, and the notice carries the fiscal reference as a merge field.
        var number = await fixture.Database.ScalarAsOwner<string>("SELECT receipt_number FROM billing.receipt WHERE id = @r", ("r", receipts[A]));
        (await fixture.Database.ScalarAsOwner<string>("SELECT fiscal_reference FROM billing.receipt_fiscalisation WHERE receipt_id = @r", ("r", receipts[A])))
            .ShouldBe($"STUB-{number}");
        var notice = (await Outbox(A, "communication.NotificationRequested", receipts[A])).Single();
        notice.GetProperty("mergeValues").GetProperty("fiscal_reference").GetString().ShouldBe($"STUB-{number}");
        await Should.ThrowAsync<Npgsql.PostgresException>(() => fixture.Database.ExecuteAsOwner(
            "UPDATE billing.receipt_fiscalisation SET fiscal_reference = 'CHANGED' WHERE receipt_id = @r", ("r", receipts[A])));
    }

    [Fact]
    public async Task NumbersStayUnbroken_ThroughPendingAndFinalInvoices_INT009_X5()
    {
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Unavailable);
        var (_, first) = await _a.IssueInvoice(10m, Today);
        await _factory.DrainOutbox();
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Validate);
        var (_, second) = await _a.IssueInvoice(11m, Today);
        await _factory.DrainOutbox();

        var numbers = new[] { first, second }.Select(async id => (await Invoice(_a, id)).GetProperty("invoiceNumber").GetString()!).Select(t => t.Result).ToList();
        long.Parse(numbers[1][^6..]).ShouldBe(long.Parse(numbers[0][^6..]) + 1);
        (await Invoice(_a, first)).GetProperty("status").GetString().ShouldBe("PendingFiscalisation");
        (await Invoice(_a, second)).GetProperty("status").GetString().ShouldBe("Issued");
        StubTaxAuthority.Set(A, StubTaxAuthority.Mode.Validate);
        await Retry(first);
    }

    private static async Task<JsonElement> Invoice(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"/api/v1/billing/invoices/{id}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Json();
    }

    private Task<long> Collections(Guid tenant, Guid invoice) =>
        fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM payment.payment WHERE tenant_id = @t AND business_ref_type = 'INVOICE' AND business_ref_id = @i",
            ("t", tenant), ("i", invoice));

    /// <summary>The payloads of the events of a type a module's outbox holds about a record, by the record's ID in the payload or as the aggregate.</summary>
    private async Task<List<JsonElement>> Outbox(Guid tenant, string eventType, Guid id)
    {
        var schema = eventType.StartsWith("billing.", StringComparison.Ordinal) || eventType.StartsWith("communication.", StringComparison.Ordinal)
                     || eventType == "integration.FiscalisationRequested" ? "billing" : "integration";
        var payloads = await fixture.Database.ScalarAsOwner<string>(
            $"SELECT coalesce(json_agg(payload ORDER BY created_at), '[]'::json)::text FROM {schema}.outbox_event WHERE tenant_id = @t AND event_type = @e AND (aggregate_id = @i OR payload::text LIKE '%' || @i::text || '%')",
            ("t", tenant), ("e", eventType), ("i", id));
        return JsonDocument.Parse(payloads!).RootElement.EnumerateArray().Select(p => p.Clone()).ToList();
    }

    private Task<string?> Parked(Guid document) =>
        fixture.Database.ScalarAsOwner<string>(
            "SELECT prerequisite_code || ' ' || prerequisite_item FROM integration.parked_delivery WHERE aggregate_id = @i AND consumer = @c AND status = 'PARKED'",
            ("i", document), ("c", IntegrationConsumer));

    /// <summary>An operator's retry of the document's parked fiscalisation (IRecordDeliveries), run by the parking job, then the events it raises.</summary>
    private async Task Retry(Guid document)
    {
        var aggregateType = await fixture.Database.ScalarAsOwner<string>(
            "SELECT aggregate_type FROM integration.parked_delivery WHERE aggregate_id = @i AND consumer = @c ORDER BY created_at DESC LIMIT 1", ("i", document), ("c", IntegrationConsumer));
        if (aggregateType is null)
        {
            await _factory.DrainOutbox();
            return;
        }

        (await _factory.Services.GetRequiredService<IRecordDeliveries>().Retry(A, IntegrationConsumer, aggregateType, document, CancellationToken.None)).ShouldBeGreaterThanOrEqualTo(0);
        await _factory.Services.GetRequiredService<ParkingJob>().RunForTenant(A, CancellationToken.None);
        await _factory.DrainOutbox();
    }
}
