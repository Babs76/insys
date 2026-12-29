/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Compliance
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
using Insys.Compliance.Api.StaticData;
using Insys.Compliance.Application;
using Insys.Compliance.Contracts;
using Insys.Compliance.Domain;
using Insys.Compliance.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Compliance.Api;

public sealed record ReturnReasonRequest(string? Reason);

/// <summary>A report run's parameters by name, as text (dates yyyy-MM-dd, months yyyy-MM); missing ones take their defaults.</summary>
public sealed record ReportRunRequest(IReadOnlyDictionary<string, string>? Parameters);

/// <summary>
/// The Compliance and Reporting module (§24): regulatory returns prepared from the ledger and the projections, reviewed,
/// approved by a compliance officer and submitted through the regulator adapter; and operational reports under the
/// catalogue's access rules.
/// </summary>
public sealed class ComplianceModule : IModule
{
    public string Name => "Compliance";

    public IReadOnlyList<BuildingBlocks.Api.Functions.FunctionDeclaration> Functions => ComplianceFunctions.All;

    public void Register(IServiceCollection services, IConfiguration configuration) => services.AddComplianceInfrastructure();

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        ComplianceStaticDataEndpoints.MapStaticData(api);
        var compliance = api.MapGroup("/compliance").WithTags(Name);

        // The reports framework (Ade, 28 November 2026): one contract for every report the modules declare, so the front end builds one screen.
        var reports = api.MapGroup("/reports").WithTags("Reports");
        reports.MapGet("", async (IDispatcher d, CancellationToken ct) => (await d.Query(new ListReports(), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<ReportView>>(StatusCodes.Status200OK)
            .WithName("ReportsList")
            .WithSummary("The reports you may run: each with its parameters (defaults resolved from the business date), columns, totals and whether it may be exported")
            .WithDescription("A report is listed when your tenant's report catalogue has it in force and you hold one of its roles. Money is totalled per currency; "
                + "a PERSONAL column's values are masked (OQ-206). Branch and product scope (F103) applies to every run.")
            .RequirePermission(CompliancePermissions.ReportRead);

        reports.MapPost("/{code}/runs", async (string code, ReportRunRequest? r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RunCatalogueReport(code, r?.Parameters), ct)).ToHttp(view => Results.Created($"/api/v1/reports/runs/{view.Id}", view)))
            .Produces<ReportRunInfo>(StatusCodes.Status201Created)
            .RequireIdempotencyKey()
            .WithName("ReportsRun")
            .WithSummary("Run a report now, with its parameters by name (missing ones take their defaults); read its rows with GET /reports/runs/{id}")
            .WithDescription("Synchronous, up to the row cap: a run that would return more rows is refused with REPORT_TOO_LARGE (422; details.rowCap) and nothing is kept. "
                + "REPORT_PARAMETER_INVALID (422) names a missing, unknown or malformed parameter; REPORT_NOT_ALLOWED (403) when the catalogue doesn't give the report to your roles. Each run is audited.")
            .RequirePermission(CompliancePermissions.ReportCreate);

        reports.MapGet("/runs", async (string? reportCode, DateTimeOffset? from, DateTimeOffset? to, int? limit, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new ListMyReportRuns(reportCode, from, to, limit ?? 50), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<ReportRunInfo>>(StatusCodes.Status200OK)
            .WithName("ReportsListRuns")
            .WithSummary("Your past report runs, newest first: by report and by when they ran (from inclusive, to exclusive); limit 1 to 200, default 50")
            .RequirePermission(CompliancePermissions.ReportRead);

        reports.MapGet("/runs/{id:guid}", async (Guid id, int? offset, int? limit, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new GetReportResult(id, offset ?? 0, limit ?? 100), ct)).ToHttp(Results.Ok))
            .Produces<ReportResultView>(StatusCodes.Status200OK)
            .WithName("ReportsGetRun")
            .WithSummary("A run's rows from offset (default 0), at most limit (1 to 500, default 100), with the totals over all its rows")
            .WithDescription("A run is read only by who ran it; anyone else gets 404. Each row's values are in the order of columns; masked columns' values are null.")
            .RequirePermission(CompliancePermissions.ReportRead);

        reports.MapGet("/runs/{id:guid}/export", async (Guid id,
                IDispatcher d, CancellationToken ct,
                [System.ComponentModel.Description("Csv (the default), Xlsx or Pdf (RPT-003)")] ReportExportFormat format = ReportExportFormat.Csv) =>
                (await d.Send(new ExportReportResult(id, format), ct)).ToHttp(file => Results.File(file.Content, file.ContentType, file.FileName)))
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                // The CSV stays a string, as before; XLSX and PDF are files beside it (RPT-003).
                if (operation.Responses?.GetValueOrDefault("200") is Microsoft.OpenApi.OpenApiResponse { Content: { } content })
                {
                    foreach (var type in new[] { ReportExportFormats.XlsxType, ReportExportFormats.PdfType })
                    {
                        content[type] = new Microsoft.OpenApi.OpenApiMediaType
                        {
                            Schema = new Microsoft.OpenApi.OpenApiSchema { Type = Microsoft.OpenApi.JsonSchemaType.String, Format = "binary" },
                        };
                    }
                }

                return Task.CompletedTask;
            })
            .WithName("ReportsExport")
            .WithSummary("One of your runs as CSV (the default), XLSX or PDF, while the catalogue allows the report's export; each download is audited")
            .WithDescription("Every row of the run, masked as the run was, and nothing the run doesn't return. CSV: a header of the column labels, then each row. "
                + "XLSX: one sheet with the report's name, tenant, run and parameters, a header row, typed cells (dates as dates, amounts as numbers beside their "
                + "currency column) and the run's totals, per currency for money. PDF: the same as a table on A4, landscape when the columns need it, with "
                + "page numbers. REPORT_NOT_ALLOWED (403) when the catalogue doesn't allow its export; an unknown format is 400.")
            .RequirePermission(CompliancePermissions.ReportExport);

        compliance.MapPost("/returns", async (PrepareReturn r, IDispatcher d, HttpContext http, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(view => Tagged(http, view, Results.Created($"/api/v1/compliance/returns/{view.Id}", view))))
            .Produces<ReturnView>(StatusCodes.Status201Created)
            .ReturnsETag()
            .RequireIdempotencyKey()
            .WithName("CompliancePrepareReturn")
            .WithSummary("Prepare a regulatory return for the period it ends with, from its definition's field mapping; one per code and period")
            .RequirePermission(CompliancePermissions.ReturnCreate);

        compliance.MapGet("/returns", async (string? periodCode, ReturnStatus? status, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new ListReturns(periodCode, status), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<ReturnView>>(StatusCodes.Status200OK)
            .WithName("ComplianceListReturns")
            .WithSummary("Regulatory returns, by period or status")
            .WithDescription("Each row's rowVersion is the version a return action's If-Match takes, quoted (\"3\"), as the return's own read gives it in its ETag (BR-089).")
            .RequirePermission(CompliancePermissions.ReturnRead);

        compliance.MapGet("/returns/summary", async (string fromPeriod, string toPeriod, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new ReturnsSummaryQuery(fromPeriod, toPeriod), ct)).ToHttp(Results.Ok))
            .Produces<BuildingBlocks.Application.DashboardSummary>(StatusCodes.Status200OK)
            .WithName("ComplianceReturnsSummary")
            .WithSummary("Dashboard figures (GAP-046): returns by status, awaiting action, and overdue, for the periods fromPeriod to toPeriod (yyyy-MM)")
            .WithDescription("RETURNS_OVERDUE counts returns not yet submitted past their definition's submissionDays after the period end. A definition without "
                + "submissionDays has no deadline: its returns are never overdue, and its code is listed in by as NO_DEADLINE:<code> (OQ-083).")
            .RequirePermission(CompliancePermissions.ReturnRead);

        compliance.MapGet("/returns/{id:guid}", async (Guid id, IDispatcher d, HttpContext http, CancellationToken ct) =>
                (await d.Query(new GetReturn(id), ct)).ToHttp(view => Tagged(http, view, Results.Ok(view))))
            .Produces<ReturnView>(StatusCodes.Status200OK)
            .ReturnsETag()
            .WithName("ComplianceGetReturn")
            .WithSummary("A regulatory return and its values")
            .RequirePermission(CompliancePermissions.ReturnRead);

        Action(compliance, "review", ReturnAction.Review, "Review a prepared return; the reviewer is not its preparer", CompliancePermissions.ReturnUpdate);
        Action(compliance, "approve", ReturnAction.Approve, "Approve a reviewed return, as a compliance officer other than its preparer and reviewer",
            CompliancePermissions.ReturnApprove);
        Action(compliance, "submit", ReturnAction.Submit, "Submit an approved return to its regulator through the adapter", CompliancePermissions.ReturnUpdate);
        Action(compliance, "accept", ReturnAction.Accept, "Record that the regulator accepted a submitted return", CompliancePermissions.ReturnUpdate);
        Action(compliance, "reject", ReturnAction.Reject, "Record that the regulator rejected a submitted return, with its reason", CompliancePermissions.ReturnUpdate);
        Action(compliance, "correct", ReturnAction.Correct, "Correct a rejected return: its values are calculated again and it returns to Prepared",
            CompliancePermissions.ReturnUpdate);

        compliance.MapPost("/report-runs", async (RunReport r, IDispatcher d, CancellationToken ct) =>
                (await d.Send(r, ct)).ToHttp(view => Results.Created($"/api/v1/compliance/report-runs/{view.Id}", view)))
            .Produces<ReportRunView>(StatusCodes.Status201Created)
            .RequireIdempotencyKey()
            .WithName("ComplianceRunReport")
            .WithSummary("Run a report in the catalogue, if your roles allow it; export only where the catalogue allows")
            .RequirePermission(CompliancePermissions.ReportCreate);

        compliance.MapGet("/report-runs", async (string? reportCode, DateTimeOffset? from, DateTimeOffset? to, int? limit, IDispatcher d, CancellationToken ct) =>
                (await d.Query(new ListReportRuns(reportCode, from, to, limit ?? 50), ct)).ToHttp(Results.Ok))
            .Produces<IReadOnlyList<ReportRunSummary>>(StatusCodes.Status200OK)
            .WithName("ComplianceListReportRuns")
            .WithSummary("Report runs, newest first: by report and by when they ran (from inclusive, to exclusive); limit 1 to 200, default 50")
            .RequirePermission(CompliancePermissions.ReportRead);

        compliance.MapGet("/report-runs/{id:guid}/export", async (Guid id, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new DownloadReportExport(id), ct)).ToHttp(file => Results.File(file.Content, file.ContentType, file.FileName)))
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .WithName("ComplianceDownloadReportExport")
            .WithSummary("The CSV file of a run made with export (one line per metric), while the catalogue lets your roles export the report")
            .WithDescription("REPORT_NOT_EXPORTED (409) for a run made without export; REPORT_NOT_ALLOWED (403) when the catalogue no longer allows you. Each download is audited.")
            .RequirePermission(CompliancePermissions.ReportRead);

        compliance.MapGet("/report-runs/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Query(new GetReportRun(id), ct)).ToHttp(Results.Ok))
            .Produces<ReportRunView>(StatusCodes.Status200OK)
            .WithName("ComplianceGetReportRun")
            .WithSummary("A report run and its result")
            .RequirePermission(CompliancePermissions.ReportRead);
    }

    /// <summary>A return action with the ETag the caller read (If-Match, DBA-011); the response carries the new one (GAP-048).</summary>
    private static void Action(RouteGroupBuilder group, string route, ReturnAction action, string summary, string permission) =>
        group.MapPost($"/returns/{{id:guid}}/{route}", async (Guid id, ReturnReasonRequest? r, IDispatcher d, HttpContext http, CancellationToken ct) =>
            {
                var expected = Concurrency.ExpectedVersion(http.Request);
                if (expected.IsFailure)
                {
                    return Problems.For(expected.Error);
                }

                return (await d.Send(new ChangeReturn(id, action, r?.Reason, expected.Value), ct)).ToHttp(view => Tagged(http, view, Results.Ok(view)));
            })
            .Produces<ReturnView>(StatusCodes.Status200OK)
            .ReturnsETag()
            .RequireIfMatch()
            .WithName($"Compliance{action}Return")
            .WithSummary(summary)
            .RequirePermission(permission);

    private static IResult Tagged(HttpContext http, ReturnView view, IResult result)
    {
        Concurrency.SetETag(http, view.RowVersion);
        return result;
    }
}
