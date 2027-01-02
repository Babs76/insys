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
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Party.Contracts;
using Insys.Payments.Application;
using Insys.Payments.Domain.Payments;
using Insys.Payments.Infrastructure.StaticData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Payments.Infrastructure.Persistence;

internal sealed class PaymentRepository(PaymentsDbContext db) : IPaymentRepository
{
    public async Task<IReadOnlyList<Payment>> Unknown(CancellationToken cancellationToken) =>
        await db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Unknown).OrderBy(p => p.Id).ToListAsync(cancellationToken);

    public Task<Payment?> Get(Guid id, CancellationToken cancellationToken) => Payments().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<BankStatementLine?> MatchedLine(Guid paymentId, CancellationToken cancellationToken) =>
        db.StatementLines.AsNoTracking().Where(l => l.MatchedPaymentId == paymentId && l.MatchStatus == "MATCHED").OrderBy(l => l.StatementDate)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Payment?> ByIdempotencyKey(string key, CancellationToken cancellationToken) => Payments().SingleOrDefaultAsync(p => p.IdempotencyKey == key, cancellationToken);

    public Task<Payment?> ByExternalRef(string providerCode, string externalRef, CancellationToken cancellationToken) =>
        Payments().FirstOrDefaultAsync(p => p.ProviderCode == providerCode && p.ExternalRef == externalRef, cancellationToken);

    public Task<Payment?> ByReference(string reference, CancellationToken cancellationToken) =>
        Payments().FirstOrDefaultAsync(p => p.PaymentRef == reference || p.ExternalRef == reference, cancellationToken);

    public async Task<IReadOnlyList<Payment>> AwaitingBatch(string purpose, string currency, CancellationToken cancellationToken) =>
        await Payments().Where(p => p.Direction == Direction.Out && p.Status == PaymentStatus.Initiated && p.PayoutBatchId == null && p.Purpose == purpose
            && p.Currency == currency && p.HeldReason == null).OrderBy(p => p.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> HeldFor(Guid payeePartyId, CancellationToken cancellationToken) =>
        await Payments().Where(p => p.CounterpartyPartyId == payeePartyId && p.HeldReason != null).OrderBy(p => p.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> ForBusinessRef(string businessRefType, Guid businessRefId, Guid? afterId, int limit, CancellationToken cancellationToken) =>
        await Payments().Where(p => p.BusinessRefType == businessRefType && p.BusinessRefId == businessRefId && (afterId == null || p.Id.CompareTo(afterId.Value) > 0))
            .OrderBy(p => p.Id).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> Find(PaymentSearch search, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var query = Payments();
        if (search.BusinessRefType is { } type && search.BusinessRefId is { } id)
        {
            query = query.Where(p => p.BusinessRefType == type && p.BusinessRefId == id);
        }

        if (search.Reference is { Length: > 0 } reference)
        {
            query = query.Where(p => p.PaymentRef == reference || p.ExternalRef == reference);
        }

        if (search.Status is { } status)
        {
            query = query.Where(p => p.Status == status);
        }

        if (search.HeldReason is { } heldReason)
        {
            query = query.Where(p => p.HeldReason == heldReason);
        }

        if (search.From is { } from)
        {
            query = query.Where(p => p.InitiatedAt >= from);
        }

        if (search.To is { } to)
        {
            query = query.Where(p => p.InitiatedAt < to);
        }

        if (afterId is { } after)
        {
            query = query.Where(p => p.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(p => p.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PayoutBatch>> Batches(BatchStatus? status, string? purpose, string? currency, Guid? afterId, int limit,
        CancellationToken cancellationToken)
    {
        var query = db.Batches.AsNoTracking();
        if (status is { } s)
        {
            query = query.Where(b => b.Status == s);
        }

        if (purpose is { } p)
        {
            query = query.Where(b => b.Purpose == p);
        }

        if (currency is { } c)
        {
            query = query.Where(b => b.Currency == c);
        }

        if (afterId is { } after)
        {
            query = query.Where(b => b.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(b => b.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public Task<BankStatementLine?> StatementLine(Guid id, CancellationToken cancellationToken) =>
        db.StatementLines.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlyList<BankStatementLine>> StatementLines(StatementLineSearch search, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var query = db.StatementLines.AsNoTracking();
        if (search.MatchStatus is { } status)
        {
            query = query.Where(l => l.MatchStatus == status);
        }

        if (search.AccountRef is { } account)
        {
            query = query.Where(l => l.AccountRef == account);
        }

        if (search.From is { } from)
        {
            query = query.Where(l => l.StatementDate >= from);
        }

        if (search.To is { } to)
        {
            query = query.Where(l => l.StatementDate <= to);
        }

        if (afterId is { } after)
        {
            query = query.Where(l => l.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(l => l.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Payment>> InBatch(Guid batchId, CancellationToken cancellationToken) =>
        await Payments().Where(p => p.PayoutBatchId == batchId).OrderBy(p => p.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> PendingSince(DateTimeOffset before, int limit, CancellationToken cancellationToken) =>
        await db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Pending && p.InitiatedAt < before).OrderBy(p => p.Id).Select(p => p.Id).Take(limit)
            .ToListAsync(cancellationToken);

    public Task<PayoutBatch?> Batch(Guid id, CancellationToken cancellationToken) => db.Batches.SingleOrDefaultAsync(b => b.Id == id, cancellationToken);

    public Task<ReconciliationException?> Exception(Guid id, CancellationToken cancellationToken) => db.Exceptions.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ReconciliationException>> Exceptions(string? status, Guid? afterId, int limit, CancellationToken cancellationToken,
        Guid? paymentId = null)
    {
        var query = db.Exceptions.AsNoTracking();
        if (paymentId is { } payment)
        {
            query = query.Where(e => e.PaymentId == payment);
        }

        if (status is not null && Enum.TryParse<ExceptionStatus>(status, ignoreCase: true, out var parsed))
        {
            query = query.Where(e => e.Status == parsed);
        }

        if (afterId is { } after)
        {
            query = query.Where(e => e.Id.CompareTo(after) > 0);
        }

        return await query.OrderBy(e => e.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public Task<ReconciliationException?> FailedPayoutException(Guid paymentId, CancellationToken cancellationToken) =>
        db.Exceptions.SingleOrDefaultAsync(e => e.PaymentId == paymentId && e.ExceptionType == ReconciliationException.PaymentFailed, cancellationToken);

    public async Task<IReadOnlyList<ReconciliationException>> OpenFailedPayoutExceptions(string businessRefType, Guid businessRefId, CancellationToken cancellationToken)
    {
        var paymentIds = db.Payments.Where(p => p.BusinessRefType == businessRefType && p.BusinessRefId == businessRefId).Select(p => (Guid?)p.Id);
        return await db.Exceptions.Where(e => e.ExceptionType == ReconciliationException.PaymentFailed && e.Status != ExceptionStatus.Resolved
                && paymentIds.Contains(e.PaymentId))
            .OrderBy(e => e.Id).ToListAsync(cancellationToken);
    }

    public void Add(Payment payment) => db.Payments.Add(payment);

    public void Add(PayoutBatch batch) => db.Batches.Add(batch);

    public void Add(ReconciliationException exception) => db.Exceptions.Add(exception);

    public void Add(BankStatementLine line) => db.StatementLines.Add(line);

    public void RecordCallback(string providerCode, string externalRef, string payloadJson, bool signatureValid, DateTimeOffset receivedAt, bool processed) =>
        db.Callbacks.Add(ProviderCallback.Create(providerCode, externalRef, payloadJson, signatureValid, receivedAt, processed));

    private IQueryable<Payment> Payments() => db.Payments.Include(p => p.History).Include(p => p.Allocations).AsSplitQuery();
}

internal sealed class PaymentCodes(PaymentsDbContext db) : IPaymentCodes
{
    public Task<bool> MethodUsable(string methodCode, Direction direction, string currency, DateOnly day, CancellationToken cancellationToken)
    {
        var wanted = direction == Direction.In ? "COLLECT" : "PAY";
        return InForce<PaymentMethods>(day).AnyAsync(m => m.MethodCode == methodCode && (m.Direction == wanted || m.Direction == "BOTH") && m.Currencies.Contains(currency),
            cancellationToken);
    }

    public Task<string?> PayoutMethod(string currency, DateOnly day, CancellationToken cancellationToken) =>
        InForce<PaymentMethods>(day).Where(m => (m.Direction == "PAY" || m.Direction == "BOTH") && m.Currencies.Contains(currency)).OrderBy(m => m.MethodCode)
            .Select(m => (string?)m.MethodCode).FirstOrDefaultAsync(cancellationToken);

    public Task<string?> ProviderFor(string methodCode, DateOnly day, CancellationToken cancellationToken) =>
        InForce<PaymentProviderAndBankRegister>(day).Where(p => p.SupportedMethods.Contains(methodCode)).OrderBy(p => p.ProviderCode)
            .Select(p => (string?)p.ProviderCode).FirstOrDefaultAsync(cancellationToken);

    public async Task<ProviderOutcome> MapStatus(string providerCode, string providerStatus, DateOnly day, CancellationToken cancellationToken)
    {
        var mapping = await InForce<PaymentStatusMappings>(day).Where(m => m.ProviderCode == providerCode && m.ProviderStatus == providerStatus)
            .Select(m => new { m.PlatformStatus, m.Final }).FirstOrDefaultAsync(cancellationToken);
        return mapping switch
        {
            { PlatformStatus: "SUCCEEDED", Final: true } => ProviderOutcome.Succeeded,
            { PlatformStatus: "FAILED", Final: true } => ProviderOutcome.Failed,
            { PlatformStatus: "PENDING" or "INITIATED" } => ProviderOutcome.Pending,
            _ => ProviderOutcome.Unknown,
        };
    }

    public async Task<decimal> MatchingTolerance(DateOnly day, CancellationToken cancellationToken) =>
        await InForce<ReconciliationMatchingRules>(day).OrderBy(r => r.Tolerance).Select(r => (decimal?)r.Tolerance).FirstOrDefaultAsync(cancellationToken) ?? 0m;

    private IQueryable<T> InForce<T>(DateOnly day) where T : StaticRecord =>
        db.Set<T>().AsNoTracking().InForce(PaymentsStaticData.Descriptors.Single(d => d.EntityType == typeof(T)).Lifecycle, day);
}

/// <summary>
/// A stand-in for a payment provider, for development and tests (provider code SIMULATOR). It accepts every payment
/// as pending, with an external reference, and the outcome arrives by callback at the tenant's
/// callback address (ADR-023); an amount ending in .13 is rejected and one ending in .99 gets no answer (an unknown outcome).
/// TODO(spec): real provider integrations are not specified (OQ-058).
/// </summary>
internal sealed class SimulatorGateway(IPaymentProviderPolicy policy) : IPaymentGateway
{
    public const string Code = "SIMULATOR";

    public bool IsStub => true;

    /// <summary>Where it isn't allowed nothing handles it, so a payment on it has an unknown outcome, never a pending one.</summary>
    public bool Handles(string providerCode) => providerCode == Code && policy.Allows(providerCode);

    /// <summary>The simulator does not use the payee's account details; a real adapter would send them to its provider, and nowhere else.</summary>
    public Task<(ProviderOutcome Outcome, string? ExternalRef, string? Reason)> Send(Payment payment, PayeeAccountDetails? payee, CancellationToken cancellationToken)
    {
        var cents = (int)((payment.Amount * 100) % 100);
        return Task.FromResult(cents switch
        {
            13 => (ProviderOutcome.Failed, (string?)null, (string?)"Declined by the simulator"),
            99 => (ProviderOutcome.Unknown, (string?)null, (string?)"No answer from the simulator"),
            _ => (ProviderOutcome.Pending, (string?)("SIM-" + payment.IdempotencyKey.GetHashCode().ToString("X8")), (string?)null),
        });
    }
}

internal sealed class PaymentsEventMapper : IDomainEventMapper
{
    public IIntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        PaymentConfirmed { Direction: Direction.In } e => new Contracts.PaymentReceived(e.PaymentId, e.PaymentRef, e.Purpose, e.Amount, e.Currency, e.ValueDate,
            e.CounterpartyPartyId, e.BusinessRefType, e.BusinessRefId, e.MethodCode, e.ProviderCode, e.Narration),
        PaymentConfirmed e => new Contracts.PaymentSucceeded(e.PaymentId, e.PaymentRef, e.Purpose, e.Amount, e.Currency, e.ValueDate, e.BusinessRefType, e.BusinessRefId),
        Domain.Payments.PaymentFailed e => new Contracts.PaymentFailed(e.PaymentId, e.PaymentRef, Upper(e.Direction), e.Purpose, e.Amount, e.Currency, e.BusinessRefType,
            e.BusinessRefId, e.Reason),
        Domain.Payments.PaymentOutcomeUnknown e => new Contracts.PaymentOutcomeUnknown(e.PaymentId, e.PaymentRef, Upper(e.Direction), e.Purpose, e.Amount, e.Currency),
        Domain.Payments.PayoutPayeeScreeningNeeded e => new BuildingBlocks.Contracts.Payouts.PayeeScreeningRequested(e.PartyId),
        Domain.Payments.PaymentInitiated e => new Contracts.PaymentInitiated(e.PaymentId, e.PaymentRef, Upper(e.Direction), e.Purpose, e.Amount, e.Currency,
            e.BusinessRefType, e.BusinessRefId),
        Domain.Payments.PaymentAllocated e => new Contracts.PaymentAllocated(e.PaymentId, e.AllocationId, e.InvoiceId, e.Amount, e.Currency),
        Domain.Payments.PaymentOverpaid e => new Contracts.PaymentOverpaid(e.PaymentId, e.PaymentRef, e.Purpose, e.Amount, e.Currency, e.CounterpartyPartyId, e.BusinessRefType,
            e.BusinessRefId), // BIL-006 (OQ-233 slice 2)
        Domain.Payments.PaymentBatched e => new Contracts.PaymentBatched(e.PaymentId, e.BatchId, e.Purpose, e.Currency, e.BusinessRefType, e.BusinessRefId),
        Domain.Payments.PaymentReversed e => new Contracts.PaymentReversed(e.PaymentId, e.PaymentRef, Upper(e.Direction), e.Purpose, e.Amount, e.Currency, e.ReversedOn,
            e.Allocations.Select(a => new Contracts.ReversedAllocation(a.AllocationId, a.InvoiceId, a.Amount)).ToList(), e.Reason),
        Domain.Payments.PayoutReleased e => new Contracts.PayoutReleased(e.BatchId, e.BatchRef, e.Purpose, e.PaymentCount, e.TotalAmount, e.Currency),
        Domain.Payments.ReconciliationExceptionRaised e => new Contracts.ReconciliationExceptionRaised(e.ExceptionId, e.ExceptionType, e.PaymentId, e.StatementLineId, e.Amount),
        PayoutBatchBuilt e => new BuildingBlocks.Contracts.Approvals.ApprovalRequested(Contracts.PaymentApprovals.PayoutBusinessRefType, e.BatchId,
            Contracts.PaymentApprovals.PayoutApprovalType, e.BuiltBy, e.TotalAmount, e.Currency, $"Release payout batch {e.BatchRef}", e.SubjectHash),
        Domain.Payments.UnknownPaymentResolutionRequested e => new BuildingBlocks.Contracts.Approvals.ApprovalRequested(Contracts.PaymentApprovals.PaymentBusinessRefType,
            e.PaymentId, Contracts.PaymentApprovals.UnknownResolutionApprovalType, e.RequestedBy, e.Amount, e.Currency,
            $"Resolve unknown payment {e.PaymentRef} as succeeded: {e.Evidence}", e.SubjectHash),
        // PAY-006: a payment's reversal waits for a second person's PAYMENT_REVERSAL approval.
        Domain.Payments.PaymentReversalRequested e => new BuildingBlocks.Contracts.Approvals.ApprovalRequested(Contracts.PaymentApprovals.PaymentBusinessRefType,
            e.PaymentId, Contracts.PaymentApprovals.ReversalApprovalType, e.RequestedBy, e.Amount, e.Currency,
            $"Reverse payment {e.PaymentRef}: {e.Reason}", e.SubjectHash),
        _ => null,
    };

    private static string Upper(Direction direction) => direction.ToString().ToUpperInvariant();
}

internal sealed class CallbackEndpoints(PaymentsDbContext db) : BuildingBlocks.Infrastructure.ProviderCallbacks.CallbackEndpointStore(db), ICallbackEndpoints;

/// <summary>The key-hash lookup across tenants, through payment.resolve_callback_endpoint (V0033), on the Payments role.</summary>
internal sealed class CallbackEndpointResolver([FromKeyedServices(PaymentsDbContext.SchemaName)] Npgsql.NpgsqlDataSource dataSource, BuildingBlocks.Application.Context.IClock clock) : ICallbackEndpointResolver
{
    public Task<(Guid TenantId, Guid EndpointId)?> Resolve(string keyHash, CancellationToken cancellationToken) =>
        BuildingBlocks.Infrastructure.ProviderCallbacks.CallbackEndpointLookup.Resolve(dataSource, PaymentsDbContext.SchemaName, keyHash, clock.UtcNow, cancellationToken);
}
