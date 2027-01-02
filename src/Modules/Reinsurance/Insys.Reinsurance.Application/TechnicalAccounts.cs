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
using System.Text.Json;
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.General.Contracts;
using Insys.Reinsurance.Domain;

namespace Insys.Reinsurance.Application;

/// <summary>The technical accounts' records (REI-016, OQ-231 slice 4): lines, accounts and subject premium.</summary>
public interface ITechnicalAccountRepository
{
    /// <summary>Whether a line exists already for the source and item, saved or added in this unit of work.</summary>
    Task<bool> LineExists(string kind, Guid sourceId, string reinsurer, string itemKey, CancellationToken cancellationToken);

    /// <summary>The lines of a treaty (and version) and layer of the given kinds, saved and added, every participant's.</summary>
    Task<IReadOnlyList<TechnicalAccountLine>> LayerLines(string treatyCode, int treatyVersion, string layerCode, IReadOnlyCollection<string> kinds,
        CancellationToken cancellationToken);

    /// <summary>A treaty's lines with a participant in a currency that no standing account holds, dated on or before <paramref name="upTo"/>, oldest first.</summary>
    Task<IReadOnlyList<TechnicalAccountLine>> OpenLines(string treatyCode, string reinsurer, string currency, DateOnly upTo, CancellationToken cancellationToken);

    /// <summary>Lines by treaty and participant, open only or all, by ID after <paramref name="afterId"/>, each with the standing account holding it.</summary>
    Task<IReadOnlyList<(TechnicalAccountLine Line, Guid? AccountId)>> Lines(string? treatyCode, string? reinsurer, bool openOnly, Guid? afterId, int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TechnicalAccountLine>> LinesOf(Guid accountId, CancellationToken cancellationToken);

    Task<TechnicalAccount?> Account(Guid id, CancellationToken cancellationToken);

    /// <summary>A treaty's accounts with a participant in a currency, of any status.</summary>
    Task<IReadOnlyList<TechnicalAccount>> Accounts(string treatyCode, string reinsurer, string currency, CancellationToken cancellationToken);

    Task<IReadOnlyList<TechnicalAccount>> Accounts(string? treatyCode, string? reinsurer, TechnicalAccountStatus? status, string? periodCode, Guid? afterId, int limit,
        CancellationToken cancellationToken);

    /// <summary>Subject premium written from <paramref name="from"/> to <paramref name="to"/>, both counted.</summary>
    Task<IReadOnlyList<SubjectPremiumEntry>> SubjectPremiums(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    void Add(TechnicalAccountLine line);

    void Add(TechnicalAccount account);

    void Add(SubjectPremiumEntry entry);
}

/// <summary>
/// OQ-249 item 9: a debit or credit note's number, from the tenant's counter for the note type and the year of its date, taken in the transaction that
/// issues the note, as X5 numbers Billing's fiscal documents: RDN-2027-000001, RCN-2027-000001.
/// </summary>
public interface INoteNumbers
{
    Task<string> Take(string noteKind, DateOnly on, CancellationToken cancellationToken);
}

/// <summary>
/// REI-016 (OQ-231 slice 4): what each participant is owed or owes under a treaty, a line for each source as Reinsurance's own events record it, each
/// participant's part split by its share by the largest remainder (REI-004), dated the business day it was booked. Ceded premium (a proportional treaty's
/// cession, or its change on a recalculation), recoveries when billed, reinstatement premium when due, and what a recalculation left over-recovered.
/// Facultative arrangements have no treaty account: placements are slice 9 (REI-019); their premium inures to subject premium instead.
/// TODO(spec): lines are dated the business day they are booked; a recovery joins the account when billed, not when identified (OQ-249 items 5, 6).
/// </summary>
public sealed class AccountLines(IReinsuranceRepository reinsurance, ITechnicalAccountRepository accounts, IReinsuranceCodes codes, IBusinessDate businessDate) :
    IIntegrationEventHandler<Contracts.CessionCalculated>,
    IIntegrationEventHandler<Contracts.RecoveryBilled>,
    IIntegrationEventHandler<Contracts.ReinstatementPremiumDue>,
    IIntegrationEventHandler<Contracts.LayerOverRecoveryChanged>
{
    public async Task Handle(Contracts.CessionCalculated e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await reinsurance.CessionById(e.CessionId, cancellationToken) is not { } cession)
        {
            return;
        }

        if (cession.ArrangementCode is not null)
        {
            // Subject premium: facultative premium inures to the excess of loss treaties' benefit (Ade's decisions record, Reinsurance slice 4).
            if (cession.SourceDomain == GeneralRatingSubjects.SourceDomain && e.PremiumChange != 0)
            {
                accounts.Add(SubjectPremiumEntry.For(envelope.EventId, SubjectPremiumKinds.Inuring, cession.SourceDomain, cession.SourceId, cession.ProductCode,
                    cession.SupersedesId is null ? cession.PeriodStart : businessDate.DateOf(envelope.OccurredAt), e.PremiumChange, cession.Currency, cession.Id));
            }

            return;
        }

        var before = cession.SupersedesId is { } previous && await reinsurance.CessionById(previous, cancellationToken) is { } superseded
            ? superseded.Participants.ToDictionary(p => p.Reinsurer, p => p.CededPremium, StringComparer.Ordinal)
            : [];
        var day = businessDate.DateOf(envelope.OccurredAt);
        var parts = cession.Participants.Select(p => (p.Reinsurer, Amount: p.CededPremium)).ToList();
        parts.AddRange(before.Keys.Except(parts.Select(p => p.Reinsurer)).Select(r => (r, 0m)));
        foreach (var (reinsurer, amount) in parts)
        {
            var change = amount - before.GetValueOrDefault(reinsurer);
            if (change != 0)
            {
                await Add(TechnicalAccountLine.For(cession.TreatyCode, cession.TreatyVersion, reinsurer, cession.Currency, day, AccountLineKinds.CededPremium, change,
                    "CESSION", cession.Id, "-"), cancellationToken);
            }
        }
    }

    public async Task Handle(Contracts.RecoveryBilled e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await reinsurance.Recovery(e.RecoveryId, cancellationToken) is not { } recovery || await Facultative(recovery, cancellationToken))
        {
            return;
        }

        // A recovery identified before REI-004 has no parts: it has no participant to account with (OQ-249 item 6).
        foreach (var part in recovery.Participants)
        {
            await Add(TechnicalAccountLine.For(recovery.TreatyCode, null, part.Reinsurer, recovery.Currency, e.BilledOn, AccountLineKinds.Recovery, -part.Recoverable,
                "RI_RECOVERY", recovery.Id, "-"), cancellationToken);
        }
    }

    /// <summary>REI-008: the reinstatement premium due, split by the shares the recovery was split by.</summary>
    public async Task Handle(Contracts.ReinstatementPremiumDue e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await reinsurance.Recovery(e.RecoveryId, cancellationToken) is not { } recovery)
        {
            return;
        }

        var shares = recovery.Participants.OrderBy(p => p.Sequence).Select(p => new ParticipantShare(p.Reinsurer, p.SharePct)).ToList();
        if (Participants.Problem(shares) is not null)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyNotApplicable, e.TreatyCode);
        }

        var day = businessDate.DateOf(envelope.OccurredAt);
        foreach (var line in e.Lines.Where(l => l.Premium > 0))
        {
            var parts = TechnicalAccountLine.Split(line.Premium, shares);
            for (var i = 0; i < shares.Count; i++)
            {
                await Add(TechnicalAccountLine.For(e.TreatyCode, e.TreatyVersion, shares[i].Reinsurer, e.Currency, day, AccountLineKinds.ReinstatementPremium, parts[i],
                    "RI_RECOVERY", recovery.Id, $"{line.LayerNo}:{line.ReinstatementNo}", line.LayerCode), cancellationToken);
            }
        }
    }

    /// <summary>OQ-243 item 7: what is over-recovered is returned to the participants by the treaty version's shares; a treaty whose shares can't be applied parks.</summary>
    public async Task Handle(Contracts.LayerOverRecoveryChanged e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var shares = await codes.TreatyVersion(e.TreatyCode, e.TreatyVersion, cancellationToken) is { } treaty ? treaty.Participants : [];
        if (Participants.Problem(shares) is not null)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.TreatyNotApplicable, e.TreatyCode);
        }

        var parts = TechnicalAccountLine.Split(e.Change, shares);
        var day = businessDate.DateOf(envelope.OccurredAt);
        var basis = JsonSerializer.Serialize(new { occurrenceKey = e.OccurrenceKey, overRecovered = e.OverRecovered, change = e.Change });
        for (var i = 0; i < shares.Count; i++)
        {
            if (parts[i] != 0)
            {
                await Add(TechnicalAccountLine.For(e.TreatyCode, e.TreatyVersion, shares[i].Reinsurer, e.Currency, day, AccountLineKinds.RecoveryReturned, parts[i],
                    "LAYER_RECOVERY", e.LayerRecoveryId, envelope.EventId.ToString("N"), e.LayerCode, basis), cancellationToken);
            }
        }
    }

    private async Task<bool> Facultative(ReinsuranceRecovery recovery, CancellationToken cancellationToken) =>
        recovery.CessionId is { } id && await reinsurance.CessionById(id, cancellationToken) is { ArrangementCode: not null };

    private async Task Add(TechnicalAccountLine line, CancellationToken cancellationToken)
    {
        if (!await accounts.LineExists(line.Kind, line.SourceId, line.Reinsurer, line.ItemKey, cancellationToken))
        {
            accounts.Add(line);
        }
    }
}

/// <summary>
/// Subject premium (Ade's decisions record of 2 January 2027, Reinsurance slice 4): the tenant's own-share gross written premium, from General's
/// events: a policy's annual premium when issued, an endorsement's premium change (a return when below 0), and a cancellation's refund as a return; each
/// at the tenant's share of a co-insured policy (GEN-012), by product and the date it is written for.
/// TODO(spec): written premium is the annual premium on issue and the endorsement's premium delta, as General raises them; Life premium isn't subject
/// premium until a Life excess of loss treaty asks for it (OQ-249 items 1 and 2).
/// </summary>
public sealed class SubjectPremiums(ITechnicalAccountRepository accounts, IGeneralCoInsurance coInsurance, ITenantContext tenant) :
    IIntegrationEventHandler<GeneralPolicyIssued>,
    IIntegrationEventHandler<GeneralPolicyEndorsed>,
    IIntegrationEventHandler<GeneralPolicyCancelled>
{
    public Task Handle(GeneralPolicyIssued e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        Add(envelope, SubjectPremiumKinds.Written, e.PolicyId, e.ProductCode, e.PeriodStart, Own(e.AnnualPremium, e.CoInsurance), e.Currency);
        return Task.CompletedTask;
    }

    public Task Handle(GeneralPolicyEndorsed e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var change = Own(e.PremiumDelta, e.CoInsurance);
        Add(envelope, change < 0 ? SubjectPremiumKinds.Returned : SubjectPremiumKinds.Written, e.PolicyId, e.ProductCode, e.EffectiveDate, Math.Abs(change), e.Currency);
        return Task.CompletedTask;
    }

    public async Task Handle(GeneralPolicyCancelled e, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var arrangement = await coInsurance.InEffect(tenant.RequireTenantId(), e.PolicyId, e.EffectiveDate, cancellationToken);
        Add(envelope, SubjectPremiumKinds.Returned, e.PolicyId, e.ProductCode, e.EffectiveDate, Own(e.RefundAmount, arrangement), e.Currency);
    }

    private static decimal Own(decimal amount, GeneralCoInsurance? arrangement) =>
        arrangement is null ? amount : GeneralCoInsurance.ShareOf(amount, arrangement.OwnSharePct);

    private void Add(EventEnvelope envelope, string kind, Guid policy, string product, DateOnly writtenOn, decimal amount, string currency)
    {
        if (amount != 0)
        {
            accounts.Add(SubjectPremiumEntry.For(envelope.EventId, kind, GeneralRatingSubjects.SourceDomain, policy, product, writtenOn, amount, currency));
        }
    }
}

/// <summary>
/// An excess of loss treaty version's subject premium: the entries written in its period for the products its cession rules name on the day each was
/// written, in the treaty version that is in force then (the same test as a claim's, OQ-243 item 4), net of returns and, when its net loss deducts
/// facultative recoveries, of the facultative premium. Entries in another currency than the layers' are refused until exchange rates apply (X1).
/// </summary>
internal sealed class SubjectPremiumCalculator(ITechnicalAccountRepository accounts, IReinsuranceCodes codes)
{
    public async Task<Result<(SubjectPremium Premium, IReadOnlyList<TreatyLayer> Layers)>> For(TreatyTerms treaty, DateOnly day, CancellationToken cancellationToken)
    {
        var terms = ExcessOfLoss.Terms(treaty, await codes.Layers(treaty.TreatyCode, treaty.Version, day, cancellationToken));
        if (terms.IsFailure)
        {
            return terms.Error;
        }

        var currency = terms.Value.Layers[0].Currency;
        var cache = new Dictionary<(string, DateOnly), bool>();
        var covered = new List<SubjectPremiumEntry>();
        foreach (var entry in await accounts.SubjectPremiums(treaty.PeriodFrom, treaty.PeriodTo, cancellationToken))
        {
            if (!cache.TryGetValue((entry.ProductCode, entry.WrittenOn), out var applies))
            {
                applies = (await codes.ArrangementsFor(entry.ProductCode, entry.WrittenOn, cancellationToken))
                    .Any(a => a.Treaty.TreatyCode == treaty.TreatyCode && a.Treaty.Version == treaty.Version);
                cache[(entry.ProductCode, entry.WrittenOn)] = applies;
            }

            if (applies)
            {
                covered.Add(entry);
            }
        }

        if (covered.FirstOrDefault(e => e.Currency != currency) is { } other)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported,
                $"Treaty {treaty.TreatyCode} version {treaty.Version}'s subject premium includes {other.Currency}, not its layers' {currency}: exchange rates don't apply yet.");
        }

        return (SubjectPremium.Of(covered, terms.Value.NetLoss.DeductFacultative), terms.Value.Layers);
    }
}

/// <summary>A line of a technical account: the participant's part of one source, signed from the participant's side.</summary>
/// <param name="AccountId">The standing account holding it; null while it is open.</param>
public sealed record AccountLineView(Guid Id, [property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, int? TreatyVersion,
    string Reinsurer, string Currency, DateOnly EntryDate,
    [property: OneOf("CEDED_PREMIUM", "DEPOSIT_PREMIUM", "ADJUSTMENT_PREMIUM", "REINSTATEMENT_PREMIUM", "RECOVERY", "RECOVERY_RETURNED")] string Kind,
    decimal Amount, [property: OneOf("CESSION", "RI_RECOVERY", "LAYER_RECOVERY", "TREATY_LAYER")] string SourceType, Guid SourceId, string ItemKey,
    [property: CodeList("reinsurance.cfg_treaty_layers", "code")] string? LayerCode, JsonElement? Basis, Guid? AccountId)
{
    public static AccountLineView From(TechnicalAccountLine l, Guid? accountId) => new(l.Id, l.TreatyCode, l.TreatyVersion, l.Reinsurer, l.Currency, l.EntryDate, l.Kind,
        l.Amount, l.SourceType, l.SourceId, l.ItemKey, l.LayerCode, l.Basis is null ? null : JsonDocument.Parse(l.Basis).RootElement.Clone(), accountId);
}

/// <summary>
/// REI-016, REI-023: a treaty's technical account with one participant for a period, its totals by kind (signed from the participant's side) and its
/// balance, and its note: a debit note when the participant owes the tenant (balance below 0), a credit note otherwise.
/// </summary>
/// <param name="Lines">The lines it holds; on a list, empty.</param>
public sealed record TechnicalAccountView(Guid Id, [property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, string Reinsurer,
    string Currency, string PeriodCode, DateOnly PeriodFrom, DateOnly PeriodTo, TechnicalAccountStatus Status, decimal CededPremium, decimal DepositPremium,
    decimal AdjustmentPremium, decimal ReinstatementPremium, decimal Recoveries, decimal RecoveriesReturned, decimal Balance, Guid RequestedBy,
    DateTimeOffset RequestedAt, Guid? DecidedBy, DateTimeOffset? DecidedAt, [property: OneOf("DEBIT", "CREDIT")] string? NoteKind, string? NoteNumber,
    DateOnly? NoteDate, string? ReversalReason, Guid? ReversalRequestedBy, Guid? ReversedBy, string? ReversalNoteNumber, DateOnly? ReversalDate, long RowVersion,
    IReadOnlyList<AccountLineView> Lines)
{
    public static TechnicalAccountView From(TechnicalAccount a, IReadOnlyList<TechnicalAccountLine> lines) => new(a.Id, a.TreatyCode, a.Reinsurer, a.Currency,
        a.PeriodCode, a.PeriodFrom, a.PeriodTo, a.Status, a.CededPremium, a.DepositPremium, a.AdjustmentPremium, a.ReinstatementPremium, a.Recoveries,
        a.RecoveriesReturned, a.Balance, a.RequestedBy, a.RequestedAt, a.DecidedBy, a.DecidedAt, a.NoteKind, a.NoteNumber, a.NoteDate, a.ReversalReason,
        a.ReversalRequestedBy, a.ReversedBy, a.ReversalNoteNumber, a.ReversalDate, a.RowVersion,
        lines.OrderBy(l => l.EntryDate).ThenBy(l => l.Id).Select(l => AccountLineView.From(l, TechnicalAccount.Stands(a.Status) ? a.Id : null)).ToList());
}

/// <summary>An excess of loss treaty version's subject premium (gross net premium income) and how it is made up.</summary>
/// <param name="Inuring">The facultative premium deducted: 0 when the treaty's net loss doesn't deduct facultative recoveries.</param>
public sealed record SubjectPremiumView([property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, int TreatyVersion,
    DateOnly PeriodFrom, DateOnly PeriodTo, string Currency, decimal Written, decimal Returned, decimal Inuring, decimal SubjectPremium, int Entries);

/// <summary>REI-011: one instalment of a layer's deposit premium: due, and whether it is charged to the participants, and in which account.</summary>
public sealed record DepositInstalmentView(int No, DateOnly DueDate, decimal Pct, decimal Amount, bool Charged, decimal ChargedAmount);

/// <summary>
/// REI-011, REI-012: a layer's minimum and deposit premium, its instalments due against charged, and its adjustment on subject premium. What is paid is
/// recorded when reinsurance receipts and payments come (slice 8, REI-018); until then an account's note is what the participant owes or is owed.
/// </summary>
/// <param name="DepositPremium">Null, with the other terms, until the layer states them (A-3).</param>
public sealed record LayerPremiumView([property: CodeList("reinsurance.cfg_treaty_layers", "code")] string LayerCode, int LayerNo, string Currency,
    decimal? DepositPremium, decimal? MinimumPremium, decimal? AdjustableRatePct, IReadOnlyList<DepositInstalmentView> Instalments, decimal DepositCharged,
    decimal AdjustmentCharged, bool Adjusted);

public sealed record ListTechnicalAccounts(string? TreatyCode, string? Reinsurer, TechnicalAccountStatus? Status, string? PeriodCode, Guid? AfterId, int Limit)
    : IQuery<IReadOnlyList<TechnicalAccountView>>;

public sealed record GetTechnicalAccount(Guid AccountId) : IQuery<TechnicalAccountView>;

public sealed record ListTechnicalAccountLines(string? TreatyCode, string? Reinsurer, bool OpenOnly, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<AccountLineView>>;

public sealed record GetSubjectPremium(string TreatyCode, int? TreatyVersion) : IQuery<SubjectPremiumView>;

public sealed record GetLayerPremiums(string TreatyCode, int? TreatyVersion) : IQuery<IReadOnlyList<LayerPremiumView>>;

/// <summary>Command CloseTechnicalAccount: a treaty's account with a participant for a period, for a second person to close into its note (SRS-002).</summary>
public sealed record CloseTechnicalAccount([property: CodeList("reinsurance.cfg_treaty_definitions", "treaty_code")] string TreatyCode, string Reinsurer,
    string Currency, string PeriodCode) : ICommand<TechnicalAccountView>;

/// <summary>Command DecideTechnicalAccount: a second person approves or rejects the close or reversal waiting on the account.</summary>
public sealed record DecideTechnicalAccount(Guid AccountId, bool Approve) : ICommand<TechnicalAccountView>;

/// <summary>Command ReverseTechnicalAccount: a closed account's reversal, with its reason, for a second person to approve (FIN-003).</summary>
public sealed record ReverseTechnicalAccount(Guid AccountId, string Reason) : ICommand<TechnicalAccountView>;

/// <summary>Command ChargeDepositPremium (REI-011): every deposit instalment of the treaty version's layers due by today and not yet charged.</summary>
public sealed record ChargeDepositPremium(string TreatyCode, int TreatyVersion) : ICommand<IReadOnlyList<AccountLineView>>;

/// <summary>Command AdjustLayerPremium (REI-012): after the treaty period, each layer's premium adjusted on subject premium, less what was charged.</summary>
public sealed record AdjustLayerPremium(string TreatyCode, int TreatyVersion) : ICommand<IReadOnlyList<AccountLineView>>;

public sealed class CloseTechnicalAccountValidator : AbstractValidator<CloseTechnicalAccount>
{
    public CloseTechnicalAccountValidator()
    {
        RuleFor(c => c.TreatyCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.Reinsurer).NotEmpty().MaximumLength(Participants.RecordedReinsurerMaxLength);
        RuleFor(c => c.Currency).NotEmpty().Length(3);
        RuleFor(c => c.PeriodCode).NotEmpty().MaximumLength(7);
    }
}

public sealed class ReverseTechnicalAccountValidator : AbstractValidator<ReverseTechnicalAccount>
{
    public ReverseTechnicalAccountValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(TechnicalAccount.ReasonMaxLength);
}

public sealed class ListTechnicalAccountsValidator : AbstractValidator<ListTechnicalAccounts>
{
    public ListTechnicalAccountsValidator()
    {
        RuleFor(q => q.TreatyCode).MaximumLength(15);
        RuleFor(q => q.Reinsurer).MaximumLength(Participants.RecordedReinsurerMaxLength);
        RuleFor(q => q.PeriodCode).MaximumLength(7);
    }
}

internal sealed class TechnicalAccountQueries(ITechnicalAccountRepository accounts, IReinsuranceCodes codes, IBusinessDate businessDate) :
    IQueryHandler<ListTechnicalAccounts, IReadOnlyList<TechnicalAccountView>>,
    IQueryHandler<GetTechnicalAccount, TechnicalAccountView>,
    IQueryHandler<ListTechnicalAccountLines, IReadOnlyList<AccountLineView>>,
    IQueryHandler<GetSubjectPremium, SubjectPremiumView>,
    IQueryHandler<GetLayerPremiums, IReadOnlyList<LayerPremiumView>>
{
    public async Task<Result<IReadOnlyList<TechnicalAccountView>>> Handle(ListTechnicalAccounts query, CancellationToken cancellationToken) =>
        (await accounts.Accounts(query.TreatyCode, query.Reinsurer, query.Status, query.PeriodCode, query.AfterId, Math.Clamp(query.Limit, 1, 200), cancellationToken))
        .Select(a => TechnicalAccountView.From(a, [])).ToList();

    public async Task<Result<TechnicalAccountView>> Handle(GetTechnicalAccount query, CancellationToken cancellationToken) =>
        await accounts.Account(query.AccountId, cancellationToken) is { } account
            ? TechnicalAccountView.From(account, await accounts.LinesOf(account.Id, cancellationToken))
            : Error.NotFound(ErrorCodes.NotFound, "The technical account was not found.");

    public async Task<Result<IReadOnlyList<AccountLineView>>> Handle(ListTechnicalAccountLines query, CancellationToken cancellationToken) =>
        (await accounts.Lines(query.TreatyCode, query.Reinsurer, query.OpenOnly, query.AfterId, Math.Clamp(query.Limit, 1, 200), cancellationToken))
        .Select(l => AccountLineView.From(l.Line, l.AccountId)).ToList();

    public async Task<Result<SubjectPremiumView>> Handle(GetSubjectPremium query, CancellationToken cancellationToken)
    {
        if (await TechnicalAccountHandlers.Version(codes, query.TreatyCode, query.TreatyVersion, businessDate.Today, cancellationToken) is not { } treaty)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The treaty version was not found.");
        }

        var premium = await new SubjectPremiumCalculator(accounts, codes).For(treaty, TechnicalAccountHandlers.LayersDay(treaty, businessDate.Today), cancellationToken);
        if (premium.IsFailure)
        {
            return premium.Error;
        }

        var (p, layers) = premium.Value;
        return new SubjectPremiumView(treaty.TreatyCode, treaty.Version, treaty.PeriodFrom, treaty.PeriodTo, layers[0].Currency, p.Written, p.Returned, p.Inuring, p.Net,
            p.Entries);
    }

    public async Task<Result<IReadOnlyList<LayerPremiumView>>> Handle(GetLayerPremiums query, CancellationToken cancellationToken)
    {
        if (await TechnicalAccountHandlers.Version(codes, query.TreatyCode, query.TreatyVersion, businessDate.Today, cancellationToken) is not { } treaty)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The treaty version was not found.");
        }

        var views = new List<LayerPremiumView>();
        foreach (var layer in await codes.Layers(treaty.TreatyCode, treaty.Version, TechnicalAccountHandlers.LayersDay(treaty, businessDate.Today), cancellationToken))
        {
            var lines = await accounts.LayerLines(treaty.TreatyCode, treaty.Version, layer.LayerCode,
                [AccountLineKinds.DepositPremium, AccountLineKinds.AdjustmentPremium], cancellationToken);
            var deposits = lines.Where(l => l.Kind == AccountLineKinds.DepositPremium).ToList();
            var terms = layer.PremiumTerms;
            var instalments = terms is null
                ? []
                : terms.Instalments.Zip(terms.InstalmentAmounts(), (i, amount) =>
                {
                    var charged = deposits.Where(l => l.ItemKey == TechnicalAccountHandlers.InstalmentKey(i)).ToList();
                    return new DepositInstalmentView(i.No, i.DueDate, i.Pct, amount, charged.Count > 0, charged.Sum(l => l.Amount));
                }).ToList();
            var adjustments = lines.Where(l => l.Kind == AccountLineKinds.AdjustmentPremium).ToList();
            views.Add(new LayerPremiumView(layer.LayerCode, layer.LayerNo, layer.Currency, terms?.Deposit, terms?.Minimum, terms?.RatePct, instalments,
                deposits.Sum(l => l.Amount), adjustments.Sum(l => l.Amount), adjustments.Count > 0));
        }

        return views;
    }
}

internal sealed class TechnicalAccountHandlers(ITechnicalAccountRepository accounts, IReinsuranceCodes codes, INoteNumbers numbers, IBusinessDate businessDate,
    IClock clock, IAuditTrail audit, IExecutionContext execution) :
    ICommandHandler<CloseTechnicalAccount, TechnicalAccountView>,
    ICommandHandler<DecideTechnicalAccount, TechnicalAccountView>,
    ICommandHandler<ReverseTechnicalAccount, TechnicalAccountView>,
    ICommandHandler<ChargeDepositPremium, IReadOnlyList<AccountLineView>>,
    ICommandHandler<AdjustLayerPremium, IReadOnlyList<AccountLineView>>
{
    /// <summary>A treaty version named, or the one in force on the day.</summary>
    public static async Task<TreatyTerms?> Version(IReinsuranceCodes codes, string treatyCode, int? version, DateOnly day, CancellationToken cancellationToken) =>
        version is { } v ? await codes.TreatyVersion(treatyCode, v, cancellationToken) : await codes.Treaty(treatyCode, day, cancellationToken);

    /// <summary>The day a treaty version's layers are read on: today within its period, else its period's last day (layers of a past year stay readable).</summary>
    public static DateOnly LayersDay(TreatyTerms treaty, DateOnly today) => today > treaty.PeriodTo ? treaty.PeriodTo : today < treaty.PeriodFrom ? treaty.PeriodFrom : today;

    public static string InstalmentKey(DepositInstalment instalment) => "I" + instalment.No.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// TODO(spec): an account is requested only after its period ends; it holds every open line dated on or before the period's end, so a line booked
    /// late for a period already closed joins the next account; periods close in order, each ending after the last one closed (OQ-249 item 7).
    /// </summary>
    public async Task<Result<TechnicalAccountView>> Handle(CloseTechnicalAccount command, CancellationToken cancellationToken)
    {
        var user = User();
        if (user.IsFailure)
        {
            return user.Error;
        }

        var period = AccountPeriods.Parse(command.PeriodCode);
        if (period.IsFailure)
        {
            return period.Error;
        }

        var (from, to) = period.Value;
        if (to >= businessDate.Today)
        {
            return Error.Validation(ReinsuranceErrorCodes.PeriodInvalid, $"Account period {command.PeriodCode} hasn't ended; it is closed from the day after its end.");
        }

        var existing = await accounts.Accounts(command.TreatyCode, command.Reinsurer, command.Currency, cancellationToken);
        if (existing.Any(a => a.Status is TechnicalAccountStatus.PendingClose or TechnicalAccountStatus.ReversalPending))
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition,
                $"An account of {command.TreatyCode} with {command.Reinsurer} in {command.Currency} is waiting for a second person's decision.");
        }

        if (existing.FirstOrDefault(a => a.Status == TechnicalAccountStatus.Closed && a.PeriodTo >= to) is { } later)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition,
                $"Account period {later.PeriodCode} of {command.TreatyCode} with {command.Reinsurer} is closed already; periods close in order.");
        }

        var lines = await accounts.OpenLines(command.TreatyCode, command.Reinsurer, command.Currency, to, cancellationToken);
        var account = TechnicalAccount.RequestClose(Guid.CreateVersion7(), command.TreatyCode, command.Reinsurer, command.Currency, command.PeriodCode, from, to, lines,
            user.Value, clock.UtcNow);
        accounts.Add(account);
        audit.Record(new AuditEntry("REINSURANCE", "CloseTechnicalAccount", nameof(TechnicalAccount), account.Id.ToString(),
            new Dictionary<string, string?> { ["period"] = command.PeriodCode, ["balance"] = account.Balance.ToString(CultureInfo.InvariantCulture) }));
        return TechnicalAccountView.From(account, lines);
    }

    public async Task<Result<TechnicalAccountView>> Handle(DecideTechnicalAccount command, CancellationToken cancellationToken)
    {
        var user = User();
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await accounts.Account(command.AccountId, cancellationToken) is not { } account)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The technical account was not found.");
        }

        // The number is taken only once nothing can refuse the note, so a refused decision takes none (as X5's documents).
        var allowed = account.CanDecide(user.Value);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var reversal = account.Status == TechnicalAccountStatus.ReversalPending;
        var now = clock.UtcNow;
        Result decided;
        if (!command.Approve)
        {
            decided = account.Reject(user.Value, now);
        }
        else
        {
            var today = businessDate.Today;
            var number = await numbers.Take(account.NoteKindToIssue, today, cancellationToken);
            decided = reversal ? account.Reverse(user.Value, number, today, now) : account.Close(user.Value, number, today, now);
        }

        if (decided.IsFailure)
        {
            return decided.Error;
        }

        audit.Record(new AuditEntry("REINSURANCE", reversal ? "DecideTechnicalAccountReversal" : "DecideTechnicalAccountClose", nameof(TechnicalAccount),
            account.Id.ToString(), new Dictionary<string, string?> { ["approved"] = command.Approve ? "true" : "false", ["note"] = account.ReversalNoteNumber ?? account.NoteNumber }));
        return TechnicalAccountView.From(account, await accounts.LinesOf(account.Id, cancellationToken));
    }

    public async Task<Result<TechnicalAccountView>> Handle(ReverseTechnicalAccount command, CancellationToken cancellationToken)
    {
        var user = User();
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await accounts.Account(command.AccountId, cancellationToken) is not { } account)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The technical account was not found.");
        }

        var requested = account.RequestReversal(command.Reason, user.Value, clock.UtcNow);
        if (requested.IsFailure)
        {
            return requested.Error;
        }

        audit.Record(new AuditEntry("REINSURANCE", "ReverseTechnicalAccount", nameof(TechnicalAccount), account.Id.ToString(),
            new Dictionary<string, string?> { ["reason"] = command.Reason }));
        return TechnicalAccountView.From(account, await accounts.LinesOf(account.Id, cancellationToken));
    }

    /// <summary>
    /// REI-011: each instalment of each layer's deposit, due by today and not yet charged, split across the treaty version's participants by their shares.
    /// A layer already adjusted charges no more deposit: its adjustment charged what the premium came to. Missing terms are refused (A-3).
    /// </summary>
    public async Task<Result<IReadOnlyList<AccountLineView>>> Handle(ChargeDepositPremium command, CancellationToken cancellationToken)
    {
        var terms = await Terms(command.TreatyCode, command.TreatyVersion, cancellationToken);
        if (terms.IsFailure)
        {
            return terms.Error;
        }

        var (treaty, layers) = terms.Value;
        var today = businessDate.Today;
        var added = new List<TechnicalAccountLine>();
        foreach (var layer in layers)
        {
            var premium = layer.PremiumTerms!;
            var charged = await accounts.LayerLines(treaty.TreatyCode, treaty.Version, layer.LayerCode,
                [AccountLineKinds.DepositPremium, AccountLineKinds.AdjustmentPremium], cancellationToken);
            if (charged.Any(l => l.Kind == AccountLineKinds.AdjustmentPremium))
            {
                continue;
            }

            foreach (var (instalment, amount) in premium.Instalments.Zip(premium.InstalmentAmounts()))
            {
                var key = InstalmentKey(instalment);
                if (instalment.DueDate > today || charged.Any(l => l.ItemKey == key))
                {
                    continue;
                }

                var parts = TechnicalAccountLine.Split(amount, treaty.Participants);
                var basis = JsonSerializer.Serialize(new { deposit = premium.Deposit, instalment = instalment.No, pct = instalment.Pct, amount });
                for (var i = 0; i < parts.Count; i++)
                {
                    added.Add(TechnicalAccountLine.For(treaty.TreatyCode, treaty.Version, treaty.Participants[i].Reinsurer, layer.Currency, instalment.DueDate,
                        AccountLineKinds.DepositPremium, parts[i], "TREATY_LAYER", LayerSource(treaty, layer), key, layer.LayerCode, basis));
                }
            }
        }

        foreach (var line in added)
        {
            accounts.Add(line);
        }

        audit.Record(new AuditEntry("REINSURANCE", "ChargeDepositPremium", "TreatyDefinition", $"{treaty.TreatyCode}:{treaty.Version}",
            new Dictionary<string, string?> { ["lines"] = added.Count.ToString(CultureInfo.InvariantCulture) }));
        return added.Select(l => AccountLineView.From(l, null)).ToList();
    }

    /// <summary>
    /// REI-012: after the treaty period, each layer's premium adjusted to the rate on subject premium, at least the minimum; each participant is charged its
    /// share of that (by the largest remainder) less what it was charged in deposit and earlier adjustments, so a later adjustment charges only the
    /// difference; below 0 is credited.
    /// TODO(spec): the adjustment deducts the deposit charged, not paid: what the participants paid is recorded from slice 8 (REI-018), and the account's
    /// note settles the difference (OQ-249 item 4).
    /// </summary>
    public async Task<Result<IReadOnlyList<AccountLineView>>> Handle(AdjustLayerPremium command, CancellationToken cancellationToken)
    {
        var terms = await Terms(command.TreatyCode, command.TreatyVersion, cancellationToken);
        if (terms.IsFailure)
        {
            return terms.Error;
        }

        var (treaty, _) = terms.Value;
        var today = businessDate.Today;
        if (today <= treaty.PeriodTo)
        {
            return Error.Validation(ReinsuranceErrorCodes.PeriodInvalid,
                $"Treaty {treaty.TreatyCode} version {treaty.Version}'s period ends {treaty.PeriodTo:yyyy-MM-dd}; its premium is adjusted after it.");
        }

        var subject = await new SubjectPremiumCalculator(accounts, codes).For(treaty, treaty.PeriodTo, cancellationToken);
        if (subject.IsFailure)
        {
            return subject.Error;
        }

        var (premium, layers) = subject.Value;
        var added = new List<TechnicalAccountLine>();
        foreach (var layer in layers)
        {
            var layerTerms = layer.PremiumTerms!;
            var adjusted = layerTerms.Adjusted(premium.Net);
            var targets = TechnicalAccountLine.Split(adjusted, treaty.Participants);
            var charged = await accounts.LayerLines(treaty.TreatyCode, treaty.Version, layer.LayerCode,
                [AccountLineKinds.DepositPremium, AccountLineKinds.AdjustmentPremium], cancellationToken);
            var number = charged.Where(l => l.Kind == AccountLineKinds.AdjustmentPremium).Select(l => l.ItemKey).Distinct(StringComparer.Ordinal).Count() + 1;
            for (var i = 0; i < targets.Count; i++)
            {
                var reinsurer = treaty.Participants[i].Reinsurer;
                var before = charged.Where(l => l.Reinsurer == reinsurer).Sum(l => l.Amount);
                var change = targets[i] - before;
                if (change == 0)
                {
                    continue;
                }

                var basis = JsonSerializer.Serialize(new
                {
                    subjectPremium = premium.Net, written = premium.Written, returned = premium.Returned, inuring = premium.Inuring, ratePct = layerTerms.RatePct,
                    minimum = layerTerms.Minimum, adjustedPremium = adjusted, share = treaty.Participants[i].SharePct, participantPremium = targets[i], charged = before,
                });
                added.Add(TechnicalAccountLine.For(treaty.TreatyCode, treaty.Version, reinsurer, layer.Currency, today, AccountLineKinds.AdjustmentPremium, change,
                    "TREATY_LAYER", LayerSource(treaty, layer), "A" + number.ToString(CultureInfo.InvariantCulture), layer.LayerCode, basis));
            }
        }

        foreach (var line in added)
        {
            accounts.Add(line);
        }

        audit.Record(new AuditEntry("REINSURANCE", "AdjustLayerPremium", "TreatyDefinition", $"{treaty.TreatyCode}:{treaty.Version}",
            new Dictionary<string, string?> { ["subjectPremium"] = premium.Net.ToString(CultureInfo.InvariantCulture) }));
        return added.Select(l => AccountLineView.From(l, null)).ToList();
    }

    /// <summary>A layer's lines' source: a stable ID from the treaty, version and layer code, as a layer has no ID of its own across versions.</summary>
    private static Guid LayerSource(TreatyTerms treaty, TreatyLayer layer)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{treaty.TreatyCode}|{treaty.Version}|{layer.LayerCode}"));
        return new Guid(bytes.AsSpan(0, 16));
    }

    /// <summary>An excess of loss treaty version with valid participants, and its layers, each stating its minimum and deposit premium; no default (A-3).</summary>
    private async Task<Result<(TreatyTerms Treaty, IReadOnlyList<TreatyLayer> Layers)>> Terms(string treatyCode, int version, CancellationToken cancellationToken)
    {
        if (await codes.TreatyVersion(treatyCode, version, cancellationToken) is not { } treaty)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The treaty version was not found.");
        }

        var participants = Participants.Checked(treaty.TreatyCode, treaty.Participants);
        if (participants.IsFailure)
        {
            return participants.Error;
        }

        var terms = ExcessOfLoss.Terms(treaty, await codes.Layers(treaty.TreatyCode, treaty.Version, LayersDay(treaty, businessDate.Today), cancellationToken));
        if (terms.IsFailure)
        {
            return terms.Error;
        }

        if (terms.Value.Layers.FirstOrDefault(l => l.PremiumTerms is null) is { } unstated)
        {
            return Error.Validation(ReinsuranceErrorCodes.TreatyNotSupported,
                $"Treaty {treaty.TreatyCode} version {treaty.Version}'s layer {unstated.LayerNo} doesn't state its minimum and deposit premium (REI-011).");
        }

        return (treaty, terms.Value.Layers);
    }

    private Result<Guid> User() =>
        execution.ActorType == ActorType.User && Guid.TryParse(execution.ActorId, out var id)
            ? id
            : Error.Forbidden(ErrorCodes.Forbidden, "This is done by an identified user.");
}
