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
using System.Net.Http.Json;
using Insys.Billing.Contracts;
using Insys.Payments.Contracts;

namespace Insys.Payments.Tests;

/// <summary>
/// Payments against the real schema, through the API: a reversal, once a second person approves it (PAY-006), writes a reversing allocation row
/// for each allocation, which the original points to (fk_payment_allocation_reversed_by_id), and the invoice reopens; every payment received
/// gets a numbered receipt, and a reversed one a reversal receipt (BIL-005, BIL-012); independent of any domain module.
/// </summary>
public sealed class PaymentPersistenceTests(PostgresServer server) : IAsyncLifetime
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
            BillingPermissions.InvoiceRead, BillingPermissions.InvoiceCreate, PaymentPermissions.PaymentRead, PaymentPermissions.PaymentResolve, PaymentPermissions.PaymentUpdate,
            PaymentPermissions.CallbackEndpointUpdate, Insys.Workflow.Contracts.WorkflowPermissions.ApprovalRead, Insys.Workflow.Contracts.WorkflowPermissions.ApprovalApprove);
        // PAY-006: a second person, with authority for PAYMENT_REVERSAL, decides the reversal.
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
    public async Task AReversal_WaitsForASecondPersonsApproval_ThenWritesReversingAllocations_AndTheInvoiceReopens_PAY006()
    {
        var payment = await PaidInvoice(250m);

        var requested = await _client.PostAsJsonAsync($"/api/v1/payments/payments/{payment.Payment}/reverse", new { reason = "Returned unpaid" });

        requested.StatusCode.ShouldBe(HttpStatusCode.Accepted, await requested.Content.ReadAsStringAsync());
        var waiting = await requested.Json();
        waiting.GetProperty("status").GetString().ShouldBe("Succeeded");
        waiting.GetProperty("reversalRequest").GetProperty("reason").GetString().ShouldBe("Returned unpaid");
        await _factory.DrainOutbox();
        (await Status(payment.Invoice)).ShouldBe("Paid");
        var approval = await Approval(payment.Payment);
        (await _db.ScalarAsOwner<decimal>("SELECT authority_limit FROM workflow.approval WHERE id = @a", ("a", approval))).ShouldBe(250m);
        // A second request while one waits is refused, and the requester never decides it (SRS-002).
        (await _client.PostAsJsonAsync($"/api/v1/payments/payments/{payment.Payment}/reverse", new { reason = "Again" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await _client.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).IsSuccessStatusCode.ShouldBeFalse();

        await Approve(approval);

        var reversed = await (await _client.GetAsync($"/api/v1/payments/payments/{payment.Payment}")).Json();
        reversed.GetProperty("status").GetString().ShouldBe("Reversed");
        reversed.GetProperty("reversalRequest").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        (await _db.ScalarAsOwner<Guid>("SELECT reversal_approval_id FROM payment.payment WHERE id = @p", ("p", payment.Payment))).ShouldBe(approval);
        (await _db.ScalarAsOwner<long>("""
            SELECT count(*) FROM payment.payment_allocation o JOIN payment.payment_allocation r ON r.tenant_id = o.tenant_id AND r.id = o.reversed_by_id
            WHERE o.payment_id = @p AND r.allocation_rule = 'REVERSAL' AND r.amount = o.amount
            """, ("p", payment.Payment))).ShouldBe(1L);
        (await Status(payment.Invoice)).ShouldBe("Issued");
    }

    [Fact]
    public async Task AReversalRejected_LeavesThePaymentSucceeded_PAY006()
    {
        var payment = await PaidInvoice(250m);
        (await _client.PostAsJsonAsync($"/api/v1/payments/payments/{payment.Payment}/reverse", new { reason = "Returned unpaid" })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await _factory.DrainOutbox();

        var rejected = await _checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{await Approval(payment.Payment)}/reject", new { reason = "It was paid" }, ifMatch: "\"1\"");
        rejected.StatusCode.ShouldBe(HttpStatusCode.NoContent, await rejected.Content.ReadAsStringAsync());
        await _factory.DrainOutbox();

        var view = await (await _client.GetAsync($"/api/v1/payments/payments/{payment.Payment}")).Json();
        (view.GetProperty("status").GetString(), view.GetProperty("reversalRequest").ValueKind).ShouldBe(("Succeeded", System.Text.Json.JsonValueKind.Null));
        (await Status(payment.Invoice)).ShouldBe("Paid");
    }

    [Fact]
    public async Task ReversedPayment_IsNotReversedAgain_NorAllocatedAgain()
    {
        var payment = await PaidInvoice(250m);
        (await _client.PostAsJsonAsync($"/api/v1/payments/payments/{payment.Payment}/reverse", new { reason = "Returned unpaid" })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await _factory.DrainOutbox();
        await Approve(await Approval(payment.Payment));

        (await _client.PostAsJsonAsync($"/api/v1/payments/payments/{payment.Payment}/reverse", new { reason = "Again" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await _client.PostAsync($"/api/v1/payments/payments/{payment.Payment}/allocate", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await _db.ScalarAsOwner<long>("SELECT count(*) FROM payment.payment_allocation WHERE payment_id = @p", ("p", payment.Payment))).ShouldBe(2L);
    }

    [Fact]
    public async Task APaymentReceived_GetsANumberedReceiptDatedTheBusinessDate_WithItsAllocationsCover_AndThePayerIsNotified_BIL005_BIL012()
    {
        var payment = await PaidInvoice(250m);

        var receipt = await Receipt(payment.Payment);

        (receipt.GetProperty("kind").GetString(), receipt.GetProperty("receiptDate").GetString()).ShouldBe(("Receipt", Today.ToString("yyyy-MM-dd")));
        receipt.GetProperty("receiptNumber").GetString().ShouldBe($"RCT-{Today.Year}-000001", "the first of the tenant's unbroken sequence for the year (X5)");
        (receipt.GetProperty("amount").GetDecimal(), receipt.GetProperty("currency").GetString(), receipt.GetProperty("collectingBank").GetString()).ShouldBe((250m, "ZAR", "SIMULATOR"));
        var paymentRef = await _db.ScalarAsOwner<string>("SELECT payment_ref FROM payment.payment WHERE id = @p", ("p", payment.Payment));
        receipt.GetProperty("narration").GetString().ShouldBe($"Premium payment {paymentRef}");
        var payer = await _db.ScalarAsOwner<Guid>("SELECT payer_party_id FROM billing.billing_account a JOIN billing.invoice i ON i.billing_account_id = a.id WHERE i.id = @i",
            ("i", payment.Invoice));
        receipt.GetProperty("payerPartyId").GetGuid().ShouldBe(payer);
        var allocation = receipt.GetProperty("allocations").EnumerateArray().Single();
        (allocation.GetProperty("invoiceId").GetGuid(), allocation.GetProperty("amount").GetDecimal()).ShouldBe((payment.Invoice, 250m));
        (allocation.GetProperty("coverFrom").GetString(), allocation.GetProperty("coverTo").GetString())
            .ShouldBe((Today.ToString("yyyy-MM-dd"), Today.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd")));
        (await (await _client.GetAsync($"/api/v1/billing/receipts/{receipt.GetProperty("id").GetGuid()}")).Json()).GetProperty("receiptNumber").GetString()
            .ShouldBe(receipt.GetProperty("receiptNumber").GetString());

        // The payer is told, through Communications, with business references only.
        (await _db.ScalarAsOwner<long>("""
            SELECT count(*) FROM billing.outbox_event WHERE event_type = 'communication.NotificationRequested' AND aggregate_id = @r
              AND payload::text LIKE '%RECEIPT_NOTICE%' AND payload::text NOT LIKE '%Premium payment%'
            """, ("r", receipt.GetProperty("id").GetGuid()))).ShouldBe(1L);
    }

    [Fact]
    public async Task AReversedPaymentsReceipt_IsReversedByAReceiptOfItsOwn_AndAReceiptIsNeverChanged_BIL012_FIN002()
    {
        var payment = await PaidInvoice(250m);
        var original = await Receipt(payment.Payment);
        (await _client.PostAsJsonAsync($"/api/v1/payments/payments/{payment.Payment}/reverse", new { reason = "Cheque returned" })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await _factory.DrainOutbox();
        await Approve(await Approval(payment.Payment));

        var receipts = (await (await _client.GetAsync($"/api/v1/billing/receipts?paymentId={payment.Payment}")).Json()).GetProperty("items").EnumerateArray().ToList();

        receipts.Count.ShouldBe(2);
        var stood = receipts.Single(r => r.GetProperty("kind").GetString() == "Receipt");
        var reversal = receipts.Single(r => r.GetProperty("kind").GetString() == "Reversal");
        (reversal.GetProperty("reversesReceiptId").GetGuid(), reversal.GetProperty("reversalReason").GetString()).ShouldBe((original.GetProperty("id").GetGuid(), "Cheque returned"));
        // X5: a reversal is a receipt, the next number of the receipts' sequence.
        (original.GetProperty("receiptNumber").GetString(), reversal.GetProperty("receiptNumber").GetString()).ShouldBe(($"RCT-{Today.Year}-000001", $"RCT-{Today.Year}-000002"));
        reversal.GetProperty("allocations").EnumerateArray().Single().GetProperty("amount").GetDecimal().ShouldBe(250m);
        stood.GetProperty("reversedByReceiptId").GetGuid().ShouldBe(reversal.GetProperty("id").GetGuid());
        (stood.GetProperty("receiptNumber").GetString(), stood.GetProperty("receiptDate").GetString()).ShouldBe(
            (original.GetProperty("receiptNumber").GetString(), original.GetProperty("receiptDate").GetString()));

        // Insert-only for Billing's role, and refused even to the owner.
        foreach (var table in new[] { "billing.receipt", "billing.receipt_allocation" })
        {
            (await _db.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_billing', '{table}', 'UPDATE')")).ShouldBeFalse(table);
            (await _db.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_billing', '{table}', 'DELETE')")).ShouldBeFalse(table);
        }

        await Should.ThrowAsync<Exception>(() => _db.ExecuteAsOwner("UPDATE billing.receipt SET receipt_date = receipt_date - 1 WHERE id = @r", ("r", original.GetProperty("id").GetGuid())));
    }

    /// <summary>An invoice collected by debit order and confirmed by the provider: received and allocated.</summary>
    private async Task<(Guid Invoice, Guid Payment)> PaidInvoice(decimal amount)
    {
        var (_, invoice) = await _client.IssueInvoice(amount, Today);
        await _factory.DrainOutbox();
        var payment = await _db.ScalarAsOwner<Guid>("SELECT id FROM payment.payment WHERE business_ref_id = @i", ("i", invoice));
        (await _client.SimulatorCallback(_factory, _db, payment, "PAID")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        (await Status(invoice)).ShouldBe("Paid");
        return (invoice, payment);
    }

    private async Task<string?> Status(Guid invoice) =>
        (await (await _client.GetAsync($"/api/v1/billing/invoices/{invoice}")).Json()).GetProperty("status").GetString();

    private async Task<System.Text.Json.JsonElement> Receipt(Guid payment) =>
        (await (await _client.GetAsync($"/api/v1/billing/receipts?paymentId={payment}")).Json()).GetProperty("items").EnumerateArray().Single();

    private Task<Guid> Approval(Guid payment) => _db.ScalarAsOwner<Guid>("""
        SELECT id FROM workflow.approval WHERE business_ref_type = 'PAYMENT' AND business_ref_id = @p AND approval_type = 'PAYMENT_REVERSAL' AND status = 'REQUESTED'
        """, ("p", payment));

    private async Task Approve(Guid approval)
    {
        var approved = await _checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"");
        approved.StatusCode.ShouldBe(HttpStatusCode.NoContent, await approved.Content.ReadAsStringAsync());
        await _factory.DrainOutbox();
    }
}
