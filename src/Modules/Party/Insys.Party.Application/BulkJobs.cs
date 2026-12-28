/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Party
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
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Insys.Party.Domain.Parties;

namespace Insys.Party.Application;

// F076 (addenda/finance-and-compliance.md §4.9, OQ-158): parties. Each row goes through RegisterParty's own validator and duplicate match.

/// <param name="Rows">The individuals, numbered in the rejected lines from 1.</param>
/// <param name="Organisations">The organisations, numbered after the individuals.</param>
/// <param name="ControlCount">The source's count of rows: a file that disagrees is rejected whole (B-013).</param>
public sealed record ImportParties(IReadOnlyList<IndividualData>? Rows, IReadOnlyList<OrganisationData>? Organisations = null, int? ControlCount = null) : ICommand<BulkJobView>;

/// <param name="Status">Only parties with this status; null for all.</param>
public sealed record RequestPartyExport([property: OneOf("ACTIVE", "DORMANT", "DECEASED")] string? Status) : ICommand<BulkJobView>;

/// <param name="Domain">Only this domain's policies; null for all.</param>
public sealed record RequestPolicyExport([property: OneOf("GENERAL", "LIFE", "HEALTH")] string? Domain) : ICommand<BulkJobView>;

public sealed record ApprovePartyExport(Guid Id) : ICommand<BulkJobView>;

/// <summary>DE-059: the approver refuses an export waiting for approval, with a reason; nothing leaves. Audited.</summary>
public sealed record RefusePartyExport(Guid Id, string Reason) : ICommand<BulkJobView>;

/// <summary>DE-059: who asked for an export withdraws it while it waits for approval; nothing leaves. Audited.</summary>
public sealed record CancelPartyExport(Guid Id) : ICommand<BulkJobView>;

public sealed class RefusePartyExportValidator : AbstractValidator<RefusePartyExport>
{
    public RefusePartyExportValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(500);
}

/// <summary>The approved export as CSV: IDs, numbers, names and status; no identifier numbers. Audited with its filter and row count.</summary>
public sealed record DownloadPartyExport(Guid Id) : ICommand<string>;

public sealed record GetBulkJob(Guid Id) : IQuery<BulkJobView>;

/// <param name="JobType">Only this type: PARTY_IMPORT or PARTY_EXPORT.</param>
/// <param name="Direction">Only imports or exports: IMPORT or EXPORT.</param>
/// <param name="From">Created on or after this UTC date.</param>
/// <param name="To">Created on or before this UTC date.</param>
/// <param name="BeforeId">The last job of the page before: lists run newest first.</param>
public sealed record ListBulkJobs(string? JobType, string? Direction, string? Status, DateOnly? From, DateOnly? To, Guid? BeforeId, int Limit) : IQuery<IReadOnlyList<BulkJobSummary>>;

/// <summary>BR-122: what a list row shows; the rejected lines and the export's filter stay on the job itself.</summary>
public sealed record BulkJobSummary(Guid Id, [property: OneOf(BulkJob.Import, BulkJob.Export, BulkJob.PolicyExport)] string JobType, [property: OneOf("IMPORT", "EXPORT")] string Direction, [property: OneOf(BulkJobStatus.Done, BulkJobStatus.Rejected, BulkJobStatus.ToApprove, BulkJobStatus.Approved, BulkJobStatus.Refused, BulkJobStatus.Cancelled)] string Status,
    int TotalCount, int AcceptedCount, Guid RunBy, DateTimeOffset CreatedAt)
{
    public string JobTypeLabel => BulkJob.Label(JobType);
}

public sealed record RejectedLine(int Line, string Reason);

/// <param name="RunBy">Who ran the import or asked for the export: they cancel an export waiting for approval, and someone else approves or refuses it (DE-059).</param>
/// <param name="RefusedBy">Who refused the export (REFUSED), or null.</param>
/// <param name="RefusalReason">Why the export was refused, in the approver's words, or null.</param>
public sealed record BulkJobView(Guid Id, [property: OneOf(BulkJob.Import, BulkJob.Export, BulkJob.PolicyExport)] string JobType, [property: OneOf(BulkJobStatus.Done, BulkJobStatus.Rejected, BulkJobStatus.ToApprove, BulkJobStatus.Approved, BulkJobStatus.Refused, BulkJobStatus.Cancelled)] string Status, string? Filter, int TotalCount, int AcceptedCount,
    IReadOnlyList<RejectedLine> RejectedLines, long RowVersion, Guid? RunBy = null, [property: BuildingBlocks.Contracts.AlwaysPresent] Guid? RefusedBy = null,
    [property: BuildingBlocks.Contracts.AlwaysPresent] string? RefusalReason = null)
{
    public string JobTypeLabel => BulkJob.Label(JobType);

    public static BulkJobView From(BulkJob j) => new(j.Id, j.JobType, j.Status, j.Filter, j.TotalCount, j.AcceptedCount,
        j.RejectedLines is { } lines ? JsonSerializer.Deserialize<List<RejectedLine>>(lines, JsonSerializerOptions.Web) ?? [] : [], j.RowVersion, j.RunBy, j.RefusedBy,
        j.RefusalReason);
}

public sealed record PartyExportRow(Guid Id, string PartyNumber, string DisplayName, string Status);

public interface IBulkJobs
{
    Task<BulkJob?> Get(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<PartyExportRow>> ExportRows(string? status, CancellationToken cancellationToken);

    Task<IReadOnlyList<BulkJobSummary>> List(ListBulkJobs query, CancellationToken cancellationToken);

    void Add(BulkJob job);
}

public sealed class ImportPartiesValidator : AbstractValidator<ImportParties>
{
    public const int MaxRows = 5000;

    public ImportPartiesValidator() => RuleFor(c => c).Must(c => (c.Rows?.Count ?? 0) + (c.Organisations?.Count ?? 0) is > 0 and <= MaxRows).WithMessage($"An import has from 1 to {MaxRows} rows.");
}

internal sealed class BulkJobHandlers(IEnumerable<BuildingBlocks.Application.Context.IPolicyExportRows> policySources, BuildingBlocks.Application.Context.ITenantContext tenant, IBulkJobs jobs, IPartyRepository parties, IValidator<RegisterParty> rowValidator, IExecutionContext execution, IClock clock, IAuditTrail audit) :
    ICommandHandler<ImportParties, BulkJobView>,
    ICommandHandler<RequestPartyExport, BulkJobView>,
    ICommandHandler<RequestPolicyExport, BulkJobView>,
    ICommandHandler<ApprovePartyExport, BulkJobView>,
    ICommandHandler<RefusePartyExport, BulkJobView>,
    ICommandHandler<CancelPartyExport, BulkJobView>,
    ICommandHandler<DownloadPartyExport, string>,
    IQueryHandler<GetBulkJob, BulkJobView>,
    IQueryHandler<ListBulkJobs, IReadOnlyList<BulkJobSummary>>
{
    private static Error NotFound => Error.NotFound(ErrorCodes.NotFound, "The job was not found.");

    public async Task<Result<BulkJobView>> Handle(ImportParties command, CancellationToken cancellationToken)
    {
        var user = Parties.User(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var (people, organisations) = (command.Rows ?? [], command.Organisations ?? []);
        var total = people.Count + organisations.Count;
        var rejected = new List<RejectedLine>();
        if (command.ControlCount is { } control && control != total)
        {
            rejected.Add(new RejectedLine(0, $"The file has {total} rows; its control count says {control}."));
        }

        var seen = new HashSet<(string, string, DateOnly)>();
        for (var i = 0; i < people.Count; i++)
        {
            var row = people[i];
            var valid = await rowValidator.ValidateAsync(new RegisterParty(row, null), cancellationToken);
            if (!valid.IsValid)
            {
                rejected.Add(new RejectedLine(i + 1, string.Join("; ", valid.Errors.Select(e => e.ErrorMessage))));
            }
            else if (!seen.Add((row.FirstNames, row.Surname, row.BirthDate)))
            {
                rejected.Add(new RejectedLine(i + 1, "The same person appears earlier in the file."));
            }
            else if ((await parties.Candidates(row, cancellationToken)).Count > 0)
            {
                rejected.Add(new RejectedLine(i + 1, "An existing party matches this person."));
            }
        }

        var seenOrganisations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < organisations.Count; i++)
        {
            var row = organisations[i];
            var line = people.Count + i + 1;
            var valid = await rowValidator.ValidateAsync(new RegisterParty(null, row), cancellationToken);
            if (!valid.IsValid)
            {
                rejected.Add(new RejectedLine(line, string.Join("; ", valid.Errors.Select(e => e.ErrorMessage))));
            }
            else if (!seenOrganisations.Add(row.RegistrationNumber ?? row.LegalName))
            {
                rejected.Add(new RejectedLine(line, "The same organisation appears earlier in the file."));
            }
            else if (await parties.OrganisationExists(row.LegalName, row.RegistrationNumber, cancellationToken))
            {
                rejected.Add(new RejectedLine(line, "An existing party matches this organisation."));
            }
        }

        // All or nothing: one bad line changes nothing, and every bad line is named. No line's content is logged or audited.
        if (rejected.Count == 0)
        {
            foreach (var row in people)
            {
                parties.Add(Domain.Parties.Party.RegisterIndividual(Guid.CreateVersion7(), row, clock.UtcNow));
            }

            foreach (var row in organisations)
            {
                parties.Add(Domain.Parties.Party.RegisterOrganisation(Guid.CreateVersion7(), row, clock.UtcNow));
            }
        }

        var job = BulkJob.Imported(Guid.CreateVersion7(), total, rejected.Count == 0 ? null : JsonSerializer.Serialize(rejected, JsonSerializerOptions.Web), rejected.Count, user.Value);
        jobs.Add(job);
        audit.Record(new AuditEntry("PARTY", "ImportParties", nameof(BulkJob), job.Id.ToString(), new Dictionary<string, string?>
        {
            ["rows"] = total.ToString(CultureInfo.InvariantCulture), ["rejected"] = rejected.Count.ToString(CultureInfo.InvariantCulture),
        }));
        return BulkJobView.From(job);
    }

    public async Task<Result<BulkJobView>> Handle(RequestPartyExport command, CancellationToken cancellationToken)
    {
        var user = Parties.User(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var job = BulkJob.ExportRequested(Guid.CreateVersion7(), command.Status, (await jobs.ExportRows(command.Status, cancellationToken)).Count, user.Value);
        jobs.Add(job);
        audit.Record(new AuditEntry("PARTY", "RequestPartyExport", nameof(BulkJob), job.Id.ToString(), new Dictionary<string, string?> { ["filter"] = command.Status }));
        return BulkJobView.From(job);
    }

    public async Task<Result<BulkJobView>> Handle(RequestPolicyExport command, CancellationToken cancellationToken)
    {
        var user = Parties.User(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        var job = BulkJob.PolicyExportRequested(Guid.CreateVersion7(), command.Domain, (await PolicyRows(command.Domain, cancellationToken)).Count, user.Value);
        jobs.Add(job);
        audit.Record(new AuditEntry("PARTY", "RequestPolicyExport", nameof(BulkJob), job.Id.ToString(), new Dictionary<string, string?> { ["filter"] = command.Domain }));
        return BulkJobView.From(job);
    }

    private async Task<List<BuildingBlocks.Application.Context.PolicyExportRow>> PolicyRows(string? domain, CancellationToken cancellationToken)
    {
        var rows = new List<BuildingBlocks.Application.Context.PolicyExportRow>();
        foreach (var source in policySources.Where(s => domain is null || s.Domain == domain).OrderBy(s => s.Domain, StringComparer.Ordinal))
        {
            // F103 (scope batch 3): only the policies and memberships the caller's scope allows, filtered in each module's query: the requester's
            // when it is requested (the count), the reader's when it is downloaded (the rows).
            rows.AddRange(await source.All(tenant.RequireTenantId(), execution.CurrentScope, cancellationToken));
        }

        return rows;
    }

    public async Task<Result<BulkJobView>> Handle(ApprovePartyExport command, CancellationToken cancellationToken)
    {
        var user = Parties.User(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await jobs.Get(command.Id, cancellationToken) is not { } job)
        {
            return NotFound;
        }

        var approved = job.ApproveExport(user.Value);
        if (approved.IsFailure)
        {
            return approved.Error;
        }

        audit.Record(new AuditEntry("PARTY", "ApprovePartyExport", nameof(BulkJob), job.Id.ToString()));
        return BulkJobView.From(job);
    }

    public async Task<Result<BulkJobView>> Handle(RefusePartyExport command, CancellationToken cancellationToken)
    {
        var user = Parties.User(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await jobs.Get(command.Id, cancellationToken) is not { } job)
        {
            return NotFound;
        }

        var refused = job.RefuseExport(user.Value, command.Reason);
        if (refused.IsFailure)
        {
            return refused.Error;
        }

        audit.Record(new AuditEntry("PARTY", "RefusePartyExport", nameof(BulkJob), job.Id.ToString(),
            new Dictionary<string, string?> { ["reason"] = job.RefusalReason }));
        return BulkJobView.From(job);
    }

    public async Task<Result<BulkJobView>> Handle(CancelPartyExport command, CancellationToken cancellationToken)
    {
        var user = Parties.User(execution);
        if (user.IsFailure)
        {
            return user.Error;
        }

        if (await jobs.Get(command.Id, cancellationToken) is not { } job)
        {
            return NotFound;
        }

        var cancelled = job.CancelExport(user.Value);
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        audit.Record(new AuditEntry("PARTY", "CancelPartyExport", nameof(BulkJob), job.Id.ToString()));
        return BulkJobView.From(job);
    }

    public async Task<Result<string>> Handle(DownloadPartyExport command, CancellationToken cancellationToken)
    {
        if (await jobs.Get(command.Id, cancellationToken) is not { JobType: BulkJob.Export or BulkJob.PolicyExport } job)
        {
            return NotFound;
        }

        if (job.Status != BulkJobStatus.Approved)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "A second person approves the export before it leaves.");
        }

        if (job.JobType == BulkJob.PolicyExport)
        {
            var policies = await PolicyRows(job.Filter, cancellationToken);
            audit.Record(new AuditEntry("PARTY", "DownloadPolicyExport", nameof(BulkJob), job.Id.ToString(), new Dictionary<string, string?>
            {
                ["filter"] = job.Filter, ["rows"] = policies.Count.ToString(CultureInfo.InvariantCulture),
            }));
            var lines = new StringBuilder("domain,policy_number,product_code,policyholder_party_id,status,start_date,end_date,currency\n");
            foreach (var row in policies)
            {
                lines.Append(CsvCell.Row(row.Domain, row.PolicyNumber, row.ProductCode, row.PolicyholderPartyId.ToString(), row.Status.ToString(),
                    row.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), row.EndDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), row.Currency)).Append('\n');
            }

            return lines.ToString();
        }

        var rows = await jobs.ExportRows(job.Filter, cancellationToken);
        audit.Record(new AuditEntry("PARTY", "DownloadPartyExport", nameof(BulkJob), job.Id.ToString(), new Dictionary<string, string?>
        {
            ["filter"] = job.Filter, ["rows"] = rows.Count.ToString(CultureInfo.InvariantCulture),
        }));
        var csv = new StringBuilder("id,party_number,display_name,status\n");
        foreach (var row in rows)
        {
            csv.Append(CsvCell.Row(row.Id.ToString(), row.PartyNumber, row.DisplayName, row.Status.ToString())).Append('\n'); // BR-133: a name can't run as a formula
        }

        return csv.ToString();
    }

    public async Task<Result<BulkJobView>> Handle(GetBulkJob query, CancellationToken cancellationToken) =>
        await jobs.Get(query.Id, cancellationToken) is { } job ? BulkJobView.From(job) : NotFound;

    public async Task<Result<IReadOnlyList<BulkJobSummary>>> Handle(ListBulkJobs query, CancellationToken cancellationToken) =>
        Result.Success(await jobs.List(query, cancellationToken));
}
