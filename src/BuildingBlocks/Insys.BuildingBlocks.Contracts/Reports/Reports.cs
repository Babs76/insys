/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Contracts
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
namespace Insys.BuildingBlocks.Contracts.Reports;

/// <summary>The kind of a report parameter, which says how the front end asks for it and how INSYS reads it.</summary>
public enum ReportParameterKind
{
    /// <summary>A business date, yyyy-MM-dd.</summary>
    Date,

    /// <summary>A month, yyyy-MM.</summary>
    Month,

    /// <summary>One of the values listed in <see cref="ReportParameter.Values"/>.</summary>
    Choice,

    /// <summary>Free text, such as a code; at most 100 characters.</summary>
    Text,
}

/// <summary>The kind of a report column, which says how its values are written and shown.</summary>
public enum ReportColumnKind
{
    Text,
    Code,
    Integer,
    Decimal,

    /// <summary>A money amount; its currency is in the column <see cref="ReportColumn.CurrencyColumn"/> of the same row.</summary>
    Money,

    /// <summary>A ratio as a decimal (0.25 is 25%).</summary>
    Percent,
    Date,
    Month,
}

/// <summary>How a column is totalled over the rows: money is always totalled per currency, never across currencies.</summary>
public enum ReportTotalKind
{
    Sum,
    Count,
}

/// <summary>
/// A report parameter. <paramref name="Default"/> is a value, or for a date or month one of: today, month-start, year-start (dates),
/// this-month, previous-month, year-start-month (months), all from the tenant's business date.
/// </summary>
public sealed record ReportParameter(string Name, string Label, ReportParameterKind Kind, bool Required, string? Default = null, IReadOnlyList<string>? Values = null);

/// <summary>
/// A report column. <paramref name="Classification"/> is the data classification (PUBLIC, INTERNAL, CONFIDENTIAL, PERSONAL): a PERSONAL
/// column's values are masked in every run, until who may see them is decided (OQ-206). HIGHLY_SENSITIVE columns are never declared.
/// </summary>
public sealed record ReportColumn(string Name, string Label, ReportColumnKind Kind, string? CurrencyColumn = null, string Classification = "INTERNAL");

public sealed record ReportTotal(string Column, ReportTotalKind Kind);

/// <summary>
/// What a report is, as its owning module declares it (Ade, 28 November 2026): its code (at most 20 characters), name, owning module,
/// parameters, columns and totals, and a note on what it covers (such as "General and Life only"). Whether a tenant's users may run or
/// export it comes from the tenant's report catalogue (reporting.cfg_report_catalogue_and_access_rules), not from here.
/// </summary>
public sealed record ReportDescriptor(string Code, string Name, string Module, string Description, IReadOnlyList<ReportParameter> Parameters,
    IReadOnlyList<ReportColumn> Columns, IReadOnlyList<ReportTotal> Totals, string? Coverage = null);

/// <summary>
/// One run's input: the parameters, validated and with their defaults resolved, the tenant's business date, and the most rows to return.
/// A module's report applies the caller's branch and product scope itself (F103), as its lists do, and returns at most
/// <paramref name="MaxRows"/> rows; returning that many tells the framework the result may be larger than the cap.
/// </summary>
public sealed record ReportQuery(Guid TenantId, DateOnly BusinessDate, IReadOnlyDictionary<string, string> Parameters, int MaxRows);

/// <summary>A report's rows: each row's values in the order of the descriptor's columns (string, long, decimal, DateOnly or null).</summary>
public sealed record ReportRows(IReadOnlyList<IReadOnlyList<object?>> Rows);

/// <summary>A report an owning module provides (Ade, 28 November 2026): registered in DI, run by the reports framework in Compliance.</summary>
public interface IReport
{
    ReportDescriptor Descriptor { get; }

    Task<ReportRows> Run(ReportQuery query, CancellationToken cancellationToken);
}
