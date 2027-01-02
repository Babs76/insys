/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing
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
using Insys.Billing.Domain.Billing;
using Microsoft.Extensions.Logging;
using Insys.BuildingBlocks.Application;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Party.Contracts;
using Insys.Payments.Contracts;
using Insys.Workflow.Contracts;

namespace Insys.Billing.Application;

/// <summary>Billing's records, and the numbers of the fiscal documents it issues (X5), taken in the same transaction.</summary>
public interface IBillingRepository : IDocumentNumbers
{
    Task<BillingAccount?> Account(Guid id, CancellationToken cancellationToken);

    Task<Invoice?> Invoice(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Invoice>> Invoices(Guid accountId, CancellationToken cancellationToken);

    /// <summary>A policy's invoices from a source domain, oldest due first.</summary>
    Task<IReadOnlyList<Invoice>> PolicyInvoices(string sourceDomain, Guid policyRef, CancellationToken cancellationToken);

    Task<RefundRequest?> Refund(Guid id, CancellationToken cancellationToken);

    /// <summary>DE-010: the invoice a credit note request belongs to, with its requests.</summary>
    Task<Invoice?> InvoiceOfCreditNoteRequest(Guid requestId, CancellationToken cancellationToken);

    /// <summary>BR-054: accounts with a schedule in the caller's scope, by payer, policy and status, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<BillingAccount>> Accounts(Guid? payerPartyId, Guid? policyRef, AccountStatus? status, Guid? afterId, int limit, CancellationToken cancellationToken);

    /// <summary>BR-055: refunds of accounts wholly in the caller's scope, by account and status, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<RefundRequest>> Refunds(Guid? accountId, RefundStatus? status, Guid? afterId, int limit, CancellationToken cancellationToken);

    /// <summary>The account billing a domain's policy, through its premium schedule.</summary>
    Task<BillingAccount?> AccountForPolicy(string sourceDomain, Guid policyRef, CancellationToken cancellationToken);

    /// <summary>A payer's open account in a currency, the oldest first (a scheme sponsor's account for employer contributions).</summary>
    Task<BillingAccount?> OpenAccountOf(Guid payerPartyId, string currency, CancellationToken cancellationToken);

    /// <summary>Accounts with instalments due on or before the day that are not invoiced yet.</summary>
    Task<IReadOnlyList<Guid>> AccountsWithDueInstalments(DateOnly day, int limit, CancellationToken cancellationToken);

    /// <summary>Accounts with an issued, part-paid or overdue invoice due before the day, or in arrears.</summary>
    Task<IReadOnlyList<Guid>> AccountsToAge(DateOnly day, int limit, CancellationToken cancellationToken);

    /// <summary>Accounts with an open arrears case, with their schedules and arrears (for the dashboard, GAP-046).</summary>
    Task<IReadOnlyList<BillingAccount>> InArrears(CancellationToken cancellationToken);

    void Add(BillingAccount account);

    /// <summary>
    /// BIL-006 (OQ-247 item 4, option B): the account payer's open credits in its currency, oldest first, across their accounts, with their accounts, for the credit an
    /// invoice takes when it is issued; null when they hold none. Tracked, so the movements are written with the invoice.
    /// </summary>
    Task<CreditAtIssue?> CreditAtIssue(BillingAccount account, DateOnly today, CancellationToken cancellationToken);

    void Add(Invoice invoice);

    /// <summary>Which of these source references an outstanding premium already has.</summary>
    Task<IReadOnlyList<string>> InvoiceSourceReferencesKnown(IReadOnlyCollection<string> references, CancellationToken cancellationToken);

    void Add(RefundRequest refund);
}

/// <summary>The Billing module's static data in force.</summary>
public interface IBillingCodes
{
    /// <summary>The tax the product's invoices carry on the day; null when it carries none (OQ-156).</summary>
    Task<InvoiceTax?> InvoiceTax(string productCode, DateOnly day, CancellationToken cancellationToken);

    Task<BillingFrequency?> Frequency(string code, DateOnly day, CancellationToken cancellationToken);

    Task<bool> CollectionMethodExists(string code, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The payment method of a collection method (billing.ref_collection_methods), for Payments to collect with.</summary>
    Task<string?> PaymentMethodOf(string collectionMethod, DateOnly day, CancellationToken cancellationToken);

    Task<IReadOnlyList<AgeingBucket>> AgeingBuckets(DateOnly day, CancellationToken cancellationToken);

    Task<AdjustmentReason?> AdjustmentReason(string code, DateOnly day, CancellationToken cancellationToken);

    /// <summary>
    /// BIL-006 (OQ-233 slice 2): whether the tenant's credit setting in force (billing.cfg_credit_settings) allocates payers' credit to their oldest amounts
    /// due automatically; false without one, so credit is then allocated only on request.
    /// </summary>
    Task<bool> AutoAllocateCredit(DateOnly day, CancellationToken cancellationToken);
}

public sealed record InstalmentView(Guid Id, DateOnly DueDate, decimal Amount, InstalmentStatus Status, Guid? InvoiceId);

public sealed record ScheduleView(Guid Id, [property: OneOf("LIFE", "GENERAL", "HEALTH")] string SourceDomain, Guid PolicyRef, string ProductVersionRef,
    [property: CodeList(BillingCodeLists.Frequencies, "code")] string Frequency, DateOnly StartDate, DateOnly? EndDate, decimal InstalmentAmount, string Currency,
    IReadOnlyList<InstalmentView> Instalments);

/// <param name="NextAction">The ageing bucket's action (billing.cfg_arrears_ageing_buckets.action), for the arrears case's next step.</param>
/// <param name="Currency">The account's currency, which the amount overdue is in (BR-056).</param>
public sealed record ArrearsView([property: CodeList(BillingCodeLists.AgeingBuckets, "bucket_code")] string BucketCode, int DaysOverdue, decimal AmountOverdue,
    [property: KnownValues("None", "Reminder", "Final notice", "Lapse", "Cancel")] string NextAction, [property: OneOf("OPEN", "CLEARED")] string Status, string Currency);

/// <summary>The tables Billing's code fields come from (BR-056).</summary>
public static class BillingCodeLists
{
    public const string Frequencies = "billing.ref_billing_frequencies";
    public const string CollectionMethods = "billing.ref_collection_methods";
    public const string AdjustmentReasons = "billing.ref_adjustment_and_reversal_reason_codes";
    public const string AgeingBuckets = "billing.cfg_arrears_ageing_buckets";
}

/// <summary>One of an account's refunds (BR-055).</summary>
public sealed record AccountRefundView(Guid Id, decimal Amount, string Currency, RefundStatus Status);

/// <param name="PartlyInScope">
/// True when the account also bills policies outside the caller's scope (F103, OQ-081): only the schedules in scope are
/// shown, and the account-level arrears are left out, so no other branch's or product's figures show through it.
/// </param>
/// <param name="Refunds">The account's refunds (BR-055), on the read by ID, when the caller covers the whole account; null otherwise.</param>
public sealed record AccountView(Guid Id, string AccountNumber, Guid PayerPartyId, string Currency, [property: CodeList(BillingCodeLists.CollectionMethods, "method_code")] string CollectionMethod,
    AccountStatus Status, IReadOnlyList<ScheduleView> Schedules, IReadOnlyList<ArrearsView> Arrears, long RowVersion, bool PartlyInScope,
    IReadOnlyList<AccountRefundView>? Refunds = null)
{
    public static AccountView From(BillingAccount a, AccessScope scope)
    {
        var whole = AccountScopes.Whole(a, scope);
        return new(a.Id, a.AccountNumber, a.PayerPartyId, a.Currency, a.CollectionMethod, a.Status,
        a.Schedules.Where(s => whole || scope.Allows(s.ProductCode, s.OrgNodeCode)).Select(s => new ScheduleView(s.Id, s.SourceDomain, s.PolicyRef, s.ProductVersionRef, s.Frequency, s.StartDate, s.EndDate, s.InstalmentAmount,
            s.Currency, s.Instalments.OrderBy(i => i.DueDate).Select(i => new InstalmentView(i.Id, i.DueDate, i.Amount, i.Status, i.InvoiceId)).ToList())).ToList(),
        whole ? a.Arrears.Select(r => new ArrearsView(r.BucketCode, r.DaysOverdue, r.AmountOverdue, r.NextAction, r.Status, a.Currency)).ToList() : [], a.RowVersion, !whole);
    }
}

/// <summary>
/// An account shared by policies of several products or branches (F103, OQ-081): a caller covering only part of it sees
/// only that part, and may not run what works on the whole account (ageing, closing, issuing, refunds, new schedules).
/// </summary>
/// <summary>
/// The Billing dashboard figure OPEN_ARREARS (GAP-046): the open arrears cases and their amount overdue per currency, of
/// the accounts wholly in the caller's scope. A partly-scoped account is left out, so no other branch's or product's
/// figures show through it (OQ-081).
/// </summary>
public sealed record BillingSummaryQuery : IQuery<DashboardSummary>;

/// <summary>The Billing dashboard figure codes (docs/specs/addenda/dashboard-figures.md).</summary>
public static class BillingFigures
{
    public const string OpenArrears = "OPEN_ARREARS";
}

internal sealed class BillingSummaryHandler(IBillingRepository billing, IExecutionContext execution, IClock clock) : IQueryHandler<BillingSummaryQuery, DashboardSummary>
{
    public const string OpenArrears = BillingFigures.OpenArrears;

    public async Task<Result<DashboardSummary>> Handle(BillingSummaryQuery query, CancellationToken cancellationToken)
    {
        var open = (await billing.InArrears(cancellationToken)).Where(a => AccountScopes.Whole(a, execution.CurrentScope))
            .SelectMany(a => a.Arrears.Where(c => c.Status == "OPEN")).ToList();
        var amounts = open.GroupBy(c => c.Currency).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new MoneyAmount(g.Key, g.Sum(c => c.AmountOverdue))).ToList();
        return new DashboardSummary(clock.UtcNow, [new DashboardFigure(OpenArrears, Count: open.Count, Amounts: amounts)]);
    }
}

internal static class AccountScopes
{
    public static bool Whole(BillingAccount account, AccessScope scope) =>
        scope.IsUnrestricted || account.Schedules.All(s => scope.Allows(s.ProductCode, s.OrgNodeCode));

    public static Result RequireWhole(BillingAccount account, IExecutionContext execution) =>
        Whole(account, execution.CurrentScope)
            ? Result.Success()
            : Error.Forbidden(ErrorCodes.OutOfScope, "The account also bills policies outside your scope, so this account-wide operation is refused.");
}

public sealed record InvoiceLineView(int LineNo, [property: OneOf("PREMIUM", "CREDIT")] string ChargeType, string Description, decimal Amount);

/// <param name="CreditNoteRequests">DE-010: credit notes asked for with a reason that requires approval, pending or decided, oldest first.</param>
/// <param name="Status">PendingFiscalisation (INT-009): issued and numbered, not final until the tax authority validates it, and not collected or posted before.</param>
/// <param name="FiscalConnectorCode">INT-009: the connector the document was sent to for fiscalisation; null when its type isn't fiscalised.</param>
/// <param name="FiscalReference">INT-009: the tax authority's reference, printed on the document, once it validated it.</param>
/// <param name="FiscalisedAt">INT-009: when the tax authority validated it.</param>
public sealed record InvoiceView(Guid Id, string InvoiceNumber, [property: OneOf("Invoice", "CreditNote")] string DocumentType, Guid BillingAccountId,
    [property: OneOf("LIFE", "GENERAL", "HEALTH")] string SourceDomain, Guid PolicyRef, string ProductVersionRef,
    DateOnly IssueDate, DateOnly DueDate, string Currency, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, decimal AllocatedAmount, decimal Credited,
    decimal Outstanding, InvoiceStatus Status, Guid? ReversesInvoiceId, IReadOnlyList<InvoiceLineView> Lines, IReadOnlyList<CreditNoteRequestView>? CreditNoteRequests = null,
    [property: KnownValues(Integration.Contracts.FiscalConnectors.Stub)] string? FiscalConnectorCode = null, string? FiscalReference = null, DateTimeOffset? FiscalisedAt = null)
{
    public static InvoiceView From(Invoice i) => new(i.Id, i.InvoiceNumber, i.DocumentType.ToString(), i.BillingAccountId, i.SourceDomain, i.PolicyRef,
        i.ProductVersionRef, i.IssueDate, i.DueDate, i.Currency, i.NetAmount, i.TaxAmount, i.TotalAmount, i.AllocatedAmount, i.Credited, i.Outstanding,
        i.Status, i.ReversesInvoiceId, i.Lines.OrderBy(l => l.LineNo).Select(l => new InvoiceLineView(l.LineNo, l.ChargeType, l.Description, l.Amount)).ToList(),
        i.CreditNoteRequests.OrderBy(r => r.RequestedAt).ThenBy(r => r.Id).Select(CreditNoteRequestView.From).ToList(), i.FiscalConnectorCode, i.FiscalReference, i.FiscalisedAt);
}

/// <summary>
/// DE-010 (OQ-058, Ade, 24 November 2026): a credit note asked for with a reason that requires approval. Pending, it waits for its CREDIT_NOTE
/// approval; Issued, its credit note is <paramref name="CreditNoteId"/> for <paramref name="CreditedAmount"/> (what the invoice still asked for, at
/// most the amount asked); Lapsed, nothing was outstanding when it was approved, so nothing was credited; Rejected, the approval ended without
/// being granted (<paramref name="Ending"/>: REJECTED, EXPIRED or WITHDRAWN).
/// </summary>
public sealed record CreditNoteRequestView(Guid Id, Guid InvoiceId, decimal Amount, string Currency, [property: CodeList(BillingCodeLists.AdjustmentReasons, "code")] string ReasonCode,
    CreditNoteRequestStatus Status, Guid RequestedBy, DateTimeOffset RequestedAt, Guid? DecidedBy, Guid? ApprovalId,
    [property: OneOf("REJECTED", "EXPIRED", "WITHDRAWN")] string? Ending, Guid? CreditNoteId, decimal? CreditedAmount, LatestRejection? LatestRejection = null)
{
    public static CreditNoteRequestView From(CreditNoteRequest r) => new(r.Id, r.InvoiceId, r.Amount, r.Currency, r.ReasonCode, r.Status, r.RequestedBy, r.RequestedAt,
        r.DecidedBy, r.ApprovalId, r.Ending, r.CreditNoteId, r.CreditedAmount);
}

/// <summary>A credit note's outcome: issued at once (201, <paramref name="CreditNote"/>), or asked for, waiting for approval (202, <paramref name="Request"/>; DE-010).</summary>
public sealed record CreditNoteOutcome(InvoiceView? CreditNote, CreditNoteRequestView? Request);

/// <param name="ApprovalId">The Workflow approval that approved the refund (BR-055); null until approved, and for refunds approved before V0084.</param>
/// <param name="PayoutAttempt">DE-008: 1 for the first payout, one more for each retry granted.</param>
/// <param name="FailedPaymentRef">DE-008: the last failed payout's reference, which a retry or cancellation must be given, typed; with why it failed.</param>
/// <param name="RetryPending">DE-008: a PAYOUT_RETRY approval is waiting.</param>
/// <param name="CancelReason">DE-008: why the refund was cancelled after its payout failed.</param>
/// <param name="PayerCreditId">BIL-006: the payer's credit this refund pays out; null for a refund of an account asked for directly.</param>
public sealed record RefundView(Guid Id, Guid BillingAccountId, decimal Amount, string Currency, [property: CodeList(BillingCodeLists.AdjustmentReasons, "code")] string ReasonCode,
    RefundStatus Status, Guid? PaymentId, Guid? RequestedBy, Guid? DecidedBy, Guid? BankAccountId, LatestRejection? LatestRejection = null, Guid? ApprovalId = null,
    long RowVersion = 0, int PayoutAttempt = 1, Guid? FailedPaymentId = null, string? FailedPaymentRef = null, string? FailureReason = null, bool RetryPending = false,
    Guid? RetryRequestedBy = null, Guid? RetryBankAccountId = null, Guid? RetryDecidedBy = null, Guid? RetryApprovalId = null, string? CancelReason = null,
    Guid? CancelledBy = null, Guid? PayerCreditId = null);

public sealed record OpenAccount(Guid PayerPartyId, string Currency, string CollectionMethod, string? MandateRef) : ICommand<AccountView>;

/// <summary>Command CreateSchedule (BIL-001): from an authorised policy transaction.</summary>
public sealed record CreateSchedule(Guid AccountId, string SourceDomain, Guid PolicyRef, string ProductVersionRef, string Frequency, DateOnly StartDate,
    DateOnly? EndDate, decimal InstalmentAmount) : ICommand<AccountView>;

public sealed record AmendSchedule(Guid AccountId, Guid ScheduleId, decimal InstalmentAmount, DateOnly EffectiveFrom) : ICommand<AccountView>;

/// <summary>Command IssueInvoice for every schedule of the account with instalments due by the day.</summary>
public sealed record IssueDueInvoices(Guid AccountId, DateOnly AsOf) : ICommand<IReadOnlyList<InvoiceView>>;

/// <summary>Command RaiseCreditNote (BIL-004); with a reason that requires approval, it asks for one instead (DE-010).</summary>
public sealed record RaiseCreditNote(Guid InvoiceId, decimal Amount, string ReasonCode) : ICommand<CreditNoteOutcome>;

/// <summary>DE-010: a credit note request, by ID (the record a CREDIT_NOTE approval names).</summary>
public sealed record GetCreditNoteRequest(Guid RequestId) : IQuery<CreditNoteRequestView>;

/// <summary>Commands DetectArrears (with the overdue invoices) and the "Due date passed" transition of its invoices.</summary>
public sealed record AgeAccount(Guid AccountId, DateOnly Today) : ICommand<AccountView>;

public sealed record CloseAccount(Guid AccountId) : ICommand<AccountView>;

/// <param name="BankAccountId">The payer's verified bank account (party.bank_account) the refund is paid to; the approval covers it.</param>
public sealed record RequestRefund(Guid AccountId, decimal Amount, string ReasonCode, Guid BankAccountId) : ICommand<RefundView>;

/// <summary>
/// DE-008, command RetryRefundPayout: pay a refund whose payout failed again, once a second person approves (PAYOUT_RETRY). The failed payment's
/// reference is typed (<paramref name="PaymentRef"/>); <paramref name="BankAccountId"/>, when given, is another of the payer's payable accounts.
/// </summary>
public sealed record RetryRefundPayout(Guid RefundId, string PaymentRef, string Reason, Guid? BankAccountId) : ICommand<RefundView>;

/// <summary>DE-008, command CancelRefund: a refund whose payout failed is not paid; its money stays with the account as credit.</summary>
public sealed record CancelRefund(Guid RefundId, string PaymentRef, string Reason) : ICommand<RefundView>;

public sealed record GetAccount(Guid AccountId) : IQuery<AccountView>;

/// <summary>BR-054: billing accounts by payer, policy and status, oldest first, each showing only what is in the caller's scope.</summary>
public sealed record ListAccounts(Guid? PayerPartyId, Guid? PolicyRef, AccountStatus? Status, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<AccountView>>;

/// <summary>BR-055: refunds by account and status, oldest first, of accounts wholly in the caller's scope.</summary>
public sealed record ListRefunds(Guid? AccountId, RefundStatus? Status, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<RefundView>>;

public sealed record GetInvoice(Guid InvoiceId) : IQuery<InvoiceView>;

public sealed record ListInvoices(Guid AccountId) : IQuery<IReadOnlyList<InvoiceView>>;

public sealed record GetRefund(Guid RefundId) : IQuery<RefundView>;

public sealed record AccountsDue(DateOnly Day, bool ForInvoicing) : IQuery<IReadOnlyList<Guid>>;

public sealed class OpenAccountValidator : AbstractValidator<OpenAccount>
{
    public OpenAccountValidator()
    {
        RuleFor(c => c.PayerPartyId).NotEmpty();
        RuleFor(c => c.Currency).Length(3);
        RuleFor(c => c.CollectionMethod).NotEmpty().MaximumLength(15);
        RuleFor(c => c.MandateRef).MaximumLength(60);
    }
}

public sealed class CreateScheduleValidator : AbstractValidator<CreateSchedule>
{
    public CreateScheduleValidator()
    {
        RuleFor(c => c.SourceDomain).Must(d => d is "LIFE" or "GENERAL" or "HEALTH").WithMessage("The source domain is LIFE, GENERAL or HEALTH.");
        RuleFor(c => c.PolicyRef).NotEmpty();
        RuleFor(c => c.ProductVersionRef).NotEmpty().MaximumLength(30);
        RuleFor(c => c.Frequency).NotEmpty().MaximumLength(10);
        RuleFor(c => c.InstalmentAmount).GreaterThan(0).PrecisionScale(18, 2, true);
    }
}

public sealed class RaiseCreditNoteValidator : AbstractValidator<RaiseCreditNote>
{
    public RaiseCreditNoteValidator()
    {
        RuleFor(c => c.Amount).GreaterThan(0).PrecisionScale(18, 2, true);
        RuleFor(c => c.ReasonCode).NotEmpty().MaximumLength(15);
    }
}

public sealed class RetryRefundPayoutValidator : AbstractValidator<RetryRefundPayout>
{
    public RetryRefundPayoutValidator()
    {
        RuleFor(c => c.PaymentRef).NotEmpty().MaximumLength(25);
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(200);
    }
}

public sealed class CancelRefundValidator : AbstractValidator<CancelRefund>
{
    public CancelRefundValidator()
    {
        RuleFor(c => c.PaymentRef).NotEmpty().MaximumLength(25);
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(200);
    }
}

public sealed class RequestRefundValidator : AbstractValidator<RequestRefund>
{
    public RequestRefundValidator()
    {
        RuleFor(c => c.Amount).GreaterThan(0).PrecisionScale(18, 2, true);
        RuleFor(c => c.ReasonCode).NotEmpty().MaximumLength(15);
    }
}

internal static class Users
{
    public static Result<Guid> Require(IExecutionContext execution) =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "This is done by an identified user.");
}

/// <summary>DetectArrears from an account's unpaid invoices past their due date: the oldest decides the days overdue.</summary>
internal static class Ageing
{
    public static bool HasOpenCase(BillingAccount account) => account.Arrears.Any(a => a.Status == "OPEN");

    public static async Task<Result> Detect(BillingAccount account, IReadOnlyList<Invoice> invoices, DateOnly today, IBillingCodes codes, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var overdue = invoices.Where(i => i.Outstanding > 0 && i.DueDate < today && i.Status != InvoiceStatus.PendingFiscalisation).ToList();
        var days = DaysOverdue(overdue, today);
        return account.DetectArrears(days, overdue.Sum(i => i.Outstanding), await codes.AgeingBuckets(today, cancellationToken), now, today, overdue.Count);
    }

    public static int DaysOverdue(IReadOnlyList<Invoice> overdue, DateOnly today) => overdue.Count == 0 ? 0 : today.DayNumber - overdue.Min(i => i.DueDate).DayNumber;
}

internal static class Loaded
{
    public static async Task<Result<BillingAccount>> Account(IBillingRepository billing, Guid id, CancellationToken cancellationToken) =>
        await billing.Account(id, cancellationToken) is { } account ? account : Error.NotFound(ErrorCodes.NotFound, "The billing account was not found.");
}

internal sealed class OpenAccountHandler(IBillingRepository billing, IBillingCodes codes, IBusinessDate businessDate, IClock clock, IAuditTrail audit, IExecutionContext execution) : ICommandHandler<OpenAccount, AccountView>
{
    public async Task<Result<AccountView>> Handle(OpenAccount command, CancellationToken cancellationToken)
    {
        if (!await codes.CollectionMethodExists(command.CollectionMethod, businessDate.Today, cancellationToken))
        {
            return Error.Validation(BillingErrorCodes.CodeNotInForce, $"{command.CollectionMethod} is not a collection method in force.");
        }

        var account = BillingAccount.OpenAccount(Guid.CreateVersion7(), command.PayerPartyId, command.Currency, command.CollectionMethod, command.MandateRef, clock.UtcNow);
        billing.Add(account);
        audit.Record(new AuditEntry("BILLING", "OpenAccount", nameof(BillingAccount), account.Id.ToString()));
        return AccountView.From(account, execution.CurrentScope);
    }
}

internal sealed class CreateScheduleHandler(IBillingRepository billing, IBillingCodes codes, IBusinessDate businessDate, IAuditTrail audit, IExecutionContext execution) : ICommandHandler<CreateSchedule, AccountView>
{
    public async Task<Result<AccountView>> Handle(CreateSchedule command, CancellationToken cancellationToken)
    {
        var account = await Loaded.Account(billing, command.AccountId, cancellationToken);
        if (account.IsFailure)
        {
            return account.Error;
        }

        if (AccountScopes.RequireWhole(account.Value, execution) is { IsFailure: true } partly)
        {
            return partly.Error;
        }

        if (await codes.Frequency(command.Frequency, businessDate.Today, cancellationToken) is not { } frequency)
        {
            return Error.Validation(BillingErrorCodes.CodeNotInForce, $"{command.Frequency} is not a billing frequency in force.");
        }

        audit.Record(new AuditEntry("BILLING", "CreateSchedule", nameof(BillingAccount), account.Value.Id.ToString(),
            new Dictionary<string, string?> { ["policy"] = command.PolicyRef.ToString() }));
        var schedule = account.Value.CreateSchedule(command.SourceDomain, command.PolicyRef, command.ProductVersionRef, frequency, command.StartDate, command.EndDate,
            command.InstalmentAmount);
        return schedule.IsFailure ? schedule.Error : AccountView.From(account.Value, execution.CurrentScope);
    }
}

internal sealed class AmendScheduleHandler(IBillingRepository billing, IBillingCodes codes, IBusinessDate businessDate, IAuditTrail audit, IExecutionContext execution) : ICommandHandler<AmendSchedule, AccountView>
{
    public async Task<Result<AccountView>> Handle(AmendSchedule command, CancellationToken cancellationToken)
    {
        var account = await Loaded.Account(billing, command.AccountId, cancellationToken);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var schedule = account.Value.Schedules.SingleOrDefault(s => s.Id == command.ScheduleId);
        if (schedule is not null && !execution.CurrentScope.Allows(schedule.ProductCode, schedule.OrgNodeCode))
        {
            return Error.Forbidden(ErrorCodes.OutOfScope, "The schedule bills a policy outside your scope.");
        }

        if (schedule is null || await codes.Frequency(schedule.Frequency, businessDate.Today, cancellationToken) is not { } frequency)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The schedule, or its frequency in force, was not found.");
        }

        audit.Record(new AuditEntry("BILLING", "AmendSchedule", nameof(BillingAccount), account.Value.Id.ToString()));
        var result = account.Value.AmendSchedule(command.ScheduleId, frequency, command.InstalmentAmount, command.EffectiveFrom);
        return result.IsFailure ? result.Error : AccountView.From(account.Value, execution.CurrentScope);
    }
}

internal sealed class IssueDueInvoicesHandler(IBillingRepository billing, IBillingCodes codes, IBusinessDate businessDate, IClock clock, IExecutionContext execution) : ICommandHandler<IssueDueInvoices, IReadOnlyList<InvoiceView>>
{
    public async Task<Result<IReadOnlyList<InvoiceView>>> Handle(IssueDueInvoices command, CancellationToken cancellationToken)
    {
        var account = await Loaded.Account(billing, command.AccountId, cancellationToken);
        if (account.IsFailure)
        {
            return account.Error;
        }

        if (AccountScopes.RequireWhole(account.Value, execution) is { IsFailure: true } partly)
        {
            return partly.Error;
        }

        var issued = await DueInvoices.Issue(account.Value, command.AsOf, billing, codes, clock, businessDate, cancellationToken);
        return issued.IsFailure ? issued.Error : issued.Value.Select(InvoiceView.From).ToList();
    }
}

/// <summary>Invoices for the instalments due by a day, one per schedule (BIL-002).</summary>
public static class DueInvoices
{
    /// <param name="firstBilling">
    /// True when a policy's schedule is billed for the first time or resumed (issue, endorsement, reinstatement, enrolment):
    /// instalments already past are due from today. False for the daily run, where each is due on its own date.
    /// </param>
    public static async Task<Result<IReadOnlyList<Invoice>>> Issue(BillingAccount account, DateOnly asOf, IBillingRepository billing, IBillingCodes codes, IClock clock,
        IBusinessDate businessDate, CancellationToken cancellationToken, bool firstBilling = false)
    {
        var paymentMethod = await codes.PaymentMethodOf(account.CollectionMethod, businessDate.Today, cancellationToken) ?? account.CollectionMethod;
        // BIL-006 (OQ-247 item 4, Ade, 2 January 2027, option B): with the tenant's automatic allocation on, the payer's credit in the account's currency pays
        // each invoice as it is issued, in this transaction, and the invoice is collected only for what is left. The credits are shared by the invoices issued.
        var credit = await codes.AutoAllocateCredit(businessDate.Today, cancellationToken)
            ? await billing.CreditAtIssue(account, businessDate.Today, cancellationToken)
            : null;
        var issued = new List<Invoice>();
        foreach (var group in account.DueInstalments(asOf).GroupBy(d => d.Schedule).ToList())
        {
            var instalments = group.Select(g => g.Instalment).ToList();
            var rate = group.Key.ProductCode is { } product ? await codes.InvoiceTax(product, businessDate.Today, cancellationToken) : null;
            var invoice = await Invoice.IssueInvoice(Guid.CreateVersion7(), billing, account, group.Key, instalments, paymentMethod, businessDate.Today, clock.UtcNow,
                cancellationToken, firstBilling ? businessDate.Today : null, rate, credit);
            if (invoice.IsFailure)
            {
                return invoice.Error;
            }

            foreach (var instalment in instalments)
            {
                account.MarkInvoiced(instalment, invoice.Value.Id);
            }

            billing.Add(invoice.Value);
            issued.Add(invoice.Value);
        }

        return issued;
    }
}

internal sealed class RaiseCreditNoteHandler(IBillingRepository billing, IBillingCodes codes, IExecutionContext execution, IBusinessDate businessDate, IClock clock, IAuditTrail audit)
    : ICommandHandler<RaiseCreditNote, CreditNoteOutcome>
{
    public async Task<Result<CreditNoteOutcome>> Handle(RaiseCreditNote command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await billing.Invoice(command.InvoiceId, cancellationToken) is not { } invoice)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The invoice was not found.");
        }

        if (await codes.AdjustmentReason(command.ReasonCode, businessDate.Today, cancellationToken) is not { } reason)
        {
            return Error.Validation(BillingErrorCodes.CodeNotInForce, $"{command.ReasonCode} is not an adjustment reason in force.");
        }

        if (reason.RequiresApproval)
        {
            // DE-010 (OQ-058, Ade, 24 November 2026): asked for, waiting for a CREDIT_NOTE approval; issued when granted.
            var request = invoice.RequestCreditNote(Guid.CreateVersion7(), command.Amount, reason, user.Value, clock.UtcNow);
            if (request.IsFailure)
            {
                return request.Error;
            }

            audit.Record(new AuditEntry("BILLING", "RequestCreditNote", nameof(Invoice), invoice.Id.ToString(),
                new Dictionary<string, string?>
                {
                    ["request"] = request.Value.Id.ToString(), ["reason"] = reason.Code, ["amount"] = command.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                }));
            return new CreditNoteOutcome(null, CreditNoteRequestView.From(request.Value));
        }

        audit.Record(new AuditEntry("BILLING", "RaiseCreditNote", nameof(Invoice), invoice.Id.ToString(),
            new Dictionary<string, string?> { ["reason"] = reason.Code, ["amount"] = command.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture) }));
        var credit = await invoice.RaiseCreditNote(Guid.CreateVersion7(), billing, command.Amount, reason, user.Value, businessDate.Today, clock.UtcNow, cancellationToken);
        if (credit.IsFailure)
        {
            return credit.Error;
        }

        billing.Add(credit.Value);
        return new CreditNoteOutcome(InvoiceView.From(credit.Value), null);
    }
}

internal sealed class GetCreditNoteRequestHandler(IBillingRepository billing, IApprovalHistory approvals) : IQueryHandler<GetCreditNoteRequest, CreditNoteRequestView>
{
    /// <summary>The request through its invoice, so the caller's scope over the invoice applies (F103), with how its approval ended if not granted (OQ-113).</summary>
    public async Task<Result<CreditNoteRequestView>> Handle(GetCreditNoteRequest query, CancellationToken cancellationToken) =>
        await billing.InvoiceOfCreditNoteRequest(query.RequestId, cancellationToken) is { } invoice
            && invoice.CreditNoteRequests.SingleOrDefault(r => r.Id == query.RequestId) is { } request
            ? CreditNoteRequestView.From(request) with
            {
                LatestRejection = await approvals.Latest(BillingApprovals.CreditNoteBusinessRefType, request.Id, cancellationToken),
            }
            : Error.NotFound(ErrorCodes.NotFound, "The credit note request was not found.");
}

internal sealed class AgeAccountHandler(IBillingRepository billing, IBillingCodes codes, IClock clock, IExecutionContext execution) : ICommandHandler<AgeAccount, AccountView>
{
    public async Task<Result<AccountView>> Handle(AgeAccount command, CancellationToken cancellationToken)
    {
        var account = await Loaded.Account(billing, command.AccountId, cancellationToken);
        if (account.IsFailure)
        {
            return account.Error;
        }

        if (AccountScopes.RequireWhole(account.Value, execution) is { IsFailure: true } partly)
        {
            return partly.Error;
        }

        var invoices = await billing.Invoices(account.Value.Id, cancellationToken);
        var newlyOverdue = invoices.Count(i => i.MarkOverdue(command.Today, clock.UtcNow));
        var result = await Ageing.Detect(account.Value, invoices, command.Today, codes, clock.UtcNow, cancellationToken);

        // Request 46: with no bucket for the days overdue, a case not yet open is opened from InvoiceOverdue, which parks
        // until a bucket is in force (ADR-022). The overdue invoices are kept rather than rolled back with the refusal.
        if (result is { IsFailure: true, Error.Code: BillingErrorCodes.NoAgeingBucket } && newlyOverdue > 0 && !Ageing.HasOpenCase(account.Value))
        {
            return AccountView.From(account.Value, execution.CurrentScope);
        }

        return result.IsFailure ? result.Error : AccountView.From(account.Value, execution.CurrentScope);
    }
}

internal sealed class CloseAccountHandler(IBillingRepository billing, IAuditTrail audit, IExecutionContext execution) : ICommandHandler<CloseAccount, AccountView>
{
    public async Task<Result<AccountView>> Handle(CloseAccount command, CancellationToken cancellationToken)
    {
        var account = await Loaded.Account(billing, command.AccountId, cancellationToken);
        if (account.IsFailure)
        {
            return account.Error;
        }

        if (AccountScopes.RequireWhole(account.Value, execution) is { IsFailure: true } partly)
        {
            return partly.Error;
        }

        audit.Record(new AuditEntry("BILLING", "CloseAccount", nameof(BillingAccount), account.Value.Id.ToString()));
        var open = (await billing.Invoices(account.Value.Id, cancellationToken)).Any(i => i.Outstanding > 0);
        var result = account.Value.CloseAccount(open);
        return result.IsFailure ? result.Error : AccountView.From(account.Value, execution.CurrentScope);
    }
}

internal sealed class RequestRefundHandler(IBillingRepository billing, IBankAccounts bankAccounts, ITenantContext tenant, IExecutionContext execution, IClock clock,
    IAuditTrail audit) : ICommandHandler<RequestRefund, RefundView>
{
    public async Task<Result<RefundView>> Handle(RequestRefund command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        var account = await Loaded.Account(billing, command.AccountId, cancellationToken);
        if (user.IsFailure || account.IsFailure)
        {
            return user.IsFailure ? user.Error : account.Error!;
        }

        if (AccountScopes.RequireWhole(account.Value, execution) is { IsFailure: true } partly)
        {
            return partly.Error;
        }

        // Refunded only to the payer's own verified, current account in the account's currency.
        if (await bankAccounts.Get(tenant.RequireTenantId(), command.BankAccountId, cancellationToken) is not { IsPayable: true } bank
            || bank.PartyId != account.Value.PayerPartyId || bank.Currency != account.Value.Currency)
        {
            return Error.Validation(BillingErrorCodes.BankAccountNotPayable, "The bank account is not the payer's verified, current account in the account's currency.");
        }

        var refund = RefundRequest.RequestRefund(Guid.CreateVersion7(), account.Value, command.Amount, command.ReasonCode, bank.Id, bank.AccountNumberHash, user.Value,
            clock.UtcNow);
        if (refund.IsFailure)
        {
            return refund.Error;
        }

        billing.Add(refund.Value);
        audit.Record(new AuditEntry("BILLING", "RequestRefund", nameof(RefundRequest), refund.Value.Id.ToString()));
        return Views.From(refund.Value);
    }
}

/// <summary>
/// DE-008: a refund whose payout failed is paid again on a second person's PAYOUT_RETRY approval, to the same account or another of the payer's
/// verified, current accounts in the refund's currency, as a refund is first paid to. The failed payment's reference is typed.
/// </summary>
internal sealed class RetryRefundPayoutHandler(IBillingRepository billing, IBankAccounts bankAccounts, ITenantContext tenant, IExecutionContext execution, IClock clock,
    IAuditTrail audit) : ICommandHandler<RetryRefundPayout, RefundView>
{
    public async Task<Result<RefundView>> Handle(RetryRefundPayout command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await billing.Refund(command.RefundId, cancellationToken) is not { } refund)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The refund was not found.");
        }

        // The account the retry pays: the one asked for, or the refund's own; either is checked as the first payout's was, since the payer's
        // accounts may have changed since it failed.
        var bankAccountId = command.BankAccountId ?? refund.BankAccountId!.Value;
        if (await bankAccounts.Get(tenant.RequireTenantId(), bankAccountId, cancellationToken) is not { IsPayable: true } bank
            || bank.PartyId != refund.PayerPartyId || bank.Currency != refund.Currency)
        {
            return Error.Validation(BillingErrorCodes.BankAccountNotPayable, "The bank account is not the payer's verified, current account in the refund's currency.");
        }

        var result = refund.RequestPayoutRetry(command.PaymentRef, command.Reason, bank.Id, bank.AccountNumberHash, user.Value, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        audit.Record(new AuditEntry("BILLING", "RetryRefundPayout", nameof(RefundRequest), refund.Id.ToString(),
            new Dictionary<string, string?>
            {
                ["failedPayment"] = refund.FailedPaymentRef, ["attempt"] = (refund.PayoutAttempt + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["bankAccount"] = bank.Id.ToString(),
            }));
        return Views.From(refund);
    }
}

/// <summary>
/// DE-008: a refund whose payout failed is cancelled, with the failed payment's reference typed. No approval: no money moves. A refund is
/// posted to the ledger only when its payout succeeds (REFUND_PAID), and Billing keeps no separate credit balance, so nothing has to be put back:
/// the payer's money stays with the account as credit. Payments is told the payout is abandoned (PayoutAbandoned).
/// </summary>
internal sealed class CancelRefundHandler(IBillingRepository billing, IPayerCreditRepository credits, IBusinessDate businessDate, IExecutionContext execution, IClock clock,
    IAuditTrail audit) : ICommandHandler<CancelRefund, RefundView>
{
    public async Task<Result<RefundView>> Handle(CancelRefund command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await billing.Refund(command.RefundId, cancellationToken) is not { } refund)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The refund was not found.");
        }

        var result = refund.Cancel(command.PaymentRef, command.Reason, user.Value, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        // BIL-006: a refund of a payer's credit that will not be paid gives its amount back to the credit.
        await CreditRefunds.Return(refund, credits, $"Refund cancelled: {command.Reason}", businessDate.Today, cancellationToken);
        audit.Record(new AuditEntry("BILLING", "CancelRefund", nameof(RefundRequest), refund.Id.ToString(),
            new Dictionary<string, string?> { ["failedPayment"] = refund.FailedPaymentRef }));
        return Views.From(refund);
    }
}

internal sealed class GetAccountHandler(IBillingRepository billing, IExecutionContext execution) : IQueryHandler<GetAccount, AccountView>,
    IQueryHandler<ListAccounts, IReadOnlyList<AccountView>>, IQueryHandler<ListRefunds, IReadOnlyList<RefundView>>
{
    public async Task<Result<AccountView>> Handle(GetAccount query, CancellationToken cancellationToken)
    {
        if (await billing.Account(query.AccountId, cancellationToken) is not { } a)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The billing account was not found.");
        }

        var view = AccountView.From(a, execution.CurrentScope);
        return view.PartlyInScope
            ? view
            : view with
            {
                Refunds = (await billing.Refunds(a.Id, null, null, 200, cancellationToken)).Select(r => new AccountRefundView(r.Id, r.Amount, r.Currency, r.Status)).ToList(),
            };
    }

    public async Task<Result<IReadOnlyList<AccountView>>> Handle(ListAccounts query, CancellationToken cancellationToken) =>
        (await billing.Accounts(query.PayerPartyId, query.PolicyRef, query.Status, query.AfterId, query.Limit, cancellationToken))
        .Select(a => AccountView.From(a, execution.CurrentScope)).ToList();

    public async Task<Result<IReadOnlyList<RefundView>>> Handle(ListRefunds query, CancellationToken cancellationToken) =>
        (await billing.Refunds(query.AccountId, query.Status, query.AfterId, query.Limit, cancellationToken)).Select(Views.From).ToList();
}

internal sealed class GetInvoiceHandler(IBillingRepository billing) : IQueryHandler<GetInvoice, InvoiceView>
{
    public async Task<Result<InvoiceView>> Handle(GetInvoice query, CancellationToken cancellationToken) =>
        await billing.Invoice(query.InvoiceId, cancellationToken) is { } i ? InvoiceView.From(i) : Error.NotFound(ErrorCodes.NotFound, "The invoice was not found.");
}

/// <summary>An account's invoices: those in the caller's scope, of an account in scope (F103).</summary>
internal sealed class ListInvoicesHandler(IBillingRepository billing, IExecutionContext execution) : IQueryHandler<ListInvoices, IReadOnlyList<InvoiceView>>
{
    public async Task<Result<IReadOnlyList<InvoiceView>>> Handle(ListInvoices query, CancellationToken cancellationToken)
    {
        if (!execution.CurrentScope.IsUnrestricted && await billing.Account(query.AccountId, cancellationToken) is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The billing account was not found.");
        }

        return (await billing.Invoices(query.AccountId, cancellationToken)).Where(i => execution.CurrentScope.Allows(i.ProductCode, i.OrgNodeCode))
            .Select(InvoiceView.From).ToList();
    }
}

internal sealed class GetRefundHandler(IBillingRepository billing, IApprovalHistory approvals) : IQueryHandler<GetRefund, RefundView>
{
    /// <summary>The refund, with how its latest approval ended without being granted, if one did (OQ-113).</summary>
    public async Task<Result<RefundView>> Handle(GetRefund query, CancellationToken cancellationToken) =>
        await billing.Refund(query.RefundId, cancellationToken) is { } r
            ? Views.From(r) with { LatestRejection = await approvals.Latest(BillingApprovals.RefundBusinessRefType, r.Id, cancellationToken) }
            : Error.NotFound(ErrorCodes.NotFound, "The refund was not found.");
}

internal sealed class AccountsDueHandler(IBillingRepository billing) : IQueryHandler<AccountsDue, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(AccountsDue query, CancellationToken cancellationToken) =>
        Result.Success(query.ForInvoicing
            ? await billing.AccountsWithDueInstalments(query.Day, 500, cancellationToken)
            : await billing.AccountsToAge(query.Day, 500, cancellationToken));
}

internal static class Views
{
    public static RefundView From(RefundRequest r) => new(r.Id, r.BillingAccountId, r.Amount, r.Currency, r.ReasonCode, r.Status, r.PaymentId, r.RequestedBy,
        r.DecidedBy, r.BankAccountId, null, r.ApprovalId, r.RowVersion, r.PayoutAttempt, r.FailedPaymentId, r.FailedPaymentRef, r.FailureReason, r.RetryPending,
        r.RetryRequestedBy, r.RetryBankAccountId, r.RetryDecidedBy, r.RetryApprovalId, r.CancelReason, r.CancelledBy, r.PayerCreditId);
}

/// <summary>
/// F006 (the tenant's grace rule): a General claim's settlement paid the policy's arrears. They are settled oldest due first,
/// as an allocation would, so the policy's grace clears (InvoiceSettled). TODO(spec): Finance does not yet post the offset
/// (claims payable against premium receivable); it needs its posting rule (OQ-137).
/// </summary>
public sealed class PremiumOffsets(IBillingRepository billing, IClock clock, Microsoft.Extensions.Logging.ILogger<PremiumOffsets> logger)
    : IIntegrationEventHandler<General.Contracts.GeneralPremiumOffsetFromClaim>
{
    public async Task Handle(General.Contracts.GeneralPremiumOffsetFromClaim offset, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var left = offset.Amount;
        foreach (var invoice in (await billing.PolicyInvoices(General.Contracts.GeneralRatingSubjects.SourceDomain, offset.PolicyId, cancellationToken))
                 .Where(i => i.Currency == offset.Currency && i.Outstanding > 0 && i.Status != InvoiceStatus.PendingFiscalisation))
        {
            if (left <= 0)
            {
                break;
            }

            left -= invoice.ApplyAllocation(left, clock.UtcNow);
        }

        if (left > 0)
        {
            logger.LogWarning("Claim {ClaimNumber}'s premium offset left {Amount} {Currency} unapplied on policy {PolicyId}", offset.ClaimNumber, left, offset.Currency,
                offset.PolicyId);
        }
    }
}

/// <summary>
/// Billing's policies: payments allocated mark invoices settled (BIL-003); a reversed payment reopens them; Workflow's
/// decision on a refund, a refund's payout retry (DE-008) and a credit note request (DE-010); a succeeded refund payment
/// marks the refund paid, a failed one marks its payout failed (DE-008).
/// </summary>
public sealed class BillingPolicies(IBillingRepository billing, IPayerCreditRepository credits, IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<PaymentAllocated>,
    IIntegrationEventHandler<PaymentReversed>,
    IIntegrationEventHandler<PaymentSucceeded>,
    IIntegrationEventHandler<PaymentFailed>,
    IIntegrationEventHandler<PaymentInitiated>,
    IIntegrationEventHandler<ApprovalGranted>,
    IIntegrationEventHandler<ApprovalRejected>
{
    public async Task Handle(PaymentAllocated allocated, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await billing.Invoice(allocated.InvoiceId, cancellationToken) is { } invoice)
        {
            // TODO(spec): an allocation above what is outstanding is not applied; overpayment handling is the allocation rule's (OQ-058).
            invoice.ApplyAllocation(allocated.Amount, clock.UtcNow);
        }
    }

    public async Task Handle(PaymentReversed reversed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        foreach (var allocation in reversed.ReversedAllocations)
        {
            if (await billing.Invoice(allocation.InvoiceId, cancellationToken) is { } invoice)
            {
                invoice.ReverseAllocation(allocation.Amount, businessDate.Today);
            }
        }
    }

    /// <summary>GAP-036: the refund shows its payout's ID from when the payout is created.</summary>
    public async Task Handle(PaymentInitiated initiated, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (initiated.BusinessRefType == BillingApprovals.RefundBusinessRefType && initiated.BusinessRefId is { } refundId
            && await billing.Refund(refundId, cancellationToken) is { } refund)
        {
            refund.LinkPayment(initiated.PaymentId);
        }
    }

    public async Task Handle(PaymentSucceeded succeeded, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (succeeded.Purpose == PaymentPurposes.Refund && succeeded.BusinessRefType == BillingApprovals.RefundBusinessRefType
            && succeeded.BusinessRefId is { } refundId && await billing.Refund(refundId, cancellationToken) is { } refund)
        {
            refund.MarkPaid(succeeded.PaymentId);
        }
    }

    /// <summary>
    /// DE-008: the refund's payout failed (a refund payment, for this refund): the refund is PaymentFailed, with the failed payment's reference
    /// and reason, until a retry is approved or it is cancelled. A redelivery, or a failure of a payout the refund has moved on from, changes nothing.
    /// </summary>
    public async Task Handle(PaymentFailed failed, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (failed.Purpose == PaymentPurposes.Refund && failed.BusinessRefType == BillingApprovals.RefundBusinessRefType && failed.BusinessRefId is { } refundId
            && await billing.Refund(refundId, cancellationToken) is { } refund)
        {
            refund.MarkPaymentFailed(failed.PaymentId, failed.PaymentRef, failed.Reason);
        }
    }

    /// <summary>
    /// The refund's approval was granted: the refund is approved and its payout follows. A refund already approved by this
    /// checker is a redelivery; one that will not take the approval (it changed after it was submitted: another subject,
    /// already decided otherwise) parks the delivery (APPROVAL_NOT_APPLIED, ADR-022, D-5), never only logged. A granted
    /// PAYOUT_RETRY approves the refund again on its next attempt and requests its new payout (DE-008); a granted CREDIT_NOTE
    /// issues the credit note for what the invoice still asks for (DE-010).
    /// </summary>
    public async Task Handle(ApprovalGranted granted, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var applied = (granted.BusinessRefType, granted.ApprovalType) switch
        {
            (BillingApprovals.RefundBusinessRefType, PaymentApprovals.PayoutRetryApprovalType) =>
                await billing.Refund(granted.BusinessRefId, cancellationToken) is not { } refund || refund.RetryGrantedWith(granted.ApprovalId)
                    ? Result.Success()
                    : refund.DecideRetry(true, granted.CheckerId, granted.SubjectHash, granted.ApprovalId, clock.UtcNow),
            (BillingApprovals.RefundBusinessRefType, _) =>
                await billing.Refund(granted.BusinessRefId, cancellationToken) is not { } refund || refund.GrantedBy(granted.CheckerId)
                    ? Result.Success()
                    : refund.Decide(true, granted.CheckerId, granted.SubjectHash, clock.UtcNow, granted.ApprovalId),
            (BillingApprovals.CreditNoteBusinessRefType, _) => await DecideCreditNote(granted.BusinessRefId, true, granted.CheckerId, granted.SubjectHash, granted.ApprovalId,
                "GRANTED", cancellationToken),
            _ => Result.Success(),
        };

        if (applied.IsFailure)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.ApprovalNotApplied, $"{granted.ApprovalType}:{granted.ApprovalId}");
        }
    }

    /// <summary>
    /// The refund's approval ended without being granted, whether rejected, expired or withdrawn: the refund is rejected for
    /// good. A refund that will not take the ending (another subject, the requester as checker, already decided otherwise)
    /// parks the delivery (ADR-022, D-5); one already rejected is a redelivery. A PAYOUT_RETRY that ends so leaves the refund
    /// PaymentFailed with its request cleared (DE-008); a CREDIT_NOTE clears its request, crediting nothing (DE-010).
    /// </summary>
    public async Task Handle(ApprovalRejected rejected, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var applied = (rejected.BusinessRefType, rejected.ApprovalType) switch
        {
            (BillingApprovals.RefundBusinessRefType, PaymentApprovals.PayoutRetryApprovalType) =>
                await billing.Refund(rejected.BusinessRefId, cancellationToken) is { } refund
                    ? refund.DecideRetry(false, rejected.CheckerId, rejected.SubjectHash, rejected.ApprovalId, clock.UtcNow)
                    : Result.Success(),
            (BillingApprovals.RefundBusinessRefType, _) => await RejectRefund(rejected, cancellationToken),
            (BillingApprovals.CreditNoteBusinessRefType, _) => await DecideCreditNote(rejected.BusinessRefId, false, rejected.CheckerId, rejected.SubjectHash,
                rejected.ApprovalId, rejected.Ending, cancellationToken),
            _ => Result.Success(),
        };

        if (applied.IsFailure)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.ApprovalEndingNotApplied, $"{rejected.ApprovalType}:{rejected.ApprovalId}");
        }
    }

    /// <summary>The refund is rejected for good; a refund of a payer's credit gives its amount back to the credit (BIL-006).</summary>
    private async Task<Result> RejectRefund(ApprovalRejected rejected, CancellationToken cancellationToken)
    {
        if (await billing.Refund(rejected.BusinessRefId, cancellationToken) is not { } refund)
        {
            return Result.Success();
        }

        var decided = refund.Decide(false, rejected.CheckerId, rejected.SubjectHash, clock.UtcNow);
        if (decided.IsSuccess && refund.Status == RefundStatus.Rejected)
        {
            await CreditRefunds.Return(refund, credits, $"Refund not approved ({rejected.Ending.ToLowerInvariant()})", businessDate.Today, cancellationToken);
        }

        return decided;
    }

    /// <summary>DE-010: the credit note request's decision, on its invoice; a credit note issued is added as its own document.</summary>
    private async Task<Result> DecideCreditNote(Guid requestId, bool approved, Guid checkerId, string? subjectHash, Guid approvalId, string ending,
        CancellationToken cancellationToken)
    {
        if (await billing.InvoiceOfCreditNoteRequest(requestId, cancellationToken) is not { } invoice)
        {
            return Result.Success();
        }

        var decided = await invoice.DecideCreditNote(requestId, approved, checkerId, subjectHash, approvalId, ending, Guid.CreateVersion7(), billing, businessDate.Today,
            clock.UtcNow, cancellationToken);
        if (decided.IsFailure)
        {
            return decided.Error!;
        }

        if (decided.Value is { } credit)
        {
            billing.Add(credit);
        }

        return Result.Success();
    }
}
