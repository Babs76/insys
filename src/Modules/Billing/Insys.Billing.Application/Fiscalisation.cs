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
using Insys.Billing.Domain.Billing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.Integration.Contracts;

namespace Insys.Billing.Application;

/// <summary>
/// INT-009 (decision A-8; A-001 design note (e); OQ-233 slice 11; OQ-252): the tax authority validated one of Billing's documents that waited as pending
/// fiscalisation, and Integration says so. The document becomes final with its fiscal reference: an invoice is issued to the rest of the platform
/// (collected, posted, commission accrued), a credit note is issued (posted, its effects applied), a receipt's payer is told of it. Each validation is
/// applied once (the inbox, and the document's own state: a redelivery with the same reference changes nothing).
/// </summary>
public sealed class Fiscalisation(IBillingRepository billing, IReceiptRepository receipts, IBillingCodes codes, IBusinessDate businessDate, IClock clock) :
    IIntegrationEventHandler<DocumentFiscalised>
{
    /// <summary>What Billing names itself as when it asks for a document's fiscalisation.</summary>
    public const string Requester = "BILLING";

    public async Task Handle(DocumentFiscalised fiscalised, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (fiscalised.Requester != Requester)
        {
            return;
        }

        if (fiscalised.DocumentType == FiscalDocumentTypes.Receipt)
        {
            await Receipt(fiscalised, cancellationToken);
            return;
        }

        if (await billing.Invoice(fiscalised.DocumentId, cancellationToken) is not { } document)
        {
            throw new InvalidOperationException($"Document {fiscalised.DocumentNumber} was fiscalised, but Billing has no such invoice or credit note.");
        }

        var account = await billing.Account(document.BillingAccountId, cancellationToken)
            ?? throw new InvalidOperationException($"{document.InvoiceNumber}'s billing account was not found.");
        (string ReasonCode, decimal Outstanding)? corrected = null;
        if (document.DocumentType == DocumentType.CreditNote)
        {
            var invoice = document.ReversesInvoiceId is { } invoiceId ? await billing.Invoice(invoiceId, cancellationToken) : null;
            var adjustment = invoice?.Adjustments.SingleOrDefault(a => a.CreditNoteId == document.Id)
                ?? throw new InvalidOperationException($"Credit note {document.InvoiceNumber} names no adjustment of the invoice it corrects.");
            corrected = (adjustment.ReasonCode, invoice!.Outstanding);
        }

        // As when it was issued: the account's collection method's payment method, for Payments to collect with.
        var paymentMethod = await codes.PaymentMethodOf(account.CollectionMethod, businessDate.Today, cancellationToken) ?? account.CollectionMethod;
        var result = document.Fiscalised(fiscalised.ConnectorCode, fiscalised.FiscalReference, fiscalised.FiscalisedAt, account.PayerPartyId, paymentMethod, corrected, clock.UtcNow);
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"{document.InvoiceNumber} could not be made final: {result.Error!.Code}.");
        }
    }

    private async Task Receipt(DocumentFiscalised fiscalised, CancellationToken cancellationToken)
    {
        if (await receipts.FiscalisationOf(fiscalised.DocumentId, cancellationToken) is { } known)
        {
            if (known.FiscalReference != fiscalised.FiscalReference)
            {
                throw new InvalidOperationException($"Receipt {fiscalised.DocumentNumber} was already validated with another fiscal reference.");
            }

            return;
        }

        var receipt = await receipts.Receipt(fiscalised.DocumentId, cancellationToken)
            ?? throw new InvalidOperationException($"Receipt {fiscalised.DocumentNumber} was fiscalised, but Billing has no such receipt.");
        var validation = ReceiptFiscalisation.Record(receipt, fiscalised.ConnectorCode, fiscalised.FiscalReference, fiscalised.FiscalisedAt, clock.UtcNow);
        if (validation.IsFailure)
        {
            throw new InvalidOperationException($"Receipt {receipt.ReceiptNumber} could not be made final: {validation.Error!.Code}.");
        }

        receipts.Add(validation.Value);
    }
}
