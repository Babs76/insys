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
using Insys.Payments.Contracts;

namespace Insys.IntegrationTests;

/// <summary>
/// BIL-006, OQ-247 item 4 (Ade, 2 January 2027, option B), through the API and the outbox: with the tenant's automatic allocation on (tenant A), the payer's
/// credit pays an invoice in the transaction that issues it, and the debit order collects only what is left, nothing when the credit paid it all; with it off
/// (tenant B), an invoice is collected in full, as before.
/// </summary>
public sealed class CreditAtIssueTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid A = DatabaseFixture.TenantA;
    private static readonly Guid B = DatabaseFixture.TenantB;
    private static readonly DateOnly Today = TestClock.Today;

    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        foreach (var tenant in new[] { A, B })
        {
            await fixture.Database.SeedBillingAndPayments(tenant, Today.AddDays(-30));
            await fixture.Database.UserWithPermissions(tenant, "credit-clerk", BillingPermissions.AccountRead, BillingPermissions.AccountCreate, BillingPermissions.AccountUpdate,
                BillingPermissions.InvoiceRead, BillingPermissions.InvoiceCreate, BillingPermissions.PayerCreditRead, PaymentPermissions.PaymentRead);
        }

        await fixture.Database.SeedStatic(A, "billing.cfg_credit_settings", "EFFECTIVE", "CREDIT", Today.AddDays(-30), ("setting_code", "DEFAULT"), ("auto_allocate_credit", true));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task AnInvoiceFullyPaidByCreditAtIssue_IsNotCollected_AndItsIssueEventSaysSo_BIL006_OQ247()
    {
        var (invoice, credit) = await IssueWithCredit(A, credit: 500m, instalment: 300m);

        var view = await Get(A, $"/api/v1/billing/invoices/{invoice}");
        (view.GetProperty("status").GetString(), view.GetProperty("allocatedAmount").GetDecimal(), view.GetProperty("outstanding").GetDecimal()).ShouldBe(("Paid", 300m, 0m));
        (await Issued(A, invoice)).GetProperty("amountToCollect").GetDecimal().ShouldBe(0m);
        await _factory.DrainOutbox();
        (await Collections(A, invoice)).ShouldBe(0L, "nothing is left to collect, so no collection is created");
        (await Get(A, $"/api/v1/billing/payer-credits/{credit}")).GetProperty("balance").GetDecimal().ShouldBe(200m);
    }

    [Fact]
    public async Task AnInvoicePartlyPaidByCreditAtIssue_IsCollectedOnlyForTheRest_BIL006_OQ247()
    {
        var (invoice, _) = await IssueWithCredit(A, credit: 120m, instalment: 300m);

        (await Issued(A, invoice)).GetProperty("amountToCollect").GetDecimal().ShouldBe(180m);
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<decimal>("SELECT amount FROM payment.payment WHERE tenant_id = @t AND business_ref_id = @i", ("t", A), ("i", invoice))).ShouldBe(180m);
    }

    [Fact]
    public async Task WithTheSettingOff_TheCreditIsLeftAndTheInvoiceIsCollectedInFull_AsBefore_BIL006_OQ247()
    {
        var (invoice, credit) = await IssueWithCredit(B, credit: 500m, instalment: 300m);

        (await Get(B, $"/api/v1/billing/invoices/{invoice}")).GetProperty("status").GetString().ShouldBe("Issued");
        (await Issued(B, invoice)).GetProperty("amountToCollect").GetDecimal().ShouldBe(300m);
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<decimal>("SELECT amount FROM payment.payment WHERE tenant_id = @t AND business_ref_id = @i", ("t", B), ("i", invoice))).ShouldBe(300m);
        (await Get(B, $"/api/v1/billing/payer-credits/{credit}")).GetProperty("balance").GetDecimal().ShouldBe(500m);
    }

    [Fact]
    public async Task ACreditInAnotherCurrency_IsNotUsedAtIssue_BIL006_OQ247()
    {
        var (invoice, credit) = await IssueWithCredit(A, credit: 500m, instalment: 300m, creditCurrency: "USD");

        (await Issued(A, invoice)).GetProperty("amountToCollect").GetDecimal().ShouldBe(300m);
        await _factory.DrainOutbox();
        (await Collections(A, invoice)).ShouldBe(1L);
        (await Get(A, $"/api/v1/billing/payer-credits/{credit}")).GetProperty("balance").GetDecimal().ShouldBe(500m);
    }

    /// <summary>An account for a new payer holding a credit (inserted as Billing holds an overpayment's), then a monthly schedule and its first invoice.</summary>
    private async Task<(Guid Invoice, Guid Credit)> IssueWithCredit(Guid tenant, decimal credit, decimal instalment, string creditCurrency = "ZAR")
    {
        var client = _factory.ClientFor(tenant, "credit-clerk");
        var payer = Guid.CreateVersion7();
        var opened = await client.Send(HttpMethod.Post, "/api/v1/billing/accounts/", new { payerPartyId = payer, currency = "ZAR", collectionMethod = "DEBIT_ORDER" }, idempotent: true);
        opened.StatusCode.ShouldBe(HttpStatusCode.Created, await opened.Content.ReadAsStringAsync());
        var account = (await opened.Json()).GetProperty("id").GetGuid();
        var creditId = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO billing.payer_credit (tenant_id, id, created_at, created_by, payer_party_id, source_billing_account_id, payment_id, payment_ref, amount, currency, credit_date)
            VALUES (@t, @id, now(), 'seed', @payer, @account, @payment, 'PAY-CREDIT-SEED', @amount, @currency, @day)
            """, ("t", tenant), ("id", creditId), ("payer", payer), ("account", account), ("payment", Guid.CreateVersion7()), ("amount", credit), ("currency", creditCurrency),
            ("day", Today.AddDays(-1)));
        (await client.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/schedules", new
        {
            sourceDomain = "GENERAL", policyRef = Guid.CreateVersion7(), productVersionRef = "TEST v1", frequency = "MONTHLY", startDate = Today, endDate = Today.AddMonths(11),
            instalmentAmount = instalment,
        }, idempotent: true)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var issued = await client.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{account}/invoices", new { asOf = Today }, idempotent: true);
        issued.StatusCode.ShouldBe(HttpStatusCode.OK, await issued.Content.ReadAsStringAsync());
        return ((await issued.Json()).EnumerateArray().Single().GetProperty("id").GetGuid(), creditId);
    }

    private async Task<JsonElement> Get(Guid tenant, string path)
    {
        var response = await _factory.ClientFor(tenant, "credit-clerk").GetAsync(path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Json();
    }

    private async Task<JsonElement> Issued(Guid tenant, Guid invoice) =>
        JsonDocument.Parse((await fixture.Database.ScalarAsOwner<string>(
            "SELECT payload::text FROM billing.outbox_event WHERE tenant_id = @t AND event_type = 'billing.InvoiceIssued' AND aggregate_id = @i", ("t", tenant), ("i", invoice)))!)
            .RootElement.Clone();

    private Task<long> Collections(Guid tenant, Guid invoice) =>
        fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM payment.payment WHERE tenant_id = @t AND business_ref_type = 'INVOICE' AND business_ref_id = @i",
            ("t", tenant), ("i", invoice));
}
