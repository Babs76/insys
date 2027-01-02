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
using Insys.BuildingBlocks.Contracts;

namespace Insys.BuildingBlocks.Application.Messaging;

/// <summary>
/// Thrown by a consumer when the tenant lacks configuration it needs, for example BILLING_FREQUENCY_NOT_IN_FORCE with
/// item MONTHLY. The delivery is parked instead of retried as a failure, and retried when configuration is published
/// (ADR-022). The code and item name configuration only, never a party or payload value.
/// </summary>
public sealed class PrerequisiteMissingException(string code, string? item = null)
    : Exception($"Prerequisite {code}{(item is null ? "" : " " + item)} is missing.")
{
    public string Code { get; } = code.Length <= 60 ? code : throw new ArgumentException("A prerequisite code is at most 60 characters.", nameof(code));

    /// <summary>The longest item kept (integration.parked_delivery.prerequisite_item, V0149): a grant not applied names two IDs.</summary>
    public const int ItemLength = 120;

    public string? Item { get; } = item is null || item.Length <= ItemLength ? item : item[..ItemLength];
}

/// <summary>
/// The prerequisite codes consumers park on (ADR-022), shared so that the operations view, alerts and escalation name
/// the same configuration the same way. The item names the code or key that is missing, never a party or payload value.
/// </summary>
public static class PrerequisiteCodes
{
    /// <summary>Item: the billing frequency code (billing.ref_billing_frequencies).</summary>
    public const string BillingFrequencyNotInForce = "BILLING_FREQUENCY_NOT_IN_FORCE";

    /// <summary>Item: the collection method code (billing.ref_collection_methods).</summary>
    public const string CollectionMethodNotInForce = "COLLECTION_METHOD_NOT_IN_FORCE";

    /// <summary>Item: the adjustment reason code (billing.ref_adjustment_and_reversal_reason_codes).</summary>
    public const string AdjustmentReasonNotInForce = "ADJUSTMENT_REASON_NOT_IN_FORCE";

    /// <summary>Item: product and document type ("GEN-MOTOR:POLICY_SCHEDULE"), or the template code.</summary>
    public const string DocumentTemplateNotInForce = "DOCUMENT_TEMPLATE_NOT_IN_FORCE";

    /// <summary>Item: the document category code, which is the template's document type ("CERTIFICATE"): no category in force (ADR-022, Ade, 18 November 2026).</summary>
    public const string DocumentCategoryNotInForce = "DOCUMENT_CATEGORY_NOT_IN_FORCE";

    /// <summary>Item: template and language ("TPL-1:en"): the template in force names a merge field the event doesn't give; a corrected version retries it.</summary>
    public const string DocumentTemplateFieldUnavailable = "DOCUMENT_TEMPLATE_FIELD_UNAVAILABLE";

    /// <summary>
    /// Item: the clause code, or code and language ("CL-TRACKER:fr"): a document prints a clause (DOC-007) that has no version in the clause library in
    /// force on the policy version's date, or no wording in the document's language; a library version that has it retries it.
    /// </summary>
    public const string ClauseWordingNotInForce = "CLAUSE_WORDING_NOT_IN_FORCE";

    /// <summary>
    /// Item: the document type ("PRO_FORMA_INVOICE"): the type is signed (DOC-005), and the tenant has no signing credential in force (or its key can't sign
    /// under it), so the document is not issued unsigned; an approved credential, or a setting that no longer signs the type, retries it.
    /// </summary>
    public const string DocumentSigningNotInForce = "DOCUMENT_SIGNING_NOT_IN_FORCE";

    /// <summary>
    /// Item: the premium frequency for Life (life.cfg_grace_period_rules), or product and frequency for General ("GEN-MOTOR:MONTHLY"): no grace rule in force,
    /// so arrears can't be recorded.
    /// </summary>
    public const string GraceRuleNotInForce = "GRACE_RULE_NOT_IN_FORCE";

    /// <summary>Item: the plan code (commission.cfg_commission_plans): an intermediary's assignment names a plan not in force on the invoice's date.</summary>
    public const string CommissionPlanNotInForce = "COMMISSION_PLAN_NOT_IN_FORCE";

    /// <summary>Item: the return code (reporting.cfg_regulatory_return_definitions): its field mapping is invalid or names what isn't in force.</summary>
    public const string ReturnMappingInvalid = "RETURN_MAPPING_INVALID";

    /// <summary>Item: plan and option ("PLAN/OPTION", health.cfg_plans_and_options): not in force on the date a benefit is read for.</summary>
    public const string PlanOptionNotInForce = "PLAN_OPTION_NOT_IN_FORCE";

    /// <summary>Item: the scheme number, or DEFAULT for an individual membership (health.cfg_contribution_grace_rules): no contribution grace rule in force.</summary>
    public const string ContributionGraceRuleNotInForce = "CONTRIBUTION_GRACE_RULE_NOT_IN_FORCE";

    /// <summary>Item: intermediary and product ("BRK-1:GEN-MOTOR"): the intermediary's product permission names no commission plan. A broker who earns none has a plan at rate 0.</summary>
    public const string CommissionPlanNotAssigned = "COMMISSION_PLAN_NOT_ASSIGNED";

    /// <summary>Item: product and treaty ("GEN-MOTOR:QS-2026"); no cession rule in force for a cession being recalculated.</summary>
    public const string CessionRuleNotInForce = "CESSION_RULE_NOT_IN_FORCE";

    /// <summary>Item: the facultative arrangement code that is no longer in force for a cession being recalculated.</summary>
    public const string FacultativeArrangementNotInForce = "FACULTATIVE_ARRANGEMENT_NOT_IN_FORCE";

    /// <summary>Item: the treaty code, or the error code when no single treaty is at fault.</summary>
    public const string TreatyNotApplicable = "TREATY_NOT_APPLICABLE";

    /// <summary>
    /// Item: index and date ("CPI:2027-01-01"). REI-007: a treaty's stability clause needs its index's value on the date (the treaty period's first day,
    /// or the date an occurrence was last paid), and the tenant has entered none dated on or before it (reinsurance.cfg_treaty_index_values).
    /// </summary>
    public const string TreatyIndexValueMissing = "TREATY_INDEX_VALUE_MISSING";

    /// <summary>
    /// Item: the business reference and note ("RI_ACCOUNT:RCN-2027-000001"). A reversal of a posted record (a reinsurance technical account's note) finds
    /// none of its journals to reverse, because the posting waits as a posting exception, or no open period covers the reversal's date; retried once it is
    /// posted or the period is open (FIN-003).
    /// </summary>
    public const string PostingNotReversible = "POSTING_NOT_REVERSIBLE";

    /// <summary>
    /// Item: connector and document number ("STUB:INV-2027-000001"). INT-009: the tax authority refused to validate a document sent for fiscalisation; the
    /// document stays pending. Once the cause is put right (the authority's registration, the tenant's details), a retry sends it again.
    /// </summary>
    public const string FiscalisationRejected = "FISCALISATION_REJECTED";

    /// <summary>Item: the connector code. INT-009: the connector could not reach the tax authority, or failed; the periodic retry sends the document again.</summary>
    public const string FiscalConnectorUnavailable = "FISCAL_CONNECTOR_UNAVAILABLE";

    /// <summary>
    /// Item: the connector code. INT-009: a fiscalisation rule names a connector the platform doesn't have, or the STUB connector in Production, where it
    /// is refused; a rule naming a connector that is available retries it.
    /// </summary>
    public const string FiscalConnectorNotConfigured = "FISCAL_CONNECTOR_NOT_CONFIGURED";

    /// <summary>
    /// Item: the invoice number. INT-009: a change would credit an invoice still pending fiscalisation (a cancellation's refund, say); it waits until the tax
    /// authority validated the invoice, and the periodic retry applies it then.
    /// </summary>
    public const string FiscalisationPending = "FISCALISATION_PENDING";

    /// <summary>Item: kind and code ("ELIGIBILITY:RS-REN"). A rule set asked for by a module (a renewal review) is not in force.</summary>
    public const string RuleSetNotInForce = "RULE_SET_NOT_IN_FORCE";

    /// <summary>Item: the realm (insys). Keycloak's admin API could not be reached or failed (keycloak-user-provisioning §4).</summary>
    public const string KeycloakUnavailable = "KEYCLOAK_UNAVAILABLE";

    /// <summary>Item: username or email. The realm already has a user with it, in another tenant; the operator resolves it.</summary>
    public const string KeycloakUserConflict = "KEYCLOAK_USER_CONFLICT";

    /// <summary>
    /// Item: Keycloak's reason (for example error-person-name-invalid-character). Keycloak refused the request itself (a 4xx
    /// that retrying cannot fix); the user's details are corrected, then the delivery is retried (BR-006).
    /// </summary>
    public const string KeycloakUserRefused = "KEYCLOAK_USER_REFUSED";

    /// <summary>Item: the realm. The user exists and is linked, but Keycloak could not send its invitation email.</summary>
    public const string KeycloakEmailUnsent = "KEYCLOAK_EMAIL_UNSENT";

    /// <summary>Item: the days overdue that no arrears ageing bucket (billing.cfg_arrears_ageing_buckets) covers, for example "1".</summary>
    public const string ArrearsAgeingBucketNotInForce = "ARREARS_AGEING_BUCKET_NOT_IN_FORCE";

    /// <summary>Item: the notification type code (communication.cfg_notification_types) a trigger asked for (communications §9).</summary>
    public const string NotificationTypeNotConfigured = "NOTIFICATION_TYPE_NOT_CONFIGURED";

    /// <summary>Item: type and channels ("PAYMENT_REMINDER:EMAIL,SMS"): no template in any language of the chain (communications §9).</summary>
    public const string NotificationTemplateNotInForce = "NOTIFICATION_TEMPLATE_NOT_IN_FORCE";

    /// <summary>Item: type and channels: no enabled provider for any channel the party's order allows (communications §9).</summary>
    public const string ChannelProviderNotConfigured = "CHANNEL_PROVIDER_NOT_CONFIGURED";

    /// <summary>
    /// Item: type and channel ("APPROVAL_REQUESTED:EMAIL"). X2: a queued notice to a staff user waits while Identity resolves no email address for the
    /// account (unknown in the tenant, not active, or no address). A notification's wait, not a parked delivery, so the record's other notices are not
    /// held behind it (OQ-240). Never the user's address.
    /// </summary>
    public const string UserEmailNotAvailable = "USER_EMAIL_NOT_AVAILABLE";

    /// <summary>
    /// Item: type and role ("APPROVAL_REQUESTED:CLAIMS_MANAGER"). OQ-232 slice 2: a queued notice to a role's queue address waits while the tenant has no
    /// queue address in force for the role (communication.cfg_staff_queue_addresses). A notification's wait, as for a staff user's address. Never the address.
    /// </summary>
    public const string StaffQueueAddressNotInForce = "STAFF_QUEUE_ADDRESS_NOT_IN_FORCE";

    /// <summary>
    /// Item: the approval type and ID ("PAYOUT_RELEASE:…"): the record would not take an approval's ending (rejected,
    /// expired, withdrawn). Parked and escalated rather than logged, so nothing waits for good (Wave 2 batch 1, D-5).
    /// </summary>
    public const string ApprovalEndingNotApplied = "APPROVAL_ENDING_NOT_APPLIED";

    /// <summary>
    /// Item: the approval type and ID. The record would not take a granted approval (it changed after it was submitted).
    /// Parked and escalated, never only logged; Workflow marks the approval not applied and tells the requester (D-5).
    /// </summary>
    public const string ApprovalNotApplied = "APPROVAL_NOT_APPLIED";

    /// <summary>Item: the case type. A case raised from an event whose type has no timelines in force (Wave 2 cases, addenda/cases.md §3).</summary>
    public const string CaseTimelineNotConfigured = "CASE_TIMELINE_NOT_CONFIGURED";

    /// <summary>
    /// Item: the stage kind (OPEN or WON, sales.cfg_pipeline_stages): no stage of that kind is in force, so a renewal can't enter the pipeline (SAL-005) or a
    /// linked quote's policy can't win its opportunity (SAL-002).
    /// </summary>
    public const string SalesStageNotInForce = "SALES_STAGE_NOT_IN_FORCE";

    /// <summary>Item: the JOB function (ADR-026 §2): the tenant switched it off, or the catalogue has it not in force. Enabling it retries the delivery.</summary>
    public const string FunctionDisabled = "FUNCTION_DISABLED";

    /// <summary>Item: the JOB function (ADR-026 §2): the tenant isn't entitled to its feature. Entitling the tenant retries the delivery.</summary>
    public const string FeatureNotEntitled = "FEATURE_NOT_ENTITLED";
}

public enum DeliveryStatus
{
    /// <summary>The consumer handled the event, or had already handled it (its inbox).</summary>
    Processed,

    /// <summary>The consumer's configuration is missing; the delivery is in the ledger.</summary>
    Parked,

    /// <summary>An earlier delivery for the same record to this consumer is parked or failing; this one waits behind it.</summary>
    Waiting,

    /// <summary>The ledger is already retrying, has resolved or has discarded this delivery.</summary>
    Skipped,

    /// <summary>The consumer failed; the delivery is retried with back-off.</summary>
    Failed,
}

/// <summary>One consumer's outcome for one event.</summary>
public sealed record ConsumerDelivery(string Consumer, DeliveryStatus Status, Exception? Error = null, string? Code = null, string? Item = null);

public enum LedgerStatus
{
    Parked,
    Waiting,
    Failing,
    Retrying,
    DeadLettered,
    Resolved,
    Discarded,
}

/// <summary>A delivery the ledger holds: one consumer and one event.</summary>
public sealed record LedgerEntry(string Consumer, Guid EventId, LedgerStatus Status)
{
    /// <summary>Whether a later delivery for the same record to the same consumer must wait behind this one.</summary>
    public bool Blocks => Status is LedgerStatus.Parked or LedgerStatus.Waiting or LedgerStatus.Failing or LedgerStatus.Retrying or LedgerStatus.DeadLettered;
}

/// <summary>
/// The record of deliveries that did not simply succeed (ADR-022): parked for missing configuration, waiting behind an
/// earlier delivery for the same record, or failing. Implemented by the Integration module (integration.parked_delivery);
/// without it, a missing prerequisite is retried as a failure and order per record is not kept.
/// </summary>
public interface IDeliveryLedger
{
    bool Enabled { get; }

    /// <summary>The open deliveries for the event's record (tenant, aggregate type and ID), and any for this event.</summary>
    Task<IReadOnlyList<LedgerEntry>> ForRecord(EventEnvelope envelope, CancellationToken cancellationToken);

    Task Park(EventEnvelope envelope, string consumer, string code, string? item, CancellationToken cancellationToken);

    Task Wait(EventEnvelope envelope, string consumer, CancellationToken cancellationToken);

    /// <param name="ledgerOwned">True when the ledger retries it (a released or retried delivery); false when the outbox does.</param>
    Task Failing(EventEnvelope envelope, string consumer, bool ledgerOwned, CancellationToken cancellationToken);

    Task Resolve(EventEnvelope envelope, string consumer, CancellationToken cancellationToken);

    /// <summary>
    /// Claims the record's earliest waiting delivery to the consumer, when nothing ahead of it still blocks, and marks it
    /// retrying. Null when there is none, or another instance has it.
    /// </summary>
    Task<EventEnvelope?> ClaimNextWaiting(Guid tenantId, string consumer, string aggregateType, Guid aggregateId, CancellationToken cancellationToken);

    /// <summary>The outbox gave up on the event: these consumers' failing deliveries are dead-lettered and still block.</summary>
    Task DeadLettered(EventEnvelope envelope, IEnumerable<string> consumers, CancellationToken cancellationToken);
}

/// <summary>No ledger: every delivery goes ahead, and a missing prerequisite is a failure.</summary>
public sealed class NoDeliveryLedger : IDeliveryLedger
{
    public bool Enabled => false;

    public Task<IReadOnlyList<LedgerEntry>> ForRecord(EventEnvelope envelope, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LedgerEntry>>([]);

    public Task Park(EventEnvelope envelope, string consumer, string code, string? item, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task Wait(EventEnvelope envelope, string consumer, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task Failing(EventEnvelope envelope, string consumer, bool ledgerOwned, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task Resolve(EventEnvelope envelope, string consumer, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<EventEnvelope?> ClaimNextWaiting(Guid tenantId, string consumer, string aggregateType, Guid aggregateId, CancellationToken cancellationToken) =>
        Task.FromResult<EventEnvelope?>(null);

    public Task DeadLettered(EventEnvelope envelope, IEnumerable<string> consumers, CancellationToken cancellationToken) => Task.CompletedTask;
}
