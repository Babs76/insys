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
using Insys.BuildingBlocks.Infrastructure;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.General.Contracts;
using Insys.Life.Contracts;
using Insys.Sales.Application;
using Insys.Sales.Infrastructure.Persistence;
using Insys.Sales.Infrastructure.StaticData;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Sales.Infrastructure;

public static class SalesInfrastructure
{
    public static IServiceCollection AddSalesInfrastructure(this IServiceCollection services)
    {
        // ADR-026 §2: this module's event consumers run under its JOB function.
        BuildingBlocks.Application.Context.JobFunctions.ForConsumers(SalesDbContext.SchemaName, "SALES_EVENT_PROCESSING");
        const string schema = SalesDbContext.SchemaName;
        services.AddModuleDbContext<SalesDbContext>(schema, "Sales");
        services.AddStaticData<SalesDbContext>(schema, SalesStaticData.Descriptors);
        services.AddModuleHandlers<SalesDbContext>(typeof(CreateOpportunity).Assembly);
        services.AddDomainEventMapper<SalesEventMapper>(schema);
        services.AddScoped<ISalesRepository, SalesRepository>();
        services.AddScoped<ISalesCodes, SalesCodes>();
        services.AddScoped<SalesChecks>();
        services.AddScoped<ISalesTenders, SalesTenders>();
        services.AddScoped<ISalesTargets, SalesTargets>();
        services.AddScoped<ISalesProduction, SalesProduction>();
        services.AddScoped<TargetChecks>();
        services.AddScoped<TargetActuals>();
        // Reports batch 1 (Ade, 29 December 2026), run by the reports framework in Compliance.
        services.AddScoped<BuildingBlocks.Contracts.Reports.IReport, Persistence.SalesPipelineReport>();
        services.AddScoped<BuildingBlocks.Contracts.Reports.IReport, Persistence.SalesConversionReport>();
        // A-001 note (b): a linked quote, proposal or renewal became a policy (SAL-002); a renewal due enters the pipeline (SAL-005).
        services.AddIntegrationEventHandler<GeneralPolicyIssued, SalesPipelineEvents, SalesDbContext>(schema, "GeneralPolicyIssued");
        services.AddIntegrationEventHandler<LifePolicyIssued, SalesPipelineEvents, SalesDbContext>(schema, "LifePolicyIssued");
        services.AddIntegrationEventHandler<GeneralRenewalOpened, SalesPipelineEvents, SalesDbContext>(schema, "GeneralRenewalOpened");
        services.AddIntegrationEventHandler<GeneralRenewalRenewed, SalesPipelineEvents, SalesDbContext>(schema, "GeneralRenewalRenewed");
        // SAL-007: actual production for targets, from policy events into Sales' own read model (RPT-002).
        services.AddIntegrationEventHandler<GeneralPolicyIssued, SalesProductionEvents, SalesDbContext>(schema, "GeneralPolicyIssued");
        services.AddIntegrationEventHandler<GeneralPolicyEndorsed, SalesProductionEvents, SalesDbContext>(schema, "GeneralPolicyEndorsed");
        services.AddIntegrationEventHandler<GeneralPolicyCancelled, SalesProductionEvents, SalesDbContext>(schema, "GeneralPolicyCancelled");
        services.AddIntegrationEventHandler<LifePolicyIssued, SalesProductionEvents, SalesDbContext>(schema, "LifePolicyIssued");
        // SAL-009, SAL-010, SAL-012: segments, campaigns and greetings, from the policies customers hold in Sales' own read model (RPT-002).
        services.AddScoped<ISalesSegments, SalesSegments>();
        services.AddScoped<ISalesCampaigns, SalesCampaigns>();
        services.AddScoped<ISalesHoldings, SalesHoldings>();
        services.AddScoped<SegmentMembers>();
        services.AddScoped<CampaignChecks>();
        services.AddIntegrationEventHandler<GeneralPolicyIssued, SalesHoldingEvents, SalesDbContext>(schema, "GeneralPolicyIssued");
        services.AddIntegrationEventHandler<GeneralPolicyEndorsed, SalesHoldingEvents, SalesDbContext>(schema, "GeneralPolicyEndorsed");
        services.AddIntegrationEventHandler<GeneralPolicyCancelled, SalesHoldingEvents, SalesDbContext>(schema, "GeneralPolicyCancelled");
        services.AddIntegrationEventHandler<GeneralPolicyLapsedUnpaid, SalesHoldingEvents, SalesDbContext>(schema, "GeneralPolicyLapsedUnpaid");
        services.AddIntegrationEventHandler<GeneralPolicyReinstated, SalesHoldingEvents, SalesDbContext>(schema, "GeneralPolicyReinstated");
        services.AddIntegrationEventHandler<GeneralCoverExtended, SalesHoldingEvents, SalesDbContext>(schema, "GeneralCoverExtended");
        services.AddIntegrationEventHandler<LifePolicyIssued, SalesHoldingEvents, SalesDbContext>(schema, "LifePolicyIssued");
        services.AddIntegrationEventHandler<LifePolicyLapsed, SalesHoldingEvents, SalesDbContext>(schema, "LifePolicyLapsed");
        services.AddIntegrationEventHandler<LifePolicyReinstated, SalesHoldingEvents, SalesDbContext>(schema, "LifePolicyReinstated");
        services.AddOptions<SalesCampaignJobOptions>().BindConfiguration("Sales:CampaignJobs");
        services.AddSingleton<SalesCampaignJobs>();
        if (!InfrastructureRegistration.IsBuildTimeDocumentGeneration)
        {
            services.AddHostedService<SalesCampaignJobsService>();
        }

        return services;
    }
}
