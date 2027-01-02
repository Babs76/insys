/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Integration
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
using Insys.Integration.Contracts;

namespace Insys.Integration.Application.Fiscalisation;

/// <summary>A tax authority's answer to a document sent for fiscalisation (INT-009): validated with its fiscal reference, or rejected and why.</summary>
/// <param name="RejectionReason">The authority's reason, a code or short text about the document; never a party's details.</param>
public sealed record FiscalisationOutcome(bool Validated, string? FiscalReference, DateTimeOffset? FiscalisedAt, string? RejectionReason)
{
    public static FiscalisationOutcome Valid(string fiscalReference, DateTimeOffset fiscalisedAt) => new(true, fiscalReference, fiscalisedAt, null);

    public static FiscalisationOutcome Rejected(string reason) => new(false, null, null, reason);
}

/// <summary>
/// A tax authority connector (INT-008, INT-009): sends a document for fiscalisation and returns the authority's answer. Each real connector is built when a
/// tenant names its tax authority; today only <see cref="FiscalConnectors.Stub"/> exists. A connector that cannot reach the authority throws; the
/// delivery then parks and is retried (ADR-022).
/// </summary>
public interface IFiscalisationConnector
{
    /// <summary>The code fiscalisation rules name it by (billing.cfg_fiscalisation_rules.connector_code).</summary>
    string Code { get; }

    /// <summary>True for a stub, which sends nothing to a tax authority and is refused in Production.</summary>
    bool IsStub { get; }

    Task<FiscalisationOutcome> Submit(Guid tenantId, FiscalisationRequested document, CancellationToken cancellationToken);
}
