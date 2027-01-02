/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing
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
namespace Insys.Billing.Domain.Billing;

/// <summary>The fiscal document types numbered in an unbroken sequence (X5, Ade's decisions of 2 January 2027; OQ-241).</summary>
public static class NumberedDocumentTypes
{
    public const string Invoice = "INVOICE";

    public const string CreditNote = "CREDIT_NOTE";

    /// <summary>A receipt, and the reversal of one: both are receipts, in one sequence.</summary>
    public const string Receipt = "RECEIPT";
}

/// <summary>
/// X5 (Ade, 2 January 2027; OQ-233 item 1.3): invoices, credit notes and receipts are numbered in an unbroken sequence per tenant, document
/// type and year, the counter taken inside the transaction that issues the document. A document asks for its number only once nothing can stop
/// it being issued, so a refusal takes none; a transaction that rolls back rolls its number back with it, so no number is skipped or shared.
/// </summary>
public interface IDocumentNumbers
{
    /// <summary>The next number of the document type in the year of <paramref name="issueDate"/>, the date the document is issued on.</summary>
    Task<string> Take(string documentType, DateOnly issueDate, CancellationToken cancellationToken);
}
