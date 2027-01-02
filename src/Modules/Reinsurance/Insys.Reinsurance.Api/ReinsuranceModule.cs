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
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.Reinsurance.Api.StaticData;
using Insys.Reinsurance.Application;
using Insys.Reinsurance.Contracts;
using Insys.Reinsurance.Domain;
using Insys.Reinsurance.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Reinsurance.Api;

public sealed record SettleRecoveryRequest(decimal Amount, DateOnly SettledOn);

/// <summary>A second person's decision on what waits on a technical account: its close, or its reversal.</summary>
public sealed record DecideTechnicalAccountRequest(bool Approve);

/// <summary>Why a closed technical account is reversed, at most 500 characters.</summary>
public sealed record ReverseTechnicalAccountRequest(string Reason);

/// <summary>The treaty version whose layers' premium is charged or adjusted.</summary>
public sealed record TreatyVersionRequest(int TreatyVersion);

/// <summary>
/// The Reinsurance module (§17): cessions under treaties and facultative arrangements, reproducible from the versions
/// they name (REI-002) and linked to their policies (REI-001); recoveries on settled claims, billed and settled
/// traceably (REI-003); and bordereaux per treaty and period, sent through the reinsurer adapter.
/// </summary>
public sealed class ReinsuranceModule : IModule
{
    public string Name => "Reinsurance";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => ReinsuranceFunctions.All;

    /// <summary>Business commands wait for the tenant to be activated (onboarding readiness).</summary>
    public bool TransactsBusiness => true;

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddReinsuranceInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        // A treaty version's deposit charge and premium adjustment are audited against the treaty definition (OQ-231 slice 4; GAP-029).
        AuditTargetTypes.Register("TreatyDefinition");
        ReinsuranceStaticDataEndpoints.MapStaticData(api);
        var reinsurance = api.MapGroup("/reinsurance").WithTags(Name).ETagsFromRowVersion();

        reinsurance.MapGet("/cessions", async (string? sourceDomain, Guid? policyRef, string? treatyCode, string? periodCode, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListCessions(new CessionSearch(sourceDomain, policyRef, treatyCode, periodCode), after, size), ct), c => c.Id))
            .Produces<CursorPage<CessionView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceListCessions")
            .WithSummary("Cessions, superseded ones included, with the treaty, rule and gross amounts they were calculated from (REI-001, REI-002), oldest first")
            .WithDescription("A policy's (sourceDomain and policyRef together), a treaty's, or those calculated in a month (periodCode yyyy-MM), as a cursor page "
                + "(BR-048; was a policy's array).")
            .WithKnownValues("sourceDomain", ["GENERAL", "LIFE", "HEALTH"], "The policy's domain.")
            .RequirePermission(ReinsurancePermissions.CessionRead);

        reinsurance.MapGet("/cessions/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetCession(id), ct)).ToHttp(Results.Ok))
            .Produces<CessionView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceGetCession")
            .WithSummary("A cession, superseded or not, with the treaty, rule and gross amounts it was calculated from (DE-066)")
            .RequirePermission(ReinsurancePermissions.CessionRead);

        reinsurance.MapGet("/recoveries", async (string? claimNumber, RecoveryStatus? status, string? cursor, int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListRecoveries(claimNumber, status, after, size), ct), r => r.Id))
            .Produces<CursorPage<RecoveryView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceListRecoveries")
            .WithSummary("Recoveries, by claim or status, oldest first, as a cursor page (BR-049; was an array with `after`)")
            .RequirePermission(ReinsurancePermissions.RecoveryRead);

        reinsurance.MapGet("/recoveries/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetRecovery(id), ct)).ToHttp(Results.Ok))
            .Produces<RecoveryView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceGetRecovery")
            .WithSummary("A recovery, with what was recoverable, billed and settled (REI-003)")
            .RequirePermission(ReinsurancePermissions.RecoveryRead);

        reinsurance.MapPost("/recoveries/{id:guid}/bill", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new BillRecovery(id), ct)).ToHttp(Results.Ok))
            .Produces<RecoveryView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceBillRecovery")
            .WithSummary("Bill an identified recovery to the reinsurer through the adapter")
            .RequirePermission(ReinsurancePermissions.RecoveryUpdate);

        reinsurance.MapPost("/recoveries/{id:guid}/settle", async (Guid id, SettleRecoveryRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SettleRecovery(id, r.Amount, r.SettledOn), ct)).ToHttp(Results.Ok))
            .Produces<RecoveryView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceSettleRecovery")
            .WithSummary("Record what the reinsurer paid on a billed recovery; a difference stays visible for reconciliation (REI-003)")
            .RequirePermission(ReinsurancePermissions.RecoveryUpdate);

        // REI-005, REI-006, REI-009 (OQ-231 slice 2): what occurrences recover from layers, and each layer's remaining capacity.
        reinsurance.MapGet("/layer-recoveries", async (string? treatyCode, int? treatyVersion, string? occurrenceKey, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListLayerRecoveries(treatyCode, treatyVersion, occurrenceKey, after, size), ct), r => r.Id))
            .Produces<CursorPage<LayerRecoveryView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceListLayerRecoveries")
            .WithSummary("What each occurrence recovers from each excess of loss layer, with its ultimate net loss and basis (REI-005, REI-006, REI-010), oldest first")
            .WithDescription("By treaty (and version) and occurrence (EVENT:code for the claims sharing an event, CLAIM:number for a claim with none), as a cursor page. "
                + "Recalculated when a claim's payment, event code, or salvage and subrogation change; overRecovered shows what a recalculation left identified beyond what is recoverable.")
            .RequirePermission(ReinsurancePermissions.RecoveryRead);

        reinsurance.MapGet("/treaties/{treatyCode}/layers", async (string treatyCode, int? treatyVersion, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetTreatyLayers(treatyCode, treatyVersion), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<LayerCapacityView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceGetTreatyLayers")
            .WithSummary("A treaty version's layers and the capacity each has left after recoveries and reinstatements (REI-009, REI-008); the version in force today when none is given")
            .WithDescription("Each layer's terms, with its reinstatement terms (REI-008), its capacity over the treaty period (the limit per occurrence once and again for each "
                + "reinstatement, at most the annual aggregate limit; null when nothing limits it), what remains of it, the cover reinstated so far, and the reinstatement "
                + "premium due on its recoveries.")
            .RequirePermission(ReinsurancePermissions.RecoveryRead);

        // REI-011, REI-012, REI-016, REI-023 (OQ-231 slice 4): technical accounts per treaty, participant and period, closed by a second person into notes.
        reinsurance.MapGet("/technical-accounts", async (string? treatyCode, string? reinsurer, TechnicalAccountStatus? status, string? periodCode, string? cursor,
                int? limit, IDispatcher d, CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListTechnicalAccounts(treatyCode, reinsurer, status, periodCode, after, size), ct), a => a.Id))
            .Produces<CursorPage<TechnicalAccountView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceListTechnicalAccounts")
            .WithSummary("Technical accounts by treaty, participant, status and period, oldest first, as a cursor page (REI-016); lines are on the account")
            .RequirePermission(ReinsurancePermissions.AccountRead);

        reinsurance.MapGet("/technical-accounts/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetTechnicalAccount(id), ct)).ToHttp(Results.Ok))
            .Produces<TechnicalAccountView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceGetTechnicalAccount")
            .WithSummary("A technical account with its lines, totals by kind, balance and note (REI-016, REI-023)")
            .RequirePermission(ReinsurancePermissions.AccountRead);

        reinsurance.MapPost("/technical-accounts", async (CloseTechnicalAccount r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(view => Results.Created($"/api/v1/reinsurance/technical-accounts/{view.Id}", view)))
            .Produces<TechnicalAccountView>(StatusCodes.Status201Created)
            .WithName("ReinsuranceCloseTechnicalAccount")
            .WithSummary("Request the close of a treaty's account with a participant for an ended period (yyyy-MM, yyyy-Qn, yyyy-Hn or yyyy), for a second person to decide")
            .WithDescription("The account holds every open line of the treaty, participant and currency dated on or before the period's end; periods close in order, one "
                + "waiting at a time. Nothing is noted or posted until a second person approves it.")
            .RequirePermission(ReinsurancePermissions.AccountCreate)
            .RequireIdempotencyKey();

        reinsurance.MapPost("/technical-accounts/{id:guid}/decide", async (Guid id, DecideTechnicalAccountRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new DecideTechnicalAccount(id, r.Approve), ct)).ToHttp(Results.Ok))
            .Produces<TechnicalAccountView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("ReinsuranceDecideTechnicalAccount")
            .WithSummary("A second person approves or rejects a waiting close (issuing the debit or credit note, posted to Finance) or reversal (SRS-002, REI-023)")
            .WithDescription("Approving a close issues a debit note when the participant owes the tenant (balance below 0), otherwise a credit note, numbered without "
                + "gaps per note type and year. Approving a reversal issues a note of the other kind and frees the lines for a new account. The requester can't decide.")
            .RequirePermission(ReinsurancePermissions.AccountApprove);

        reinsurance.MapPost("/technical-accounts/{id:guid}/reverse", async (Guid id, ReverseTechnicalAccountRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ReverseTechnicalAccount(id, r.Reason), ct)).ToHttp(Results.Ok))
            .Produces<TechnicalAccountView>(StatusCodes.Status200OK)
            .TakesIfMatch()
            .WithName("ReinsuranceReverseTechnicalAccount")
            .WithSummary("Request a closed account's reversal, with a reason, for a second person to approve (FIN-003); a closed account is never changed")
            .RequirePermission(ReinsurancePermissions.AccountCreate);

        reinsurance.MapGet("/technical-account-lines", async (string? treatyCode, string? reinsurer, bool? openOnly, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListTechnicalAccountLines(treatyCode, reinsurer, openOnly ?? false, after, size), ct), l => l.Id))
            .Produces<CursorPage<AccountLineView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceListTechnicalAccountLines")
            .WithSummary("Technical account lines by treaty and participant, open ones only when asked, oldest first (REI-016)")
            .WithDescription("Each line is a participant's part of one source, signed from the participant's side: above 0 is due to the reinsurer, below 0 due from it.")
            .RequirePermission(ReinsurancePermissions.AccountRead);

        reinsurance.MapGet("/treaties/{treatyCode}/subject-premium", async (string treatyCode, int? treatyVersion, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetSubjectPremium(treatyCode, treatyVersion), ct)).ToHttp(Results.Ok))
            .Produces<SubjectPremiumView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceGetSubjectPremium")
            .WithSummary("An excess of loss treaty version's subject premium (gross net premium income): written, less returns and inuring reinsurance (REI-012)")
            .RequirePermission(ReinsurancePermissions.AccountRead);

        reinsurance.MapGet("/treaties/{treatyCode}/layer-premiums", async (string treatyCode, int? treatyVersion, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetLayerPremiums(treatyCode, treatyVersion), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<LayerPremiumView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceGetLayerPremiums")
            .WithSummary("Each layer's minimum and deposit premium, its instalments due against charged, and its adjustment (REI-011, REI-012)")
            .RequirePermission(ReinsurancePermissions.AccountRead);

        reinsurance.MapPost("/treaties/{treatyCode}/deposit-premium", async (string treatyCode, TreatyVersionRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ChargeDepositPremium(treatyCode, r.TreatyVersion), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<AccountLineView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceChargeDepositPremium")
            .WithSummary("Charge each layer's deposit instalments due by today, not yet charged, to the participants' accounts by their shares (REI-011)")
            .RequirePermission(ReinsurancePermissions.AccountCreate)
            .RequireIdempotencyKey();

        reinsurance.MapPost("/treaties/{treatyCode}/adjustment-premium", async (string treatyCode, TreatyVersionRequest r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AdjustLayerPremium(treatyCode, r.TreatyVersion), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<AccountLineView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceAdjustLayerPremium")
            .WithSummary("After the treaty period, adjust each layer's premium to its rate on subject premium, at least its minimum, less what was charged (REI-012)")
            .WithDescription("Charged (above 0) or credited (below 0) to each participant by its share; a later adjustment charges only the difference.")
            .RequirePermission(ReinsurancePermissions.AccountCreate)
            .RequireIdempotencyKey();

        reinsurance.MapPost("/bordereaux", async (PrepareBordereau r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(view => Results.Created($"/api/v1/reinsurance/bordereaux/{view.Id}", view)))
            .Produces<BordereauView>(StatusCodes.Status201Created)
            .WithName("ReinsurancePrepareBordereau")
            .WithSummary("Prepare a treaty's bordereau for a period from its layout; one per treaty and period")
            .RequirePermission(ReinsurancePermissions.BordereauCreate);

        reinsurance.MapGet("/bordereaux", async (string? treatyCode, string? periodCode, BordereauStatus? status, string? cursor, int? limit, IDispatcher d,
                CancellationToken ct) =>
                await Page(cursor, limit, (after, size) => d.Query(new ListBordereaux(treatyCode, periodCode, status, after, size), ct), b => b.Id))
            .Produces<CursorPage<BordereauView>>(StatusCodes.Status200OK)
            .WithName("ReinsuranceListBordereaux")
            .WithSummary("Bordereaux by treaty, period and status, oldest first (BR-047)")
            .RequirePermission(ReinsurancePermissions.BordereauRead);

        reinsurance.MapGet("/bordereaux/{id:guid}/content", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetBordereau(id), ct)).ToHttp(b => Results.File(System.Text.Encoding.UTF8.GetBytes(b.Content), "text/csv", b.FileName)))
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .WithName("ReinsuranceGetBordereauContent")
            .WithSummary("The bordereau as a CSV file, named bordereau-{treaty}-{period}.csv (BR-047)")
            .RequirePermission(ReinsurancePermissions.BordereauRead);

        reinsurance.MapGet("/bordereaux/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetBordereau(id), ct)).ToHttp(Results.Ok))
            .Produces<BordereauView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceGetBordereau")
            .WithSummary("A bordereau and its rows")
            .RequirePermission(ReinsurancePermissions.BordereauRead);

        reinsurance.MapPost("/bordereaux/{id:guid}/send", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SendBordereau(id), ct)).ToHttp(Results.Ok))
            .Produces<BordereauView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceSendBordereau")
            .WithSummary("Send a prepared bordereau to the reinsurer through the adapter")
            .RequirePermission(ReinsurancePermissions.BordereauUpdate);

        reinsurance.MapPost("/bordereaux/{id:guid}/agree", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AgreeBordereau(id), ct)).ToHttp(Results.Ok))
            .Produces<BordereauView>(StatusCodes.Status200OK)
            .WithName("ReinsuranceAgreeBordereau")
            .WithSummary("Record that the reinsurer agreed a sent bordereau")
            .RequirePermission(ReinsurancePermissions.BordereauUpdate);
    }

    /// <summary>A cursor page of a list query (GAP-032).</summary>
    private static async Task<IResult> Page<T>(string? cursor, int? limit, Func<Guid?, int, Task<BuildingBlocks.Domain.Result<IReadOnlyList<T>>>> query, Func<T, Guid> id)
    {
        if (!Cursor.TryDecode(cursor, out var after))
        {
            return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
        }

        var size = Cursor.ClampLimit(limit);
        return (await query(after, size)).ToHttp(items => Results.Ok(new CursorPage<T>(items, items.Count == size ? Cursor.Encode(id(items[^1])) : null)));
    }
}
