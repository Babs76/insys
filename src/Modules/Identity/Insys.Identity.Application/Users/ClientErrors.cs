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
using FluentValidation;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Domain;
using Microsoft.Extensions.Logging;

namespace Insys.Identity.Application.Users;

/// <summary>
/// BR-134: a client reports that one of its screens failed, so support can find it next to the requests it made. Codes only:
/// no free text, no stack trace and no personal data. Kept only in the API's log, with the caller's tenant and user ID.
/// </summary>
/// <param name="ErrorType">The kind of failure, as a code the client chooses (RENDER_ERROR, CHUNK_LOAD_FAILED).</param>
/// <param name="Screen">The screen that failed: its function code in the catalogue (PARTY_SEARCH), or the app's own route code where it has none.</param>
/// <param name="AppVersion">The client's build version (1.4.2, 2026.12.04+5c3e1a2).</param>
/// <param name="OccurredAt">When the client saw the failure, by its clock.</param>
/// <param name="LastCorrelationId">The X-Correlation-Id of the last response the client received before the failure, if any.</param>
public sealed record ReportClientError(string ErrorType, string Screen, string AppVersion, DateTimeOffset OccurredAt, Guid? LastCorrelationId) : ICommand<Unit>;

public sealed class ReportClientErrorValidator : AbstractValidator<ReportClientError>
{
    public ReportClientErrorValidator()
    {
        RuleFor(c => c.ErrorType).NotEmpty().Matches("^[A-Z][A-Z0-9_]{0,59}$").WithMessage("errorType must be a code of capital letters, digits and underscores (at most 60).");
        RuleFor(c => c.Screen).NotEmpty().Matches("^[A-Z][A-Z0-9_]{0,79}$").WithMessage("screen must be a code of capital letters, digits and underscores (at most 80).");
        RuleFor(c => c.AppVersion).NotEmpty().Matches("^[0-9A-Za-z][0-9A-Za-z.+_-]{0,39}$").WithMessage("appVersion must be a version of letters, digits and . + _ - (at most 40).");
        RuleFor(c => c.OccurredAt).NotEqual(default(DateTimeOffset)).WithMessage("occurredAt is required.");
    }
}

internal sealed class ReportClientErrorHandler(IExecutionContext execution, ITenantContext tenant, ILogger<ReportClientErrorHandler> logger) : ICommandHandler<ReportClientError, Unit>
{
    public Task<Result<Unit>> Handle(ReportClientError command, CancellationToken cancellationToken)
    {
        logger.LogWarning("Client error {ErrorType} on {Screen}, app {AppVersion}, at {OccurredAt}; last correlation {LastCorrelationId}; tenant {TenantId}, user {UserId}",
            command.ErrorType, command.Screen, command.AppVersion, command.OccurredAt, command.LastCorrelationId, tenant.RequireTenantId(), execution.ActorId);
        return Task.FromResult(Result.Success(Unit.Value));
    }
}
