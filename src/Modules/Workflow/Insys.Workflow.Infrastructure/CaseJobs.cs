/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Workflow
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
using System.Collections.Concurrent;
using Insys.BuildingBlocks.Application;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Infrastructure.Readiness;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Workflow.Application;
using Insys.Workflow.Domain.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Insys.Workflow.Infrastructure;

/// <summary>
/// The CASE_TIMELINES job (ADR-026 JOB function): tells complainants of steps past their dates (CaseUpdated, OVERDUE)
/// and disposes of closed cases past their retention unless under a legal hold (OQ-106). Per tenant that runs the
/// function, one case per transaction, as a service identity.
/// </summary>
public sealed class CaseTimelineJobs(IServiceScopeFactory scopes, ITenantDirectory tenants, IFunctionAvailability availability, IClock clock, ILogger<CaseTimelineJobs> logger)
{
    public const string Function = CaseFunctions.Timelines;

    public const string ServiceName = "case-timelines";

    public async Task<(int Overdue, int Disposed)> Run(CancellationToken cancellationToken)
    {
        var (overdue, disposed) = (0, 0);
        foreach (var tenantId in await tenants.Running(availability, Function, logger, cancellationToken))
        {
            var (o, d) = await RunForTenant(tenantId, cancellationToken);
            overdue += o;
            disposed += d;
        }

        return (overdue, disposed);
    }

    public async Task<(int Overdue, int Disposed)> RunForTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        var (overdue, disposed) = (0, 0);
        CasesDueView due;
        await using (var scope = scopes.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ExecutionScope>().InitialiseForService(tenantId, ServiceName);
            var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new CasesDue(clock.UtcNow), cancellationToken);
            if (result.IsFailure)
            {
                return (0, 0);
            }

            due = result.Value;
        }

        foreach (var id in due.Overdue)
        {
            overdue += await Send(tenantId, new MarkCaseOverdue(id), cancellationToken) ? 1 : 0;
        }

        foreach (var id in due.ForDisposal)
        {
            disposed += await Send(tenantId, new DisposeCase(id), cancellationToken) ? 1 : 0;
        }

        await ResolveClaimLines(tenantId, cancellationToken);
        return (overdue, disposed);
    }

    /// <summary>The most cases whose CLAIM links' lines one run looks up.</summary>
    public const int ClaimLineBatch = 500;

    /// <summary>The batch one run takes; <see cref="ClaimLineBatch"/> unless a test sets a smaller one to reach past it without making 500 cases.</summary>
    public int ClaimLineBatchSize { get; set; } = ClaimLineBatch;

    /// <summary>Per tenant, the last case id a run looked at, so the next run carries on after it (Ade, 20 November 2026). Held in memory: a restart starts again from the first.</summary>
    private readonly ConcurrentDictionary<Guid, Guid> _claimLineCursor = new();

    /// <summary>
    /// OQ-196 B: fills in the line of CLAIM links that have none (links added before V0148, or when the claim modules couldn't tell it), through
    /// the claim modules' public query, one case per transaction. Until then such a case counts as Health.
    /// Each run takes the next batch by case id after the previous run's last one, and starts again from the first once it reaches the end, so every
    /// blank link is reached across runs even when more than a batch can't be filled in (Ade, 20 November 2026). After the run it logs how many cases
    /// still have a blank line: the count only, no claim, case or person data. Returns the cases filled in and the count still blank.
    /// </summary>
    public async Task<(int Resolved, int StillBlank)> ResolveClaimLines(Guid tenantId, CancellationToken cancellationToken)
    {
        var batch = Math.Max(1, ClaimLineBatchSize);
        Guid? after = _claimLineCursor.TryGetValue(tenantId, out var last) ? last : null;
        IReadOnlyList<Guid> unknown;
        await using (var scope = scopes.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ExecutionScope>().InitialiseForService(tenantId, ServiceName);
            var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new CasesWithUnknownClaimLines(after, batch), cancellationToken);
            if (result.IsFailure)
            {
                return (0, -1);
            }

            unknown = result.Value;
        }

        if (unknown.Count < batch)
        {
            _claimLineCursor.TryRemove(tenantId, out _);
        }
        else
        {
            _claimLineCursor[tenantId] = unknown[^1];
        }

        var resolved = 0;
        foreach (var id in unknown)
        {
            resolved += await Send(tenantId, new ResolveCaseClaimLines(id), cancellationToken) ? 1 : 0;
        }

        var stillBlank = -1;
        await using (var scope = scopes.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ExecutionScope>().InitialiseForService(tenantId, ServiceName);
            var counted = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new CountCasesWithUnknownClaimLines(), cancellationToken);
            if (counted.IsSuccess)
            {
                stillBlank = counted.Value;
                logger.LogInformation("Case timelines: {StillBlank} cases still have a CLAIM link with no line", stillBlank);
            }
        }

        return (resolved, stillBlank);
    }

    private async Task<bool> Send(Guid tenantId, ICommand<bool> command, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ExecutionScope>().InitialiseForService(tenantId, ServiceName);
        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, cancellationToken);
        if (result.IsFailure)
        {
            logger.LogWarning("{Command} failed: {Code}", command.GetType().Name, result.Error.Code);
        }

        return result is { IsSuccess: true, Value: true };
    }
}

public sealed class CaseTimelineJobsService(CaseTimelineJobs jobs, IOptions<Persistence.WorkflowOptions> options, ILogger<CaseTimelineJobsService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.TimersEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.TimerInterval);
        do
        {
            try
            {
                await jobs.Run(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError("Case timeline jobs failed: {ExceptionType}", ex.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>
/// OQ-110 (§10): the case configuration onboarding needs, in SHARED_OPERATIONAL_SETUP: a complaint case type with a review
/// type, its ACKNOWLEDGE and RESOLVE timelines, the business calendars those timelines name, and the ombud schemes it names.
/// </summary>
internal static class CaseReadiness
{
    public const string Step = "SHARED_OPERATIONAL_SETUP";

    public static async Task<IReadOnlyList<ReadinessResult>> Check(ReadinessContext context, NpgsqlConnection connection, NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var configuration = StaticLifecycle.Configuration.InForce;
        var reference = StaticLifecycle.Reference.InForce;
        var types = await ReadinessSql.Strings(connection, transaction,
            $"SELECT case_type_code FROM workflow.cfg_case_types WHERE tenant_id = @t AND family = 'COMPLAINT' AND review_case_type_code IS NOT NULL AND {ReadinessSql.InForce} ORDER BY case_type_code",
            cancellationToken, ("t", context.TenantId), ("inForce", configuration), ("day", context.Day));

        var timelines = new List<string>();
        var calendars = new List<string>();
        var schemes = new List<string>();
        foreach (var type in types)
        {
            var steps = await ReadinessSql.Strings(connection, transaction,
                $"SELECT step FROM workflow.cfg_case_timelines WHERE tenant_id = @t AND case_type_code = @type AND {ReadinessSql.InForce}",
                cancellationToken, ("t", context.TenantId), ("type", type), ("inForce", configuration), ("day", context.Day));
            timelines.AddRange(new[] { "ACKNOWLEDGE", "RESOLVE" }.Except(steps).Select(s => $"{type}:{s}"));

            var named = await ReadinessSql.Strings(connection, transaction,
                $"SELECT DISTINCT calendar_code FROM workflow.cfg_case_timelines WHERE tenant_id = @t AND case_type_code = @type AND basis = 'BUSINESS' AND calendar_code IS NOT NULL AND {ReadinessSql.InForce}",
                cancellationToken, ("t", context.TenantId), ("type", type), ("inForce", configuration), ("day", context.Day));
            foreach (var calendar in named)
            {
                if (await ReadinessSql.Count(connection, transaction,
                        $"SELECT count(*) FROM workflow.ref_business_calendars WHERE (tenant_id = @t OR tenant_id IS NULL) AND calendar_code = @c AND {ReadinessSql.InForce}",
                        cancellationToken, ("t", context.TenantId), ("c", calendar), ("inForce", reference), ("day", context.Day)) == 0)
                {
                    calendars.Add(calendar);
                }
            }

            var ombud = await ReadinessSql.Strings(connection, transaction,
                $"SELECT DISTINCT unnest(ombud_scheme_codes) FROM workflow.cfg_case_types WHERE tenant_id = @t AND case_type_code = @type AND {ReadinessSql.InForce}",
                cancellationToken, ("t", context.TenantId), ("type", type), ("inForce", configuration), ("day", context.Day));
            foreach (var scheme in ombud)
            {
                if (await ReadinessSql.Count(connection, transaction,
                        $"SELECT count(*) FROM workflow.ref_ombud_schemes WHERE (tenant_id = @t OR tenant_id IS NULL) AND scheme_code = @s AND {ReadinessSql.InForce}",
                        cancellationToken, ("t", context.TenantId), ("s", scheme), ("inForce", reference), ("day", context.Day)) == 0)
                {
                    schemes.Add(scheme);
                }
            }
        }

        // Every case type in force names a process in force (its own tenant's definition, or a built-in one). One that does not
        // still opens its cases, without a process and with only a logged warning, so readiness says so first.
        var typeProcesses = await ReadinessSql.Strings(connection, transaction,
            $"SELECT case_type_code || ':' || process_code FROM workflow.cfg_case_types WHERE tenant_id = @t AND {ReadinessSql.InForce} ORDER BY case_type_code",
            cancellationToken, ("t", context.TenantId), ("inForce", configuration), ("day", context.Day));
        var processes = (await ReadinessSql.Strings(connection, transaction,
            $"SELECT DISTINCT process_code FROM workflow.cfg_workflow_definitions WHERE tenant_id = @t AND {ReadinessSql.InForce}",
            cancellationToken, ("t", context.TenantId), ("inForce", configuration), ("day", context.Day))).ToHashSet(StringComparer.Ordinal);
        var processless = typeProcesses.Where(n => n.Split(':', 2)[1] is var process && !processes.Contains(process) && BuiltInProcesses.Find(process, null) is null).ToList();

        // A case type's route is checked for its form only when written, so readiness says when no route in force has that code.
        var routes = await ReadinessSql.Strings(connection, transaction,
            $"SELECT DISTINCT appeal_route FROM workflow.cfg_case_types WHERE tenant_id = @t AND {ReadinessSql.InForce} ORDER BY appeal_route",
            cancellationToken, ("t", context.TenantId), ("inForce", configuration), ("day", context.Day));
        var known = (await ReadinessSql.Strings(connection, transaction,
            $"SELECT DISTINCT route_code FROM workflow.ref_appeal_routes WHERE (tenant_id = @t OR tenant_id IS NULL) AND {ReadinessSql.InForce}",
            cancellationToken, ("t", context.TenantId), ("inForce", reference), ("day", context.Day))).ToHashSet(StringComparer.Ordinal);

        return
        [
            ReadinessResult.Of(Step, "CASE_APPEAL_ROUTES", "The appeal routes the case types in force name", routes.Where(r => !known.Contains(r)).ToList()),
            ReadinessResult.Of(Step, "CASE_TYPE_PROCESS_NOT_IN_FORCE", "Every case type in force names a process in force (case type:process listed when not)",
                processless),
            ReadinessResult.Of(Step, "COMPLAINT_CASE_TYPE", "A complaint case type that names its review type (PPR 18.6)", types.Count > 0 ? [] : ["workflow.cfg_case_types"]),
            ReadinessResult.Of(Step, "COMPLAINT_TIMELINES", "ACKNOWLEDGE and RESOLVE timelines for each complaint case type",
                types.Count > 0 ? timelines.Distinct().ToList() : ["workflow.cfg_case_timelines"]),
            ReadinessResult.Of(Step, "CASE_TIMELINE_CALENDARS", "The business calendars the complaint timelines name", calendars.Distinct().ToList()),
            ReadinessResult.Of(Step, "CASE_OMBUD_SCHEMES", "The ombud schemes the complaint case types name", schemes.Distinct().ToList()),
        ];
    }
}
