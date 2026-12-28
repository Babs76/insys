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
using Insys.Billing.Contracts;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;

namespace Insys.Billing.Application;

/// <summary>BR-137: the invoices still to pay (issued, part paid or overdue), as the member's or broker's portal read of invoices shows them.</summary>
public sealed class PortalInvoiceAttention(IDispatcher dispatcher, ExecutionScope execution) : IPortalAttention
{
    private static readonly string[] Screens = ["CUSTOMER_PORTAL_BILLING_INVOICES", "BROKER_PORTAL_BILLING_INVOICES"];

    public async Task<PortalAttentionGroup?> Read(ExternalSubject who, int limit, CancellationToken cancellationToken)
    {
        // As the list endpoint decides: its portals, then one of its screens usable and its permission, whose record scope (F103) the read applies.
        if (who.Kind is not (ExternalSubject.Party or ExternalSubject.Intermediary)
            || ActingUser.Check(execution, BillingPermissions.InvoiceRead, Screens, isRead: true) is not null)
        {
            return null;
        }

        var read = await dispatcher.Query(new ListPortalInvoices(null, limit + 1, UnpaidOnly: true), cancellationToken);
        if (read.IsFailure)
        {
            return null;
        }

        return new PortalAttentionGroup("INVOICE_TO_PAY", Screens,
            read.Value.Take(limit).Select(i => new PortalAttentionItem(i.Id, i.InvoiceNumber, i.DueDate)).ToList(), read.Value.Count > limit);
    }
}
