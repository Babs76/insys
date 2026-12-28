/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Identity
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
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;

namespace Insys.Identity.Application.Users;

/// <summary>One of the records a portal user should act on: its ID, its number as they see it, and the date they act by where it has one.</summary>
public sealed record AttentionItemView(Guid Id, string Reference, [property: AlwaysPresent] DateOnly? Date);

/// <summary>
/// One kind of record waiting for the user, on a screen they hold: up to five, oldest first. <c>more</c> says there are
/// others; the screen's list shows them all.
/// </summary>
/// <param name="Kind">RENEWAL_TO_ANSWER: a renewal offered on acceptance, not yet answered. INVOICE_TO_PAY: an invoice issued, part paid or
/// overdue. CASE_AWAITING_YOU: a complaint, enquiry or dispute waiting for the user's answer.</param>
/// <param name="FunctionCode">The portal screen of the user's menu that lists these records and opens each by its ID.</param>
public sealed record AttentionGroupView([property: OneOf("RENEWAL_TO_ANSWER", "INVOICE_TO_PAY", "CASE_AWAITING_YOU")] string Kind, [property: OneOf("CUSTOMER_PORTAL_GENERAL_RENEWALS",
        "BROKER_PORTAL_GENERAL_RENEWALS", "CUSTOMER_PORTAL_BILLING_INVOICES", "BROKER_PORTAL_BILLING_INVOICES", "CUSTOMER_PORTAL_CASES", "BROKER_PORTAL_CASES",
        "PROVIDER_PORTAL_DISPUTES")] string FunctionCode, IReadOnlyList<AttentionItemView> Items, bool More);

/// <summary>What needs the signed-in portal user's attention (BR-137): one group for each kind their portal reaches, empty when nothing waits.</summary>
public sealed record AttentionView(IReadOnlyList<AttentionGroupView> Groups);

/// <summary>Query GetMyAttention (BR-137, GAP-144).</summary>
public sealed record GetMyAttention : IQuery<AttentionView>;

/// <summary>
/// Each module answers for its own records from its own portal read, so an item appears here exactly when the user's list
/// shows it. A kind appears only on a screen the user may use now; a staff user has none.
/// </summary>
internal sealed class GetMyAttentionHandler(ExecutionScope scope, IEnumerable<IPortalAttention> sources) : IQueryHandler<GetMyAttention, AttentionView>
{
    internal const int Shown = 5;

    public async Task<Result<AttentionView>> Handle(GetMyAttention query, CancellationToken cancellationToken)
    {
        if (scope.External is not { } who)
        {
            return new AttentionView([]);
        }

        var groups = new List<AttentionGroupView>();
        foreach (var source in sources)
        {
            // The screen of the user's own portal (CUSTOMER_PORTAL_…, BROKER_PORTAL_…), and usable now where functions are checked, as the endpoints check them.
            if (await source.Read(who, Shown, cancellationToken) is not { } group
                || group.ScreenCodes.FirstOrDefault(code => code.StartsWith($"{who.ChannelAudience}_PORTAL_", StringComparison.Ordinal)
                    && (scope.Functions is not { } functions || functions.Usable.Contains(code))) is not { } screen)
            {
                continue;
            }

            groups.Add(new AttentionGroupView(group.Kind, screen, group.Items.Select(i => new AttentionItemView(i.Id, i.Reference, i.Date)).ToList(), group.More));
        }

        return new AttentionView(groups.OrderBy(g => g.Kind, StringComparer.Ordinal).ToList());
    }
}
