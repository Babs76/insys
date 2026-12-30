/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Payments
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
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Application.ProviderCallbacks;
using Insys.Payments.Api.StaticData;
using Insys.Payments.Application;
using Insys.Payments.Contracts;
using Insys.Payments.Domain.Payments;
using Insys.Payments.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Payments.Api;

/// <param name="BankAccountId">For a payout: the payee's verified bank account (party.bank_account); account numbers are never sent here.</param>
/// <param name="Narration">For a received payment: what it is for, at most 200 characters, shown on its receipt (BIL-005); ignored for a payout.</param>
public sealed record InitiatePaymentRequest(Direction Direction, string Purpose, [property: BuildingBlocks.Domain.CodeList("payment.ref_payment_methods", "method_code")] string MethodCode, decimal Amount, string Currency, Guid? CounterpartyPartyId,
    string? BusinessRefType, Guid? BusinessRefId, Guid? BankAccountId, string? Narration = null);

public sealed record ResolveUnknownRequest(bool Succeeded, string Evidence);

public sealed record ReversePaymentRequest(string Reason);

public sealed record BuildBatchRequest(
    [property: BuildingBlocks.Domain.OneOf(PaymentPurposes.Refund, PaymentPurposes.ClaimPayout, PaymentPurposes.Commission, PaymentPurposes.CaseRedress)] string Purpose, string Currency);

public sealed record ImportStatementRequest(string AccountRef, StatementLine[] Lines);

/// <param name="ExternalRef">The provider's reference for the payment.</param>
/// <param name="Status">The provider's own status code; mapped by payment.ref_payment_status_mappings.</param>
public sealed record ProviderCallbackRequest(string ExternalRef, string Status);

public sealed record IssueCallbackEndpointRequest([property: BuildingBlocks.Domain.CodeList("payment.mst_payment_provider_and_bank_register", "provider_code")] string ProviderCode, bool RequireClientToken = false);

/// <summary>
/// The Payments module: payments with idempotency (PAY-001), traceable status changes (PAY-002), provider callbacks,
/// payout batches, bank statement reconciliation (PAY-003), and unknown outcomes that go to a person, never to success
/// (PAY-005).
/// </summary>
public sealed class PaymentsModule : IModule
{
    public string Name => "Payments";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => PaymentsFunctions.All;

    /// <summary>Business commands wait for the tenant to be activated (onboarding readiness).</summary>
    public bool TransactsBusiness => true;

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddPaymentsInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        // ADR-023's endpoint is the building blocks' aggregate, audited by its type name.
        AuditTargetTypes.Register(nameof(BuildingBlocks.Domain.ProviderCallbacks.CallbackEndpoint));
        PaymentsStaticDataEndpoints.MapStaticData(api);
        var payments = api.MapGroup("/payments").WithTags(Name).ETagsFromRowVersion();

        payments.MapPost("/payments", async (InitiatePaymentRequest r, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new InitiatePayment($"API:{http.Request.Headers["Idempotency-Key"]}", r.Direction, r.Purpose, r.MethodCode, r.Amount, r.Currency,
                    r.CounterpartyPartyId, r.BusinessRefType, r.BusinessRefId, r.BankAccountId, r.Narration), ct)).ToHttp(view => Results.Created($"/api/v1/payments/payments/{view.Id}", view)))
            .Produces<PaymentView>(StatusCodes.Status201Created)
            .WithName("PaymentsInitiate")
            .WithSummary("Start a payment; its Idempotency-Key is also the payment's own key, so it never moves money twice (PAY-001)")
            .WithDescription("An inbound payment is sent to its provider at once; an outbound one waits for a payout batch. Once received, Billing issues its "
                + "numbered receipt (BIL-005), with the narration given here.")
            .RequirePermission(PaymentPermissions.PaymentCreate)
            .RequireIdempotencyKey();

        payments.MapGet("/payments/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Query(new GetPayment(id), ct)).ToHttp(Results.Ok))
            .Produces<PaymentView>(StatusCodes.Status200OK)
            .WithName("PaymentsGet")
            .WithSummary("Get a payment with its status history (PAY-002) and allocations")
            .RequirePermission(PaymentPermissions.PaymentRead)
            .AlsoChecks(PaymentPermissions.CommissionPayoutRead, "a commission payout is found only by a caller who also holds it");

        payments.MapGet("/payments", async (string? businessRefType, Guid? businessRefId, string? reference, PaymentStatus? status, DateTimeOffset? from, DateTimeOffset? to,
                string? heldReason, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                if (heldReason is not null && heldReason != Payment.DueDiligenceNotCleared)
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "heldReason is not a known held reason.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListPayments(new PaymentSearch(businessRefType, businessRefId, reference, status, from, to, heldReason), afterId, pageSize), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<PaymentView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<PaymentView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("PaymentsList")
            .WithSummary("Payments, oldest first: a business record's (GAP-036), or found by reference, status and initiation time (BR-050)")
            .AlsoChecks(PaymentPermissions.CommissionPayoutRead, "commission payouts are listed only to a caller who also holds it")
            .WithDescription("By business record: a refund (REFUND_REQUEST), claim payment instruction (CLAIM_PAYMENT), invoice (INVOICE), remittance, commission statement "
                + "or case redress (CASE_REDRESS), businessRefType and businessRefId together. Or without one (BR-050): reference (paymentRef or externalRef, exactly), "
                + "status (Unknown included), heldReason (DUE_DILIGENCE_NOT_CLEARED: payouts waiting outside the batches for their payee's due diligence, DE-062) "
                + "and from/to (initiated at or after from, before to, as instants); every filter optional. Only payments in the caller's "
                + "scope are listed. A payment is listed from when it is created, before it completes.")
            .WithKnownValues("businessRefType", PaymentReferenceTypes.Known, "The business record types OFTSure UIP itself pays or collects for (GAP-037).")
            .WithKnownValues("heldReason", [Payment.DueDiligenceNotCleared], "Why a payout is held outside the batches (DE-062); another value is refused (422).")
            .RequirePermission(PaymentPermissions.PaymentRead);

        payments.MapGet("/summary", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new PaymentsSummaryQuery(), ct)).ToHttp(Results.Ok))
            .Produces<BuildingBlocks.Application.DashboardSummary>(StatusCodes.Status200OK)
            .WithName("PaymentsSummary")
            .WithSummary("Dashboard figure PAYMENTS_UNKNOWN (GAP-046): payments waiting for a decision on an unknown outcome, per currency, and the oldest")
            .RequirePermission(PaymentPermissions.PaymentRead)
            .AlsoChecks(PaymentPermissions.CommissionPayoutRead, "commission payouts are counted only for a caller who also holds it");

        payments.MapPost("/payments/{id:guid}/resolve", async (Guid id, ResolveUnknownRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ResolveUnknown(id, r.Succeeded, r.Evidence), ct)).ToHttp(view =>
                    view.ResolutionRequest is null ? Results.Ok(view) : Results.Json(view, statusCode: StatusCodes.Status202Accepted)))
            .Produces<PaymentView>(StatusCodes.Status200OK)
            .Produces<PaymentView>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("PaymentsResolveUnknown")
            .WithSummary("Decide an unknown outcome from the evidence (PAY-005)")
            .WithDescription("BR-042. As failed (succeeded false): decided at once, 200. As succeeded: decided at once (200) only when a bank statement "
                + "line is matched to the payment (by reference and amount, PAY-003), and the evidence records the line; otherwise it is a request for a "
                + "second person's approval, 202 with the payment still Unknown and `resolutionRequest` set. The UNKNOWN_PAYMENT_RESOLUTION approval "
                + "appears in the Workflow inbox; the requester cannot approve it. 409 PAYMENT_RESOLUTION_PENDING while a request waits; "
                + "INVALID_STATE_TRANSITION when the payment is not Unknown.")
            .WithEventualEffects("granted, the payment becomes Succeeded (payment.PaymentSucceeded); rejected, expired or withdrawn, the request is cleared "
                + "and the payment stays Unknown for another decision.")
            .RequirePermission(PaymentPermissions.PaymentResolve);

        payments.MapPost("/payments/{id:guid}/reverse", async (Guid id, ReversePaymentRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReversePayment(id, r.Reason), ct)).ToHttp(view => Results.Json(view, statusCode: StatusCodes.Status202Accepted)))
            .Produces<PaymentView>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("PaymentsReverse")
            .WithSummary("Ask for a succeeded payment and its allocations to be reversed; a second person approves it (PAY-006, PAYMENT_REVERSAL)")
            .WithDescription("202 with the payment still Succeeded and `reversalRequest` set. The PAYMENT_REVERSAL approval appears in the Workflow inbox "
                + "(businessRefType PAYMENT); the requester cannot approve it. 409 INVALID_STATE_TRANSITION when the payment is not Succeeded, or a reversal "
                + "already waits.")
            .WithEventualEffects("granted, the payment becomes Reversed with its allocations (payment.PaymentReversed): its invoices reopen, the ledger "
                + "reverses its posting, and a received payment's receipt is reversed by a reversal receipt (BIL-012). Rejected, expired or withdrawn, the "
                + "request is cleared and the payment stays Succeeded.")
            .RequirePermission(PaymentPermissions.PaymentResolve);

        payments.MapPost("/payments/{id:guid}/allocate", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AllocatePayment(id), ct)).ToHttp(Results.Ok))
            .Produces<PaymentView>(StatusCodes.Status200OK)
            .WithName("PaymentsAllocate")
            .WithSummary("Allocate what is left of a received payment to its invoices (BIL-003); done automatically when it is received")
            .RequirePermission(PaymentPermissions.PaymentUpdate);

        MapCallbackEndpoints(payments);

        payments.MapPost("/payout-batches", async (BuildBatchRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new BuildBatch(r.Purpose, r.Currency), ct)).ToHttp(view => Results.Created($"/api/v1/payments/payout-batches/{view.Id}", view)))
            .Produces<BatchView>(StatusCodes.Status201Created)
            .WithName("PaymentsBuildBatch")
            .WithSummary("Batch the payouts waiting for a purpose and currency; a second person approves the batch in Workflow (SRS-002)")
            .RequirePermission(PaymentPermissions.PayoutCreate)
            .AlsoChecks(PaymentPermissions.CommissionPayoutRead, "batching commission payouts: without it they are outside the caller's scope and the batch is refused (OUT_OF_SCOPE)")
            .RequireIdempotencyKey()
            .ChannelScoped() // F005: payments out
            .HasApprovalFlow();

        payments.MapGet("/payout-batches", async (BatchStatus? status, string? purpose, string? currency, string? cursor, int? limit, IDispatcher dispatcher,
                CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListBatches(status, purpose, currency, afterId, pageSize), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<BatchView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<BatchView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("PaymentsListBatches")
            .WithSummary("Payout batches by status, purpose and currency, oldest first (BR-051)")
            .WithKnownValues("purpose", [PaymentPurposes.Premium, PaymentPurposes.Refund, PaymentPurposes.ClaimPayout, PaymentPurposes.Recovery, PaymentPurposes.Commission,
                PaymentPurposes.CaseRedress], "The payment purposes.")
            .RequirePermission(PaymentPermissions.PayoutRead)
            .AlsoChecks(PaymentPermissions.CommissionPayoutRead, "commission batches are listed only to a caller who also holds it");

        payments.MapGet("/payout-batches/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Query(new GetBatch(id), ct)).ToHttp(Results.Ok))
            .Produces<BatchView>(StatusCodes.Status200OK)
            .WithName("PaymentsGetBatch")
            .WithSummary("Get a payout batch")
            .RequirePermission(PaymentPermissions.PayoutRead)
            .AlsoChecks(PaymentPermissions.CommissionPayoutRead, "a commission batch is found, and its payouts counted, only for a caller who also holds it");

        payments.MapGet("/payout-batches/{id:guid}/payments", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListBatchPayments(id), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<PaymentView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("PaymentsListBatchPayments")
            .WithSummary("The payments in a payout batch (GAP-036)")
            .RequirePermission(PaymentPermissions.PayoutRead)
            .AlsoChecks(PaymentPermissions.CommissionPayoutRead, "a commission batch's payouts are listed only to a caller who also holds it");

        payments.MapPost("/payout-batches/{id:guid}/release", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReleaseBatch(id), ct)).ToHttp(Results.Ok))
            .Produces<BatchView>(StatusCodes.Status200OK)
            .WithName("PaymentsReleaseBatch")
            .WithSummary("Release an approved batch: each payment is sent to its provider")
            .RequirePermission(PaymentPermissions.PayoutRelease)
            .AlsoChecks(PaymentPermissions.CommissionPayoutRead, "releasing a commission batch: without it the batch is not found")
            .ChannelScoped(); // F005: payments out

        payments.MapPost("/bank-statements", async (ImportStatementRequest r, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ImportStatement(r.AccountRef, r.Lines), ct)).ToHttp(Results.Ok))
            .Produces<StatementResult>(StatusCodes.Status200OK)
            .WithName("PaymentsImportStatement")
            .WithSummary("Import bank statement lines and match them to payments (PAY-003); unmatched lines become reconciliation exceptions")
            .RequirePermission(PaymentPermissions.ReconciliationUpdate)
            .RequireIdempotencyKey();

        payments.MapGet("/bank-statement-lines", async (string? matchStatus, string? accountRef, DateOnly? from, DateOnly? to, string? cursor, int? limit,
                IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListStatementLines(new StatementLineSearch(matchStatus, accountRef, from, to), afterId, pageSize), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<StatementLineView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<StatementLineView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("PaymentsListStatementLines")
            .WithSummary("Imported bank statement lines, matched or not (PAY-003), a page at a time")
            .WithDescription("DE-054: the lines a statement import brought in, by matchStatus (UNMATCHED, MATCHED or EXCEPTION), accountRef and statement date "
                + "(from and to, inclusive), in id order; pass nextCursor back as cursor. An unmatched line's exception is under reconciliation-exceptions.")
            .RequirePermission(PaymentPermissions.ReconciliationRead);

        payments.MapGet("/reconciliation-exceptions", async (string? status, Guid? paymentId, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListExceptions(status, afterId, pageSize, paymentId), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<ExceptionView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<ExceptionView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("PaymentsListExceptions")
            .WithSummary("Unmatched, ambiguous and failed items waiting for a person (PAY-005), in the order raised, a page at a time")
            .WithDescription("DE-031: a cursor page (pass nextCursor back as cursor), so every exception is reachable. DE-008: a failed outbound payment raises "
                + "PAYMENT_FAILED, with the payment's reference and the record it paid; OFTSure UIP resolves it itself when a later attempt pays the record or its module "
                + "gives the payout up (resolution says which). paymentId lists one payment's own exceptions, for example an Unknown payment's (DE-068).")
            .RequirePermission(PaymentPermissions.ReconciliationRead);

        payments.MapGet("/reconciliation-exceptions/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetException(id), ct)).ToHttp(Results.Ok))
            .Produces<ExceptionView>(StatusCodes.Status200OK)
            .WithName("PaymentsGetException")
            .WithSummary("A reconciliation exception, with its statement line and currency (BR-052)")
            .RequirePermission(PaymentPermissions.ReconciliationRead);

        payments.MapPost("/reconciliation-exceptions/{id:guid}/assign", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AssignException(id), ct)).ToHttp(Results.Ok))
            .Produces<ExceptionView>(StatusCodes.Status200OK)
            .WithName("PaymentsAssignException")
            .WithSummary("Take an exception to investigate")
            .RequirePermission(PaymentPermissions.ReconciliationUpdate);

        payments.MapPost("/reconciliation-exceptions/{id:guid}/resolve", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ResolveException(id), ct)).ToHttp(Results.Ok))
            .Produces<ExceptionView>(StatusCodes.Status200OK)
            .WithName("PaymentsResolveException")
            .WithSummary("Resolve an exception you are investigating; an unknown payment is resolved first")
            .RequirePermission(PaymentPermissions.ReconciliationUpdate);
    }

    /// <summary>ADR-023: provider callback addresses per tenant and provider, and the address providers call.</summary>
    private static void MapCallbackEndpoints(RouteGroupBuilder payments)
    {
        payments.MapPost("/callbacks/{endpointKey}", async (string endpointKey, HttpContext http, ICallbackEndpointResolver resolver, IServiceScopeFactory scopes,
                IAuthorizationService authorization, CancellationToken ct) =>
            {
                using var reader = new StreamReader(http.Request.Body);
                var body = await reader.ReadToEndAsync(ct);

                // One answer for an unknown key, a revoked endpoint, a bad signature or an old timestamp, so none can be told apart.
                var refused = Problems.For(BuildingBlocks.Domain.ErrorCodes.CallbackSignatureInvalid, "The callback is not authenticated.", StatusCodes.Status401Unauthorized);
                if (!CallbackKeys.Plausible(endpointKey) || await resolver.Resolve(CallbackKeys.Hash(endpointKey), ct) is not { } found)
                {
                    return refused;
                }

                // Optional extra (ADR-023 decision 4): a client-credentials token for this tenant holding payment_callback.create.
                var clientToken = http.User.Identity?.IsAuthenticated == true
                                  && http.User.FindFirst("tenant_id")?.Value == found.TenantId.ToString()
                                  && (await authorization.AuthorizeAsync(http.User, PermissionPolicyProvider.Prefix + PaymentPermissions.CallbackCreate)).Succeeded
                                  && http.User.FindFirst("sub")?.Value is { } subject // B-011: a service account's, never a person's, even holding the function
                                  && await http.RequestServices.GetRequiredService<BuildingBlocks.Application.Context.IServiceAccounts>().IsServiceAccount(found.TenantId, subject, ct);

                // The tenant comes only from the key, and the handler accepts nothing without the signature keyed to that tenant and provider.
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<BuildingBlocks.Application.Context.ExecutionScope>()
                    .InitialiseForService(found.TenantId, "payment-callback");
                var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new ReceiveCallback(found.EndpointId, body,
                    http.Request.Headers["X-Callback-Timestamp"], http.Request.Headers["X-Callback-Id"], http.Request.Headers["X-Signature"], clientToken), ct);
                if (result.IsFailure)
                {
                    return Problems.For(result.Error);
                }

                return result.Value.Result switch
                {
                    CallbackResult.Applied => Results.Ok(result.Value.Payment),
                    CallbackResult.Replayed => Problems.For(BuildingBlocks.Domain.ErrorCodes.CallbackReplayed, "This callback ID was already received.", StatusCodes.Status409Conflict),
                    CallbackResult.Invalid => Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The callback needs externalRef and status.",
                        StatusCodes.Status422UnprocessableEntity),
                    CallbackResult.ProviderNotAllowed => Problems.For(PaymentErrorCodes.ProviderNotAllowed, "This provider is not allowed in this environment; the callback was recorded and not applied.",
                        StatusCodes.Status422UnprocessableEntity),
                    CallbackResult.NoPayment => Problems.For(BuildingBlocks.Domain.ErrorCodes.NotFound, "No payment has this provider reference; the callback was recorded.",
                        StatusCodes.Status404NotFound),
                    _ => refused,
                };
            })
            .Accepts<ProviderCallbackRequest>("application/json")
            .Produces<PaymentView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithName("PaymentsSignedCallback")
            .WithSummary("A provider reports a payment's status at its callback address (ADR-023)")
            .WithDescription("No bearer token. The endpoint key in the path names the tenant and provider. Headers: X-Callback-Timestamp (Unix seconds, within 5 minutes), "
                + "X-Callback-Id (unique per callback; a repeat is refused) and X-Signature (HMAC-SHA256 of \"timestamp.callbackId.body\" under the endpoint's "
                + "signing secret, hex in lower case).")
            .RequireSignedProviderCallback();

        var endpoints = payments.MapGroup("/callback-endpoints");

        endpoints.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Query(new ListCallbackEndpoints(), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<CallbackEndpointView>>(StatusCodes.Status200OK)
            .WithName("PaymentsListCallbackEndpoints")
            .WithSummary("The tenant's provider callback endpoints, without their keys or secrets (ADR-023)")
            .RequirePermission(PaymentPermissions.CallbackEndpointRead);

        endpoints.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Query(new GetCallbackEndpoint(id), ct)).ToHttp(Results.Ok))
            .Produces<CallbackEndpointView>(StatusCodes.Status200OK)
            .WithName("PaymentsGetCallbackEndpoint")
            .WithSummary("A provider callback endpoint, without its key or secret (BR-053)")
            .RequirePermission(PaymentPermissions.CallbackEndpointRead);

        endpoints.MapPost("/", async (IssueCallbackEndpointRequest r, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(new IssueCallbackEndpoint(r.ProviderCode, r.RequireClientToken), ct)).ToHttp(issued =>
                {
                    // The key and secret are shown once; nothing between here and the operator keeps them.
                    http.Response.Headers.CacheControl = "no-store";
                    return Results.Created($"/api/v1/payments/callback-endpoints/{issued.Endpoint.Id}", issued);
                }))
            .Produces<IssuedCallbackEndpoint>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireIdempotencyKey()
            .ShowsSecretOnce()
            .OnboardingConfiguration()
            .WithName("PaymentsIssueCallbackEndpoint")
            .WithSummary("Issue a provider's callback endpoint; an active one is rotated (ADR-023)")
            .WithDescription("Returns the callback path with its endpoint key, and the signing secret, once: they are never shown again. The provider's current endpoint "
                + "is still accepted until Payments:Callbacks:Overlap (7 days) has passed. Audited. The response is not kept: a repeat with the same Idempotency-Key "
                + "is refused with 409 IDEMPOTENCY_RESPONSE_NOT_KEPT.")
            .RequirePermission(PaymentPermissions.CallbackEndpointUpdate);

        endpoints.MapPost("/{id:guid}/revoke", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RevokeCallbackEndpoint(id), ct)).ToHttp(Results.Ok))
            .Produces<CallbackEndpointView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .TakesIfMatch()
            .OnboardingConfiguration()
            .WithName("PaymentsRevokeCallbackEndpoint")
            .WithSummary("Revoke a callback endpoint at once, for a leaked key or secret. Audited (ADR-023)")
            .RequirePermission(PaymentPermissions.CallbackEndpointUpdate);
    }
}
