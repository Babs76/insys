/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Tests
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

namespace Insys.BuildingBlocks.Tests;

/// <summary>BR-133: an exported cell never runs as a formula in a spreadsheet, and an amount stays a number.</summary>
public sealed class CsvCellTests
{
    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("+27 82 000", "'+27 82 000")]
    [InlineData("-cmd", "'-cmd")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tTab", "'\tTab")]
    public void ACellThatStartsLikeAFormula_IsWrittenAsText_BR133(string value, string written) => CsvCell.Of(value).ShouldBe(written);

    [Theory]
    [InlineData("-12.50")]
    [InlineData("+5")]
    [InlineData("1304.35")]
    [InlineData("POL-1")]
    public void ANumberOrPlainText_IsLeftAsItIs_BR133(string value) => CsvCell.Of(value).ShouldBe(value);

    [Fact]
    public void ACellWithACommaQuoteOrLineBreak_IsQuoted_AndEmptyIsEmpty_BR133()
    {
        CsvCell.Of("Smith, J").ShouldBe("\"Smith, J\"");
        CsvCell.Of("say \"hi\"").ShouldBe("\"say \"\"hi\"\"\"");
        CsvCell.Of(null).ShouldBe("");
        CsvCell.Row("a", "=b", "-1").ShouldBe("a,'=b,-1");
    }
}
