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
using Insys.BuildingBlocks.Contracts;

namespace Insys.Integration.Contracts;

/// <summary>The fiscal document types a tax authority validates (INT-009; billing.cfg_fiscalisation_rules.document_type).</summary>
public static class FiscalDocumentTypes
{
    public const string Invoice = "INVOICE";
    public const string CreditNote = "CREDIT_NOTE";

    /// <summary>A receipt, and a receipt's reversal.</summary>
    public const string Receipt = "RECEIPT";
}

/// <summary>The tax authority connectors Integration has (INT-008: each is built when a tenant names its tax authority).</summary>
public static class FiscalConnectors
{
    /// <summary>
    /// A stub, for tests and demonstrations: it validates every document with a made-up fiscal reference ("STUB-…") and sends nothing to a tax
    /// authority. Refused in Production: a document sent to it there parks (FISCAL_CONNECTOR_NOT_CONFIGURED).
    /// </summary>
    public const string Stub = "STUB";
}

/// <summary>
/// INT-009 (decision A-8): a module issued a document that the tax authority of <paramref name="Jurisdiction"/> must validate before it is final. Integration
/// sends it through the connector named and answers with <see cref="DocumentFiscalised"/>; a rejection or a connector failure parks the delivery and is
/// retried (ADR-022). Carries the document and its amounts only, never a party.
/// </summary>
/// <param name="Requester">The module that issued the document and waits for its validation, for example BILLING.</param>
/// <param name="DocumentType">INVOICE, CREDIT_NOTE or RECEIPT (<see cref="FiscalDocumentTypes"/>).</param>
/// <param name="CorrectsDocumentId">For a credit note, the invoice it corrects; for a receipt's reversal, the receipt it reverses.</param>
[IntegrationEvent("integration.FiscalisationRequested")]
public sealed record FiscalisationRequested(string Requester, string DocumentType, Guid DocumentId, string DocumentNumber, string Jurisdiction, string ConnectorCode,
    DateOnly IssueDate, string Currency, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, string? TaxCode, Guid? CorrectsDocumentId) : IIntegrationEvent;

/// <summary>INT-009: the tax authority validated a document sent for fiscalisation, with its fiscal reference; the requester makes the document final.</summary>
[IntegrationEvent("integration.DocumentFiscalised")]
public sealed record DocumentFiscalised(string Requester, string DocumentType, Guid DocumentId, string DocumentNumber, string ConnectorCode, string FiscalReference,
    DateTimeOffset FiscalisedAt) : IIntegrationEvent;
