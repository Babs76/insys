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
using Insys.General.Contracts;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;

namespace Insys.IntegrationTests;

/// <summary>
/// DOC-007 (OQ-235 slice 3; Ade, 2 January 2027): the clause library in Documents, versioned under maker-checker (Tier 1, SDM-003), each clause's wording
/// per language checked; General's documents print the policy version's clauses in the library version in force on the version's date, and a clause
/// with no version or wording for the document parks (ADR-022); each tenant sees only its own library. NFR-022 and OQ-238 item 6: amounts, dates and
/// "Page n of m" print in the document's language.
/// </summary>
public sealed class ClauseLibraryTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Library = "/api/v1/documents/static/clause-library";
    private const string Product = "GEN-CLS";
    private static readonly Guid Tenant = DatabaseFixture.TenantA;
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly DateOnly From = Today.AddDays(-30);
    private static readonly string[] Administrator =
    [
        StaticDataPermissions.Read, StaticDataPermissions.Create, StaticDataPermissions.Update, StaticDataPermissions.Approve, DocumentPermissions.DocumentRead,
        DocumentPermissions.DocumentCreate,
    ];

    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        await fixture.Database.UserWithPermissions(Tenant, "clause-maker", Administrator);
        await fixture.Database.UserWithPermissions(Tenant, "clause-checker", Administrator);
        await fixture.Database.UserWithPermissions(DatabaseFixture.TenantB, "clause-other", Administrator);
        foreach (var type in new[] { "POLICY_SCHEDULE", "CERTIFICATE", "ENDORSEMENT", "CLS_FR" })
        {
            await fixture.Database.SeedStatic(Tenant, "document.ref_document_categories", "ACTIVE", type, From, ("category_code", type), ("label", type), ("classification", "PERSONAL"),
                ("domain", "ALL"), ("allowed_roles", Array.Empty<string>()));
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task AClause_IsVersionedUnderMakerChecker_ItsWordingsChecked_AndEachTenantSeesOnlyItsOwn_DOC007_SDM003()
    {
        var maker = _factory.ClientFor(Tenant, "clause-maker");
        var checker = _factory.ClientFor(Tenant, "clause-checker");
        object Draft(string code, object wordings, bool manuscript = false, string[]? mandatory = null, DateOnly? from = null) => new
        {
            code, clauseCode = code, title = "Tracking device", wordings, products = new[] { Product }, mandatoryProducts = mandatory, manuscript,
            effectiveFrom = (from ?? Today).ToString("yyyy-MM-dd"), changeReason = "DOC-007 test",
        };

        // Each wording is a title and a text per language; a manuscript clause has a title only and is never mandatory; mandatory only for its own products.
        (await (await maker.Send(HttpMethod.Post, Library, Draft("CL-BAD", new { en = new { title = "No text" } }), idempotent: true)).Code()).ShouldBe("VALIDATION_FAILED");
        (await (await maker.Send(HttpMethod.Post, Library, Draft("CL-BAD", new { english = new { title = "T", text = "W" } }), idempotent: true)).Code()).ShouldBe("VALIDATION_FAILED");
        (await (await maker.Send(HttpMethod.Post, Library, Draft("CL-BAD", new { en = new { title = "M" } }, manuscript: true, mandatory: [Product]), idempotent: true)).Code())
            .ShouldBe("VALIDATION_FAILED");
        (await (await maker.Send(HttpMethod.Post, Library, Draft("CL-BAD", new { en = new { title = "T", text = "W" } }, mandatory: ["GEN-OTHER"]), idempotent: true)).Code())
            .ShouldBe("VALIDATION_FAILED");

        // A version is approved by a second person (Tier 1), then published.
        var created = await maker.Send(HttpMethod.Post, Library, Draft("CL-VER", new { en = new { title = "Tracking device", text = "A working tracker is fitted." },
            fr = new { title = "Dispositif de suivi", text = "Un traceur en état de marche est installé." } }), idempotent: true);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var number = (await created.Json()).GetProperty("version").GetInt32();
        (await maker.Send(HttpMethod.Post, $"{Library}/CL-VER/versions/{number}/submit", ifMatch: created.ETag())).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        (await (await maker.Send(HttpMethod.Post, $"{Library}/CL-VER/versions/{number}/approve")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await checker.Send(HttpMethod.Post, $"{Library}/CL-VER/versions/{number}/approve")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        var approved = await Newest(maker, "CL-VER");
        (await maker.Send(HttpMethod.Post, $"{Library}/CL-VER/versions/{number}/activate", ifMatch: $"\"{approved.GetProperty("rowVersion").GetInt64()}\""))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM sdm.change_request WHERE record_key = @k AND checker_id IS NOT NULL AND checker_id <> maker_id",
            ("k", $"CL-VER@{number}"))).ShouldBe(1);

        // The library in force, as another module reads it (General, when a quote chooses its clauses).
        var inForce = await InForce(["CL-VER"], Today);
        inForce.Single().Wordings["fr"].Text.ShouldBe("Un traceur en état de marche est installé.");
        inForce.Single().Products.ShouldBe([Product]);

        // Cross-tenant isolation: another tenant's clause is neither listed nor read, and its own library is its own.
        await fixture.Database.SeedStatic(DatabaseFixture.TenantB, "document.cfg_clause_library", "EFFECTIVE", "CL-B-ONLY", From, ("clause_code", "CL-B-ONLY"), ("title", "B"),
            ("wordings", JsonSerializer.SerializeToElement(new { en = new { title = "B", text = "Tenant B's clause." } })), ("products", new[] { Product }), ("manuscript", false));
        (await (await maker.GetAsync($"{Library}/CL-B-ONLY/versions")).Json()).GetArrayLength().ShouldBe(0);
        (await InForce(["CL-B-ONLY"], Today)).ShouldBeEmpty();
        (await (await _factory.ClientFor(DatabaseFixture.TenantB, "clause-other").GetAsync($"{Library}/CL-VER/versions")).Json()).GetArrayLength().ShouldBe(0);
        (await InForce(["CL-B-ONLY"], Today, DatabaseFixture.TenantB)).Single().Wordings["en"].Text.ShouldBe("Tenant B's clause.");
    }

    [Fact]
    public async Task ThePolicysDocuments_PrintItsClausesInTheWordingInForceOnTheVersionsDate_AndAClauseWithoutOneParks_DOC007_ADR022()
    {
        var admin = _factory.ClientFor(Tenant, "clause-maker");
        await Clause("CL-PRT", 1, From, Today.AddDays(10), new { en = new { title = "Tracking device", text = "Tracker wording one." } });
        await Clause("CL-PRT", 2, Today.AddDays(10), null, new { en = new { title = "Tracking device", text = "Tracker wording two." } });
        await Clause("CL-MNS", 1, From, null, new { en = new { title = "Special condition" } }, manuscript: true);
        var schedule = await SaveBody(admin, new object[] { new { type = "HEADING", text = "Schedule {policy_number}" }, new { type = "CLAUSES", emptyText = "No clauses apply." } });
        await Template("TPL-CLS-SCH", "POLICY_SCHEDULE", schedule, "en", "policy_number");
        await Template("TPL-CLS-CRT", "CERTIFICATE", await SaveBody(admin, new object[] { new { type = "HEADING", text = "Certificate {policy_number}" } }), "en", "policy_number");
        foreach (var (type, template) in new[] { ("POLICY_SCHEDULE", "TPL-CLS-SCH"), ("CERTIFICATE", "TPL-CLS-CRT"), ("ENDORSEMENT", "TPL-CLS-SCH") })
        {
            await fixture.Database.SeedStatic(Tenant, "product.cfg_product_template_assignments", "EFFECTIVE", $"TA-CLS-{type}", From, ("product_code", Product),
                ("document_type", type), ("template", template), ("language", "en"));
        }

        // Issued: the clauses on the period's first day, the manuscript clause in its decider's wording.
        var policy = Guid.CreateVersion7();
        var issued = new GeneralPolicyIssued(policy, "GP-CLS-1", Product, 1, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "MONTHLY", "DEBIT_ORDER", "ZAR",
            3050m, Today, Today.AddYears(1).AddDays(-1), null, Clauses: [new GeneralClause("CL-PRT", "UNDERWRITER"), new GeneralClause("CL-MNS", "REFERRAL", "The decider's words.")]);
        (await Deliver("general.GeneralPolicyIssued", "GeneralPolicyIssued", issued, policy)).ShouldBe("HANDLED");
        var atIssue = await Printed(admin, policy, "POLICY_SCHEDULE");
        atIssue.ShouldContain("Tracking device Tracker wording one.");
        atIssue.ShouldContain("Special condition The decider's words.");
        (await Printed(admin, policy, "CERTIFICATE")).ShouldNotContain("Tracker", Case.Sensitive, "a layout without a clauses block prints none");

        // Endorsed from a date after the library's second version starts: the set from that date, in the wording in force on it.
        var endorsement = Guid.CreateVersion7();
        var endorsed = new GeneralPolicyEndorsed(policy, "GP-CLS-1", endorsement, "GP-CLS-1-E001", Today.AddDays(20), 3050m, 0m, "ZAR", Product, 1, ["ENDORSEMENT"],
            Clauses: [new GeneralClause("CL-PRT", "UNDERWRITER")]);
        (await Deliver("general.GeneralPolicyEndorsed", "GeneralPolicyEndorsed", endorsed, endorsement)).ShouldBe("HANDLED");
        var fromEndorsement = await Printed(admin, endorsement, "ENDORSEMENT");
        fromEndorsement.ShouldContain("Tracking device Tracker wording two.");
        fromEndorsement.ShouldNotContain("The decider's words.");

        // No clauses: the block's empty text. A clause with no version in force on the date parks, and is retried once one is approved.
        var none = Guid.CreateVersion7();
        (await Deliver("general.GeneralPolicyIssued", "GeneralPolicyIssued", issued with { PolicyId = none, PolicyNumber = "GP-CLS-2", Clauses = [] }, none)).ShouldBe("HANDLED");
        (await Printed(admin, none, "POLICY_SCHEDULE")).ShouldContain("No clauses apply.");
        var gone = Guid.CreateVersion7();
        (await Deliver("general.GeneralPolicyIssued", "GeneralPolicyIssued", issued with { PolicyId = gone, PolicyNumber = "GP-CLS-3", Clauses = [new GeneralClause("CL-GONE", "UNDERWRITER")] }, gone))
            .ShouldBe($"PARKED {PrerequisiteCodes.ClauseWordingNotInForce} CL-GONE");
    }

    [Fact]
    public async Task AmountsDatesAndPageNumbers_PrintInTheDocumentsLanguage_AndAClauseInIt_OrTheDocumentIsRefused_NFR022_OQ238_DOC007()
    {
        var admin = _factory.ClientFor(Tenant, "clause-maker");
        await Clause("CL-LNG", 1, From, null, new { en = new { title = "Tracking device", text = "A tracker is fitted." }, fr = new { title = "Dispositif de suivi", text = "Un traceur est installé." } });
        await Clause("CL-ENO", 1, From, null, new { en = new { title = "English only", text = "Only in English." } });
        var body = await SaveBody(admin, new object[]
        {
            new { type = "FIELDS", rows = new[] { new { label = "Start", value = "{period_start}" }, new { label = "Premium", value = "{annual_premium} {currency}" } } },
            new { type = "TABLE", source = "coverages", columns = new object[] { new { header = "Cover", field = "coverage_code" }, new { header = "Sum", field = "sum_insured", align = "RIGHT" } } },
            new { type = "CLAUSES" },
        });
        await Template("TPL-CLS-EN", "CLS_FR", body, "en", "period_start", "annual_premium", "currency", "coverages");
        await Template("TPL-CLS-FR", "CLS_FR", body, "fr", "period_start", "annual_premium", "currency", "coverages");

        async Task<HttpResponseMessage> Generate(string template, string language, params string[] clauses) => await admin.Send(HttpMethod.Post, "/api/v1/documents/documents/generate", new
        {
            templateCode = template, language, categoryCode = "CLS_FR", businessRefType = "GENERAL_POLICY", businessRefId = Guid.CreateVersion7(),
            data = new Dictionary<string, object>
            {
                ["period_start"] = "2027-02-01", ["annual_premium"] = 3050.00m, ["currency"] = "ZAR",
                ["coverages"] = new[] { new { coverage_code = "OWN_DAMAGE", sum_insured = 250000.00m } },
                ["clauses"] = clauses.Select(c => new { code = c }).ToArray(), ["clauses_date"] = Today.ToString("yyyy-MM-dd"),
            },
        }, idempotent: true);

        var english = await Read(admin, await Generate("TPL-CLS-EN", "en", "CL-LNG"));
        english.ShouldContain("Start 1 Feb 2027");
        english.ShouldContain("Premium 3,050.00 ZAR");
        english.ShouldContain("OWN_DAMAGE 250,000.00");
        english.ShouldContain("Tracking device A tracker is fitted.");
        english.ShouldContain("Page 1 of 1");

        var french = await Read(admin, await Generate("TPL-CLS-FR", "fr", "CL-LNG"));
        french.ShouldContain("Start 1 févr. 2027");
        french.ShouldContain("Premium 3 050,00 ZAR", Case.Sensitive, "a narrow no-break space between thousands and a decimal comma (D-36)");
        french.ShouldContain("OWN_DAMAGE 250 000,00");
        french.ShouldContain("Dispositif de suivi Un traceur est installé.");
        french.ShouldContain("Page 1 sur 1");

        // A clause is printed in the document's language, or not at all: without its French wording, the French document is refused (a consumer's parks).
        (await (await Generate("TPL-CLS-FR", "fr", "CL-ENO")).Code()).ShouldBe("DOCUMENT_CODE_NOT_IN_FORCE");
    }

    private Task Clause(string code, int version, DateOnly from, DateOnly? to, object wordings, bool manuscript = false) =>
        fixture.Database.SeedStatic(Tenant, "document.cfg_clause_library", "EFFECTIVE", code, version, from, to, ("clause_code", code), ("title", code),
            ("wordings", JsonSerializer.SerializeToElement(wordings)), ("products", new[] { Product }), ("manuscript", manuscript));

    private async Task<IReadOnlyList<LibraryClause>> InForce(string[] codes, DateOnly day, Guid? tenant = null)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<Insys.BuildingBlocks.Application.Context.ExecutionScope>().InitialiseForService(tenant ?? Tenant, "clause-test");
        return await scope.ServiceProvider.GetRequiredService<IClauseLibrary>().InForce(codes, day, CancellationToken.None);
    }

    private async Task<string> SaveBody(HttpClient client, object[] blocks)
    {
        var saved = await client.Send(HttpMethod.Post, "/api/v1/documents/template-bodies", new { layout = new { format = "layout/1", footer = new { pageNumbers = true }, blocks } },
            idempotent: true);
        saved.StatusCode.ShouldBe(HttpStatusCode.Created, await saved.Content.ReadAsStringAsync());
        return (await saved.Json()).GetProperty("bodyRef").GetString()!;
    }

    private Task Template(string code, string type, string bodyRef, string language, params string[] fields) =>
        fixture.Database.SeedStatic(Tenant, "document.cfg_document_templates", "EFFECTIVE", $"{code}-{language}", From, ("template_code", code), ("language", language),
            ("document_type", type), ("body_ref", bodyRef), ("merge_fields", fields));

    private static async Task<JsonElement> Newest(HttpClient client, string code)
    {
        var versions = await (await client.GetAsync($"{Library}/{code}/versions")).Json();
        return versions[versions.GetArrayLength() - 1];
    }

    /// <summary>A PDF's words, each no-break space read as a space.</summary>
    private static string Words(byte[] bytes)
    {
        using var pdf = PdfDocument.Open(bytes);
        return string.Join(" ", pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text)).Replace('\u202f', ' ').Replace('\u00a0', ' ');
    }

    private static async Task<string> Read(HttpClient client, HttpResponseMessage generated)
    {
        generated.StatusCode.ShouldBe(HttpStatusCode.Created, await generated.Content.ReadAsStringAsync());
        var id = (await generated.Json()).GetProperty("id").GetGuid();
        return Words(await (await client.GetAsync($"/api/v1/documents/documents/{id}/content?purpose=Test")).Content.ReadAsByteArrayAsync());
    }

    private async Task<string> Printed(HttpClient client, Guid businessRef, string category)
    {
        var id = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM document.document WHERE business_ref_id = @r AND category_code = @c", ("r", businessRef), ("c", category));
        return Words(await (await client.GetAsync($"/api/v1/documents/documents/{id}/content?purpose=Test")).Content.ReadAsByteArrayAsync());
    }

    /// <summary>Delivers a General event to Documents: PARKED with its prerequisite, or HANDLED when a document was generated for it.</summary>
    private async Task<string> Deliver<T>(string eventType, string name, T @event, Guid businessRef)
    {
        var envelope = new EventEnvelope(Guid.CreateVersion7(), Tenant, eventType, 1, DateTimeOffset.UtcNow, "GeneralPolicy", businessRef, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(@event, JsonSerializerOptions.Web));
        await _factory.Services.GetRequiredService<IEventBus>().Deliver(envelope, CancellationToken.None);
        var parked = await fixture.Database.ScalarAsOwner<string>(
            "SELECT status || ' ' || coalesce(prerequisite_code || ' ' || prerequisite_item, '') FROM integration.parked_delivery WHERE event_id = @e AND consumer = @c",
            ("e", envelope.EventId), ("c", $"document.GeneralDocumentPolicies.{name}"));
        if (parked is not null)
        {
            return parked.Trim();
        }

        return await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM document.document WHERE business_ref_id = @p", ("p", businessRef)) > 0 ? "HANDLED" : "NOTHING";
    }
}
