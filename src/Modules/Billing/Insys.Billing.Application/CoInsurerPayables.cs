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
using Insys.Distribution.Contracts;
using Insys.General.Contracts;

namespace Insys.Billing.Application;

/// <summary>Co-insurers' payables (billing.co_insurer_payable, V0178; GEN-010): reads are checked against the caller's scope (F103); consumers are unrestricted.</summary>
public interface ICoInsurerPayables
{
    /// <summary>The entries of a type a document caused, one per follower; for consumers, unrestricted.</summary>
    Task<IReadOnlyList<CoInsurerPayable>> ForSource(CoInsurerPayableEntryType type, Guid sourceId, CancellationToken cancellationToken);

    /// <summary>Entries in the caller's scope, oldest first, by ID after <paramref name="afterId"/>.</summary>
    Task<IReadOnlyList<CoInsurerPayable>> List(CoInsurerPayableSearch search, Guid? afterId, int limit, CancellationToken cancellationToken);

    void Add(CoInsurerPayable entry);
}

/// <summary>What a search of co-insurers' payables filters on; each is optional.</summary>
public sealed record CoInsurerPayableSearch(Guid? CoInsurerPartyId, Guid? PolicyRef, Guid? InvoiceId);

/// <summary>The entry types' codes, as the contract and the table carry them.</summary>
public static class CoInsurerPayableEntries
{
    public static string Code(CoInsurerPayableEntryType type) => type switch
    {
        CoInsurerPayableEntryType.Premium => CoInsurerPayableEntryTypes.Premium,
        CoInsurerPayableEntryType.PremiumCredit => CoInsurerPayableEntryTypes.PremiumCredit,
        CoInsurerPayableEntryType.Commission => CoInsurerPayableEntryTypes.Commission,
        _ => CoInsurerPayableEntryTypes.CommissionClawback,
    };
}

/// <summary>
/// An entry of a follower's payable on a co-insured General policy the tenant leads (GEN-010, decision A-1): <c>amount</c> is its
/// <c>premiumShare</c> less its <c>commissionShare</c> less its <c>leadFee</c>, and the follower's payable is the sum of its entries' amounts.
/// </summary>
/// <param name="EntryType">PREMIUM (its share of an invoice's premium, less the lead fee), PREMIUM_CREDIT (of a credit note), COMMISSION (of the commission accrued on the invoice) or COMMISSION_CLAWBACK.</param>
/// <param name="SourceId">The document that caused it: the invoice, the credit note, the commission entitlement or the clawback.</param>
/// <param name="SharePct">The follower's share in per cent, by the arrangement in effect on the invoice's due date.</param>
/// <param name="LeadFeePct">The arrangement's lead fee, in per cent of the follower's share of premium.</param>
/// <param name="EntryDate">The business date it was recorded on.</param>
public sealed record CoInsurerPayableView(Guid Id, Guid CoInsurerPartyId, [property: OneOf("GENERAL")] string SourceDomain, Guid PolicyRef, Guid InvoiceId,
    [property: OneOf(CoInsurerPayableEntryTypes.Premium, CoInsurerPayableEntryTypes.PremiumCredit, CoInsurerPayableEntryTypes.Commission, CoInsurerPayableEntryTypes.CommissionClawback)] string EntryType,
    Guid SourceId, decimal SharePct, decimal LeadFeePct, decimal PremiumShare, decimal CommissionShare, decimal LeadFee, decimal Amount, string Currency, DateOnly EntryDate)
{
    public static CoInsurerPayableView From(CoInsurerPayable e) => new(e.Id, e.CoInsurerPartyId, e.SourceDomain, e.PolicyRef, e.InvoiceId, CoInsurerPayableEntries.Code(e.EntryType),
        e.SourceId, e.SharePct, e.LeadFeePct, e.PremiumShare, e.CommissionShare, e.LeadFee, e.Amount, e.Currency, e.EntryDate);
}

/// <summary>Query ListCoInsurerPayables (GEN-010): followers' payable entries, oldest first, by co-insurer, policy and invoice.</summary>
public sealed record ListCoInsurerPayables(CoInsurerPayableSearch Search, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<CoInsurerPayableView>>;

internal sealed class ListCoInsurerPayablesHandler(ICoInsurerPayables payables) : IQueryHandler<ListCoInsurerPayables, IReadOnlyList<CoInsurerPayableView>>
{
    public async Task<Result<IReadOnlyList<CoInsurerPayableView>>> Handle(ListCoInsurerPayables query, CancellationToken cancellationToken) =>
        (await payables.List(query.Search, query.AfterId, Math.Clamp(query.Limit, 1, 200), cancellationToken)).Select(CoInsurerPayableView.From).ToList();
}

/// <summary>
/// Followers' payables on co-insured General policies the tenant leads (GEN-010, decision A-1; Ade, 2 January 2027; OQ-228 slice 2): the tenant bills
/// 100% and owes each follower its share of the premium, less its share of the commission paid on it and less the lead fee, which are recorded here
/// as the documents that cause them are made, each once (the inbox, and the entries' own keys):
/// <list type="bullet">
/// <item>an invoice: each follower's share of its net premium, less the lead fee on that share, by the arrangement in effect on its due date;</item>
/// <item>a credit note on such an invoice: the same shares of its net amount, taken back;</item>
/// <item>commission accrued on such an invoice (Distribution): each follower's share of it, deducted; a clawback gives it back.</item>
/// </list>
/// Commission may be accrued before this consumer has seen the invoice, so each event makes the invoice's premium entries first if they are missing.
/// TODO(spec): the entries are recorded for the co-insurer statements (GEN-013, OQ-228 slice 5), which settle them through Payments; Finance doesn't
/// post them yet, for want of the accounts (OQ-242 items 7 and 8).
/// </summary>
public sealed class CoInsurerPayables(IBillingRepository billing, ICoInsurerPayables payables, IGeneralCoInsurance coInsurance, ITenantContext tenant,
    IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<Contracts.InvoiceIssued>,
    IIntegrationEventHandler<Contracts.CreditNoteIssued>,
    IIntegrationEventHandler<CommissionAccrued>,
    IIntegrationEventHandler<CommissionClawedBack>
{
    public async Task Handle(Contracts.InvoiceIssued issued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (issued.SourceDomain == GeneralPolicyBilling.SourceDomain)
        {
            await PremiumEntries(issued.InvoiceId, cancellationToken);
        }
    }

    public async Task Handle(Contracts.CreditNoteIssued credited, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var net = credited.TotalAmount - credited.TaxAmount;
        if (credited.SourceDomain != GeneralPolicyBilling.SourceDomain || net <= 0
            || (await payables.ForSource(CoInsurerPayableEntryType.PremiumCredit, credited.CreditNoteId, cancellationToken)).Count > 0)
        {
            return;
        }

        foreach (var premium in await PremiumEntries(credited.InvoiceId, cancellationToken))
        {
            Add(CoInsurerPayable.ForPremium(Guid.CreateVersion7(), CoInsurerPayableEntryType.PremiumCredit, premium.CoInsurerPartyId, Ref(premium), credited.CreditNoteId,
                premium.SharePct, premium.LeadFeePct, -net, businessDate.Today, clock.UtcNow));
        }
    }

    public async Task Handle(CommissionAccrued accrued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (accrued.SourceDomain != GeneralPolicyBilling.SourceDomain || accrued.Amount <= 0
            || (await payables.ForSource(CoInsurerPayableEntryType.Commission, accrued.EntitlementId, cancellationToken)).Count > 0)
        {
            return;
        }

        foreach (var premium in await PremiumEntries(accrued.InvoiceId, cancellationToken))
        {
            Add(CoInsurerPayable.ForCommission(Guid.CreateVersion7(), CoInsurerPayableEntryType.Commission, premium, accrued.EntitlementId, accrued.Amount,
                businessDate.Today, clock.UtcNow));
        }
    }

    public async Task Handle(CommissionClawedBack clawedBack, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (clawedBack.SourceDomain != GeneralPolicyBilling.SourceDomain || clawedBack.Amount <= 0
            || (await payables.ForSource(CoInsurerPayableEntryType.CommissionClawback, clawedBack.ClawbackId, cancellationToken)).Count > 0)
        {
            return;
        }

        foreach (var commission in await payables.ForSource(CoInsurerPayableEntryType.Commission, clawedBack.EntitlementId, cancellationToken))
        {
            Add(CoInsurerPayable.ForCommission(Guid.CreateVersion7(), CoInsurerPayableEntryType.CommissionClawback, commission, clawedBack.ClawbackId, -clawedBack.Amount,
                businessDate.Today, clock.UtcNow));
        }
    }

    /// <summary>
    /// The invoice's premium entries, made now if they are missing: one per follower when it is a General policy's invoice (not a credit note) whose
    /// arrangement in effect on its due date has the tenant leading. TODO(spec): the version in effect on the due date (OQ-242 item 4).
    /// </summary>
    private async Task<IReadOnlyList<CoInsurerPayable>> PremiumEntries(Guid invoiceId, CancellationToken cancellationToken)
    {
        var existing = await payables.ForSource(CoInsurerPayableEntryType.Premium, invoiceId, cancellationToken);
        if (existing.Count > 0)
        {
            return existing;
        }

        if (await billing.Invoice(invoiceId, cancellationToken) is not { DocumentType: DocumentType.Invoice, NetAmount: > 0 } invoice
            || invoice.SourceDomain != GeneralPolicyBilling.SourceDomain
            || await coInsurance.InEffect(tenant.RequireTenantId(), invoice.PolicyRef, invoice.DueDate, cancellationToken) is not { OwnRole: CoInsuranceRoles.Lead } version)
        {
            return [];
        }

        var reference = new InvoiceRef(invoice.Id, invoice.SourceDomain, invoice.PolicyRef, invoice.Currency, invoice.ProductCode, invoice.OrgNodeCode);
        return version.CoInsurers.Select(c => Add(CoInsurerPayable.ForPremium(Guid.CreateVersion7(), CoInsurerPayableEntryType.Premium, c.PartyId, reference, invoice.Id,
            c.SharePct, version.LeadFeePct, invoice.NetAmount, businessDate.Today, clock.UtcNow))).ToList();
    }

    private static InvoiceRef Ref(CoInsurerPayable e) => new(e.InvoiceId, e.SourceDomain, e.PolicyRef, e.Currency, e.ProductCode, e.OrgNodeCode);

    private CoInsurerPayable Add(Result<CoInsurerPayable> entry)
    {
        if (entry.IsFailure)
        {
            throw new InvalidOperationException($"A co-insurer's payable entry was not recorded: {entry.Error.Message}");
        }

        payables.Add(entry.Value);
        return entry.Value;
    }
}
