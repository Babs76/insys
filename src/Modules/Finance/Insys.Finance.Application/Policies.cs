/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Finance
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
using Insys.Billing.Contracts;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.ClaimsFramework.Contracts;
using Insys.Finance.Contracts;
using Insys.Finance.Domain.Ledger;
using Insys.Payments.Contracts;
using Insys.Workflow.Contracts;

namespace Insys.Finance.Application;

/// <summary>
/// Finance's PostBusinessEvent policies (domain-model.json: finance consumes). Each consumed event is posted as a
/// transaction type (<see cref="TransactionTypes"/>); the posting rule in force on the accounting date decides the
/// accounts. The source event's ID is the journal's source event (FIN-001), and the inbox makes it one journal per
/// event (DBA-007). Unknown payment outcomes are never posted: Payments raises no received or succeeded event for
/// them (PAY-005).
/// </summary>
public sealed class PostingPolicies(EventPoster poster, IBusinessDate businessDate) :
    IIntegrationEventHandler<InvoiceIssued>,
    IIntegrationEventHandler<CreditNoteIssued>,
    IIntegrationEventHandler<PaymentReceived>,
    IIntegrationEventHandler<PaymentSucceeded>,
    IIntegrationEventHandler<PaymentReversed>,
    IIntegrationEventHandler<ClaimReserveChanged>,
    IIntegrationEventHandler<ClaimPaymentCompleted>,
    IIntegrationEventHandler<Health.Contracts.MedicalClaimSettled>,
    IIntegrationEventHandler<Health.Contracts.MedicalClaimReversed>,
    IIntegrationEventHandler<Health.Contracts.ProviderRecoveryRaised>,
    IIntegrationEventHandler<Health.Contracts.ProviderRecoveryOffsetTaken>,
    IIntegrationEventHandler<Health.Contracts.ProviderRecoveryRepaid>,
    IIntegrationEventHandler<Health.Contracts.ProviderRecoveryWrittenOff>,
    IIntegrationEventHandler<Health.Contracts.ProviderRecoveryReversed>,
    IIntegrationEventHandler<Health.Contracts.ProviderRecoverySettled>,
    IIntegrationEventHandler<ClaimRecoveryRecorded>,
    IIntegrationEventHandler<Distribution.Contracts.CommissionAccrued>,
    IIntegrationEventHandler<Distribution.Contracts.CommissionClawedBack>,
    IIntegrationEventHandler<Reinsurance.Contracts.CessionCalculated>,
    IIntegrationEventHandler<Reinsurance.Contracts.RecoveryBilled>,
    IIntegrationEventHandler<Reinsurance.Contracts.RecoverySettled>
{
    /// <summary>
    /// Premium ceded by a cession, or the increase on a recalculation (process "General quote to cash": PostBusinessEvent for
    /// cession). TODO(spec): a recalculation that cedes less needs a return of ceded premium, which has no transaction type (OQ-063).
    /// </summary>
    public Task Handle(Reinsurance.Contracts.CessionCalculated e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        e.PremiumChange <= 0
            ? Task.CompletedTask
            : Post(envelope, e.SourceDomain, TransactionTypes.PremiumCeded, businessDate.DateOf(envelope.OccurredAt), e.PremiumChange, e.Currency, "CESSION",
                e.CessionId, new() { ["domain"] = e.SourceDomain, ["treaty"] = e.TreatyCode, ["rule"] = e.RuleCode }, cancellationToken);

    /// <summary>A recovery billed to the reinsurer is recoverable (REI-003).</summary>
    public Task Handle(Reinsurance.Contracts.RecoveryBilled e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Post(envelope, e.SourceDomain, TransactionTypes.ReinsuranceRecoverable, e.BilledOn, e.Amount, e.Currency, "RI_RECOVERY", e.RecoveryId,
            new() { ["domain"] = e.SourceDomain, ["treaty"] = e.TreatyCode }, cancellationToken);

    /// <summary>What the reinsurer paid on a recovery (REI-003).</summary>
    public Task Handle(Reinsurance.Contracts.RecoverySettled e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        e.Amount <= 0
            ? Task.CompletedTask
            : Post(envelope, e.SourceDomain, TransactionTypes.ReinsuranceRecovered, e.SettledOn, e.Amount, e.Currency, "RI_RECOVERY", e.RecoveryId,
                new() { ["domain"] = e.SourceDomain, ["treaty"] = e.TreatyCode }, cancellationToken);

    /// <summary>The invoice's total is due; the tax it includes moves from premium income to the tax code's account (OQ-058). An invoice with no tax posts as it always has.</summary>
    public async Task Handle(InvoiceIssued e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        // A Health recovery and, likewise, a commission clawback (OQ-062, Ade 24 November 2026) are debts owed back, not premium due.
        // TODO(spec): whether a clawback invoice posts to a commission receivable instead (put to Ade, 24 November 2026).
        if (e.SourceDomain == Health.Contracts.HealthReferences.RecoverySourceDomain || e.SourceDomain == Distribution.Contracts.DistributionReferences.ClawbackSourceDomain)
        {
            return;
        }

        await Post(envelope, e.SourceDomain, TransactionTypes.PremiumDue, e.IssueDate, e.TotalAmount, e.Currency, "INVOICE", e.InvoiceId,
            new() { ["domain"] = e.SourceDomain, ["product_version"] = e.ProductVersionRef }, cancellationToken);
        if (e.TaxAmount > 0)
        {
            await Post(envelope, e.SourceDomain, TransactionTypes.PremiumTax, e.IssueDate, e.TaxAmount, e.Currency, "INVOICE", e.InvoiceId,
                new() { ["domain"] = e.SourceDomain, ["tax_code"] = e.TaxCode }, cancellationToken);
        }
    }

    public async Task Handle(CreditNoteIssued e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        await Post(envelope, e.SourceDomain, TransactionTypes.PremiumCredited, e.IssueDate, e.TotalAmount, e.Currency, "INVOICE", e.CreditNoteId,
            new() { ["domain"] = e.SourceDomain, ["reason"] = e.ReasonCode }, cancellationToken);
        if (e.TaxAmount > 0)
        {
            await Post(envelope, e.SourceDomain, TransactionTypes.PremiumTaxCredited, e.IssueDate, e.TaxAmount, e.Currency, "INVOICE", e.CreditNoteId,
                new() { ["domain"] = e.SourceDomain, ["tax_code"] = e.TaxCode }, cancellationToken);
        }
    }

    public Task Handle(PaymentReceived e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Post(envelope, "SHARED", TransactionTypes.PaymentReceived, e.ValueDate, e.Amount, e.Currency, "PAYMENT", e.PaymentId,
            new() { ["purpose"] = e.Purpose }, cancellationToken);

    /// <summary>
    /// Outbound payments are posted by their purpose's owner (claims payments by ClaimPaymentCompleted); refunds, commission
    /// and case redress (OQ-104) are posted here. A tenant with no posting rule for the type parks the posting (ADR-022).
    /// </summary>
    public Task Handle(PaymentSucceeded e, EventEnvelope envelope, CancellationToken cancellationToken) => e.Purpose switch
    {
        PaymentPurposes.Refund => Post(envelope, "SHARED", TransactionTypes.RefundPaid, e.ValueDate, e.Amount, e.Currency, "PAYMENT", e.PaymentId,
            new() { ["purpose"] = e.Purpose }, cancellationToken),
        PaymentPurposes.Commission => Post(envelope, "SHARED", TransactionTypes.CommissionPaid, e.ValueDate, e.Amount, e.Currency, "PAYMENT", e.PaymentId,
            new() { ["purpose"] = e.Purpose }, cancellationToken),
        PaymentPurposes.CaseRedress => Post(envelope, "SHARED", TransactionTypes.RedressPaid, e.ValueDate, e.Amount, e.Currency, "PAYMENT", e.PaymentId,
            new() { ["purpose"] = e.Purpose }, cancellationToken),
        _ => Task.CompletedTask,
    };

    /// <summary>Commission accrued on an invoice (process "General quote to cash": PostBusinessEvent for commission).</summary>
    /// <summary>
    /// A paid Health claim was reversed, the money still with the payee. CLAIM_PAID credited the bank, so reversing that journal
    /// would show cash that never arrived: this posts its own rule instead, debiting an overpayment receivable and crediting the
    /// claims account CLAIM_PAID debited. <c>recover_from</c> lets a rule tell a provider's overpayment from a member's. With no
    /// rule or no open period it waits as a posting exception, as any posting does.
    /// </summary>
    public Task Handle(Health.Contracts.MedicalClaimReversed e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        e.Amount <= 0
            ? Task.CompletedTask
            : Post(envelope, Health.Contracts.HealthReferences.SourceDomain, TransactionTypes.ClaimPaidReversed, businessDate.DateOf(envelope.OccurredAt), e.Amount, e.Currency,
                "MEDICAL_CLAIM", e.ClaimId, new()
                {
                    ["domain"] = Health.Contracts.HealthReferences.SourceDomain, ["reserve_type"] = "HEALTH", ["recover_from"] = e.ProviderId is null ? "MEMBER" : "PROVIDER",
                }, cancellationToken);

    /// <summary>Wave 5a §4.7. A reversal's overpayment was already posted by CLAIM_PAID_REVERSED, so only a credit note's or finding's posts here.</summary>
    public Task Handle(Health.Contracts.ProviderRecoveryRaised e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        e.Source == "REVERSAL" ? Task.CompletedTask : Recovery(envelope, TransactionTypes.ProviderRecoveryRaised, e.RaisedOn, e.Amount, e.Currency, e.RecoveryId, e.DebtorKind, cancellationToken);

    public Task Handle(Health.Contracts.ProviderRecoveryOffsetTaken e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Recovery(envelope, TransactionTypes.ProviderRecoveryOffset, e.TakenOn, e.Amount, e.Currency, e.RecoveryId, "PROVIDER", cancellationToken);

    public Task Handle(Health.Contracts.ProviderRecoveryRepaid e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Recovery(envelope, TransactionTypes.ProviderRecoveryRepaid, e.RepaidOn, e.Amount, e.Currency, e.RecoveryId, "PROVIDER", cancellationToken);

    public Task Handle(Health.Contracts.ProviderRecoveryWrittenOff e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Recovery(envelope, TransactionTypes.ProviderRecoveryWrittenOff, e.WrittenOffOn, e.Amount, e.Currency, e.RecoveryId, e.ProviderId is null ? "MEMBER" : "PROVIDER", cancellationToken);

    public Task Handle(Health.Contracts.ProviderRecoveryReversed e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Recovery(envelope, TransactionTypes.ProviderRecoveryReversed, e.ReversedOn, e.Amount, e.Currency, e.RecoveryId, e.ProviderId is null ? "MEMBER" : "PROVIDER", cancellationToken);

    public Task Handle(Health.Contracts.ProviderRecoverySettled e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Recovery(envelope, TransactionTypes.ProviderRecoverySettled, e.SettledOn, e.Amount, e.Currency, e.RecoveryId, "PROVIDER", cancellationToken);

    private Task Recovery(EventEnvelope envelope, string type, DateOnly on, decimal amount, string currency, Guid recoveryId, string from, CancellationToken cancellationToken) =>
        amount <= 0
            ? Task.CompletedTask
            : Post(envelope, Health.Contracts.HealthReferences.SourceDomain, type, on, amount, currency, "HEALTH_RECOVERY", recoveryId,
                new() { ["domain"] = Health.Contracts.HealthReferences.SourceDomain, ["recover_from"] = from }, cancellationToken);

    public Task Handle(Distribution.Contracts.CommissionAccrued e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Post(envelope, e.SourceDomain, TransactionTypes.CommissionAccrued, e.AccruedOn, e.Amount, e.Currency, "COMMISSION", e.EntitlementId,
            new() { ["domain"] = e.SourceDomain, ["intermediary"] = e.IntermediaryCode, ["plan"] = e.PlanCode }, cancellationToken);

    /// <summary>A clawback reverses the commission it references (process "Missed premium to lapse": PostBusinessEvent, clawback).</summary>
    public Task Handle(Distribution.Contracts.CommissionClawedBack e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Post(envelope, e.SourceDomain, TransactionTypes.CommissionClawedBack, e.ClawedBackOn, e.Amount, e.Currency, "COMMISSION", e.EntitlementId,
            new() { ["domain"] = e.SourceDomain, ["intermediary"] = e.IntermediaryCode, ["reason"] = e.Reason }, cancellationToken);

    public Task Handle(PaymentReversed e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Post(envelope, "SHARED", TransactionTypes.PaymentReversed, e.ReversedOn, e.Amount, e.Currency, "PAYMENT", e.PaymentId,
            new() { ["purpose"] = e.Purpose, ["direction"] = e.Direction }, cancellationToken);

    public Task Handle(ClaimReserveChanged e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        e.Change == 0
            ? Task.CompletedTask
            : Post(envelope, e.Domain, e.Change > 0 ? TransactionTypes.ClaimReserveIncrease : TransactionTypes.ClaimReserveDecrease, e.MovementDate, Math.Abs(e.Change),
                e.Currency, "CLAIM_MOVEMENT", e.MovementId, new() { ["domain"] = e.Domain, ["reserve_type"] = e.ReserveType }, cancellationToken);

    /// <summary>
    /// The claim paid (OQ-137): CLAIM_PAID at the gross. A payment made less the policy's arrears also posts the deduction as a
    /// non-cash premium receipt (PREMIUM_OFFSET) that clears the premium receivable, so the bank side nets to what was paid.
    /// </summary>
    public async Task Handle(ClaimPaymentCompleted e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        await Post(envelope, e.Domain, TransactionTypes.ClaimPaid, e.PaidOn, e.Amount + e.PremiumOffset, e.Currency, "CLAIM_MOVEMENT", e.MovementId,
            new() { ["domain"] = e.Domain, ["reserve_type"] = e.ReserveType, ["premium_offset"] = e.PremiumOffset }, cancellationToken);
        if (e.PremiumOffset > 0)
        {
            await Post(envelope, e.Domain, TransactionTypes.PremiumOffset, e.PaidOn, e.PremiumOffset, e.Currency, "CLAIM_MOVEMENT", e.MovementId,
                new() { ["domain"] = e.Domain, ["claim"] = e.ClaimNumber }, cancellationToken);
        }
    }

    /// <summary>A Health claim paid by a provider payment run (process "Health care to provider payment": PostBusinessEvent, claims paid).</summary>
    public Task Handle(Health.Contracts.MedicalClaimSettled e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        e.Amount <= 0
            ? Task.CompletedTask
            : Post(envelope, Health.Contracts.HealthReferences.SourceDomain, TransactionTypes.ClaimPaid, e.PaidOn, e.Amount, e.Currency, "MEDICAL_CLAIM", e.ClaimId,
                new() { ["domain"] = Health.Contracts.HealthReferences.SourceDomain, ["reserve_type"] = "HEALTH" }, cancellationToken);

    public Task Handle(ClaimRecoveryRecorded e, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Post(envelope, e.Domain, TransactionTypes.ClaimRecovery, e.MovementDate, e.Amount, e.Currency, "CLAIM_MOVEMENT", e.MovementId,
            new() { ["domain"] = e.Domain, ["reserve_type"] = e.ReserveType }, cancellationToken);

    private Task Post(EventEnvelope envelope, string sourceDomain, string transactionType, DateOnly accountingDate, decimal amount, string currency,
        string businessRefType, Guid businessRefId, Dictionary<string, object?> variables, CancellationToken cancellationToken)
    {
        variables["currency"] = currency;
        variables["source_domain"] = sourceDomain;
        return poster.Post(new BusinessEvent(envelope.EventId, sourceDomain.Length <= 10 ? sourceDomain : sourceDomain[..10], transactionType, accountingDate,
            businessDate.DateOf(envelope.OccurredAt), amount, currency, businessRefType, businessRefId, variables), envelope.EventType, cancellationToken);
    }
}

/// <summary>Workflow's decision on reopening a soft-closed period (ADR-009).</summary>
public sealed class PeriodReopenPolicy(IAccountingPeriods periods) : IIntegrationEventHandler<ApprovalGranted>, IIntegrationEventHandler<ApprovalRejected>
{
    /// <summary>
    /// The reopen request's approval was granted: the period is open again. A period already reopened, with no request
    /// waiting, is a redelivery; one that will not take the approval (it changed after the request: no request waits while
    /// it stays closed, say, or the requester as checker) parks the delivery (APPROVAL_NOT_APPLIED, ADR-022, D-5), never
    /// only logged.
    /// </summary>
    public async Task Handle(ApprovalGranted granted, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (granted.BusinessRefType != FinanceApprovals.PeriodBusinessRefType || await periods.Get(granted.BusinessRefId, cancellationToken) is not { } period
            || period.ReopenApplied)
        {
            return;
        }

        if (period.DecideReopen(true, granted.CheckerId).IsFailure)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.ApprovalNotApplied, $"{granted.ApprovalType}:{granted.ApprovalId}");
        }
    }

    /// <summary>
    /// The reopen request's approval ended without being granted, whether rejected, expired or withdrawn: the request is
    /// cleared. A period that will not take the ending (the requester as checker) parks the delivery (ADR-022, D-5).
    /// </summary>
    public async Task Handle(ApprovalRejected rejected, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (rejected.BusinessRefType == FinanceApprovals.PeriodBusinessRefType && await periods.Get(rejected.BusinessRefId, cancellationToken) is { } period
            && period.DecideReopen(false, rejected.CheckerId).IsFailure)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.ApprovalEndingNotApplied, $"{rejected.ApprovalType}:{rejected.ApprovalId}");
        }
    }
}

/// <summary>
/// REI-023 (OQ-231 slice 4): a reinsurance technical account closed into its debit or credit note posts, through the posting rule in force on the note's
/// date, what no earlier event posted: deposit, adjustment and reinstatement premium and recoveries returned, each as its own transaction type; ceded
/// premium and recoveries were posted when ceded and billed (PREMIUM_CEDED, RI_RECOVERABLE), so they are not posted again. A tenant with no rule for a
/// type keeps the posting as a posting exception (FIN-007), as any posting. The inbox makes it once per note. A reversed account's journals are reversed
/// on the reversal's date (FIN-003); a reversal that finds none to reverse, or no open period, parks until it can (ADR-022).
/// TODO(spec): the amounts post at the account's totals in the note's currency, one journal per type; a recovery recovered again after its return posts
/// as a recoverable (OQ-249 item 11).
/// </summary>
public sealed class ReinsuranceAccountPostings(EventPoster poster, IJournalRepository journals, IAccountingPeriods periods, IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<Reinsurance.Contracts.TechnicalAccountClosed>,
    IIntegrationEventHandler<Reinsurance.Contracts.TechnicalAccountReversed>
{
    public const string BusinessRefType = "RI_ACCOUNT";

    public async Task Handle(Reinsurance.Contracts.TechnicalAccountClosed e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        foreach (var (type, amount) in Postings(e.Totals))
        {
            var variables = new Dictionary<string, object?>
            {
                ["treaty"] = e.TreatyCode, ["reinsurer"] = e.Reinsurer, ["note_kind"] = e.NoteKind, ["currency"] = e.Currency, ["source_domain"] = "SHARED",
            };
            await poster.Post(new BusinessEvent(envelope.EventId, "SHARED", type, e.NoteDate, businessDate.DateOf(envelope.OccurredAt), amount, e.Currency, BusinessRefType,
                e.AccountId, variables), envelope.EventType, cancellationToken);
        }
    }

    public async Task Handle(Reinsurance.Contracts.TechnicalAccountReversed e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var expected = Postings(e.Totals).Count;
        if (expected == 0)
        {
            return;
        }

        var posted = (await journals.ForBusinessRef(BusinessRefType, e.AccountId, cancellationToken)).Where(j => j.ReversesJournalId is null).ToList();
        var item = $"{BusinessRefType}:{e.NoteNumber}";
        if (posted.Count < expected || await periods.Covering(e.ReversedOn, cancellationToken) is not { } period)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.PostingNotReversible, item);
        }

        foreach (var journal in posted)
        {
            var reversal = Journal.ReverseJournal(Guid.CreateVersion7(), journal, await journals.IsReversed(journal.Id, cancellationToken), envelope.EventId, e.ReversedOn,
                period, clock.UtcNow);
            if (reversal.IsFailure)
            {
                if (reversal.Error.Code == FinanceErrorCodes.AlreadyReversed)
                {
                    continue;
                }

                throw new PrerequisiteMissingException(PrerequisiteCodes.PostingNotReversible, item);
            }

            journals.Add(reversal.Value);
        }
    }

    /// <summary>The transaction types a note posts and their amounts: each total not posted before, when it isn't 0.</summary>
    public static IReadOnlyList<(string Type, decimal Amount)> Postings(Reinsurance.Contracts.TechnicalAccountTotals t)
    {
        var postings = new List<(string, decimal)>();
        void Add(string type, decimal amount)
        {
            if (amount > 0)
            {
                postings.Add((type, amount));
            }
        }

        Add(TransactionTypes.ReinsuranceDepositPremium, t.DepositPremium);
        Add(TransactionTypes.ReinsuranceAdjustmentPremium, t.AdjustmentPremium);
        Add(TransactionTypes.ReinsuranceAdjustmentCredited, -t.AdjustmentPremium);
        Add(TransactionTypes.ReinsuranceReinstatementPremium, t.ReinstatementPremium);
        Add(TransactionTypes.ReinsuranceRecoveryReturned, t.RecoveriesReturned);
        Add(TransactionTypes.ReinsuranceRecoverable, -t.RecoveriesReturned);
        return postings;
    }
}
