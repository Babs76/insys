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
using Insys.Billing.Contracts;
using Insys.Billing.Domain.Billing;
using Insys.BuildingBlocks.Application;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.General.Contracts;

namespace Insys.Billing.Application;

/// <summary>Co-insurers' claim shares (billing.co_insurer_claim_share, V0189; GEN-011): reads are checked against the caller's scope (F103); consumers are unrestricted.</summary>
public interface ICoInsurerClaimShares
{
    /// <summary>The entries of a type something caused (a claim payment, a recovery), one per co-insurer; for consumers, unrestricted.</summary>
    Task<IReadOnlyList<CoInsurerClaimShare>> ForSource(CoInsurerClaimShareEntryType type, Guid sourceId, CancellationToken cancellationToken);

    /// <summary>Entries in the caller's scope, oldest first, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<CoInsurerClaimShare>> List(CoInsurerClaimShareSearch search, Guid? afterId, int limit, CancellationToken cancellationToken);

    void Add(CoInsurerClaimShare entry);
}

/// <summary>What a search of co-insurers' claim shares filters on; each is optional.</summary>
public sealed record CoInsurerClaimShareSearch(Guid? CoInsurerPartyId, Guid? PolicyRef, Guid? ClaimRef, CoInsurerClaimShareDirection? Direction);

/// <summary>The directions' and entry types' codes, as the contract and the table carry them.</summary>
public static class CoInsurerClaimShareCodes
{
    public static string Code(CoInsurerClaimShareDirection direction) =>
        direction == CoInsurerClaimShareDirection.Receivable ? CoInsurerClaimShareDirections.Receivable : CoInsurerClaimShareDirections.Payable;

    public static string Code(CoInsurerClaimShareEntryType type) =>
        type == CoInsurerClaimShareEntryType.ClaimPayment ? CoInsurerClaimShareEntryTypes.ClaimPayment : CoInsurerClaimShareEntryTypes.Recovery;
}

/// <summary>
/// An entry of a co-insurer's share of a General claim on a co-insured policy (GEN-011), by the arrangement in effect on the claim's loss date. What is
/// owed on a claim, by a follower (RECEIVABLE) or to the lead (PAYABLE), is the sum of its entries' amounts.
/// </summary>
/// <param name="Direction">RECEIVABLE when the tenant leads (the follower owes it) or PAYABLE when it follows (it owes the lead its own share).</param>
/// <param name="EntryType">CLAIM_PAYMENT (the share of a payment, owed) or RECOVERY (the share of a recovery, taken off, so negative).</param>
/// <param name="SourceId">What caused it: the claim payment (the Claims Framework's movement) or the recovery (General's recovery case).</param>
/// <param name="SharePct">The follower's share (RECEIVABLE) or the tenant's own (PAYABLE), in per cent.</param>
/// <param name="AmountAt100">The claim payment (gross) or the recovery at 100%.</param>
/// <param name="InvoiceId">The invoice to the follower for its share of a claim payment (sourceDomain GEN_COINS, policyRef this entry's ID); null on every other entry.</param>
/// <param name="EntryDate">The business date it was recorded on.</param>
public sealed record CoInsurerClaimShareView(Guid Id, Guid CoInsurerPartyId,
    [property: OneOf(CoInsurerClaimShareDirections.Receivable, CoInsurerClaimShareDirections.Payable)] string Direction,
    [property: OneOf(CoInsurerClaimShareEntryTypes.ClaimPayment, CoInsurerClaimShareEntryTypes.Recovery)] string EntryType,
    [property: OneOf("GENERAL")] string SourceDomain, Guid PolicyRef, Guid ClaimRef, string ClaimNumber, DateOnly LossDate, Guid SourceId, decimal SharePct,
    decimal AmountAt100, decimal Amount, string Currency, DateOnly EntryDate, [property: AlwaysPresent] Guid? InvoiceId)
{
    public static CoInsurerClaimShareView From(CoInsurerClaimShare e) => new(e.Id, e.CoInsurerPartyId, CoInsurerClaimShareCodes.Code(e.Direction),
        CoInsurerClaimShareCodes.Code(e.EntryType), e.SourceDomain, e.PolicyRef, e.ClaimRef, e.ClaimNumber, e.LossDate, e.SourceId, e.SharePct, e.AmountAt100, e.Amount,
        e.Currency, e.EntryDate, e.InvoiceId);
}

/// <summary>Query ListCoInsurerClaimShares (GEN-011): co-insurers' claim share entries, oldest first, by co-insurer, policy, claim and direction.</summary>
public sealed record ListCoInsurerClaimShares(CoInsurerClaimShareSearch Search, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<CoInsurerClaimShareView>>;

internal sealed class ListCoInsurerClaimSharesHandler(ICoInsurerClaimShares shares) : IQueryHandler<ListCoInsurerClaimShares, IReadOnlyList<CoInsurerClaimShareView>>
{
    public async Task<Result<IReadOnlyList<CoInsurerClaimShareView>>> Handle(ListCoInsurerClaimShares query, CancellationToken cancellationToken) =>
        (await shares.List(query.Search, query.AfterId, Math.Clamp(query.Limit, 1, 200), cancellationToken)).Select(CoInsurerClaimShareView.From).ToList();
}

/// <summary>
/// Co-insurance slice 3 (GEN-011; A-001 design note (c); Ade's decisions record of 2 January 2027; OQ-228 slice 3, OQ-253): a General claim on a
/// co-insured policy is paid and recovered at 100%, and each co-insurer's share is recorded here, once per payment or recovery and co-insurer (the
/// inbox, and the entries' own keys), by the arrangement in effect on the loss date (decision A-1 as slice 2 bills):
/// <list type="bullet">
/// <item>the tenant leads: each follower owes its share of each payment, invoiced to it as Billing invoices a recovery or a clawback (one invoice to the
/// follower's party, source domain GEN_COINS, numbered in the tenant's invoice sequence, X5), less its share of each recovery;</item>
/// <item>the tenant follows: it owes the lead its own share of each payment, less its own share of each recovery; the lead invoices it, so nothing is
/// invoiced here.</item>
/// </list>
/// A claim on a policy without an arrangement records nothing (GEN-014). TODO(spec): a follower with no open billing account in the claim's currency
/// parks the delivery until it has one, as a clawback does, since no setting names a co-insurer's collection method (OQ-253 item 7); a recovery after
/// the follower was invoiced is taken off what it owes but isn't credited on its invoice, and the co-insurer statement (GEN-013, slice 5) settles the
/// balance (OQ-253 item 8); Finance doesn't post the entries yet, for want of the accounts (OQ-253 item 9, as OQ-242 item 7).
/// </summary>
public sealed class CoInsurerClaimShares(IBillingRepository billing, IBillingCodes codes, ICoInsurerClaimShares shares, IGeneralCoInsurance coInsurance,
    ITenantContext tenant, IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<GeneralClaimSettled>,
    IIntegrationEventHandler<RecoveryRecorded>
{
    public async Task Handle(GeneralClaimSettled settled, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (settled is not { PolicyId: { } policy, LossDate: { } lossDate } || settled.Amount <= 0)
        {
            return;
        }

        var claim = new ClaimShareRef(policy, settled.ClaimId, settled.ClaimNumber, lossDate, settled.Currency, settled.ProductCode, settled.OrgNodeCode);
        await Record(CoInsurerClaimShareEntryType.ClaimPayment, claim, settled.PaymentId ?? settled.ClaimId, settled.Amount, cancellationToken);
    }

    public async Task Handle(RecoveryRecorded recovered, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (recovered is not { PolicyId: { } policy, LossDate: { } lossDate } || recovered.Amount <= 0)
        {
            return;
        }

        var claim = new ClaimShareRef(policy, recovered.ClaimId, recovered.ClaimNumber, lossDate, recovered.Currency, recovered.ProductCode, recovered.OrgNodeCode);
        await Record(CoInsurerClaimShareEntryType.Recovery, claim, recovered.RecoveryCaseId, recovered.Amount, cancellationToken);
    }

    private async Task Record(CoInsurerClaimShareEntryType type, ClaimShareRef claim, Guid sourceId, decimal amount, CancellationToken cancellationToken)
    {
        if ((await shares.ForSource(type, sourceId, cancellationToken)).Count > 0
            || await coInsurance.InEffect(tenant.RequireTenantId(), claim.PolicyRef, claim.LossDate, cancellationToken) is not { } version)
        {
            return;
        }

        if (version.OwnRole == CoInsuranceRoles.Lead)
        {
            foreach (var follower in version.CoInsurers.Where(c => c.Role == CoInsuranceRoles.Follower))
            {
                var id = Guid.CreateVersion7();
                var invoice = type == CoInsurerClaimShareEntryType.ClaimPayment && CoInsurerClaimShare.ShareOf(amount, follower.SharePct) is > 0 and var owed
                    ? await Invoice(id, follower.PartyId, claim, owed, cancellationToken)
                    : (Guid?)null;
                Add(CoInsurerClaimShare.Record(id, CoInsurerClaimShareDirection.Receivable, type, follower.PartyId, claim, sourceId, follower.SharePct, amount, invoice,
                    businessDate.Today, clock.UtcNow));
            }

            return;
        }

        // Following: the tenant owes the lead its own share (TODO(spec): OQ-253 item 2).
        if (version.CoInsurers.FirstOrDefault(c => c.Role == CoInsuranceRoles.Lead) is { } lead)
        {
            Add(CoInsurerClaimShare.Record(Guid.CreateVersion7(), CoInsurerClaimShareDirection.Payable, type, lead.PartyId, claim, sourceId, version.OwnSharePct, amount, null,
                businessDate.Today, clock.UtcNow));
        }
    }

    /// <summary>
    /// The follower's invoice for its share of a claim payment: one instalment on a schedule of its own (source domain GEN_COINS, the entry as its
    /// reference, the claim number as its product reference), due on the business date, on the follower's open account in the claim's currency.
    /// TODO(spec): due on the day it is issued (OQ-253 item 7).
    /// </summary>
    private async Task<Guid> Invoice(Guid entryId, Guid follower, ClaimShareRef claim, decimal owed, CancellationToken cancellationToken)
    {
        var account = await billing.OpenAccountOf(follower, claim.Currency, cancellationToken)
                      ?? throw new PrerequisiteMissingException(PrerequisiteCodes.CollectionMethodNotInForce,
                          $"{CoInsurerClaimReferences.SourceDomain}:{claim.ClaimNumber}:{claim.Currency}");
        var frequency = await codes.Frequency(RecoveryInvoicing.Monthly, businessDate.Today, cancellationToken)
                        ?? throw new PrerequisiteMissingException(PrerequisiteCodes.BillingFrequencyNotInForce, RecoveryInvoicing.Monthly);
        var due = businessDate.Today;
        var schedule = account.CreateSchedule(CoInsurerClaimReferences.SourceDomain, entryId, claim.ClaimNumber, frequency, due, due.AddDays(1), owed);
        if (schedule.IsFailure)
        {
            throw new InvalidOperationException($"The co-insurer's share of claim {claim.ClaimNumber} could not be scheduled: {schedule.Error.Message}");
        }

        var issued = await DueInvoices.Issue(account, businessDate.Today, billing, codes, clock, businessDate, cancellationToken, firstBilling: true);
        if (issued.IsFailure || issued.Value.FirstOrDefault(i => i.PolicyRef == entryId) is not { } invoice)
        {
            throw new InvalidOperationException($"The co-insurer's share of claim {claim.ClaimNumber} could not be invoiced: {(issued.IsFailure ? issued.Error.Message : "no invoice")}.");
        }

        return invoice.Id;
    }

    private void Add(Result<CoInsurerClaimShare?> entry)
    {
        if (entry.IsFailure)
        {
            throw new InvalidOperationException($"A co-insurer's claim share was not recorded: {entry.Error.Message}");
        }

        if (entry.Value is { } recorded)
        {
            shares.Add(recorded);
        }
    }
}
