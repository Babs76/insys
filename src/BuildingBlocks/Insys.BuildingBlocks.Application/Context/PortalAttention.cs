/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Application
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
namespace Insys.BuildingBlocks.Application.Context;

/// <summary>
/// BR-137: one kind of record a portal user should act on, answered by the module that owns it from its own portal read, so
/// the user sees here exactly what that read shows them. Identity's GetMyAttention gathers every module's answer.
/// </summary>
public interface IPortalAttention
{
    /// <summary>
    /// Up to <paramref name="limit"/> records, oldest first, and whether there are more; null when the user's kind or
    /// permissions don't reach the module's portal read (the read's own permission and portals).
    /// </summary>
    Task<PortalAttentionGroup?> Read(ExternalSubject who, int limit, CancellationToken cancellationToken);
}

/// <param name="Reference">The record's number as the user sees it (a policy, invoice or case number).</param>
/// <param name="Date">The date the user acts by, where the record has one: a renewal's period end, an invoice's due date.</param>
public sealed record PortalAttentionItem(Guid Id, string Reference, DateOnly? Date);

/// <param name="Kind">RENEWAL_TO_ANSWER, INVOICE_TO_PAY or CASE_AWAITING_YOU.</param>
/// <param name="ScreenCodes">The portal screens (function codes) that list these records, one per portal; the user must be able to use one.</param>
public sealed record PortalAttentionGroup(string Kind, IReadOnlyList<string> ScreenCodes, IReadOnlyList<PortalAttentionItem> Items, bool More);
