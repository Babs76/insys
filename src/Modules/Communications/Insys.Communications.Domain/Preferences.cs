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
using Insys.BuildingBlocks.Domain;

namespace Insys.Communications.Domain;

/// <summary>A party opted out of a marketing type: Party records the consent withdrawal too (§4).</summary>
public sealed record MarketingOptedOut(Guid PartyId, string TypeCode, string ConsentPurpose, string CaptureChannel, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// A party's channels for one notification type, in order, or opted out (addenda/communications.md §4). A service
/// notice keeps at least one channel; only marketing can be opted out of (OQ-087).
/// </summary>
public sealed class NotificationPreference : AggregateRoot<Guid>
{
    private NotificationPreference()
    {
    }

    public Guid PartyId { get; private set; }

    public string TypeCode { get; private set; } = "";

    public IReadOnlyList<string> Channels { get; private set; } = [];

    public bool OptedOut { get; private set; }

    public static Result<NotificationPreference> Set(NotificationPreference? current, Guid partyId, string typeCode, string? consentPurpose,
        IReadOnlyCollection<string> allowedChannels, IReadOnlyList<string> channels, bool optedOut, string captureChannel, DateTimeOffset now)
    {
        if (optedOut && consentPurpose is null)
        {
            return Error.Validation(CommunicationErrorCodes.PreferenceNotAllowed, $"{typeCode} is a service notice: it keeps at least one channel and cannot be opted out of.");
        }

        if (!optedOut && channels.Count == 0)
        {
            return Error.Validation(CommunicationErrorCodes.PreferenceNotAllowed, "Name at least one channel, or opt out of a marketing type.");
        }

        if (channels.FirstOrDefault(c => !allowedChannels.Contains(c)) is { } notAllowed)
        {
            return Error.Validation(CommunicationErrorCodes.PreferenceNotAllowed, $"{typeCode} is not sent on {notAllowed}.");
        }

        if (channels.Distinct(StringComparer.Ordinal).Count() != channels.Count)
        {
            return Error.Validation(CommunicationErrorCodes.PreferenceNotAllowed, "A channel is named twice.");
        }

        var preference = current ?? new NotificationPreference { Id = Guid.CreateVersion7(), PartyId = Guard.NotEmpty(partyId), TypeCode = Guard.MaxLength(typeCode, 30) };
        if (optedOut && !preference.OptedOut)
        {
            preference.Raise(new MarketingOptedOut(preference.PartyId, preference.TypeCode, consentPurpose!, captureChannel, now));
        }

        preference.Channels = optedOut ? [] : [.. channels];
        preference.OptedOut = optedOut;
        preference.MarkChanged();
        return preference;
    }

    /// <summary>
    /// Party's consent ledger changed for the type's purpose (§4): withdrawn opts the party out, granted clears an opt-out,
    /// so the ledger and the preference never disagree. Nothing is announced: the ledger already knows.
    /// </summary>
    public static NotificationPreference? FollowConsent(NotificationPreference? current, Guid partyId, string typeCode, bool granted,
        IReadOnlyList<string> defaultChannels)
    {
        if (granted)
        {
            if (current is { OptedOut: true })
            {
                current.OptedOut = false;
                current.Channels = [.. defaultChannels];
                current.MarkChanged();
            }

            return current;
        }

        var preference = current ?? new NotificationPreference { Id = Guid.CreateVersion7(), PartyId = Guard.NotEmpty(partyId), TypeCode = Guard.MaxLength(typeCode, 30) };
        if (!preference.OptedOut)
        {
            preference.OptedOut = true;
            preference.Channels = [];
            preference.MarkChanged();
        }

        return preference;
    }

    /// <summary>
    /// The channels to try for this party: their order within the type's, or the type's when they named none it still
    /// has. Empty when they opted out.
    /// </summary>
    public static IReadOnlyList<string> Order(NotificationPreference? preference, IReadOnlyList<string> typeChannels)
    {
        if (preference is null)
        {
            return typeChannels;
        }

        if (preference.OptedOut)
        {
            return [];
        }

        var chosen = preference.Channels.Where(typeChannels.Contains).ToList();
        return chosen.Count > 0 ? chosen : [typeChannels[0]];
    }
}

/// <summary>
/// A staff user's choice for the emails of one notification type they may turn off (OQ-232 slice 2; <c>StaffEmailChoices</c>): off, nothing of the type
/// is queued for them by email; the inbox always shows the approval. A user with no choice gets the emails.
/// </summary>
public sealed class StaffEmailPreference : AggregateRoot<Guid>
{
    private StaffEmailPreference()
    {
    }

    public Guid UserId { get; private set; }

    public string TypeCode { get; private set; } = "";

    public bool EmailOn { get; private set; } = true;

    /// <param name="current">The user's choice for the type so far, or null.</param>
    /// <param name="mayTurnOff">The types a user may turn off; any other is refused (PREFERENCE_NOT_ALLOWED).</param>
    public static Result<StaffEmailPreference> Set(StaffEmailPreference? current, Guid userId, string typeCode, bool emailOn, IReadOnlyCollection<string> mayTurnOff)
    {
        if (!mayTurnOff.Contains(typeCode))
        {
            return Error.Validation(CommunicationErrorCodes.PreferenceNotAllowed, $"{typeCode} is not a notice a user may turn off by email.");
        }

        var preference = current ?? new StaffEmailPreference { Id = Guid.CreateVersion7(), UserId = Guard.NotEmpty(userId), TypeCode = Guard.MaxLength(typeCode, 30) };
        preference.EmailOn = emailOn;
        preference.MarkChanged();
        return preference;
    }
}

/// <summary>A portal user's device for push notifications (§3, §8). The token is kept encrypted and looked up by its hash.</summary>
public sealed class DeviceRegistration : AggregateRoot<Guid>
{
    private DeviceRegistration()
    {
    }

    public Guid UserId { get; private set; }

    public Guid PartyId { get; private set; }

    public string Platform { get; private set; } = "";

    public string TokenHash { get; private set; } = "";

    public byte[] TokenEnc { get; private set; } = [];

    public DateTimeOffset RegisteredAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static DeviceRegistration Register(Guid userId, Guid partyId, string platform, string tokenHash, byte[] tokenEnc, DateTimeOffset now)
    {
        var device = new DeviceRegistration
        {
            Id = Guid.CreateVersion7(),
            UserId = Guard.NotEmpty(userId),
            PartyId = Guard.NotEmpty(partyId),
            Platform = platform,
            TokenHash = tokenHash,
            TokenEnc = tokenEnc,
            RegisteredAt = now,
        };
        device.MarkChanged();
        return device;
    }

    public void Revoke(DateTimeOffset now)
    {
        RevokedAt ??= now;
        MarkChanged();
    }
}
