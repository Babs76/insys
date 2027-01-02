/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Communications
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
using Insys.Communications.Application;
using Insys.Communications.Contracts;
using Insys.Communications.Infrastructure.Channels;
using Insys.Communications.Infrastructure.Persistence;
using Insys.Communications.Infrastructure.StaticData;
using Insys.Communications.Infrastructure.Triggers;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Communications.Infrastructure;

public static class CommunicationsInfrastructure
{
    public static IServiceCollection AddCommunicationsInfrastructure(this IServiceCollection services)
    {
        // ADR-026 §2: this module's event consumers run under its JOB function.
        BuildingBlocks.Application.Context.JobFunctions.ForConsumers(Persistence.CommunicationsDbContext.SchemaName, "COMMUNICATIONS_EVENT_PROCESSING");
        const string schema = CommunicationsDbContext.SchemaName;
        services.AddModuleDbContext<CommunicationsDbContext>(schema, "Communications");
        services.AddStaticData<CommunicationsDbContext>(schema, CommunicationsStaticData.Descriptors);
        services.AddModuleHandlers<CommunicationsDbContext>(typeof(NotificationQueue).Assembly);
        services.AddDomainEventMapper<CommunicationsEventMapper>(schema);
        services.AddOptions<CommunicationOptions>().BindConfiguration("Communications");
        services.AddOptions<CommunicationCallbackOptions>().BindConfiguration("Communications:Callbacks");
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationQueries, NotificationQueries>();
        services.AddScoped<ICommunicationCodes, CommunicationCodes>();
        services.AddScoped<ICommunicationCallbackEndpoints, CommunicationCallbackEndpoints>();
        services.AddSingleton<ICommunicationCallbackResolver, CommunicationCallbackResolver>();
        services.AddSingleton<Contracts.IMarketingNotificationTypes, MarketingNotificationTypes>();
        services.AddSingleton<Contracts.IStaffQueueAddresses, StaffQueueAddressRoles>(); // OQ-232 slice 2
        services.AddScoped<NotificationQueue>();
        services.AddSingleton<IStaticRecordValidator, NotificationTypeValidator>();
        services.AddSingleton<IStaticRecordValidator, NotificationTemplateValidator>();

        // Wave 1 ships stubs for every channel; a tenant's providers are chosen later (OQ-088).
        services.AddStubNotificationChannels();

        services.AddIntegrationEventHandler<NotificationRequested, QueueRequestedNotification, CommunicationsDbContext>(schema);
        services.AddIntegrationEventHandler<BuildingBlocks.Contracts.StaticData.StaticDataVersionActivated, Persistence.RetryWaitingNotifications, CommunicationsDbContext>(schema,
            "WaitingRetry");
        services.AddNotificationTriggers();
        services.AddIntegrationEventHandler<Party.Contracts.ConsentWithdrawn, SuppressMarketingOnWithdrawal, CommunicationsDbContext>(schema);
        services.AddIntegrationEventHandler<Party.Contracts.ConsentGranted, ClearOptOutOnConsent, CommunicationsDbContext>(schema);
        services.AddIntegrationEventHandler<Party.Contracts.PartyAnonymised, AnonymiseNotifications, CommunicationsDbContext>(schema);

        services.AddSingleton<BuildingBlocks.Application.IReadinessCheck, CommunicationCallbackClientReadiness>();

        // Onboarding readiness (OQ-110, addenda/cases.md §10): the three case notification types, each with a template in force.
        BuildingBlocks.Infrastructure.Readiness.ReadinessRegistration.AddSqlReadiness(services, schema, ["SHARED_OPERATIONAL_SETUP"], async (context, connection, transaction, ct) =>
        {
            string[] caseTypes = [Contracts.NotificationTypes.CaseAcknowledged, Contracts.NotificationTypes.CaseUpdate, Contracts.NotificationTypes.CaseDecision];
            var configured = await BuildingBlocks.Infrastructure.Readiness.ReadinessSql.Strings(connection, transaction, $"""
                SELECT type_code FROM communication.cfg_notification_types WHERE tenant_id = @t AND {BuildingBlocks.Infrastructure.Readiness.ReadinessSql.InForce}
                INTERSECT
                SELECT type_code FROM communication.cfg_notification_templates WHERE tenant_id = @t AND {BuildingBlocks.Infrastructure.Readiness.ReadinessSql.InForce}
                """, ct, ("t", context.TenantId), ("inForce", StaticLifecycle.Configuration.InForce), ("day", context.Day));
            return [BuildingBlocks.Application.ReadinessResult.Of("SHARED_OPERATIONAL_SETUP", "CASE_NOTICES",
                "The case notification types (CASE_ACKNOWLEDGED, CASE_UPDATE, CASE_DECISION), each with a template in force",
                caseTypes.Except(configured).Select(t => $"communication.cfg_notification_types/templates ({t})").ToList())];
        });

        services.AddSingleton<NotificationSender>();
        if (!InfrastructureRegistration.IsBuildTimeDocumentGeneration)
        {
            services.AddHostedService<NotificationSenderService>();
        }

        return services;
    }
}
