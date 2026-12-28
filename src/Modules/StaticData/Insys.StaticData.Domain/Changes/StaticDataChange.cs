/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : StaticData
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

namespace Insys.StaticData.Domain.Changes;

/// <summary>
/// Change request states (sdm.change_request.status). The Draft state of domain-model.json is the draft row in the
/// owning module's table; a change request starts at submission.
/// </summary>
public enum ChangeStatus
{
    PendingApproval,
    Approved,
    Rejected,
    Active,
    Deprecated,
    Retired,
}

public enum ChangeTrigger
{
    ApproveChange,
    RejectChange,
    ActivateVersion,
    DeprecateCode,
    RetireCode,

    /// <summary>OQ-183 (Ade, 19 November 2026): a SETUP set's batch, approved but not in force, ends Rejected when its set is abandoned.</summary>
    AbandonSetup,
}

/// <param name="RecordRef">The JSON reference to the record version, as stored in change_request.after.</param>
public sealed record StaticDataChangeApproved(Guid ChangeRequestId, string RecordRef, Guid CheckerId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>The change needs a checker: Workflow is asked for an approval of this type (ADR-009).</summary>
public sealed record StaticDataApprovalNeeded(Guid ChangeRequestId, string ApprovalType, Guid MakerId, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record StaticDataChangeRejected(Guid ChangeRequestId, string RecordRef, Guid CheckerId, string Reason, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The StaticDataChange aggregate (sdm.change_request). Maker and checker differ for Tier 1 always, and for Tier 2
/// unless the tenant has switched it off (SDM-003); the database also refuses a checker equal to the maker. Changes
/// that need no checker (Tier 3, or Tier 2 with the setting off) are approved on submission with no checker. A change
/// that needs one is decided in Workflow: the approval is requested here and its outcome applied by ApproveChange or
/// RejectChange (ADR-009).
/// </summary>
public sealed class StaticDataChange : AggregateRoot<Guid>
{
    public static readonly StateMachine<ChangeStatus, ChangeTrigger> Lifecycle = new StateMachine<ChangeStatus, ChangeTrigger>()
        .Allow(ChangeStatus.PendingApproval, ChangeTrigger.ApproveChange, ChangeStatus.Approved)
        .Allow(ChangeStatus.PendingApproval, ChangeTrigger.RejectChange, ChangeStatus.Rejected)
        .Allow(ChangeStatus.Approved, ChangeTrigger.ActivateVersion, ChangeStatus.Active)
        .Allow(ChangeStatus.Approved, ChangeTrigger.AbandonSetup, ChangeStatus.Rejected)
        .Allow(ChangeStatus.Active, ChangeTrigger.DeprecateCode, ChangeStatus.Deprecated)
        .Allow(ChangeStatus.Deprecated, ChangeTrigger.RetireCode, ChangeStatus.Retired);

    private StaticDataChange()
    {
    }

    public string RequestNumber { get; private set; } = "";

    public string EntityCode { get; private set; } = "";

    /// <summary>"{code}@{version}", prefixed "G:" for a global row.</summary>
    public string RecordKey { get; private set; } = "";

    /// <summary>CREATE or UPDATE.</summary>
    public string Action { get; private set; } = "";

    public string? Before { get; private set; }

    /// <summary>A JSON reference to the record version (never its values; INT-007).</summary>
    public string After { get; private set; } = "{}";

    public Guid MakerId { get; private set; }

    public Guid? CheckerId { get; private set; }

    public ChangeStatus Status { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    public string Reason { get; private set; } = "";

    /// <summary>For an IMPORT change (BR-016): the import approved as one change.</summary>
    public Guid? ImportBatchId { get; private set; }

    /// <summary>For an IMPORT change: the hash of the import's lines when submitted, which the approval is bound to.</summary>
    public string? ImportHash { get; private set; }

    /// <summary>For a batch of a SETUP change set (AIA-086): the set, whose one approval decides it.</summary>
    public Guid? SetupSetId { get; private set; }

    public const string ImportAction = "IMPORT";

    public static string KeyFor(string code, int version, bool global) => $"{(global ? "G:" : "")}{code}@{version}";

    /// <summary>Command SubmitChange, from the owning module's StaticDataChangeSubmitted.</summary>
    public static StaticDataChange SubmitChange(Guid id, string entityCode, string recordKey, string action, string after, Guid makerId, DateOnly effectiveFrom,
        string reason, bool requiresChecker, string approvalType, DateTimeOffset now)
    {
        var change = new StaticDataChange
        {
            Id = Guard.NotEmpty(id),
            RequestNumber = References.Of("CR-", id, 19),
            EntityCode = Guard.MaxLength(Guard.NotNullOrWhiteSpace(entityCode), 40),
            RecordKey = Guard.MaxLength(Guard.NotNullOrWhiteSpace(recordKey), 120),
            Action = action,
            After = after,
            MakerId = makerId,
            EffectiveFrom = effectiveFrom,
            Reason = string.IsNullOrWhiteSpace(reason) ? "(no reason given)" : reason,
            Status = ChangeStatus.PendingApproval,
        };

        // Tier 3 is descriptive data "changed by one authorised maintainer" (static data specification §2); Tier 2 too when
        // the tenant has switched maker-checker off.
        if (!requiresChecker)
        {
            change.Status = ChangeStatus.Approved;
            change.Raise(new StaticDataChangeApproved(id, after, makerId, now));
        }
        else
        {
            change.Raise(new StaticDataApprovalNeeded(id, approvalType, makerId, change.Reason, now));
        }

        change.MarkChanged();
        return change;
    }

    /// <summary>
    /// Command SubmitImport (BR-016, signed off 27 October 2026): an import submitted as one change, from the owning module's
    /// StaticDataImportSubmitted. One approval of the table's tier decides every line, bound to the hash of the lines.
    /// </summary>
    public static StaticDataChange SubmitImport(Guid id, string entityCode, Guid batchId, string hash, string after, Guid makerId, DateOnly effectiveFrom,
        string reason, bool requiresChecker, string approvalType, DateTimeOffset now)
    {
        var change = SubmitChange(id, entityCode, References.Of("IB-", batchId, 19), ImportAction, after, makerId, effectiveFrom, reason,
            requiresChecker, approvalType, now);
        change.ImportBatchId = batchId;
        change.ImportHash = Guard.MaxLength(Guard.NotNullOrWhiteSpace(hash), 64);
        return change;
    }

    /// <summary>
    /// AIA-086: a batch of a SETUP change set, submitted as an import (BR-016) but with no approval of its own: it waits for the set's one approval, which
    /// approves it in the set's order (<see cref="ApproveChange"/>), or for the set's ending (<see cref="RejectChange"/>).
    /// </summary>
    public static StaticDataChange SubmitSetupBatch(Guid id, string entityCode, Guid batchId, string hash, string after, Guid makerId, DateOnly effectiveFrom, string reason,
        Guid setId)
    {
        var change = new StaticDataChange
        {
            Id = Guard.NotEmpty(id),
            RequestNumber = References.Of("CR-", id, 19),
            EntityCode = Guard.MaxLength(Guard.NotNullOrWhiteSpace(entityCode), 40),
            RecordKey = References.Of("IB-", batchId, 19),
            Action = ImportAction,
            After = after,
            MakerId = makerId,
            EffectiveFrom = effectiveFrom,
            Reason = string.IsNullOrWhiteSpace(reason) ? "(no reason given)" : reason,
            Status = ChangeStatus.PendingApproval,
            ImportBatchId = batchId,
            ImportHash = Guard.MaxLength(Guard.NotNullOrWhiteSpace(hash), 64),
            SetupSetId = Guard.NotEmpty(setId),
        };
        change.MarkChanged();
        return change;
    }

    /// <summary>
    /// Whether that checker's grant is already applied (the change was approved by them, and may be in force or deprecated
    /// since): a redelivery changes nothing.
    /// </summary>
    public bool ApprovalApplied(Guid checkerId) =>
        Status is not (ChangeStatus.PendingApproval or ChangeStatus.Rejected) && CheckerId == checkerId;

    /// <summary>Command ApproveChange (SDM-003), from Workflow's ApprovalGranted.</summary>
    public Result ApproveChange(Guid checkerId, bool requiresDifferentChecker, DateTimeOffset now)
    {
        if (checkerId == Guid.Empty)
        {
            return Error.Forbidden(ErrorCodes.Forbidden, "Changes are approved by an identified user.");
        }

        if (requiresDifferentChecker && checkerId == MakerId)
        {
            return MakerChecker.EnsureDifferentPeople(MakerId.ToString(), checkerId.ToString());
        }

        var result = Fire(ChangeTrigger.ApproveChange);
        if (result.IsSuccess)
        {
            CheckerId = checkerId == MakerId ? null : checkerId;
            Raise(new StaticDataChangeApproved(Id, After, checkerId, now));
        }

        return result;
    }

    /// <summary>
    /// Command RejectChange, from Workflow's ApprovalRejected: the owning module returns the version to draft. Every ending
    /// other than approval (rejected, expired, withdrawn) rejects it; an expired or withdrawn approval has no checker
    /// (Guid.Empty), so none is recorded.
    /// </summary>
    public Result RejectChange(Guid checkerId, string reason, DateTimeOffset now)
    {
        if (checkerId != Guid.Empty && checkerId == MakerId)
        {
            return Error.Forbidden(ErrorCodes.MakerCheckerSamePerson, "A change is rejected by a checker other than its maker.");
        }

        var result = Fire(ChangeTrigger.RejectChange);
        if (result.IsSuccess)
        {
            CheckerId = checkerId == Guid.Empty ? null : checkerId;
            Raise(new StaticDataChangeRejected(Id, After, checkerId, reason, now));
        }

        return result;
    }

    /// <summary>
    /// OQ-180: a batch of a SETUP change set abandoned before it was in force; its module discards its drafts. A pending batch is rejected (RejectChange). One
    /// approved but refused by its module goes from Approved to Rejected too (OQ-183, Ade, 19 November 2026), so the record says what happened. One in force
    /// isn't touched.
    /// </summary>
    public Result AbandonSetupBatch(Guid approvedBy, string reason, DateTimeOffset now)
    {
        if (SetupSetId is null)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "Only a SETUP change set's batch is abandoned with its set.");
        }

        if (Status == ChangeStatus.PendingApproval)
        {
            return RejectChange(approvedBy == MakerId ? Guid.Empty : approvedBy, reason, now);
        }

        if (Status != ChangeStatus.Approved)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, $"The batch is {Status}.");
        }

        var result = Fire(ChangeTrigger.AbandonSetup);
        if (result.IsSuccess)
        {
            Raise(new StaticDataChangeRejected(Id, After, approvedBy, reason, now));
        }

        return result;
    }

    /// <summary>Command ActivateVersion, from the owning module's StaticDataVersionActivated.</summary>
    public Result ActivateVersion() => Fire(ChangeTrigger.ActivateVersion);

    /// <summary>Command DeprecateCode, from the owning module's StaticDataCodeDeprecated.</summary>
    public Result DeprecateCode() => Fire(ChangeTrigger.DeprecateCode);

    /// <summary>Command RetireCode. No event reports retirement yet (OQ-028), so nothing calls it.</summary>
    public Result RetireCode() => Fire(ChangeTrigger.RetireCode);

    private Result Fire(ChangeTrigger trigger)
    {
        var next = Lifecycle.Fire(Status, trigger);
        if (next.IsFailure)
        {
            return next.Error;
        }

        Status = next.Value;
        MarkChanged();
        return Result.Success();
    }
}

public enum ImportStatus
{
    Submitted,
    Validating,
    Committed,
    Rejected,

    /// <summary>OQ-203 (Ade, 26 November 2026): committed, never submitted, then discarded as a whole; its lines no longer exist.</summary>
    Discarded,
}

/// <summary>Entity ImportError (sdm.import_error): one rejected line.</summary>
public sealed class ImportError : Entity<Guid>, ITenantScoped
{
    private ImportError()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid BatchId { get; private set; }

    public int LineNo { get; private set; }

    public string Field { get; private set; } = "";

    public string Message { get; private set; } = "";

    internal static ImportError Create(Guid batchId, int line, string field, string message) =>
        new() { Id = Guid.CreateVersion7(), BatchId = batchId, LineNo = line, Field = field.Length <= 60 ? field : field[..60], Message = message };
}

/// <summary>
/// The ImportBatch aggregate (sdm.import_batch): one bulk load, committed completely or not at all (SDM-012). The owning
/// module validates and commits in its own schema; this records the outcome it reports.
/// </summary>
public sealed class ImportBatch : AggregateRoot<Guid>
{
    private readonly List<ImportError> _errors = [];

    private ImportBatch()
    {
    }

    public string BatchNumber { get; private set; } = "";

    public string EntityCode { get; private set; } = "";

    public string FileRef { get; private set; } = "";

    public int RowCount { get; private set; }

    public int RejectedCount { get; private set; }

    public ImportStatus Status { get; private set; }

    public Guid SubmittedBy { get; private set; }

    /// <summary>DE-017: whether the import was of the table's platform-global rows; null for a batch recorded before V0163.</summary>
    public bool? Global { get; private set; }

    public IReadOnlyList<ImportError> Errors => _errors;

    /// <summary>Commands SubmitImport, ValidateImport and CommitImport, recorded together once the owning module has committed.</summary>
    public static ImportBatch CommitImport(Guid id, string entityCode, string fileRef, int rowCount, Guid submittedBy, bool? global = null) =>
        Create(id, entityCode, fileRef, rowCount, submittedBy, ImportStatus.Committed, global);

    /// <summary>Validating → Rejected on errors found: nothing was saved, and every rejected line is kept.</summary>
    public static ImportBatch RejectImport(Guid id, string entityCode, string fileRef, int rowCount, Guid submittedBy,
        IEnumerable<(int Line, string Field, string Message)> errors, bool? global = null)
    {
        var batch = Create(id, entityCode, fileRef, rowCount, submittedBy, ImportStatus.Rejected, global);
        foreach (var (line, field, message) in errors)
        {
            batch._errors.Add(ImportError.Create(id, line, field, message));
        }

        batch.RejectedCount = batch._errors.Select(e => e.LineNo).Distinct().Count();
        return batch;
    }

    /// <summary>OQ-203: Committed → Discarded, when the owning module discarded the import's lines (never submitted). Idempotent.</summary>
    public void Discard()
    {
        if (Status == ImportStatus.Committed)
        {
            Status = ImportStatus.Discarded;
            MarkChanged();
        }
    }

    private static ImportBatch Create(Guid id, string entityCode, string fileRef, int rowCount, Guid submittedBy, ImportStatus status, bool? global)
    {
        var batch = new ImportBatch
        {
            Id = id,
            BatchNumber = References.Of("IB-", id, 19),
            EntityCode = entityCode,
            FileRef = fileRef.Length <= 200 ? fileRef : fileRef[..200],
            RowCount = rowCount,
            SubmittedBy = submittedBy,
            Status = status,
            Global = global,
        };
        batch.MarkChanged();
        return batch;
    }
}

/// <summary>Whether a change at this tier needs a checker other than the maker (SDM-003).</summary>
public static class MakerCheckerPolicy
{
    public static bool RequiresChecker(int tier, bool tier2MakerChecker) => tier switch
    {
        1 => true,
        2 => tier2MakerChecker,
        _ => false,
    };
}

/// <summary>Switching Tier 2 maker-checker off waits for a second person: Workflow is asked for a Tier 1 approval (OQ-046).</summary>
public sealed record GovernanceChangeRequested(Guid SettingsId, Guid RequestedBy, string ApprovalType, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The tenant's static data governance settings (sdm.tenant_governance_setting). Proposed aggregate for SDM-003's
/// "unless the tenant switches it off": Tier 2 maker-checker is on by default, and Tier 1 cannot be switched off.
/// Switching Tier 2 off weakens control, so it is itself a Tier 1 change: it is held as pending until a second person
/// approves it in Workflow (OQ-046, V0013). Switching it on takes effect at once.
/// </summary>
public sealed class TenantGovernanceSettings : AggregateRoot<Guid>
{
    private TenantGovernanceSettings()
    {
    }

    public bool Tier2MakerChecker { get; private set; } = true;

    /// <summary>False while a switch-off waits for approval; null when nothing is pending.</summary>
    public bool? PendingTier2MakerChecker { get; private set; }

    public Guid? PendingRequestedBy { get; private set; }

    public DateTimeOffset? PendingRequestedAt { get; private set; }

    /// <summary>
    /// DE-016, OQ-204 (Ade, 25 November 2026): a draft untouched for this many days (24-hour periods) may be discarded by anyone holding
    /// its table's maintain function, with a reason. 7 unless the tenant changes it; at least 1 (V0159).
    /// </summary>
    public int StaleDraftDiscardDays { get; private set; } = DefaultStaleDraftDiscardDays;

    public const int DefaultStaleDraftDiscardDays = 7;

    /// <summary>The fewest days a tenant may set. TODO(spec): no other bound was given, upper or lower (OQ-204).</summary>
    public const int MinStaleDraftDiscardDays = 1;

    public static TenantGovernanceSettings Defaults(Guid id) => new() { Id = id };

    /// <summary>
    /// Sets the number of days after which someone other than its maker may discard a draft left untouched (OQ-204). It takes effect at
    /// once, as switching Tier 2 maker-checker on does: it opens no approval. TODO(spec): whether shortening it needs a second person (OQ-204).
    /// Returns false when nothing changed.
    /// </summary>
    public Result<bool> ChangeStaleDraftDiscardDays(int days)
    {
        if (days < MinStaleDraftDiscardDays)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "The number of days is at least 1.",
                new Dictionary<string, string[]> { ["staleDraftDiscardDays"] = [$"staleDraftDiscardDays is at least {MinStaleDraftDiscardDays}."] });
        }

        if (days == StaleDraftDiscardDays)
        {
            return false;
        }

        StaleDraftDiscardDays = days;
        MarkChanged();
        return true;
    }

    /// <summary>Switches Tier 2 maker-checker on at once, cancelling any pending switch-off. Returns false when nothing changed.</summary>
    public bool SwitchTier2On()
    {
        if (Tier2MakerChecker && PendingTier2MakerChecker is null)
        {
            return false;
        }

        Tier2MakerChecker = true;
        ClearPending();
        MarkChanged();
        return true;
    }

    /// <summary>Asks for Tier 2 maker-checker to be switched off. Nothing changes until the approval is granted.</summary>
    public Result<bool> RequestTier2Off(Guid requestedBy, string approvalType, DateTimeOffset now)
    {
        if (!Tier2MakerChecker)
        {
            return false;
        }

        if (PendingTier2MakerChecker is not null)
        {
            return Error.Conflict(StaticDataGovernanceCodes.ChangePending, "Switching Tier 2 maker-checker off is already waiting for approval.");
        }

        PendingTier2MakerChecker = false;
        PendingRequestedBy = requestedBy;
        PendingRequestedAt = now;
        Raise(new GovernanceChangeRequested(Id, requestedBy, approvalType, now));
        MarkChanged();
        return true;
    }

    /// <summary>
    /// Workflow's decision on the pending switch-off. The checker is never the requester (SRS-002). Every ending other
    /// than approval (rejected, expired, withdrawn) drops the pending change and the setting stays as it was.
    /// </summary>
    public Result DecidePending(bool approved, Guid checkerId)
    {
        if (PendingTier2MakerChecker is not { } pending || PendingRequestedBy is not { } requester)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "No governance change is waiting for approval.");
        }

        if (checkerId != Guid.Empty && checkerId == requester)
        {
            return MakerChecker.EnsureDifferentPeople(requester.ToString(), checkerId.ToString());
        }

        if (approved && checkerId == Guid.Empty)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "A governance change is approved by a checker.");
        }

        if (approved)
        {
            Tier2MakerChecker = pending;
        }

        ClearPending();
        MarkChanged();
        return Result.Success();
    }

    private void ClearPending()
    {
        PendingTier2MakerChecker = null;
        PendingRequestedBy = null;
        PendingRequestedAt = null;
    }
}

public static class StaticDataGovernanceCodes
{
    [ErrorCode(409, "error.static_data.governance_change_pending", Means = "A change to how static data is approved is already waiting for a decision.",
        Remedy = "Wait for that decision before asking for another.")]
    public const string ChangePending = "GOVERNANCE_CHANGE_PENDING";

    [ErrorCode(409, "error.static_data.setup_tenant_live", Means = "A setup change set is abandoned only while the organisation is being onboarded, and this one is live.",
        Remedy = "Correct a live organisation's configuration through ordinary changes, one table at a time.")]
    public const string SetupTenantLive = "SETUP_TENANT_LIVE";
}
