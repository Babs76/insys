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
using Insys.BuildingBlocks.Application;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.Sales.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Insys.Sales.Infrastructure;

public sealed class SalesCampaignJobOptions
{
    public bool Enabled { get; set; } = true;

    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Members a transaction sends to.</summary>
    public int BatchSize { get; set; } = 200;
}

/// <summary>
/// The SALES_CAMPAIGN_JOBS job (ADR-026 JOB function; SAL-010, SAL-012): per tenant that runs it, each launched campaign that sends today is sent to its members not
/// yet sent to today, a batch per transaction, and a birthday greeting whose period is over is completed. Run again the same day, it sends only to members it hasn't
/// sent to (a member who joins the segment later that day included). As a service identity.
/// </summary>
public sealed class SalesCampaignJobs(IServiceScopeFactory scopes, ITenantDirectory tenants, IFunctionAvailability availability, IOptions<SalesCampaignJobOptions> options,
    ILogger<SalesCampaignJobs> logger)
{
    public const string Function = "SALES_CAMPAIGN_JOBS";

    public const string ServiceName = "sales-campaigns";

    /// <summary>The notifications asked of Communications, across tenants.</summary>
    public async Task<int> Run(CancellationToken cancellationToken)
    {
        var requested = 0;
        foreach (var tenantId in await tenants.Running(availability, Function, logger, cancellationToken))
        {
            requested += await RunForTenant(tenantId, cancellationToken);
        }

        return requested;
    }

    public async Task<int> RunForTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> launched;
        await using (var scope = scopes.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ExecutionScope>().InitialiseForService(tenantId, ServiceName);
            launched = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new LaunchedCampaigns(), cancellationToken) is { IsSuccess: true } r ? r.Value : [];
        }

        var requested = 0;
        foreach (var campaignId in launched)
        {
            Guid? after = null;
            while (true)
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ExecutionScope>().InitialiseForService(tenantId, ServiceName);
                var batch = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new SendCampaign(campaignId, after, options.Value.BatchSize), cancellationToken);
                if (batch.IsFailure)
                {
                    logger.LogError("Campaign {CampaignId} could not be sent for tenant {TenantId}: {Code}", campaignId, tenantId, batch.Error.Code);
                    break;
                }

                requested += batch.Value.Requested;
                if (batch.Value.DayDone || batch.Value.LastPartyId is null)
                {
                    break;
                }

                after = batch.Value.LastPartyId;
            }
        }

        return requested;
    }
}

public sealed class SalesCampaignJobsService(SalesCampaignJobs jobs, IOptions<SalesCampaignJobOptions> options, ILogger<SalesCampaignJobsService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.Interval);
        do
        {
            try
            {
                await jobs.Run(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError("Sales campaign jobs failed: {ExceptionType}", ex.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
