/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Party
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

namespace Insys.Party.Contracts;

/// <summary>What Party asks Workflow to approve (ADR-009, ADR-013).</summary>
public static class PartyApprovals
{
    public const string BankAccountBusinessRefType = "BANK_ACCOUNT";
    public const string BankAccountVerificationType = "BANK_ACCOUNT_VERIFICATION";

    /// <summary>A matched portal registration's resolution (external-user access §6); the business reference is the registration's party.</summary>
    public const string MatchBusinessRefType = "PARTY_MATCH";

    public const string MatchResolutionType = "PARTY_MATCH_RESOLUTION";

    /// <summary>A legal hold on the party search log (OQ-073); the business reference is the hold.</summary>
    public const string SearchLogHoldBusinessRefType = "SEARCH_LOG_HOLD";

    /// <summary>Releasing a legal hold needs a second person (OQ-111, 25 October 2026); the compliance officer is the checker.</summary>
    public const string LegalHoldReleaseType = "LEGAL_HOLD_RELEASE";

    /// <summary>
    /// A party's due diligence (addenda/due-diligence.md §4.3, §4.4): the business reference is the party. Each kind has its
    /// own reference type, since Workflow keeps one waiting approval per reference.
    /// </summary>
    public const string DueDiligenceBusinessRefType = "DUE_DILIGENCE";

    public const string RiskOverrideBusinessRefType = "DUE_DILIGENCE_RISK_OVERRIDE";

    public const string UnblockBusinessRefType = "DUE_DILIGENCE_UNBLOCK";

    /// <summary>OQ-126: enhanced due diligence is cleared by a holder of PARTY_APPROVE_ENHANCED_DD ("senior management", FICA s21F).</summary>
    public const string EnhancedDueDiligenceType = "DUE_DILIGENCE_ENHANCED";

    /// <summary>§4.4: an override of a party's risk class needs a second person.</summary>
    public const string RiskClassOverrideType = "DUE_DILIGENCE_RISK_OVERRIDE";

    /// <summary>§4.3: unblocking a party after a true sanctions match is privileged and needs a second person.</summary>
    public const string UnblockType = "DUE_DILIGENCE_UNBLOCK";
}

/// <summary>F059: a request came in; Workflow asks a person to deal with it by its due date. Names no party.</summary>
[IntegrationEvent("party.DataSubjectRequestReceived")]
public sealed record DataSubjectRequestReceived(Guid RequestId, string RequestNumber, DateOnly DueOn) : IIntegrationEvent;

/// <summary>F064: nothing keeps this party's data any more; Workflow asks a person whether to anonymise it.</summary>
[IntegrationEvent("party.PartyRetentionEnded")]
public sealed record PartyRetentionEnded(Guid PartyId) : IIntegrationEvent;

public static class PartyPermissions
{
    /// <summary>Health's clinical function, which an access export's health records need (Party doesn't reference Health).</summary>
    public const string ClinicalRead = "health_case.read_clinical";
    public const string BulkJobRead = "party_bulk_job.read";
    public const string BulkJobCreate = "party_bulk_job.create";

    /// <summary>A second person, before an export of personal data leaves.</summary>
    public const string BulkJobApprove = "party_bulk_job.approve";
    public const string DataSubjectRead = "data_subject_request.read";
    public const string DataSubjectCreate = "data_subject_request.create";
    public const string DataSubjectUpdate = "data_subject_request.update";

    /// <summary>A second person, before any export leaves or any deletion runs.</summary>
    public const string DataSubjectApprove = "data_subject_request.approve";

    public const string PartyRead = "party.read";

    /// <summary>Place and release legal holds on the party search access log (OQ-073).</summary>
    public const string SearchLogHold = "party_search_log.hold";
    public const string PartyCreate = "party.create";
    public const string PartyUpdate = "party.update";

    /// <summary>
    /// Deciding a portal registration's match (PARTY_MATCH_RESOLUTION in Workflow), and nothing else: the checker needs it, so deciding a match gives no
    /// party editing (DE-002, Ade, 25 November 2026). Proposing a resolution still needs party.update.
    /// </summary>
    public const string MatchResolve = "party.resolve_match";

    /// <summary>Merging and anonymising change or remove identity; they need their own permission (PTY-004, PTY-005).</summary>
    public const string PartyMerge = "party.merge";

    public const string PartyAnonymise = "party.anonymise";
    public const string BankAccountRead = "bank_account.read";
    public const string BankAccountCreate = "bank_account.create";

    /// <summary>The checker of a bank account's verification approval needs it (BANK_ACCOUNT_VERIFICATION in Workflow).</summary>
    public const string BankAccountVerify = "bank_account.verify";

    public const string ConsentRead = "consent.read";
    public const string ConsentUpdate = "consent.update";

    /// <summary>Due diligence (addenda/due-diligence.md §9): reading it is audited; hits are shown only with DueDiligenceReviewHit.</summary>
    public const string DueDiligenceRead = "due_diligence.read";

    public const string DueDiligenceCheck = "due_diligence.check";

    public const string DueDiligenceReviewHit = "due_diligence.review_hit";

    public const string DueDiligenceOverrideRisk = "due_diligence.override_risk";

    public const string DueDiligenceReport = "due_diligence.report";

    /// <summary>OQ-138: completing a party's periodic review (confirming its details are current, with a fresh screening).</summary>
    public const string DueDiligenceReview = "due_diligence.review";

    /// <summary>OQ-126, privileged: the approver of enhanced due diligence holds it.</summary>
    public const string DueDiligenceApproveEnhanced = "due_diligence.approve_enhanced";

    /// <summary>§4.3, privileged: asking to unblock a party, and approving it, need it.</summary>
    public const string DueDiligenceUnblock = "due_diligence.unblock";
}

/// <summary>Party events carry identifiers only, never personal data (INT-007).</summary>
/// <summary>
/// A party registered through a portal matched an existing one (identifier or close name with the same birth date): Workflow
/// opens a staff review task (PARTY_MATCH_REVIEW). The portal user was told only that the registration was received.
/// </summary>
[IntegrationEvent("party.PartyMatchReviewRequested")]
public sealed record PartyMatchReviewRequested(Guid PartyId, Guid MatchedPartyId) : IIntegrationEvent;

/// <summary>
/// A matched portal registration was resolved after a second person's approval (external-user access §6): LINK merged it
/// into the existing party (party.PartiesMerged follows), NEW confirmed it. Workflow closes the review task.
/// </summary>
[IntegrationEvent("party.PartyMatchResolved")]
public sealed record PartyMatchResolved(Guid PartyId, string Resolution, Guid? ExistingPartyId) : IIntegrationEvent;

[IntegrationEvent("party.PartyRegistered")]
public sealed record PartyRegistered(Guid PartyId, string Kind) : IIntegrationEvent;

/// <summary>An identity document was added to the party (F001): Party verifies it with the tenant's identity verification provider, if one is active.</summary>
[IntegrationEvent("party.PartyIdentifierAdded")]
public sealed record PartyIdentifierAdded(Guid PartyId, Guid IdentifierId) : IIntegrationEvent;

[IntegrationEvent("party.PartyDetailsChanged")]
public sealed record PartyDetailsChanged(Guid PartyId, string Part) : IIntegrationEvent;

[IntegrationEvent("party.PartiesMerged")]
public sealed record PartiesMerged(Guid SurvivorId, Guid MergedId) : IIntegrationEvent;

[IntegrationEvent("party.PartyAnonymised")]
public sealed record PartyAnonymised(Guid PartyId) : IIntegrationEvent;

[IntegrationEvent("party.ConsentGranted")]
public sealed record ConsentGranted(Guid PartyId, string PurposeCode) : IIntegrationEvent;

[IntegrationEvent("party.ConsentWithdrawn")]
public sealed record ConsentWithdrawn(Guid PartyId, string PurposeCode) : IIntegrationEvent;

/// <summary>A party's bank account was added (superseding another) or verified. Ids only; the details stay in the Party module.</summary>
[IntegrationEvent("party.PartyBankAccountChanged")]
public sealed record PartyBankAccountChanged(Guid PartyId, Guid BankAccountId, Guid? SupersededId, string Status) : IIntegrationEvent;

/// <summary>A bank account as other modules see it: whose, its status, the keyed hash of its number and the last four digits. Never the number.</summary>
public sealed record BankAccountRef(Guid Id, Guid PartyId, string Currency, string Status, string AccountNumberHash, string Last4)
{
    /// <summary>Verified and not superseded: payments may go to it.</summary>
    public bool IsPayable => Status == "ACTIVE";
}

/// <summary>Public query interface: a bank account by id, for the current tenant, on the Party module's own connection.</summary>
public interface IBankAccounts
{
    Task<BankAccountRef?> Get(Guid tenantId, Guid bankAccountId, CancellationToken cancellationToken);

    /// <summary>The party's current, verified (ACTIVE) account in the currency, if any.</summary>
    Task<BankAccountRef?> Current(Guid tenantId, Guid partyId, string currency, CancellationToken cancellationToken);
}

/// <summary>An account's details, decrypted, for a payment provider adapter only. Its text never shows them.</summary>
public sealed record PayeeAccountDetails(string AccountNumber, string BankCode, string? BranchCode, string AccountHolderName, string AccountType, string Currency)
{
    public override string ToString() => "PayeeAccountDetails { *** }";
}

/// <summary>
/// The one way to an account number in clear: for sending a payment to a provider, inside the Payments module's
/// provider adapter. Each read is audited by the caller (IAM-006).
/// </summary>
public interface IBankAccountDetails
{
    Task<PayeeAccountDetails?> ForPayment(Guid tenantId, Guid bankAccountId, CancellationToken cancellationToken);
}

/// <summary>Role codes other modules name (party.ref_party_role_types, global static data a platform operator maintains).</summary>
public static class PartyRoleCodes
{
    /// <summary>SAL-001: a prospect, kept apart from customers. Sales records a prospect only for a party that holds it.</summary>
    public const string Prospect = "PROSPECT";

    /// <summary>GEN-009 (A-001 design note (c)): another insurer sharing a General risk. General names only parties holding it as co-insurers.</summary>
    public const string CoInsurer = "CO_INSURER";
}

/// <summary>
/// Public query interface: an individual's date of birth, for age rules (Life entry ages, Health dependant age limits).
/// Only the date is returned (minimum necessary); null for an organisation or an unknown party.
/// </summary>
/// <summary>Public query interface: whether a party exists in the tenant and is not merged away (for linking an external user to it).</summary>
public interface IPartyDirectory
{
    Task<bool> Exists(Guid tenantId, Guid partyId, CancellationToken cancellationToken);

    /// <summary>Whether the party, not merged away, holds the role on the day in any domain and context (a prospect's PROSPECT role, SAL-001; a co-insurer's CO_INSURER role, GEN-009).</summary>
    Task<bool> HoldsRole(Guid tenantId, Guid partyId, string roleCode, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The party's country: of its latest open-ended address, else its nationality; null with neither.</summary>
    Task<string?> CountryOf(Guid tenantId, Guid partyId, CancellationToken cancellationToken);

    /// <summary>Who registered the party through a portal ("INTERMEDIARY:BRK-1"), if anyone (external-user access §3).</summary>
    Task<string?> RegisteredBy(Guid tenantId, Guid partyId, CancellationToken cancellationToken);

    /// <summary>The party a merged party was merged into (PTY-004), for example a portal registration linked after review (§6); null if it was not merged.</summary>
    Task<Guid?> MergedInto(Guid tenantId, Guid partyId, CancellationToken cancellationToken);

    /// <summary>The party's display name, for naming a payee to staff (BR-035); null for an unknown party.</summary>
    Task<string?> DisplayName(Guid tenantId, Guid partyId, CancellationToken cancellationToken);

    /// <summary>
    /// The display names and party numbers of the parties given, for naming policyholders in a list (BR-139). One read for the whole page; a party
    /// not found (or another tenant's) is absent from the result. It searches nothing: a search by name stays Party's own, logged search.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PartyLabel>> Labels(Guid tenantId, IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken);
}

/// <summary>A party's display name and party number (BR-139).</summary>
public sealed record PartyLabel(string DisplayName, string PartyNumber);

/// <summary>
/// Public query interface (BR-091; external-user access §2, §3): whether a party is one of a broker's clients, by the same rule as the broker portal's client list
/// (PortalPartyListClients): a party the broker or a sub-broker registered, or one that holds, or is quoted or proposed for, a policy under its codes, a merged
/// party as its survivor, never an anonymised one. The codes are the broker's own and its sub-brokers' (ExternalSubject.IntermediaryCodes).
/// </summary>
public interface IBrokerClients
{
    Task<bool> IsClient(Guid tenantId, IReadOnlyCollection<string> intermediaryCodes, Guid partyId, CancellationToken cancellationToken);
}

public interface IPersonFacts
{
    Task<DateOnly?> BirthDate(Guid tenantId, Guid partyId, CancellationToken cancellationToken);

    /// <summary>The individual's recorded gender code, for a preventive schedule's rule; null when none is recorded.</summary>
    Task<string?> GenderCode(Guid tenantId, Guid partyId, CancellationToken cancellationToken);
}

/// <summary>
/// Public query interface: an individual's preferred language, for choosing a document or notification language
/// (docs/specs/addenda/localisation.md §5); null for an organisation, an unknown party or none recorded.
/// </summary>
public interface IPartyLanguage
{
    Task<string?> PreferredLanguage(Guid tenantId, Guid partyId, CancellationToken cancellationToken);
}

/// <summary>
/// Public query interface: a party's primary contact for a channel type (EMAIL, MOBILE), for sending a notification
/// (addenda/communications.md §3). Read when sending and never copied; null when the party has none.
/// </summary>
public interface IPartyContacts
{
    Task<string?> Primary(Guid tenantId, Guid partyId, string channelType, CancellationToken cancellationToken);
}

/// <summary>What a customer segment selects by (SAL-009): the party's kind (INDIVIDUAL or ORGANISATION) and country, as <see cref="IPartyDirectory.CountryOf"/> reads it.</summary>
public sealed record PartySegmentFacts(string Kind, string? CountryCode);

/// <summary>
/// Public query interface (Sales segments and greetings, SAL-009, SAL-012): only the facts a segment selects by, for the parties that may be sent marketing: not merged
/// away, anonymised or deceased. A birth date never leaves Party: Sales asks only whose birthday a day is. One read per batch of parties.
/// </summary>
public interface IPartySegments
{
    /// <summary>The kind and country of each party given that may be sent marketing; any other is absent from the result.</summary>
    Task<IReadOnlyDictionary<Guid, PartySegmentFacts>> Facts(Guid tenantId, IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken);

    /// <summary>
    /// Which of the parties given, individuals that may be sent marketing, have their birthday on the day. One born on 29 February has it on 28 February in a
    /// common year.
    /// </summary>
    Task<IReadOnlySet<Guid>> BirthdaysOn(Guid tenantId, IReadOnlyCollection<Guid> partyIds, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>
/// Public query interface: whether a party's current consent for a purpose is granted (PTY-005: the latest record per
/// purpose is current). Marketing is sent only when it is (communications §4, POPIA s69).
/// </summary>
public interface IPartyConsent
{
    Task<bool> IsGranted(Guid tenantId, Guid partyId, string purposeCode, CancellationToken cancellationToken);

    /// <summary>The ID of the party's current consent record for the purpose when it grants it, else null: the proof of consent a marketing message keeps.</summary>
    Task<Guid?> GrantingRecord(Guid tenantId, Guid partyId, string purposeCode, CancellationToken cancellationToken);
}

/// <summary>The steps a due diligence gate covers (addenda/due-diligence.md §5).</summary>
public static class DueDiligenceSteps
{
    public const string Quote = "QUOTE";
    public const string Issue = "ISSUE";
    public const string Payout = "PAYOUT";
    public const string ClaimPayout = "CLAIM_PAYOUT";

    /// <summary>The domain of a payout whose domain is not known (a premium refund, case redress).</summary>
    public const string AnyDomain = "ANY";

    /// <summary>The reason a payout or claim payment is held while its payee is not cleared.</summary>
    public const string HeldReason = "DUE_DILIGENCE_NOT_CLEARED";
}

/// <summary>Whether a party is cleared for a step, and what is outstanding when not: check types and HIT_REVIEW, BLOCKED, SCREENING or ENHANCED_APPROVAL, never a hit.</summary>
public sealed record DueDiligenceAnswer(bool Cleared, IReadOnlyList<string> Outstanding)
{
    public static readonly DueDiligenceAnswer Yes = new(true, []);
}

/// <summary>
/// Public query interface (addenda/due-diligence.md §5, OQ-123): whether a party is cleared for a step in a domain, by
/// the tenant's gates (party.cfg_due_diligence_gates) when its gates apply. Read-only; a step it refuses is refused with
/// DUE_DILIGENCE_NOT_CLEARED (PORTAL_UNDER_REVIEW to a portal user), and a payout is held, not refused.
/// </summary>
public interface IDueDiligenceStatus
{
    Task<DueDiligenceAnswer> ClearedFor(Guid tenantId, Guid partyId, string step, string domain, CancellationToken cancellationToken);
}

/// <summary>
/// A party's due diligence changed: its status, or a screening ran, so a gated step may now pass (§5). Holders of payouts
/// held for it ask IDueDiligenceStatus again. Party and status only (§3).
/// </summary>
[IntegrationEvent("party.DueDiligenceChanged")]
public sealed record DueDiligenceChanged(Guid PartyId, string Status) : IIntegrationEvent;

/// <summary>A party's due diligence is cleared (§9). Party and status only.</summary>
[IntegrationEvent("party.DueDiligenceCleared")]
public sealed record DueDiligenceCleared(Guid PartyId, string Status) : IIntegrationEvent;

/// <summary>A true sanctions match blocked the party (§4.3): Workflow opens a compliance case. Party and status only.</summary>
[IntegrationEvent("party.DueDiligenceBlocked")]
public sealed record DueDiligenceBlocked(Guid PartyId, string Status) : IIntegrationEvent;

/// <summary>A cleared party passed its review date (§4.3): Workflow opens a review task. Party and status only.</summary>
[IntegrationEvent("party.DueDiligenceExpired")]
public sealed record DueDiligenceExpired(Guid PartyId, string Status) : IIntegrationEvent;

/// <summary>A screening hit waits for review (§4.3): Workflow opens DUE_DILIGENCE_HIT_REVIEW. Party and status only; the hit stays in Party.</summary>
[IntegrationEvent("party.DueDiligenceReferred")]
public sealed record DueDiligenceReferred(Guid PartyId, string Status) : IIntegrationEvent;
