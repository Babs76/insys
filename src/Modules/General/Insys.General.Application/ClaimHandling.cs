/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : General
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
using System.Text.Json;
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.ClaimsFramework.Contracts;
using Insys.General.Domain;
using Insys.General.Domain.Claims;
using Insys.General.Domain.Policies;
using Insys.General.Domain.Underwriting;
using Insys.Party.Contracts;
using Insys.ProductFactory.Contracts;

namespace Insys.General.Application;

/// <summary>Command NotifyLoss: the first notification of a loss on a policy's coverage.</summary>
public sealed record NotifyLoss(Guid PolicyId, Guid? RiskObjectId, [property: CodeList(CodeLists.Coverages, "code")] string CoverageCode, DateOnly LossDate, [property: CodeList(CodeLists.LossCauses, "cause_code")] string CauseCode,
    [property: CodeList(CodeLists.Perils, "peril_code")] string PerilCode, [property: CodeList(CodeLists.CatastropheEvents, "event_code")] string? CatEventCode,
    string? Description) : ICommand<ClaimView>;

/// <summary>
/// Command SetClaimEvent (REI-005; Ade's decisions record of 2 January 2027): the claim's event code set after notification, changed, or cleared (null),
/// with the reason, audited. Claims sharing an event code are one occurrence for excess of loss reinsurance; a claim with none is its own.
/// </summary>
public sealed record SetClaimEvent(Guid ClaimId, [property: CodeList(CodeLists.CatastropheEvents, "event_code")] string? EventCode, string Reason) : ICommand<ClaimView>;

public sealed class SetClaimEventValidator : AbstractValidator<SetClaimEvent>
{
    public SetClaimEventValidator()
    {
        RuleFor(c => c.EventCode).MaximumLength(15);
        RuleFor(c => c.Reason).NotEmpty().MaximumLength(500);
    }
}

/// <summary>Command RegisterClaim: the cover is validated (GEN-006) and the Claims Framework allocates the claim number (CLM-005).</summary>
public sealed record RegisterClaim(Guid ClaimId) : ICommand<ClaimView>;

/// <summary>Command AddClaimParty: the role is one in force in the tenant's claim party roles (OQ-122).</summary>
public sealed record AddClaimParty(Guid ClaimId, Guid PartyId, [property: CodeList(CodeLists.ClaimPartyRoles, "code")] string Role, string? InsurerRef) : ICommand<ClaimView>;

/// <summary>Command AppointAssessor: an assessor on an approved panel for the line (GEN-007).</summary>
public sealed record AppointAssessor(Guid ClaimId, Guid AssessorPartyId) : ICommand<ClaimView>;

/// <summary>Command ApproveSettlement: requested by the maker, approved in Workflow by a second person within authority (SRS-002).</summary>
/// <param name="BankAccountId">The payee's verified bank account (party.bank_account); the approval covers it with the payee and amount.</param>
/// <param name="ApprovalCategory">Optional (CLM-007): what the settlement's approval is for, a claims approval category in force, so the levels it needs can differ by it (WFL-006).</param>
public sealed record RequestSettlement(Guid ClaimId, Guid PayeePartyId, Guid BankAccountId, [property: CodeList(CodeLists.ReserveTypes, "code")] string ReserveType,
    [property: CodeList(CodeLists.ClaimDecisionReasons, "code")] string DecisionCode, string Rationale,
    [property: CodeList(CodeLists.ClaimApprovalCategories, "category_code")] string? ApprovalCategory = null)
    : ICommand<ClaimView>;

public sealed record DeclineClaim(Guid ClaimId, [property: CodeList(CodeLists.ClaimDecisionReasons, "code")] string DecisionCode, string Rationale) : ICommand<ClaimView>;

public enum ClaimAction
{
    Close,
}

public sealed record ChangeClaim(Guid ClaimId, ClaimAction Action) : ICommand<ClaimView>;

/// <summary>Command ReopenClaim (CLM-011): asks for a closed or declined claim to be reopened, with a reason of at most 500 characters (OQ-232 item 4.5).</summary>
public sealed record RequestClaimReopen(Guid ClaimId, string Reason) : ICommand<ClaimView>;

public sealed record GetClaim(Guid ClaimId) : IQuery<ClaimView>;

public enum AssessmentAction
{
    Start,
    Accept,
    RequestFurtherWork,
}

public sealed record ChangeAssessment(Guid AssessmentId, AssessmentAction Action) : ICommand<AssessmentView>;

public sealed record RecordEstimate(Guid AssessmentId, Guid RepairerPartyId, decimal Amount) : ICommand<AssessmentView>;

/// <summary>Command SubmitReport: the assessed amount; the excess is applied from the coverage's excess schedule (GEN-008).</summary>
public sealed record SubmitReport(Guid AssessmentId, decimal AssessedAmount, Guid? ReportDocumentId) : ICommand<AssessmentView>;

public sealed record GetAssessment(Guid AssessmentId) : IQuery<AssessmentView>;


public sealed record OpenRecovery(Guid ClaimId, [property: CodeList(CodeLists.RecoveryTypes, "code")] string RecoveryType, Guid? CounterpartyPartyId,
    decimal ExpectedAmount) : ICommand<RecoveryView>;

public enum RecoveryAction
{
    SendDemand,
    WriteOff,
    Close,
}

public sealed record ChangeRecovery(Guid RecoveryId, RecoveryAction Action) : ICommand<RecoveryView>;

public sealed record AddSalvageItem(Guid RecoveryId, string Description) : ICommand<RecoveryView>;

public sealed record DisposeSalvage(Guid RecoveryId, Guid ItemId, [property: CodeList(CodeLists.DisposalMethods, "code")] string DisposalMethod,
    decimal Proceeds) : ICommand<RecoveryView>;

/// <summary>Command RecordRecovery: recorded as a claim financial movement against the reserve type (CLM-004).</summary>
public sealed record RecordRecovery(Guid RecoveryId, decimal Amount, [property: CodeList(CodeLists.ReserveTypes, "code")] string? ReserveType) : ICommand<RecoveryView>;

public sealed record GetRecovery(Guid RecoveryId) : IQuery<RecoveryView>;

/// <summary>A claim's recoveries (BR-032), by ID for cursor paging; the claim must be in the caller's scope (F103).</summary>
public sealed record ListClaimRecoveries(Guid ClaimId, Guid? AfterId, int Limit) : IQuery<IReadOnlyList<RecoveryView>>;

public sealed class NotifyLossValidator : AbstractValidator<NotifyLoss>
{
    public NotifyLossValidator()
    {
        RuleFor(c => c.PolicyId).NotEmpty();
        RuleFor(c => c.CoverageCode).NotEmpty().MaximumLength(20);
        RuleFor(c => c.CauseCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.PerilCode).NotEmpty().MaximumLength(10);
        RuleFor(c => c.CatEventCode).MaximumLength(15);
    }
}

public sealed class AddClaimPartyValidator : AbstractValidator<AddClaimParty>
{
    public AddClaimPartyValidator()
    {
        RuleFor(c => c.PartyId).NotEmpty();
        RuleFor(c => c.Role).NotEmpty().MaximumLength(15);
        RuleFor(c => c.InsurerRef).MaximumLength(60);
    }
}

public sealed class RequestSettlementValidator : AbstractValidator<RequestSettlement>
{
    public RequestSettlementValidator()
    {
        RuleFor(c => c.PayeePartyId).NotEmpty();
        RuleFor(c => c.BankAccountId).NotEmpty();
        RuleFor(c => c.ReserveType).NotEmpty().MaximumLength(15);
        RuleFor(c => c.DecisionCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.Rationale).NotEmpty().MaximumLength(4000);
        RuleFor(c => c.ApprovalCategory).MaximumLength(30);
    }
}

public sealed class RequestClaimReopenValidator : AbstractValidator<RequestClaimReopen>
{
    public RequestClaimReopenValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(GeneralClaim.ReopenReasonMaxLength);
}

public sealed class DeclineClaimValidator : AbstractValidator<DeclineClaim>
{
    public DeclineClaimValidator()
    {
        RuleFor(c => c.DecisionCode).NotEmpty().MaximumLength(15);
        RuleFor(c => c.Rationale).NotEmpty().MaximumLength(4000);
    }
}

public sealed class SubmitReportValidator : AbstractValidator<SubmitReport>
{
    public SubmitReportValidator() => RuleFor(c => c.AssessedAmount).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
}

public sealed class OpenRecoveryValidator : AbstractValidator<OpenRecovery>
{
    public OpenRecoveryValidator()
    {
        RuleFor(c => c.RecoveryType).NotEmpty().MaximumLength(15);
        RuleFor(c => c.ExpectedAmount).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
    }
}

internal static class ClaimContext
{
    public static async Task<Result<(GeneralClaim Claim, GeneralPolicy Policy)>> Load(IGeneralRepository general, Guid claimId, CancellationToken cancellationToken)
    {
        if (await general.Claim(claimId, cancellationToken) is not { } claim)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The claim was not found.");
        }

        return await general.Policy(claim.PolicyId, cancellationToken) is { } policy
            ? (claim, policy)
            : Error.NotFound(ErrorCodes.NotFound, "The claim's policy was not found.");
    }

    /// <summary>The coverage that answers the claim, and the product's schedules for it.</summary>
    public static async Task<Result<(GeneralCoverage Coverage, ProductTerms Product)>> Coverage(GeneralClaim claim, GeneralPolicy policy, ISellableProducts products,
        Guid tenantId, DateOnly day, CancellationToken cancellationToken)
    {
        var product = await Products.Issued(products, tenantId, policy.ProductCode, policy.ProductVersion, day, cancellationToken);
        if (product.IsFailure)
        {
            return product.Error;
        }

        return policy.Coverage(claim.RiskObjectId, claim.CoverageCode) is { } coverage
            ? (coverage, product.Value)
            : Error.Validation(GeneralErrorCodes.NotCovered, $"Policy {policy.PolicyNumber} has no {claim.CoverageCode} coverage for the claim.");
    }
}

internal sealed class NotifyLossHandler(IGeneralRepository general, IGeneralCodes codes, IBusinessDate businessDate, IClock clock, IAuditTrail audit,
    IExecutionContext execution, ProductFactory.Contracts.ISellableProducts products, ITenantContext tenant) : ICommandHandler<NotifyLoss, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(NotifyLoss command, CancellationToken cancellationToken)
    {
        if (await general.Policy(command.PolicyId, cancellationToken) is not { } policy)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The policy was not found.");
        }

        foreach (var (kind, code) in new[] { (GeneralCode.LossCause, command.CauseCode), (GeneralCode.Peril, command.PerilCode) }
                     .Concat(command.CatEventCode is { } cat ? [(GeneralCode.CatastropheEvent, cat)] : []))
        {
            if (!await codes.Exists(kind, code, businessDate.Today, cancellationToken))
            {
                return Error.Validation(GeneralErrorCodes.CodeNotInForce, $"{code} is not a {kind} code in force.");
            }
        }

        if (command.CatEventCode is { } eventCode && await ClaimEvents.Check(codes, eventCode, command.LossDate, businessDate.Today, cancellationToken) is { IsFailure: true } outside)
        {
            return outside.Error;
        }

        // Only a peril of the policy's product line, and a cause of that peril (Ade, 28 October 2026; the list BR-093 gives the portal).
        var line = (await products.Version(tenant.RequireTenantId(), policy.ProductCode, policy.ProductVersion, businessDate.Today, cancellationToken))?.Line;
        var (perils, causes) = line is null ? ([], []) : await codes.LossCodes(line, businessDate.Today, cancellationToken);
        if (perils.All(p => p.Code != command.PerilCode))
        {
            return Error.Validation(GeneralErrorCodes.LossCodeNotForLine, $"{command.PerilCode} is not a peril of {policy.ProductCode}'s line {line}.");
        }

        if (causes.All(c => c.Code != command.CauseCode || c.Peril != command.PerilCode))
        {
            return Error.Validation(GeneralErrorCodes.LossCodeNotForLine, $"{command.CauseCode} is not a loss cause of peril {command.PerilCode} on {policy.ProductCode}'s line {line}.");
        }

        var claim = GeneralClaim.NotifyLoss(Guid.CreateVersion7(), command.PolicyId, command.RiskObjectId, command.CoverageCode, command.LossDate, command.CauseCode,
            command.PerilCode, command.CatEventCode, command.Description, businessDate.Today, clock.UtcNow);
        if (claim.IsFailure)
        {
            return claim.Error;
        }

        claim.Value.PlaceAt(policy.ProductCode, policy.OrgNodeCode);
        claim.Value.RecordChannel(execution.ChannelCode);
        general.Add(claim.Value);
        audit.Record(new AuditEntry("GENERAL", "NotifyLoss", nameof(GeneralClaim), claim.Value.Id.ToString()));
        return ClaimView.From(claim.Value);
    }
}

internal sealed class RegisterClaimHandler(IGeneralRepository general, IClaimRegistry registry, IClaimOutstandingReserves reserves, ITenantContext tenant, IBusinessDate businessDate,
    IClock clock, IAuditTrail audit) : ICommandHandler<RegisterClaim, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(RegisterClaim command, CancellationToken cancellationToken)
    {
        var loaded = await ClaimContext.Load(general, command.ClaimId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (claim, policy) = loaded.Value;
        if (claim.Status != ClaimStatus.FirstNotification)
        {
            return ClaimView.From(claim);
        }

        // Cover first (GEN-006), so a claim number is allocated only for a loss the policy covers.
        var covered = policy.CoversLoss(claim.RiskObjectId, claim.CoverageCode, claim.LossDate);
        if (covered.IsFailure)
        {
            return covered.Error;
        }

        var facts = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
        {
            ["days_since_inception"] = claim.LossDate.DayNumber - policy.PeriodStart.DayNumber,
            ["days_to_notification"] = businessDate.DateOf(claim.NotifiedAt).DayNumber - claim.LossDate.DayNumber,
            ["peril_code"] = claim.PerilCode,
            ["cause_code"] = claim.CauseCode,
            ["catastrophe"] = claim.CatEventCode is not null,
            ["sum_insured"] = policy.Coverage(claim.RiskObjectId, claim.CoverageCode)?.SumInsured,
        });
        var registered = await registry.Register("GENERAL", claim.Id, policy.Id, new ClaimOwner(policy.ProductCode, policy.OrgNodeCode), facts, null, cancellationToken);
        if (!registered.Succeeded)
        {
            return Error.Validation(registered.ErrorCode ?? ErrorCodes.ValidationFailed, registered.ErrorMessage ?? "The claim number could not be allocated.");
        }

        audit.Record(new AuditEntry("GENERAL", "RegisterClaim", nameof(GeneralClaim), claim.Id.ToString(), new Dictionary<string, string?> { ["claim"] = registered.ClaimNumber }));
        var result = claim.RegisterClaim(policy, registered.ClaimNumber!, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        // GEN-011 (Ade's decisions record of 2 January 2027, row "228 slice 3"): each follower is told of the loss at registration, so it can reserve, by
        // the arrangement in effect on the loss date. TODO(spec): the reserve is what is outstanding at registration, which a General claim registers
        // without, so normally 0 (OQ-253 item 4).
        if (policy.CoInsuranceOn(claim.LossDate) is { } arrangement && CoInsurerNotices.Followers(arrangement.Terms).Count > 0)
        {
            var reserve = await reserves.Outstanding(tenant.RequireTenantId(), registered.ClaimNumber!, cancellationToken);
            claim.NoticeCoInsurersOfLoss(arrangement.Terms, policy.PolicyNumber, reserve, policy.Currency, clock.UtcNow);
        }

        return ClaimView.From(claim);
    }
}

internal sealed class AddClaimPartyHandler(IGeneralRepository general, IGeneralCodes codes, IBusinessDate businessDate) : ICommandHandler<AddClaimParty, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(AddClaimParty command, CancellationToken cancellationToken)
    {
        if (await general.Claim(command.ClaimId, cancellationToken) is not { } claim)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The claim was not found.");
        }

        if (!await codes.Exists(GeneralCode.ClaimPartyRole, command.Role, businessDate.Today, cancellationToken))
        {
            return Error.Validation(GeneralErrorCodes.CodeNotInForce, $"{command.Role} is not a claim party role in force.");
        }

        claim.AddParty(command.PartyId, command.Role, command.InsurerRef);
        return ClaimView.From(claim);
    }
}

internal sealed class AppointAssessorHandler(IGeneralRepository general, IGeneralCodes codes, ISellableProducts products, ITenantContext tenant, IBusinessDate businessDate, IClock clock)
    : ICommandHandler<AppointAssessor, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(AppointAssessor command, CancellationToken cancellationToken)
    {
        var loaded = await ClaimContext.Load(general, command.ClaimId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (claim, policy) = loaded.Value;
        var product = await Products.Issued(products, tenant.RequireTenantId(), policy.ProductCode, policy.ProductVersion, businessDate.Today, cancellationToken);
        if (product.IsFailure)
        {
            return product.Error;
        }

        if (!await codes.OnPanel(command.AssessorPartyId, product.Value.Line, repairer: false, businessDate.Today, cancellationToken))
        {
            return Error.Validation(GeneralErrorCodes.AssessorNotOnPanel, $"The assessor is not on an approved panel for {product.Value.Line} (GEN-007).");
        }

        var result = claim.AppointAssessor(command.AssessorPartyId, clock.UtcNow);
        return result.IsFailure ? result.Error : ClaimView.From(claim);
    }
}

internal sealed class RequestSettlementHandler(IGeneralRepository general, IGeneralCodes codes, ISellableProducts products, IBankAccounts bankAccounts, ITenantContext tenant,
    IClaimDecisionReasons reasons, IClaimApprovalCategories categories, IExecutionContext execution, IBusinessDate businessDate, IClock clock, IAuditTrail audit)
    : ICommandHandler<RequestSettlement, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(RequestSettlement command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        var loaded = await ClaimContext.Load(general, command.ClaimId, cancellationToken);
        if (user.IsFailure || loaded.IsFailure)
        {
            return user.IsFailure ? user.Error : loaded.Error!;
        }

        var (claim, policy) = loaded.Value;
        var assessment = (await general.Assessments(claim.Id, cancellationToken)).Where(a => a.Status == AssessmentStatus.Accepted).MaxBy(a => a.AssessedAt);
        if (assessment is null)
        {
            return Error.Conflict(GeneralErrorCodes.AssessmentNotAccepted, "The settlement follows an accepted loss assessment.");
        }

        var coverage = await ClaimContext.Coverage(claim, policy, products, tenant.RequireTenantId(), businessDate.Today, cancellationToken);
        if (coverage.IsFailure)
        {
            return coverage.Error;
        }

        // Paid only to the payee's own verified account in the policy's currency.
        if (await bankAccounts.Get(tenant.RequireTenantId(), command.BankAccountId, cancellationToken) is not { IsPayable: true } account
            || account.PartyId != command.PayeePartyId || account.Currency != policy.Currency)
        {
            return Error.Validation(GeneralErrorCodes.BankAccountNotPayable, "The bank account is not the payee's verified, current account in the policy's currency.");
        }

        // CLM-007: the approval's category, when given, is one in force (OQ-232 item 1.12).
        if (command.ApprovalCategory is { } category && !await categories.InForce(tenant.RequireTenantId(), category, businessDate.Today, cancellationToken))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The approval category is not a claims approval category in force.",
                new Dictionary<string, string[]> { ["approvalCategory"] = ["Not a claims approval category in force (claims.ref_claim_approval_categories)."] });
        }

        audit.Record(new AuditEntry("GENERAL", "ApproveSettlement", nameof(GeneralClaim), claim.Id.ToString()));
        var limits = coverage.Value.Product.Limits.Where(l => l.CoverageCode == claim.CoverageCode && l.Currency == policy.Currency).ToList();
        var aggregate = await ClaimsAggregate.Remaining(general, codes, claim.Id, policy.Id, claim.CoverageCode, claim.LossDate, policy.PeriodStart, policy.PeriodEnd,
            businessDate.Today, cancellationToken);
        // The decision code as a claim decision reason (OQ-102): a settlement below the claimed amount needs a PARTIAL one.
        var reason = await reasons.InForce(tenant.RequireTenantId(), command.DecisionCode, businessDate.Today, cancellationToken);
        var result = claim.RequestSettlement(new SettlementRequest(assessment.AssessedAmount!.Value, assessment.ExcessApplied!.Value, command.PayeePartyId,
            account.Id, account.AccountNumberHash, command.ReserveType, command.DecisionCode, command.Rationale, reason?.DecisionType, command.ApprovalCategory),
            coverage.Value.Coverage, limits,
            policy.Currency, user.Value, clock.UtcNow, aggregate);
        return result.IsFailure ? result.Error : ClaimView.From(claim);
    }
}

/// <summary>Command DeclineClaim; a claim declined in full sends the policyholder its rights, with the reason's wording (OQ-102).</summary>
internal sealed class DeclineClaimHandler(IGeneralRepository general, ClaimsFramework.Contracts.IClaimDecisionReasons reasons, ITenantContext tenant, IBusinessDate businessDate,
    IExecutionContext execution, IClock clock, IAuditTrail audit) : ICommandHandler<DeclineClaim, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(DeclineClaim command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await general.Claim(command.ClaimId, cancellationToken) is not { } claim)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The claim was not found.");
        }

        audit.Record(new AuditEntry("GENERAL", "DeclineClaim", nameof(GeneralClaim), claim.Id.ToString(), new Dictionary<string, string?> { ["decision"] = command.DecisionCode }));
        var result = claim.DeclineClaim(command.DecisionCode, command.Rationale, user.Value, clock.UtcNow);
        if (result.IsSuccess && await general.Policy(claim.PolicyId, cancellationToken) is { } policy)
        {
            var reason = await reasons.InForce(tenant.RequireTenantId(), command.DecisionCode, businessDate.Today, cancellationToken);
            result = claim.NoticeDeclineRights(new ClaimRightsNotice(policy.PolicyholderPartyId, reason?.CustomerWording, policy.Currency, businessDate.Today), clock.UtcNow);
        }

        return result.IsFailure ? result.Error : ClaimView.From(claim);
    }
}

/// <summary>Close a claim.</summary>
internal sealed class ChangeClaimHandler(IGeneralRepository general, IClock clock, IAuditTrail audit) : ICommandHandler<ChangeClaim, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(ChangeClaim command, CancellationToken cancellationToken)
    {
        if (await general.Claim(command.ClaimId, cancellationToken) is not { } claim)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The claim was not found.");
        }

        audit.Record(new AuditEntry("GENERAL", "CloseClaim", nameof(GeneralClaim), claim.Id.ToString()));
        var closed = claim.CloseClaim(clock.UtcNow);
        return closed.IsFailure ? closed.Error : ClaimView.From(claim);
    }
}

/// <summary>
/// Ask for a claim to be reopened, which a second person approves in Workflow (CLM-011, CLAIM_REOPEN) before it reopens. The reason goes to the checker on
/// the approval and into the audit trail (OQ-232 item 4.5).
/// </summary>
internal sealed class RequestClaimReopenHandler(IGeneralRepository general, IExecutionContext execution, IClock clock, IAuditTrail audit)
    : ICommandHandler<RequestClaimReopen, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(RequestClaimReopen command, CancellationToken cancellationToken)
    {
        if (await general.Claim(command.ClaimId, cancellationToken) is not { } claim)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The claim was not found.");
        }

        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        audit.Record(new AuditEntry("GENERAL", "RequestReopenClaim", nameof(GeneralClaim), claim.Id.ToString(),
            new Dictionary<string, string?> { ["status"] = claim.Status.ToString(), ["reason"] = command.Reason.Trim() }));
        var result = claim.RequestReopen(user.Value, command.Reason, clock.UtcNow);
        return result.IsFailure ? result.Error : ClaimView.From(claim);
    }
}

/// <summary>
/// REI-005: an event code names an event in force in the catastrophe event register whose dates include the claim's loss date.
/// TODO(spec): the event's peril isn't compared with the claim's, since one event (a storm) may cause losses under several perils (OQ-243 item 1).
/// </summary>
internal static class ClaimEvents
{
    public static async Task<Result> Check(IGeneralCodes codes, string eventCode, DateOnly lossDate, DateOnly today, CancellationToken cancellationToken)
    {
        if (await codes.CatastropheEventDates(eventCode, today, cancellationToken) is not { } dates)
        {
            return Error.Validation(GeneralErrorCodes.CodeNotInForce, $"{eventCode} is not a {GeneralCode.CatastropheEvent} code in force.");
        }

        return lossDate < dates.From || lossDate > dates.To
            ? Error.Validation(ErrorCodes.ValidationFailed, $"The loss date {lossDate:yyyy-MM-dd} is outside event {eventCode}'s dates, {dates.From:yyyy-MM-dd} to {dates.To:yyyy-MM-dd}.")
            : Result.Success();
    }
}

internal sealed class SetClaimEventHandler(IGeneralRepository general, IGeneralCodes codes, IBusinessDate businessDate, IClock clock, IAuditTrail audit)
    : ICommandHandler<SetClaimEvent, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(SetClaimEvent command, CancellationToken cancellationToken)
    {
        if (await general.Claim(command.ClaimId, cancellationToken) is not { } claim)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The claim was not found.");
        }

        var eventCode = string.IsNullOrWhiteSpace(command.EventCode) ? null : command.EventCode;
        if (eventCode is not null && await ClaimEvents.Check(codes, eventCode, claim.LossDate, businessDate.Today, cancellationToken) is { IsFailure: true } refused)
        {
            return refused.Error;
        }

        if (eventCode != claim.CatEventCode)
        {
            audit.Record(new AuditEntry("GENERAL", "SetClaimEvent", nameof(GeneralClaim), claim.Id.ToString(), new Dictionary<string, string?>
            {
                ["from"] = claim.CatEventCode, ["to"] = eventCode, ["reason"] = command.Reason,
            }));
        }

        var result = claim.ChangeEvent(eventCode, clock.UtcNow);
        return result.IsFailure ? result.Error : ClaimView.From(claim);
    }
}

internal sealed class GetClaimHandler(IGeneralRepository general, Workflow.Contracts.IApprovalHistory history, IGeneralCodes codes, ISellableProducts products,
    Billing.Contracts.IPolicyArrears arrears, IClaimOutstandingReserves reserves, ITenantContext tenant, IBusinessDate businessDate) : IQueryHandler<GetClaim, ClaimView>
{
    public async Task<Result<ClaimView>> Handle(GetClaim query, CancellationToken cancellationToken)
    {
        if (await general.Claim(query.ClaimId, cancellationToken) is not { } claim)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The claim was not found.");
        }

        var view = ClaimView.From(claim);
        var policy = await general.Policy(claim.PolicyId, cancellationToken);
        return view with
        {
            LatestRejection = await history.Latest(Contracts.GeneralApprovals.SettlementBusinessRefType, claim.Id, cancellationToken),
            Reopen = view.Reopen! with { LatestRejection = await history.Latest(Contracts.GeneralApprovals.ReopenBusinessRefType, claim.Id, cancellationToken) },
            Figures = policy is not null ? await Figures(claim, policy, cancellationToken) : null,
            CoInsurance = policy?.CoInsuranceOn(claim.LossDate) is { } arrangement ? await CoInsurance(claim, policy, arrangement, cancellationToken) : null,
        };
    }

    /// <summary>
    /// GEN-011 (OQ-228 slice 3): the claim's reserve, payments and recoveries at 100%, with each participant's share by the arrangement in effect on the
    /// loss date. The reserve outstanding is the Claims Framework's (every reserve type), what was paid is the gross of the claim's settlements, and what
    /// was recovered is the sum of its recoveries.
    /// </summary>
    private async Task<ClaimCoInsuranceView> CoInsurance(GeneralClaim claim, GeneralPolicy policy, PolicyCoInsurance arrangement, CancellationToken cancellationToken)
    {
        var reserve = claim.ClaimNumber is { } number ? await reserves.Outstanding(tenant.RequireTenantId(), number, cancellationToken) : 0m;
        var recovered = await general.RecoveredOnClaim(claim.Id, cancellationToken);
        return ClaimCoInsuranceView.Of(arrangement, policy.Currency, reserve, claim.SettledToDate, recovered);
    }

    /// <summary>
    /// CLM-013: the policy's premium position (Billing's arrears query) and the claim's remaining limit and aggregate, by the settlement's own
    /// rules (GEN-008, F062 §2), on the business date, net of what the claim was already paid (OQ-232 item 13.1). Read only: nothing is changed.
    /// </summary>
    private async Task<ClaimFiguresView> Figures(GeneralClaim claim, GeneralPolicy policy, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var today = businessDate.Today;
        var owed = await arrears.For(tenantId, Contracts.GeneralRatingSubjects.SourceDomain, policy.Id, today, cancellationToken);
        var coverage = await ClaimContext.Coverage(claim, policy, products, tenantId, today, cancellationToken);
        decimal? limit = coverage.IsSuccess
            ? ExcessCalculator.Cap(coverage.Value.Coverage.SumInsured,
                coverage.Value.Product.Limits.Where(l => l.CoverageCode == claim.CoverageCode && l.Currency == policy.Currency))
            : null;
        var aggregate = await codes.AggregateLimit(claim.CoverageCode, today, cancellationToken);
        var remaining = aggregate is null ? null
            : await ClaimsAggregate.Remaining(general, codes, claim.Id, policy.Id, claim.CoverageCode, claim.LossDate, policy.PeriodStart, policy.PeriodEnd, today,
                cancellationToken);
        // OQ-232 item 13.1: net of what the claim was already paid, as the settlement is checked (ExcessCalculator.Settlement).
        decimal? remainingLimit = (limit, remaining) switch
        {
            ({ } l, { } r) => Math.Min(ExcessCalculator.Remaining(l, claim.SettledToDate), r),
            ({ } l, null) => ExcessCalculator.Remaining(l, claim.SettledToDate),
            _ => null,
        };
        return new ClaimFiguresView(policy.Currency,
            new ClaimPremiumPositionView(owed.OverdueInstalments, owed.OldestDueDate, owed.Outstanding),
            limit, aggregate?.Amount, remaining, remainingLimit);
    }
}

internal sealed class ChangeAssessmentHandler(IGeneralRepository general, IExecutionContext execution) : ICommandHandler<ChangeAssessment, AssessmentView>
{
    public async Task<Result<AssessmentView>> Handle(ChangeAssessment command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await general.Assessment(command.AssessmentId, cancellationToken) is not { } assessment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The loss assessment was not found.");
        }

        var result = command.Action switch
        {
            AssessmentAction.Start => assessment.Start(),
            AssessmentAction.Accept => assessment.AcceptAssessment(user.Value),
            _ => assessment.RequestFurtherWork(),
        };
        return result.IsFailure ? result.Error : AssessmentView.From(assessment);
    }
}

internal sealed class RecordEstimateHandler(IGeneralRepository general, IGeneralCodes codes, ISellableProducts products, ITenantContext tenant, IBusinessDate businessDate)
    : ICommandHandler<RecordEstimate, AssessmentView>
{
    public async Task<Result<AssessmentView>> Handle(RecordEstimate command, CancellationToken cancellationToken)
    {
        if (await general.Assessment(command.AssessmentId, cancellationToken) is not { } assessment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The loss assessment was not found.");
        }

        var loaded = await ClaimContext.Load(general, assessment.ClaimId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var product = await Products.Issued(products, tenant.RequireTenantId(), loaded.Value.Policy.ProductCode, loaded.Value.Policy.ProductVersion, businessDate.Today,
            cancellationToken);
        if (product.IsFailure)
        {
            return product.Error;
        }

        if (!await codes.OnPanel(command.RepairerPartyId, product.Value.Line, repairer: true, businessDate.Today, cancellationToken))
        {
            return Error.Validation(GeneralErrorCodes.AssessorNotOnPanel, $"The repairer is not on an approved panel for {product.Value.Line} (GEN-007).");
        }

        var result = assessment.RecordEstimate(command.RepairerPartyId, command.Amount);
        return result.IsFailure ? result.Error : AssessmentView.From(assessment);
    }
}

internal sealed class SubmitReportHandler(IGeneralRepository general, ISellableProducts products, ITenantContext tenant, IBusinessDate businessDate, IClock clock) : ICommandHandler<SubmitReport, AssessmentView>
{
    public async Task<Result<AssessmentView>> Handle(SubmitReport command, CancellationToken cancellationToken)
    {
        if (await general.Assessment(command.AssessmentId, cancellationToken) is not { } assessment)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The loss assessment was not found.");
        }

        var loaded = await ClaimContext.Load(general, assessment.ClaimId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var coverage = await ClaimContext.Coverage(loaded.Value.Claim, loaded.Value.Policy, products, tenant.RequireTenantId(), businessDate.Today, cancellationToken);
        if (coverage.IsFailure)
        {
            return coverage.Error;
        }

        // The excess the coverage's excess schedule applies to the assessed amount (GEN-008).
        var schedule = coverage.Value.Product.Limits.Where(l => l.ScheduleCode == coverage.Value.Coverage.ExcessScheduleCode && l.CoverageCode == coverage.Value.Coverage.CoverageCode);
        var excess = coverage.Value.Coverage.ExcessScheduleCode is null ? 0 : ExcessCalculator.Excess(schedule, command.AssessedAmount);
        var result = assessment.SubmitReport(command.AssessedAmount, excess, command.ReportDocumentId, clock.UtcNow);
        return result.IsFailure ? result.Error : AssessmentView.From(assessment);
    }
}

/// <summary>An assessment is read through its claim, so one on a claim outside the caller's scope is not found (F103).</summary>
internal sealed class GetAssessmentHandler(IGeneralRepository general) : IQueryHandler<GetAssessment, AssessmentView>
{
    public async Task<Result<AssessmentView>> Handle(GetAssessment query, CancellationToken cancellationToken) =>
        await general.Assessment(query.AssessmentId, cancellationToken) is { } assessment && await general.Claim(assessment.ClaimId, cancellationToken) is not null
            ? AssessmentView.From(assessment)
            : Error.NotFound(ErrorCodes.NotFound, "The loss assessment was not found.");
}


internal sealed class OpenRecoveryHandler(IGeneralRepository general, IGeneralCodes codes, IBusinessDate businessDate) : ICommandHandler<OpenRecovery, RecoveryView>
{
    public async Task<Result<RecoveryView>> Handle(OpenRecovery command, CancellationToken cancellationToken)
    {
        if (await general.Claim(command.ClaimId, cancellationToken) is not { ClaimNumber: not null } claim)
        {
            return Error.NotFound(ErrorCodes.NotFound, "No registered claim was found.");
        }

        if (!await codes.Exists(GeneralCode.RecoveryType, command.RecoveryType, businessDate.Today, cancellationToken))
        {
            return Error.Validation(GeneralErrorCodes.CodeNotInForce, $"{command.RecoveryType} is not a recovery type in force.");
        }

        if (await general.Policy(claim.PolicyId, cancellationToken) is not { } policy)
        {
            return Error.NotFound(ErrorCodes.NotFound, "No registered claim was found.");
        }

        var recovery = RecoveryCase.OpenRecovery(Guid.CreateVersion7(), claim.Id, command.RecoveryType, command.CounterpartyPartyId, command.ExpectedAmount, policy.Currency);
        if (recovery.IsFailure)
        {
            return recovery.Error;
        }

        general.Add(recovery.Value);
        return RecoveryView.From(recovery.Value);
    }
}

internal sealed class ChangeRecoveryHandler(IGeneralRepository general) : ICommandHandler<ChangeRecovery, RecoveryView>
{
    public async Task<Result<RecoveryView>> Handle(ChangeRecovery command, CancellationToken cancellationToken)
    {
        if (await general.Recovery(command.RecoveryId, cancellationToken) is not { } recovery)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The recovery was not found.");
        }

        var result = command.Action switch
        {
            RecoveryAction.SendDemand => recovery.SendDemand(),
            RecoveryAction.WriteOff => recovery.WriteOff(),
            _ => recovery.CloseRecovery(),
        };
        return result.IsFailure ? result.Error : RecoveryView.From(recovery);
    }
}

internal sealed class AddSalvageItemHandler(IGeneralRepository general) : ICommandHandler<AddSalvageItem, RecoveryView>
{
    public async Task<Result<RecoveryView>> Handle(AddSalvageItem command, CancellationToken cancellationToken)
    {
        if (await general.Recovery(command.RecoveryId, cancellationToken) is not { } recovery)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The recovery was not found.");
        }

        var result = recovery.AddSalvageItem(command.Description);
        return result.IsFailure ? result.Error : RecoveryView.From(recovery);
    }
}

internal sealed class DisposeSalvageHandler(IGeneralRepository general, IGeneralCodes codes, IBusinessDate businessDate) : ICommandHandler<DisposeSalvage, RecoveryView>
{
    public async Task<Result<RecoveryView>> Handle(DisposeSalvage command, CancellationToken cancellationToken)
    {
        if (await general.Recovery(command.RecoveryId, cancellationToken) is not { } recovery)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The recovery was not found.");
        }

        if (!await codes.Exists(GeneralCode.SalvageDisposal, command.DisposalMethod, businessDate.Today, cancellationToken))
        {
            return Error.Validation(GeneralErrorCodes.CodeNotInForce, $"{command.DisposalMethod} is not a salvage disposal method in force.");
        }

        var result = recovery.DisposeSalvage(command.ItemId, command.DisposalMethod, command.Proceeds);
        return result.IsFailure ? result.Error : RecoveryView.From(recovery);
    }
}

internal sealed class RecordRecoveryHandler(IGeneralRepository general, IClock clock, IAuditTrail audit) : ICommandHandler<RecordRecovery, RecoveryView>
{
    public async Task<Result<RecoveryView>> Handle(RecordRecovery command, CancellationToken cancellationToken)
    {
        if (await general.Recovery(command.RecoveryId, cancellationToken) is not { } recovery)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The recovery was not found.");
        }

        var loaded = await ClaimContext.Load(general, recovery.ClaimId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        // The reserve the recovery is recorded against: as given, else the settlement's reserve type.
        if ((command.ReserveType ?? loaded.Value.Claim.SettlementReserveType) is not { } reserveType)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "A recovery is recorded against a reserve type.");
        }

        audit.Record(new AuditEntry("GENERAL", "RecordRecovery", nameof(RecoveryCase), recovery.Id.ToString()));
        var result = recovery.RecordRecovery(command.Amount, loaded.Value.Claim.ClaimNumber!, loaded.Value.Policy.Currency, reserveType, clock.UtcNow, loaded.Value.Claim);
        return result.IsFailure ? result.Error : RecoveryView.From(recovery);
    }
}

/// <summary>A recovery is read through its claim, so one on a claim outside the caller's scope is not found (F103).</summary>
internal sealed class GetRecoveryHandler(IGeneralRepository general, IGeneralLists lists) :
    IQueryHandler<GetRecovery, RecoveryView>,
    IQueryHandler<ListClaimRecoveries, IReadOnlyList<RecoveryView>>
{
    public async Task<Result<RecoveryView>> Handle(GetRecovery query, CancellationToken cancellationToken) =>
        await general.Recovery(query.RecoveryId, cancellationToken) is { } recovery && await general.Claim(recovery.ClaimId, cancellationToken) is not null
            ? RecoveryView.From(recovery)
            : Error.NotFound(ErrorCodes.NotFound, "The recovery was not found.");

    public async Task<Result<IReadOnlyList<RecoveryView>>> Handle(ListClaimRecoveries query, CancellationToken cancellationToken) =>
        await general.Claim(query.ClaimId, cancellationToken) is null
            ? Error.NotFound(ErrorCodes.NotFound, "The claim was not found.")
            : Result.Success<IReadOnlyList<RecoveryView>>(
                (await lists.Recoveries(query.ClaimId, query.AfterId, query.Limit, cancellationToken)).Select(RecoveryView.From).ToList());
}
