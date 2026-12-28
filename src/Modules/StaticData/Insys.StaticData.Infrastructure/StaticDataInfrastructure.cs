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
using Insys.BuildingBlocks.Infrastructure;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.StaticData.Infrastructure.Persistence;
using Insys.StaticData.Infrastructure.StaticData;
using Insys.BuildingBlocks.Contracts.StaticData;
using Insys.StaticData.Application.Changes;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.StaticData.Infrastructure;

public static class StaticDataInfrastructure
{
    public static IServiceCollection AddStaticDataInfrastructure(this IServiceCollection services)
    {
        // Its approval kinds and the screens that open their records (BR-005).
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.StaticData.Contracts.StaticDataApprovals.BusinessRefType, "STATIC_DATA_CHANGE_REQUESTS", Insys.StaticData.Contracts.StaticDataApprovals.ApprovalType(1), Insys.StaticData.Contracts.StaticDataApprovals.ApprovalType(2));
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.StaticData.Contracts.StaticDataApprovals.BusinessRefType, "GetChangeRequest", "/api/v1/static-data/change-requests/{id}"); // DE-020
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.StaticData.Contracts.StaticDataApprovals.GovernanceBusinessRefType, "STATIC_DATA_GOVERNANCE", Insys.StaticData.Contracts.StaticDataApprovals.ApprovalType(1));
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.StaticData.Contracts.StaticDataApprovals.GovernanceBusinessRefType, "GetGovernanceSettings", "/api/v1/static-data/settings"); // DE-020
        // F103 (access-scopes.md §1): static data isn't scoped.
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Unscoped(Insys.StaticData.Contracts.StaticDataApprovals.BusinessRefType, "static data: configuration, not a scoped record");
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Unscoped(Insys.StaticData.Contracts.StaticDataApprovals.GovernanceBusinessRefType, "static data governance: configuration");
        // DE-016, OQ-204: the record of the maker's task when someone else discarded their draft; no approval is raised on it.
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.StaticData.Contracts.StaticDataApprovals.DiscardedVersionRefType, "STATIC_DATA_CHANGE_REQUESTS");
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensByRecord(Insys.StaticData.Contracts.StaticDataApprovals.DiscardedVersionRefType,
            "the draft's own table: its versions not in force (List{Table}Pending), named by the maker's task (subjectOperation, subjectPath)"); // OQ-203
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Unscoped(Insys.StaticData.Contracts.StaticDataApprovals.DiscardedVersionRefType, "a discarded static data draft: configuration, not a scoped record");
        // OQ-203 (Ade, 26 November 2026): the record of the maker's task when someone else discarded their import never submitted; no approval is raised on it.
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.StaticData.Contracts.StaticDataApprovals.DiscardedImportRefType, "STATIC_DATA_CHANGE_REQUESTS");
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensByRecord(Insys.StaticData.Contracts.StaticDataApprovals.DiscardedImportRefType,
            "the import's own table: its versions not in force (List{Table}Pending), named by the maker's task (subjectOperation, subjectPath)");
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Unscoped(Insys.StaticData.Contracts.StaticDataApprovals.DiscardedImportRefType, "a discarded static data import: configuration, not a scoped record");
        // AIA-086: a SETUP change set's one approval, of Tier 1; its records are its batches' change requests.
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.StaticData.Contracts.SetupChangeSets.BusinessRefType, "STATIC_DATA_CHANGE_REQUESTS", Insys.StaticData.Contracts.SetupChangeSets.ApprovalType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.StaticData.Contracts.SetupChangeSets.BusinessRefType, "GetSetupChangeSet", "/api/v1/static-data/setup-sets/{id}"); // DE-020
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Unscoped(Insys.StaticData.Contracts.SetupChangeSets.BusinessRefType, "a tenant's setup: static data configuration, not a scoped record");
        services.AddModuleDbContext<StaticDataDbContext>(StaticDataDbContext.SchemaName, "StaticData");
        services.AddStaticData<StaticDataDbContext>(StaticDataDbContext.SchemaName, StaticDataStaticData.Descriptors);
        services.AddModuleHandlers<StaticDataDbContext>(typeof(ListChangeRequests).Assembly);
        services.AddDomainEventMapper<StaticDataEventMapper>(StaticDataDbContext.SchemaName);
        services.AddScoped<IChangeRequestRepository, ChangeRequestRepository>();
        services.AddScoped<IChangeRequestQueries, ChangeRequestQueries>();
        services.AddSingleton<Contracts.IStaticDataChangeLookup, StaticDataChangeLookup>();
        services.AddSingleton<BuildingBlocks.Infrastructure.StaticData.IStaleDraftSetting, StaleDraftSetting>(); // DE-016, OQ-204
        services.AddSingleton<Contracts.IHolidayCalendar, HolidayCalendar>();
        services.AddSingleton<Contracts.ILanguageRegister, LanguageRegister>();
        var schema = StaticDataDbContext.SchemaName;
        services.AddIntegrationEventHandler<StaticDataChangeSubmitted, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "Submitted");
        services.AddIntegrationEventHandler<StaticDataImportSubmitted, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "ImportSubmitted");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalGranted, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "ApprovalGranted");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalRejected, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "ApprovalRejected");
        services.AddIntegrationEventHandler<StaticDataVersionActivated, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "Activated");
        services.AddIntegrationEventHandler<StaticDataCodeDeprecated, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "Deprecated");
        services.AddIntegrationEventHandler<StaticDataImportCompleted, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "ImportCompleted");
        services.AddIntegrationEventHandler<StaticDataImportRejected, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "ImportRejected");
        services.AddIntegrationEventHandler<StaticDataImportDiscarded, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "ImportDiscarded"); // OQ-203
        services.AddIntegrationEventHandler<Contracts.SetupChangeSetRequested, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "SetupRequested");
        services.AddIntegrationEventHandler<Contracts.SetupChangeSetWithdrawn, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "SetupWithdrawn");
        services.AddIntegrationEventHandler<Contracts.SetupChangeSetAbandoned, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "SetupAbandoned");
        services.AddIntegrationEventHandler<StaticDataSetupBatchApplied, StaticDataGovernancePolicies, StaticDataDbContext>(schema, "SetupBatchApplied");
        services.AddSingleton<Contracts.ISetupChangeSetState, SetupChangeSetStateQuery>();
        services.AddSingleton<BuildingBlocks.Application.IReadinessCheck, SetupChangeSetReadiness>(); // AIA-086: a blocker while a set is open
        // Onboarding readiness (addenda/onboarding-readiness.md §2): the configuration this module owns.
        BuildingBlocks.Infrastructure.Readiness.ReadinessRegistration.AddStaticReadiness(services, Persistence.StaticDataDbContext.SchemaName, StaticDataStaticData.Descriptors,
            new BuildingBlocks.Infrastructure.Readiness.StaticCheck("PLATFORM_REFERENCE_DATA", "GLOBAL_REFERENCE_DATA", "refdata.ref_currencies", "Global currencies, countries, languages and time zones", null, GlobalRows: true),
            new BuildingBlocks.Infrastructure.Readiness.StaticCheck("PLATFORM_REFERENCE_DATA", "GLOBAL_REFERENCE_DATA", "refdata.ref_countries", "Global currencies, countries, languages and time zones", null, GlobalRows: true),
            new BuildingBlocks.Infrastructure.Readiness.StaticCheck("PLATFORM_REFERENCE_DATA", "GLOBAL_REFERENCE_DATA", "refdata.ref_languages", "Global currencies, countries, languages and time zones", null, GlobalRows: true),
            new BuildingBlocks.Infrastructure.Readiness.StaticCheck("PLATFORM_REFERENCE_DATA", "GLOBAL_REFERENCE_DATA", "refdata.ref_time_zones", "Global currencies, countries, languages and time zones", null, GlobalRows: true));
        return services;
    }
}
