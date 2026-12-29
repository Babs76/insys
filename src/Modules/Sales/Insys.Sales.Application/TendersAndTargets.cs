/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Sales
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
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.General.Contracts;
using Insys.Life.Contracts;
using Insys.ProductFactory.Contracts;
using Insys.Sales.Domain;
using Insys.Tenancy.Contracts;
using Microsoft.Extensions.Logging;

namespace Insys.Sales.Application;

/// <summary>The code lists of other modules a target's dimensions come from (SAL-007), read only through their contracts.</summary>
public static class TargetCodeLists
{
    public const string OrganisationStructure = "tenant.mst_organisation_structure";
    public const string ProductTaxonomy = "product.ref_product_taxonomy";
    public const string BranchNodeType = "BRANCH";
}

public interface ISalesTenders
{
    Task<Tender?> Tender(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Tender>> Tenders(ListTenders query, DateOnly today, AccessScope scope, CancellationToken cancellationToken);

    void Add(Tender tender);
}

public interface ISalesTargets
{
    Task<Target?> Target(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Target>> Targets(ListTargets query, CancellationToken cancellationToken);

    /// <summary>Whether another target for the same dimensions covers any day of the period.</summary>
    Task<bool> Overlaps(TargetDimensions dimensions, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken);

    void Add(Target target);
}

/// <summary>Actual production (SAL-007, RPT-002): Sales' own read model of policy events.</summary>
public interface ISalesProduction
{
    Task<bool> Recorded(Guid eventId, CancellationToken cancellationToken);

    /// <summary>The policy's ISSUED entry, whose dimensions its later entries keep; null when its issue wasn't recorded.</summary>
    Task<ProductionEntry?> IssuedEntry(string businessUnit, Guid policyId, CancellationToken cancellationToken);

    /// <summary>
    /// The production in the period (both dates included) in the currency, for the dimensions given; <paramref name="branchNodes"/> holds the target's branch and
    /// every node below it, or is null for a target with no branch.
    /// </summary>
    Task<decimal> Actual(TargetDimensions dimensions, IReadOnlySet<string>? branchNodes, DateOnly periodStart, DateOnly periodEnd, string currency,
        CancellationToken cancellationToken);

    void Add(ProductionEntry entry);
}

/// <summary>
/// A tender (SAL-006): the opportunity it is for, its closing date and the business dates its reminders fall due on, and its outcome once known.
/// <paramref name="ReminderDue"/> is true while it is open, its closing date not past, and a reminder has fallen due (OQ-226 item 1).
/// </summary>
public sealed record TenderView(Guid Id, Guid OpportunityId, Guid PartyId, [property: CodeList(SalesCodeLists.Products, "code")] string ProductCode, string? TenderReference,
    DateOnly ClosingOn, IReadOnlyList<DateOnly> ReminderDates, bool ReminderDue, DateOnly? NextReminderOn, bool Open,
    [property: OneOf(TenderOutcomes.Won, TenderOutcomes.Lost, TenderOutcomes.Withdrawn, TenderOutcomes.Cancelled)] string? Outcome, DateOnly? OutcomeOn, int DaysToClose,
    long RowVersion)
{
    public static TenderView From(Tender t, DateOnly today) =>
        new(t.Id, t.OpportunityId, t.PartyId, t.ProductCode, t.TenderReference, t.ClosingOn, t.ReminderDates, t.ReminderDue(today), t.NextReminder(today), t.IsOpen, t.Outcome,
            t.OutcomeOn, Math.Max(0, t.ClosingOn.DayNumber - today.DayNumber), t.RowVersion);
}

/// <summary>
/// A target (SAL-007) compared with actual production to the business date <paramref name="AsOf"/>: actual is in the target's currency, the variance is actual less
/// the target's amount, and achievedPercent is actual as a percentage of it.
/// </summary>
public sealed record TargetView(Guid Id, [property: CodeList(TargetCodeLists.OrganisationStructure, "node_code")] string? BranchCode,
    [property: OneOf(BusinessUnits.Life, BusinessUnits.General, BusinessUnits.Health)] string? BusinessUnit,
    [property: CodeList(TargetCodeLists.ProductTaxonomy, "class_code")] string? ClassCode, Guid? SalesOfficerUserId, DateOnly PeriodStart, DateOnly PeriodEnd, decimal Amount,
    string Currency, decimal Actual, decimal Variance, decimal AchievedPercent, DateOnly AsOf, long RowVersion)
{
    public static TargetView From(Target t, decimal actual, DateOnly asOf)
    {
        var compared = t.Compare(actual);
        return new(t.Id, t.BranchCode, t.BusinessUnit, t.ClassCode, t.SalesOfficerUserId, t.PeriodStart, t.PeriodEnd, t.Amount, t.Currency, compared.Actual, compared.Variance,
            compared.AchievedPercent, asOf, t.RowVersion);
    }
}

/// <summary>Command RecordTender (SAL-006): for an open opportunity, with its closing date and the dates reminders fall due.</summary>
public sealed record RecordTender(Guid OpportunityId, string? TenderReference, DateOnly ClosingOn, IReadOnlyList<DateOnly>? ReminderDates) : ICommand<TenderView>;

/// <summary>Command RescheduleTender (SAL-006): a new closing date and reminder dates for an open tender. If-Match is compared by the unit of work.</summary>
public sealed record RescheduleTender(Guid TenderId, DateOnly ClosingOn, IReadOnlyList<DateOnly>? ReminderDates) : ICommand<TenderView>;

/// <summary>Command RecordTenderOutcome (SAL-006): WON, LOST, WITHDRAWN or CANCELLED; the tender is then closed.</summary>
public sealed record RecordTenderOutcome(Guid TenderId, [property: OneOf(TenderOutcomes.Won, TenderOutcomes.Lost, TenderOutcomes.Withdrawn, TenderOutcomes.Cancelled)] string Outcome)
    : ICommand<TenderView>;

public sealed record GetTender(Guid TenderId) : IQuery<TenderView>;

/// <summary>Tenders, by opportunity, whether open, or whether a reminder is due today, oldest first, with cursor paging.</summary>
public sealed record ListTenders(Guid? OpportunityId, bool? Open, bool? ReminderDue, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<TenderView>>;

/// <summary>Command SetTarget (SAL-007): an amount in its currency for a period, by branch, business unit, class and sales officer, each optional.</summary>
public sealed record SetTarget([property: CodeList(TargetCodeLists.OrganisationStructure, "node_code")] string? BranchCode,
    [property: OneOf(BusinessUnits.Life, BusinessUnits.General, BusinessUnits.Health)] string? BusinessUnit,
    [property: CodeList(TargetCodeLists.ProductTaxonomy, "class_code")] string? ClassCode, Guid? SalesOfficerUserId, DateOnly PeriodStart, DateOnly PeriodEnd, decimal Amount,
    string Currency) : ICommand<TargetView>;

/// <summary>Command AmendTarget (SAL-007): a new amount in the target's currency; audited.</summary>
public sealed record AmendTarget(Guid TargetId, decimal Amount, string Currency) : ICommand<TargetView>;

public sealed record GetTarget(Guid TargetId) : IQuery<TargetView>;

/// <summary>Targets, by their dimensions or a day their period covers, oldest first, with cursor paging. A dimension filter matches that value exactly.</summary>
public sealed record ListTargets(string? BranchCode, string? BusinessUnit, string? ClassCode, Guid? SalesOfficerUserId, DateOnly? ActiveOn, Guid? AfterId, int Limit)
    : IQuery<IReadOnlyList<TargetView>>;

public sealed class RecordTenderValidator : AbstractValidator<RecordTender>
{
    public RecordTenderValidator()
    {
        RuleFor(c => c.OpportunityId).NotEmpty();
        RuleFor(c => c.TenderReference).MaximumLength(60);
        RuleFor(c => c.ReminderDates).Must(r => r is null || r.Count <= Tender.MaxReminders).WithMessage($"A tender has at most {Tender.MaxReminders} reminders.");
    }
}

public sealed class RescheduleTenderValidator : AbstractValidator<RescheduleTender>
{
    public RescheduleTenderValidator() =>
        RuleFor(c => c.ReminderDates).Must(r => r is null || r.Count <= Tender.MaxReminders).WithMessage($"A tender has at most {Tender.MaxReminders} reminders.");
}

public sealed class RecordTenderOutcomeValidator : AbstractValidator<RecordTenderOutcome>
{
    public RecordTenderOutcomeValidator() =>
        RuleFor(c => c.Outcome).NotEmpty().Must(o => TenderOutcomes.All.Contains(o)).WithMessage("The outcome is WON, LOST, WITHDRAWN or CANCELLED.");
}

public sealed class SetTargetValidator : AbstractValidator<SetTarget>
{
    public SetTargetValidator()
    {
        RuleFor(c => c.BranchCode).MaximumLength(15);
        RuleFor(c => c.BusinessUnit).Must(u => u is null || BusinessUnits.All.Contains(u)).WithMessage("The business unit is LIFE, GENERAL or HEALTH.");
        RuleFor(c => c.ClassCode).MaximumLength(40);
        RuleFor(c => c.SalesOfficerUserId).Must(o => o != Guid.Empty).WithMessage("The sales officer, when given, is a user's id.");
        RuleFor(c => c.PeriodEnd).GreaterThanOrEqualTo(c => c.PeriodStart).WithMessage("The period ends on or after it starts.");
        RuleFor(c => c.Amount).GreaterThan(0m).PrecisionScale(18, 2, true);
        RuleFor(c => c.Currency).NotEmpty().Matches("^[A-Z]{3}$").WithMessage("The currency is an ISO 4217 code, three capital letters.");
    }
}

public sealed class AmendTargetValidator : AbstractValidator<AmendTarget>
{
    public AmendTargetValidator()
    {
        RuleFor(c => c.Amount).GreaterThan(0m).PrecisionScale(18, 2, true);
        RuleFor(c => c.Currency).NotEmpty().Matches("^[A-Z]{3}$").WithMessage("The currency is an ISO 4217 code, three capital letters.");
    }
}

/// <summary>Tenders (SAL-006): recorded for an open opportunity in the caller's scope, rescheduled while open, and closed by their outcome.</summary>
internal sealed class TenderHandlers(ISalesTenders tenders, ISalesRepository sales, IExecutionContext execution, IBusinessDate businessDate, IClock clock) :
    ICommandHandler<RecordTender, TenderView>,
    ICommandHandler<RescheduleTender, TenderView>,
    ICommandHandler<RecordTenderOutcome, TenderView>
{
    public async Task<Result<TenderView>> Handle(RecordTender command, CancellationToken cancellationToken)
    {
        if (await sales.Opportunity(command.OpportunityId, cancellationToken) is not { } opportunity || !execution.CurrentScope.Allows(opportunity.ProductCode, null))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The opportunity was not found.");
        }

        if (opportunity.IsClosed)
        {
            // TODO(spec): a tender is recorded for an open opportunity only (OQ-226 item 2).
            return Error.Conflict(SalesErrorCodes.OpportunityClosed, $"The opportunity is {opportunity.StageKind.ToString().ToLowerInvariant()} and closed.");
        }

        var today = businessDate.Today;
        var recorded = Tender.Record(Guid.CreateVersion7(), opportunity.Id, opportunity.PartyId, opportunity.ProductCode, command.TenderReference, command.ClosingOn,
            command.ReminderDates ?? [], today, clock.UtcNow);
        if (recorded.IsFailure)
        {
            return recorded.Error;
        }

        tenders.Add(recorded.Value);
        return TenderView.From(recorded.Value, today);
    }

    public async Task<Result<TenderView>> Handle(RescheduleTender command, CancellationToken cancellationToken)
    {
        if (await Find(command.TenderId, cancellationToken) is not { } tender)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The tender was not found.");
        }

        var today = businessDate.Today;
        var result = tender.Reschedule(command.ClosingOn, command.ReminderDates ?? [], today, clock.UtcNow);
        return result.IsFailure ? result.Error : TenderView.From(tender, today);
    }

    public async Task<Result<TenderView>> Handle(RecordTenderOutcome command, CancellationToken cancellationToken)
    {
        if (await Find(command.TenderId, cancellationToken) is not { } tender)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The tender was not found.");
        }

        var today = businessDate.Today;
        var result = tender.RecordOutcome(command.Outcome, today, clock.UtcNow);
        return result.IsFailure ? result.Error : TenderView.From(tender, today);
    }

    private async Task<Tender?> Find(Guid id, CancellationToken cancellationToken) =>
        await tenders.Tender(id, cancellationToken) is { } tender && execution.CurrentScope.Allows(tender.ProductCode, null) ? tender : null;
}

/// <summary>The checks a target's dimensions pass (SAL-007), through the Tenancy, Product Factory and Identity contracts.</summary>
public sealed class TargetChecks(IOrganisationStructure structure, IProductClasses classes, SalesChecks checks, ITenantContext tenant)
{
    /// <summary>
    /// The branch is a BRANCH node of the organisation structure in force today, and the class a class or family of the product taxonomy in force today. A sales
    /// officer is an active user holding a role today.
    /// TODO(spec): where branch, business unit and class come from (OQ-226 items 3 and 4).
    /// </summary>
    public async Task<Result> Dimensions(TargetDimensions dimensions, DateOnly today, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        if (dimensions.BranchCode is { } branch
            && !(await structure.Nodes(tenantId, today, cancellationToken)).Any(n => n.NodeCode == branch && n.Type == TargetCodeLists.BranchNodeType))
        {
            return Error.Validation(SalesErrorCodes.TargetDimensionUnknown, $"{branch} is not a branch of the organisation structure today.");
        }

        if (dimensions.ClassCode is { } classCode && !await classes.InTaxonomy(tenantId, classCode, today, cancellationToken))
        {
            return Error.Validation(SalesErrorCodes.TargetDimensionUnknown, $"{classCode} is not a class of the product taxonomy today.");
        }

        if (dimensions.SalesOfficerUserId is { } officer && (await checks.Owner(officer, cancellationToken)) is { IsFailure: true } refused)
        {
            return refused.Error;
        }

        return Result.Success();
    }
}

/// <summary>Actual production for targets (SAL-007), counted from Sales' own read model.</summary>
public sealed class TargetActuals(ISalesProduction production, IOrganisationStructure structure, ITenantContext tenant, IBusinessDate businessDate)
{
    public async Task<IReadOnlyList<TargetView>> Compare(IReadOnlyList<Target> targets, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        IReadOnlyList<OrganisationNode>? nodes = null;
        var views = new List<TargetView>(targets.Count);
        foreach (var target in targets)
        {
            IReadOnlySet<string>? branchNodes = null;
            if (target.BranchCode is { } branch)
            {
                nodes ??= await structure.Nodes(tenant.RequireTenantId(), today, cancellationToken);
                // TODO(spec): production at the branch or any node below it, by today's organisation structure (OQ-226 item 3).
                branchNodes = OrganisationNodes.WithDescendants(nodes, [branch]);
            }

            var actual = await production.Actual(target.Dimensions, branchNodes, target.PeriodStart, target.PeriodEnd, target.Currency, cancellationToken);
            views.Add(TargetView.From(target, actual, today));
        }

        return views;
    }
}

/// <summary>Targets (SAL-007): set by their dimensions and period without overlapping another for the same dimensions, and amended with If-Match.</summary>
internal sealed class TargetHandlers(ISalesTargets targets, TargetChecks checks, TargetActuals actuals, IBusinessDate businessDate, IClock clock, IAuditTrail audit) :
    ICommandHandler<SetTarget, TargetView>,
    ICommandHandler<AmendTarget, TargetView>
{
    public async Task<Result<TargetView>> Handle(SetTarget command, CancellationToken cancellationToken)
    {
        var dimensions = new TargetDimensions(command.BranchCode, command.BusinessUnit, command.ClassCode, command.SalesOfficerUserId);
        var checkedDimensions = await checks.Dimensions(dimensions, businessDate.Today, cancellationToken);
        if (checkedDimensions.IsFailure)
        {
            return checkedDimensions.Error;
        }

        if (await targets.Overlaps(dimensions, command.PeriodStart, command.PeriodEnd, cancellationToken))
        {
            return Error.Conflict(SalesErrorCodes.TargetOverlaps, "A target for the same dimensions already covers part of the period.");
        }

        var set = Target.Set(Guid.CreateVersion7(), dimensions, command.PeriodStart, command.PeriodEnd, Money.Of(command.Amount, command.Currency), clock.UtcNow);
        if (set.IsFailure)
        {
            return set.Error;
        }

        targets.Add(set.Value);
        return (await actuals.Compare([set.Value], cancellationToken))[0];
    }

    public async Task<Result<TargetView>> Handle(AmendTarget command, CancellationToken cancellationToken)
    {
        if (await targets.Target(command.TargetId, cancellationToken) is not { } target)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The target was not found.");
        }

        var previous = target.Amount;
        var amended = target.Amend(Money.Of(command.Amount, command.Currency), clock.UtcNow);
        if (amended.IsFailure)
        {
            return amended.Error;
        }

        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        audit.Record(new AuditEntry("SALES", "AmendTarget", nameof(Target), target.Id.ToString(), new Dictionary<string, string?>
        {
            ["previousAmount"] = previous.ToString(invariant), ["amount"] = target.Amount.ToString(invariant), ["currency"] = target.Currency,
        }));
        return (await actuals.Compare([target], cancellationToken))[0];
    }
}

internal sealed class TenderTargetQueries(ISalesTenders tenders, ISalesTargets targets, TargetActuals actuals, IExecutionContext execution, IBusinessDate businessDate) :
    IQueryHandler<GetTender, TenderView>,
    IQueryHandler<ListTenders, IReadOnlyList<TenderView>>,
    IQueryHandler<GetTarget, TargetView>,
    IQueryHandler<ListTargets, IReadOnlyList<TargetView>>
{
    public async Task<Result<TenderView>> Handle(GetTender query, CancellationToken cancellationToken) =>
        await tenders.Tender(query.TenderId, cancellationToken) is { } t && execution.CurrentScope.Allows(t.ProductCode, null)
            ? TenderView.From(t, businessDate.Today)
            : Error.NotFound(ErrorCodes.NotFound, "The tender was not found.");

    public async Task<Result<IReadOnlyList<TenderView>>> Handle(ListTenders query, CancellationToken cancellationToken)
    {
        var today = businessDate.Today;
        return (await tenders.Tenders(query, today, execution.CurrentScope, cancellationToken)).Select(t => TenderView.From(t, today)).ToList();
    }

    public async Task<Result<TargetView>> Handle(GetTarget query, CancellationToken cancellationToken) =>
        await targets.Target(query.TargetId, cancellationToken) is { } t
            ? (await actuals.Compare([t], cancellationToken))[0]
            : Error.NotFound(ErrorCodes.NotFound, "The target was not found.");

    public async Task<Result<IReadOnlyList<TargetView>>> Handle(ListTargets query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<TargetView>>.Success(await actuals.Compare(await targets.Targets(query, cancellationToken), cancellationToken));
}

/// <summary>
/// Actual production for targets (SAL-007, A-001 note (b)): each policy event becomes an entry of Sales' own read model, never a read of another module's schema
/// (RPT-002). Written premium follows Analytics' projection (OQ-065): a General policy's annual premium at issue, plus endorsement changes, less cancellation refunds;
/// a Life policy's instalment times the instalments its frequency has in a year. The day is the business date of the event.
/// The sales officer is the owner of the opportunity the policy's quote or proposal is linked to, when it is recorded, and the campaign (SAL-010) that opportunity's;
/// the branch is the policy's organisation node;
/// the class is the product's, by the product taxonomy.
/// TODO(spec): Health isn't counted, as Analytics doesn't count it (no premium on its events), and a renewal has no sales officer (OQ-226 item 5).
/// </summary>
public sealed class SalesProductionEvents(ISalesProduction production, ISalesRepository sales, IGeneralSalesRecords general, IProductClasses classes, IPolicyArrears billing,
    ITenantContext tenant, IBusinessDate businessDate, ILogger<SalesProductionEvents> logger) :
    IIntegrationEventHandler<GeneralPolicyIssued>,
    IIntegrationEventHandler<GeneralPolicyEndorsed>,
    IIntegrationEventHandler<GeneralPolicyCancelled>,
    IIntegrationEventHandler<LifePolicyIssued>
{
    public async Task Handle(GeneralPolicyIssued issued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await production.Recorded(envelope.EventId, cancellationToken))
        {
            return;
        }

        Credit credit = new(null, null);
        if (issued.RenewalOfId is null
            && await general.Policy(tenant.RequireTenantId(), issued.PolicyId, cancellationToken) is { QuoteId: { } quoteId, QuoteNumber: { } quoteNumber })
        {
            credit = await CreditOf(LinkedDomains.General, LinkedRecordTypes.Quote, quoteId, quoteNumber, cancellationToken);
        }

        await Issue(envelope, BusinessUnits.General, issued.PolicyId, issued.PolicyNumber, issued.ProductCode, issued.ProductVersion, issued.OrgNodeCode, credit,
            Money.Of(issued.AnnualPremium, issued.Currency), cancellationToken);
    }

    public async Task Handle(LifePolicyIssued issued, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (await production.Recorded(envelope.EventId, cancellationToken))
        {
            return;
        }

        var periods = await billing.PeriodsPerYear(tenant.RequireTenantId(), issued.BillingFrequency, issued.InceptionDate, cancellationToken)
                      ?? throw new PrerequisiteMissingException(PrerequisiteCodes.BillingFrequencyNotInForce, issued.BillingFrequency);
        var credit = await CreditOf(LinkedDomains.Life, LinkedRecordTypes.Proposal, issued.ProposalId, null, cancellationToken);
        await Issue(envelope, BusinessUnits.Life, issued.PolicyId, issued.PolicyNumber, issued.ProductCode, issued.ProductVersion, issued.OrgNodeCode, credit,
            Money.Of(issued.Premium * periods, issued.Currency), cancellationToken);
    }

    public Task Handle(GeneralPolicyEndorsed endorsed, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(envelope, ProductionEntryKinds.Endorsed, endorsed.PolicyId, endorsed.PremiumDelta, cancellationToken);

    public Task Handle(GeneralPolicyCancelled cancelled, EventEnvelope envelope, CancellationToken cancellationToken) =>
        Change(envelope, ProductionEntryKinds.Cancelled, cancelled.PolicyId, -cancelled.RefundAmount, cancellationToken);

    private async Task Issue(EventEnvelope envelope, string businessUnit, Guid policyId, string policyNumber, string productCode, int productVersion, string? orgNodeCode,
        Credit credit, Money premium, CancellationToken cancellationToken)
    {
        var classCode = await classes.ClassOf(tenant.RequireTenantId(), productCode, productVersion, cancellationToken) ?? businessUnit;
        production.Add(ProductionEntry.Issued(envelope.EventId, businessUnit, policyId, policyNumber, productCode, classCode, orgNodeCode, credit.Officer,
            businessDate.DateOf(envelope.OccurredAt), premium, credit.CampaignId));
    }

    private async Task Change(EventEnvelope envelope, string kind, Guid policyId, decimal amount, CancellationToken cancellationToken)
    {
        if (await production.Recorded(envelope.EventId, cancellationToken))
        {
            return;
        }

        if (await production.IssuedEntry(BusinessUnits.General, policyId, cancellationToken) is not { } issued)
        {
            // A policy whose issue Sales didn't record (issued before the read model existed) isn't production, so neither is its change.
            logger.LogInformation("Policy {PolicyId}'s {Kind} entry was not recorded: its issue is not in the production read model", policyId, kind);
            return;
        }

        production.Add(ProductionEntry.Change(envelope.EventId, kind, issued, businessDate.DateOf(envelope.OccurredAt), amount));
    }

    /// <summary>The owner and campaign (SAL-010) of the opportunity the quote or proposal is linked to, if any.</summary>
    private async Task<Credit> CreditOf(string domain, string recordType, Guid recordId, string? recordRef, CancellationToken cancellationToken)
    {
        var linked = await sales.LinkedTo(domain, recordType, recordId, recordRef, cancellationToken);
        return new(linked.Select(o => o.OwnerUserId).FirstOrDefault(o => o is not null), linked.Select(o => o.CampaignId).FirstOrDefault(c => c is not null));
    }

    private sealed record Credit(Guid? Officer, Guid? CampaignId);
}
