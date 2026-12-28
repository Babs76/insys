/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : StaticData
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
using Insys.BuildingBlocks.Api.StaticData;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.StaticData.Api.StaticData;
using Insys.StaticData.Application.Changes;
using Insys.StaticData.Contracts;
using Insys.StaticData.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.StaticData.Api;

public sealed record Tier2MakerCheckerRequest(bool Tier2MakerChecker);

/// <param name="StaleDraftDiscardDays">DE-016, OQ-204: the number of days, at least 1, after which a draft left untouched may be discarded by others.</param>
public sealed record StaleDraftDiscardDaysRequest(int StaleDraftDiscardDays);

/// <summary>
/// The Static Data module: its own reference data (sdm, refdata and ops schemas) and the governance of every static
/// data change in the platform. Approve and reject are decided in Workflow (ADR-009), which maps them on the same paths
/// as each table's lifecycle actions.
/// </summary>
public sealed class StaticDataModule : IModule
{
    public string Name => "StaticData";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => StaticDataModuleFunctions.All;

    /// <summary>A platform module: open to the operator tenant (ADR-024).</summary>
    public bool HoldsBusinessData => false;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddStaticDataInfrastructure();
        // ADR-026: a static data change approval is decided only by a holder of the table's approve function, on every route.
        services.AddSingleton<Workflow.Contracts.IApprovalFunctionSource, StaticDataApprovalFunctions>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        StaticDataStaticDataEndpoints.MapStaticData(api);
        const string tag = "StaticData governance";

        var governance = api.MapGroup("").WithMetadata(new StaticDataEndpointMetadata());

        var changes = governance.MapGroup("/static-data/change-requests").WithTags(tag);
        changes.MapGet("/", async (string? status, string? entityCode, string? cursor, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
            {
                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListChangeRequests(status, entityCode, afterId, pageSize), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<ChangeRequestView>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<ChangeRequestView>>(StatusCodes.Status200OK)
            .WithName("ListChangeRequests")
            .WithSummary("List static data change requests")
            .RequirePermission(StaticDataGovernancePermissions.ChangeRequestRead);

        changes.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetChangeRequest(id), ct)).ToHttp(Results.Ok))
            .Produces<ChangeRequestView>(StatusCodes.Status200OK)
            .WithName("GetChangeRequest")
            .WithSummary("Get a static data change request")
            .WithDescription("versionNumber and entityRoute lead to the version the change creates or changes, draft, submitted or in force: "
                + "GET /api/v1/{entityRoute}/{record.code}/versions lists it (BR-015). The table list shows only the records in force (SDM-008).")
            .RequirePermission(StaticDataGovernancePermissions.ChangeRequestRead);

        var settings = governance.MapGroup("/static-data/settings").WithTags(tag);
        settings.MapGet("/", async (IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetGovernanceSettings(), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                }))
            .Produces<GovernanceSettingsView>(StatusCodes.Status200OK)
            .WithName("GetGovernanceSettings")
            .WithSummary("Get the tenant's static data governance settings")
            .WithDescription("Tier 1 maker-checker is always on; Tier 2 is on unless the tenant switches it off (SDM-003). The response carries an ETag "
                + "header: the settings' rowVersion in double quotes, for example ETag: \"3\" (\"0\" until the settings are first changed). Send it as "
                + "If-Match to change them (BR-014).")
            .RequirePermission(StaticDataGovernancePermissions.SettingRead);

        settings.MapPut("/tier2-maker-checker", async (Tier2MakerCheckerRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var expected = Concurrency.ExpectedVersion(http.Request);
                if (expected.IsFailure)
                {
                    return Problems.For(expected.Error);
                }

                return (await dispatcher.Send(new ChangeTier2MakerChecker(request.Tier2MakerChecker, expected.Value), ct)).ToHttp(version =>
                {
                    Concurrency.SetETag(http, version);
                    return Results.NoContent();
                });
            })
            .Produces(StatusCodes.Status204NoContent)
            .RequireIfMatch()
            .WithName("ChangeTier2MakerChecker")
            .WithSummary("Switch Tier 2 maker-checker on or off for the tenant")
            .WithDescription("Audited. If-Match is the ETag from GET: the settings' rowVersion in double quotes, for example If-Match: \"3\"; it is \"0\" "
                + "until the settings are first changed. Missing gives 428; stale gives 412. The response's ETag is the new rowVersion (BR-014).")
            .RequirePermission(StaticDataGovernancePermissions.SettingUpdate);

        // DE-016, OQ-204: the days after which anyone holding a table's maintain function may discard someone else's untouched draft.
        settings.MapPut("/stale-draft-discard-days", async (StaleDraftDiscardDaysRequest request, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var expected = Concurrency.ExpectedVersion(http.Request);
                if (expected.IsFailure)
                {
                    return Problems.For(expected.Error);
                }

                return (await dispatcher.Send(new ChangeStaleDraftDiscardDays(request.StaleDraftDiscardDays, expected.Value), ct)).ToHttp(version =>
                {
                    Concurrency.SetETag(http, version);
                    return Results.NoContent();
                });
            })
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireIfMatch()
            .WithName("ChangeStaleDraftDiscardDays")
            .WithSummary("Set the days after which anyone maintaining a static data table may discard someone else's untouched draft")
            .WithDescription("DE-016, OQ-204: staleDraftDiscardDays, at least 1 (422 VALIDATION_FAILED below), 7 until changed. It takes effect at once, opens no "
                + "approval and is audited (ChangeStaleDraftDiscardDays, with before and after). The platform operator's setting applies to the global tables. "
                + "If-Match is the ETag from GET: the settings' rowVersion in double quotes, \"0\" until the settings are first changed. Missing gives 428; "
                + "stale gives 412. The response's ETag is the new rowVersion (BR-014).")
            .RequirePermission(StaticDataGovernancePermissions.SettingUpdate);

        governance.MapGroup("/static-data/imports").WithTags(tag).MapGet("/", async ([System.ComponentModel.Description("COMMITTED (the lines were saved as drafts), REJECTED or DISCARDED (never submitted, then discarded as a whole, OQ-203); every import when omitted")] string? status,
                string? cursor, int? limit, IDispatcher dispatcher, IEnumerable<ModuleStaticDataTables> modules, CancellationToken ct) =>
            {
                Domain.Changes.ImportStatus? only = null;
                if (status is { Length: > 0 })
                {
                    if (!Enum.TryParse<Domain.Changes.ImportStatus>(status, ignoreCase: true, out var parsed) || int.TryParse(status, out _))
                    {
                        return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "status is COMMITTED, REJECTED or DISCARDED.", StatusCodes.Status422UnprocessableEntity);
                    }

                    only = parsed;
                }

                if (!Cursor.TryDecode(cursor, out var afterId))
                {
                    return Problems.For(BuildingBlocks.Domain.ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var pageSize = Cursor.ClampLimit(limit);
                return (await dispatcher.Query(new ListImportBatches(afterId, pageSize, only), ct))
                    .ToHttp(items => Results.Ok(new CursorPage<ImportBatchView>(items.Select(b => b with { EntityRoute = ImportRoutes.Of(modules, b.EntityCode, b.Global) }).ToList(),
                        items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null)));
            })
            .Produces<CursorPage<ImportBatchView>>(StatusCodes.Status200OK)
            .WithName("ListImportBatches")
            .WithSummary("List static data import batches and their rejected lines (SDM-012)")
            .WithDescription("Filter by status (DE-017): COMMITTED for the imports whose lines were saved as drafts, REJECTED for those refused, DISCARDED for those discarded before they were submitted (OQ-203: …/imports/{batchId}/discard). Each import's "
                + "id is its batchId, the {batchId} of its table's …/imports/{batchId} routes.")
            .RequirePermission(StaticDataGovernancePermissions.ChangeRequestRead);

        // AIA-086, OQ-180: a tenant's SETUP change set, and abandoning one approved that can't finish applying.
        var sets = governance.MapGroup("/static-data/setup-sets").WithTags(tag);
        sets.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Query(new GetSetupChangeSet(id), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                }))
            .Produces<SetupChangeSetView>(StatusCodes.Status200OK).ReturnsETag()
            .WithName("GetSetupChangeSet")
            .WithSummary("A SETUP change set (AIA-086): its batches in order, which are in force, its approval, and any abandonment (OQ-180)")
            .RequirePermission(StaticDataGovernancePermissions.ChangeRequestRead);
        MapAbandon(sets, "/{id:guid}/abandon", "RequestSetupAbandon",
            "Ask to abandon an approved SETUP change set that can't finish applying, with a reason (OQ-180). Needs If-Match; a different person approves or declines it",
            (id, body, expected) => new RequestSetupAbandon(id, body?.Reason ?? "", expected));
        MapAbandon(sets, "/{id:guid}/abandon/approve", "ApproveSetupAbandon",
            "Approve abandoning it: the batches in force stay, the rest are discarded, and the setup is a draft again. Never by whoever asked. Needs If-Match",
            (id, _, expected) => new ApproveSetupAbandon(id, expected));
        MapAbandon(sets, "/{id:guid}/abandon/decline", "DeclineSetupAbandon",
            "Decline abandoning it: the set carries on applying. Never by whoever asked. Needs If-Match",
            (id, _, expected) => new DeclineSetupAbandon(id, expected));
    }

    private static void MapAbandon(RouteGroupBuilder sets, string route, string name, string summary, Func<Guid, SetupAbandonBody?, long, ICommand<SetupChangeSetView>> command) =>
        sets.MapPost(route, async (Guid id, SetupAbandonBody? body, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var expected = Concurrency.ExpectedVersion(http.Request);
                return expected.IsFailure ? Problems.For(expected.Error) : (await dispatcher.Send(command(id, body, expected.Value), ct)).ToHttp(view =>
                {
                    Concurrency.SetETag(http, view.RowVersion);
                    return Results.Ok(view);
                });
            })
            .Produces<SetupChangeSetView>(StatusCodes.Status200OK).ReturnsETag().RequireIfMatch()
            .WithName(name).WithSummary(summary)
            .WithDescription("Function STATIC_DATA_SETUP_ABANDON (privileged, in no role template). 403 MAKER_CHECKER_SAME_PERSON when whoever asked approves or declines; "
                + "409 SETUP_TENANT_LIVE once the tenant is live; 409 INVALID_STATE_TRANSITION unless the set is approved and still applying. Every step is audited. "
                + "Once abandoned, the tenant can't go live until a new set is applied in full.")
            .RequirePermission(StaticDataGovernancePermissions.SetupAbandon);
}

/// <param name="Reason">Why the set can't finish applying; required to ask.</param>
public sealed record SetupAbandonBody(string? Reason);

/// <summary>
/// The function deciding a static data change approval needs (ADR-026, SRS-002): the approve function of the table the
/// change is for, as the table's own approve and reject route requires (FunctionChecks). It is found from the change
/// request when the approval is decided, so an approval raised before this check is held to it too.
/// </summary>
/// <summary>DE-017: an import batch's table route, from the registered tables, as a change request's entityRoute.</summary>
internal static class ImportRoutes
{
    public static string? Of(IEnumerable<ModuleStaticDataTables> modules, string entityCode, bool? global)
    {
        var table = modules.SelectMany(m => m.Descriptors).FirstOrDefault(d => d.EntityCode == entityCode);
        var isGlobal = table is null ? null : global ?? (table.AllowsGlobalRows && !table.AllowsTenantRows ? true : table.AllowsTenantRows && !table.AllowsGlobalRows ? false : null);
        return table is null || isGlobal is null ? null : $"{table.ModuleRoute}/static/{table.EntityRoute}{(isGlobal.Value ? "/global" : "")}";
    }
}

internal sealed class StaticDataApprovalFunctions(IStaticDataChangeLookup lookup, IEnumerable<ModuleStaticDataTables> modules)
    : Workflow.Contracts.IApprovalFunctionSource
{
    public bool Covers(string businessRefType) => businessRefType is StaticDataApprovals.BusinessRefType or SetupChangeSets.BusinessRefType;

    public async Task<string?> FunctionFor(Guid tenantId, string businessRefType, Guid businessRefId, CancellationToken cancellationToken) =>
        (await FunctionsFor(tenantId, businessRefType, businessRefId, cancellationToken))?.FirstOrDefault();

    /// <summary>
    /// A change: its table's approve function. A SETUP change set (AIA-086): the approve function of every table it loads, each of them, as approving each
    /// batch alone would need; null when the set or a table isn't found, so the approval is refused.
    /// </summary>
    public async Task<IReadOnlyList<string>?> FunctionsFor(Guid tenantId, string businessRefType, Guid businessRefId, CancellationToken cancellationToken)
    {
        var entities = businessRefType == SetupChangeSets.BusinessRefType
            ? await lookup.SetupEntityCodes(tenantId, businessRefId, cancellationToken)
            : await lookup.EntityCode(tenantId, businessRefId, cancellationToken) is { } one ? [one] : [];
        var descriptors = modules.SelectMany(m => m.Descriptors).ToList();
        var functions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var entity in entities)
        {
            if (descriptors.FirstOrDefault(d => d.EntityCode == entity) is not { } descriptor)
            {
                return null;
            }

            functions.Add(StaticDataFunctions.Approve(descriptor));
        }

        return functions.Count == 0 ? null : [.. functions];
    }
}
