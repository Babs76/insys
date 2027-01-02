/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : ClaimsFramework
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
using Insys.ClaimsFramework.Application;
using Insys.ClaimsFramework.Contracts;
using Insys.General.Contracts;
using Insys.ClaimsFramework.Infrastructure.Persistence;
using Insys.ClaimsFramework.Infrastructure.StaticData;
using Insys.Payments.Contracts;
using Insys.Workflow.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.ClaimsFramework.Infrastructure;

public static class ClaimsFrameworkInfrastructure
{
    public static IServiceCollection AddClaimsFrameworkInfrastructure(this IServiceCollection services)
    {
        // Its approval kinds and the screens that open their records (BR-005).
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Insys.ClaimsFramework.Contracts.ClaimsApprovals.InstructionBusinessRefType, "CLAIM_PAYMENT_INSTRUCTIONS", Insys.ClaimsFramework.Contracts.ClaimsApprovals.InstructionApprovalType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Insys.ClaimsFramework.Contracts.ClaimsApprovals.InstructionBusinessRefType, "ClaimsGetInstruction", "/api/v1/claims/payment-instructions/{id}"); // DE-020
        const string schema = ClaimsFrameworkDbContext.SchemaName;
        services.AddModuleDbContext<ClaimsFrameworkDbContext>(schema, "ClaimsFramework");
        services.AddStaticData<ClaimsFrameworkDbContext>(schema, ClaimsFrameworkStaticData.Descriptors);
        services.AddModuleHandlers<ClaimsFrameworkDbContext>(typeof(AllocateClaimNumber).Assembly);
        services.AddDomainEventMapper<ClaimsEventMapper>(schema);
        services.AddScoped<IClaimsRepository, ClaimsRepository>();
        services.AddScoped<IFraudCases, FraudCases>();
        services.AddScoped<IClaimRegisterSearch, ClaimRegisterSearch>(); // BR-034
        services.AddSingleton<Workflow.Contracts.IApprovalScopeSource, ClaimsApprovalScopes>();
        services.AddSingleton<BuildingBlocks.Contracts.IBusinessRecordScopes, ClaimsRecordScopes>();
        services.AddScoped<IClaimsCodes, ClaimsCodes>();
        services.AddIntegrationEventHandler<ApprovalGranted, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "ApprovalGranted");
        services.AddIntegrationEventHandler<Party.Contracts.DueDiligenceChanged, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "DueDiligenceChanged"); // §5
        // F006: payments held for a General policy's arrears are released when they are paid, withdrawn when the claim is declined.
        services.AddIntegrationEventHandler<General.Contracts.GeneralPolicyArrearsCleared, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "ArrearsCleared");
        services.AddIntegrationEventHandler<General.Contracts.GeneralClaimDeclined, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "GeneralClaimDeclined");
        services.AddIntegrationEventHandler<Communications.Contracts.NotificationSent, LogClaimNotice, ClaimsFrameworkDbContext>(schema);
        services.AddIntegrationEventHandler<ApprovalRejected, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "ApprovalRejected");
        services.AddIntegrationEventHandler<PaymentSucceeded, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "PaymentSucceeded");
        services.AddOptions<ClaimsPaymentOptions>().BindConfiguration("Claims:Payments");
        services.AddIntegrationEventHandler<PaymentInitiated, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "PaymentInitiated");
        services.AddIntegrationEventHandler<PaymentFailed, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "PaymentFailed");
        services.AddIntegrationEventHandler<ClaimPaymentCompleted, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "ClaimPaymentCompleted");
        services.AddSingleton<BuildingBlocks.Application.Context.IMigrationTotals, Persistence.ClaimsMigrationTotals>();
        services.AddIntegrationEventHandler<ClaimMigrated, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "ClaimMigrated");
        services.AddIntegrationEventHandler<GeneralClaimApproved, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "GeneralClaimApproved");
        services.AddIntegrationEventHandler<Life.Contracts.LifeClaimApproved, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "LifeClaimApproved");
        services.AddIntegrationEventHandler<RecoveryRecorded, ClaimsPolicies, ClaimsFrameworkDbContext>(schema, "RecoveryRecorded");
        services.AddScoped<IClaimRegistry, ClaimRegistry>();
        services.AddSingleton<IClaimDecisionReasons, Persistence.ClaimDecisionReasons>();
        services.AddSingleton<IClaimApprovalCategories, Persistence.ClaimApprovalCategories>();
        services.AddSingleton<IClaimReserveTypes, Persistence.ClaimReserveTypes>();
        services.AddSingleton<IClaimFraudReferrals, Persistence.ClaimFraudReferrals>(); // Wave 4, F015
        services.AddSingleton<IClaimOutstandingReserves, Persistence.ClaimOutstandingReserves>(); // GEN-011, OQ-228 slice 3
        services.AddSingleton<BuildingBlocks.Infrastructure.StaticData.IStaticRecordValidator, Persistence.FraudIndicatorValidator>();
        // Onboarding readiness (addenda/onboarding-readiness.md §2): the configuration this module owns.
        BuildingBlocks.Infrastructure.Readiness.ReadinessRegistration.AddStaticReadiness(services, Persistence.ClaimsFrameworkDbContext.SchemaName, ClaimsFrameworkStaticData.Descriptors,
            new BuildingBlocks.Infrastructure.Readiness.StaticCheck("DOMAIN_REFERENCE_DATA", "CLAIMS_SETUP", "claims.cfg_claim_numbering_schemes", "Claim numbering schemes and reserve types"),
            new BuildingBlocks.Infrastructure.Readiness.StaticCheck("DOMAIN_REFERENCE_DATA", "CLAIMS_SETUP", "claims.ref_reserve_types", "Claim numbering schemes and reserve types", null, GlobalRows: true));
        // Report 10 (Ade, 28 November 2026), run by the reports framework in Compliance.
        services.AddScoped<BuildingBlocks.Contracts.Reports.IReport, Persistence.ClaimsRegisterReport>();
        services.AddScoped<BuildingBlocks.Contracts.Reports.IReport, Persistence.FraudCasesReport>();
        // Reports batch 1 (Ade, 29 December 2026).
        services.AddScoped<BuildingBlocks.Contracts.Reports.IReport, Persistence.ClaimReserveMovesReport>();
        return services;
    }
}
