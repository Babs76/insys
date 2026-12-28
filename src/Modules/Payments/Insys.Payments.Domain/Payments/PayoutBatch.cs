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

public enum BatchStatus
{
    Built,
    Approved,
    Released,
    Settled,

    /// <summary>Its approval ended without being granted (rejected, expired or withdrawn); its payments were released (D-1).</summary>
    Rejected,
}

public enum BatchTrigger
{
    ApproveBatch,
    RejectBatch,
    ReleaseBatch,
    AllPaymentsFinal,
}

/// <summary>Asks Workflow for a second person's approval of the batch before release (SRS-002).</summary>
public sealed record PayoutBatchBuilt(Guid BatchId, string BatchRef, Guid BuiltBy, decimal TotalAmount, string Currency, string SubjectHash, DateTimeOffset OccurredAt)
    : IDomainEvent;

public sealed record PayoutReleased(Guid BatchId, string BatchRef, string Purpose, int PaymentCount, decimal TotalAmount, string Currency, DateTimeOffset OccurredAt)
    : IDomainEvent;

/// <summary>The PayoutBatch aggregate (payment.payout_batch): released only after approval by someone other than its builder (SRS-002).</summary>
public sealed class PayoutBatch : AggregateRoot<Guid>
{
    public static readonly StateMachine<BatchStatus, BatchTrigger> Lifecycle = new StateMachine<BatchStatus, BatchTrigger>()
        .Allow(BatchStatus.Built, BatchTrigger.ApproveBatch, BatchStatus.Approved)
        .Allow(BatchStatus.Built, BatchTrigger.RejectBatch, BatchStatus.Rejected)
        .Allow(BatchStatus.Approved, BatchTrigger.ReleaseBatch, BatchStatus.Released)
        .Allow(BatchStatus.Released, BatchTrigger.AllPaymentsFinal, BatchStatus.Settled);

    private PayoutBatch()
    {
    }

    public string BatchRef { get; private set; } = "";

    public string Purpose { get; private set; } = "";

    public int PaymentCount { get; private set; }

    public decimal TotalAmount { get; private set; }

    public string Currency { get; private set; } = "";

    public BatchStatus Status { get; private set; }

    public Guid? BuiltBy { get; private set; }

    public Guid? ApprovedBy { get; private set; }

    public Guid? ReleasedBy { get; private set; }

    /// <summary>When the batch was built (BR-051).</summary>
    public DateTimeOffset? BuiltAt { get; private set; }

    /// <summary>The Workflow approval that approved the batch's release (BR-051); null until approved, and for batches approved before V0083.</summary>
    public Guid? ApprovalId { get; private set; }

    /// <summary>
    /// What the release approval covers (BuildingBlocks.Domain.ApprovalSubject): the batch and each of its payments' id,
    /// amount, currency, payee and bank account, as built. Null for a batch built before V0065.
    /// </summary>
    public string? SubjectHash { get; private set; }

    /// <summary>The subject of a batch with these payments, in any order.</summary>
    public static string Subject(Guid batchId, string purpose, string currency, IEnumerable<Payment> payments) =>
        ApprovalSubject.Hash("PAYOUT_BATCH", batchId, purpose, currency, string.Join(";", payments.OrderBy(p => p.Id).Select(p =>
            FormattableString.Invariant($"{p.Id:N}:{p.Amount:0.00}:{p.Currency}:{p.CounterpartyPartyId:N}:{p.BankAccountId:N}"))));

    /// <summary>Command BuildBatch from payments waiting to be paid out, all in one purpose and currency.</summary>
    public static Result<PayoutBatch> BuildBatch(Guid id, string purpose, string currency, IReadOnlyList<Payment> payments, Guid builtBy, DateTimeOffset now)
    {
        if (payments.Count == 0)
        {
            return Error.Conflict(PaymentErrorCodes.BatchEmpty, $"No {purpose} payments in {currency} are waiting for a batch.");
        }

        var batch = new PayoutBatch
        {
            Id = Guard.NotEmpty(id),
            BatchRef = References.Of("PB-", id, 19),
            Purpose = purpose,
            Currency = currency,
            PaymentCount = payments.Count,
            TotalAmount = payments.Sum(p => p.Amount),
            Status = BatchStatus.Built,
            BuiltBy = builtBy,
            BuiltAt = now,
        };
        foreach (var payment in payments)
        {
            payment.AssignToBatch(id, now);
        }

        batch.SubjectHash = Subject(id, purpose, currency, payments);
        batch.Raise(new PayoutBatchBuilt(id, batch.BatchRef, builtBy, batch.TotalAmount, currency, batch.SubjectHash, now));
        batch.MarkChanged();
        return batch;
    }

    /// <summary>True when this checker's approval was already applied (approved, and perhaps released since): a redelivered grant changes nothing.</summary>
    public bool GrantedBy(Guid checkerId) => Status is BatchStatus.Approved or BatchStatus.Released or BatchStatus.Settled && ApprovedBy == checkerId;

    /// <summary>
    /// Command ApproveBatch, from Workflow's ApprovalGranted; the approver is never the builder, and the approval applies
    /// only to the batch it was requested for (<paramref name="subjectHash"/>, when the grant carries one).
    /// </summary>
    public Result ApproveBatch(Guid approvedBy, string? subjectHash = null, Guid? approvalId = null)
    {
        if (approvedBy == BuiltBy)
        {
            return MakerChecker.EnsureDifferentPeople(BuiltBy.ToString()!, approvedBy.ToString());
        }

        if (subjectHash is not null && SubjectHash is not null && subjectHash != SubjectHash)
        {
            return Error.Conflict(PaymentErrorCodes.PayoutBatchChanged, $"Payout batch {BatchRef} is not the batch this approval was requested for.");
        }

        var result = Fire(BatchTrigger.ApproveBatch);
        if (result.IsSuccess)
        {
            ApprovedBy = approvedBy;
            ApprovalId = approvalId;
        }

        return result;
    }

    /// <summary>
    /// The batch's approval ended without being granted (rejected, expired or withdrawn; D-1). Only a batch not yet approved
    /// can end this way: it becomes Rejected and returns the IDs of the payments to release for the next batch, those of
    /// <paramref name="payments"/> still in this batch and not yet sent, so no payment is in two live batches or paid twice.
    /// </summary>
    public Result<IReadOnlyList<Guid>> RejectBatch(IReadOnlyList<Payment> payments)
    {
        var result = Fire(BatchTrigger.RejectBatch);
        if (result.IsFailure)
        {
            return result.Error;
        }

        return Result.Success<IReadOnlyList<Guid>>(payments.Where(p => p.CanLeaveBatch(Id)).Select(p => p.Id).ToList());
    }

    /// <summary>
    /// Command ReleaseBatch: the caller sends each payment to its provider. Refused when the batch's payments
    /// (<paramref name="payments"/>, as they are now) are not exactly what was approved: a payment added, removed, or with
    /// another amount, payee or bank account since the batch was built.
    /// </summary>
    public Result ReleaseBatch(Guid releasedBy, IReadOnlyList<Payment> payments, DateTimeOffset now)
    {
        if (Status == BatchStatus.Approved && SubjectHash is not null && Subject(Id, Purpose, Currency, payments) != SubjectHash)
        {
            return Error.Conflict(PaymentErrorCodes.PayoutBatchChanged,
                $"Payout batch {BatchRef} changed after its release was approved; it cannot be released.");
        }

        var result = Fire(BatchTrigger.ReleaseBatch);
        if (result.IsSuccess)
        {
            ReleasedBy = releasedBy;
            Raise(new PayoutReleased(Id, BatchRef, Purpose, PaymentCount, TotalAmount, Currency, now));
        }

        return result;
    }

    /// <summary>Transition "All payments final".</summary>
    public Result Settle(bool allPaymentsFinal) => Status == BatchStatus.Released && allPaymentsFinal ? Fire(BatchTrigger.AllPaymentsFinal) : Result.Success();

    private Result Fire(BatchTrigger trigger)
    {
        var next = Lifecycle.Fire(Status, trigger);
        if (next.IsFailure)
        {
            return next.Error;
        }

        Status = next.Value;
        MarkChanged();
        return Result.Success();
    }
}

public enum ExceptionStatus
{
    Open,
    Investigating,
    Resolved,
}

public enum ExceptionTrigger
{
    AssignException,
    ResolveException,

    /// <summary>DE-008: the record a failed payout was for was paid by a later attempt, or its module gave the payout up.</summary>
    ResolvedByOutcome,
}

public sealed record ReconciliationExceptionRaised(Guid ExceptionId, string ExceptionType, Guid? PaymentId, Guid? StatementLineId, decimal Amount, DateTimeOffset OccurredAt)
    : IDomainEvent;

/// <summary>
/// The ReconciliationException aggregate (payment.reconciliation_exception): every unmatched or ambiguous item is
/// investigated and resolved by a person (PAY-005).
/// </summary>
public sealed class ReconciliationException : AggregateRoot<Guid>
{
    public const string UnknownOutcome = "UNKNOWN_OUTCOME";
    public const string UnmatchedLine = "UNMATCHED_LINE";

    /// <summary>DE-008, PAY-005: an outbound payment failed; the record it paid waits for a retry or for its module to give the payout up.</summary>
    public const string PaymentFailed = "PAYMENT_FAILED";

    public static readonly StateMachine<ExceptionStatus, ExceptionTrigger> Lifecycle = new StateMachine<ExceptionStatus, ExceptionTrigger>()
        .Allow(ExceptionStatus.Open, ExceptionTrigger.AssignException, ExceptionStatus.Investigating)
        .Allow(ExceptionStatus.Investigating, ExceptionTrigger.ResolveException, ExceptionStatus.Resolved)
        .Allow(ExceptionStatus.Open, ExceptionTrigger.ResolvedByOutcome, ExceptionStatus.Resolved)
        .Allow(ExceptionStatus.Investigating, ExceptionTrigger.ResolvedByOutcome, ExceptionStatus.Resolved);

    private ReconciliationException()
    {
    }

    public string ExceptionType { get; private set; } = "";

    public Guid? StatementLineId { get; private set; }

    public Guid? PaymentId { get; private set; }

    public decimal Amount { get; private set; }

    public ExceptionStatus Status { get; private set; }

    public Guid? AssignedTo { get; private set; }

    /// <summary>When the exception was raised, and when it was resolved (BR-052).</summary>
    public DateTimeOffset RaisedAt { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary>DE-008: why INSYS resolved it itself; null when a person resolved it.</summary>
    public string? Resolution { get; private set; }

    public static ReconciliationException RaiseException(Guid id, string type, Guid? paymentId, Guid? statementLineId, decimal amount, DateTimeOffset now)
    {
        var exception = new ReconciliationException
        {
            Id = Guard.NotEmpty(id), ExceptionType = type, PaymentId = paymentId, StatementLineId = statementLineId, Amount = amount, Status = ExceptionStatus.Open,
            RaisedAt = now,
        };
        exception.Raise(new ReconciliationExceptionRaised(id, type, paymentId, statementLineId, amount, now));
        exception.MarkChanged();
        return exception;
    }

    public Result AssignException(Guid assignee)
    {
        var next = Lifecycle.Fire(Status, ExceptionTrigger.AssignException);
        if (next.IsFailure)
        {
            return next.Error;
        }

        Status = next.Value;
        AssignedTo = assignee;
        MarkChanged();
        return Result.Success();
    }

    /// <summary>
    /// DE-008: a PAYMENT_FAILED exception whose record was paid by a later attempt, or whose payout its module gave up, is resolved by INSYS with
    /// the reason. An exception already resolved is left alone, so a redelivered event changes nothing.
    /// </summary>
    public Result ResolveByOutcome(string resolution, DateTimeOffset now)
    {
        if (Status == ExceptionStatus.Resolved)
        {
            return Result.Success();
        }

        var next = Lifecycle.Fire(Status, ExceptionTrigger.ResolvedByOutcome);
        if (next.IsFailure)
        {
            return next.Error;
        }

        Status = next.Value;
        ResolvedAt = now;
        Resolution = Guard.MaxLength(Guard.NotNullOrWhiteSpace(resolution), 300);
        MarkChanged();
        return Result.Success();
    }

    /// <summary>Command ResolveException, by the person investigating it.</summary>
    public Result ResolveException(Guid resolvedBy, DateTimeOffset now)
    {
        if (AssignedTo != resolvedBy)
        {
            return Error.Forbidden(ErrorCodes.Forbidden, "The exception is resolved by the person investigating it.");
        }

        var next = Lifecycle.Fire(Status, ExceptionTrigger.ResolveException);
        if (next.IsFailure)
        {
            return next.Error;
        }

        Status = next.Value;
        ResolvedAt = now;
        MarkChanged();
        return Result.Success();
    }
}

/// <summary>A line of an imported bank statement (payment.bank_statement_line), matched to a payment or raised as an exception (PAY-003).</summary>
public sealed class BankStatementLine : AggregateRoot<Guid>
{
    private BankStatementLine()
    {
    }

    public string AccountRef { get; private set; } = "";

    public DateOnly StatementDate { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    public string Reference { get; private set; } = "";

    public Guid? MatchedPaymentId { get; private set; }

    /// <summary>UNMATCHED, MATCHED or EXCEPTION.</summary>
    public string MatchStatus { get; private set; } = "UNMATCHED";

    public static BankStatementLine Import(Guid id, string accountRef, DateOnly date, decimal amount, string currency, string reference)
    {
        var line = new BankStatementLine
        {
            Id = Guard.NotEmpty(id), AccountRef = Guard.MaxLength(accountRef, 15), StatementDate = date, Amount = amount, Currency = currency,
            Reference = Guard.MaxLength(reference, 80),
        };
        line.MarkChanged();
        return line;
    }

    public void Matched(Guid paymentId)
    {
        MatchedPaymentId = paymentId;
        MatchStatus = "MATCHED";
        MarkChanged();
    }

    public void Unmatched()
    {
        MatchStatus = "EXCEPTION";
        MarkChanged();
    }
}
