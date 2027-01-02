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
using System.Net;
using System.Text.Json;
using Insys.BuildingBlocks.Api.StaticData;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.Documents.Contracts;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;

namespace Insys.IntegrationTests;

/// <summary>
/// DOC-005, first half (A-001 design note (i); OQ-235 slice 1, OQ-238): every generated document is a PDF drawn from its template's layout, with the merge
/// values, a row per item of a list, and the tenant's letterhead; a template's body is a TEMPLATE_CONTENT document a new template version names, approved
/// by a second person (Tier 1, SDM-003); medical and identity data only on a document type classified for them (DOC-004); and a preview with sample data.
/// The PDFs are read back with PdfPig.
/// </summary>
public sealed class DocumentTemplatePdfTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Templates = "/api/v1/documents/static/document-templates";
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private static readonly DateOnly From = TestClock.Today.AddDays(-30);
    private static readonly string[] Administrator =
    [
        StaticDataPermissions.Read, StaticDataPermissions.Create, StaticDataPermissions.Update, StaticDataPermissions.Approve, DocumentPermissions.DocumentRead,
        DocumentPermissions.DocumentCreate,
    ];

    // A 1x1 PNG, the tenant's logo.
    private static readonly byte[] Logo = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        await fixture.Database.UserWithPermissions(Tenant, "pdf-maker", Administrator);
        await fixture.Database.UserWithPermissions(Tenant, "pdf-checker", Administrator);
        await Category("PDF_SCHEDULE", "PERSONAL");
        await Category("PDF_MEDICAL", "HIGHLY_SENSITIVE");
        // DOC-004: a merge field the dictionary classifies as medical data (global, as the dictionary is).
        await fixture.Database.SeedGlobalStatic("document.ref_merge_field_dictionary", "ACTIVE", "PDF-DIAGNOSIS", From, ("field_key", "pdf_diagnosis"),
            ("source_entity", "Claim"), ("format", "Text"), ("sensitivity", "HIGHLY_SENSITIVE"));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task AGeneratedDocument_IsAPdfFromItsLayout_WithTheMergeValues_ARowPerListItem_AndTheLetterhead_DOC005_DOC002()
    {
        var maker = _factory.ClientFor(Tenant, "pdf-maker");
        await Letterhead(maker);
        var bodyRef = await SaveBody(maker, Layout(
            new { type = "HEADING", text = "Schedule {policy_number}" },
            new { type = "FIELDS", rows = new[] { new { label = "Period", value = "{period_start} to {period_end}" } } },
            new { type = "TABLE", source = "coverages", columns = new object[] { new { header = "Cover", field = "coverage_code" }, new { header = "Sum insured", field = "sum_insured", align = "RIGHT" } } },
            new { type = "TEXT", text = "Only with a broker: {broker_name}", optional = true },
            new { type = "CLAUSES" },
            new { type = "SIGNATURE", label = "For the insurer" }));
        await Template("TPL-PDF-SCH", "PDF_SCHEDULE", bodyRef, "policy_number", "period_start", "period_end", "coverages");

        var generated = await maker.Send(HttpMethod.Post, "/api/v1/documents/documents/generate", new
        {
            templateCode = "TPL-PDF-SCH", language = "en", categoryCode = "PDF_SCHEDULE", businessRefType = "GENERAL_POLICY", businessRefId = Guid.CreateVersion7(),
            productVersionRef = "GEN-PDF v3",
            data = new Dictionary<string, object>
            {
                ["policy_number"] = "GP-PDF-1", ["period_start"] = "2027-01-01", ["period_end"] = "2027-12-31",
                ["coverages"] = new[] { new { coverage_code = "OWN_DAMAGE", sum_insured = 250000.00m }, new { coverage_code = "THIRD_PARTY", sum_insured = 1000000.00m } },
            },
        }, idempotent: true);
        generated.StatusCode.ShouldBe(HttpStatusCode.Created, await generated.Content.ReadAsStringAsync());
        var document = await generated.Json();
        document.GetProperty("mimeType").GetString().ShouldBe("application/pdf");
        // DOC-002: the template and product versions it was generated from.
        document.GetProperty("templateCode").GetString().ShouldBe("TPL-PDF-SCH");
        document.GetProperty("templateVersion").GetInt32().ShouldBe(1);
        document.GetProperty("productVersionRef").GetString().ShouldBe("GEN-PDF v3");
        var id = document.GetProperty("id").GetGuid();
        (await fixture.Database.ScalarAsOwner<string>("SELECT data_ref->>'bodyRef' FROM document.generation_request WHERE document_id = @d", ("d", id))).ShouldBe(bodyRef);

        var content = await maker.GetAsync($"/api/v1/documents/documents/{id}/content?purpose=Test");
        content.StatusCode.ShouldBe(HttpStatusCode.OK);
        content.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        var bytes = await content.Content.ReadAsByteArrayAsync();
        using var pdf = PdfDocument.Open(bytes);
        pdf.NumberOfPages.ShouldBe(1);
        (pdf.Information.Producer ?? "").ShouldContain("PDFsharp 6.2.4", Case.Insensitive, "the frozen MIT version (ADR-029)");
        var text = Text(pdf);
        text.ShouldContain("Schedule GP-PDF-1");
        text.ShouldContain("1 Jan 2027 to 31 Dec 2027", Case.Sensitive, "a business date in the document's language (OQ-238 item 6)");
        text.ShouldContain("OWN_DAMAGE 250,000.00", Case.Sensitive, "an amount grouped, with the decimals it was sent with (D-36)");
        text.ShouldContain("THIRD_PARTY 1,000,000.00");
        text.ShouldContain("Sample Insurer Ltd");
        text.ShouldContain("For the insurer");
        text.ShouldContain("Page 1 of 1");
        text.ShouldNotContain("Only with a broker", Case.Sensitive, "an optional block whose field the data lacks is left out");
        pdf.GetPage(1).GetImages().Count().ShouldBe(1, "the tenant's logo, its scan cleared");
    }

    [Fact]
    public async Task AMissingField_OrAListItemWithoutAColumnsField_IsRefused_AndALifeScheduleWithoutItsBenefitsParks_DOC005_ADR022()
    {
        var maker = _factory.ClientFor(Tenant, "pdf-maker");
        var bodyRef = await SaveBody(maker, Layout(
            new { type = "HEADING", text = "Schedule {policy_number}" },
            new { type = "TABLE", source = "benefits", columns = new object[] { new { header = "Benefit", field = "benefit_code" }, new { header = "Sum assured", field = "sum_assured" } } }));
        await Template("TPL-PDF-LIFE", "PDF_SCHEDULE", bodyRef, "policy_number", "benefits");

        async Task<string?> Generate(object data) => await (await maker.Send(HttpMethod.Post, "/api/v1/documents/documents/generate", new
        {
            templateCode = "TPL-PDF-LIFE", language = "en", categoryCode = "PDF_SCHEDULE", businessRefType = "LIFE_POLICY", businessRefId = Guid.CreateVersion7(), data,
        }, idempotent: true)).Code();

        (await Generate(new { policy_number = "LP-1" })).ShouldBe("DOCUMENT_MERGE_FIELD_MISSING");
        (await Generate(new { policy_number = "LP-1", benefits = new[] { new { benefit_code = "DEATH" } } })).ShouldBe("DOCUMENT_MERGE_FIELD_MISSING");

        // The owning module sends the list in the event Documents consumes (Life's benefits); one raised without it parks (ADR-022), and one with it is drawn.
        await Category("POLICY_SCHEDULE", "PERSONAL");
        await fixture.Database.SeedStatic(Tenant, "product.cfg_product_template_assignments", "EFFECTIVE", "TA-PDF-LIFE-S", From, ("product_code", "LIFE-PDF"),
            ("document_type", "POLICY_SCHEDULE"), ("template", "TPL-PDF-LIFE"), ("language", "en"));
        var without = Issued(null);
        (await Deliver(without, without.PolicyId)).ShouldBe($"PARKED {PrerequisiteCodes.DocumentTemplateFieldUnavailable} TPL-PDF-LIFE:en");

        var with = Issued([new Insys.Life.Contracts.LifeBenefitLine("DEATH", 500_000m, 100m, TestClock.Today, TestClock.Today.AddYears(10).AddDays(-1))]);
        (await Deliver(with, with.PolicyId)).ShouldBe("HANDLED");
        var schedule = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM document.document WHERE business_ref_id = @p", ("p", with.PolicyId));
        var pdf = await maker.GetAsync($"/api/v1/documents/documents/{schedule}/content?purpose=Test");
        using var read = PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync());
        Text(read).ShouldContain("DEATH 500,000");
    }

    [Fact]
    public async Task ATemplateChange_IsANewVersionNamingANewBody_ApprovedByADifferentUser_AndItsLayoutIsChecked_DOC005_SDM003()
    {
        var maker = _factory.ClientFor(Tenant, "pdf-maker");
        var checker = _factory.ClientFor(Tenant, "pdf-checker");
        var first = await SaveBody(maker, Layout(new { type = "HEADING", text = "First {policy_number}" }));
        await Template("TPL-PDF-CHG", "PDF_SCHEDULE", first, "policy_number");

        // A body naming no saved layout, and a layout needing a field the version doesn't declare, are refused on submission.
        (await Submit(maker, "TPL-PDF-CHG", $"document:{Guid.CreateVersion7()}", ["policy_number"])).ShouldBe("DOCUMENT_LAYOUT_INVALID");
        var second = await SaveBody(maker, Layout(new { type = "HEADING", text = "Second {policy_number} {holder_name}" }));
        (await Submit(maker, "TPL-PDF-CHG", second, ["policy_number"])).ShouldBe("DOCUMENT_LAYOUT_INVALID");
        (await Submit(maker, "TPL-PDF-CHG", second, ["policy_number", "holder_name"])).ShouldBeNull();
        await _factory.DrainOutbox();

        var version = await Newest(maker, "TPL-PDF-CHG");
        var number = version.GetProperty("version").GetInt32();
        var self = await maker.Send(HttpMethod.Post, $"{Templates}/TPL-PDF-CHG/versions/{number}/approve");
        (await self.Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await checker.Send(HttpMethod.Post, $"{Templates}/TPL-PDF-CHG/versions/{number}/approve")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        version = await Newest(maker, "TPL-PDF-CHG");
        (await maker.Send(HttpMethod.Post, $"{Templates}/TPL-PDF-CHG/versions/{number}/activate", ifMatch: $"\"{version.GetProperty("rowVersion").GetInt64()}\""))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM sdm.change_request WHERE record_key = @k AND checker_id IS NOT NULL AND checker_id <> maker_id",
            ("k", $"TPL-PDF-CHG@{number}"))).ShouldBe(1);

        // From its start, documents are drawn from the new version's body, and record it (DOC-002).
        var generated = await (await maker.Send(HttpMethod.Post, "/api/v1/documents/documents/generate", new
        {
            templateCode = "TPL-PDF-CHG", language = "en", categoryCode = "PDF_SCHEDULE", businessRefType = "GENERAL_POLICY", businessRefId = Guid.CreateVersion7(),
            data = new { policy_number = "GP-2", holder_name = "A Holder" },
        }, idempotent: true)).Json();
        generated.GetProperty("templateVersion").GetInt32().ShouldBe(number);
        var content = await maker.GetAsync($"/api/v1/documents/documents/{generated.GetProperty("id").GetGuid()}/content?purpose=Test");
        using var pdf = PdfDocument.Open(await content.Content.ReadAsByteArrayAsync());
        Text(pdf).ShouldContain("Second GP-2 A Holder");
    }

    [Fact]
    public async Task MedicalOrIdentityData_IsRefused_OnADocumentTypeWhoseCategoryIsNotClassifiedForIt_DOC004()
    {
        var maker = _factory.ClientFor(Tenant, "pdf-maker");
        var bodyRef = await SaveBody(maker, Layout(new { type = "TEXT", text = "Claim {claim_number}: {pdf_diagnosis}" }));
        await Template("TPL-PDF-MED", "PDF_SCHEDULE", "doc://legacy", "claim_number");
        (await Submit(maker, "TPL-PDF-MED", bodyRef, ["claim_number", "pdf_diagnosis"])).ShouldBe("DOCUMENT_FIELD_NOT_CLASSIFIED");

        // A template already in force (seeded) is refused at generation too; on a type classified HIGHLY_SENSITIVE it is drawn.
        await Template("TPL-PDF-MED2", "PDF_SCHEDULE", bodyRef, "claim_number", "pdf_diagnosis");
        await Template("TPL-PDF-MED3", "PDF_MEDICAL", bodyRef, "claim_number", "pdf_diagnosis");
        async Task<HttpResponseMessage> Generate(string template, string category) => await maker.Send(HttpMethod.Post, "/api/v1/documents/documents/generate", new
        {
            templateCode = template, language = "en", categoryCode = category, businessRefType = "GENERAL_CLAIM", businessRefId = Guid.CreateVersion7(),
            data = new { claim_number = "GC-1", pdf_diagnosis = "sample" },
        }, idempotent: true);
        (await (await Generate("TPL-PDF-MED2", "PDF_SCHEDULE")).Code()).ShouldBe("DOCUMENT_FIELD_NOT_CLASSIFIED");
        var classified = await Generate("TPL-PDF-MED3", "PDF_MEDICAL");
        classified.StatusCode.ShouldBe(HttpStatusCode.Created, await classified.Content.ReadAsStringAsync());
        (await classified.Json()).GetProperty("classification").GetString().ShouldBe("HIGHLY_SENSITIVE");
    }

    [Fact]
    public async Task ThePreview_DrawsALayoutWithSampleDataAndTheLetterhead_AndStoresNothing_DOC005()
    {
        var maker = _factory.ClientFor(Tenant, "pdf-maker");
        var layout = Layout(
            new { type = "HEADING", text = "Schedule {policy_number}" },
            new { type = "TABLE", source = "coverages", columns = new object[] { new { header = "Cover", field = "coverage_code" } } });
        var before = await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM document.document WHERE tenant_id = @t", ("t", Tenant));

        var preview = await maker.Send(HttpMethod.Post, "/api/v1/documents/template-previews", new { layout, data = new { policy_number = "GP-PREVIEW" } });
        preview.StatusCode.ShouldBe(HttpStatusCode.OK, await preview.Content.ReadAsStringAsync());
        preview.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        using (var pdf = PdfDocument.Open(await preview.Content.ReadAsByteArrayAsync()))
        {
            var text = Text(pdf);
            text.ShouldContain("Schedule GP-PREVIEW");
            text.ShouldContain("[coverages.coverage_code 1]");
            text.ShouldContain("[coverages.coverage_code 2]");
        }

        // A saved body by its bodyRef, every field a sample.
        var bodyRef = await SaveBody(maker, layout);
        using (var saved = PdfDocument.Open(await (await maker.Send(HttpMethod.Post, "/api/v1/documents/template-previews", new { bodyRef })).Content.ReadAsByteArrayAsync()))
        {
            Text(saved).ShouldContain("Schedule [policy_number]");
        }

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM document.document WHERE tenant_id = @t", ("t", Tenant))).ShouldBe(before + 1, "only the saved body");

        // A layout the platform can't draw is refused with each problem's place.
        var invalid = await maker.Send(HttpMethod.Post, "/api/v1/documents/template-previews", new
        {
            layout = new { format = "layout/1", blocks = new object[] { new { type = "TABLE", columns = Array.Empty<object>() }, new { type = "PICTURE" } } },
        });
        var problem = await invalid.Json();
        problem.GetProperty("code").GetString().ShouldBe("DOCUMENT_LAYOUT_INVALID");
        var detail = problem.GetProperty("detail").GetString()!;
        detail.ShouldContain("blocks[0].source");
        detail.ShouldContain("blocks[1].type");

        // The saved body reads back, with the fields it needs.
        var id = Guid.Parse(bodyRef["document:".Length..]);
        var body = await (await maker.GetAsync($"/api/v1/documents/template-bodies/{id}")).Json();
        body.GetProperty("requiredFields").EnumerateArray().Select(f => f.GetString()).ShouldBe(["policy_number", "coverages"]);
        body.GetProperty("layout").GetProperty("blocks").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task ATemplateMadeBeforeLayouts_IsDrawnAsAPdfInTheDefaultLayout_OQ238()
    {
        var maker = _factory.ClientFor(Tenant, "pdf-maker");
        await Template("TPL-PDF-OLD", "PDF_SCHEDULE", "doc://templates/old/v1.docx", "policy_number", "insured_name");
        var generated = await (await maker.Send(HttpMethod.Post, "/api/v1/documents/documents/generate", new
        {
            templateCode = "TPL-PDF-OLD", language = "en", categoryCode = "PDF_SCHEDULE", businessRefType = "GENERAL_POLICY", businessRefId = Guid.CreateVersion7(),
            data = new { policy_number = "GP-OLD", insured_name = "T Nkosi" },
        }, idempotent: true)).Json();
        generated.GetProperty("mimeType").GetString().ShouldBe("application/pdf");
        var content = await maker.GetAsync($"/api/v1/documents/documents/{generated.GetProperty("id").GetGuid()}/content?purpose=Test");
        using var pdf = PdfDocument.Open(await content.Content.ReadAsByteArrayAsync());
        var text = Text(pdf);
        text.ShouldContain("Pdf schedule");
        text.ShouldContain("Policy number GP-OLD");
        text.ShouldContain("Insured name T Nkosi");
    }

    private static object Layout(params object[] blocks) => new
    {
        format = "layout/1", page = new { size = "A4" }, header = new { logo = true, letterhead = true }, footer = new { pageNumbers = true }, blocks,
    };

    private static string Text(PdfDocument pdf) => string.Join(" ", pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));

    private async Task<string> SaveBody(HttpClient client, object layout)
    {
        var saved = await client.Send(HttpMethod.Post, "/api/v1/documents/template-bodies", new { layout }, idempotent: true);
        saved.StatusCode.ShouldBe(HttpStatusCode.Created, await saved.Content.ReadAsStringAsync());
        return (await saved.Json()).GetProperty("bodyRef").GetString()!;
    }

    private Task Category(string code, string classification) =>
        fixture.Database.SeedStatic(Tenant, "document.ref_document_categories", "ACTIVE", code, From, ("category_code", code), ("label", code), ("classification", classification),
            ("domain", "ALL"), ("allowed_roles", Array.Empty<string>()));

    private Task Template(string code, string type, string bodyRef, params string[] fields) =>
        fixture.Database.SeedStatic(Tenant, "document.cfg_document_templates", "EFFECTIVE", code, From, ("template_code", code), ("language", "en"), ("document_type", type),
            ("body_ref", bodyRef), ("merge_fields", fields));

    /// <summary>The tenant's letterhead: a logo stored in TEMPLATE_CONTENT and cleared by its scan, and its lines (a Documents setting; Ade, 30 December 2026).</summary>
    private async Task Letterhead(HttpClient client)
    {
        var stored = await client.Send(HttpMethod.Post, "/api/v1/documents/documents", new
        {
            categoryCode = "TEMPLATE_CONTENT", businessRefType = "DOCUMENT_TEMPLATE_BODY", businessRefId = Guid.CreateVersion7(), mimeType = "image/png",
            contentBase64 = Convert.ToBase64String(Logo), fileName = "logo.png",
        }, idempotent: true);
        stored.StatusCode.ShouldBe(HttpStatusCode.Created, await stored.Content.ReadAsStringAsync());
        await _factory.ScanUploads();
        await fixture.Database.SeedStatic(Tenant, "document.cfg_letterhead_settings", "EFFECTIVE", "DEFAULT", From, ("setting_code", "DEFAULT"),
            ("logo_ref", $"document:{(await stored.Json()).GetProperty("id").GetGuid()}"), ("letterhead_lines", new[] { "Sample Insurer Ltd", "1 Sample Street" }));
    }

    /// <summary>A new version of a template, drafted and submitted by the maker: null when submitted, else the refusal's code (the draft is discarded).</summary>
    private async Task<string?> Submit(HttpClient maker, string code, string bodyRef, string[] fields)
    {
        var created = await maker.Send(HttpMethod.Post, Templates, new
        {
            code, templateCode = code, language = "en", documentType = "PDF_SCHEDULE", bodyRef, mergeFields = fields, effectiveFrom = TestClock.Today.ToString("yyyy-MM-dd"),
            changeReason = "DOC-005 test",
        }, idempotent: true);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var number = (await created.Json()).GetProperty("version").GetInt32();
        var submitted = await maker.Send(HttpMethod.Post, $"{Templates}/{code}/versions/{number}/submit", ifMatch: created.ETag());
        if (submitted.IsSuccessStatusCode)
        {
            return null;
        }

        var refusal = await submitted.Code();
        var draft = await Newest(maker, code);
        (await maker.Send(HttpMethod.Post, $"{Templates}/{code}/versions/{number}/discard", ifMatch: $"\"{draft.GetProperty("rowVersion").GetInt64()}\"")).IsSuccessStatusCode
            .ShouldBeTrue();
        return refusal;
    }

    private static async Task<JsonElement> Newest(HttpClient client, string code)
    {
        var versions = await (await client.GetAsync($"{Templates}/{code}/versions")).Json();
        return versions[versions.GetArrayLength() - 1];
    }

    private static Insys.Life.Contracts.LifePolicyIssued Issued(IReadOnlyList<Insys.Life.Contracts.LifeBenefitLine>? benefits)
    {
        var policy = Guid.CreateVersion7();
        return new Insys.Life.Contracts.LifePolicyIssued(policy, $"LPDF-{policy.ToString("N")[..8]}", Guid.CreateVersion7(), "LIFE-PDF", 1, Guid.CreateVersion7(),
            Guid.CreateVersion7(), Guid.CreateVersion7(), "MONTHLY", "DEBIT_ORDER", "ZAR", 100m, TestClock.Today, null, 500_000m, null, benefits);
    }

    /// <summary>Delivers the event to Documents: PARKED with its prerequisite, or HANDLED when its document was generated.</summary>
    private async Task<string> Deliver(Insys.Life.Contracts.LifePolicyIssued issued, Guid policy)
    {
        var envelope = new EventEnvelope(Guid.CreateVersion7(), Tenant, "life.LifePolicyIssued", 1, DateTimeOffset.UtcNow, "LifePolicy", policy, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(issued, JsonSerializerOptions.Web));
        await _factory.Services.GetRequiredService<IEventBus>().Deliver(envelope, CancellationToken.None);
        var parked = await fixture.Database.ScalarAsOwner<string>(
            "SELECT status || ' ' || coalesce(prerequisite_code || ' ' || prerequisite_item, '') FROM integration.parked_delivery WHERE event_id = @e AND consumer = @c",
            ("e", envelope.EventId), ("c", "document.LifeDocumentPolicies.LifePolicyIssued"));
        if (parked is not null)
        {
            return parked.Trim();
        }

        return await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM document.document WHERE business_ref_id = @p", ("p", policy)) > 0 ? "HANDLED" : "NOTHING";
    }
}
