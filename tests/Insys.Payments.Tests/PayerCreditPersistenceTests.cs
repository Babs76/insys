/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Payments.Tests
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
using Npgsql;

namespace Insys.Payments.Tests;

/// <summary>
/// Payers' credits against the real schema, through the API (BIL-006; A-001 design note (e), decision A-2; OQ-233 slice 2): what a received payment
/// leaves over once Payments has allocated it becomes a credit on the payer, remembering the account it came from; it is allocated on request, or
/// automatically to the oldest amount due when the tenant turns that on, never in another currency; a reversed payment takes it back; the credit and its
/// movements are insert-only under forced row-level security, and another tenant never sees them.
/// </summary>
public sealed class PayerCreditPersistenceTests(PostgresServer server) : IAsyncLifetime
{
    private static readonly Guid Tenant = TestTenants.A;
    private static readonly DateOnly Today = TestClock.Today;
    private TestDatabase _db = null!;
    private InsysApiFactory _factory = null!;
    private HttpClient _client = null!;
    private HttpClient _checker = null!;

    public async ValueTask InitializeAsync()
    {
        _db = await server.CreateMigratedDatabase();
        await _db.SeedTenant(Tenant, "TENA");
        await _db.UserWithPermissions(Tenant, "cashier", BillingPermissions.AccountRead, BillingPermissions.AccountCreate, BillingPermissions.AccountUpdate,
            BillingPermissions.InvoiceRead, BillingPermissions.InvoiceCreate, BillingPermissions.PayerCreditRead, BillingPermissions.PayerCreditAllocate,
            PaymentPermissions.PaymentRead, PaymentPermissions.PaymentCreate, PaymentPermissions.PaymentUpdate, PaymentPermissions.PaymentResolve,
            PaymentPermissions.CallbackEndpointUpdate,
            Insys.Workflow.Contracts.WorkflowPermissions.ApprovalRead);
        var checker = await _db.UserWithPermissions(Tenant, "reversal-checker", PaymentPermissions.PaymentRead, BillingPermissions.InvoiceRead,
            Insys.Workflow.Contracts.WorkflowPermissions.ApprovalRead, Insys.Workflow.Contracts.WorkflowPermissions.ApprovalApprove);
        var approver = await _db.RoleWithPermissions(Tenant);
        await _db.AssignRole(Tenant, checker, approver);
        await _db.SeedStatic(Tenant, "workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", "AUTH-REVERSAL", Today.AddDays(-30), ("role_code", approver),
            ("transaction_type", PaymentApprovals.ReversalApprovalType), ("limit_value", 1_000_000m), ("delegation_allowed", false));
        await _db.SeedStatic(Tenant, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE-A", Today.AddDays(-30),
            ("tenant", "A"), ("base_currency", "ZAR"), ("languages", new[] { "en" }), ("default_language", "en"), ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        await _db.SeedBillingAndPayments(Tenant, Today.AddDays(-30));
        _factory = new InsysApiFactory(_db);
        _client = _factory.ClientFor(Tenant, "cashier");
        _checker = _factory.ClientFor(Tenant, "reversal-checker");
    }

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task AnOverpayment_BecomesACreditOnThePayer_RememberingItsAccount_AndIsAllocatedOnRequestToAnotherOfTheirAccounts_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (first, firstInvoice) = await Bill(payer, 250m);
        var (_, secondInvoice) = await Bill(payer, 100m);

        var payment = await Pay(first, 400m);

        (await Status(firstInvoice)).ShouldBe("Paid");
        (await (await _client.GetAsync($"/api/v1/payments/payments/{payment}")).Json()).GetProperty("creditedAmount").GetDecimal().ShouldBe(150m);
        var credit = (await (await _client.GetAsync($"/api/v1/billing/payer-credits?payerPartyId={payer}")).Json()).GetProperty("items").EnumerateArray().Single();
        (credit.GetProperty("amount").GetDecimal(), credit.GetProperty("balance").GetDecimal(), credit.GetProperty("currency").GetString(), credit.GetProperty("status").GetString())
            .ShouldBe((150m, 150m, "ZAR", "Open"));
        (credit.GetProperty("sourceBillingAccountId").GetGuid(), credit.GetProperty("paymentId").GetGuid(), credit.GetProperty("creditDate").GetString())
            .ShouldBe((first, payment, Today.ToString("yyyy-MM-dd")));
        // The tenant hasn't turned automatic allocation on, so the payer's other account still owes.
        (await Status(secondInvoice)).ShouldBe("Issued");
        var id = credit.GetProperty("id").GetGuid();

        (await (await _client.Send(HttpMethod.Post, $"/api/v1/billing/payer-credits/{id}/allocations", new { invoiceId = secondInvoice, amount = 200m }, idempotent: true))
            .Code()).ShouldBe("PAYER_CREDIT_EXCEEDED");
        var allocated = await _client.Send(HttpMethod.Post, $"/api/v1/billing/payer-credits/{id}/allocations", new { invoiceId = secondInvoice }, idempotent: true);

        allocated.StatusCode.ShouldBe(HttpStatusCode.Created, await allocated.Content.ReadAsStringAsync());
        var view = await allocated.Json();
        view.GetProperty("balance").GetDecimal().ShouldBe(50m);
        var movement = view.GetProperty("movements").EnumerateArray().Single();
        (movement.GetProperty("kind").GetString(), movement.GetProperty("amount").GetDecimal(), movement.GetProperty("invoiceId").GetGuid(), movement.GetProperty("automatic").GetBoolean())
            .ShouldBe(("Allocation", 100m, secondInvoice, false));
        (await Status(secondInvoice)).ShouldBe("Paid");
        (await (await _client.GetAsync($"/api/v1/billing/payer-credits?payerPartyId={payer}&open=true")).Json()).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await (await _client.GetAsync($"/api/v1/billing/payer-credits?payerPartyId={payer}&open=false")).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task ACredit_NeverPaysAnAmountDueInAnotherCurrency_BIL006()
    {
        var payer = Guid.CreateVersion7();
        var (first, _) = await Bill(payer, 250m);
        var (_, dollars) = await Bill(payer, 100m, currency: "USD");
        await Pay(first, 400m);
        var id = await CreditOf(payer);

        var refused = await _client.Send(HttpMethod.Post, $"/api/v1/billing/payer-credits/{id}/allocations", new { invoiceId = dollars }, idempotent: true);

        (await refused.Code()).ShouldBe("CURRENCY_MISMATCH");
        (await Status(dollars)).ShouldBe("Issued");
        (await (await _client.GetAsync($"/api/v1/billing/payer-credits/{id}")).Json()).GetProperty("balance").GetDecimal().ShouldBe(150m);
    }

    [Fact]
    public async Task WithTheTenantsSettingOn_ACreditPaysThePayersOldestAmountDue_AcrossTheirAccounts_AndLaterInvoicesToo_BIL006()
    {
        await _db.SeedStatic(Tenant, "billing.cfg_credit_settings", "EFFECTIVE", "DEFAULT", Today.AddDays(-30), ("setting_code", "DEFAULT"), ("auto_allocate_credit", true));
        var payer = Guid.CreateVersion7();
        var (_, older) = await Bill(payer, 100m, start: Today.AddDays(-10));
        var (_, dollars) = await Bill(payer, 10m, start: Today.AddDays(-20), currency: "USD");
        var (first, firstInvoice) = await Bill(payer, 250m);

        await Pay(first, 400m);

        (await Status(firstInvoice), await Status(older), await Status(dollars)).ShouldBe(("Paid", "Paid", "Issued"));
        var id = await CreditOf(payer);
        var credit = await (await _client.GetAsync($"/api/v1/billing/payer-credits/{id}")).Json();
        credit.GetProperty("balance").GetDecimal().ShouldBe(50m);
        var automatic = credit.GetProperty("movements").EnumerateArray().Single();
        (automatic.GetProperty("invoiceId").GetGuid(), automatic.GetProperty("amount").GetDecimal(), automatic.GetProperty("automatic").GetBoolean(),
            automatic.GetProperty("requestedBy").ValueKind).ShouldBe((older, 100m, true, JsonValueKind.Null));

        // An invoice issued to the payer later is paid from what is left, as it is issued.
        var (_, later) = await Bill(payer, 30m);

        (await Status(later)).ShouldBe("Paid");
        (await (await _client.GetAsync($"/api/v1/billing/payer-credits/{id}")).Json()).GetProperty("balance").GetDecimal().ShouldBe(20m);
    }

    [Fact]
    public async Task AReversedPayment_TakesItsCreditBack_AndReopensWhatTheCreditPaid_BIL006_BIL012()
    {
        var payer = Guid.CreateVersion7();
        var (first, firstInvoice) = await Bill(payer, 250m);
        var (_, secondInvoice) = await Bill(payer, 100m);
        var payment = await Pay(first, 400m);
        var id = await CreditOf(payer);
        (await _client.Send(HttpMethod.Post, $"/api/v1/billing/payer-credits/{id}/allocations", new { invoiceId = secondInvoice }, idempotent: true)).StatusCode
            .ShouldBe(HttpStatusCode.Created);

        (await _client.Send(HttpMethod.Post, $"/api/v1/payments/payments/{payment}/reverse", new { reason = "Cheque returned" })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await _factory.DrainOutbox();
        var approval = await _db.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE business_ref_type = 'PAYMENT' AND business_ref_id = @p AND approval_type = 'PAYMENT_REVERSAL' AND status = 'REQUESTED'
            """, ("p", payment));
        (await _checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();

        (await Status(firstInvoice), await Status(secondInvoice)).ShouldBe(("Issued", "Issued"));
        var credit = await (await _client.GetAsync($"/api/v1/billing/payer-credits/{id}")).Json();
        (credit.GetProperty("status").GetString(), credit.GetProperty("balance").GetDecimal()).ShouldBe(("Reversed", 0m));
        credit.GetProperty("movements").EnumerateArray().Select(m => (m.GetProperty("kind").GetString(), m.GetProperty("amount").GetDecimal()))
            .ShouldBe([("Allocation", 100m), ("AllocationReversal", 100m), ("Reversal", 150m)]);
        (await (await _client.Send(HttpMethod.Post, $"/api/v1/billing/payer-credits/{id}/allocations", new { invoiceId = secondInvoice }, idempotent: true)).Code())
            .ShouldBe("INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task ACreditAndItsMovements_AreInsertOnly_UnderForcedRowLevelSecurity_AndAnotherTenantNeverSeesThem_BIL006_FIN002()
    {
        var payer = Guid.CreateVersion7();
        var (first, _) = await Bill(payer, 250m);
        var (_, secondInvoice) = await Bill(payer, 100m);
        await Pay(first, 400m);
        var id = await CreditOf(payer);
        (await _client.Send(HttpMethod.Post, $"/api/v1/billing/payer-credits/{id}/allocations", new { invoiceId = secondInvoice, amount = 10m }, idempotent: true)).StatusCode
            .ShouldBe(HttpStatusCode.Created);

        foreach (var table in new[] { "billing.payer_credit", "billing.payer_credit_movement" })
        {
            (await _db.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_billing', '{table}', 'UPDATE')")).ShouldBeFalse(table);
            (await _db.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_billing', '{table}', 'DELETE')")).ShouldBeFalse(table);
            (await _db.ScalarAsOwner<bool>($"SELECT relforcerowsecurity FROM pg_class WHERE oid = '{table}'::regclass")).ShouldBeTrue(table);
        }

        await Should.ThrowAsync<Exception>(() => _db.ExecuteAsOwner("UPDATE billing.payer_credit SET amount = amount + 1 WHERE id = @c", ("c", id)));
        await Should.ThrowAsync<Exception>(() => _db.ExecuteAsOwner("DELETE FROM billing.payer_credit_movement WHERE credit_id = @c", ("c", id)));

        // Another tenant: nothing through the API, and nothing on Billing's own connection under its tenant.
        await _db.SeedTenant(TestTenants.B, "TENB");
        await _db.UserWithPermissions(TestTenants.B, "cashier-b", BillingPermissions.PayerCreditRead, BillingPermissions.PayerCreditAllocate, BillingPermissions.InvoiceRead);
        var other = _factory.ClientFor(TestTenants.B, "cashier-b");
        (await other.GetAsync($"/api/v1/billing/payer-credits/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await (await other.GetAsync($"/api/v1/billing/payer-credits?payerPartyId={payer}")).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await other.Send(HttpMethod.Post, $"/api/v1/billing/payer-credits/{id}/allocations", new { invoiceId = secondInvoice }, idempotent: true)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
        await using var connection = new NpgsqlConnection(_db.ConnectionFor("insys_billing"));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", connection, transaction))
        {
            set.Parameters.AddWithValue("t", TestTenants.B.ToString());
            await set.ExecuteScalarAsync();
        }

        await using var count = new NpgsqlCommand("SELECT (SELECT count(*) FROM billing.payer_credit) + (SELECT count(*) FROM billing.payer_credit_movement)", connection, transaction);
        ((long)(await count.ExecuteScalarAsync())!).ShouldBe(0L);
    }

    /// <summary>An account of the payer billed monthly by debit order from <paramref name="start"/>, and its first invoice (left unpaid: its collection isn't confirmed).</summary>
    private async Task<(Guid Account, Guid Invoice)> Bill(Guid payer, decimal instalment, DateOnly? start = null, string currency = "ZAR")
    {
        var from = start ?? Today;
        var account = await _client.Send(HttpMethod.Post, "/api/v1/billing/accounts/", new { payerPartyId = payer, currency, collectionMethod = "DEBIT_ORDER" }, idempotent: true);
        account.StatusCode.ShouldBe(HttpStatusCode.Created, await account.Content.ReadAsStringAsync());
        var accountId = (await account.Json()).GetProperty("id").GetGuid();
        (await _client.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{accountId}/schedules", new
        {
            sourceDomain = "GENERAL", policyRef = Guid.CreateVersion7(), productVersionRef = "TEST v1", frequency = "MONTHLY", startDate = from,
            endDate = from.AddMonths(11), instalmentAmount = instalment,
        }, idempotent: true)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var issued = await _client.Send(HttpMethod.Post, $"/api/v1/billing/accounts/{accountId}/invoices", new { asOf = Today }, idempotent: true);
        issued.StatusCode.ShouldBe(HttpStatusCode.OK, await issued.Content.ReadAsStringAsync());
        await _factory.DrainOutbox();
        return (accountId, (await issued.Json()).EnumerateArray().Single().GetProperty("id").GetGuid());
    }

    /// <summary>The payer pays the account, confirmed by the provider: received, allocated, and what is left over held as credit.</summary>
    private async Task<Guid> Pay(Guid account, decimal amount)
    {
        var made = await _client.Send(HttpMethod.Post, "/api/v1/payments/payments", new
        {
            direction = "In", purpose = "PREMIUM", methodCode = "DEBIT_ORDER", amount, currency = "ZAR", businessRefType = "BILLING_ACCOUNT", businessRefId = account,
        }, idempotent: true);
        made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync());
        var payment = (await made.Json()).GetProperty("id").GetGuid();
        (await _client.SimulatorCallback(_factory, _db, payment, "PAID")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        return payment;
    }

    private async Task<Guid> CreditOf(Guid payer) =>
        (await (await _client.GetAsync($"/api/v1/billing/payer-credits?payerPartyId={payer}")).Json()).GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();

    private async Task<string?> Status(Guid invoice) =>
        (await (await _client.GetAsync($"/api/v1/billing/invoices/{invoice}")).Json()).GetProperty("status").GetString();
}
