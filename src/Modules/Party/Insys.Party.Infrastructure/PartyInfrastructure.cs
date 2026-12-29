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
using Insys.BuildingBlocks.Infrastructure;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Party.Application;
using Insys.Party.Contracts;
using Insys.Party.Infrastructure.Persistence;
using Insys.Party.Infrastructure.StaticData;
using Insys.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Party.Infrastructure;

public static class PartyInfrastructure
{
    public static IServiceCollection AddPartyInfrastructure(this IServiceCollection services)
    {
        // Its approval kinds and the screens that open their records (BR-005).
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.Party.Contracts.PartyApprovals.BankAccountBusinessRefType, "PARTY_BANK_ACCOUNTS", Insys.Party.Contracts.PartyApprovals.BankAccountVerificationType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.Party.Contracts.PartyApprovals.BankAccountBusinessRefType, "PartyGetBankAccount", "/api/v1/party/bank-accounts/{id}"); // DE-020
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.Party.Contracts.PartyApprovals.MatchBusinessRefType, "PARTIES", Insys.Party.Contracts.PartyApprovals.MatchResolutionType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.Party.Contracts.PartyApprovals.MatchBusinessRefType, "PartyGetParty", "/api/v1/party/parties/{id}"); // DE-020
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.Party.Contracts.PartyApprovals.SearchLogHoldBusinessRefType, "PARTY_SEARCH_LOG", Insys.Party.Contracts.PartyApprovals.LegalHoldReleaseType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.Party.Contracts.PartyApprovals.SearchLogHoldBusinessRefType, "PartyGetSearchLogHold", "/api/v1/party/search-log/holds/{id}"); // DE-020
        // Due diligence (addenda/due-diligence.md §4.3, §4.4, OQ-126): enhanced clearance, risk class overrides and unblocking.
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.Party.Contracts.PartyApprovals.DueDiligenceBusinessRefType, "PARTY_DUE_DILIGENCE",
            Insys.Party.Contracts.PartyApprovals.EnhancedDueDiligenceType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.Party.Contracts.PartyApprovals.DueDiligenceBusinessRefType, "PartyGetDueDiligence", "/api/v1/party/parties/{id}/due-diligence"); // DE-020
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.Party.Contracts.PartyApprovals.RiskOverrideBusinessRefType, "PARTY_DUE_DILIGENCE",
            Insys.Party.Contracts.PartyApprovals.RiskClassOverrideType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.Party.Contracts.PartyApprovals.RiskOverrideBusinessRefType, "PartyGetDueDiligence", "/api/v1/party/parties/{id}/due-diligence"); // DE-020
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.Party.Contracts.PartyApprovals.UnblockBusinessRefType, "PARTY_DUE_DILIGENCE",
            Insys.Party.Contracts.PartyApprovals.UnblockType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.Party.Contracts.PartyApprovals.UnblockBusinessRefType, "PartyGetDueDiligence", "/api/v1/party/parties/{id}/due-diligence"); // DE-020
        // F103 (access-scopes.md §1, OQ-176): parties are shared across products (PTY-003), so their approvals aren't scoped.
        foreach (var type in new[]
                 {
                     Insys.Party.Contracts.PartyApprovals.BankAccountBusinessRefType, Insys.Party.Contracts.PartyApprovals.MatchBusinessRefType,
                     Insys.Party.Contracts.PartyApprovals.SearchLogHoldBusinessRefType, Insys.Party.Contracts.PartyApprovals.DueDiligenceBusinessRefType,
                     Insys.Party.Contracts.PartyApprovals.RiskOverrideBusinessRefType, Insys.Party.Contracts.PartyApprovals.UnblockBusinessRefType,
                 })
        {
            BuildingBlocks.Contracts.Approvals.ApprovalKinds.Unscoped(type, "a party's record: parties are shared across products (PTY-003)");
        }
        services.AddModuleDbContext<PartyDbContext>(PartyDbContext.SchemaName, "Party");
        // D-34: a legal hold on a party itself; a party has no product or node.
        services.AddLegalHoldTargets(PartyDbContext.SchemaName, new Dictionary<string, string>
        {
            ["PARTY"] = "SELECT NULL::text, NULL::text FROM party.party WHERE id = @id",
        });
        services.AddStaticData<PartyDbContext>(PartyDbContext.SchemaName, PartyStaticData.Descriptors);
        services.AddModuleHandlers<PartyDbContext>(typeof(RegisterParty).Assembly);
        services.AddDomainEventMapper<PartyEventMapper>(PartyDbContext.SchemaName);
        services.AddScoped<IPartyRepository, PartyRepository>();
        services.AddScoped<IDataSubjectRequests, DataSubjectRequests>();
        services.AddScoped<IBulkJobs, BulkJobs>();
        services.AddScoped<AnonymisationCheck>(); // D-34
        services.AddScoped<IRecordRetentionPolicies, RecordRetentionPolicyReader>(); // OQ-120
        services.AddScoped<IPartySearch, PartySearchStore>();
        services.AddScoped<ISearchLogRetention, SearchLogRetentionStore>();
        services.AddOptions<SearchLogRetentionOptions>().BindConfiguration("Party:SearchLogRetention");
        services.AddSingleton<SearchLogRetentionJob>();
        if (!BuildingBlocks.Infrastructure.InfrastructureRegistration.IsBuildTimeDocumentGeneration)
        {
            services.AddHostedService<SearchLogRetentionService>();
        }
        services.AddScoped<IPartyCodes, PartyCodes>();
        services.AddScoped<IPartyPortalQueries, PartyPortalQueries>(); // BR-091
        services.AddScoped<IBrokerClients, BrokerClients>(); // BR-091, for a broker's disclosure acknowledgement (DE-039)
        services.AddSingleton<BankAccountQueries>();
        services.AddSingleton<IBankAccounts>(sp => sp.GetRequiredService<BankAccountQueries>());
        services.AddSingleton<IBankAccountDetails>(sp => sp.GetRequiredService<BankAccountQueries>());
        services.AddSingleton<IPersonFacts>(sp => sp.GetRequiredService<BankAccountQueries>());
        services.AddSingleton<IPartyDirectory>(sp => sp.GetRequiredService<BankAccountQueries>());
        services.AddSingleton<IPartySegments>(sp => sp.GetRequiredService<BankAccountQueries>());
        services.AddSingleton<IPartyLanguage>(sp => sp.GetRequiredService<BankAccountQueries>());
        services.AddSingleton<IPartyContacts>(sp => sp.GetRequiredService<BankAccountQueries>());
        services.AddSingleton<IPartyConsent>(sp => sp.GetRequiredService<BankAccountQueries>());
        services.AddIntegrationEventHandler<Communications.Contracts.MarketingOptedOut, WithdrawConsentOnOptOut, PartyDbContext>(PartyDbContext.SchemaName);
        services.AddIntegrationEventHandler<Contracts.PartyIdentifierAdded, IdentityVerificationPolicy, PartyDbContext>(PartyDbContext.SchemaName); // F001

        // Due diligence (Wave 3 batch 2): onboarding, re-screening before payouts, Workflow's decisions, the gates and the daily job.
        services.AddScoped<IDueDiligenceStore, DueDiligenceStore>();
        services.AddScoped<IDueDiligenceConfiguration, DueDiligenceConfiguration>();
        services.AddScoped<DueDiligenceService>();
        services.AddScoped<IDueDiligenceStatus, DueDiligenceStatus>();
        services.AddIntegrationEventHandler<Contracts.PartyRegistered, DueDiligenceOnboarding, PartyDbContext>(PartyDbContext.SchemaName, "PartyRegistered");
        services.AddIntegrationEventHandler<Contracts.PartyDetailsChanged, DueDiligenceOnboarding, PartyDbContext>(PartyDbContext.SchemaName, "PartyDetailsChanged");
        services.AddIntegrationEventHandler<BuildingBlocks.Contracts.Payouts.PayeeScreeningRequested, DueDiligenceOnboarding, PartyDbContext>(PartyDbContext.SchemaName,
            "PayeeScreeningRequested");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalGranted, DueDiligenceApprovalPolicy, PartyDbContext>(PartyDbContext.SchemaName, "ApprovalGranted");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalRejected, DueDiligenceApprovalPolicy, PartyDbContext>(PartyDbContext.SchemaName, "ApprovalRejected");
        services.AddOptions<DueDiligenceJobOptions>().BindConfiguration("Party:DueDiligenceJobs");
        services.AddSingleton<DueDiligenceJobs>();
        services.AddSingleton<BuildingBlocks.Application.IReadinessCheck, DueDiligenceReadiness>(); // §7
        services.AddSingleton<Workflow.Contracts.IApprovalCheckerExclusions, Persistence.EnhancedApprovalContributors>(); // BR-109: contributors never approve
        services.AddSingleton<BuildingBlocks.Application.IApprovalTypeConditions, DueDiligenceReadiness>(); // APPROVAL_AUTHORITY: the due diligence approvals, with the gates on
        services.AddSingleton<BuildingBlocks.Application.IApprovalTypeConditions, MatchResolutionApprovalConditions>(); // APPROVAL_AUTHORITY: party.resolve_match
        if (!BuildingBlocks.Infrastructure.InfrastructureRegistration.IsBuildTimeDocumentGeneration)
        {
            services.AddHostedService<DueDiligenceJobsService>();
        }
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalGranted, BankAccountVerificationPolicy, PartyDbContext>(PartyDbContext.SchemaName, "ApprovalGranted");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalGranted, PartyMatchResolutionPolicy, PartyDbContext>(PartyDbContext.SchemaName, "ApprovalGranted");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalRejected, PartyMatchResolutionPolicy, PartyDbContext>(PartyDbContext.SchemaName, "ApprovalRejected");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalRejected, BankAccountVerificationPolicy, PartyDbContext>(PartyDbContext.SchemaName, "ApprovalRejected");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalGranted, SearchLogHoldReleasePolicy, PartyDbContext>(PartyDbContext.SchemaName, "ApprovalGranted");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalRejected, SearchLogHoldReleasePolicy, PartyDbContext>(PartyDbContext.SchemaName, "ApprovalRejected");
        return services;
    }
}
