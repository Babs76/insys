/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Api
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
using System.Text;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Localisation;
using Insys.BuildingBlocks.Domain;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.BuildingBlocks.Api.StaticData;

/// <summary>Permission codes for static data, in the iam.ref_permission_catalogue format (resource.operation).</summary>
public static class StaticDataPermissions
{
    public const string Read = "static_data.read";
    public const string Create = "static_data.create";
    public const string Update = "static_data.update";
    public const string Approve = "static_data.approve";
}

/// <summary>A bulk load of drafts (SDM-012).</summary>
public sealed record StaticDataImport<TInput>(string FileRef, IReadOnlyList<TInput> Lines);

/// <param name="BatchId">The import (BR-016): its lines are read, submitted as one change and activated together under /imports/{batchId}.</param>
public sealed record StaticDataImportResult(int Imported, Guid BatchId);

/// <summary>
/// DE-015: a version of a static data table that is not in force: a draft, one submitted and waiting for its approval, or one
/// approved and waiting to be activated. Its record is GET …/{code}/versions (this versionNumber among them), and its
/// lifecycle actions are under …/{code}/versions/{versionNumber}.
/// </summary>
/// <param name="MakerId">Who created the draft (the maker), or null when the row was not made by a user (a seed).</param>
/// <param name="ChangeRequestId">The change request once submitted (GET /api/v1/static-data/change-requests/{id}), else null.</param>
/// <param name="ImportBatchId">The import the draft is a line of (BR-016), submitted and activated with it under …/imports/{batchId}, else null.</param>
/// <param name="EditedAt">When its maker last edited the draft, else null (DE-016, OQ-204).</param>
/// <param name="DiscardableByOthersFrom">
/// DE-016, OQ-204: for a draft that may be discarded, when anyone holding the table's maintain function may discard it with a reason: the
/// tenant's staleDraftDiscardDays (GET /api/v1/static-data/settings) after the later of createdAt and editedAt. Null for any other version.
/// </param>
public sealed record StaticVersionNotInForce(Guid Id, string Code, int VersionNumber, string Status, Guid? MakerId, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    Guid? ChangeRequestId, Guid? ImportBatchId, DateTimeOffset CreatedAt, long RowVersion, DateTimeOffset? EditedAt, DateTimeOffset? DiscardableByOthersFrom)
{
    public static StaticVersionNotInForce Of(StaticRecord r) => new(r.Id, r.Code, r.Version, r.RecordStatus, Guid.TryParse(r.CreatedBy, out var maker) ? maker : null,
        r.EffectiveFrom, r.EffectiveTo, r.ChangeRequestId, r.ImportBatchId, r.CreatedAt, r.RowVersion, r.EditedAt, r.DiscardableByOthersFrom);
}

/// <summary>
/// DE-016, OQ-204: why a draft is discarded. Optional for its maker; required, at most 500 characters, to discard someone else's draft
/// left untouched for the tenant's number of days.
/// </summary>
public sealed record StaticDraftDiscard(string? Reason);

/// <summary>An import submitted as one change (BR-016): its change request, and the hash of its lines its approval is bound to.</summary>
public sealed record StaticDataImportSubmissionResult(Guid BatchId, Guid ChangeRequestId, int Lines, string Hash);

/// <summary>
/// The generated endpoints for one static data table, under /api/v1/{module}/static/{entity}. The version segment is
/// named versionNumber because {version} is the API version in /api/v{version}:
/// tenant rows on the module's connection, and global rows under /global for platform administrators only (scopes G
/// and GT). Approve and reject are mapped once, by the Workflow module (ADR-009).
/// </summary>
public static class StaticDataEndpoints
{
    private const string Actions = "regex(^(submit|activate|deprecate|retire)$)";

    /// <param name="readOnly">The table is an aggregate's state (for example product versions): only the read endpoints are mapped.</param>
    public static void MapStaticEntity<TDbContext, TEntity, TInput>(this IEndpointRouteBuilder api, StaticDataDescriptor descriptor, string tag, bool readOnly = false)
        where TDbContext : ModuleDbContext
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput
    {
        StateEnums.Register(descriptor);
        StaticDataFunctions.Declare(descriptor);
        var group = api.MapGroup($"/{descriptor.ModuleRoute}/static/{descriptor.EntityRoute}").WithTags(tag)
            .WithMetadata(new StaticDataEndpointMetadata(), new ETagResponseMetadata()); // BR-041: a version read or change gives its rowVersion as the ETag

        // ADR-026: reads are the catalogue module's view function, every other operation its maintain function.
        ((IEndpointConventionBuilder)group).Finally(endpoint =>
        {
            var read = endpoint.Metadata.OfType<HttpMethodMetadata>().LastOrDefault()?.HttpMethods.All(m => m is "GET" or "HEAD") == true;
            endpoint.Metadata.Add(new Functions.RequiredFunctionMetadata(read ? StaticDataFunctions.View(descriptor) : StaticDataFunctions.Maintain(descriptor)));
        });
        Functions.FunctionConventions.Attach(group);
        var name = descriptor.EntityName;

        group.MapGet("/", async (DateOnly? asAt, string? cursor, int? limit, StaticDataService<TDbContext> service, IBusinessDate businessDate, HttpContext http,
                CancellationToken ct) =>
            {
                var pageSize = Cursor.ClampLimit(limit);
                if (!TryDecodeCode(cursor, out var afterCode))
                {
                    return Problems.For(ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                }

                var items = await service.ListInForce<TEntity>(descriptor, asAt ?? businessDate.Today, afterCode, pageSize, ct);
                return Results.Ok(new CursorPage<TEntity>(StaticLabels.Localise(items, Chain(http)), items.Count == pageSize ? EncodeCode(items[^1].Code) : null));
            })
            .Produces<CursorPage<TEntity>>(StatusCodes.Status200OK)
            .WithName($"List{Pascal(descriptor)}")
            .WithSummary($"List {name} in force")
            .WithDescription($"{name} records in force on asAt (default today), tenant rows over global baselines (SDM-008, SDM-015).{NamesATenant(descriptor)}")
            .RequirePermission(StaticDataPermissions.Read);

        // ADR-025: "today" is the tenant's business date, the day new versions start on.
        group.MapGet("/{code}", async (string code, DateOnly? asAt, StaticDataService<TDbContext> service, IBusinessDate businessDate, HttpContext http,
                CancellationToken ct) =>
            {
                var entity = await service.GetInForce<TEntity>(descriptor, code, asAt ?? businessDate.Today, ct);
                if (entity is null)
                {
                    return Problems.For(ErrorCodes.NotFound, $"No {name} with this code is in force on that date.", StatusCodes.Status404NotFound);
                }

                return Ok(http, entity);
            })
            .Produces<TEntity>(StatusCodes.Status200OK)
            .WithName($"Get{Pascal(descriptor)}")
            .WithSummary($"Get the {name} version in force")
            .RequirePermission(StaticDataPermissions.Read);

        MapScope<TDbContext, TEntity, TInput>(group, descriptor, global: false, name, readOnly);
        if (descriptor.AllowsGlobalRows)
        {
            MapScope<TDbContext, TEntity, TInput>(group.MapGroup("/global"), descriptor, global: true, name, readOnly);
        }
    }

    private static void MapScope<TDbContext, TEntity, TInput>(RouteGroupBuilder scope, StaticDataDescriptor d, bool global, string entityName, bool readOnly)
        where TDbContext : ModuleDbContext
        where TEntity : StaticRecord<TInput>, new()
        where TInput : StaticRecordInput
    {
        {
            var suffix = global ? "Global" : "";
            var owner = global ? "global (platform administrators)" : "tenant";

            scope.MapGet("/{code}/versions", async (string code, StaticDataService<TDbContext> service, HttpContext http, CancellationToken ct) =>
                    Results.Ok(StaticLabels.Localise(await service.Versions<TEntity>(d, code, global, ct), Chain(http))))
                .Produces<IReadOnlyList<TEntity>>(StatusCodes.Status200OK)
                .WithName($"List{Pascal(d)}Versions{suffix}")
                .WithSummary($"List every {owner} version of a {entityName} code")
                .WithDescription("Each version carries its rowVersion and no ETag header of its own. To change a version (submit, withdraw, approve, "
                    + "retire), send If-Match with its rowVersion in double quotes, for example If-Match: \"3\" for rowVersion 3: the same entity tag every "
                    + "OFTSure UIP ETag header uses (BR-014).")
                .Secure(global, StaticDataPermissions.Read);

            // DE-015: the versions the list in force leaves out, for their maker and for whoever decides or activates them.
            scope.MapGet("/pending", async ([System.ComponentModel.Description("DRAFT, SUBMITTED (waiting for approval: PENDING_APPROVAL, or VALIDATED and SUBMITTED for a configuration table) or APPROVED (waiting to be activated); all three when omitted. Also, never by default (DE-018, DE-048): RETIRED, or for a configuration table WITHDRAWN")]
                    string? status, string? cursor, int? limit, StaticDataService<TDbContext> service, CancellationToken ct) =>
                {
                    if (!Cursor.TryDecode(cursor, out var afterId))
                    {
                        return Problems.For(ErrorCodes.ValidationFailed, "The cursor is not valid.", StatusCodes.Status422UnprocessableEntity);
                    }

                    string[]? statuses = status switch
                    {
                        null or "" => [d.Lifecycle.Draft, .. d.Lifecycle.Submitted, d.Lifecycle.Approved],
                        PendingStatuses.Draft => [d.Lifecycle.Draft],
                        PendingStatuses.Submitted => d.Lifecycle.Submitted,
                        PendingStatuses.Approved => [d.Lifecycle.Approved],
                        PendingStatuses.Retired => [d.Lifecycle.Retired],
                        PendingStatuses.Withdrawn when !d.Lifecycle.IsInForce(d.Lifecycle.Deprecated) => [d.Lifecycle.Deprecated],
                        _ => null,
                    };
                    if (statuses is null)
                    {
                        return Problems.For(ErrorCodes.ValidationFailed, d.Lifecycle.IsInForce(d.Lifecycle.Deprecated)
                            ? "status is DRAFT, SUBMITTED, APPROVED or RETIRED." : "status is DRAFT, SUBMITTED, APPROVED, WITHDRAWN or RETIRED.", StatusCodes.Status422UnprocessableEntity);
                    }

                    var pageSize = Cursor.ClampLimit(limit);
                    var items = (await service.NotInForce<TEntity>(d, statuses, global, afterId, pageSize, ct)).Select(StaticVersionNotInForce.Of).ToList();
                    return Results.Ok(new CursorPage<StaticVersionNotInForce>(items, items.Count == pageSize ? Cursor.Encode(items[^1].Id) : null));
                })
                .Produces<CursorPage<StaticVersionNotInForce>>(StatusCodes.Status200OK)
                .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
                .WithName($"List{Pascal(d)}Pending{suffix}")
                .WithSummary($"List the {owner} {entityName} versions not in force: drafts, versions waiting for approval and approved versions waiting to be activated")
                .WithDescription("DE-015: each version's code, versionNumber, status, maker, effectiveFrom and change request, oldest first. A maker finds their draft "
                    + "here (edit, submit or discard it), and an approved version waiting for activate. The table's list (GET …/) shows only the versions in force. "
                    + "DE-018, DE-048: status=RETIRED lists the retired versions, and for a configuration table status=WITHDRAWN the withdrawn ones; neither is in the default.")
                .Secure(global, StaticDataPermissions.Read);

            if (readOnly || (global ? !d.AllowsGlobalRows : !d.AllowsTenantRows))
            {
                return;
            }

            var rules = string.Join(" ", ((IEndpointRouteBuilder)scope).ServiceProvider.GetServices<IStaticRecordValidator>().Where(v => v.Schema == d.Schema && v.Table == d.Table)
                .Select(v => v.Rules).OfType<string>());
            var withRules = rules.Length == 0 ? "" : " Rules (422 with field errors otherwise): " + rules;

            scope.MapPost("/", async (TInput input, StaticDataService<TDbContext> service, HttpContext http, CancellationToken ct) =>
                    (await service.CreateDraft<TEntity, TInput>(d, input, global, ct)).ToHttp(entity =>
                    {
                        Concurrency.SetETag(http, entity.RowVersion);
                        return Results.Created($"{http.Request.Path.Value!.TrimEnd('/')}/{entity.Code}/versions/{entity.Version}", StaticLabels.Localise(entity, Chain(http)));
                    }))
                .Produces<TEntity>(StatusCodes.Status201Created)
                .WithName($"Create{Pascal(d)}Draft{suffix}")
                .WithSummary($"Create a {owner} {entityName} draft")
                .WithDescription("Creates version 1 of a new code, or the next version of an existing one. The caller is the maker." + withRules)
                .Secure(global, StaticDataPermissions.Create)
                .RequireIdempotencyKey();

            scope.MapPut("/{code}/versions/{versionNumber:int}", async (string code, int versionNumber, TInput input, StaticDataService<TDbContext> service, HttpContext http,
                    CancellationToken ct) =>
                {
                    var expected = Concurrency.ExpectedVersion(http.Request);
                    return expected.IsFailure
                        ? Problems.For(expected.Error)
                        : (await service.EditDraft<TEntity, TInput>(d, code, versionNumber, expected.Value, input, global, ct)).ToHttp(entity => Ok(http, entity));
                })
                .Produces<TEntity>(StatusCodes.Status200OK)
                .RequireIfMatch()
                .WithName($"Edit{Pascal(d)}Draft{suffix}")
                .WithSummary($"Edit a {owner} {entityName} draft")
                .WithDescription("Only the maker edits a draft; approved versions are immutable (SDM-002)." + withRules)
                .Secure(global, StaticDataPermissions.Update);

            scope.MapPost($"/{{code}}/versions/{{versionNumber:int}}/{{action:{Actions}}}", async (string code, int versionNumber, string action,
                    StaticDataService<TDbContext> service, HttpContext http, CancellationToken ct) =>
                {
                    var expected = Concurrency.ExpectedVersion(http.Request);
                    if (expected.IsFailure)
                    {
                        return Problems.For(expected.Error);
                    }

                    var result = action switch
                    {
                        "submit" => await service.Submit<TEntity>(d, code, versionNumber, expected.Value, global, ct),
                        "activate" => await service.Activate<TEntity>(d, code, versionNumber, expected.Value, global, ct),
                        "deprecate" => await service.Deprecate<TEntity>(d, code, versionNumber, expected.Value, global, ct),
                        _ => await service.Retire<TEntity>(d, code, versionNumber, expected.Value, global, ct),
                    };
                    return result.ToHttp(entity => Ok(http, entity));
                })
                .Produces<TEntity>(StatusCodes.Status200OK)
                .RequireIfMatch()
                .WithName($"Change{Pascal(d)}Lifecycle{suffix}")
                .WithSummary($"Submit, activate, deprecate or retire a {owner} {entityName} version")
                .WithDescription("submit sends the draft for approval (approve and reject are on the same path, decided in Workflow); "
                    + "activate puts an approved version in force; deprecate stops new use; retire hides it (SDM-007).")
                .WithEventualEffects("after submit, the change request and its Workflow approval appear (GET /api/v1/static-data/change-requests, "
                    + "GET /api/v1/workflow/approvals); until then approve and reject return 404. Activation's cache refreshes follow too.")
                .Secure(global, StaticDataPermissions.Update);

            scope.MapPost("/{code}/versions/{versionNumber:int}/discard", async (string code, int versionNumber, StaticDraftDiscard? body,
                    StaticDataService<TDbContext> service, HttpContext http, CancellationToken ct) =>
                {
                    var expected = Concurrency.ExpectedVersion(http.Request);
                    return expected.IsFailure
                        ? Problems.For(expected.Error)
                        : (await service.DiscardDraft<TEntity>(d, code, versionNumber, expected.Value, body?.Reason, global, ct)).ToHttp(_ => Results.NoContent());
                })
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
                .RequireIfMatch()
                .WithName($"Discard{Pascal(d)}Draft{suffix}")
                .WithSummary($"Discard a {owner} {entityName} draft that was never submitted: your own, or someone else's left untouched for the tenant's number of days")
                .WithDescription("DE-016: the draft is deleted (only drafts may be, SDM-007) and audited with what it held; the code is free for a new draft. "
                    + "Its maker discards it at any time, with no body needed (DiscardDraft). OQ-204: anyone else holding the table's maintain function may discard it "
                    + "once it has been untouched (created or last edited) for the tenant's staleDraftDiscardDays (GET /api/v1/static-data/settings, 7 unless "
                    + "changed), 24-hour periods: the body's reason is then required, at most 500 characters (422 VALIDATION_FAILED), and the discard is audited as "
                    + "DiscardStaleDraft with the reason, the maker and the days untouched. Sooner, 409 STATIC_DRAFT_NOT_STALE with discardableFrom; the pending "
                    + "list and GET …/{code}/versions give discardableByOthersFrom. 409 INVALID_STATE_TRANSITION for any other status, for a draft a rejection "
                    + "returned (edit and submit it again) and for a line of an import (BR-016: discard the import as a whole, …/imports/{batchId}/discard, OQ-203).")
                .Secure(global, StaticDataPermissions.Update);

            scope.MapPost("/imports", async (StaticDataImport<TInput> import, StaticDataService<TDbContext> service, CancellationToken ct) =>
                    (await service.Import<TEntity, TInput>(d, import.Lines, import.FileRef, global, ct))
                    .ToHttp(imported => Results.Ok(new StaticDataImportResult(imported.Count, imported.BatchId))))
                .Produces<StaticDataImportResult>(StatusCodes.Status200OK)
                .WithName($"Import{Pascal(d)}{suffix}")
                .WithSummary($"Import {owner} {entityName} drafts, all or nothing")
                .WithDescription("Every line is validated; if any line fails, nothing is saved and each rejected line is reported (SDM-012). The drafts are the "
                    + "import's lines (BR-016): submit them as one change at /imports/{batchId}/submit, not one by one.")
                .Secure(global, StaticDataPermissions.Create)
                .RequireIdempotencyKey();

            scope.MapGet("/imports/{batchId:guid}", async (Guid batchId, StaticDataService<TDbContext> service, HttpContext http, CancellationToken ct) =>
                    (await service.ImportLines<TEntity>(batchId, global, ct)).ToHttp(lines => Results.Ok(lines.Select(l => StaticLabels.Localise(l, Chain(http))).ToList())))
                .Produces<IReadOnlyList<TEntity>>(StatusCodes.Status200OK)
                .WithName($"Get{Pascal(d)}Import{suffix}")
                .WithSummary($"Every line of a {owner} {entityName} import, in code order")
                .WithDescription("What the checker approves as one change (BR-016): each line's proposed record, its status, and its change request once submitted.")
                .Secure(global, StaticDataPermissions.Read);

            scope.MapPost("/imports/{batchId:guid}/{action:regex(^(submit|activate)$)}", async (Guid batchId, string action, StaticDataService<TDbContext> service,
                    CancellationToken ct) => action == "submit"
                    ? (await service.SubmitImport<TEntity>(d, batchId, global, ct))
                        .ToHttp(s => Results.Ok(new StaticDataImportSubmissionResult(s.BatchId, s.ChangeRequestId, s.Lines, s.Hash)))
                    : (await service.ActivateImport<TEntity>(d, batchId, global, ct)).ToHttp(count => Results.Ok(new StaticDataImportResult(count, batchId))))
                .Produces<StaticDataImportSubmissionResult>(StatusCodes.Status200OK)
                .WithName($"Change{Pascal(d)}Import{suffix}")
                .WithSummary($"Submit a {owner} {entityName} import as one change, or put an approved one in force")
                .WithDescription("submit (BR-016) returns the submission: every line must be a draft of the caller's; all go to one change request and one "
                    + "approval of the table's tier, bound to the hash of the complete import, so any change to a line needs a new approval. The import is "
                    + "approved or rejected as a whole, never partly; a rejection returns every line to draft. activate returns {imported, batchId}: once "
                    + "approved, every line is put in force together.")
                .WithEventualEffects("after submit, the change request and its Workflow approval appear; after the approval, every line reads APPROVED.")
                .Secure(global, StaticDataPermissions.Update);

            // OQ-203 (Ade, 26 November 2026): an import never submitted is discarded as a whole, under a draft's rules (OQ-204).
            scope.MapPost("/imports/{batchId:guid}/discard", async (Guid batchId, StaticDraftDiscard? body, StaticDataService<TDbContext> service, CancellationToken ct) =>
                    (await service.DiscardImport<TEntity>(d, batchId, body?.Reason, global, ct)).ToHttp(_ => Results.NoContent()))
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
                .WithName($"Discard{Pascal(d)}Import{suffix}")
                .WithSummary($"Discard a {owner} {entityName} import that was never submitted, as a whole: your own, or someone else's left untouched for the tenant's number of days")
                .WithDescription("OQ-203 (Ade, 26 November 2026), under a draft's rules (DE-016, OQ-204): never submitted means every line is still a draft with no "
                    + "change request. Every line is deleted in one transaction and audited with what it held; the import reads DISCARDED in GET "
                    + "/api/v1/static-data/imports, and the codes are free for new drafts. Its maker discards it at any time, with no body needed (DiscardImport). "
                    + "Anyone else holding the table's maintain function may discard it once no line has been touched (created or last edited) for the tenant's "
                    + "staleDraftDiscardDays, 24-hour periods: the body's reason is then required, at most 500 characters (422 VALIDATION_FAILED), the discard is "
                    + "audited as DiscardStaleImport with the reason, the maker and the days untouched, and the maker is told by an informational task. Sooner, "
                    + "409 STATIC_DRAFT_NOT_STALE with discardableFrom. 409 INVALID_STATE_TRANSITION once it was submitted, and for an import a rejection returned "
                    + "(edit its lines and submit it again). 404 for an import with no lines (unknown, rejected or already discarded).")
                .WithEventualEffects("the import reads DISCARDED in GET /api/v1/static-data/imports, and the maker's task appears, once the event is delivered.")
                .Secure(global, StaticDataPermissions.Update);
        }
    }

    /// <summary>The status filter of the versions not in force (DE-015).</summary>
    private static class PendingStatuses
    {
        public const string Draft = "DRAFT";
        public const string Submitted = "SUBMITTED";
        public const string Approved = "APPROVED";

        public const string Withdrawn = "WITHDRAWN";

        public const string Retired = "RETIRED";
    }

    private static RouteHandlerBuilder Secure(this RouteHandlerBuilder builder, bool global, string permission) =>
        global ? builder.RequirePlatformPermission(permission) : builder.RequirePermission(permission);

    private static IResult Ok(HttpContext http, StaticRecord entity)
    {
        Concurrency.SetETag(http, entity.RowVersion);
        return Results.Ok(StaticLabels.Localise(entity, Chain(http)));
    }

    /// <summary>The request's language fallback chain (docs/specs/addenda/localisation.md §2).</summary>
    private static IReadOnlyList<string> Chain(HttpContext http) =>
        http.RequestServices.GetService<RequestLanguage>()?.Chain ?? [TenantLanguages.English];

    /// <summary>Endpoint names are global, and table names repeat across modules (for example AllocationRules), so the module is part of the name.</summary>
    private static string Pascal(StaticDataDescriptor descriptor) => descriptor.OperationName;

    private static string EncodeCode(string code) => System.Buffers.Text.Base64Url.EncodeToString(Encoding.UTF8.GetBytes(code));

    private static bool TryDecodeCode(string? cursor, out string? code)
    {
        code = null;
        if (string.IsNullOrEmpty(cursor))
        {
            return true;
        }

        try
        {
            code = Encoding.UTF8.GetString(System.Buffers.Text.Base64Url.DecodeFromChars(cursor));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// BR-007: a platform row that names a tenant (its tenant field) is read only by that tenant; the operator reads them all
    /// through /global. Said on the list of every table that has such a field.
    /// </summary>
    private static string NamesATenant(StaticDataDescriptor descriptor) =>
        descriptor.Scope != StaticScope.T && descriptor.EntityType.GetProperty("Tenant") is not null
            ? " A row that names a tenant (tenant) is read only by that tenant: another tenant's row is not listed, and is 404 by code. "
              + "The platform operator reads every tenant's rows through …/global/{code}/versions (BR-007)."
            : "";
}
