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
using Insys.Testing;

namespace Insys.IntegrationTests;

/// <summary>
/// NFR-022 (A-001; Ade, 2 January 2027): Portuguese is supported as French is. A Portuguese request in a tenant that has Portuguese gets the drafted
/// Portuguese (docs/i18n/pt) for the menu, error titles and approval type names, and a user there may choose Portuguese; English stays exactly as it
/// was; a tenant without Portuguese gets English for the same request, and refuses Portuguese as a user's language (D-54).
/// </summary>
public sealed class PortugueseTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid Portuguese = DatabaseFixture.TenantA;
    private static readonly Guid EnglishOnly = DatabaseFixture.TenantB;
    private static readonly DateOnly From = TestClock.Today.AddDays(-30);
    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        var db = fixture.Database;
        _factory = await fixture.Host();
        foreach (var (code, name) in new[] { ("en", "English"), ("fr", "French"), ("pt", "Portuguese") })
        {
            await db.SeedGlobalStatic("refdata.ref_languages", "ACTIVE", code, From, ("name", name));
        }

        await db.SeedStatic(Portuguese, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", From, ("tenant", "A"), ("base_currency", "ZAR"),
            ("languages", new[] { "en", "fr", "pt" }), ("default_language", "en"), ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        await db.UserWithPermissions(Portuguese, "menu-pt", "own_task.read", "approval.read", Insys.BuildingBlocks.Api.StaticData.StaticDataPermissions.Read);
        await db.UserWithPermissions(EnglishOnly, "menu-en", "own_task.read", "approval.read", Insys.BuildingBlocks.Api.StaticData.StaticDataPermissions.Read);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TheMenu_IsInPortuguese_ForAPortugueseRequest_WhereTheTenantHasPortuguese_AndEnglishIsUnchanged_NFR022()
    {
        var portuguese = await Workflow(Portuguese, "menu-pt", "pt-PT, en;q=0.5");
        (portuguese.Domain, portuguese.SubDomain, portuguese.Screen, portuguese.Language).ShouldBe(("Operações", "Fluxos de trabalho", "As minhas tarefas", "pt"));

        var french = await Workflow(Portuguese, "menu-pt", "fr");
        (french.Domain, french.SubDomain, french.Screen).ShouldBe(("Opérations", "Flux de travail", "Mes tâches"), "French is unchanged beside it");

        var english = await Workflow(Portuguese, "menu-pt", "en");
        (english.Domain, english.SubDomain, english.Screen).ShouldBe(("Operations", "Workflow", "My tasks"));

        var noPortuguese = await Workflow(EnglishOnly, "menu-en", "pt");
        (noPortuguese.Domain, noPortuguese.SubDomain, noPortuguese.Screen, noPortuguese.Language)
            .ShouldBe(("Operations", "Workflow", "My tasks", "en"), "the tenant hasn't Portuguese: English");
    }

    [Fact]
    public async Task EveryPortugueseLabel_IsInTheCatalogue_AlongsideItsUnchangedEnglish_AndEveryFrenchOneHasItsPortuguese_NFR022()
    {
        var file = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RepositoryPaths.Root, "docs", "i18n", "pt", "function-catalogue.json"))).RootElement;
        var french = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RepositoryPaths.Root, "docs", "i18n", "fr", "function-catalogue.json"))).RootElement;
        (file.GetProperty("language").GetString(), file.GetProperty("status").GetString()).ShouldBe(("pt", "draft-ai"));
        file.GetProperty("entries").EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal)
            .ShouldBe(french.GetProperty("entries").EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal), "every code French labels, Portuguese labels");
        foreach (var entry in file.GetProperty("entries").EnumerateObject())
        {
            entry.Value.GetProperty("status").GetString().ShouldBe("draft-ai", entry.Name);
            var (kind, code) = (entry.Name[..entry.Name.IndexOf(':')], entry.Name[(entry.Name.IndexOf(':') + 1)..]);
            var table = kind switch { "domain" => "iam.ref_business_domains", "sub-domain" => "iam.ref_business_sub_domains", _ => "iam.ref_function_catalogue" };
            var labels = await fixture.Database.ScalarAsOwner<string>(
                $"SELECT labels::text FROM {table} WHERE tenant_id IS NULL AND code = @c AND record_status = 'ACTIVE' AND effective_to IS NULL", ("c", code));
            labels.ShouldNotBeNull(entry.Name);
            var parsed = JsonDocument.Parse(labels).RootElement;
            parsed.GetProperty("en").GetString().ShouldBe(entry.Value.GetProperty("en").GetString(), entry.Name);
            parsed.GetProperty("pt").GetString().ShouldBe(entry.Value.GetProperty("pt").GetString(), entry.Name);
        }
    }

    /// <summary>An error's title is in Portuguese for a Portuguese request where the tenant has Portuguese; English, and the code, are unchanged.</summary>
    [Fact]
    public async Task AnErrorsTitle_IsInPortuguese_WhereTheTenantHasPortuguese_AndEnglishAndTheCodeAreUnchanged_NFR022()
    {
        async Task<(HttpStatusCode Status, string? Code, string? Title, string? Language)> Missing(Guid tenant, string subject, string language)
        {
            var client = _factory.ClientFor(tenant, subject);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", language);
            var response = await client.GetAsync("/api/v1/billing/static/billing-frequencies/NO-SUCH-FREQUENCY");
            var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            return (response.StatusCode, problem.GetProperty("code").GetString(), problem.GetProperty("title").GetString(), response.Content.Headers.ContentLanguage.SingleOrDefault());
        }

        var file = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RepositoryPaths.Root, "docs", "i18n", "pt", "error-messages.json"))).RootElement;
        var portuguese = await Missing(Portuguese, "menu-pt", "pt");
        (portuguese.Status, portuguese.Code, portuguese.Language).ShouldBe((HttpStatusCode.NotFound, "NOT_FOUND", "pt"));
        portuguese.Title.ShouldBe(file.GetProperty("entries").GetProperty("NOT_FOUND").GetProperty("pt").GetString());
        portuguese.Title.ShouldBe("O registo não foi encontrado, ou não tem permissão para o ver.");

        const string English = "The record wasn't found, or you aren't allowed to see it.";
        (await Missing(Portuguese, "menu-pt", "en")).ShouldBe((HttpStatusCode.NotFound, "NOT_FOUND", English, "en"), "the catalogue's English meaning, as before");
        (await Missing(EnglishOnly, "menu-en", "pt")).ShouldBe((HttpStatusCode.NotFound, "NOT_FOUND", English, "en"), "the tenant hasn't Portuguese: English");
    }

    [Fact]
    public async Task TheApprovalTypes_AreNamedInPortuguese_WhereTheTenantHasPortuguese_AndTheCodesNeverChange_NFR022_BR138()
    {
        async Task<(Dictionary<string, string> Names, string? Language)> Names(Guid tenant, string subject, string language)
        {
            var client = _factory.ClientFor(tenant, subject);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", language);
            var response = await client.GetAsync("/api/v1/workflow/approval-types");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var body = await response.Json();
            return (body.EnumerateArray().ToDictionary(t => t.GetProperty("code").GetString()!, t => t.GetProperty("label").GetString()!), response.Content.Headers.ContentLanguage.FirstOrDefault());
        }

        var (portuguese, spoken) = await Names(Portuguese, "menu-pt", "pt");
        spoken.ShouldBe("pt");
        portuguese["CLAIM_PAYMENT"].ShouldBe("Pagamento de sinistro");
        portuguese.ShouldAllBe(t => t.Value != t.Key);
        var (english, _) = await Names(EnglishOnly, "menu-en", "pt");
        english["CLAIM_PAYMENT"].ShouldBe("Claim payment", "the tenant hasn't Portuguese: English");
        english.Keys.ShouldBe(portuguese.Keys, "the codes never change");
    }

    /// <summary>D-54 for Portuguese: a user may choose Portuguese only where the tenant enables it.</summary>
    [Fact]
    public async Task AUser_MayChoosePortuguese_OnlyWhereTheTenantEnablesIt_NFR022()
    {
        await fixture.Database.UserWithPermissions(EnglishOnly, "lang-en");
        await fixture.Database.UserWithPermissions(Portuguese, "lang-pt");
        var refused = _factory.ClientFor(EnglishOnly, "lang-en");
        var refusal = await refused.Send(HttpMethod.Put, "/api/v1/identity/me/preferred-language", new { language = "pt" },
            ifMatch: (await refused.GetAsync("/api/v1/identity/me")).ETag());
        (await refusal.Code()).ShouldBe("VALIDATION_FAILED");

        var client = _factory.ClientFor(Portuguese, "lang-pt");
        (await client.Send(HttpMethod.Put, "/api/v1/identity/me/preferred-language", new { language = "pt" }, ifMatch: (await client.GetAsync("/api/v1/identity/me")).ETag()))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var me = await (await client.GetAsync("/api/v1/identity/me")).Json();
        me.GetProperty("language").GetProperty("preferred").GetString().ShouldBe("pt");
        me.GetProperty("language").GetProperty("supported").EnumerateArray().Select(l => l.GetString()).ShouldBe(["en", "fr", "pt"]);
    }

    private async Task<(string? Domain, string? SubDomain, string? Screen, string? Language)> Workflow(Guid tenant, string subject, string language)
    {
        var client = _factory.ClientFor(tenant, subject);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", language);
        var response = await client.GetAsync("/api/v1/identity/me/menu");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var menu = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var domain = menu.GetProperty("domains").EnumerateArray().Single(d => d.GetProperty("code").GetString() == "OPERATIONS");
        var sub = domain.GetProperty("subDomains").EnumerateArray().Single(s => s.GetProperty("code").GetString() == "WORKFLOW");
        var screen = sub.GetProperty("screens").EnumerateArray().Single(s => s.GetProperty("functionCode").GetString() == "WORKFLOW_MY_TASKS");
        return (domain.GetProperty("label").GetString(), sub.GetProperty("label").GetString(), screen.GetProperty("label").GetString(),
            response.Content.Headers.ContentLanguage.FirstOrDefault());
    }
}
