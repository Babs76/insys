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
using FluentValidation;
using Insys.Billing.Contracts;
using Insys.BuildingBlocks.Application;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.ClaimsFramework.Contracts;
using Insys.Party.Contracts;
using Insys.Payments.Contracts;
using Insys.Payments.Domain.Payments;
using Insys.Workflow.Contracts;

namespace Insys.Payments.Application;

public interface IPaymentRepository
{
    Task<Payment?> Get(Guid id, CancellationToken cancellationToken);

    Task<Payment?> ByIdempotencyKey(string key, CancellationToken cancellationToken);

    Task<Payment?> ByExternalRef(string providerCode, string externalRef, CancellationToken cancellationToken);

    /// <summary>A payment whose reference or external reference is the text, for matching a bank statement line.</summary>
    Task<Payment?> ByReference(string reference, CancellationToken cancellationToken);

    Task<IReadOnlyList<Payment>> AwaitingBatch(string purpose, string currency, CancellationToken cancellationToken);

    /// <summary>The payee's payouts held by due diligence (§5).</summary>
    Task<IReadOnlyList<Payment>> HeldFor(Guid payeePartyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Payment>> InBatch(Guid batchId, CancellationToken cancellationToken);

    /// <summary>The payments for one business record, oldest first (GAP-036).</summary>
    Task<IReadOnlyList<Payment>> ForBusinessRef(string businessRefType, Guid businessRefId, Guid? afterId, int limit, CancellationToken cancellationToken);

    /// <summary>Payments matching the search (BR-050), by ID after <paramref name="afterId"/>, oldest first.</summary>
    Task<IReadOnlyList<Payment>> Find(PaymentSearch search, Guid? afterId, int limit, CancellationToken cancellationToken);

    /// <summary>Payout batches by status, purpose and currency (BR-051), by ID after <paramref name="afterId"/>, oldest first.</summary>
    Task<IReadOnlyList<PayoutBatch>> Batches(BatchStatus? status, string? purpose, string? currency, Guid? afterId, int limit, CancellationToken cancellationToken);

    Task<BankStatementLine?> StatementLine(Guid id, CancellationToken cancellationToken);

    /// <summary>DE-054: imported statement lines by match status, account and statement date, in id order.</summary>
    Task<IReadOnlyList<BankStatementLine>> StatementLines(StatementLineSearch search, Guid? afterId, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> PendingSince(DateTimeOffset before, int limit, CancellationToken cancellationToken);

    /// <summary>BR-042: a bank statement line matched to the payment, by reference and amount (PAY-003).</summary>
    Task<BankStatementLine?> MatchedLine(Guid paymentId, CancellationToken cancellationToken);

    /// <summary>Payments whose outcome is unknown, waiting for a person's decision (PAY-005).</summary>
    Task<IReadOnlyList<Payment>> Unknown(CancellationToken cancellationToken);

    Task<PayoutBatch?> Batch(Guid id, CancellationToken cancellationToken);

    Task<ReconciliationException?> Exception(Guid id, CancellationToken cancellationToken);

    /// <summary>DE-031: in the order raised, after <paramref name="afterId"/> (a cursor), so every exception can be reached.</summary>
    Task<IReadOnlyList<ReconciliationException>> Exceptions(string? status, Guid? afterId, int limit, CancellationToken cancellationToken, Guid? paymentId = null);

    /// <summary>DE-008: the PAYMENT_FAILED exception of a payment, if one was raised.</summary>
    Task<ReconciliationException?> FailedPayoutException(Guid paymentId, CancellationToken cancellationToken);

    /// <summary>DE-008: the unresolved PAYMENT_FAILED exceptions of the payments made for a record.</summary>
    Task<IReadOnlyList<ReconciliationException>> OpenFailedPayoutExceptions(string businessRefType, Guid businessRefId, CancellationToken cancellationToken);

    void Add(Payment payment);

    void Add(PayoutBatch batch);

    void Add(ReconciliationException exception);

    void Add(BankStatementLine line);

    /// <summary>Records a provider callback as received (payment.provider_callback), whatever its signature.</summary>
    void RecordCallback(string providerCode, string externalRef, string payloadJson, bool signatureValid, DateTimeOffset receivedAt, bool processed);
}

/// <summary>The Payments module's static data and provider configuration.</summary>
public interface IPaymentCodes
{
    /// <summary>A payment method in force for the direction and currency (payment.ref_payment_methods).</summary>
    Task<bool> MethodUsable(string methodCode, Direction direction, string currency, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The first outbound method in force for the currency, for payouts.</summary>
    Task<string?> PayoutMethod(string currency, DateOnly day, CancellationToken cancellationToken);

    /// <summary>A provider in the register that supports the method (payment.mst_payment_provider_and_bank_register).</summary>
    Task<string?> ProviderFor(string methodCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The platform outcome of a provider status (payment.ref_payment_status_mappings); Unknown when it has no mapping (PAY-005).</summary>
    Task<ProviderOutcome> MapStatus(string providerCode, string providerStatus, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The matching tolerance for bank statement lines (payment.cfg_reconciliation_matching_rules).</summary>
    Task<decimal> MatchingTolerance(DateOnly day, CancellationToken cancellationToken);
}

/// <summary>Whether this deployment may use a payment provider. The simulator moves no money, so anything it reports must never count where money is real.</summary>
public interface IPaymentProviderPolicy
{
    bool Allows(string providerCode);
}

/// <summary>A payment provider or bank. The platform sends with the payment's idempotency key, so a retry never pays twice (PAY-001).</summary>
public interface IPaymentGateway
{
    bool Handles(string providerCode);

    /// <summary>A stub moves no money. Only a stub may serve a sample tenant.</summary>
    bool IsStub => false;

    /// <summary>Sends the payment. <paramref name="payee"/> is the payee's bank account, decrypted, for a payout to one; the gateway never logs or stores it.</summary>
    Task<(ProviderOutcome Outcome, string? ExternalRef, string? Reason)> Send(Payment payment, PayeeAccountDetails? payee, CancellationToken cancellationToken);
}

/// <param name="Source">What changed the status (BR-053): the provider's answer, its callback, the time allowed running out, or an operator.</param>
public sealed record StatusChangeView(PaymentStatus From, PaymentStatus To, [property: KnownValues("PROVIDER", "CALLBACK", "TIMEOUT", "OPERATOR")] string Source,
    DateTimeOffset ChangedAt);

/// <param name="Rule">The allocation rule (BR-053): REVERSAL on the row that reverses another (reversedById names it on the original).</param>
public sealed record AllocationView(Guid Id, Guid InvoiceId, decimal Amount, string Currency, DateTimeOffset AllocatedAt, Guid? ReversedById, string Rule);

/// <summary>A search of payments without a business record (BR-050); every filter is optional.</summary>
/// <param name="Reference">The payment's own reference (paymentRef) or the provider's (externalRef), exactly.</param>
/// <param name="From">Initiated at or after this instant.</param>
/// <param name="To">Initiated before this instant.</param>
public sealed record PaymentSearch(string? BusinessRefType, Guid? BusinessRefId, string? Reference, PaymentStatus? Status, DateTimeOffset? From, DateTimeOffset? To,
    string? HeldReason = null);

public sealed record PaymentView(Guid Id, string PaymentRef, string Direction, [property: OneOf(PaymentPurposes.Premium, PaymentPurposes.Refund, PaymentPurposes.ClaimPayout, PaymentPurposes.Recovery, PaymentPurposes.Commission, PaymentPurposes.CaseRedress)] string Purpose, [property: CodeList("payment.ref_payment_methods", "method_code")] string MethodCode, [property: CodeList("payment.mst_payment_provider_and_bank_register", "provider_code")] string ProviderCode, decimal Amount, string Currency,
    PaymentStatus Status, string? ExternalRef, string IdempotencyKey, DateOnly? ValueDate, string? BusinessRefType, Guid? BusinessRefId, Guid? PayoutBatchId,
    IReadOnlyList<StatusChangeView> History, IReadOnlyList<AllocationView> Allocations, ResolutionRequestView? ResolutionRequest, DateTimeOffset InitiatedAt,
    Guid? CounterpartyPartyId, Guid? BankAccountId, string? FailureReason, long RowVersion,
    [property: System.ComponentModel.Description("DUE_DILIGENCE_NOT_CLEARED while the payout waits outside the batches for its payee's due diligence (§5); otherwise null.")]
    [property: OneOf(Payment.DueDiligenceNotCleared)] string? HeldReason = null,
    [property: System.ComponentModel.Description("BIL-005: what a received payment is for, as given when it was recorded; shown on its receipt. Null for a payout or when none was given.")]
    string? Narration = null,
    [property: System.ComponentModel.Description("PAY-006: the reversal waiting for a second person's PAYMENT_REVERSAL approval; null when none waits.")]
    ReversalRequestView? ReversalRequest = null,
    [property: System.ComponentModel.Description("BIL-006: what the received payment left over once allocated, held by Billing as credit on the payer (GET /billing/payer-credits?paymentId=); 0 when none.")]
    decimal CreditedAmount = 0)
{
    public static PaymentView From(Payment p) => new(p.Id, p.PaymentRef, p.Direction.ToString(), p.Purpose, p.MethodCode, p.ProviderCode, p.Amount, p.Currency,
        p.Status, p.ExternalRef, p.IdempotencyKey, p.ValueDate, p.BusinessRefType, p.BusinessRefId, p.PayoutBatchId,
        p.History.OrderBy(h => h.ChangedAt).ThenBy(h => h.Id).Select(h => new StatusChangeView(h.FromStatus, h.ToStatus, h.Source, h.ChangedAt)).ToList(),
        p.Allocations.Select(a => new AllocationView(a.Id, a.InvoiceId, a.Amount, a.Currency, a.AllocatedAt, a.ReversedById, a.AllocationRule)).ToList(),
        p.ResolutionRequestedBy is { } by ? new ResolutionRequestView(by, p.ResolutionRequestedAt!.Value, p.ResolutionEvidence!) : null,
        p.InitiatedAt, p.CounterpartyPartyId, p.BankAccountId, p.FailureReason, p.RowVersion, p.HeldReason, p.Narration,
        p.ReversalRequestedBy is { } reverser ? new ReversalRequestView(reverser, p.ReversalRequestedAt!.Value, p.ReversalReason!) : null, p.CreditedAmount);
}

/// <summary>PAY-006: a payment's reversal, waiting for a second person's approval (PAYMENT_REVERSAL in the Workflow inbox).</summary>
public sealed record ReversalRequestView(Guid RequestedBy, DateTimeOffset RequestedAt, string Reason);

/// <summary>
/// BR-042: an Unknown payment's resolution as succeeded, waiting for a second person's approval (UNKNOWN_PAYMENT_RESOLUTION
/// in the Workflow inbox). Null when none is waiting.
/// </summary>
public sealed record ResolutionRequestView(Guid RequestedBy, DateTimeOffset RequestedAt, string Evidence);

/// <param name="PartlyInScope">
/// True when the batch also pays records outside the caller's scope (F103): the count and total are then of the payments
/// in scope only, so no other branch's or product's figures show through the batch.
/// </param>
/// <param name="BuiltAt">When the batch was built (BR-051); null for batches built before V0083.</param>
/// <param name="ApprovalId">The Workflow approval that approved its release (BR-051); null until approved, and for batches approved before V0083.</param>
public sealed record BatchView(Guid Id, string BatchRef, [property: OneOf(PaymentPurposes.Premium, PaymentPurposes.Refund, PaymentPurposes.ClaimPayout, PaymentPurposes.Recovery, PaymentPurposes.Commission, PaymentPurposes.CaseRedress)] string Purpose, int PaymentCount, decimal TotalAmount, string Currency, BatchStatus Status, Guid? BuiltBy,
    Guid? ApprovedBy, Guid? ReleasedBy, bool PartlyInScope, LatestRejection? LatestRejection = null, DateTimeOffset? BuiltAt = null, Guid? ApprovalId = null,
    long RowVersion = 0)
{
    public static BatchView From(PayoutBatch b) => new(b.Id, b.BatchRef, b.Purpose, b.PaymentCount, b.TotalAmount, b.Currency, b.Status, b.BuiltBy,
        b.ApprovedBy, b.ReleasedBy, false, null, b.BuiltAt, b.ApprovalId, b.RowVersion);

    public static BatchView Of(PayoutBatch b, IReadOnlyList<Payment> visible, bool partly, LatestRejection? latestRejection = null) => partly
        ? From(b) with { PaymentCount = visible.Count, TotalAmount = visible.Sum(p => p.Amount), PartlyInScope = true, LatestRejection = latestRejection }
        : From(b) with { LatestRejection = latestRejection };
}

/// <summary>The bank statement line an exception is about (BR-052).</summary>
public sealed record StatementLineView(Guid Id, string AccountRef, DateOnly StatementDate, decimal Amount, string Currency, string Reference,
    [property: OneOf("UNMATCHED", "MATCHED", "EXCEPTION")] string MatchStatus);

/// <param name="ExceptionType">UNKNOWN_OUTCOME: a payment whose outcome is unknown; UNMATCHED_LINE: a bank statement line no payment matches.</param>
/// <param name="Currency">The statement line's currency, else the payment's (BR-052).</param>
/// <param name="StatementLine">The bank statement line, for an unmatched line (BR-052).</param>
/// <param name="PaymentRef">The payment's reference, when the exception is about a payment (DE-008: a failed payout is retried by typing it).</param>
/// <param name="BusinessRefType">The record the payment was for, so the exception leads to it (DE-008, DE-030); with <paramref name="BusinessRefId"/>.</param>
/// <param name="Resolution">DE-008: why INSYS resolved it itself (paid by a later attempt, or the payout given up); null when a person did.</param>
public sealed record ExceptionView(Guid Id,
    [property: OneOf(ReconciliationException.UnknownOutcome, ReconciliationException.UnmatchedLine, ReconciliationException.PaymentFailed)] string ExceptionType,
    Guid? PaymentId, Guid? StatementLineId, decimal Amount, ExceptionStatus Status, Guid? AssignedTo, string? Currency, StatementLineView? StatementLine,
    DateTimeOffset RaisedAt, DateTimeOffset? ResolvedAt, long RowVersion, string? PaymentRef = null, string? BusinessRefType = null, Guid? BusinessRefId = null,
    string? Resolution = null)
{
    public static async Task<ExceptionView> Of(ReconciliationException e, IPaymentRepository payments, CancellationToken cancellationToken)
    {
        var line = e.StatementLineId is { } lineId ? await payments.StatementLine(lineId, cancellationToken) : null;
        var payment = e.PaymentId is { } paymentId ? await payments.Get(paymentId, cancellationToken) : null;
        var currency = line?.Currency ?? payment?.Currency;
        return new(e.Id, e.ExceptionType, e.PaymentId, e.StatementLineId, e.Amount, e.Status, e.AssignedTo, currency,
            line is null ? null : new StatementLineView(line.Id, line.AccountRef, line.StatementDate, line.Amount, line.Currency, line.Reference, line.MatchStatus),
            e.RaisedAt, e.ResolvedAt, e.RowVersion, payment?.PaymentRef, payment?.BusinessRefType, payment?.BusinessRefId, e.Resolution);
    }
}

public sealed record StatementLine(DateOnly Date, decimal Amount, string Currency, string Reference);

public sealed record StatementResult(int Matched, int Exceptions);

/// <summary>
/// Command InitiatePayment. A key already used returns the payment made with it (PAY-001). An inbound payment with a
/// provider is sent at once; an outbound one waits for a payout batch.
/// </summary>
/// <param name="BankAccountId">For a payout: the payee's verified bank account (party.bank_account), by id; never its details.</param>
/// <param name="Narration">For a received payment: what it is for, shown on its receipt (BIL-005); ignored for a payout.</param>
public sealed record InitiatePayment(string IdempotencyKey, Direction Direction, string Purpose, string MethodCode, decimal Amount, string Currency,
    Guid? CounterpartyPartyId, string? BusinessRefType, Guid? BusinessRefId, Guid? BankAccountId = null, string? Narration = null) : ICommand<PaymentView>;

public sealed record MarkUnknown(Guid PaymentId) : ICommand<PaymentView>;

/// <summary>Command ResolveUnknown: a person decides an unknown outcome from the evidence (PAY-005).</summary>
public sealed record ResolveUnknown(Guid PaymentId, bool Succeeded, string Evidence) : ICommand<PaymentView>;

public sealed record ReversePayment(Guid PaymentId, string Reason) : ICommand<PaymentView>;

public sealed record AllocatePayment(Guid PaymentId) : ICommand<PaymentView>;

public sealed record BuildBatch(string Purpose, string Currency) : ICommand<BatchView>;

public sealed record ReleaseBatch(Guid BatchId) : ICommand<BatchView>;

public sealed record ImportStatement(string AccountRef, IReadOnlyList<StatementLine> Lines) : ICommand<StatementResult>;

public sealed record AssignException(Guid ExceptionId) : ICommand<ExceptionView>;

public sealed record ResolveException(Guid ExceptionId) : ICommand<ExceptionView>;

public sealed record GetPayment(Guid PaymentId) : IQuery<PaymentView>;

public sealed record GetBatch(Guid BatchId) : IQuery<BatchView>;

/// <summary>
/// GAP-036, BR-050: payments, oldest first: those of a business record (a refund, a claim payment instruction, an invoice),
/// or found by reference, status and initiation time, without one. Only those in the caller's scope are listed.
/// </summary>
public sealed record ListPayments(PaymentSearch Search, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<PaymentView>>;

/// <summary>BR-051: payout batches by status, purpose and currency, oldest first; a batch with none of its payments in the caller's scope is left out.</summary>
public sealed record ListBatches(BatchStatus? Status, string? Purpose, string? Currency, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<BatchView>>;

/// <summary>BR-052: one reconciliation exception.</summary>
public sealed record GetException(Guid ExceptionId) : IQuery<ExceptionView>;

/// <summary>GAP-036: the payments in a payout batch.</summary>
public sealed record ListBatchPayments(Guid BatchId) : IQuery<IReadOnlyList<PaymentView>>;

public sealed record ListExceptions(string? Status, Guid? AfterId, int Limit, Guid? PaymentId = null) : IQuery<IReadOnlyList<ExceptionView>>;

/// <summary>DE-054: what a search of imported bank statement lines filters on; each is optional.</summary>
/// <param name="MatchStatus">UNMATCHED, MATCHED or EXCEPTION.</param>
/// <param name="From">The first statement date, inclusive.</param>
/// <param name="To">The last statement date, inclusive.</param>
public sealed record StatementLineSearch(string? MatchStatus, string? AccountRef, DateOnly? From, DateOnly? To);

/// <summary>DE-054: the bank statement lines imported for reconciliation (PAY-003), matched or not, a page at a time.</summary>
public sealed record ListStatementLines(StatementLineSearch Search, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<StatementLineView>>;

public sealed class ListStatementLinesValidator : AbstractValidator<ListStatementLines>
{
    public ListStatementLinesValidator()
    {
        RuleFor(q => q.Search.MatchStatus).Must(s => s is null or "UNMATCHED" or "MATCHED" or "EXCEPTION")
            .WithMessage("matchStatus is UNMATCHED, MATCHED or EXCEPTION.");
        RuleFor(q => q.Search.AccountRef).MaximumLength(15);
        RuleFor(q => q.Search).Must(s => s.From is null || s.To is null || s.From <= s.To).WithMessage("from must not be after to.");
    }
}

public sealed record PendingPayments(DateTimeOffset Before) : IQuery<IReadOnlyList<Guid>>;

public sealed class InitiatePaymentValidator : AbstractValidator<InitiatePayment>
{
    public InitiatePaymentValidator()
    {
        RuleFor(c => c.IdempotencyKey).NotEmpty().MaximumLength(80);
        RuleFor(c => c.Purpose).NotEmpty().MaximumLength(15);
        RuleFor(c => c.MethodCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.Amount).GreaterThan(0).PrecisionScale(18, 2, true);
        RuleFor(c => c.Currency).Length(3);
        RuleFor(c => c.BusinessRefType).MaximumLength(30);
        RuleFor(c => c.Narration).MaximumLength(200);
    }
}

public sealed class ResolveUnknownValidator : AbstractValidator<ResolveUnknown>
{
    public ResolveUnknownValidator() => RuleFor(c => c.Evidence).NotEmpty().MaximumLength(500);
}

public sealed class ReversePaymentValidator : AbstractValidator<ReversePayment>
{
    public ReversePaymentValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(500);
}

public sealed class ImportStatementValidator : AbstractValidator<ImportStatement>
{
    public ImportStatementValidator()
    {
        RuleFor(c => c.AccountRef).NotEmpty().MaximumLength(15);
        RuleFor(c => c.Lines).NotEmpty();
        RuleForEach(c => c.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.Currency).Length(3);
            line.RuleFor(l => l.Reference).NotEmpty().MaximumLength(80);
        });
    }
}

internal static class Users
{
    public static Result<Guid> Require(IExecutionContext execution) =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "This is done by an identified user.");
}

/// <summary>Starts payments: one per idempotency key (PAY-001); inbound collections are sent at once, payouts wait for a batch.</summary>
public sealed class PaymentStarter(BuildingBlocks.Application.Context.ISampleTenants sampleTenants, IPaymentRepository payments, IPaymentCodes codes, IEnumerable<IPaymentGateway> gateways, IBankAccounts bankAccounts,
    IBankAccountDetails bankAccountDetails, ITenantContext tenant, IAuditTrail audit, IBusinessDate businessDate, IClock clock)
{
    public async Task<Result<Payment>> Start(InitiatePayment command, CancellationToken cancellationToken)
    {
        if (await payments.ByIdempotencyKey(command.IdempotencyKey, cancellationToken) is { } existing)
        {
            return existing;
        }

        var day = businessDate.Today;
        if (!await codes.MethodUsable(command.MethodCode, command.Direction, command.Currency, day, cancellationToken))
        {
            return Error.Validation(PaymentErrorCodes.CodeNotInForce, $"{command.MethodCode} is not a {command.Direction} payment method in force for {command.Currency}.");
        }

        if (await codes.ProviderFor(command.MethodCode, day, cancellationToken) is not { } provider)
        {
            return Error.Validation(PaymentErrorCodes.NoProvider, $"No payment provider in the register supports {command.MethodCode}.");
        }

        var payment = Payment.InitiatePayment(Guid.CreateVersion7(), command.IdempotencyKey, command.Direction, command.Purpose, command.MethodCode, provider,
            command.Amount, command.Currency, command.CounterpartyPartyId, command.BusinessRefType, command.BusinessRefId, clock.UtcNow, command.BankAccountId,
            command.Narration);
        if (payment.IsFailure)
        {
            return payment.Error;
        }

        payments.Add(payment.Value);
        if (command.Direction == Direction.In)
        {
            await Send(payment.Value, cancellationToken);
        }

        return payment;
    }

    /// <summary>
    /// Sends a payment to its provider. Any exception is an unknown outcome, never a success (PAY-005). TODO(spec):
    /// the provider is called inside the transaction; with the idempotency key a retried send cannot pay twice (OQ-058).
    /// </summary>
    public async Task Send(Payment payment, CancellationToken cancellationToken)
    {
        // A payout goes to the bank account it was approved for, and only while that account is the payee's current,
        // verified one; a superseded account fails the payment, and paying again needs a fresh approval (ADR-009).
        PayeeAccountDetails? payee = null;
        if (payment.Direction == Direction.Out && payment.BankAccountId is { } accountId)
        {
            var tenantId = tenant.RequireTenantId();
            if (await bankAccounts.Get(tenantId, accountId, cancellationToken) is not { IsPayable: true }
                || (payee = await bankAccountDetails.ForPayment(tenantId, accountId, cancellationToken)) is null)
            {
                payment.Sent(ProviderOutcome.Failed, null, "The payee's bank account changed after approval", businessDate.Today, clock.UtcNow);
                return;
            }

            audit.Record(new AuditEntry("PAYMENT", "ReadBankAccountForPayment", "BankAccount", accountId.ToString(),
                new Dictionary<string, string?> { ["payment"] = payment.Id.ToString() }));
        }

        // Whatever provider the tenant names, a sample tenant's payment reaches only a stub, and with none allowed here its outcome is unknown (Workstream F).
        var gateway = await sampleTenants.IsSample(tenant.RequireTenantId(), cancellationToken)
            ? gateways.FirstOrDefault(g => g.IsStub && g.Handles("SIMULATOR"))
            : gateways.FirstOrDefault(g => g.Handles(payment.ProviderCode));
        (ProviderOutcome Outcome, string? ExternalRef, string? Reason) answer;
        try
        {
            answer = gateway is null ? (ProviderOutcome.Unknown, null, "No gateway for the provider") : await gateway.Send(payment, payee, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            answer = (ProviderOutcome.Unknown, null, ex.GetType().Name);
        }

        payment.Sent(answer.Outcome, answer.ExternalRef, answer.Reason, businessDate.Today, clock.UtcNow);
    }
}

internal sealed class InitiatePaymentHandler(PaymentStarter starter, PaymentScopes scopes, IAuditTrail audit) : ICommandHandler<InitiatePayment, PaymentView>
{
    public async Task<Result<PaymentView>> Handle(InitiatePayment command, CancellationToken cancellationToken)
    {
        // F103, OQ-176: a payment is made only against a record wholly in the caller's scope.
        if (!await scopes.MayChange(command.Purpose, command.BusinessRefType, command.BusinessRefId, cancellationToken))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The payment's record is outside your scope.");
        }

        var payment = await starter.Start(command, cancellationToken);
        if (payment.IsSuccess)
        {
            audit.Record(new AuditEntry("PAYMENT", "InitiatePayment", nameof(Payment), payment.Value.Id.ToString(),
                new Dictionary<string, string?> { ["purpose"] = command.Purpose, ["direction"] = command.Direction.ToString() }));
        }

        return payment.IsFailure ? payment.Error : PaymentView.From(payment.Value);
    }
}

internal sealed class MarkUnknownHandler(IPaymentRepository payments, IBusinessDate businessDate, IClock clock) : ICommandHandler<MarkUnknown, PaymentView>
{
    public async Task<Result<PaymentView>> Handle(MarkUnknown command, CancellationToken cancellationToken)
    {
        if (await payments.Get(command.PaymentId, cancellationToken) is not { } payment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payment was not found.");
        }

        var result = payment.MarkUnknown(businessDate.Today, clock.UtcNow);
        return result.IsFailure ? result.Error : PaymentView.From(payment);
    }
}

internal sealed class ResolveUnknownHandler(IPaymentRepository payments, PaymentScopes scopes, IExecutionContext execution, IBusinessDate businessDate, IClock clock, IAuditTrail audit)
    : ICommandHandler<ResolveUnknown, PaymentView>
{
    public async Task<Result<PaymentView>> Handle(ResolveUnknown command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await payments.Get(command.PaymentId, cancellationToken) is not { } payment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payment was not found.");
        }

        if (!await scopes.MayChange(payment, cancellationToken))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The payment is for a record outside your scope.");
        }

        // BR-042: as succeeded, one person decides only on a matched bank statement line; otherwise a second person approves.
        var line = command.Succeeded ? await payments.MatchedLine(payment.Id, cancellationToken) : null;
        var needsApproval = command.Succeeded && line is null;
        audit.Record(new AuditEntry("PAYMENT", needsApproval ? "RequestUnknownResolution" : "ResolveUnknown", nameof(Payment), payment.Id.ToString(),
            new Dictionary<string, string?>
            {
                ["succeeded"] = command.Succeeded.ToString(), ["evidence"] = command.Evidence, ["statementLine"] = line?.Id.ToString(),
            }));
        var result = needsApproval
            ? payment.RequestSucceededResolution(user.Value, command.Evidence, clock.UtcNow)
            : payment.ResolveUnknown(command.Succeeded, line is null ? command.Evidence : $"{command.Evidence} (statement line {line.Reference}, {line.StatementDate:yyyy-MM-dd})",
                businessDate.Today, clock.UtcNow);
        return result.IsFailure ? result.Error : PaymentView.From(payment);
    }
}

internal sealed class ReversePaymentHandler(IPaymentRepository payments, PaymentScopes scopes, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<ReversePayment, PaymentView>
{
    public async Task<Result<PaymentView>> Handle(ReversePayment command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await payments.Get(command.PaymentId, cancellationToken) is not { } payment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payment was not found.");
        }

        if (!await scopes.MayChange(payment, cancellationToken))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The payment is for a record outside your scope.");
        }

        // PAY-006: the reversal waits for a second person's PAYMENT_REVERSAL approval; the payment is reversed only once it is granted.
        audit.Record(new AuditEntry("PAYMENT", "RequestReversal", nameof(Payment), payment.Id.ToString(), new Dictionary<string, string?> { ["reason"] = command.Reason }));
        var result = payment.RequestReversal(user.Value, command.Reason, clock.UtcNow);
        return result.IsFailure ? result.Error : PaymentView.From(payment);
    }
}

/// <summary>Command AllocatePayment: Billing's allocation plan applied to a received payment (BIL-003).</summary>
internal sealed class AllocatePaymentHandler(IPaymentRepository payments, PaymentScopes scopes, IAllocationPlanner planner, ITenantContext tenant, IBusinessDate businessDate, IClock clock)
    : ICommandHandler<AllocatePayment, PaymentView>
{
    public async Task<Result<PaymentView>> Handle(AllocatePayment command, CancellationToken cancellationToken)
    {
        if (await payments.Get(command.PaymentId, cancellationToken) is not { } payment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payment was not found.");
        }

        if (!await scopes.MayChange(payment, cancellationToken))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The payment is for a record outside your scope.");
        }

        var result = await Allocation.Allocate(payment, planner, tenant, clock, businessDate, cancellationToken);
        return result.IsFailure ? result.Error : PaymentView.From(payment);
    }
}

internal static class Allocation
{
    public const string Rule = "OLDEST_FIRST";

    public static async Task<Result> Allocate(Payment payment, IAllocationPlanner planner, ITenantContext tenant, IClock clock, IBusinessDate businessDate,
        CancellationToken cancellationToken)
    {
        if (payment.Direction != Direction.In || payment.Status != PaymentStatus.Succeeded)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Payment {payment.PaymentRef} is {payment.Status}; only a received payment that succeeded is allocated.");
        }

        var remaining = payment.Unallocated;
        if (remaining <= 0 || payment.BusinessRefId is not { } refId)
        {
            return Result.Success();
        }

        var invoice = payment.BusinessRefType == "INVOICE" ? refId : (Guid?)null;
        var account = payment.BusinessRefType == "BILLING_ACCOUNT" ? refId : (Guid?)null;
        if (invoice is null && account is null)
        {
            return Result.Success();
        }

        var plan = await planner.Plan(tenant.RequireTenantId(), account, invoice, remaining, payment.Currency, businessDate.Today, cancellationToken);
        if (plan.Count > 0 && payment.AllocatePayment(plan.Select(p => (p.InvoiceId, p.Amount)).ToList(), Rule, clock.UtcNow) is { IsFailure: true } refused)
        {
            return refused;
        }

        // BIL-006 (OQ-233 slice 2): what is left over is an overpayment, held by Billing as credit on the payer.
        payment.HoldExcessAsCredit(clock.UtcNow);
        return Result.Success();
    }
}

internal sealed class BuildBatchHandler(IPaymentRepository payments, PaymentScopes scopes, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<BuildBatch, BatchView>
{
    public async Task<Result<BatchView>> Handle(BuildBatch command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        // F103: a batch pays every waiting payout of its purpose, so it is built only by a caller covering them all.
        var waiting = await payments.AwaitingBatch(command.Purpose, command.Currency, cancellationToken);
        if ((await scopes.Of(waiting, cancellationToken)).Partly)
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "Some waiting payouts are for records outside your scope, so you cannot batch them.");
        }

        var batch = PayoutBatch.BuildBatch(Guid.CreateVersion7(), command.Purpose, command.Currency, waiting, user.Value, clock.UtcNow);
        if (batch.IsFailure)
        {
            return batch.Error;
        }

        payments.Add(batch.Value);
        audit.Record(new AuditEntry("PAYMENT", "BuildBatch", nameof(PayoutBatch), batch.Value.Id.ToString()));
        return BatchView.From(batch.Value);
    }
}

internal sealed class ReleaseBatchHandler(IPaymentRepository payments, PaymentScopes scopes, PaymentStarter starter, IExecutionContext execution, IClock clock,
    IAuditTrail audit) : ICommandHandler<ReleaseBatch, BatchView>
{
    public async Task<Result<BatchView>> Handle(ReleaseBatch command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await payments.Batch(command.BatchId, cancellationToken) is not { } batch)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payout batch was not found.");
        }

        // F103: releasing pays the whole batch, so the caller covers every payment in it (a batch with none in scope is not found).
        var all = await payments.InBatch(batch.Id, cancellationToken);
        var (visible, partly) = await scopes.Of(all, cancellationToken);
        if (partly)
        {
            return visible.Count == 0 ? Error.NotFound(ErrorCodes.NotFound, "The payout batch was not found.")
                : Error.Forbidden(ErrorCodes.OutOfScope, "The batch also pays records outside your scope, so you cannot release it.");
        }

        audit.Record(new AuditEntry("PAYMENT", "ReleaseBatch", nameof(PayoutBatch), batch.Id.ToString()));
        var result = batch.ReleaseBatch(user.Value, all, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        foreach (var payment in all)
        {
            await starter.Send(payment, cancellationToken);
        }

        return BatchView.From(batch);
    }
}

/// <summary>Matches bank statement lines to payments (PAY-003): by payment or provider reference and amount within tolerance; anything else is an exception.</summary>
internal sealed class ImportStatementHandler(IPaymentRepository payments, IPaymentCodes codes, IBusinessDate businessDate, IClock clock) : ICommandHandler<ImportStatement, StatementResult>
{
    public async Task<Result<StatementResult>> Handle(ImportStatement command, CancellationToken cancellationToken)
    {
        var tolerance = await codes.MatchingTolerance(businessDate.Today, cancellationToken);
        var (matched, exceptions) = (0, 0);
        foreach (var line in command.Lines)
        {
            var statementLine = BankStatementLine.Import(Guid.CreateVersion7(), command.AccountRef, line.Date, line.Amount, line.Currency, line.Reference);
            payments.Add(statementLine);
            var payment = await payments.ByReference(line.Reference, cancellationToken);
            if (payment is not null && payment.Currency == line.Currency && Math.Abs(payment.Amount - Math.Abs(line.Amount)) <= tolerance)
            {
                statementLine.Matched(payment.Id);
                matched++;
            }
            else
            {
                statementLine.Unmatched();
                payments.Add(ReconciliationException.RaiseException(Guid.CreateVersion7(), ReconciliationException.UnmatchedLine, payment?.Id, statementLine.Id,
                    line.Amount, clock.UtcNow));
                exceptions++;
            }
        }

        return new StatementResult(matched, exceptions);
    }
}

internal sealed class AssignExceptionHandler(IPaymentRepository payments, PaymentScopes scopes, IExecutionContext execution) : ICommandHandler<AssignException, ExceptionView>
{
    public async Task<Result<ExceptionView>> Handle(AssignException command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await payments.Exception(command.ExceptionId, cancellationToken) is not { } exception)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The reconciliation exception was not found.");
        }

        if (!await scopes.MayChange(exception, payments, cancellationToken))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The exception's payment is for a record outside your scope.");
        }

        var result = exception.AssignException(user.Value);
        return result.IsFailure ? result.Error : await ExceptionView.Of(exception, payments, cancellationToken);
    }
}

internal sealed class ResolveExceptionHandler(IPaymentRepository payments, PaymentScopes scopes, IExecutionContext execution, IAuditTrail audit, IClock clock) : ICommandHandler<ResolveException, ExceptionView>
{
    public async Task<Result<ExceptionView>> Handle(ResolveException command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await payments.Exception(command.ExceptionId, cancellationToken) is not { } exception)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The reconciliation exception was not found.");
        }

        if (!await scopes.MayChange(exception, payments, cancellationToken))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The exception's payment is for a record outside your scope.");
        }

        // An unknown outcome is resolved on the payment first (ResolveUnknown); the exception then records who closed it.
        if (exception.ExceptionType == ReconciliationException.UnknownOutcome && exception.PaymentId is { } paymentId
            && await payments.Get(paymentId, cancellationToken) is { Status: PaymentStatus.Unknown })
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "Resolve the payment's unknown outcome first.");
        }

        audit.Record(new AuditEntry("PAYMENT", "ResolveException", nameof(ReconciliationException), exception.Id.ToString()));
        var result = exception.ResolveException(user.Value, clock.UtcNow);
        return result.IsFailure ? result.Error : await ExceptionView.Of(exception, payments, cancellationToken);
    }
}

/// <summary>
/// A payment against a scoped business record (an invoice, a billing account or a refund) is shown only to a caller whose
/// scope covers all of that record (F103, OQ-081), so no other branch's or product's figures show through a shared account.
/// </summary>
public sealed class PaymentScopes(IEnumerable<IBusinessRecordScopes> sources, ITenantContext tenant, IExecutionContext execution)
{
    /// <summary>
    /// A payment is shown when its record is in the caller's scope; a commission payout, outside branch scope, only to a
    /// caller holding commission_payout.read.
    /// </summary>
    public async Task<bool> Covers(Payment payment, CancellationToken cancellationToken) =>
        payment.Purpose == PaymentPurposes.Commission
            ? execution.ActorType == ActorType.Service || execution.HasPermission(PaymentPermissions.CommissionPayoutRead)
            : await Covers(payment.BusinessRefType, payment.BusinessRefId, cancellationToken);

    /// <summary>The payments the caller may see, and whether that is only part of them.</summary>
    public async Task<(IReadOnlyList<Payment> Visible, bool Partly)> Of(IReadOnlyList<Payment> payments, CancellationToken cancellationToken)
    {
        var visible = new List<Payment>();
        var seen = new Dictionary<(string?, Guid?, bool), bool>();
        foreach (var payment in payments)
        {
            var key = (payment.BusinessRefType, payment.BusinessRefId, payment.Purpose == PaymentPurposes.Commission);
            if (!seen.TryGetValue(key, out var covered))
            {
                seen[key] = covered = await Covers(payment, cancellationToken);
            }

            if (covered)
            {
                visible.Add(payment);
            }
        }

        return (visible, visible.Count < payments.Count);
    }

    /// <summary>
    /// Whether the caller may change the payment (F103; OQ-176, fail closed): all of its record must be in their scope. A payment with no record, or
    /// against a record no source covers, is changed only by a caller with unrestricted scope. A commission payout isn't scoped (OQ-174), but needs
    /// commission_payout.read.
    /// </summary>
    public Task<bool> MayChange(Payment payment, CancellationToken cancellationToken) =>
        MayChange(payment.Purpose, payment.BusinessRefType, payment.BusinessRefId, cancellationToken);

    /// <inheritdoc cref="MayChange(Payment, CancellationToken)"/>
    public async Task<bool> MayChange(string purpose, string? businessRefType, Guid? businessRefId, CancellationToken cancellationToken)
    {
        if (execution.CurrentScope.IsUnrestricted)
        {
            return true;
        }

        // A commission payout pays a commission statement, which isn't scoped (OQ-174): changed by a caller who may see commission payouts, as reads are.
        if (purpose == PaymentPurposes.Commission && businessRefType == Distribution.Contracts.DistributionApprovals.StatementBusinessRefType)
        {
            return execution.HasPermission(PaymentPermissions.CommissionPayoutRead);
        }

        if (businessRefType is null || businessRefId is not { } id || sources.FirstOrDefault(s => s.Covers(businessRefType)) is not { } source)
        {
            return false;
        }

        var scopes = await source.ScopesOf(tenant.RequireTenantId(), businessRefType, id, cancellationToken);
        return scopes is { Count: > 0 } && scopes.All(s => execution.CurrentScope.Allows(s.ProductCode, s.OrgNodeCode));
    }

    /// <summary>
    /// Whether the caller may act on a reconciliation exception (OQ-170): through the payment it references. One with no payment (an unmatched
    /// statement line) is for a caller with unrestricted scope only (OQ-176).
    /// </summary>
    public async Task<bool> MayChange(ReconciliationException exception, IPaymentRepository payments, CancellationToken cancellationToken) =>
        execution.CurrentScope.IsUnrestricted
        || (exception.PaymentId is { } paymentId && await payments.Get(paymentId, cancellationToken) is { } payment && await MayChange(payment, cancellationToken));

    public async Task<bool> Covers(string? businessRefType, Guid? businessRefId, CancellationToken cancellationToken)
    {
        if (execution.CurrentScope.IsUnrestricted || businessRefType is null || businessRefId is not { } id
            || sources.FirstOrDefault(s => s.Covers(businessRefType)) is not { } source)
        {
            return true;
        }

        var scopes = await source.ScopesOf(tenant.RequireTenantId(), businessRefType, id, cancellationToken);
        return scopes is { Count: > 0 } && scopes.All(s => execution.CurrentScope.Allows(s.ProductCode, s.OrgNodeCode));
    }
}

/// <summary>
/// The Payments dashboard figure PAYMENTS_UNKNOWN (GAP-046): payments whose outcome is unknown and waits for a person's
/// decision (PAY-005), the count and amount per currency, and since when the oldest has waited; only those the caller may see.
/// </summary>
public sealed record PaymentsSummaryQuery : IQuery<DashboardSummary>;

/// <summary>The Payments dashboard figure codes (docs/specs/addenda/dashboard-figures.md).</summary>
public static class PaymentFigures
{
    public const string PaymentsUnknown = "PAYMENTS_UNKNOWN";
}

internal sealed class PaymentsSummaryHandler(IPaymentRepository payments, PaymentScopes scopes, IClock clock) : IQueryHandler<PaymentsSummaryQuery, DashboardSummary>
{
    public const string PaymentsUnknown = PaymentFigures.PaymentsUnknown;

    public async Task<Result<DashboardSummary>> Handle(PaymentsSummaryQuery query, CancellationToken cancellationToken)
    {
        var (visible, _) = await scopes.Of(await payments.Unknown(cancellationToken), cancellationToken);
        var amounts = visible.GroupBy(p => p.Currency).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new MoneyAmount(g.Key, g.Sum(p => p.Amount))).ToList();
        return new DashboardSummary(clock.UtcNow,
            [new DashboardFigure(PaymentsUnknown, Count: visible.Count, Amounts: amounts, At: visible.Count == 0 ? null : visible.Min(p => p.InitiatedAt))]);
    }
}

internal sealed class GetPaymentHandler(IPaymentRepository payments, PaymentScopes scopes) : IQueryHandler<GetPayment, PaymentView>
{
    public async Task<Result<PaymentView>> Handle(GetPayment query, CancellationToken cancellationToken) =>
        await payments.Get(query.PaymentId, cancellationToken) is { } p && await scopes.Covers(p, cancellationToken)
            ? PaymentView.From(p)
            : Error.NotFound(ErrorCodes.NotFound, "The payment was not found.");
}

internal sealed class ListPaymentsHandler(IPaymentRepository payments, PaymentScopes scopes)
    : IQueryHandler<ListPayments, IReadOnlyList<PaymentView>>, IQueryHandler<ListBatchPayments, IReadOnlyList<PaymentView>>
{
    /// <summary>
    /// A page of the payments in the caller's scope: the search reads on past those out of scope until the page is full, so
    /// a short page is the last one and the cursor (the last listed) skips nothing in scope.
    /// </summary>
    public async Task<Result<IReadOnlyList<PaymentView>>> Handle(ListPayments query, CancellationToken cancellationToken)
    {
        var listed = new List<Payment>();
        var after = query.AfterId;
        while (listed.Count < query.Limit)
        {
            var read = await payments.Find(query.Search, after, query.Limit, cancellationToken);
            foreach (var payment in read)
            {
                after = payment.Id;
                if (await scopes.Covers(payment, cancellationToken))
                {
                    listed.Add(payment);
                    if (listed.Count == query.Limit)
                    {
                        break;
                    }
                }
            }

            if (read.Count < query.Limit)
            {
                break;
            }
        }

        return listed.Select(PaymentView.From).ToList();
    }

    /// <summary>The batch's payments in the caller's scope; a batch with none in scope is not found (F103).</summary>
    public async Task<Result<IReadOnlyList<PaymentView>>> Handle(ListBatchPayments query, CancellationToken cancellationToken)
    {
        if (await payments.Batch(query.BatchId, cancellationToken) is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payout batch was not found.");
        }

        var all = await payments.InBatch(query.BatchId, cancellationToken);
        var (visible, _) = await scopes.Of(all, cancellationToken);
        return visible.Count == 0 && all.Count > 0
            ? Error.NotFound(ErrorCodes.NotFound, "The payout batch was not found.")
            : Result.Success<IReadOnlyList<PaymentView>>(visible.Select(PaymentView.From).ToList());
    }
}

public sealed class ListPaymentsValidator : AbstractValidator<ListPayments>
{
    public ListPaymentsValidator()
    {
        RuleFor(q => q.Search.BusinessRefType).MaximumLength(30);
        RuleFor(q => q.Search).Must(s => (s.BusinessRefType is null) == (s.BusinessRefId is null))
            .WithMessage("businessRefType and businessRefId are given together, or neither.");
        RuleFor(q => q.Search).Must(s => s.From is null || s.To is null || s.From < s.To).WithMessage("from is before to.");
        RuleFor(q => q.Search.Reference).MaximumLength(80);
        RuleFor(q => q.Limit).InclusiveBetween(1, 200);
    }
}

/// <summary>BR-051: payout batches, each with the count and total of its payments in the caller's scope; one with none in scope is left out (F103).</summary>
internal sealed class ListBatchesHandler(IPaymentRepository payments, PaymentScopes scopes) : IQueryHandler<ListBatches, IReadOnlyList<BatchView>>
{
    public async Task<Result<IReadOnlyList<BatchView>>> Handle(ListBatches query, CancellationToken cancellationToken)
    {
        var listed = new List<BatchView>();
        var after = query.AfterId;
        while (listed.Count < query.Limit)
        {
            var read = await payments.Batches(query.Status, query.Purpose, query.Currency, after, query.Limit, cancellationToken);
            foreach (var batch in read)
            {
                after = batch.Id;
                var all = await payments.InBatch(batch.Id, cancellationToken);
                var (visible, partly) = await scopes.Of(all, cancellationToken);
                if (visible.Count > 0 || all.Count == 0)
                {
                    listed.Add(BatchView.Of(batch, visible, partly));
                    if (listed.Count == query.Limit)
                    {
                        break;
                    }
                }
            }

            if (read.Count < query.Limit)
            {
                break;
            }
        }

        return listed;
    }
}

/// <summary>A batch, with the count and total of the payments in the caller's scope; one with none in scope is not found (F103).</summary>
internal sealed class GetBatchHandler(IPaymentRepository payments, PaymentScopes scopes, IApprovalHistory approvals) : IQueryHandler<GetBatch, BatchView>
{
    public async Task<Result<BatchView>> Handle(GetBatch query, CancellationToken cancellationToken)
    {
        if (await payments.Batch(query.BatchId, cancellationToken) is not { } batch)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payout batch was not found.");
        }

        var all = await payments.InBatch(batch.Id, cancellationToken);
        var (visible, partly) = await scopes.Of(all, cancellationToken);
        if (visible.Count == 0 && all.Count > 0)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The payout batch was not found.");
        }

        return BatchView.Of(batch, visible, partly, await approvals.Latest(PaymentApprovals.PayoutBusinessRefType, batch.Id, cancellationToken));
    }
}

internal sealed class ListExceptionsHandler(IPaymentRepository payments) : IQueryHandler<ListExceptions, IReadOnlyList<ExceptionView>>,
    IQueryHandler<GetException, ExceptionView>
{
    public async Task<Result<IReadOnlyList<ExceptionView>>> Handle(ListExceptions query, CancellationToken cancellationToken)
    {
        var views = new List<ExceptionView>();
        foreach (var exception in await payments.Exceptions(query.Status, query.AfterId, query.Limit, cancellationToken, query.PaymentId))
        {
            views.Add(await ExceptionView.Of(exception, payments, cancellationToken));
        }

        return views;
    }

    public async Task<Result<ExceptionView>> Handle(GetException query, CancellationToken cancellationToken) =>
        await payments.Exception(query.ExceptionId, cancellationToken) is { } exception
            ? await ExceptionView.Of(exception, payments, cancellationToken)
            : Error.NotFound(ErrorCodes.NotFound, "The reconciliation exception was not found.");
}

internal sealed class ListStatementLinesHandler(IPaymentRepository payments) : IQueryHandler<ListStatementLines, IReadOnlyList<StatementLineView>>
{
    public async Task<Result<IReadOnlyList<StatementLineView>>> Handle(ListStatementLines query, CancellationToken cancellationToken) =>
        (await payments.StatementLines(query.Search, query.AfterId, query.Limit, cancellationToken))
        .Select(l => new StatementLineView(l.Id, l.AccountRef, l.StatementDate, l.Amount, l.Currency, l.Reference, l.MatchStatus)).ToList();
}

internal sealed class PendingPaymentsHandler(IPaymentRepository payments) : IQueryHandler<PendingPayments, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(PendingPayments query, CancellationToken cancellationToken) =>
        Result.Success(await payments.PendingSince(query.Before, 500, cancellationToken));
}

/// <summary>
/// Payments' policies (domain-model.json: payments consumes): collect issued invoices whose method a provider supports;
/// pay approved refunds and released claim payments through payout batches; approve batches from Workflow; allocate
/// received payments; raise a reconciliation exception for every unknown outcome (PAY-005); settle a batch when all its
/// payments are final.
/// </summary>
/// <summary>Configuration a payout needs, named when its delivery is parked (ADR-022 decision 7, GAP-038).</summary>
public static class PaymentPrerequisites
{
    /// <summary>No payout method in force for the currency (the item).</summary>
    public const string PayoutMethodNotInForce = "PAYOUT_METHOD_NOT_IN_FORCE";

    /// <summary>No provider in the register supports the payout method (the item).</summary>
    public const string ProviderNotInForce = "PAYOUT_PROVIDER_NOT_IN_FORCE";

    /// <summary>
    /// A collection's method isn't in force for collecting in the invoice's currency (the item: method and currency, "DEBIT_ORDER:ZAR"). The method has a
    /// provider, so it is one INSYS collects; without it in force the invoice would go uncollected (ADR-022).
    /// </summary>
    public const string CollectionMethodNotInForce = "COLLECTION_PAYMENT_METHOD_NOT_IN_FORCE";

    /// <summary>The payee has no verified, current bank account in the currency (the item: payee party and currency).</summary>
    public const string PayeeAccountNotPayable = "PAYEE_ACCOUNT_NOT_PAYABLE";
}

public sealed class PaymentPolicies(IPaymentRepository payments, PaymentStarter starter, IPaymentCodes codes, IAllocationPlanner planner, IBankAccounts bankAccounts,
    Party.Contracts.IDueDiligenceStatus dueDiligence, ITenantContext tenant, IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<InvoiceIssued>,
    IIntegrationEventHandler<RefundApproved>,
    IIntegrationEventHandler<CaseRedressApproved>,
    IIntegrationEventHandler<ClaimPaymentInstructed>,
    IIntegrationEventHandler<Health.Contracts.ProviderPaymentRunReleased>,
    IIntegrationEventHandler<Distribution.Contracts.CommissionStatementApproved>,
    IIntegrationEventHandler<ApprovalGranted>,
    IIntegrationEventHandler<ApprovalRejected>,
    IIntegrationEventHandler<PaymentReceived>,
    IIntegrationEventHandler<PaymentSucceeded>,
    IIntegrationEventHandler<Contracts.PaymentFailed>,
    IIntegrationEventHandler<Contracts.PaymentOutcomeUnknown>,
    IIntegrationEventHandler<PayoutRequested>,
    IIntegrationEventHandler<PayoutAbandoned>,
    IIntegrationEventHandler<Party.Contracts.DueDiligenceChanged>
{
    public async Task Handle(InvoiceIssued issued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        // BIL-006 (OQ-247 item 4, Ade, 2 January 2027, option B): what the payer's credit left at issue is collected; nothing when it paid it all. An event from
        // before AmountToCollect asks for the total.
        var amount = issued.AmountToCollect ?? issued.TotalAmount;
        if (amount <= 0)
        {
            return;
        }

        // Only methods a provider collects (a debit order, say); otherwise the payer pays and the bank statement shows it.
        if (await codes.ProviderFor(issued.PaymentMethod, businessDate.Today, cancellationToken) is null)
        {
            return;
        }

        // The method has a provider, so INSYS collects it: a refusal is never dropped. A method not in force for the currency parks (ADR-022); any other fails.
        // TODO(spec): whether the collection rules allow a debit order below the amount pre-notified to the payer is unverified (OQ-247 item 4).
        var started = await starter.Start(new InitiatePayment($"INVOICE:{issued.InvoiceId:N}", Direction.In, PaymentPurposes.Premium, issued.PaymentMethod, amount,
            issued.Currency, issued.PayerPartyId, "INVOICE", issued.InvoiceId), cancellationToken);
        if (started.IsFailure)
        {
            throw started.Error.Code == PaymentErrorCodes.CodeNotInForce
                ? new PrerequisiteMissingException(PaymentPrerequisites.CollectionMethodNotInForce, $"{issued.PaymentMethod}:{issued.Currency}")
                : new InvalidOperationException($"The collection of invoice {issued.InvoiceNumber} could not start: {started.Error.Code}.");
        }
    }

    public Task Handle(RefundApproved approved, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Payout($"REFUND:{approved.RefundId:N}", PaymentPurposes.Refund, approved.Amount, approved.Currency, approved.PayerPartyId, BillingApprovals.RefundBusinessRefType,
            approved.RefundId, approved.BankAccountId, cancellationToken, gated: true);

    /// <summary>
    /// §5: the payee's due diligence changed. Each payout held for it may be batched again once the payee is cleared for a
    /// payout whose domain is not known (domain ANY: a refund, case redress).
    /// </summary>
    public async Task Handle(Party.Contracts.DueDiligenceChanged changed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var held = await payments.HeldFor(changed.PartyId, cancellationToken);
        if (held.Count == 0
            || !(await dueDiligence.ClearedFor(tenant.RequireTenantId(), changed.PartyId, Party.Contracts.DueDiligenceSteps.Payout, Party.Contracts.DueDiligenceSteps.AnyDomain,
                cancellationToken)).Cleared)
        {
            return;
        }

        foreach (var payment in held)
        {
            payment.ReleaseHold();
        }
    }

    /// <summary>
    /// Redress approved on a case by a second person (OQ-104) is paid to the payee's verified account through a payout
    /// batch, as a refund is: purpose CASE_REDRESS, business reference CASE_REDRESS and the redress ID, once per redress.
    /// With no account named, the payee's current verified account in the currency; with none, the delivery parks
    /// (PAYEE_ACCOUNT_NOT_PAYABLE, ADR-022) until the payee has one.
    /// </summary>
    public async Task Handle(CaseRedressApproved approved, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var accountId = approved.BankAccountId
                        ?? (await bankAccounts.Current(tenant.RequireTenantId(), approved.PayeePartyId, approved.Currency, cancellationToken) is { IsPayable: true } current
                            ? current.Id
                            : throw new PrerequisiteMissingException(PaymentPrerequisites.PayeeAccountNotPayable, $"{approved.PayeePartyId}:{approved.Currency}"));
        await Payout($"CASE_REDRESS:{approved.RedressId:N}", CaseApprovals.RedressPaymentPurpose, approved.Amount, approved.Currency, approved.PayeePartyId,
            CaseApprovals.RedressBusinessRefType, approved.RedressId, accountId, cancellationToken, gated: true);
    }

    public Task Handle(ClaimPaymentInstructed instructed, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Payout($"CLAIM_PAYMENT:{instructed.InstructionId:N}:{instructed.Attempt}", PaymentPurposes.ClaimPayout, instructed.Amount, instructed.Currency, instructed.PayeePartyId,
            ClaimsApprovals.InstructionBusinessRefType, instructed.InstructionId, instructed.BankAccountId, cancellationToken);

    /// <summary>A released provider payment run: each remittance is paid to the provider's verified account through a payout batch (HLT-009).</summary>
    public async Task Handle(Health.Contracts.ProviderPaymentRunReleased released, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        // Gap 2: a remittance whose offsets took all of it is an advice with no payment.
        foreach (var remittance in released.Remittances.Where(r => r.Amount > 0))
        {
            await Payout($"REMITTANCE:{remittance.RemittanceId:N}", PaymentPurposes.ClaimPayout, remittance.Amount, released.Currency, remittance.ProviderPartyId,
                Health.Contracts.HealthReferences.RemittanceRefType, remittance.RemittanceId, remittance.BankAccountId, cancellationToken);
        }
    }

    /// <summary>An approved commission statement is paid to the intermediary's verified account through a payout batch (DST-004).</summary>
    public Task Handle(Distribution.Contracts.CommissionStatementApproved approved, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Payout($"COMMISSION:{approved.StatementId:N}", PaymentPurposes.Commission, approved.NetAmount, approved.Currency, approved.PayeePartyId,
            Distribution.Contracts.DistributionApprovals.StatementBusinessRefType, approved.StatementId, approved.BankAccountId, cancellationToken);

    /// <summary>
    /// The batch's approval was granted: the batch is approved for release. A batch already approved by this checker was
    /// handled by an earlier delivery; one that will not take the approval (it changed after it was submitted: no longer
    /// built, say, or the checker built it) parks the delivery (APPROVAL_NOT_APPLIED, ADR-022, D-5), never only logged.
    /// </summary>
    public async Task Handle(ApprovalGranted granted, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (granted.BusinessRefType == PaymentApprovals.PaymentBusinessRefType && granted.ApprovalType == PaymentApprovals.ReversalApprovalType)
        {
            await DecideReversal(true, granted.ApprovalId, granted.CheckerId, granted.SubjectHash, $"{granted.ApprovalType}:{granted.ApprovalId}",
                PrerequisiteCodes.ApprovalNotApplied, granted.BusinessRefId, cancellationToken);
            return;
        }

        if (granted.BusinessRefType == PaymentApprovals.PaymentBusinessRefType)
        {
            await DecideResolution(true, granted.ApprovalId, granted.CheckerId, granted.SubjectHash, $"{granted.ApprovalType}:{granted.ApprovalId}",
                PrerequisiteCodes.ApprovalNotApplied, granted.BusinessRefId, cancellationToken);
            return;
        }

        if (granted.BusinessRefType != PaymentApprovals.PayoutBusinessRefType || await payments.Batch(granted.BusinessRefId, cancellationToken) is not { } batch
            || batch.GrantedBy(granted.CheckerId))
        {
            return;
        }

        if (batch.ApproveBatch(granted.CheckerId, granted.SubjectHash, granted.ApprovalId).IsFailure)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.ApprovalNotApplied, $"{granted.ApprovalType}:{granted.ApprovalId}");
        }
    }

    /// <summary>
    /// The batch's approval ended without being granted, whether rejected, expired or withdrawn (D-1): the batch ends as
    /// Rejected and its unsent payments are released for the next batch. A batch already Rejected was handled by an earlier
    /// delivery; one that has moved on (approved, released) cannot take the ending, and the delivery parks (ADR-022, D-5).
    /// </summary>
    public async Task Handle(ApprovalRejected rejected, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (rejected.BusinessRefType == PaymentApprovals.PaymentBusinessRefType && rejected.ApprovalType == PaymentApprovals.ReversalApprovalType)
        {
            await DecideReversal(false, rejected.ApprovalId, rejected.CheckerId, rejected.SubjectHash, $"{rejected.ApprovalType}:{rejected.ApprovalId}",
                PrerequisiteCodes.ApprovalEndingNotApplied, rejected.BusinessRefId, cancellationToken);
            return;
        }

        if (rejected.BusinessRefType == PaymentApprovals.PaymentBusinessRefType)
        {
            await DecideResolution(false, rejected.ApprovalId, rejected.CheckerId, rejected.SubjectHash, $"{rejected.ApprovalType}:{rejected.ApprovalId}",
                PrerequisiteCodes.ApprovalEndingNotApplied, rejected.BusinessRefId, cancellationToken);
            return;
        }

        if (rejected.BusinessRefType != PaymentApprovals.PayoutBusinessRefType || await payments.Batch(rejected.BusinessRefId, cancellationToken) is not { } batch
            || batch.Status == BatchStatus.Rejected)
        {
            return;
        }

        var inBatch = await payments.InBatch(batch.Id, cancellationToken);
        var released = batch.RejectBatch(inBatch);
        if (released.IsFailure)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.ApprovalEndingNotApplied, $"{rejected.ApprovalType}:{rejected.ApprovalId}");
        }

        foreach (var payment in inBatch.Where(p => released.Value.Contains(p.Id)))
        {
            payment.LeaveBatch(batch.Id);
        }
    }

    /// <summary>
    /// BR-042: Workflow's decision on resolving an Unknown payment as succeeded. A decision already applied (this approval
    /// resolved it, or an ending found no request left) changes nothing; one the payment will not take (another request,
    /// the requester as checker) parks the delivery (ADR-022, D-5), never only logged.
    /// </summary>
    private async Task DecideResolution(bool approved, Guid approvalId, Guid checkerId, string? subjectHash, string item, string prerequisite, Guid paymentId,
        CancellationToken cancellationToken)
    {
        if (await payments.Get(paymentId, cancellationToken) is not { } payment || payment.ResolutionApplied(approvalId)
            || (!approved && !payment.ResolutionPending))
        {
            return;
        }

        if (payment.DecideSucceededResolution(approved, approvalId, checkerId, subjectHash, businessDate.Today, clock.UtcNow).IsFailure)
        {
            throw new PrerequisiteMissingException(prerequisite, item);
        }
    }

    /// <summary>
    /// PAY-006: Workflow's decision on a payment's reversal. A decision already applied (this approval reversed it, or an
    /// ending found no request left) changes nothing; one the payment will not take (another request, the requester as
    /// checker, a payment no longer succeeded) parks the delivery (ADR-022, D-5), never only logged.
    /// </summary>
    private async Task DecideReversal(bool approved, Guid approvalId, Guid checkerId, string? subjectHash, string item, string prerequisite, Guid paymentId,
        CancellationToken cancellationToken)
    {
        if (await payments.Get(paymentId, cancellationToken) is not { } payment || payment.ReversalApplied(approvalId)
            || (!approved && !payment.ReversalPending))
        {
            return;
        }

        if (payment.DecideReversal(approved, approvalId, checkerId, subjectHash, businessDate.Today, clock.UtcNow).IsFailure)
        {
            throw new PrerequisiteMissingException(prerequisite, item);
        }
    }

    public async Task Handle(PaymentReceived received, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await payments.Get(received.PaymentId, cancellationToken) is { } payment)
        {
            await Allocation.Allocate(payment, planner, tenant, clock, businessDate, cancellationToken);
        }
    }

    public async Task Handle(PaymentSucceeded succeeded, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        await Settle(succeeded.PaymentId, cancellationToken);
        // DE-008: a later attempt paid the record, so the earlier failure is resolved.
        if (succeeded.BusinessRefType is { } type && succeeded.BusinessRefId is { } id)
        {
            await ResolveFailedPayouts(type, id, $"Paid by a later attempt, payment {succeeded.PaymentRef}.", cancellationToken);
        }
    }

    /// <summary>
    /// DE-008, PAY-005: a failed outbound payment goes to a controlled exception, listed and resolved, never only left on the payment. The record it
    /// paid (a refund, redress, statement, remittance or claim payment) is retried in its own module, with the payment's reference typed and a
    /// second person's approval. Raised once per payment, so a redelivery changes nothing.
    /// </summary>
    public async Task Handle(Contracts.PaymentFailed failed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        await Settle(failed.PaymentId, cancellationToken);
        if (failed.Direction == "OUT" && await payments.FailedPayoutException(failed.PaymentId, cancellationToken) is null)
        {
            payments.Add(ReconciliationException.RaiseException(Guid.CreateVersion7(), ReconciliationException.PaymentFailed, failed.PaymentId, null, failed.Amount,
                clock.UtcNow));
        }
    }

    /// <summary>
    /// DE-008: a record whose payout failed is paid again once its PAYOUT_RETRY approval was granted. The attempt makes the idempotency key new, and
    /// the payout waits for a payout batch like any other: money leaves only in a released batch.
    /// </summary>
    public Task Handle(PayoutRequested requested, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Payout($"{requested.BusinessRefType}:{requested.BusinessRefId:N}:{requested.Attempt}", requested.Purpose, requested.Amount, requested.Currency,
            requested.PayeePartyId, requested.BusinessRefType, requested.BusinessRefId, requested.BankAccountId, cancellationToken, gated: requested.Gated);

    /// <summary>DE-008: the record's module gave its payout up; its failure is resolved with that reason.</summary>
    public Task Handle(PayoutAbandoned abandoned, EventEnvelope envelope, CancellationToken cancellationToken) =>
        ResolveFailedPayouts(abandoned.BusinessRefType, abandoned.BusinessRefId, $"Payout given up: {abandoned.Reason}", cancellationToken);

    private async Task ResolveFailedPayouts(string businessRefType, Guid businessRefId, string resolution, CancellationToken cancellationToken)
    {
        var text = resolution.Length <= 300 ? resolution : resolution[..300];
        foreach (var exception in await payments.OpenFailedPayoutExceptions(businessRefType, businessRefId, cancellationToken))
        {
            var resolved = exception.ResolveByOutcome(text, clock.UtcNow);
            if (resolved.IsFailure)
            {
                throw new InvalidOperationException($"Reconciliation exception {exception.Id} could not be resolved: {resolved.Error.Code}.");
            }
        }
    }

    public Task Handle(Contracts.PaymentOutcomeUnknown unknown, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        payments.Add(ReconciliationException.RaiseException(Guid.CreateVersion7(), ReconciliationException.UnknownOutcome, unknown.PaymentId, null, unknown.Amount,
            clock.UtcNow));
        return Task.CompletedTask;
    }

    /// <param name="gated">
    /// A payout the domain has not already gated (a refund, case redress): held out of the batches while the payee is not
    /// cleared (§5, domain ANY). Claim payments are gated in the Claims Framework before they are instructed.
    /// </param>
    private async Task Payout(string key, string purpose, decimal amount, string currency, Guid? payee, string businessRefType, Guid businessRefId, Guid bankAccountId,
        CancellationToken cancellationToken, bool gated = false)
    {
        // GAP-038, ADR-022 decision 7: a payout that cannot start is parked, visible and escalated, never skipped. It is
        // retried when a payout method or provider is published, and the payment is then created once (its idempotency key).
        if (await codes.PayoutMethod(currency, businessDate.Today, cancellationToken) is not { } method)
        {
            throw new PrerequisiteMissingException(PaymentPrerequisites.PayoutMethodNotInForce, currency);
        }

        var started = await starter.Start(new InitiatePayment(key, Direction.Out, purpose, method, amount, currency, payee, businessRefType, businessRefId, bankAccountId),
            cancellationToken);
        if (started.IsFailure)
        {
            throw started.Error.Code switch
            {
                PaymentErrorCodes.CodeNotInForce => new PrerequisiteMissingException(PaymentPrerequisites.PayoutMethodNotInForce, currency),
                PaymentErrorCodes.NoProvider => new PrerequisiteMissingException(PaymentPrerequisites.ProviderNotInForce, method),
                _ => new InvalidOperationException($"The payout could not start: {started.Error.Code}."),
            };
        }

        if (gated && payee is { } payeeId
            && !(await dueDiligence.ClearedFor(tenant.RequireTenantId(), payeeId, Party.Contracts.DueDiligenceSteps.Payout, Party.Contracts.DueDiligenceSteps.AnyDomain,
                cancellationToken)).Cleared)
        {
            started.Value.HoldForDueDiligence(clock.UtcNow);
        }
    }

    private async Task Settle(Guid paymentId, CancellationToken cancellationToken)
    {
        if (await payments.Get(paymentId, cancellationToken) is { PayoutBatchId: { } batchId } && await payments.Batch(batchId, cancellationToken) is { } batch)
        {
            batch.Settle((await payments.InBatch(batchId, cancellationToken)).All(p => p.IsFinal));
        }
    }
}
