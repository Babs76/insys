/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing.Tests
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
using System.Collections.Concurrent;
using Insys.Billing.Domain.Billing;

namespace Insys.Billing.Tests;

/// <summary>An in-memory counter per document type and year for domain tests (X5); the database's counter is tested in DocumentNumberingTests.</summary>
/// <param name="fiscalised">INT-009: the document types the test's jurisdiction fiscalises, through the STUB connector; none by default.</param>
internal sealed class TestNumbers(params string[] fiscalised) : IDocumentNumbers
{
    public static readonly TestNumbers Instance = new();

    public Task<FiscalisationRule?> Fiscalisation(string documentType, DateOnly issueDate, CancellationToken cancellationToken) =>
        Task.FromResult(fiscalised.Contains(documentType) ? new FiscalisationRule("XX", "STUB") : null);

    private readonly ConcurrentDictionary<(string Type, int Year), long> _last = new();

    /// <summary>How many times a number was asked for, so a test can check a refusal took none.</summary>
    public int Taken => (int)_last.Values.Sum();

    public Task<string> Take(string documentType, DateOnly issueDate, CancellationToken cancellationToken) =>
        Task.FromResult($"{Prefix(documentType)}-{issueDate.Year}-{_last.AddOrUpdate((documentType, issueDate.Year), 1, (_, last) => last + 1):000000}");

    private static string Prefix(string documentType) => documentType switch
    {
        NumberedDocumentTypes.CreditNote => "CRN",
        NumberedDocumentTypes.Receipt => "RCT",
        _ => "INV",
    };
}

internal static class CompletedTasks
{
    /// <summary>The result of a domain call that completed at once, as it does with <see cref="TestNumbers"/>.</summary>
    public static T Done<T>(this Task<T> task) =>
        task.IsCompletedSuccessfully ? task.Result : throw new InvalidOperationException("The domain call did not complete at once.");
}
