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
using Insys.BuildingBlocks.Domain;

namespace Insys.BuildingBlocks.Application.Messaging;

/// <summary>A request to change one aggregate. Runs in one transaction with the outbox.</summary>
public interface ICommand<TResult>;

/// <summary>
/// A command that is safe to send again: the pipeline retries it, from the start and in a new transaction, when it
/// meets a concurrent change (optimistic lock, duplicate key, serialization failure, deadlock), up to a small limit.
/// </summary>
public interface IRetryOnConflict;

/// <summary>
/// A command with If-Match whose conflict can be on another row than the versioned one, such as a duplicate key opening a record (BR-115).
/// It is retried too; each attempt checks If-Match again, so a changed version is still refused.
/// </summary>
public interface IRetryOnConflictWithIfMatch : IRetryOnConflict;

/// <summary>A command on an existing aggregate that carries the version from If-Match (DBA-011).</summary>
public interface IVersionedCommand
{
    long ExpectedVersion { get; }
}

/// <summary>Names the record a command's returned version is of, when it changes more than one of the same version with no id to tell them (a product version and its simulation runs).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class VersionOfAttribute(string table) : Attribute
{
    public string Table { get; } = table;
}

/// <summary>A command whose long result is the version of the one aggregate it changes; the pipeline fills it from the saved row.</summary>
public interface IReturnsSavedVersion;

/// <summary>
/// The If-Match a request carries for the aggregate its command changes (DBA-011; BR-031, BR-057, BR-064, BR-071), when its
/// endpoint takes it through <c>TakesIfMatch</c> rather than in the command. The unit of work compares it with the version
/// of the aggregate the command changed, as loaded, and refuses with 412 when they differ. Taken once, by the request's command.
/// </summary>
public sealed class RequestPreconditions
{
    private long? _expected;

    public void Expect(long version) => _expected = version;

    /// <summary>The expected version, cleared so a command the handler sends in turn is not held to it.</summary>
    public long? Take()
    {
        var expected = _expected;
        _expected = null;
        return expected;
    }
}

/// <summary>A request to read. Runs in a read-only transaction so row-level security applies.</summary>
public interface IQuery<TResult>;

public interface ICommandHandler<in TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    Task<Result<TResult>> Handle(TCommand command, CancellationToken cancellationToken);
}

public interface IQueryHandler<in TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    Task<Result<TResult>> Handle(TQuery query, CancellationToken cancellationToken);
}

/// <summary>Sends commands and queries to their handlers through the validation and transaction pipeline.</summary>
public interface IDispatcher
{
    Task<Result<TResult>> Send<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default);

    Task<Result<TResult>> Query<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default);
}

/// <summary>An empty success value for commands that return nothing.</summary>
public readonly record struct Unit
{
    public static readonly Unit Value = default;
}
