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
using Insys.BuildingBlocks.Domain;

namespace Insys.Payments.Domain.Payments;

/// <summary>States from domain-model.json (payments › Payment).</summary>
public enum PaymentStatus
{
    Initiated,
    Pending,
    Succeeded,
    Failed,
    Unknown,
    Reversed,
}

public enum PaymentTrigger
{
    SentToProvider,
    ProviderConfirms,
    ProviderRejects,
    NoOrAmbiguousResponse,
    ResolveUnknownSucceeded,
    ResolveUnknownFailed,
    ReversePayment,
}

public enum Direction
{
    In,
    Out,
}

/// <summary>What a provider said when a payment was sent, or in a callback, mapped to the platform's terms.</summary>
public enum ProviderOutcome
{
    /// <summary>Accepted and still in progress.</summary>
    Pending,
    Succeeded,
    Failed,

    /// <summary>No answer, an error, or a status with no mapping: never treated as succeeded (PAY-005).</summary>
    Unknown,
}

/// <param name="Narration">BIL-005: what a received payment is for, as given when it was recorded; shown on its receipt.</param>
public sealed record PaymentConfirmed(Guid PaymentId, string PaymentRef, Direction Direction, string Purpose, decimal Amount, string Currency, DateOnly ValueDate,
    Guid? CounterpartyPartyId, string? BusinessRefType, Guid? BusinessRefId, DateTimeOffset OccurredAt, string? MethodCode = null, string? ProviderCode = null,
    string? Narration = null) : IDomainEvent;

public sealed record PaymentFailed(Guid PaymentId, string PaymentRef, Direction Direction, string Purpose, decimal Amount, string Currency, string? BusinessRefType,
    Guid? BusinessRefId, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record PaymentOutcomeUnknown(Guid PaymentId, string PaymentRef, Direction Direction, string Purpose, decimal Amount, string Currency, DateTimeOffset OccurredAt)
    : IDomainEvent;

/// <summary>A payment was created (GAP-036): the business record it serves can show it before it completes.</summary>
public sealed record PaymentInitiated(Guid PaymentId, string PaymentRef, Direction Direction, string Purpose, decimal Amount, string Currency, string? BusinessRefType,
    Guid? BusinessRefId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record PaymentAllocated(Guid PaymentId, Guid AllocationId, Guid InvoiceId, decimal Amount, string Currency, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>BIL-006: what a received payment left over once allocated, for Billing to hold as credit on the payer.</summary>
public sealed record PaymentOverpaid(Guid PaymentId, string PaymentRef, string Purpose, decimal Amount, string Currency, Guid? CounterpartyPartyId, string BusinessRefType,
    Guid BusinessRefId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>DE-045: a payout waiting for a batch was put in one; Workflow closes the "build a payout batch" task of the record it pays.</summary>
public sealed record PaymentBatched(Guid PaymentId, Guid BatchId, string Purpose, string Currency, string? BusinessRefType, Guid? BusinessRefId, DateTimeOffset OccurredAt)
    : IDomainEvent;

public sealed record PaymentReversed(Guid PaymentId, string PaymentRef, Direction Direction, string Purpose, decimal Amount, string Currency, DateOnly ReversedOn,
    IReadOnlyList<(Guid AllocationId, Guid InvoiceId, decimal Amount)> Allocations, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Entity StatusChange (payment.payment_status_history): every status change, never changed itself (PAY-002, V0014).</summary>
public sealed class StatusChange : Entity<Guid>, ITenantScoped
{
    private StatusChange()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid PaymentId { get; private set; }

    public PaymentStatus FromStatus { get; private set; }

    public PaymentStatus ToStatus { get; private set; }

    /// <summary>What caused it: PROVIDER, CALLBACK, OPERATOR, TIMEOUT, SYSTEM.</summary>
    public string Source { get; private set; } = "";

    public DateTimeOffset ChangedAt { get; private set; }

    internal static StatusChange Create(Guid paymentId, PaymentStatus from, PaymentStatus to, string source, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), PaymentId = paymentId, FromStatus = from, ToStatus = to, Source = source, ChangedAt = now };
}

/// <summary>Entity PaymentAllocation (payment.payment_allocation): part of a received amount applied to an invoice (BIL-003).</summary>
public sealed class PaymentAllocation : Entity<Guid>, ITenantScoped
{
    private PaymentAllocation()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid PaymentId { get; private set; }

    public Guid InvoiceId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    public string AllocationRule { get; private set; } = "";

    public DateTimeOffset AllocatedAt { get; private set; }

    /// <summary>Set when the payment is reversed: the allocation no longer applies.</summary>
    public Guid? ReversedById { get; private set; }

    public long RowVersion { get; private set; }

    internal static PaymentAllocation Create(Guid paymentId, Guid invoiceId, decimal amount, string currency, string rule, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), PaymentId = paymentId, InvoiceId = invoiceId, Amount = amount, Currency = currency, AllocationRule = rule, AllocatedAt = now };

    internal void Reverse(Guid reversalId) => ReversedById = reversalId;
}

/// <summary>
/// The Payment aggregate (payment.payment). Idempotent: the same key never moves money twice (PAY-001, a unique
/// index); every status change is recorded (PAY-002); an ambiguous outcome is Unknown and goes to reconciliation,
/// never Succeeded (PAY-005); final statuses change only by an explicit reversal; allocations never exceed the amount
/// received (BIL-003).
/// </summary>
public sealed class Payment : AggregateRoot<Guid>
{
    public static readonly StateMachine<PaymentStatus, PaymentTrigger> Lifecycle = new StateMachine<PaymentStatus, PaymentTrigger>()
        .Allow(PaymentStatus.Initiated, PaymentTrigger.SentToProvider, PaymentStatus.Pending)
        .Allow(PaymentStatus.Pending, PaymentTrigger.ProviderConfirms, PaymentStatus.Succeeded)
        .Allow(PaymentStatus.Pending, PaymentTrigger.ProviderRejects, PaymentStatus.Failed)
        .Allow(PaymentStatus.Pending, PaymentTrigger.NoOrAmbiguousResponse, PaymentStatus.Unknown)
        .Allow(PaymentStatus.Unknown, PaymentTrigger.ResolveUnknownSucceeded, PaymentStatus.Succeeded)
        .Allow(PaymentStatus.Unknown, PaymentTrigger.ResolveUnknownFailed, PaymentStatus.Failed)
        .Allow(PaymentStatus.Succeeded, PaymentTrigger.ReversePayment, PaymentStatus.Reversed);

    private readonly List<StatusChange> _history = [];
    private readonly List<PaymentAllocation> _allocations = [];

    private Payment()
    {
    }

    public string PaymentRef { get; private set; } = "";

    public Direction Direction { get; private set; }

    public string Purpose { get; private set; } = "";

    public string MethodCode { get; private set; } = "";

    public string ProviderCode { get; private set; } = "";

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    public PaymentStatus Status { get; private set; }

    public string? ExternalRef { get; private set; }

    public string IdempotencyKey { get; private set; } = "";

    public Guid? CounterpartyPartyId { get; private set; }

    public DateTimeOffset InitiatedAt { get; private set; }

    public DateOnly? ValueDate { get; private set; }

    public string? BusinessRefType { get; private set; }

    public Guid? BusinessRefId { get; private set; }

    public Guid? PayoutBatchId { get; private set; }

    /// <summary>For a payout: the payee's bank account (party.bank_account), by id. Its details are read from the Party module only to send it.</summary>
    public Guid? BankAccountId { get; private set; }

    /// <summary>BR-042: who asked for this Unknown payment to be resolved as succeeded, while a second person's approval is awaited.</summary>
    /// <summary>Why the payment failed, as the provider, the callback or the operator gave it (BR-053); null unless it failed.</summary>
    public string? FailureReason { get; private set; }

    public Guid? ResolutionRequestedBy { get; private set; }

    public DateTimeOffset? ResolutionRequestedAt { get; private set; }

    /// <summary>The evidence the requester gave (a bank statement, the provider's report).</summary>
    public string? ResolutionEvidence { get; private set; }

    /// <summary>The UNKNOWN_PAYMENT_RESOLUTION approval that resolved the payment as succeeded.</summary>
    public Guid? ResolutionApprovalId { get; private set; }

    public bool ResolutionPending => ResolutionRequestedBy is not null;

    /// <summary>BIL-005: what a received payment is for, as given when it was recorded; shown on its receipt. Null for a payout.</summary>
    public string? Narration { get; private set; }

    /// <summary>PAY-006: who asked for this payment to be reversed, while a second person's PAYMENT_REVERSAL approval is awaited.</summary>
    public Guid? ReversalRequestedBy { get; private set; }

    public DateTimeOffset? ReversalRequestedAt { get; private set; }

    /// <summary>PAY-006: why the reversal was asked for; it becomes the reversal's reason once granted.</summary>
    public string? ReversalReason { get; private set; }

    /// <summary>PAY-006: the PAYMENT_REVERSAL approval that reversed the payment.</summary>
    public Guid? ReversalApprovalId { get; private set; }

    public bool ReversalPending => ReversalRequestedBy is not null;

    /// <summary>What a reversal approval covers: this payment, its amount and the request.</summary>
    public string ReversalSubjectHash =>
        ApprovalSubject.Hash("PAYMENT_REVERSAL", Id, Amount, Currency, ReversalRequestedBy, ReversalReason);

    /// <summary>Why the payout waits outside the batches (DUE_DILIGENCE_NOT_CLEARED, addenda/due-diligence.md §5); null when it may be batched.</summary>
    public string? HeldReason { get; private set; }

    public DateTimeOffset? HeldAt { get; private set; }

    public const string DueDiligenceNotCleared = "DUE_DILIGENCE_NOT_CLEARED";

    /// <summary>
    /// §5: the payee is not cleared by due diligence, so the payout is held, not refused: it stays out of the batches, and
    /// the payee is screened again. Only a payout not yet batched; one already held is left as it is.
    /// </summary>
    public void HoldForDueDiligence(DateTimeOffset now)
    {
        if (Direction != Direction.Out || Status != PaymentStatus.Initiated || PayoutBatchId is not null || HeldReason is not null)
        {
            return;
        }

        HeldReason = DueDiligenceNotCleared;
        HeldAt = now;
        if (CounterpartyPartyId is { } payee)
        {
            Raise(new PayoutPayeeScreeningNeeded(payee, now));
        }

        MarkChanged();
    }

    /// <summary>The payee is cleared: the payout may be batched again.</summary>
    public bool ReleaseHold()
    {
        if (HeldReason is null)
        {
            return false;
        }

        HeldReason = null;
        HeldAt = null;
        MarkChanged();
        return true;
    }

    /// <summary>What a resolution approval covers: this payment, its amount and the request.</summary>
    public string ResolutionSubjectHash =>
        ApprovalSubject.Hash("UNKNOWN_PAYMENT_RESOLUTION", Id, Amount, Currency, ResolutionRequestedBy, ResolutionEvidence);

    public IReadOnlyList<StatusChange> History => _history;

    public IReadOnlyList<PaymentAllocation> Allocations => _allocations;

    /// <summary>The allocation rule of a reversing allocation row (payment_allocation.reversed_by_id points to it).</summary>
    public const string ReversalRule = "REVERSAL";

    public decimal Allocated => _allocations.Where(a => a.ReversedById is null && a.AllocationRule != ReversalRule).Sum(a => a.Amount);

    /// <summary>BIL-006 (OQ-233 slice 2): what the received payment left over once allocated, handed to Billing as the payer's credit; never allocated here again.</summary>
    public decimal CreditedAmount { get; private set; }

    /// <summary>What is neither allocated nor held as the payer's credit.</summary>
    public decimal Unallocated => Amount - Allocated - CreditedAmount;

    public bool IsFinal => Status is PaymentStatus.Succeeded or PaymentStatus.Failed or PaymentStatus.Reversed;

    /// <summary>Command InitiatePayment. The caller checks the idempotency key first; the database refuses a second payment with it.</summary>
    public static Result<Payment> InitiatePayment(Guid id, string idempotencyKey, Direction direction, string purpose, string methodCode, string providerCode,
        decimal amount, string currency, Guid? counterparty, string? businessRefType, Guid? businessRefId, DateTimeOffset now, Guid? bankAccountId = null,
        string? narration = null)
    {
        if (amount <= 0 || decimal.Round(amount, 2) != amount)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A payment is a positive amount to two decimal places.");
        }

        var payment = new Payment
        {
            Id = Guard.NotEmpty(id),
            PaymentRef = References.Of("PAY-", id, 20),
            IdempotencyKey = Guard.MaxLength(Guard.NotNullOrWhiteSpace(idempotencyKey), 80),
            Direction = direction,
            Purpose = Guard.MaxLength(purpose, 15),
            MethodCode = Guard.MaxLength(methodCode, 15),
            ProviderCode = Guard.MaxLength(providerCode, 15),
            Amount = amount,
            Currency = Guard.MaxLength(currency, 3),
            CounterpartyPartyId = counterparty,
            BusinessRefType = businessRefType,
            BusinessRefId = businessRefId,
            BankAccountId = bankAccountId,
            Narration = direction == Direction.In && !string.IsNullOrWhiteSpace(narration) ? Guard.MaxLength(narration.Trim(), 200) : null,
            InitiatedAt = now,
            Status = PaymentStatus.Initiated,
        };
        payment.Raise(new PaymentInitiated(payment.Id, payment.PaymentRef, direction, purpose, amount, payment.Currency, businessRefType, businessRefId, now));
        payment.MarkChanged();
        return payment;
    }

    public void AssignToBatch(Guid batchId, DateTimeOffset now)
    {
        PayoutBatchId = batchId;
        Raise(new PaymentBatched(Id, batchId, Purpose, Currency, BusinessRefType, BusinessRefId, now));
        MarkChanged();
    }

    /// <summary>True when the payment is in the batch and not yet sent, so it can be released from it.</summary>
    public bool CanLeaveBatch(Guid batchId) => PayoutBatchId == batchId && Status == PaymentStatus.Initiated;

    /// <summary>
    /// Releases the payment from a batch whose approval ended without being granted, so the next batch takes it (D-1).
    /// Only a payment still in that batch and not yet sent is released; returns whether it was.
    /// </summary>
    public bool LeaveBatch(Guid batchId)
    {
        if (!CanLeaveBatch(batchId))
        {
            return false;
        }

        PayoutBatchId = null;
        MarkChanged();
        return true;
    }

    /// <summary>The payment was sent: the provider's immediate answer decides where it goes; no answer is Unknown (PAY-005).</summary>
    public Result Sent(ProviderOutcome outcome, string? externalRef, string? reason, DateOnly today, DateTimeOffset now)
    {
        var sent = Change(PaymentTrigger.SentToProvider, "PROVIDER", now);
        if (sent.IsFailure)
        {
            return sent;
        }

        ExternalRef = externalRef ?? ExternalRef;
        return outcome == ProviderOutcome.Pending ? Result.Success() : Outcome(outcome, "PROVIDER", reason, today, now);
    }

    /// <summary>
    /// Command ReceiveCallback (ADR-023): a final status confirms or rejects a pending payment; an unmapped status makes it
    /// Unknown. A callback for a payment that is already final changes nothing (callbacks repeat).
    /// </summary>
    public Result RecordCallback(ProviderOutcome outcome, string? reason, DateOnly today, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Pending || outcome == ProviderOutcome.Pending)
        {
            return Result.Success();
        }

        return Outcome(outcome, "CALLBACK", reason, today, now);
    }

    /// <summary>Command MarkUnknown: no answer within the time allowed.</summary>
    public Result MarkUnknown(DateOnly today, DateTimeOffset now) => Outcome(ProviderOutcome.Unknown, "TIMEOUT", "No answer from the provider", today, now);

    /// <summary>
    /// Command ResolveUnknown: a person decides from the evidence (PAY-005). As failed, one person decides. As succeeded,
    /// one person decides only with a bank statement line matched to the payment; otherwise it is a request for a second
    /// person's approval (<see cref="RequestSucceededResolution"/>, BR-042).
    /// </summary>
    public Result ResolveUnknown(bool succeeded, string evidence, DateOnly today, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Unknown)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Payment {PaymentRef} is {Status}, not Unknown.");
        }

        if (ResolutionPending)
        {
            return Error.Conflict(PaymentErrorCodes.ResolutionPending, $"Payment {PaymentRef} has a resolution waiting for approval.");
        }

        var result = Change(succeeded ? PaymentTrigger.ResolveUnknownSucceeded : PaymentTrigger.ResolveUnknownFailed, "OPERATOR", now);
        if (result.IsSuccess)
        {
            Announce(succeeded, $"Resolved by an operator: {evidence}", today, now);
        }

        return result;
    }

    /// <summary>
    /// BR-042: resolving an Unknown payment as succeeded with no matched bank statement line asks for a second person's
    /// approval (UNKNOWN_PAYMENT_RESOLUTION). The payment stays Unknown until it is decided.
    /// </summary>
    public Result RequestSucceededResolution(Guid requestedBy, string evidence, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Unknown)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Payment {PaymentRef} is {Status}, not Unknown.");
        }

        if (ResolutionPending)
        {
            return Error.Conflict(PaymentErrorCodes.ResolutionPending, $"Payment {PaymentRef} has a resolution waiting for approval.");
        }

        ResolutionRequestedBy = requestedBy;
        ResolutionRequestedAt = now;
        ResolutionEvidence = Guard.MaxLength(Guard.NotNullOrWhiteSpace(evidence).Trim(), 500);
        Raise(new UnknownPaymentResolutionRequested(Id, PaymentRef, Amount, Currency, requestedBy, ResolutionEvidence, ResolutionSubjectHash, now));
        MarkChanged();
        return Result.Success();
    }

    /// <summary>True when this approval already resolved the payment: a redelivered grant changes nothing.</summary>
    public bool ResolutionApplied(Guid approvalId) => ResolutionApprovalId == approvalId;

    /// <summary>
    /// Workflow's decision on a requested resolution (BR-042). Granted, by someone other than the requester and for this
    /// request, the payment is resolved as succeeded; rejected, expired or withdrawn, the request is cleared and the payment
    /// stays Unknown for another decision.
    /// </summary>
    public Result DecideSucceededResolution(bool approved, Guid approvalId, Guid checkerId, string? subjectHash, DateOnly today, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Unknown || ResolutionRequestedBy is not { } requester)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Payment {PaymentRef} has no resolution waiting for approval.");
        }

        if (subjectHash is not null && subjectHash != ResolutionSubjectHash)
        {
            return Error.Conflict(PaymentErrorCodes.ResolutionChanged, $"Payment {PaymentRef}'s resolution request changed after its approval was requested.");
        }

        if (!approved)
        {
            ClearResolutionRequest();
            return Result.Success();
        }

        if (checkerId == requester)
        {
            return MakerChecker.EnsureDifferentPeople(requester.ToString(), checkerId.ToString());
        }

        var evidence = ResolutionEvidence!;
        ClearResolutionRequest();
        var result = ResolveUnknown(true, $"{evidence} (approved by a second person)", today, now);
        if (result.IsSuccess)
        {
            ResolutionApprovalId = approvalId;
        }

        return result;
    }

    private void ClearResolutionRequest()
    {
        ResolutionRequestedBy = null;
        ResolutionRequestedAt = null;
        ResolutionEvidence = null;
        MarkChanged();
    }

    /// <summary>Command AllocatePayment: a received payment applied to invoices, never above the amount received less what is held as the payer's credit (BIL-003, BIL-006).</summary>
    public Result AllocatePayment(IReadOnlyList<(Guid InvoiceId, decimal Amount)> plan, string rule, DateTimeOffset now)
    {
        if (Direction != Direction.In || Status != PaymentStatus.Succeeded)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "Only a received payment that succeeded is allocated.");
        }

        if (plan.Any(p => p.Amount <= 0) || Allocated + CreditedAmount + plan.Sum(p => p.Amount) > Amount)
        {
            return Error.Validation(PaymentErrorCodes.OverAllocated, $"Allocations cannot exceed the {Amount} {Currency} received.");
        }

        foreach (var (invoiceId, amount) in plan)
        {
            var allocation = PaymentAllocation.Create(Id, invoiceId, amount, Currency, rule, now);
            _allocations.Add(allocation);
            Raise(new PaymentAllocated(Id, allocation.Id, invoiceId, amount, Currency, now));
        }

        MarkChanged();
        return Result.Success();
    }

    /// <summary>
    /// BIL-006 (A-001 design note (e), decision A-2; OQ-233 slice 2): once a received payment is allocated, what it left over is an overpayment, held by
    /// Billing as a credit on the payer (<see cref="PaymentOverpaid"/>). Only for a payment Billing allocates (one paying an invoice or a billing account),
    /// once: the amount handed over is never allocated here again. Returns the amount handed over, 0 when there is none.
    /// </summary>
    public decimal HoldExcessAsCredit(DateTimeOffset now)
    {
        var excess = Unallocated;
        if (Direction != Direction.In || Status != PaymentStatus.Succeeded || excess <= 0 || BusinessRefId is null
            || BusinessRefType is not ("INVOICE" or "BILLING_ACCOUNT"))
        {
            return 0;
        }

        CreditedAmount += excess;
        Raise(new PaymentOverpaid(Id, PaymentRef, Purpose, excess, Currency, CounterpartyPartyId, BusinessRefType, BusinessRefId.Value, now));
        MarkChanged();
        return excess;
    }

    /// <summary>
    /// PAY-006: reversing a succeeded payment asks for a second person's approval (PAYMENT_REVERSAL). The payment stays
    /// Succeeded, and its allocations stand, until it is granted; one request at a time.
    /// </summary>
    public Result RequestReversal(Guid requestedBy, string reason, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Succeeded)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Payment {PaymentRef} is {Status}; only a succeeded payment is reversed.");
        }

        if (ReversalPending)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Payment {PaymentRef} has a reversal waiting for approval.");
        }

        ReversalRequestedBy = requestedBy;
        ReversalRequestedAt = now;
        ReversalReason = Guard.MaxLength(Guard.NotNullOrWhiteSpace(reason).Trim(), 500);
        Raise(new PaymentReversalRequested(Id, PaymentRef, Direction, Amount, Currency, requestedBy, ReversalReason, ReversalSubjectHash, now));
        MarkChanged();
        return Result.Success();
    }

    /// <summary>True when this approval already reversed the payment: a redelivered grant changes nothing.</summary>
    public bool ReversalApplied(Guid approvalId) => ReversalApprovalId == approvalId;

    /// <summary>
    /// PAY-006: Workflow's decision on a requested reversal. Granted, by someone other than the requester and for this
    /// request, the payment and its allocations are reversed; rejected, expired or withdrawn, the request is cleared and
    /// the payment stays Succeeded.
    /// </summary>
    public Result DecideReversal(bool approved, Guid approvalId, Guid checkerId, string? subjectHash, DateOnly today, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Succeeded || ReversalRequestedBy is not { } requester)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Payment {PaymentRef} has no reversal waiting for approval.");
        }

        if (subjectHash is not null && subjectHash != ReversalSubjectHash)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Payment {PaymentRef}'s reversal request changed after its approval was requested.");
        }

        if (!approved)
        {
            ClearReversalRequest();
            return Result.Success();
        }

        if (checkerId == requester)
        {
            return MakerChecker.EnsureDifferentPeople(requester.ToString(), checkerId.ToString());
        }

        var reason = ReversalReason!;
        ClearReversalRequest();
        var result = ReversePayment(reason, today, now);
        if (result.IsSuccess)
        {
            ReversalApprovalId = approvalId;
        }

        return result;
    }

    private void ClearReversalRequest()
    {
        ReversalRequestedBy = null;
        ReversalRequestedAt = null;
        ReversalReason = null;
        MarkChanged();
    }

    /// <summary>
    /// A succeeded payment, and its allocations, are reversed. Reached through a granted PAYMENT_REVERSAL approval
    /// (<see cref="DecideReversal"/>, PAY-006), never directly from a request.
    /// </summary>
    public Result ReversePayment(string reason, DateOnly today, DateTimeOffset now)
    {
        var result = Change(PaymentTrigger.ReversePayment, "OPERATOR", now);
        if (result.IsFailure)
        {
            return result;
        }

        // Each allocation is reversed by a reversing allocation row of the same amount, which it then points to (V0001's
        // fk_payment_allocation_reversed_by_id). Neither counts as allocated any more.
        var reversed = _allocations.Where(a => a.ReversedById is null && a.AllocationRule != ReversalRule).ToList();
        foreach (var allocation in reversed)
        {
            var reversal = PaymentAllocation.Create(Id, allocation.InvoiceId, allocation.Amount, Currency, ReversalRule, now);
            _allocations.Add(reversal);
            allocation.Reverse(reversal.Id);
        }

        Raise(new PaymentReversed(Id, PaymentRef, Direction, Purpose, Amount, Currency, today, reversed.Select(a => (a.Id, a.InvoiceId, a.Amount)).ToList(), reason, now));
        return result;
    }

    private Result Outcome(ProviderOutcome outcome, string source, string? reason, DateOnly today, DateTimeOffset now)
    {
        var trigger = outcome switch
        {
            ProviderOutcome.Succeeded => PaymentTrigger.ProviderConfirms,
            ProviderOutcome.Failed => PaymentTrigger.ProviderRejects,
            _ => PaymentTrigger.NoOrAmbiguousResponse,
        };
        var result = Change(trigger, source, now);
        if (result.IsFailure)
        {
            return result;
        }

        if (outcome == ProviderOutcome.Unknown)
        {
            Raise(new PaymentOutcomeUnknown(Id, PaymentRef, Direction, Purpose, Amount, Currency, now));
        }
        else
        {
            Announce(outcome == ProviderOutcome.Succeeded, reason ?? "Rejected by the provider", today, now);
        }

        return result;
    }

    private void Announce(bool succeeded, string reason, DateOnly today, DateTimeOffset now)
    {
        if (!succeeded)
        {
            FailureReason = reason.Length > 200 ? reason[..200] : reason;
        }

        if (succeeded)
        {
            ValueDate ??= today;
            Raise(new PaymentConfirmed(Id, PaymentRef, Direction, Purpose, Amount, Currency, ValueDate.Value, CounterpartyPartyId, BusinessRefType, BusinessRefId, now,
                MethodCode, ProviderCode, Narration));
        }
        else
        {
            Raise(new PaymentFailed(Id, PaymentRef, Direction, Purpose, Amount, Currency, BusinessRefType, BusinessRefId, reason, now));
        }
    }

    private Result Change(PaymentTrigger trigger, string source, DateTimeOffset now)
    {
        var next = Lifecycle.Fire(Status, trigger);
        if (next.IsFailure)
        {
            return next.Error;
        }

        _history.Add(StatusChange.Create(Id, Status, next.Value, source, now));
        Status = next.Value;
        MarkChanged();
        return Result.Success();
    }
}

/// <summary>BR-042: asks Workflow for a second person's approval of an Unknown payment resolved as succeeded without a matched statement line.</summary>
public sealed record UnknownPaymentResolutionRequested(Guid PaymentId, string PaymentRef, decimal Amount, string Currency, Guid RequestedBy, string Evidence,
    string SubjectHash, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>PAY-006: asks Workflow for a second person's approval of a payment's reversal.</summary>
public sealed record PaymentReversalRequested(Guid PaymentId, string PaymentRef, Direction Direction, decimal Amount, string Currency, Guid RequestedBy, string Reason,
    string SubjectHash, DateTimeOffset OccurredAt) : IDomainEvent;

public static class PaymentErrorCodes
{
    /// <summary>A payout batch's payments differ from those its release approval covers.</summary>
    [ErrorCode(409, "error.payment.payout_batch_changed")]
    public const string PayoutBatchChanged = "PAYOUT_BATCH_CHANGED";

    /// <summary>BR-042: the payment's resolution as succeeded is waiting for a second person's approval.</summary>
    [ErrorCode(409, "error.payment.resolution_pending")]
    public const string ResolutionPending = "PAYMENT_RESOLUTION_PENDING";

    /// <summary>BR-042: the decided approval is not for the payment's current resolution request.</summary>
    [ErrorCode(409, "error.payment.resolution_changed")]
    public const string ResolutionChanged = "PAYMENT_RESOLUTION_CHANGED";

    [ErrorCode(422, "error.payment.over_allocated")]
    public const string OverAllocated = "PAYMENT_OVER_ALLOCATED";

    /// <summary>The simulator stands in for a provider only in Development, Testing or a deployment declared non-production: no money moves through it.</summary>
    [ErrorCode(422, "error.payment.provider_not_allowed")]
    public const string ProviderNotAllowed = "PAYMENT_PROVIDER_NOT_ALLOWED";

    [ErrorCode(422, "error.payment.no_provider")]
    public const string NoProvider = "PAYMENT_NO_PROVIDER";

    [ErrorCode(422, "error.payment.code_not_in_force")]
    public const string CodeNotInForce = "PAYMENT_CODE_NOT_IN_FORCE";

    [ErrorCode(409, "error.payment.batch_empty")]
    public const string BatchEmpty = "PAYOUT_BATCH_EMPTY";
}

/// <summary>A payee held by due diligence is screened again before the payout (OQ-125): the payee only.</summary>
public sealed record PayoutPayeeScreeningNeeded(Guid PartyId, DateTimeOffset OccurredAt) : IDomainEvent;
