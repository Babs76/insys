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
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Insys.BuildingBlocks.Application;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Localisation;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.BuildingBlocks.Domain;
using Insys.Compliance.Domain;
using Insys.Identity.Contracts;
using Insys.Tenancy.Contracts;
using Microsoft.Extensions.Options;

namespace Insys.Compliance.Application;

/// <summary>The reports framework's limits (Ade, 28 November 2026). The row cap is 10,000 (Ade, 29 November 2026, OQ-206 (c)).</summary>
public sealed class ReportOptions
{
    public int RowCap { get; set; } = 10_000;
}

/// <summary>A report as GET /reports gives it: what it is, its parameters with their defaults resolved for today, its columns and totals.</summary>
public sealed record ReportView(string Code, string Name, string Module, string Description, string? Coverage, IReadOnlyList<ReportParameterView> Parameters,
    IReadOnlyList<ReportColumnView> Columns, IReadOnlyList<ReportTotalView> Totals, bool ExportAllowed, int RowCap);

public sealed record ReportParameterView(string Name, string Label, [property: OneOf("DATE", "MONTH", "CHOICE", "TEXT")] string Kind, bool Required,
    string? Default, IReadOnlyList<string>? Values);

public sealed record ReportColumnView(string Name, string Label,
    [property: OneOf("TEXT", "CODE", "INTEGER", "DECIMAL", "MONEY", "PERCENT", "DATE", "MONTH")] string Kind, string? CurrencyColumn,
    [property: OneOf("PUBLIC", "INTERNAL", "CONFIDENTIAL", "PERSONAL")] string Classification);

public sealed record ReportTotalView(string Column, [property: OneOf("SUM", "COUNT")] string Kind);

/// <summary>A run of a report: who ran it, when, with which parameters (defaults resolved), and how many rows it found.</summary>
public sealed record ReportRunInfo(Guid Id, string ReportCode, Guid RequestedBy, DateTimeOffset RanAt, DateOnly BusinessDate, IReadOnlyDictionary<string, string> Parameters,
    long RowCount);

/// <summary>
/// One total of a run: a column's sum or count over every row of the run, per currency for money (<paramref name="Currency"/> null otherwise).
/// </summary>
public sealed record ReportTotalValue(string Column, [property: OneOf("SUM", "COUNT")] string Kind, string? Currency, decimal Value);

/// <summary>
/// A page of a run's result (GET /reports/runs/{id}): the rows from offset, at most limit, each in the order of columns; the totals are over
/// all the run's rows. masked names the columns whose values are withheld (shown as null) by data classification.
/// </summary>
public sealed record ReportResultView(ReportRunInfo Run, IReadOnlyList<ReportColumnView> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, int Offset, int Limit,
    IReadOnlyList<ReportTotalValue> Totals, IReadOnlyList<string> Masked);

public sealed record ListReports : IQuery<IReadOnlyList<ReportView>>;

/// <summary>Command RunCatalogueReport (POST /reports/{code}/runs): the parameters by name, as text; missing ones take their defaults.</summary>
public sealed record RunCatalogueReport(string ReportCode, IReadOnlyDictionary<string, string>? Parameters) : ICommand<ReportRunInfo>;

public sealed record GetReportResult(Guid RunId, int Offset, int Limit) : IQuery<ReportResultView>;

/// <summary>The caller's own runs of catalogue reports, newest first; from and to bound when they ran (from inclusive, to exclusive).</summary>
public sealed record ListMyReportRuns(string? ReportCode, DateTimeOffset? From, DateTimeOffset? To, int Limit) : IQuery<IReadOnlyList<ReportRunInfo>>;

/// <summary>
/// Command ExportReportResult: one of the caller's runs as CSV (the default), XLSX or PDF (RPT-003), while the catalogue still allows its export;
/// each download is audited, with its format.
/// </summary>
public sealed record ExportReportResult(Guid RunId, ReportExportFormat Format = ReportExportFormat.Csv) : ICommand<ReportExportFile>;

/// <summary>The reports the modules declare, by code, checked once when first used (ReportDescriptors.Check).</summary>
public sealed class ReportRegistry
{
    private readonly IReadOnlyDictionary<string, IReport> _reports;

    public ReportRegistry(IEnumerable<IReport> reports)
    {
        var all = reports.ToList();
        ReportDescriptors.Check(all.Select(r => r.Descriptor));
        _reports = all.ToDictionary(r => r.Descriptor.Code, StringComparer.Ordinal);
    }

    public IReadOnlyCollection<IReport> All => [.. _reports.Values.OrderBy(r => r.Descriptor.Code, StringComparer.Ordinal)];

    public IReport? Find(string code) => _reports.GetValueOrDefault(code);
}

/// <summary>The rules every declared report keeps, checked at startup and by a test, so a module can't declare one the contract can't carry.</summary>
public static partial class ReportDescriptors
{
    public const string Masked = "PERSONAL";
    private static readonly string[] Classes = ["PUBLIC", "INTERNAL", "CONFIDENTIAL", "PERSONAL"];

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,19}$")]
    private static partial Regex CodePattern();

    [GeneratedRegex("^[a-z][a-zA-Z0-9]{0,39}$")]
    private static partial Regex NamePattern();

    public static void Check(IEnumerable<ReportDescriptor> descriptors)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in descriptors)
        {
            void Require(bool ok, string what)
            {
                if (!ok)
                {
                    throw new InvalidOperationException($"Report {d.Code}: {what}.");
                }
            }

            Require(CodePattern().IsMatch(d.Code), "the code is 2 to 20 of A-Z, 0-9 and _, starting with a letter");
            Require(codes.Add(d.Code), "the code is declared twice");
            Require(d.Columns.Count > 0, "it has no columns");
            Require(d.Columns.Select(c => c.Name).Distinct(StringComparer.Ordinal).Count() == d.Columns.Count, "two columns share a name");
            Require(d.Parameters.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == d.Parameters.Count, "two parameters share a name");
            foreach (var p in d.Parameters)
            {
                Require(NamePattern().IsMatch(p.Name), $"parameter {p.Name} isn't a camelCase name");
                Require(p.Kind != ReportParameterKind.Choice || p.Values is { Count: > 0 }, $"choice parameter {p.Name} lists no values");
                Require(p.Default is null || ReportParameters.Resolve(p, p.Default, DateOnly.FromDateTime(DateTime.UnixEpoch)) is not null,
                    $"parameter {p.Name}'s default {p.Default} isn't one of its kind");
            }

            foreach (var c in d.Columns)
            {
                Require(NamePattern().IsMatch(c.Name), $"column {c.Name} isn't a camelCase name");
                Require(Classes.Contains(c.Classification), $"column {c.Name}'s classification {c.Classification} isn't PUBLIC, INTERNAL, CONFIDENTIAL or PERSONAL");
                Require((c.Kind == ReportColumnKind.Money) == (c.CurrencyColumn is not null), $"column {c.Name}: a money column names its currency column, and only a money column does");
                Require(c.CurrencyColumn is null || d.Columns.Any(x => x.Name == c.CurrencyColumn && x.Kind is ReportColumnKind.Code or ReportColumnKind.Text),
                    $"column {c.Name}'s currency column {c.CurrencyColumn} isn't a code column of the report");
            }

            foreach (var t in d.Totals)
            {
                var column = d.Columns.FirstOrDefault(c => c.Name == t.Column);
                Require(column is not null, $"total {t.Column} names no column");
                Require(t.Kind == ReportTotalKind.Count || column!.Kind is ReportColumnKind.Integer or ReportColumnKind.Decimal or ReportColumnKind.Money,
                    $"total {t.Column} sums a column that isn't a number or money");
            }
        }
    }

    /// <param name="name">The name to show; by default the descriptor's own (English).</param>
    public static ReportView View(ReportDescriptor d, DateOnly today, bool exportAllowed, int rowCap, string? name = null) => new(d.Code, name ?? d.Name, d.Module, d.Description, d.Coverage,
        [.. d.Parameters.Select(p => new ReportParameterView(p.Name, p.Label, p.Kind.ToString().ToUpperInvariant(), p.Required,
            p.Default is null ? null : ReportParameters.Resolve(p, p.Default, today), p.Values))],
        Columns(d), [.. d.Totals.Select(t => new ReportTotalView(t.Column, t.Kind.ToString().ToUpperInvariant()))], exportAllowed, rowCap);

    public static IReadOnlyList<ReportColumnView> Columns(ReportDescriptor d) =>
        [.. d.Columns.Select(c => new ReportColumnView(c.Name, c.Label, c.Kind.ToString().ToUpperInvariant(), c.CurrencyColumn, c.Classification))];
}

/// <summary>Parameters as text, read against their kind; dates from the tenant's business date.</summary>
public static class ReportParameters
{
    /// <summary>The value, normalised, or null when it isn't one of the parameter's kind. A date or month default may be a token (ReportParameter).</summary>
    public static string? Resolve(ReportParameter p, string value, DateOnly today)
    {
        var inv = CultureInfo.InvariantCulture;
        string Month(DateOnly d) => d.ToString("yyyy-MM", inv);
        return p.Kind switch
        {
            ReportParameterKind.Date => value switch
            {
                "today" => today.ToString("yyyy-MM-dd", inv),
                "month-start" => new DateOnly(today.Year, today.Month, 1).ToString("yyyy-MM-dd", inv),
                "year-start" => new DateOnly(today.Year, 1, 1).ToString("yyyy-MM-dd", inv),
                _ => DateOnly.TryParseExact(value, "yyyy-MM-dd", inv, DateTimeStyles.None, out var d) ? d.ToString("yyyy-MM-dd", inv) : null,
            },
            ReportParameterKind.Month => value switch
            {
                "this-month" => Month(today),
                "previous-month" => Month(today.AddMonths(-1)),
                "year-start-month" => Month(new DateOnly(today.Year, 1, 1)),
                _ => DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", inv, DateTimeStyles.None, out var m) ? Month(m) : null,
            },
            ReportParameterKind.Choice => p.Values?.Contains(value, StringComparer.Ordinal) == true ? value : null,
            ReportParameterKind.Text => value.Length is > 0 and <= 100 ? value.Trim() : null,
            _ => null,
        };
    }

    public static Result<IReadOnlyDictionary<string, string>> Read(ReportDescriptor d, IReadOnlyDictionary<string, string>? given, DateOnly today)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in (given ?? new Dictionary<string, string>()).Keys.Where(k => d.Parameters.All(p => p.Name != k)))
        {
            return Error.Validation(ComplianceErrorCodes.ReportParameterInvalid, $"Report {d.Code} takes no parameter {name}.");
        }

        foreach (var p in d.Parameters)
        {
            var raw = given?.GetValueOrDefault(p.Name) is { Length: > 0 } v ? v : p.Default;
            if (raw is null)
            {
                if (p.Required)
                {
                    return Error.Validation(ComplianceErrorCodes.ReportParameterInvalid, $"Report {d.Code} needs {p.Name}.");
                }

                continue;
            }

            if (Resolve(p, raw, today) is not { } value)
            {
                return Error.Validation(ComplianceErrorCodes.ReportParameterInvalid, p.Kind switch
                {
                    ReportParameterKind.Date => $"{p.Name} is a date, yyyy-MM-dd.",
                    ReportParameterKind.Month => $"{p.Name} is a month, yyyy-MM.",
                    ReportParameterKind.Choice => $"{p.Name} is one of {string.Join(", ", p.Values ?? [])}.",
                    _ => $"{p.Name} is text of at most 100 characters.",
                });
            }

            values[p.Name] = value;
        }

        return values;
    }
}

/// <summary>A run's stored result (reporting.report_run.result), kept with the run: the rows as run, masked, and their totals.</summary>
public sealed record StoredReportResult(string Contract, DateTimeOffset RanAt, DateOnly BusinessDate, IReadOnlyDictionary<string, string> Parameters, IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<JsonElement>> Rows, IReadOnlyList<ReportTotalValue> Totals, IReadOnlyList<string> Masked)
{
    public const string Version = "reports/1";

    public static StoredReportResult? Read(ReportRun run)
    {
        if (run.Result is null)
        {
            return null;
        }

        // jsonb keeps the result in its own spacing, so the contract is read as a property, not matched as text.
        using var document = JsonDocument.Parse(run.Result);
        return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("contract", out var contract)
               && contract.ValueKind == JsonValueKind.String && contract.GetString() == Version
            ? document.RootElement.Deserialize<StoredReportResult>(JsonSerializerOptions.Web)
            : null;
    }
}

/// <summary>What a run's rows become: masked by classification, totalled per column and currency.</summary>
public static class ReportShaping
{
    public static (IReadOnlyList<IReadOnlyList<object?>> Rows, IReadOnlyList<string> Masked) Mask(ReportDescriptor d, IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        var masked = d.Columns.Select((c, i) => (c, i)).Where(x => x.c.Classification == ReportDescriptors.Masked).Select(x => x.i).ToHashSet();
        if (masked.Count == 0)
        {
            return (rows, []);
        }

        return ([.. rows.Select(r => (IReadOnlyList<object?>)[.. r.Select((v, i) => masked.Contains(i) ? null : v)])],
            [.. masked.Order().Select(i => d.Columns[i].Name)]);
    }

    public static IReadOnlyList<ReportTotalValue> Totals(ReportDescriptor d, IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        var totals = new List<ReportTotalValue>();
        foreach (var t in d.Totals)
        {
            var i = d.Columns.ToList().FindIndex(c => c.Name == t.Column);
            var column = d.Columns[i];
            if (t.Kind == ReportTotalKind.Count)
            {
                totals.Add(new ReportTotalValue(t.Column, "COUNT", null, rows.Count(r => r[i] is not null)));
                continue;
            }

            if (column.CurrencyColumn is { } currencyColumn)
            {
                var c = d.Columns.ToList().FindIndex(x => x.Name == currencyColumn);
                foreach (var group in rows.Where(r => r[i] is not null).GroupBy(r => Convert.ToString(r[c], CultureInfo.InvariantCulture) ?? "", StringComparer.Ordinal)
                             .OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    totals.Add(new ReportTotalValue(t.Column, "SUM", group.Key, group.Sum(r => Convert.ToDecimal(r[i], CultureInfo.InvariantCulture))));
                }

                continue;
            }

            totals.Add(new ReportTotalValue(t.Column, "SUM", null, rows.Where(r => r[i] is not null).Sum(r => Convert.ToDecimal(r[i], CultureInfo.InvariantCulture))));
        }

        return totals;
    }

    /// <summary>A run's result as CSV: a header of the column labels, then each row. Text a spreadsheet would read as a formula is quoted.</summary>
    public static byte[] Csv(ReportDescriptor? d, StoredReportResult result)
    {
        var labels = result.Columns.Select(name => d?.Columns.FirstOrDefault(c => c.Name == name)?.Label ?? name);
        var csv = new StringBuilder(string.Join(",", labels.Select(Cell)) + "\r\n");
        foreach (var row in result.Rows)
        {
            csv.Append(string.Join(",", row.Select(v => v.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => "",
                JsonValueKind.Number => v.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => Cell(v.ToString()),
            }))).Append("\r\n");
        }

        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    private static string Cell(string? value) => CsvCell.Of(value); // BR-133: the shared rule
}

/// <summary>Whether the caller may run a report: the tenant's catalogue has it in force, and the caller holds one of its roles.</summary>
public sealed class ReportAccess(IComplianceCodes codes, IUserRoleQuery roles, ITenantContext tenant, IExecutionContext execution, IBusinessDate businessDate)
{
    public async Task<Result<(Guid User, ReportDefinition Entry)>> Check(string code, bool export, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var entry = await codes.Report(code, businessDate.Today, cancellationToken);
        var held = entry is null ? [] : await roles.EffectiveRoles(tenant.RequireTenantId(), user.Value, cancellationToken);
        if (entry is null || !entry.Roles.Any(held.Contains))
        {
            return Error.Forbidden(ComplianceErrorCodes.ReportNotAllowed, $"Report {code} is not in your tenant's catalogue for your roles.");
        }

        if (export && !entry.ExportAllowed)
        {
            return Error.Forbidden(ComplianceErrorCodes.ReportNotAllowed, $"Report {code} may not be exported.");
        }

        return (user.Value, entry);
    }
}

internal sealed class ListReportsHandler(ReportRegistry registry, IComplianceCodes codes, IUserRoleQuery roles, ITenantContext tenant, IExecutionContext execution,
    IBusinessDate businessDate, IOptions<ReportOptions> options, RequestLanguage language) : IQueryHandler<ListReports, IReadOnlyList<ReportView>>
{
    public async Task<Result<IReadOnlyList<ReportView>>> Handle(ListReports query, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var today = businessDate.Today;
        var held = await roles.EffectiveRoles(tenant.RequireTenantId(), user.Value, cancellationToken);
        var views = new List<ReportView>();
        foreach (var report in registry.All)
        {
            if (await codes.Report(report.Descriptor.Code, today, cancellationToken) is { } entry && entry.Roles.Any(held.Contains))
            {
                // French plan 3b: the catalogue row's name in the request's language where it has one; otherwise the report's own name, unchanged.
                var name = LanguageChain.Pick(language.Chain, l => entry.Names?.GetValueOrDefault(l))?.Text;
                views.Add(ReportDescriptors.View(report.Descriptor, today, entry.ExportAllowed, options.Value.RowCap, name));
            }
        }

        return views;
    }
}

internal sealed class RunCatalogueReportHandler(ReportRegistry registry, ReportAccess access, IComplianceRepository repository, ITenantContext tenant,
    IBusinessDate businessDate, IClock clock, IAuditTrail audit, IOptions<ReportOptions> options) : ICommandHandler<RunCatalogueReport, ReportRunInfo>
{
    public async Task<Result<ReportRunInfo>> Handle(RunCatalogueReport command, CancellationToken cancellationToken)
    {
        if (registry.Find(command.ReportCode) is not { } report)
        {
            return Error.NotFound(ErrorCodes.NotFound, $"There is no report {command.ReportCode}.");
        }

        var allowed = await access.Check(report.Descriptor.Code, false, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var today = businessDate.Today;
        var parameters = ReportParameters.Read(report.Descriptor, command.Parameters, today);
        if (parameters.IsFailure)
        {
            return parameters.Error;
        }

        var cap = options.Value.RowCap;
        var rows = (await report.Run(new ReportQuery(tenant.RequireTenantId(), today, parameters.Value, cap + 1), cancellationToken)).Rows;
        if (rows.Count > cap)
        {
            return Error.Validation(ComplianceErrorCodes.ReportTooLarge,
                $"Report {report.Descriptor.Code} would return more than {cap.ToString("N0", CultureInfo.InvariantCulture)} rows. Narrow the filters and run it again.",
                new Dictionary<string, string[]> { ["rowCap"] = [cap.ToString(CultureInfo.InvariantCulture)] });
        }

        var (shown, masked) = ReportShaping.Mask(report.Descriptor, rows);
        var totals = ReportShaping.Totals(report.Descriptor, rows);
        var ranAt = clock.UtcNow;
        var stored = new StoredReportResult(StoredReportResult.Version, ranAt, today, parameters.Value, [.. report.Descriptor.Columns.Select(c => c.Name)],
            [.. shown.Select(r => (IReadOnlyList<JsonElement>)[.. r.Select(v => JsonSerializer.SerializeToElement(v, JsonSerializerOptions.Web))])], totals, masked);
        var run = ReportRun.Completed(Guid.CreateVersion7(), report.Descriptor.Code, allowed.Value.User,
            JsonSerializer.Serialize(parameters.Value, JsonSerializerOptions.Web), JsonSerializer.Serialize(stored, JsonSerializerOptions.Web), false);
        repository.Add(run);
        audit.Record(new AuditEntry("COMPLIANCE", "RunReport", nameof(ReportRun), run.Id.ToString(),
            new Dictionary<string, string?> { ["report"] = report.Descriptor.Code, ["rows"] = rows.Count.ToString(CultureInfo.InvariantCulture) }));
        return new ReportRunInfo(run.Id, run.ReportCode, run.RequestedBy, ranAt, today, parameters.Value, rows.Count);
    }
}

internal sealed class GetReportResultHandler(ReportRegistry registry, IComplianceRepository repository, IExecutionContext execution)
    : IQueryHandler<GetReportResult, ReportResultView>
{
    public const int MaxPage = 500;

    public async Task<Result<ReportResultView>> Handle(GetReportResult query, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (query.Offset < 0 || query.Limit is < 1 or > MaxPage)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"offset is 0 or more; limit is 1 to {MaxPage}.");
        }

        // A run is its requester's: anyone else finds nothing (404), as a scoped record outside the caller's scope would.
        if (await repository.Run(query.RunId, cancellationToken) is not { } run || run.RequestedBy != user.Value || StoredReportResult.Read(run) is not { } result)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The report run was not found.");
        }

        var descriptor = registry.Find(run.ReportCode)?.Descriptor;
        IReadOnlyList<ReportColumnView> columns = descriptor is null
            ? [.. result.Columns.Select(c => new ReportColumnView(c, c, "TEXT", null, "INTERNAL"))]
            : ReportDescriptors.Columns(descriptor);
        var page = result.Rows.Skip(query.Offset).Take(query.Limit).Select(r => (IReadOnlyList<object?>)[.. r.Cast<object?>()]).ToList();
        return new ReportResultView(Info(run, result), columns, page, query.Offset, query.Limit, result.Totals, result.Masked);
    }

    public static ReportRunInfo Info(ReportRun run, StoredReportResult result) =>
        new(run.Id, run.ReportCode, run.RequestedBy, result.RanAt, result.BusinessDate, result.Parameters, result.Rows.Count);
}

internal sealed class ListMyReportRunsHandler(IComplianceRepository repository, IExecutionContext execution) : IQueryHandler<ListMyReportRuns, IReadOnlyList<ReportRunInfo>>
{
    public async Task<Result<IReadOnlyList<ReportRunInfo>>> Handle(ListMyReportRuns query, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (query.Limit is < 1 or > 200)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "limit is 1 to 200.");
        }

        var runs = await repository.RunsBy(user.Value, query.ReportCode, query.From, query.To, query.Limit, cancellationToken);
        return runs.Select(r => (r, StoredReportResult.Read(r))).Where(x => x.Item2 is not null)
            .Select(x => GetReportResultHandler.Info(x.r, x.Item2!)).ToList();
    }
}

internal sealed class ExportReportResultHandler(ReportRegistry registry, ReportAccess access, IComplianceRepository repository, IExecutionContext execution, IAuditTrail audit,
    IReportDocumentWriter writer, ITenantProfiles tenants, ITenantContext tenant, RequestLanguage language) : ICommandHandler<ExportReportResult, ReportExportFile>
{
    public async Task<Result<ReportExportFile>> Handle(ExportReportResult command, CancellationToken cancellationToken)
    {
        var user = Users.Require(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await repository.Run(command.RunId, cancellationToken) is not { } run || run.RequestedBy != user.Value || StoredReportResult.Read(run) is not { } result)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The report run was not found.");
        }

        var format = command.Format.ToString().ToUpperInvariant();
        var allowed = await access.Check(run.ReportCode, true, cancellationToken);
        if (allowed.IsFailure)
        {
            audit.Record(new AuditEntry("COMPLIANCE", "ExportReport", nameof(ReportRun), run.Id.ToString(),
                new Dictionary<string, string?> { ["report"] = run.ReportCode, ["format"] = format, ["refused"] = allowed.Error.Code }) { Outcome = AuditOutcome.Denied });
            return allowed.Error;
        }

        audit.Record(new AuditEntry("COMPLIANCE", "ExportReport", nameof(ReportRun), run.Id.ToString(),
            new Dictionary<string, string?> { ["report"] = run.ReportCode, ["format"] = format, ["rows"] = result.Rows.Count.ToString(CultureInfo.InvariantCulture) }));
        var descriptor = registry.Find(run.ReportCode)?.Descriptor;
        var name = $"{run.ReportCode}-{run.Id:N}";
        if (command.Format == ReportExportFormat.Csv)
        {
            return new ReportExportFile($"{name}.csv", "text/csv", ReportShaping.Csv(descriptor, result));
        }

        // The report's name as GET /reports gives it: the catalogue row's in the request's language where it has one (French plan 3b).
        var title = LanguageChain.Pick(language.Chain, l => allowed.Value.Entry.Names?.GetValueOrDefault(l))?.Text;
        var profile = await tenants.Get(tenant.RequireTenantId(), cancellationToken);
        var document = ReportDocument.From(descriptor, result, run.ReportCode, run.Id, title, profile?.LegalName);
        return command.Format == ReportExportFormat.Xlsx
            ? new ReportExportFile($"{name}.xlsx", ReportExportFormats.XlsxType, writer.Xlsx(document))
            : new ReportExportFile($"{name}.pdf", ReportExportFormats.PdfType, writer.Pdf(document));
    }
}
