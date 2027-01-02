/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Communications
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
using Insys.BuildingBlocks.Application.Localisation;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.Communications.Contracts;
using Insys.Communications.Domain;
using Insys.Party.Contracts;

namespace Insys.Communications.Application;

/// <summary>
/// A notification to queue: what a trigger asks for (communications §1, §6). <paramref name="RecipientUserId"/> names a staff user instead of a party
/// (X2), and <paramref name="RecipientQueueRole"/> a role's queue address (OQ-232 slice 2); <paramref name="RecipientPartyId"/> is then
/// <see cref="Guid.Empty"/>.
/// </summary>
public sealed record NotificationRequest(string TypeCode, Guid RecipientPartyId, string SourceType, Guid SourceId, IReadOnlyDictionary<string, string> MergeValues,
    string? ProductCode = null, string? OrgNodeCode = null, Guid? RecipientUserId = null, string? RecipientQueueRole = null);

/// <summary>
/// Queues one notification for one trigger (addenda/communications.md §2–§5, §9). In order:
/// - one per event, type and recipient: a redelivered trigger queues nothing (INT-005);
/// - the type must be configured, or the trigger parks (NOTIFICATION_TYPE_NOT_CONFIGURED);
/// - marketing the party opted out of, or has not consented to, is recorded as SUPPRESSED_NO_CONSENT and never sent (§4);
/// - the channels are the party's order within the type's, kept to those with an enabled provider (or it parks:
///   CHANNEL_PROVIDER_NOT_CONFIGURED) and a template in a language of the chain (or it parks:
///   NOTIFICATION_TEMPLATE_NOT_IN_FORCE): the party's preferred language, the tenant default, then English.
/// A notice to a staff user (X2) is sent by email only, in the language of the user account (from Identity), the tenant default, then English; it has
/// no party preferences and is never marketing. Its address is not needed to queue it: the sending job asks Identity for it, and waits while it has none.
/// A user who turned a type's emails off (OQ-232 slice 2) gets none of it: nothing is queued. A notice to a role's queue address is sent by email in the
/// queue's language, the tenant default, then English; nobody turns it off. An approval email the tenant hasn't configured to send (its type, an email
/// provider or a template) is not queued, and doesn't park: the inbox shows the approval. Nor is a co-insurer's loss notice the tenant hasn't
/// configured (<see cref="NotificationTypes.SentOnlyIfConfigured"/>, GEN-011). The sending job sends it; nothing is sent here.
/// </summary>
public sealed class NotificationQueue(INotificationRepository notifications, ICommunicationCodes codes, IPartyLanguage languages, ILanguageSettings settings,
    IPartyConsent consent, Identity.Contracts.IUserEmailAddresses users, ITenantContext tenant, IBusinessDate businessDate, IClock clock)
{
    public async Task<Notification?> Queue(NotificationRequest request, Guid eventId, CancellationToken cancellationToken)
    {
        if (request.RecipientUserId is { } user && (user == Guid.Empty || request.RecipientPartyId != Guid.Empty || request.RecipientQueueRole is not null))
        {
            throw new ArgumentException("A notification request names a party, a staff user or a queue role: exactly one.", nameof(request));
        }

        if (request.RecipientQueueRole is { } role && (string.IsNullOrWhiteSpace(role) || request.RecipientPartyId != Guid.Empty))
        {
            throw new ArgumentException("A notification request names a party, a staff user or a queue role: exactly one.", nameof(request));
        }

        var requestKey = request.RecipientUserId is { } userId ? $"{eventId:N}:{request.TypeCode}:U{userId:N}"
            : request.RecipientQueueRole is { } queueRole ? $"{eventId:N}:{request.TypeCode}:Q{queueRole}"
            : $"{eventId:N}:{request.TypeCode}:{request.RecipientPartyId:N}";
        if (await notifications.Exists(requestKey, cancellationToken))
        {
            return null;
        }

        // OQ-232 slice 2: a user who turned this type's emails off gets none, and it never waits for configuration; the approval is still in their inbox.
        if (request.RecipientUserId is { } optedOut && StaffEmailChoices.UserMayTurnOff.Contains(request.TypeCode)
            && await notifications.StaffEmailPreference(optedOut, request.TypeCode, cancellationToken) is { EmailOn: false })
        {
            return null;
        }

        // OQ-232 slice 2 (TODO(spec), OQ-246 item 2.8): the approval emails are optional beside the inbox. One the tenant hasn't configured to send (its type,
        // an email provider or a template in force) is not queued, rather than parking a delivery for every approval while a tenant sets up.
        // GEN-011 (Ade's decisions record of 2 January 2027, row "228 slice 3"): the co-insurers' loss notices are turned off by not configuring them, so one
        // not configured is dropped, not parked (OQ-253 item 6).
        var optional = ((request.RecipientUserId is not null || request.RecipientQueueRole is not null) && StaffEmailChoices.UserMayTurnOff.Contains(request.TypeCode))
                       || NotificationTypes.SentOnlyIfConfigured.Contains(request.TypeCode);
        try
        {
            return await Queue(request, requestKey, cancellationToken);
        }
        catch (PrerequisiteMissingException) when (optional)
        {
            return null;
        }
    }

    private async Task<Notification?> Queue(NotificationRequest request, string requestKey, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var day = businessDate.Today;
        var now = clock.UtcNow;
        var type = await codes.Type(request.TypeCode, day, cancellationToken)
                   ?? throw new PrerequisiteMissingException(PrerequisiteCodes.NotificationTypeNotConfigured, request.TypeCode);
        if ((request.RecipientUserId is not null || request.RecipientQueueRole is not null) && type.IsMarketing)
        {
            throw new ArgumentException("Marketing is never sent to staff.", nameof(request));
        }

        if (request.RecipientQueueRole is { } queue)
        {
            // OQ-232 slice 2: the queue's address is read when sending (it waits while none is in force); its language now, for the template.
            var queueChain = LanguageChain.Chain((await codes.QueueAddress(queue, day, cancellationToken))?.Language, await settings.For(tenantId, cancellationToken));
            return await Channelled(requestKey, type, request, type.Channels.Where(c => c == Contracts.Channels.Email).ToList(), queueChain, day, now, cancellationToken);
        }

        if (request.RecipientUserId is { } staff)
        {
            var staffChain = LanguageChain.Chain((await users.Resolve(tenantId, staff, cancellationToken))?.PreferredLanguage, await settings.For(tenantId, cancellationToken));
            return await Channelled(requestKey, type, request, type.Channels.Where(c => c == Contracts.Channels.Email).ToList(), staffChain, day, now, cancellationToken);
        }

        var order = NotificationPreference.Order(await notifications.Preference(request.RecipientPartyId, type.TypeCode, cancellationToken), type.Channels);
        var chain = LanguageChain.Chain(await languages.PreferredLanguage(tenantId, request.RecipientPartyId, cancellationToken),
            await settings.For(tenantId, cancellationToken));

        if (type.IsMarketing && (order.Count == 0 || !await consent.IsGranted(tenantId, request.RecipientPartyId, type.ConsentPurpose!, cancellationToken)))
        {
            var suppressed = Create(requestKey, type, request, type.Channels, chain[0], now);
            suppressed.SuppressForConsent(now);
            return suppressed;
        }

        return await Channelled(requestKey, type, request, order, chain, day, now, cancellationToken);
    }

    /// <summary>The channels of the order with an enabled provider and a template in a language of the chain, or it parks; queued in the first such language.</summary>
    private async Task<Notification> Channelled(string requestKey, NotificationTypeDefinition type, NotificationRequest request, IReadOnlyList<string> order,
        IReadOnlyList<string> chain, DateOnly day, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var enabled = (await codes.Providers(day, cancellationToken)).Select(p => p.Channel).ToHashSet(StringComparer.Ordinal);
        var withProvider = order.Where(enabled.Contains).ToList();
        if (withProvider.Count == 0)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.ChannelProviderNotConfigured, Item(type.TypeCode, order));
        }

        var channels = new List<string>();
        string? language = null;
        foreach (var channel in withProvider)
        {
            foreach (var candidate in chain)
            {
                if (await codes.Template(type.TypeCode, channel, candidate, day, cancellationToken) is not null)
                {
                    channels.Add(channel);
                    language ??= candidate;
                    break;
                }
            }
        }

        if (channels.Count == 0)
        {
            throw new PrerequisiteMissingException(PrerequisiteCodes.NotificationTemplateNotInForce, Item(type.TypeCode, withProvider));
        }

        return Create(requestKey, type, request, channels, language!, now);
    }

    private Notification Create(string requestKey, NotificationTypeDefinition type, NotificationRequest request, IReadOnlyList<string> channels, string language,
        DateTimeOffset now)
    {
        var notification = Notification.Queue(Guid.CreateVersion7(), requestKey, type.TypeCode, type.Category, type.IsMarketing ? type.ConsentPurpose : null,
            request.RecipientUserId is null && request.RecipientQueueRole is null ? request.RecipientPartyId : null, request.SourceType, request.SourceId, request.ProductCode, request.OrgNodeCode,
            request.MergeValues, channels, language, now, request.RecipientUserId, request.RecipientQueueRole);
        notifications.Add(notification);
        return notification;
    }

    private static string Item(string typeCode, IEnumerable<string> channels) => $"{typeCode}:{string.Join(',', channels)}";
}

/// <summary>A module asked for a notification (communication.NotificationRequested, §1).</summary>
public sealed class QueueRequestedNotification(NotificationQueue queue, Workflow.Contracts.IClaimAppealRoutes appeals) : IIntegrationEventHandler<NotificationRequested>
{
    public async Task Handle(NotificationRequested requested, EventEnvelope envelope, CancellationToken cancellationToken) =>
        await queue.Queue(new NotificationRequest(requested.NotificationType, requested.RecipientPartyId, requested.SourceType, requested.SourceId,
            await WithAppealRoute(requested, cancellationToken), requested.ProductCode, requested.OrgNodeCode, requested.RecipientUserId, requested.RecipientQueueRole),
            envelope.EventId,
            cancellationToken);

    /// <summary>
    /// OQ-101, OQ-102: a claim decision's rights notice says where to take it, by the tenant's type: its dispute case type for
    /// claims names the route (the PPR and the ombud for an insurer, the Council for Medical Schemes for a scheme), the review
    /// and the ombud schemes. Nothing is added when the tenant has none in force; the template's own wording stands.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, string>> WithAppealRoute(NotificationRequested requested, CancellationToken cancellationToken)
    {
        if (requested.NotificationType != NotificationTypes.ClaimDecisionRights || !requested.SourceType.EndsWith("_CLAIM", StringComparison.Ordinal)
            || await appeals.For(requested.SourceType[..^"_CLAIM".Length], cancellationToken) is not { } route)
        {
            return requested.MergeValues;
        }

        var merge = new Dictionary<string, string>(requested.MergeValues, StringComparer.Ordinal) { [ClaimDecisionRightsFields.AppealRoute] = route.AppealRoute };
        if (route.ReviewOptions is { } review)
        {
            merge[ClaimDecisionRightsFields.ReviewOptions] = review;
        }

        if (route.OmbudDetails is { } ombud)
        {
            merge[ClaimDecisionRightsFields.OmbudDetails] = ombud;
        }

        return merge;
    }
}

/// <summary>
/// Consent withdrawn (§4): the party's queued marketing for that purpose is suppressed at once, and they are opted out of
/// the marketing types that need it, so their preferences show what Party records.
/// </summary>
public sealed class SuppressMarketingOnWithdrawal(INotificationRepository notifications, ICommunicationCodes codes, IBusinessDate businessDate, IClock clock)
    : IIntegrationEventHandler<ConsentWithdrawn>
{
    public async Task Handle(ConsentWithdrawn withdrawn, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        foreach (var notification in await notifications.QueuedMarketing(withdrawn.PartyId, withdrawn.PurposeCode, cancellationToken))
        {
            notification.SuppressForConsent(clock.UtcNow);
        }

        await ConsentPreferences.Follow(notifications, codes, businessDate.Today, withdrawn.PartyId, withdrawn.PurposeCode, granted: false, cancellationToken);
    }
}

/// <summary>Consent granted in Party (§4): an opt-out of the marketing types that need it is cleared. Only Party's consent opts a party in.</summary>
public sealed class ClearOptOutOnConsent(INotificationRepository notifications, ICommunicationCodes codes, IBusinessDate businessDate)
    : IIntegrationEventHandler<ConsentGranted>
{
    public Task Handle(ConsentGranted granted, EventEnvelope envelope, CancellationToken cancellationToken) =>
        ConsentPreferences.Follow(notifications, codes, businessDate.Today, granted.PartyId, granted.PurposeCode, granted: true, cancellationToken);
}

internal static class ConsentPreferences
{
    public static async Task Follow(INotificationRepository notifications, ICommunicationCodes codes, DateOnly day, Guid partyId, string purpose, bool granted,
        CancellationToken cancellationToken)
    {
        foreach (var type in (await codes.Types(day, cancellationToken)).Where(t => t.IsMarketing && t.ConsentPurpose == purpose))
        {
            var current = await notifications.Preference(partyId, type.TypeCode, cancellationToken);
            if (NotificationPreference.FollowConsent(current, partyId, type.TypeCode, granted, type.Channels) is { } preference && current is null)
            {
                notifications.Add(preference);
            }
        }
    }
}

/// <summary>The party is anonymised (POPIA): what was sent to them is blanked (§10).</summary>
public sealed class AnonymiseNotifications(INotificationRepository notifications) : IIntegrationEventHandler<PartyAnonymised>
{
    public async Task Handle(PartyAnonymised anonymised, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        foreach (var notification in await notifications.ForParty(anonymised.PartyId, cancellationToken))
        {
            notification.Anonymise();
        }
    }
}
