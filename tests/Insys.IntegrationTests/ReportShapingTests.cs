/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : IntegrationTests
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
using System.Text;
using System.Text.Json;
using Insys.BuildingBlocks.Contracts.Reports;
using Insys.Compliance.Application;

namespace Insys.IntegrationTests;

/// <summary>
/// The reports framework's shaping (Ade, 28 November 2026), with no database: PERSONAL columns are masked (OQ-206), money is totalled per
/// currency and never across, the CSV quotes what a spreadsheet would read as a formula, and a report that breaks the contract's rules
/// can't be declared.
/// </summary>
public sealed class ReportShapingTests
{
    private static readonly ReportDescriptor People = new("PEOPLE", "People", "Test", "Test",
        [new("month", "Month", ReportParameterKind.Month, true, "this-month")],
        [
            new("name", "Name", ReportColumnKind.Text, Classification: "PERSONAL"), new("amount", "Amount", ReportColumnKind.Money, "currency"),
            new("currency", "Currency", ReportColumnKind.Code), new("count", "Count", ReportColumnKind.Integer),
        ],
        [new("amount", ReportTotalKind.Sum), new("count", ReportTotalKind.Sum), new("name", ReportTotalKind.Count)]);

    private static readonly IReadOnlyList<IReadOnlyList<object?>> Rows =
    [
        ["=HYPERLINK(\"x\")", 10.50m, "ZAR", 1L], ["Two", 4.50m, "ZAR", 2L], ["Three", 7.00m, "USD", 3L],
    ];

    [Fact]
    public void APersonalColumn_IsMaskedInEveryRow_AndNamedAsMasked_OQ206()
    {
        var (rows, masked) = ReportShaping.Mask(People, Rows);
        masked.ShouldBe(["name"]);
        rows.Select(r => r[0]).ShouldAllBe(v => v == null);
        rows[0][1].ShouldBe(10.50m);
    }

    [Fact]
    public void MoneyIsTotalledPerCurrency_NeverAcrossCurrencies()
    {
        var totals = ReportShaping.Totals(People, Rows);
        totals.Where(t => t.Column == "amount").Select(t => (t.Currency, t.Value)).ShouldBe([("USD", 7.00m), ("ZAR", 15.00m)]);
        totals.Single(t => t.Column == "count").Value.ShouldBe(6m);
        totals.Single(t => t.Column == "name").Value.ShouldBe(3m);
    }

    [Fact]
    public void TheCsv_HasTheLabels_AndQuotesTextASpreadsheetWouldReadAsAFormula()
    {
        var stored = new StoredReportResult(StoredReportResult.Version, DateTimeOffset.UnixEpoch, new DateOnly(2026, 11, 29), new Dictionary<string, string>(),
            ["name", "amount", "currency", "count"], [.. Rows.Select(r => (IReadOnlyList<JsonElement>)[.. r.Select(v => JsonSerializer.SerializeToElement(v))])], [], []);
        var lines = Encoding.UTF8.GetString(ReportShaping.Csv(People, stored)).Split("\r\n");
        lines[0].ShouldBe("Name,Amount,Currency,Count");
        lines[1].ShouldBe("\"'=HYPERLINK(\"\"x\"\")\",10.50,ZAR,1");
    }

    [Theory]
    [InlineData("a money column without its currency column", "money column names its currency column")]
    [InlineData("a highly sensitive column", "isn't PUBLIC, INTERNAL, CONFIDENTIAL or PERSONAL")]
    [InlineData("a sum of text", "sums a column that isn't a number or money")]
    [InlineData("a lower-case code", "the code is 2 to 20")]
    public void AReportThatBreaksTheContractsRules_CantBeDeclared(string what, string refusal)
    {
        var broken = what switch
        {
            "a money column without its currency column" => People with { Columns = [new("amount", "Amount", ReportColumnKind.Money)], Totals = [] },
            "a highly sensitive column" => People with { Columns = [new("diagnosis", "Diagnosis", ReportColumnKind.Code, Classification: "HIGHLY_SENSITIVE")], Totals = [] },
            "a sum of text" => People with { Totals = [new("name", ReportTotalKind.Sum)] },
            _ => People with { Code = "people" },
        };
        Should.Throw<InvalidOperationException>(() => ReportDescriptors.Check([broken])).Message.ShouldContain(refusal);
        Should.NotThrow(() => ReportDescriptors.Check([People]));
    }
}
