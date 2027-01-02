/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Reinsurance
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
using System.Globalization;
using Insys.BuildingBlocks.Domain;

namespace Insys.Reinsurance.Domain;

/// <summary>REI-011: one instalment of a layer's deposit premium: its number, due date and percentage of the deposit.</summary>
public sealed record DepositInstalment(int No, DateOnly DueDate, decimal Pct);

/// <summary>
/// REI-011, REI-012 (OQ-231 slice 4): a layer's minimum and deposit premium, as the layer states it: the deposit for the treaty period, charged by its
/// instalments; the minimum the premium is after its adjustment; and the adjustable rate on subject premium. No platform default (A-3).
/// </summary>
public sealed record LayerPremiumTerms(decimal Deposit, decimal Minimum, decimal RatePct, IReadOnlyList<DepositInstalment> Instalments)
{
    public static Result<LayerPremiumTerms> From(decimal? deposit, decimal? minimum, decimal? ratePct, IReadOnlyList<(DateOnly? DueDate, decimal? Pct)>? instalments)
    {
        if (Problem(deposit, minimum, ratePct, instalments) is { } problem)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported, problem);
        }

        return new LayerPremiumTerms(deposit!.Value, minimum!.Value, ratePct!.Value,
            instalments!.Select((i, n) => new DepositInstalment(n + 1, i.DueDate!.Value, i.Pct!.Value)).ToList());
    }

    /// <summary>What is wrong with the terms, in words; null when they are whole and consistent.</summary>
    public static string? Problem(decimal? deposit, decimal? minimum, decimal? ratePct, IReadOnlyList<(DateOnly? DueDate, decimal? Pct)>? instalments)
    {
        if (deposit is null || minimum is null || ratePct is null || instalments is null)
        {
            return "depositPremium, minimumPremium, adjustableRatePct and depositInstalments are stated together (REI-011, REI-012).";
        }

        if (deposit < 0 || minimum < 0 || decimal.Round(deposit.Value, 2) != deposit || decimal.Round(minimum.Value, 2) != minimum)
        {
            return "depositPremium and minimumPremium are amounts of at least 0, to the cent.";
        }

        if (ratePct < 0 || ratePct > 1000 || decimal.Round(ratePct.Value, 4) != ratePct)
        {
            return "adjustableRatePct is a percentage of subject premium, from 0 to 1000, to four decimals at most.";
        }

        if (instalments.Count == 0 || instalments.Any(i => i.DueDate is null || i.Pct is null or <= 0 or > 100 || decimal.Round(i.Pct.Value, 4) != i.Pct))
        {
            return "depositInstalments is a list of at least one {\"dueDate\", \"pct\"}, each pct above 0 and at most 100, to four decimals.";
        }

        for (var i = 1; i < instalments.Count; i++)
        {
            if (instalments[i].DueDate <= instalments[i - 1].DueDate)
            {
                return "depositInstalments are in order of due date, each on its own date.";
            }
        }

        var total = instalments.Sum(i => i.Pct!.Value);
        return total == 100m ? null : $"depositInstalments' percentages total {total:0.####}, not exactly 100.";
    }

    /// <summary>Each instalment's amount: the deposit split by their percentages, by the largest remainder, so they total the deposit exactly.</summary>
    public IReadOnlyList<decimal> InstalmentAmounts() =>
        Participants.Split(Deposit, Instalments.Select(i => new ParticipantShare(i.No.ToString(CultureInfo.InvariantCulture), i.Pct)).ToList());

    /// <summary>
    /// REI-012: the layer's premium after its adjustment: the adjustable rate on subject premium (none below 0), rounded to the cent half away from zero,
    /// and at least the minimum.
    /// </summary>
    public decimal Adjusted(decimal subjectPremium) => Math.Max(TreatyMath.Money(Math.Max(subjectPremium, 0m) * RatePct / 100m), Minimum);
}

/// <summary>The kinds of technical account line (reinsurance.technical_account_line.kind).</summary>
public static class AccountLineKinds
{
    /// <summary>A proportional treaty's ceded premium, or its change on a recalculation (below 0 when it cedes less). Finance posted it already (PREMIUM_CEDED).</summary>
    public const string CededPremium = "CEDED_PREMIUM";

    /// <summary>REI-011: an instalment of a layer's deposit premium.</summary>
    public const string DepositPremium = "DEPOSIT_PREMIUM";

    /// <summary>REI-012: the adjustment of a layer's premium on subject premium; below 0 when it is credited.</summary>
    public const string AdjustmentPremium = "ADJUSTMENT_PREMIUM";

    /// <summary>REI-008: reinstatement premium due when a recovery used a layer's cover.</summary>
    public const string ReinstatementPremium = "REINSTATEMENT_PREMIUM";

    /// <summary>REI-003: a recovery billed to the participant, due from it (below 0). Finance posted it already (RI_RECOVERABLE).</summary>
    public const string Recovery = "RECOVERY";

    /// <summary>OQ-243 item 7: what a recalculation left over-recovered, returned to the participant; below 0 when a later one recovers it again.</summary>
    public const string RecoveryReturned = "RECOVERY_RETURNED";
}

/// <summary>
/// A line of a treaty's technical account with one participant (REI-016, REI-023): the participant's own part of one source, signed from the participant's
/// side (above 0 is due to the reinsurer, below 0 due from it). Never changed (reinsurance.technical_account_line, insert-only).
/// </summary>
public sealed class TechnicalAccountLine : Entity<Guid>, ITenantScoped
{
    private TechnicalAccountLine()
    {
    }

    public Guid TenantId { get; private set; }

    public string TreatyCode { get; private set; } = "";

    public int? TreatyVersion { get; private set; }

    public string Reinsurer { get; private set; } = "";

    public string Currency { get; private set; } = "";

    public DateOnly EntryDate { get; private set; }

    public string Kind { get; private set; } = "";

    public decimal Amount { get; private set; }

    public string SourceType { get; private set; } = "";

    public Guid SourceId { get; private set; }

    public string ItemKey { get; private set; } = "";

    public string? LayerCode { get; private set; }

    public string? Basis { get; private set; }

    public static TechnicalAccountLine For(string treatyCode, int? treatyVersion, string reinsurer, string currency, DateOnly entryDate, string kind, decimal amount,
        string sourceType, Guid sourceId, string itemKey, string? layerCode = null, string? basis = null) => new()
    {
        Id = Guid.CreateVersion7(), TreatyCode = Guard.MaxLength(treatyCode, 15), TreatyVersion = treatyVersion,
        Reinsurer = Guard.MaxLength(reinsurer, Participants.RecordedReinsurerMaxLength), Currency = Guard.MaxLength(currency, 3), EntryDate = entryDate, Kind = kind,
        Amount = decimal.Round(amount, 2) == amount ? amount : throw new ArgumentOutOfRangeException(nameof(amount), "A line's amount is to the cent."),
        SourceType = Guard.MaxLength(sourceType, 20), SourceId = Guard.NotEmpty(sourceId), ItemKey = Guard.MaxLength(itemKey, 60),
        LayerCode = layerCode is null ? null : Guard.MaxLength(layerCode, 120), Basis = basis,
    };

    /// <summary>
    /// A signed amount split across participants by their shares (REI-004), by the largest remainder as slice 1 splits cessions: the parts total it exactly.
    /// An amount below 0 is split as its size, each part then below 0.
    /// </summary>
    public static IReadOnlyList<decimal> Split(decimal amount, IReadOnlyList<ParticipantShare> shares) =>
        amount < 0 ? Participants.Split(-amount, shares).Select(p => -p).ToList() : Participants.Split(amount, shares);
}

/// <summary>The kinds of subject premium (reinsurance.subject_premium.kind).</summary>
public static class SubjectPremiumKinds
{
    public const string Written = "WRITTEN";
    public const string Returned = "RETURNED";
    public const string Inuring = "INURING";
}

/// <summary>
/// Subject premium as it is written (Ade's decisions record of 2 January 2027, Reinsurance slice 4): a policy's own-share gross written premium, a return
/// of it, or the premium ceded to facultative reinsurance that inures to an excess of loss treaty's benefit. Never changed (insert-only).
/// </summary>
public sealed class SubjectPremiumEntry : Entity<Guid>, ITenantScoped
{
    private SubjectPremiumEntry()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid SourceEventId { get; private set; }

    public string Kind { get; private set; } = "";

    public string SourceDomain { get; private set; } = "";

    public Guid PolicyRef { get; private set; }

    public string ProductCode { get; private set; } = "";

    public DateOnly WrittenOn { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = "";

    public Guid? CessionId { get; private set; }

    public static SubjectPremiumEntry For(Guid sourceEventId, string kind, string sourceDomain, Guid policyRef, string productCode, DateOnly writtenOn, decimal amount,
        string currency, Guid? cessionId = null) => new()
    {
        Id = Guid.CreateVersion7(), SourceEventId = Guard.NotEmpty(sourceEventId), Kind = kind, SourceDomain = Guard.MaxLength(sourceDomain, 10), PolicyRef = policyRef,
        ProductCode = Guard.MaxLength(productCode, 15), WrittenOn = writtenOn, Amount = TreatyMath.Money(amount), Currency = Guard.MaxLength(currency, 3),
        CessionId = cessionId,
    };
}

/// <summary>An excess of loss treaty version's subject premium: what was written, returned and ceded to inuring reinsurance, and the net of them.</summary>
public sealed record SubjectPremium(decimal Written, decimal Returned, decimal Inuring, decimal Net, int Entries)
{
    /// <summary>
    /// Gross net premium income: written, less returns, less the inuring reinsurance's premium. TODO(spec): the facultative premium inures only when the
    /// treaty's net loss deducts facultative recoveries, the same reinsurance its losses are net of (OQ-249 item 3).
    /// </summary>
    public static SubjectPremium Of(IReadOnlyList<SubjectPremiumEntry> entries, bool deductInuring)
    {
        var written = entries.Where(e => e.Kind == SubjectPremiumKinds.Written).Sum(e => e.Amount);
        var returned = entries.Where(e => e.Kind == SubjectPremiumKinds.Returned).Sum(e => e.Amount);
        var inuring = deductInuring ? entries.Where(e => e.Kind == SubjectPremiumKinds.Inuring).Sum(e => e.Amount) : 0m;
        return new SubjectPremium(written, returned, inuring, written - returned - inuring, entries.Count);
    }
}

/// <summary>REI-016: an account period: a month (yyyy-MM), quarter (yyyy-Qn), half year (yyyy-Hn) or year (yyyy).</summary>
public static class AccountPeriods
{
    public static Result<(DateOnly From, DateOnly To)> Parse(string periodCode)
    {
        if (periodCode.Length == 4 && int.TryParse(periodCode, NumberStyles.None, CultureInfo.InvariantCulture, out var whole) && whole >= 2000)
        {
            return (new DateOnly(whole, 1, 1), new DateOnly(whole, 12, 31));
        }

        if (periodCode.Length == 7 && int.TryParse(periodCode[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year >= 2000)
        {
            switch (periodCode[4..6])
            {
                case "-Q" when periodCode[6] is >= '1' and <= '4':
                    var quarter = new DateOnly(year, ((periodCode[6] - '1') * 3) + 1, 1);
                    return (quarter, quarter.AddMonths(3).AddDays(-1));
                case "-H" when periodCode[6] is '1' or '2':
                    var half = new DateOnly(year, periodCode[6] == '1' ? 1 : 7, 1);
                    return (half, half.AddMonths(6).AddDays(-1));
            }

            if (DateOnly.TryParseExact(periodCode + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
            {
                return (month, month.AddMonths(1).AddDays(-1));
            }
        }

        return Error.Validation(ReinsuranceErrorCodes.PeriodInvalid, $"{periodCode} is not an account period (yyyy-MM, yyyy-Qn, yyyy-Hn or yyyy).");
    }
}

public enum TechnicalAccountStatus
{
    PendingClose,
    Closed,
    Rejected,
    ReversalPending,
    Reversed,
}

/// <summary>The totals of a technical account by kind of line, each signed from the participant's side; their sum is the balance.</summary>
public sealed record AccountTotals(decimal CededPremium, decimal DepositPremium, decimal AdjustmentPremium, decimal ReinstatementPremium, decimal Recoveries,
    decimal RecoveriesReturned)
{
    public decimal Balance => CededPremium + DepositPremium + AdjustmentPremium + ReinstatementPremium + Recoveries + RecoveriesReturned;

    public static AccountTotals Of(IEnumerable<TechnicalAccountLine> lines)
    {
        var all = lines.ToList();
        decimal Sum(string kind) => all.Where(l => l.Kind == kind).Sum(l => l.Amount);
        return new AccountTotals(Sum(AccountLineKinds.CededPremium), Sum(AccountLineKinds.DepositPremium), Sum(AccountLineKinds.AdjustmentPremium),
            Sum(AccountLineKinds.ReinstatementPremium), Sum(AccountLineKinds.Recovery), Sum(AccountLineKinds.RecoveryReturned));
    }
}

public sealed record TechnicalAccountClosed(Guid AccountId, string NoteNumber, string NoteKind, string TreatyCode, string Reinsurer, string PeriodCode, DateOnly NoteDate,
    string Currency, AccountTotals Totals, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record TechnicalAccountReversed(Guid AccountId, string NoteNumber, string ReversalNoteNumber, string TreatyCode, string Reinsurer, string PeriodCode,
    DateOnly ReversedOn, string Currency, AccountTotals Totals, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The TechnicalAccount aggregate (reinsurance.technical_account; REI-016, REI-023; OQ-231 slice 4): a treaty's account with one participant for a period.
/// One person requests its close, which fixes the lines it holds (every open line dated on or before the period's end); a second person closes it into a
/// debit note (the participant owes the tenant: the balance is below 0) or a credit note (the tenant owes the participant), numbered and posted to
/// Finance through versioned posting rules; or rejects it, freeing its lines (SRS-002). A closed account is a statement: never changed, and corrected
/// only by its reversal, requested with a reason and approved by a second person, which issues a note of the other kind and frees its lines again for a
/// new account (FIN-002, FIN-003).
/// TODO(spec): a balance of exactly 0 is a credit note of 0.00; a reversal note is of the other kind and takes that kind's next number (OQ-249 items 8, 10).
/// </summary>
public sealed class TechnicalAccount : AggregateRoot<Guid>
{
    public const string DebitNote = "DEBIT";
    public const string CreditNote = "CREDIT";
    public const int ReasonMaxLength = 500;

    private readonly List<TechnicalAccountEntry> _entries = [];

    private TechnicalAccount()
    {
    }

    public IReadOnlyList<TechnicalAccountEntry> Entries => _entries;

    public string TreatyCode { get; private set; } = "";

    public string Reinsurer { get; private set; } = "";

    public string Currency { get; private set; } = "";

    public string PeriodCode { get; private set; } = "";

    public DateOnly PeriodFrom { get; private set; }

    public DateOnly PeriodTo { get; private set; }

    public TechnicalAccountStatus Status { get; private set; }

    public decimal CededPremium { get; private set; }

    public decimal DepositPremium { get; private set; }

    public decimal AdjustmentPremium { get; private set; }

    public decimal ReinstatementPremium { get; private set; }

    public decimal Recoveries { get; private set; }

    public decimal RecoveriesReturned { get; private set; }

    public decimal Balance { get; private set; }

    public Guid RequestedBy { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public string? NoteKind { get; private set; }

    public string? NoteNumber { get; private set; }

    public DateOnly? NoteDate { get; private set; }

    public string? ReversalReason { get; private set; }

    public Guid? ReversalRequestedBy { get; private set; }

    public DateTimeOffset? ReversalRequestedAt { get; private set; }

    public Guid? ReversedBy { get; private set; }

    public DateTimeOffset? ReversedAt { get; private set; }

    public string? ReversalNoteNumber { get; private set; }

    public DateOnly? ReversalDate { get; private set; }

    public AccountTotals Totals => new(CededPremium, DepositPremium, AdjustmentPremium, ReinstatementPremium, Recoveries, RecoveriesReturned);

    /// <summary>Whether the account holds its lines: it is waiting to close, closed, or waiting to be reversed.</summary>
    public static bool Stands(TechnicalAccountStatus status) =>
        status is TechnicalAccountStatus.PendingClose or TechnicalAccountStatus.Closed or TechnicalAccountStatus.ReversalPending;

    /// <summary>The note kind a balance makes: below 0 the participant owes the tenant (a debit note); otherwise a credit note.</summary>
    public static string NoteKindOf(decimal balance) => balance < 0 ? DebitNote : CreditNote;

    /// <summary>Command CloseTechnicalAccount: the close requested, with the open lines it will hold.</summary>
    public static TechnicalAccount RequestClose(Guid id, string treatyCode, string reinsurer, string currency, string periodCode, DateOnly from, DateOnly to,
        IReadOnlyList<TechnicalAccountLine> lines, Guid requestedBy, DateTimeOffset now)
    {
        var totals = AccountTotals.Of(lines);
        var account = new TechnicalAccount
        {
            Id = Guard.NotEmpty(id), TreatyCode = Guard.MaxLength(treatyCode, 15), Reinsurer = Guard.MaxLength(reinsurer, Participants.RecordedReinsurerMaxLength),
            Currency = Guard.MaxLength(currency, 3), PeriodCode = Guard.MaxLength(periodCode, 7), PeriodFrom = from, PeriodTo = to,
            Status = TechnicalAccountStatus.PendingClose, CededPremium = totals.CededPremium, DepositPremium = totals.DepositPremium,
            AdjustmentPremium = totals.AdjustmentPremium, ReinstatementPremium = totals.ReinstatementPremium, Recoveries = totals.Recoveries,
            RecoveriesReturned = totals.RecoveriesReturned, Balance = totals.Balance, RequestedBy = requestedBy, RequestedAt = now,
        };
        account._entries.AddRange(lines.Select(l => TechnicalAccountEntry.For(account.Id, l.Id)));
        account.MarkChanged();
        return account;
    }

    /// <summary>Whether <paramref name="checker"/> may decide what waits: a close or a reversal, requested by someone else (SRS-002).</summary>
    public Result CanDecide(Guid checker) => Status switch
    {
        TechnicalAccountStatus.PendingClose => MakerChecker.EnsureDifferentPeople(RequestedBy.ToString(), checker.ToString()),
        TechnicalAccountStatus.ReversalPending => MakerChecker.EnsureDifferentPeople(ReversalRequestedBy!.Value.ToString(), checker.ToString()),
        _ => Error.Conflict(ErrorCodes.InvalidStateTransition, $"Technical account {PeriodCode} of {TreatyCode} with {Reinsurer} has nothing waiting for a decision."),
    };

    /// <summary>The note kind the decision issues when approved: the account's own, or for a reversal the other.</summary>
    public string NoteKindToIssue => Status == TechnicalAccountStatus.ReversalPending
        ? NoteKind == DebitNote ? CreditNote : DebitNote
        : NoteKindOf(Balance);

    /// <summary>A second person closes the account into its note, numbered <paramref name="noteNumber"/>, dated <paramref name="on"/>.</summary>
    public Result Close(Guid checker, string noteNumber, DateOnly on, DateTimeOffset now)
    {
        if (Status != TechnicalAccountStatus.PendingClose)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Technical account {PeriodCode} is {Status}, not waiting to close.");
        }

        var allowed = CanDecide(checker);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        (Status, DecidedBy, DecidedAt, NoteKind, NoteNumber, NoteDate) = (TechnicalAccountStatus.Closed, checker, now, NoteKindOf(Balance), Guard.MaxLength(noteNumber, 20), on);
        Raise(new TechnicalAccountClosed(Id, NoteNumber, NoteKind, TreatyCode, Reinsurer, PeriodCode, on, Currency, Totals, now));
        return Result.Success();
    }

    /// <summary>A second person rejects what waits: a close (the lines are free again) or a reversal (the account stays closed).</summary>
    public Result Reject(Guid checker, DateTimeOffset now)
    {
        var allowed = CanDecide(checker);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (Status == TechnicalAccountStatus.PendingClose)
        {
            (Status, DecidedBy, DecidedAt) = (TechnicalAccountStatus.Rejected, checker, now);
        }
        else
        {
            (Status, ReversalReason, ReversalRequestedBy, ReversalRequestedAt) = (TechnicalAccountStatus.Closed, null, null, null);
        }

        MarkChanged();
        return Result.Success();
    }

    /// <summary>Command ReverseTechnicalAccount: a closed account's reversal requested, with its reason, for a second person to approve.</summary>
    public Result RequestReversal(string reason, Guid requestedBy, DateTimeOffset now)
    {
        if (Status != TechnicalAccountStatus.Closed)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Technical account {PeriodCode} is {Status}; only a closed account is reversed.");
        }

        (Status, ReversalReason, ReversalRequestedBy, ReversalRequestedAt) =
            (TechnicalAccountStatus.ReversalPending, Guard.MaxLength(Guard.NotNullOrWhiteSpace(reason), ReasonMaxLength), requestedBy, now);
        MarkChanged();
        return Result.Success();
    }

    /// <summary>A second person approves the reversal: a note of the other kind, numbered <paramref name="noteNumber"/>; the lines are free again.</summary>
    public Result Reverse(Guid checker, string noteNumber, DateOnly on, DateTimeOffset now)
    {
        if (Status != TechnicalAccountStatus.ReversalPending)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"Technical account {PeriodCode} is {Status}, not waiting to be reversed.");
        }

        var allowed = CanDecide(checker);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        (Status, ReversedBy, ReversedAt, ReversalNoteNumber, ReversalDate) = (TechnicalAccountStatus.Reversed, checker, now, Guard.MaxLength(noteNumber, 20), on);
        Raise(new TechnicalAccountReversed(Id, NoteNumber!, ReversalNoteNumber, TreatyCode, Reinsurer, PeriodCode, on, Currency, Totals, now));
        return Result.Success();
    }
}

/// <summary>A line a technical account holds (reinsurance.technical_account_entry), fixed when its close is requested. Never changed.</summary>
public sealed class TechnicalAccountEntry : Entity<Guid>, ITenantScoped
{
    private TechnicalAccountEntry()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid LineId { get; private set; }

    internal static TechnicalAccountEntry For(Guid accountId, Guid lineId) => new() { Id = Guid.CreateVersion7(), AccountId = accountId, LineId = lineId };
}

/// <summary>OQ-243 item 7: what a layer recovery has over-recovered changed; the change is returned to the participants through the technical accounts.</summary>
public sealed record LayerOverRecoveryChanged(Guid LayerRecoveryId, string TreatyCode, int TreatyVersion, string LayerCode, int LayerNo, string OccurrenceKey,
    decimal Change, decimal OverRecovered, string Currency, DateTimeOffset OccurredAt) : IDomainEvent;
