/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : General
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
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.General.Contracts;

namespace Insys.General.Application;

/// <summary>BR-137: the renewal invitations the member or broker still has to answer, as their portal read of renewals shows them.</summary>
public sealed class PortalRenewalAttention(IDispatcher dispatcher, ExecutionScope execution) : IPortalAttention
{
    private static readonly string[] Screens = ["CUSTOMER_PORTAL_GENERAL_RENEWALS", "BROKER_PORTAL_GENERAL_RENEWALS"];

    public async Task<PortalAttentionGroup?> Read(ExternalSubject who, int limit, CancellationToken cancellationToken)
    {
        // As the list endpoint decides: its portals, then one of its screens usable and its permission, whose record scope (F103) the read applies.
        if (who.Kind is not (ExternalSubject.Party or ExternalSubject.Intermediary)
            || ActingUser.Check(execution, GeneralPermissions.PolicyRead, Screens, isRead: true) is not null)
        {
            return null;
        }

        var read = await dispatcher.Query(new ListPortalRenewals(null, limit + 1, AwaitingAnswerOnly: true), cancellationToken);
        if (read.IsFailure)
        {
            return null;
        }

        return new PortalAttentionGroup("RENEWAL_TO_ANSWER", Screens,
            read.Value.Take(limit).Select(r => new PortalAttentionItem(r.Id, r.PolicyNumber, r.PeriodEnd)).ToList(), read.Value.Count > limit);
    }
}
