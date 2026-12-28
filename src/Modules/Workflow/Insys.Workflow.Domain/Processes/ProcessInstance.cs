/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Workflow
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
using Insys.BuildingBlocks.Domain.Expressions;
using Insys.Workflow.Domain.Approvals;

namespace Insys.Workflow.Domain.Processes;

public enum ProcessStatus
{
    Running,
    Suspended,
    Completed,
    Cancelled,
}

public enum ProcessTrigger
{
    SuspendProcess,
    ResumeProcess,
    FinalTaskDone,
    CancelProcess,
}

/// <summary>A transition of a workflow definition: from a state to another, optionally guarded by a condition (ADR-008).</summary>
public sealed record TransitionDefinition(string From, string To, Expression? Guard);

/// <summary>
/// A version of workflow.cfg_workflow_definitions, as the process engine reads it. A process keeps the version it
/// started on (WFL-001). States come in order; the first is the initial state, and a state with no outgoing
/// transition is final.
/// </summary>
public sealed record ProcessDefinition(string ProcessCode, int Version, IReadOnlyList<string> States, IReadOnlyList<TransitionDefinition> Transitions,
    string? DomainValidation)
{
    public const int MaxStateLength = 20;

    public bool IsFinal(string state) => Transitions.All(t => t.From != state);

    public Result Validate()
    {
        if (States.Count == 0)
        {
            return Error.Validation(WorkflowErrorCodes.DefinitionInvalid, "A workflow definition needs at least one state.");
        }

        // process_instance.state is varchar(30) and holds "SUSPENDED:" (or another status) before the state (OQ-048).
        if (States.FirstOrDefault(s => s.Length > MaxStateLength) is { } longState)
        {
            return Error.Validation(WorkflowErrorCodes.DefinitionInvalid, $"State '{longState}' is longer than {MaxStateLength} characters.");
        }

        var unknown = Transitions.SelectMany(t => new[] { t.From, t.To }).FirstOrDefault(s => !States.Contains(s));
        return unknown is null
            ? Result.Success()
            : Error.Validation(WorkflowErrorCodes.DefinitionInvalid, $"Transition state '{unknown}' is not one of the definition's states.");
    }

    /// <summary>The task type for a state: "Pending approval" becomes PENDING_APPROVAL.</summary>
    public static string TaskTypeFor(string state) =>
        string.Concat(state.ToUpperInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')).Trim('_');
}

/// <summary>
/// Processes the platform defines in code rather than in workflow.cfg_workflow_definitions: one-step work items other
/// modules ask for through events. PARKED_DELIVERY is ADR-022's escalation of a parked delivery to a role.
/// </summary>
public static class BuiltInProcesses
{
    public static readonly ProcessDefinition ParkedDelivery = new("PARKED_DELIVERY", 1, ["RESOLVE", "RESOLVED"],
        [new TransitionDefinition("RESOLVE", "RESOLVED", null)], null);

    /// <summary>A review of configuration that could not be used (F009: a fraud indicator skipped on a claim).</summary>
    public static readonly ProcessDefinition ConfigurationReview = new("CONFIG_REVIEW", 1, ["REVIEW", "REVIEWED"],
        [new TransitionDefinition("REVIEW", "REVIEWED", null)], null);

    /// <summary>An approved claim payment whose automatic release was refused: a person puts it right, then releases it.</summary>
    public static readonly ProcessDefinition HeldClaimPayment = new("CLAIM_PAYMENT_HELD", 1, ["RESOLVE_HOLD", "RESOLVED"],
        [new TransitionDefinition("RESOLVE_HOLD", "RESOLVED", null)], null);

    /// <summary>A party registered through a portal matched an existing one: staff link the two or confirm a new party (external-user access §6).</summary>
    public static readonly ProcessDefinition PartyMatchReview = new("PARTY_MATCH_REVIEW", 1, ["REVIEW_MATCH", "REVIEWED"],
        [new TransitionDefinition("REVIEW_MATCH", "REVIEWED", null)], null);

    /// <summary>A zone and peril reached its aggregation alert level (GAP-051, F062): the underwriting role reviews its exposure.</summary>
    public static readonly ProcessDefinition AggregationReview = new("AGGREGATION_REVIEW", 1, ["REVIEW_EXPOSURE", "REVIEWED"],
        [new TransitionDefinition("REVIEW_EXPOSURE", "REVIEWED", null)], null);

    /// <summary>A General quote was referred: an underwriter whose authority covers it decides the referral (§7.4).</summary>
    public static readonly ProcessDefinition GeneralReferral = new("GENERAL_REFERRAL", 1, ["DECIDE_REFERRAL", "DECIDED"],
        [new TransitionDefinition("DECIDE_REFERRAL", "DECIDED", null)], null);

    /// <summary>An approval the requester asked for expired, or was withdrawn for them: they decide what to do next.</summary>
    public static readonly ProcessDefinition ApprovalFollowUp = new("APPROVAL_FOLLOW_UP", 1, ["FOLLOW_UP", "DONE"],
        [new TransitionDefinition("FOLLOW_UP", "DONE", null)], null);

    /// <summary>A screening hit waits for review (due diligence §4.3): a holder of PARTY_REVIEW_SCREENING_HIT decides it on the party.</summary>
    public static readonly ProcessDefinition DueDiligenceHitReview = new("DUE_DILIGENCE_HIT_REVIEW", 1, ["REVIEW_HITS", "REVIEWED"],
        [new TransitionDefinition("REVIEW_HITS", "REVIEWED", null)], null);

    /// <summary>A true sanctions match blocked a party (§4.3): compliance reports it to the FIC and decides whether to unblock. The compliance case.</summary>
    public static readonly ProcessDefinition DueDiligenceSanctionsMatch = new("DUE_DILIGENCE_SANCTIONS", 1, ["REPORT_AND_DECIDE", "DECIDED"],
        [new TransitionDefinition("REPORT_AND_DECIDE", "DECIDED", null)], null);

    /// <summary>A cleared party passed its review date (ongoing due diligence, §4.3): its due diligence is reviewed.</summary>
    public static readonly ProcessDefinition DueDiligenceReview = new("DUE_DILIGENCE_REVIEW", 1, ["REVIEW_DUE_DILIGENCE", "REVIEWED"],
        [new TransitionDefinition("REVIEW_DUE_DILIGENCE", "REVIEWED", null)], null);

    /// <summary>A membership suspended for unpaid contributions reached the end of its notice (F006): a person decides whether to terminate it.</summary>
    public static readonly ProcessDefinition HealthArrearsTermination = new("HEALTH_ARREARS_TERMINATION", 1, ["DECIDE_TERMINATION", "DECIDED"],
        [new TransitionDefinition("DECIDE_TERMINATION", "DECIDED", null)], null);

    /// <summary>A renewal review referred a renewal, or found it ineligible (Wave 4 §4.2): an underwriter with authority offers it or not.</summary>
    public static readonly ProcessDefinition GeneralRenewalReview = new("GENERAL_RENEWAL_REVIEW", 1, ["DECIDE_RENEWAL", "DECIDED"],
        [new TransitionDefinition("DECIDE_RENEWAL", "DECIDED", null)], null);

    /// <summary>F026: a retention case's owner works it: offers, the customer's answers, and the outcome; it closes with the case.</summary>
    public static readonly ProcessDefinition GeneralRetention = new("GENERAL_RETENTION", 1, ["KEEP_POLICY", "CLOSED"],
        [new TransitionDefinition("KEEP_POLICY", "CLOSED", null)], null);

    /// <summary>F028: a provider's month is past a measure's threshold: a person looks. It changes nothing about the provider by itself.</summary>
    public static readonly ProcessDefinition ProviderMeasureReview = new("HEALTH_PROVIDER_MEASURE_REVIEW", 1, ["REVIEW_MEASURE", "REVIEWED"],
        [new TransitionDefinition("REVIEW_MEASURE", "REVIEWED", null)], null);

    /// <summary>F037: a care plan's activity is past its date: the case manager follows it up.</summary>
    public static readonly ProcessDefinition CareActivityFollowUp = new("HEALTH_CARE_ACTIVITY_FOLLOW_UP", 1, ["FOLLOW_UP_CARE", "DONE"],
        [new TransitionDefinition("FOLLOW_UP_CARE", "DONE", null)], null);

    /// <summary>Wave 5a §4.7: a recovery uncollected for the tenant's period, or a member's overpayment: a person decides. It moves no money.</summary>
    public static readonly ProcessDefinition RecoveryReview = new("HEALTH_RECOVERY_REVIEW", 1, ["DECIDE_RECOVERY", "DECIDED"],
        [new TransitionDefinition("DECIDE_RECOVERY", "DECIDED", null)], null);

    public static readonly ProcessDefinition ProgrammeReview = new("HEALTH_PROGRAMME_REVIEW", 1, ["REVIEW_PROGRAMME", "REVIEWED"],
        [new TransitionDefinition("REVIEW_PROGRAMME", "REVIEWED", null)], null);

    public static readonly ProcessDefinition DataSubjectRequest = new("DATA_SUBJECT_REQUEST", 1, ["ANSWER_REQUEST", "ANSWERED"],
        [new TransitionDefinition("ANSWER_REQUEST", "ANSWERED", null)], null);

    public static readonly ProcessDefinition PartyRetentionReview = new("PARTY_RETENTION_REVIEW", 1, ["REVIEW_RETENTION", "REVIEWED"],
        [new TransitionDefinition("REVIEW_RETENTION", "REVIEWED", null)], null);

    /// <summary>DE-044: the requester is told how their request was decided (approved or rejected). Informational: it closes when they open or complete it.</summary>
    public static readonly ProcessDefinition ApprovalOutcome = new("APPROVAL_OUTCOME", 1, ["READ_OUTCOME", "READ"],
        [new TransitionDefinition("READ_OUTCOME", "READ", null)], null);

    /// <summary>
    /// DE-016, OQ-204 (Ade, 25 November 2026): someone else discarded the maker's static data draft, left untouched for the tenant's days. Informational:
    /// it tells the maker who, when and why (the process's notice), and closes when they open or complete it.
    /// </summary>
    public static readonly ProcessDefinition StaticDraftDiscarded = new("STATIC_DRAFT_DISCARDED", 1, ["READ_NOTICE", "READ"],
        [new TransitionDefinition("READ_NOTICE", "READ", null)], null);

    /// <summary>DE-015: an approved static data version or import waits for its maker to activate it; it closes when the version is in force.</summary>
    public static readonly ProcessDefinition StaticDataActivation = new("STATIC_DATA_ACTIVATE", 1, ["ACTIVATE_VERSION", "ACTIVATED"],
        [new TransitionDefinition("ACTIVATE_VERSION", "ACTIVATED", null)], null);

    /// <summary>DE-045, DE-029: an approved claim payment instruction waits to be released by someone other than its drafter; it closes when released.</summary>
    public static readonly ProcessDefinition ClaimPaymentRelease = new("CLAIM_PAY_RELEASE", 1, ["RELEASE_INSTRUCTION", "RELEASED"],
        [new TransitionDefinition("RELEASE_INSTRUCTION", "RELEASED", null)], null);

    /// <summary>DE-045: an approved payout batch waits to be released by someone other than its builder; it closes when released.</summary>
    public static readonly ProcessDefinition PayoutBatchRelease = new("PAYOUT_BATCH_RELEASE", 1, ["RELEASE_BATCH", "RELEASED"],
        [new TransitionDefinition("RELEASE_BATCH", "RELEASED", null)], null);

    /// <summary>DE-045: an approved provider payment run waits to be released; it closes when released.</summary>
    public static readonly ProcessDefinition PaymentRunRelease = new("PAYMENT_RUN_RELEASE", 1, ["RELEASE_RUN", "RELEASED"],
        [new TransitionDefinition("RELEASE_RUN", "RELEASED", null)], null);

    /// <summary>DE-045: an approved payout (refund, commission statement, redress, retry) waits for a payout batch; it closes when a batch takes it.</summary>
    public static readonly ProcessDefinition PayoutBatchBuild = new("PAYOUT_BATCH_BUILD", 1, ["BUILD_BATCH", "BATCHED"],
        [new TransitionDefinition("BUILD_BATCH", "BATCHED", null)], null);

    /// <summary>DE-045: an accepted Life or General proposal waits for its policy to be issued; it closes when the policy is issued.</summary>
    public static readonly ProcessDefinition PolicyIssue = new("POLICY_ISSUE", 1, ["ISSUE_POLICY", "ISSUED"],
        [new TransitionDefinition("ISSUE_POLICY", "ISSUED", null)], null);

    public static IReadOnlyList<ProcessDefinition> All { get; } =
    [
        ParkedDelivery, ConfigurationReview, HeldClaimPayment, PartyMatchReview, AggregationReview, ApprovalFollowUp, GeneralReferral, DueDiligenceHitReview,
        DueDiligenceSanctionsMatch, DueDiligenceReview, HealthArrearsTermination, GeneralRenewalReview, GeneralRetention, ProviderMeasureReview, CareActivityFollowUp,
        RecoveryReview, ProgrammeReview, DataSubjectRequest, PartyRetentionReview, ApprovalOutcome, StaticDataActivation, ClaimPaymentRelease, PayoutBatchRelease,
        PaymentRunRelease, PayoutBatchBuild, PolicyIssue, StaticDraftDiscarded,
    ];

    public static ProcessDefinition? Find(string processCode, int? version) =>
        All.FirstOrDefault(d => d.ProcessCode == processCode && (version is null || version == d.Version));
}

/// <summary>Where a new task goes and when it is due: from the task type, queue and SLA definitions in force.</summary>
public sealed record TaskRouting(string QueueCode, string? SlaCode, DateTimeOffset DueAt);

public enum TaskStatus
{
    Open,
    Completed,
    Cancelled,
}

/// <summary>Entity Task (workflow.task).</summary>
public sealed class ProcessTask : Entity<Guid>, ITenantScoped
{
    private ProcessTask()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid ProcessInstanceId { get; private set; }

    public string TaskType { get; private set; } = "";

    public string QueueCode { get; private set; } = "";

    public Guid? AssigneeId { get; private set; }

    public TaskStatus Status { get; private set; }

    public string? SlaCode { get; private set; }

    public DateTimeOffset DueAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>The state the task moved the process to, or ESCALATED_L{n} / CANCELLED.</summary>
    public string? Outcome { get; private set; }

    public long RowVersion { get; private set; }

    internal static ProcessTask Open(Guid processId, string taskType, TaskRouting routing) =>
        new() { Id = Guid.CreateVersion7(), ProcessInstanceId = processId, TaskType = taskType, QueueCode = routing.QueueCode, SlaCode = routing.SlaCode, DueAt = routing.DueAt };

    internal void Assign(Guid assigneeId) => AssigneeId = assigneeId;

    internal void Complete(string outcome, DateTimeOffset now)
    {
        Status = TaskStatus.Completed;
        Outcome = outcome;
        CompletedAt = now;
    }

    internal void Cancel(DateTimeOffset now)
    {
        Status = TaskStatus.Cancelled;
        Outcome = "CANCELLED";
        CompletedAt = now;
    }

    internal void Escalate(string queueCode, int level)
    {
        QueueCode = queueCode;
        AssigneeId = null;
        Outcome = $"ESCALATED_L{level}";
    }
}

/// <summary>Entity Timer (workflow.timer): an SLA deadline for an open task.</summary>
public sealed class ProcessTimer : Entity<Guid>, ITenantScoped
{
    private ProcessTimer()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid ProcessInstanceId { get; private set; }

    /// <summary>SLA. An SLA timer shares its task's id, as timer_type (varchar(20)) cannot hold a task reference (OQ-048).</summary>
    public string TimerType { get; private set; } = "";

    public DateTimeOffset FireAt { get; private set; }

    public DateTimeOffset? FiredAt { get; private set; }

    public long RowVersion { get; private set; }

    public const string SlaType = "SLA";

    public Guid TaskId => Id;

    internal static ProcessTimer Sla(Guid processId, Guid taskId, DateTimeOffset fireAt) =>
        new() { Id = taskId, ProcessInstanceId = processId, TimerType = SlaType, FireAt = fireAt };

    internal void Fire(DateTimeOffset now) => FiredAt = now;

    internal void Cancel(DateTimeOffset now) => FiredAt ??= now;
}

/// <summary>Entity CaseNote (workflow.case_note), kept against the process's business reference.</summary>
public sealed class CaseNote : Entity<Guid>, ITenantScoped
{
    private CaseNote()
    {
    }

    public Guid TenantId { get; private set; }

    public string BusinessRefType { get; private set; } = "";

    public Guid BusinessRefId { get; private set; }

    public Guid AuthorId { get; private set; }

    public string Note { get; private set; } = "";

    public long RowVersion { get; private set; }

    internal static CaseNote Write(string refType, Guid refId, Guid authorId, string note) =>
        new() { Id = Guid.CreateVersion7(), BusinessRefType = refType, BusinessRefId = refId, AuthorId = authorId, Note = note };
}

public sealed record SlaBreached(Guid ProcessInstanceId, Guid TaskId, string TaskType, string? SlaCode, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The ProcessInstance aggregate. Transitions follow the definition version the process started on (WFL-001); the
/// owning domain's validation is called before each transition (WFL-002, by the application); tasks can be
/// assigned, reassigned and escalated (WFL-003); state and timers are stored, so a process survives restarts (WFL-005).
/// </summary>
public sealed class ProcessInstance : AggregateRoot<Guid>
{
    public static readonly StateMachine<ProcessStatus, ProcessTrigger> Lifecycle = new StateMachine<ProcessStatus, ProcessTrigger>()
        .Allow(ProcessStatus.Running, ProcessTrigger.SuspendProcess, ProcessStatus.Suspended)
        .Allow(ProcessStatus.Suspended, ProcessTrigger.ResumeProcess, ProcessStatus.Running)
        .Allow(ProcessStatus.Running, ProcessTrigger.FinalTaskDone, ProcessStatus.Completed)
        .Allow(ProcessStatus.Running, ProcessTrigger.CancelProcess, ProcessStatus.Cancelled);

    private readonly List<ProcessTask> _tasks = [];
    private readonly List<ProcessTimer> _timers = [];
    private readonly List<CaseNote> _notes = [];

    private ProcessInstance()
    {
    }

    public string ProcessCode { get; private set; } = "";

    public int ProcessVersion { get; private set; }

    public string BusinessRefType { get; private set; } = "";

    public Guid BusinessRefId { get; private set; }

    /// <summary>
    /// F103 (scope batch 4, OQ-169): the process and its tasks follow the record they are about. False: a record type declared unscoped (a party, an
    /// operations queue), read by everyone with the permission. True: the record's product and node, or neither when the record was found in no scope or its
    /// type has no source, so only an unrestricted reader sees it (fail closed, OQ-176).
    /// </summary>
    public bool IsScoped { get; private set; }

    public string? ProductCode { get; private set; }

    public string? OrgNodeCode { get; private set; }

    /// <summary>False for a record scoped by product only (a product version, OQ-173): the reader's node scope doesn't apply.</summary>
    public bool OrgNodeApplies { get; private set; } = true;

    /// <summary>DE-045: the approval this process is the next step of, or that it tells its requester about; null for any other process.</summary>
    public Guid? ApprovalId { get; private set; }

    /// <summary>SRS-002: a person who may not work the task (the maker of a release step: the drafter or the builder). Null when anyone serving it may.</summary>
    public Guid? ExcludedUserId { get; private set; }

    /// <summary>For a "build a payout batch" step (DE-045): the batch's purpose and currency, so the task says which batch to build.</summary>
    public string? PayoutPurpose { get; private set; }

    public string? PayoutCurrency { get; private set; }

    /// <summary>
    /// What an informational task tells its assignee, as JSON (OQ-204: a discarded draft's table, code, version, who discarded it, when and why); null for
    /// any other process. Never holds medical or identity data.
    /// </summary>
    public string? Notice { get; private set; }

    /// <summary>The process tells its assignee something (OQ-204).</summary>
    public void Tell(string notice)
    {
        Notice = notice;
        MarkChanged();
    }

    /// <summary>The process follows an approval (DE-045, DE-044): the approval, who may not work it, and a payout batch's purpose and currency.</summary>
    public void Follow(Guid? approvalId, Guid? excludedUserId = null, string? payoutPurpose = null, string? payoutCurrency = null)
    {
        ApprovalId = approvalId;
        ExcludedUserId = excludedUserId;
        PayoutPurpose = payoutPurpose is null ? null : Guard.MaxLength(payoutPurpose, 20);
        PayoutCurrency = payoutCurrency is null ? null : Guard.MaxLength(payoutCurrency, 3);
        MarkChanged();
    }

    /// <summary>Whether the user may claim or complete the task: not the person the process excludes (SRS-002).</summary>
    public bool MayBeWorkedBy(Guid userId) => ExcludedUserId != userId;

    public void ScopeTo(string? productCode, string? orgNodeCode, bool orgNodeApplies = true)
    {
        IsScoped = true;
        ProductCode = productCode is null ? null : Guard.MaxLength(productCode, 15);
        OrgNodeCode = orgNodeCode is null ? null : Guard.MaxLength(orgNodeCode, 15);
        OrgNodeApplies = orgNodeApplies;
    }

    /// <summary>The definition state while running; SUSPENDED:{state}, COMPLETED:{state} or CANCELLED:{state} otherwise (state is varchar(30); OQ-048).</summary>
    public string State { get; private set; } = "";

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public IReadOnlyList<ProcessTask> Tasks => _tasks;

    public IReadOnlyList<ProcessTimer> Timers => _timers;

    /// <summary>Notes written since the process was loaded; the repository stores them (case_note is keyed by business reference, not process).</summary>
    public IReadOnlyList<CaseNote> NewNotes => _notes;

    public ProcessStatus Status => State.Split(':')[0] switch
    {
        "SUSPENDED" => ProcessStatus.Suspended,
        "COMPLETED" => ProcessStatus.Completed,
        "CANCELLED" => ProcessStatus.Cancelled,
        _ => ProcessStatus.Running,
    };

    /// <summary>The definition state, whatever the status.</summary>
    public string DefinitionState => State.Contains(':', StringComparison.Ordinal) ? State[(State.IndexOf(':', StringComparison.Ordinal) + 1)..] : State;

    public ProcessTask? OpenTask => _tasks.SingleOrDefault(t => t.Status == TaskStatus.Open);

    /// <summary>Command StartProcess, at the definition's first state, with its first task.</summary>
    public static Result<ProcessInstance> StartProcess(Guid id, ProcessDefinition definition, string businessRefType, Guid businessRefId,
        Func<string, TaskRouting> route, DateTimeOffset now)
    {
        var valid = definition.Validate();
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var process = new ProcessInstance
        {
            Id = Guard.NotEmpty(id),
            ProcessCode = definition.ProcessCode,
            ProcessVersion = definition.Version,
            BusinessRefType = Guard.MaxLength(Guard.NotNullOrWhiteSpace(businessRefType), 30),
            BusinessRefId = businessRefId,
            State = definition.States[0],
            StartedAt = now,
        };
        process.OpenTaskFor(definition.States[0], route);
        process.MarkChanged();
        return process;
    }

    /// <summary>Commands AssignTask and ReassignTask.</summary>
    public Result AssignTask(Guid taskId, Guid assigneeId)
    {
        var task = OpenTaskById(taskId);
        if (task.IsFailure)
        {
            return task.Error;
        }

        task.Value.Assign(assigneeId);
        MarkChanged();
        return Result.Success();
    }

    /// <summary>
    /// Command CompleteTask: moves the process to <paramref name="toState"/> along a transition of its definition version
    /// whose guard holds. Reaching a final state completes the process (transition "Final task done").
    /// </summary>
    public Result CompleteTask(Guid taskId, string toState, ProcessDefinition definition, IReadOnlyDictionary<string, object?> variables,
        Func<string, TaskRouting> route, DateTimeOffset now)
    {
        if (definition.ProcessCode != ProcessCode || definition.Version != ProcessVersion)
        {
            return Error.Conflict(WorkflowErrorCodes.DefinitionInvalid, "A process follows the definition version it started on (WFL-001).");
        }

        var task = OpenTaskById(taskId);
        if (task.IsFailure)
        {
            return task.Error;
        }

        var candidates = definition.Transitions.Where(t => t.From == State && t.To == toState).ToList();
        if (candidates.Count == 0)
        {
            return Error.Validation(WorkflowErrorCodes.TransitionNotDefined, $"The definition has no transition from {State} to {toState}.");
        }

        foreach (var candidate in candidates)
        {
            if (candidate.Guard is null)
            {
                return Move(task.Value, candidate.To, definition, route, now);
            }

            var guard = candidate.Guard.Evaluate(variables);
            if (guard.IsFailure)
            {
                return guard.Error;
            }

            if (guard.Value)
            {
                return Move(task.Value, candidate.To, definition, route, now);
            }
        }

        return Error.Validation(WorkflowErrorCodes.GuardFailed, $"The condition for {State} → {toState} does not hold.");
    }

    /// <summary>
    /// Command EscalateTask: the open task moves to the escalation target's queue, unassigned.
    /// TODO(spec): escalation rules name a target role, and tasks have a queue; the role code is used as the queue (OQ-049).
    /// </summary>
    public Result EscalateTask(Guid taskId, int level, string targetQueue, Guid? authorId, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(targetQueue) || targetQueue.Length > 20)
        {
            return Error.Validation(WorkflowErrorCodes.DefinitionInvalid, $"Escalation target '{targetQueue}' is not a queue code of up to 20 characters.");
        }

        var task = OpenTaskById(taskId);
        if (task.IsFailure)
        {
            return task.Error;
        }

        task.Value.Escalate(targetQueue, level);
        _notes.Add(CaseNote.Write(BusinessRefType, BusinessRefId, authorId ?? Guid.Empty, $"Task {task.Value.TaskType} escalated to level {level} ({targetQueue})."));
        MarkChanged();
        return Result.Success();
    }

    /// <summary>Fires the SLA timers that are due, raising SlaBreached for each (consumed by Workflow: EscalateTask).</summary>
    public void FireDueTimers(DateTimeOffset now)
    {
        foreach (var timer in _timers.Where(t => t.FiredAt is null && t.FireAt <= now))
        {
            timer.Fire(now);
            var task = _tasks.Single(t => t.Id == timer.TaskId);
            Raise(new SlaBreached(Id, task.Id, task.TaskType, task.SlaCode, now));
        }
    }

    public Result SuspendProcess() => ChangeStatus(ProcessTrigger.SuspendProcess, "SUSPENDED:" + State);

    public Result ResumeProcess() => ChangeStatus(ProcessTrigger.ResumeProcess, DefinitionState);

    public Result CancelProcess(DateTimeOffset now)
    {
        var result = ChangeStatus(ProcessTrigger.CancelProcess, "CANCELLED:" + State);
        if (result.IsSuccess)
        {
            OpenTask?.Cancel(now);
            foreach (var timer in _timers)
            {
                timer.Cancel(now);
            }

            EndedAt = now;
        }

        return result;
    }

    public void AddNote(Guid authorId, string note)
    {
        _notes.Add(CaseNote.Write(BusinessRefType, BusinessRefId, authorId, Guard.NotNullOrWhiteSpace(note)));
        MarkChanged();
    }

    private Result Move(ProcessTask task, string to, ProcessDefinition definition, Func<string, TaskRouting> route, DateTimeOffset now)
    {
        task.Complete(to, now);
        foreach (var timer in _timers.Where(t => t.TaskId == task.Id))
        {
            timer.Cancel(now);
        }

        State = to;
        if (definition.IsFinal(to))
        {
            var done = Lifecycle.Fire(Status, ProcessTrigger.FinalTaskDone);
            if (done.IsFailure)
            {
                return done.Error;
            }

            State = "COMPLETED:" + to;
            EndedAt = now;
        }
        else
        {
            OpenTaskFor(to, route);
        }

        MarkChanged();
        return Result.Success();
    }

    private void OpenTaskFor(string state, Func<string, TaskRouting> route)
    {
        var taskType = ProcessDefinition.TaskTypeFor(state);
        var routing = route(taskType);
        var task = ProcessTask.Open(Id, taskType, routing);
        _tasks.Add(task);
        if (routing.SlaCode is not null)
        {
            _timers.Add(ProcessTimer.Sla(Id, task.Id, routing.DueAt));
        }
    }

    private Result<ProcessTask> OpenTaskById(Guid taskId)
    {
        if (Status != ProcessStatus.Running)
        {
            return Error.Conflict(WorkflowErrorCodes.ProcessNotRunning, $"The process is {Status}.");
        }

        var task = _tasks.SingleOrDefault(t => t.Id == taskId);
        return task is null ? Error.NotFound(ErrorCodes.NotFound, "The task was not found.")
            : task.Status != TaskStatus.Open ? Error.Conflict(ErrorCodes.InvalidStateTransition, "The task is not open.")
            : task;
    }

    private Result ChangeStatus(ProcessTrigger trigger, string state)
    {
        var next = Lifecycle.Fire(Status, trigger);
        if (next.IsFailure)
        {
            return next.Error;
        }

        State = state;
        MarkChanged();
        return Result.Success();
    }
}
