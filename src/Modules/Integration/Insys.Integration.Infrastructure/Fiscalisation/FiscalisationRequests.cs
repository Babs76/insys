/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Integration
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
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;
using Insys.Integration.Application.Fiscalisation;
using Insys.Integration.Contracts;
using Insys.Integration.Infrastructure.Parking;
using Insys.Integration.Infrastructure.Partners;
using Insys.Integration.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Insys.Integration.Infrastructure.Fiscalisation;

/// <summary>
/// INT-009 (decision A-8; A-001 design note (e); OQ-252): a module asked for a document's fiscalisation. The connector its rule names sends it to the tax
/// authority; validated, <see cref="DocumentFiscalised"/> goes to the requester through Integration's outbox, in the same transaction. Otherwise the delivery
/// parks (ADR-022) and the document stays pending: a rejection (FISCALISATION_REJECTED), a connector that failed or could not be reached
/// (FISCAL_CONNECTOR_UNAVAILABLE), or a connector the platform doesn't have or the stub in Production (FISCAL_CONNECTOR_NOT_CONFIGURED). The periodic retry,
/// or an operator's, sends it again. Applied once per request (the inbox).
/// </summary>
public sealed class FiscalisationRequests(IEnumerable<IFiscalisationConnector> connectors, IHostEnvironment environment, IntegrationDbContext db, ITenantContext tenant,
    IClock clock, ILogger<FiscalisationRequests> logger) : IIntegrationEventHandler<FiscalisationRequested>
{
    /// <summary>The aggregate type of the events it publishes, so a document's validations are one record in the delivery ledger.</summary>
    public const string AggregateType = "FiscalDocument";

    public async Task Handle(FiscalisationRequested request, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        var connector = connectors.FirstOrDefault(c => c.Code == request.ConnectorCode);
        if (connector is null || (connector.IsStub && environment.IsProduction()))
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.FiscalConnectorNotConfigured, request.ConnectorCode);
        }

        var tenantId = tenant.RequireTenantId();
        FiscalisationOutcome outcome;
        try
        {
            outcome = await connector.Submit(tenantId, request, cancellationToken);
        }
        catch (Exception failure) when (failure is HttpRequestException or TimeoutException or FiscalConnectorUnavailableException
                                        || (failure is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("Connector {Connector} could not send {DocumentType} {DocumentNumber} for fiscalisation: {Failure}", request.ConnectorCode, request.DocumentType,
                request.DocumentNumber, failure.GetType().Name);
            throw new PrerequisiteMissingException(PrerequisiteCodes.FiscalConnectorUnavailable, request.ConnectorCode);
        }

        if (!outcome.Validated || string.IsNullOrWhiteSpace(outcome.FiscalReference))
        {
            logger.LogWarning("The tax authority rejected {DocumentType} {DocumentNumber} sent by {Connector}: {Reason}", request.DocumentType, request.DocumentNumber,
                request.ConnectorCode, outcome.RejectionReason);
            throw new PrerequisiteMissingException(PrerequisiteCodes.FiscalisationRejected, $"{request.ConnectorCode}:{request.DocumentNumber}");
        }

        var connection = (Npgsql.NpgsqlConnection)db.Database.GetDbConnection();
        var transaction = (Npgsql.NpgsqlTransaction?)db.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("A fiscalisation request is handled inside its delivery's transaction.");
        var now = clock.UtcNow;
        await ParkedRows.Publish(connection, transaction, tenantId, request.DocumentId,
            new DocumentFiscalised(request.Requester, request.DocumentType, request.DocumentId, request.DocumentNumber, request.ConnectorCode, Guard.MaxLength(outcome.FiscalReference.Trim(), 60),
                outcome.FiscalisedAt ?? now), now, "integration-fiscalisation", envelope.CorrelationId, cancellationToken, AggregateType);
    }
}

/// <summary>A connector could not reach its tax authority, or the authority failed (not a rejection of the document): the delivery parks and is retried.</summary>
public sealed class FiscalConnectorUnavailableException(string message) : Exception(message);

/// <summary>
/// The STUB connector (<see cref="FiscalConnectors.Stub"/>), for tests and demonstrations: it validates each document with the fiscal reference
/// "STUB-" and the document's number, and sends nothing to a tax authority. Each call is recorded in integration.external_call_log, with codes and
/// references only. A test makes a tenant's next submissions fail or be rejected (<see cref="StubTaxAuthority"/>). Refused in Production.
/// </summary>
internal sealed class StubFiscalisationConnector(StubPartnerAdapters calls, IClock clock) : IFiscalisationConnector
{
    public string Code => FiscalConnectors.Stub;

    public bool IsStub => true;

    public async Task<FiscalisationOutcome> Submit(Guid tenantId, FiscalisationRequested document, CancellationToken cancellationToken)
    {
        switch (StubTaxAuthority.Answer(tenantId))
        {
            case StubTaxAuthority.Mode.Unavailable:
                throw new FiscalConnectorUnavailableException("The stub tax authority is set to be unavailable.");
            case StubTaxAuthority.Mode.Reject:
                await calls.Record(tenantId, Code, "fiscal.Submit", "REJECTED", 422, cancellationToken);
                return FiscalisationOutcome.Rejected("STUB_REJECTED");
            default:
                await calls.Record(tenantId, Code, "fiscal.Submit", "ACCEPTED", 202, cancellationToken);
                return FiscalisationOutcome.Valid($"STUB-{document.DocumentNumber}", clock.UtcNow);
        }
    }
}

/// <summary>The stub tax authority's answer per tenant, for tests: it validates unless a test sets it to reject or to be unavailable.</summary>
public static class StubTaxAuthority
{
    public enum Mode
    {
        Validate,
        Reject,
        Unavailable,
    }

    private static readonly ConcurrentDictionary<Guid, Mode> Modes = new();

    public static Mode Answer(Guid tenantId) => Modes.GetValueOrDefault(tenantId, Mode.Validate);

    public static void Set(Guid tenantId, Mode mode) => Modes[tenantId] = mode;
}
