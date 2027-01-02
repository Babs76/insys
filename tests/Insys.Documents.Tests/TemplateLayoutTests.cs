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
using Insys.Documents.Domain.Documents;

namespace Insys.Documents.Tests;

/// <summary>DOC-005: the layout format (A-001 design note (i)) and merging data into it, without a database or a PDF.</summary>
public sealed class TemplateLayoutTests
{
    private static readonly TemplateDefinition Template = new("TPL-T", 2, "en", "POLICY_SCHEDULE", "document:x", ["policy_number", "coverages"]);

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static TemplateLayout Layout(string blocks) =>
        TemplateLayouts.Parse(Json($$"""{"format":"layout/1","header":{"logo":true,"letterhead":true},"blocks":[{{blocks}}]}""")).Value;

    private static Dictionary<string, JsonElement> Data(string json) =>
        Json(json).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);

    [Fact]
    public void ALayout_NamesTheFieldsItNeeds_ThoseOnlyOptionalBlocksUse_AndEachListsItemFields_DOC005()
    {
        var layout = Layout("""
            {"type":"HEADING","text":"Schedule {policy_number}"},
            {"type":"TABLE","source":"coverages","columns":[{"header":"Cover","field":"coverage_code"},{"header":"Sum","field":"sum_insured","align":"RIGHT"}]},
            {"type":"FIELDS","optional":true,"rows":[{"label":"Broker","value":"{broker_name}"}]}
            """);

        var fields = TemplateLayouts.FieldsOf(layout);
        fields.Required.ShouldBe(["policy_number", "coverages"]);
        fields.Optional.ShouldBe(["broker_name"]);
        fields.Lists["coverages"].ShouldBe(["coverage_code", "sum_insured"]);
        fields.All.ShouldContain("coverages.sum_insured", "a list's item field is matched against the dictionary as list.field (DOC-004)");
    }

    [Fact]
    public void AnInvalidLayout_IsRefused_NamingEachProblemsPlace_DOC005()
    {
        var parsed = TemplateLayouts.Parse(Json("""
            {"format":"layout/2","page":{"size":"B5","marginsMm":{"top":1,"right":20,"bottom":20,"left":20}},
             "blocks":[{"type":"TEXT"},{"type":"TABLE","source":"Bad Name","columns":[]},{"type":"PICTURE"}]}
            """));

        parsed.IsFailure.ShouldBeTrue();
        parsed.Error!.Code.ShouldBe(DocumentErrorCodes.TemplateLayoutInvalid);
        foreach (var place in new[] { "format:", "page.size:", "page.marginsMm:", "blocks[0].text:", "blocks[1].source:", "blocks[1].columns:", "blocks[2].type:" })
        {
            parsed.Error!.Message.ShouldContain(place);
        }

        TemplateLayouts.Parse(Json("""{"format":"layout/1","blocks":[{"type":"TEXT","text":"x","colour":"red"}]}""")).Error!.Code
            .ShouldBe(DocumentErrorCodes.TemplateLayoutInvalid, "an unknown property is refused, so a misspelt one isn't silently ignored");
    }

    [Fact]
    public void MergingData_FillsTheFields_ARowPerListItem_AndLeavesOutAnOptionalBlockWithoutItsData_DOC005()
    {
        var layout = Layout("""
            {"type":"HEADING","text":"Schedule {policy_number}"},
            {"type":"TABLE","source":"coverages","columns":[{"header":"Cover","field":"coverage_code"},{"header":"Sum","field":"sum_insured","align":"RIGHT"}]},
            {"type":"TEXT","optional":true,"text":"Broker {broker_name}"},
            {"type":"CLAUSES"},
            {"type":"SIGNATURE","label":"For the insurer"}
            """);
        var letterhead = new Letterhead([1, 2, 3], ["Sample Insurer Ltd"]);

        var plan = TemplateMerge.Plan(Template, layout, letterhead, Data("""
            {"policy_number":"GP-1","coverages":[{"coverage_code":"OWN_DAMAGE","sum_insured":250000.00},{"coverage_code":"THEFT","sum_insured":5000}],"extra":true}
            """)).Value;

        plan.Title.ShouldBe("Policy schedule");
        plan.Header.Logo.ShouldBe(letterhead.Logo);
        plan.Header.Letterhead.ShouldBe(["Sample Insurer Ltd"]);
        plan.Blocks.Select(b => b.Type).ShouldBe(["HEADING", "TABLE", "SIGNATURE"], "the optional block without its field, and the clauses block when the data names no clauses, draw nothing");
        plan.Blocks[0].Text.ShouldBe("Schedule GP-1");
        plan.Blocks[1].Cells!.Select(r => string.Join("|", r)).ShouldBe(["OWN_DAMAGE|250,000.00", "THEFT|5,000"]);
        plan.Blocks[1].Right.ShouldBe([false, true]);
    }

    [Fact]
    public void AMissingField_OrAListItemWithoutAColumnsField_IsMissing_AndSoParksForAConsumer_DOC005_ADR022()
    {
        var layout = Layout("""
            {"type":"HEADING","text":"Schedule {policy_number}"},
            {"type":"TABLE","source":"coverages","columns":[{"header":"Cover","field":"coverage_code"}]}
            """);

        var missing = TemplateMerge.Plan(Template, layout, Letterhead.None, Data("""{"policy_number":"GP-1"}"""));
        missing.Error!.Code.ShouldBe(DocumentErrorCodes.MergeFieldMissing);
        missing.Error!.Message.ShouldContain("coverages");

        var row = TemplateMerge.Plan(Template, layout, Letterhead.None, Data("""{"policy_number":"GP-1","coverages":[{"premium":1}]}"""));
        row.Error!.Code.ShouldBe(DocumentErrorCodes.MergeFieldMissing);
        row.Error!.Message.ShouldContain("coverages[].coverage_code");
    }

    [Fact]
    public void TheDefaultLayout_ForATemplateMadeBeforeLayouts_ListsEachMergeField_AndAListAsATable_OQ238()
    {
        var legacy = Template with { BodyRef = "doc://templates/mot-sch/v7.docx" };
        var data = Data("""{"policy_number":"GP-9","coverages":[{"coverage_code":"OWN_DAMAGE","premium":12.5}]}""");

        var plan = TemplateMerge.Plan(legacy, TemplateLayouts.Default(legacy, data), Letterhead.None, data).Value;

        plan.Blocks[0].Text.ShouldBe("Policy schedule");
        plan.Blocks[1].Rows.ShouldBe([("Policy number", "GP-9")]);
        plan.Blocks[3].Columns.ShouldBe(["Coverage code", "Premium"]);
        plan.Blocks[3].Cells!.Single().ShouldBe(["OWN_DAMAGE", "12.5"]);
        plan.Footer.Text.ShouldBe("TPL-T v2");
    }

    [Fact]
    public void ThePreviewsSampleData_GivesEachFieldAPlaceholder_AndEachListTwoItems_UnlessAValueIsGiven_DOC005()
    {
        var layout = Layout("""
            {"type":"HEADING","text":"Schedule {policy_number} {period_end}"},
            {"type":"TABLE","source":"coverages","columns":[{"header":"Cover","field":"coverage_code"}]}
            """);

        var sample = TemplateMerge.Sample(layout, [], Data("""{"period_end":"2027-12-31"}"""));
        var plan = TemplateMerge.Plan(Template with { MergeFields = [] }, layout, Letterhead.None, sample).Value;

        plan.Blocks[0].Text.ShouldBe("Schedule [policy_number] 31 Dec 2027");
        plan.Blocks[1].Cells!.Select(r => r[0]).ShouldBe(["[coverages.coverage_code 1]", "[coverages.coverage_code 2]"]);
    }

    [Theory]
    [InlineData("document:0194a000-0000-7000-8000-000000000001", true)]
    [InlineData("document:not-a-guid", false)]
    [InlineData("doc://templates/mot-sch/v7.docx", false)]
    public void ABodyRef_NamesALayoutDocument_OnlyAsDocumentAndItsId_DOC005(string bodyRef, bool names) =>
        (TemplateLayouts.DocumentOf(bodyRef) is not null).ShouldBe(names);
}
