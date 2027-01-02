/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Documents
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
using Insys.Documents.Application;
using Insys.Documents.Infrastructure.Persistence;
using Insys.Documents.Infrastructure.StaticData;
using Insys.General.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Insys.Documents.Infrastructure;

public static class DocumentsInfrastructure
{
    public static IServiceCollection AddDocumentsInfrastructure(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration)
    {
        // Its approval kind and the screen that opens its record (BR-005): releasing a legal hold needs a second person (OQ-111).
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Contracts.DocumentApprovals.LegalHoldBusinessRefType, "DOCUMENTS",
            Contracts.DocumentApprovals.LegalHoldReleaseType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Contracts.DocumentApprovals.LegalHoldBusinessRefType, "DocumentsGetDocumentHold", "/api/v1/documents/document-legal-holds/{id}"); // DE-020
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.Declare(Contracts.DocumentApprovals.RecordHoldBusinessRefType, "DOCUMENTS",
            Contracts.DocumentApprovals.LegalHoldReleaseType);
        BuildingBlocks.Contracts.Approvals.ApprovalKinds.OpensWith(Contracts.DocumentApprovals.RecordHoldBusinessRefType, "DocumentsGetRecordHold", "/api/v1/documents/legal-holds/{id}"); // DE-020
        services.AddModuleDbContext<DocumentsDbContext>(DocumentsDbContext.SchemaName, "Documents");
        services.AddStaticData<DocumentsDbContext>(DocumentsDbContext.SchemaName, DocumentsStaticData.Descriptors);
        services.AddModuleHandlers<DocumentsDbContext>(typeof(GenerateDocument).Assembly);
        services.AddDomainEventMapper<DocumentsEventMapper>(DocumentsDbContext.SchemaName);
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<PortalDocuments>();
        services.AddScoped<IDocumentCatalogue, DocumentCatalogue>();
        services.AddScoped<Contracts.IRecordHolds, RecordHolds>(); // D-34: the party anonymisation check
        services.AddScoped<Contracts.IDocumentOwnership, DocumentOwnership>(); // F001: a manual identity check's document
        services.AddScoped<Contracts.IClauseLibrary, ClauseLibraries>(); // DOC-007: the clause library, for every line
        services.AddScoped<IRecordHoldRepository, RecordHoldRepository>();
        services.AddScoped<RecordHoldTargets>();
        services.AddOptions<DocumentStorageOptions>().BindConfiguration("Documents:Storage");
        if (BuildingBlocks.Infrastructure.CloudSettings.ObjectStoreProvider(configuration) is not null)
        {
            services.AddSingleton<IDocumentStorage, ObjectStoreDocumentStorage>();
        }
        else
        {
            services.AddSingleton<IDocumentStorage, FileSystemDocumentStorage>();
        }
        services.AddSingleton<Workflow.Contracts.IApprovalScopeSource, DocumentApprovalScopes>();
        // DOC-005 (A-001 design note (i)): every generated document is a PDF from its template's layout; the plain-text stand-in is gone.
        services.AddSingleton<IDocumentRenderer, Templates.PdfDocumentRenderer>();
        services.AddScoped<TemplateContent>();
        services.AddSingleton<IStaticSubmissionGuard, Templates.DocumentTemplateGuard>();
        services.AddSingleton<IStaticSubmissionGuard, Templates.LetterheadGuard>();
        services.AddSingleton<IStaticRecordValidator, Templates.DocumentTemplateValidator>();
        services.AddSingleton<IStaticRecordValidator, Templates.LetterheadValidator>();
        services.AddSingleton<IStaticRecordValidator, Templates.ClauseLibraryValidator>(); // DOC-007
        services.AddSingleton<IStaticRecordValidator, Templates.DocumentSigningValidator>(); // DOC-005: which types are signed; the pro forma always
        services.AddSingleton<IStaticSetGuard, Templates.DocumentSigningSetGuard>();
        services.AddSingleton<IDocumentDelivery, StubDocumentDelivery>();
        services.AddScoped<DocumentGenerator>();
        // AIA-010, D-14: the malware scanner port (ClamAV, a separate service), and the job that clears uploads out of quarantine.
        services.AddOptions<Scanning.ScannerOptions>().BindConfiguration("Documents:Scanner");
        // ClamAV by default; the development scanner only where Provider says so, and only in Development and Testing (its guard stops any other host).
        services.TryAddSingleton<Scanning.ClamAvScanner>();
        services.TryAddSingleton<BuildingBlocks.Application.Storage.IMalwareScanner>(sp =>
            string.Equals(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Scanning.ScannerOptions>>().Value.Provider, Scanning.DevelopmentMalwareScanner.Provider,
                StringComparison.OrdinalIgnoreCase)
                ? new Scanning.DevelopmentMalwareScanner(sp.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>())
                : sp.GetRequiredService<Scanning.ClamAvScanner>());
        services.AddHostedService<Scanning.DevelopmentScannerGuard>();
        services.AddSingleton<Scanning.DocumentScanJob>();
        services.AddScoped<Contracts.IDocumentReader, DocumentReader>(); // D-16: a document read for a job's user
        if (!BuildingBlocks.Infrastructure.InfrastructureRegistration.IsBuildTimeDocumentGeneration)
        {
            services.AddHostedService<Scanning.DocumentScanService>();
        }
        services.AddScoped<DocumentLanguages>();
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalGranted, LegalHoldReleasePolicy, DocumentsDbContext>(DocumentsDbContext.SchemaName, "ApprovalGranted");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalRejected, LegalHoldReleasePolicy, DocumentsDbContext>(DocumentsDbContext.SchemaName, "ApprovalRejected");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalGranted, RecordHoldReleasePolicy, DocumentsDbContext>(DocumentsDbContext.SchemaName, "ApprovalGranted");
        services.AddIntegrationEventHandler<Workflow.Contracts.ApprovalRejected, RecordHoldReleasePolicy, DocumentsDbContext>(DocumentsDbContext.SchemaName, "ApprovalRejected");
        services.AddIntegrationEventHandler<GeneralPolicyIssued,GeneralDocumentPolicies, DocumentsDbContext>(DocumentsDbContext.SchemaName, "GeneralPolicyIssued");
        services.AddIntegrationEventHandler<GeneralPolicyEndorsed, GeneralDocumentPolicies, DocumentsDbContext>(DocumentsDbContext.SchemaName, "GeneralPolicyEndorsed");
        services.AddIntegrationEventHandler<GeneralRenewalInvited, GeneralDocumentPolicies, DocumentsDbContext>(DocumentsDbContext.SchemaName, "GeneralRenewalInvited");
        services.AddIntegrationEventHandler<Life.Contracts.LifePolicyIssued, LifeDocumentPolicies, DocumentsDbContext>(DocumentsDbContext.SchemaName, "LifePolicyIssued");
        services.AddIntegrationEventHandler<Health.Contracts.ProviderPaymentRunReleased, HealthDocumentPolicies, DocumentsDbContext>(DocumentsDbContext.SchemaName,
            "ProviderPaymentRunReleased");
        BuildingBlocks.Infrastructure.Readiness.ReadinessRegistration.AddSqlReadiness(services, Persistence.DocumentsDbContext.SchemaName, ["SHARED_OPERATIONAL_SETUP"], async (context, connection, transaction, ct) =>
        {
            var language = context.DefaultLanguage ?? "";
            var templates = await BuildingBlocks.Infrastructure.Readiness.ReadinessSql.Count(connection, transaction,
                $"SELECT count(*) FROM document.cfg_document_templates WHERE tenant_id = @t AND {BuildingBlocks.Infrastructure.Readiness.ReadinessSql.InForce} AND (@language = '' OR trim(language) = @language)",
                ct, ("t", context.TenantId), ("inForce", BuildingBlocks.Infrastructure.StaticData.StaticLifecycle.Configuration.InForce), ("day", context.Day),
                ("language", language));
            return [BuildingBlocks.Application.ReadinessResult.Of("SHARED_OPERATIONAL_SETUP", "DOCUMENT_TEMPLATES", "A document template in the default language",
                templates > 0 ? [] : [$"document.cfg_document_templates ({(language.Length > 0 ? language : "no default language set")})"])];
        });
        return services;
    }
}
