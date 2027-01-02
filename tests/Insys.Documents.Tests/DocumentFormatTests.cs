/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Documents.Tests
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
using System.Text.Json;
using Insys.Documents.Application;

namespace Insys.Documents.Tests;

/// <summary>
/// OQ-238 item 6 (Ade, 2 January 2027), NFR-022: a generated document prints amounts, dates, Yes and No and "Page n of m" in its language, as the console
/// does (D-36); and DOC-007: the clauses block prints the clauses it is given, each title and wording.
/// </summary>
public sealed class DocumentFormatTests
{
    private const char Narrow = '\u202f';

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static Dictionary<string, JsonElement> Data(string json) =>
        Json(json).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);

    [Theory]
    [InlineData("en", "250000.00", "250,000.00")]
    [InlineData("en", "-3050.5", "-3,050.5")]
    [InlineData("en", "12", "12")]
    [InlineData("fr", "250000.00", "250\u202f000,00")]
    [InlineData("fr", "-3050.50", "-3\u202f050,50")]
    [InlineData("fr-CI", "1000000", "1\u202f000\u202f000")]
    [InlineData("pt", "250000.00", "250\u00a0000,00")]
    [InlineData("pt", "-3050.50", "-3\u00a0050,50")]
    [InlineData("pt-PT", "1000000", "1\u00a0000\u00a0000")]
    public void AnAmount_IsGroupedAndPointedByTheDocumentsLanguage_WithTheDecimalsItWasSentWith_NFR022_OQ238(string language, string sent, string printed) =>
        DocumentFormats.For(language).Value(Json(sent)).ShouldBe(printed);

    [Theory]
    [InlineData("en", "2027-01-05", "5 Jan 2027")]
    [InlineData("en", "2026-10-25", "25 Oct 2026")]
    [InlineData("fr", "2027-01-05", "5 janv. 2027")]
    [InlineData("fr", "2027-08-31", "31 août 2027")]
    [InlineData("fr", "2027-13-01", "2027-13-01")]
    [InlineData("fr", "GP-2027-01", "GP-2027-01")]
    [InlineData("pt", "2027-02-05", "5 fev. 2027")]
    [InlineData("pt", "2027-03-31", "31 mar. 2027")]
    [InlineData("pt", "GP-2027-01", "GP-2027-01")]
    public void ABusinessDate_IsPrintedWithTheLanguagesMonths_AndAnyOtherStringAsItIs_NFR022_OQ238(string language, string sent, string printed) =>
        DocumentFormats.For(language).Value(Json($"\"{sent}\"")).ShouldBe(printed);

    [Fact]
    public void YesNoAndThePageNumbers_AreInTheDocumentsLanguage_AndALanguageWithoutAFormatsFile_PrintsAsEnglish_NFR022_OQ238()
    {
        var french = DocumentFormats.For("fr");
        (french.Value(Json("true")), french.Value(Json("false")), french.PageOf(2, 3)).ShouldBe(("Oui", "Non", "Page 2 sur 3"));
        var english = DocumentFormats.For("en");
        (english.Value(Json("true")), english.PageOf(2, 3)).ShouldBe(("Yes", "Page 2 of 3"));
        DocumentFormats.Languages.ShouldContain("fr", "French is a file beside English's (i18n/fr/document-formats.json)");

        // NFR-022: Portuguese is a file beside French's (i18n/pt/document-formats.json), added with no code; a language with none prints as English.
        var portuguese = DocumentFormats.For("pt");
        (portuguese.Value(Json("true")), portuguese.Value(Json("false")), portuguese.PageOf(2, 3)).ShouldBe(("Sim", "Não", "Página 2 de 3"));
        DocumentFormats.Languages.ShouldBe(["fr", "pt"], ignoreOrder: true);
        DocumentFormats.For("de").ShouldBeSameAs(DocumentFormats.English);
        DocumentFormats.For(null).ShouldBeSameAs(DocumentFormats.English);
    }

    [Fact]
    public void AFrenchTemplatesPlan_PrintsItsFieldsTablesAndPageNumbersInFrench_NFR022_OQ238()
    {
        var template = new TemplateDefinition("TPL-FR", 1, "fr", "POLICY_SCHEDULE", "document:x", ["period_start", "annual_premium", "coverages"]);
        var layout = TemplateLayouts.Parse(Json("""
            {"format":"layout/1","blocks":[
              {"type":"FIELDS","rows":[{"label":"Début","value":"{period_start}"},{"label":"Prime annuelle","value":"{annual_premium} {currency}"}]},
              {"type":"TABLE","source":"coverages","columns":[{"header":"Garantie","field":"coverage_code"},{"header":"Capital","field":"sum_insured","align":"RIGHT"}]}]}
            """)).Value;

        var plan = TemplateMerge.Plan(template, layout, Letterhead.None, Data("""
            {"period_start":"2027-02-01","annual_premium":3050.00,"currency":"ZAR","coverages":[{"coverage_code":"OWN_DAMAGE","sum_insured":250000.00}]}
            """)).Value;

        plan.Blocks[0].Rows.ShouldBe([("Début", "1 févr. 2027"), ("Prime annuelle", $"3{Narrow}050,00 ZAR")]);
        plan.Blocks[1].Cells!.Single().ShouldBe(["OWN_DAMAGE", $"250{Narrow}000,00"]);
        plan.Footer.PageLabel.ShouldBe("Page {0} sur {1}");
    }

    [Fact]
    public void APortugueseTemplatesPlan_PrintsItsFieldsTablesAndPageNumbersInPortuguese_NFR022()
    {
        const char Space = '\u00a0';
        var template = new TemplateDefinition("TPL-PT", 1, "pt", "POLICY_SCHEDULE", "document:x", ["period_start", "annual_premium", "coverages"]);
        var layout = TemplateLayouts.Parse(Json("""
            {"format":"layout/1","blocks":[
              {"type":"FIELDS","rows":[{"label":"Início","value":"{period_start}"},{"label":"Prémio anual","value":"{annual_premium} {currency}"}]},
              {"type":"TABLE","source":"coverages","columns":[{"header":"Cobertura","field":"coverage_code"},{"header":"Capital","field":"sum_insured","align":"RIGHT"}]}]}
            """)).Value;

        var plan = TemplateMerge.Plan(template, layout, Letterhead.None, Data("""
            {"period_start":"2027-08-01","annual_premium":3050.00,"currency":"ZAR","coverages":[{"coverage_code":"OWN_DAMAGE","sum_insured":250000.00}]}
            """)).Value;

        plan.Blocks[0].Rows.ShouldBe([("Início", "1 ago. 2027"), ("Prémio anual", $"3{Space}050,00 ZAR")]);
        plan.Blocks[1].Cells!.Single().ShouldBe(["OWN_DAMAGE", $"250{Space}000,00"]);
        plan.Footer.PageLabel.ShouldBe("Página {0} de {1}");
    }

    [Fact]
    public void TheClausesBlock_PrintsEachClausesTitleAndWording_ItsEmptyTextWhenThereAreNone_AndNothingWhenTheDocumentNamesNone_DOC007()
    {
        var template = new TemplateDefinition("TPL-CL", 1, "en", "POLICY_SCHEDULE", "document:x", []);
        var layout = TemplateLayouts.Parse(Json("""{"format":"layout/1","blocks":[{"type":"HEADING","text":"Clauses"},{"type":"CLAUSES","emptyText":"No clauses apply."}]}""")).Value;
        TemplateMerge.PrintsClauses(layout).ShouldBeTrue();

        var printed = TemplateMerge.Plan(template, layout, Letterhead.None, Data("{}"), [new PlannedClause("CL-1", "Tracker warranty", "A working tracker is fitted.")]).Value;
        printed.Blocks[1].Type.ShouldBe("CLAUSES");
        printed.Blocks[1].Rows.ShouldBe([("Tracker warranty", "A working tracker is fitted.")]);

        TemplateMerge.Plan(template, layout, Letterhead.None, Data("{}"), []).Value.Blocks[1].Text.ShouldBe("No clauses apply.");
        TemplateMerge.Plan(template, layout, Letterhead.None, Data("{}")).Value.Blocks.Count.ShouldBe(1, "a document whose data names no clauses (a Life or Health document) draws no clauses block");
    }
}
