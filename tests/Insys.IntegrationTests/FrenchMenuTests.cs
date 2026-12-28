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
/// French plan 3a (Ade, 2 December 2026): the menu's labels come from the function catalogue in the request's language, so a French request in
/// a tenant with French gets the drafted French (docs/i18n/fr/function-catalogue.json), and English stays exactly as it was; a tenant without
/// French gets English for the same French request.
/// </summary>
public sealed class FrenchMenuTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid French = DatabaseFixture.TenantA;
    private static readonly Guid EnglishOnly = DatabaseFixture.TenantB;
    private static readonly DateOnly From = TestClock.Today.AddDays(-30);
    private InsysApiFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        var db = fixture.Database;
        _factory = await fixture.Host();
        foreach (var (code, name) in new[] { ("en", "English"), ("fr", "French") })
        {
            await db.SeedGlobalStatic("refdata.ref_languages", "ACTIVE", code, From, ("name", name));
        }

        await db.SeedStatic(French, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", From, ("tenant", "A"), ("base_currency", "XOF"),
            ("languages", new[] { "en", "fr" }), ("default_language", "en"), ("time_zone", "Africa/Dakar"), ("country", "SN"));
        await db.UserWithPermissions(French, "menu-fr", "own_task.read");
        await db.UserWithPermissions(EnglishOnly, "menu-en", "own_task.read");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TheMenu_IsInFrench_ForAFrenchRequest_WhereTheTenantHasFrench_AndEnglishIsUnchanged()
    {
        var french = await Workflow(French, "menu-fr", "fr");
        (french.Domain, french.SubDomain, french.Screen).ShouldBe(("Opérations", "Flux de travail", "Mes tâches"));

        var english = await Workflow(French, "menu-fr", "en");
        (english.Domain, english.SubDomain, english.Screen).ShouldBe(("Operations", "Workflow", "My tasks"));

        var noFrench = await Workflow(EnglishOnly, "menu-en", "fr");
        (noFrench.Domain, noFrench.SubDomain, noFrench.Screen).ShouldBe(("Operations", "Workflow", "My tasks"), "the tenant hasn't French: English");
    }

    [Fact]
    public async Task EveryFrenchLabel_IsInTheCatalogue_AlongsideItsUnchangedEnglish()
    {
        var file = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RepositoryPaths.Root, "docs", "i18n", "fr", "function-catalogue.json"))).RootElement;
        file.GetProperty("status").GetString().ShouldBe("draft-ai");
        foreach (var entry in file.GetProperty("entries").EnumerateObject())
        {
            var (kind, code) = (entry.Name[..entry.Name.IndexOf(':')], entry.Name[(entry.Name.IndexOf(':') + 1)..]);
            var table = kind switch { "domain" => "iam.ref_business_domains", "sub-domain" => "iam.ref_business_sub_domains", _ => "iam.ref_function_catalogue" };
            var labels = await fixture.Database.ScalarAsOwner<string>(
                $"SELECT labels::text FROM {table} WHERE tenant_id IS NULL AND code = @c AND record_status = 'ACTIVE' AND effective_to IS NULL", ("c", code));
            labels.ShouldNotBeNull(entry.Name);
            var parsed = JsonDocument.Parse(labels).RootElement;
            parsed.GetProperty("en").GetString().ShouldBe(entry.Value.GetProperty("en").GetString(), entry.Name);
            parsed.GetProperty("fr").GetString().ShouldBe(entry.Value.GetProperty("fr").GetString(), entry.Name);
        }
    }

    /// <summary>French plan 3c: an error's title is in French for a French request where the tenant has French; English, and its code, are unchanged.</summary>
    [Fact]
    public async Task AnErrorsTitle_IsInFrench_WhereTheTenantHasFrench_AndEnglishAndTheCodeAreUnchanged()
    {
        await fixture.Database.UserWithPermissions(French, "errors-fr", Insys.BuildingBlocks.Api.StaticData.StaticDataPermissions.Read);
        async Task<(HttpStatusCode Status, string? Code, string? Title, string? Language)> Missing(string language)
        {
            var client = _factory.ClientFor(French, "errors-fr");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", language);
            var response = await client.GetAsync("/api/v1/billing/static/billing-frequencies/NO-SUCH-FREQUENCY");
            var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            return (response.StatusCode, problem.GetProperty("code").GetString(), problem.GetProperty("title").GetString(), response.Content.Headers.ContentLanguage.SingleOrDefault());
        }

        var french = await Missing("fr");
        (french.Status, french.Code, french.Language).ShouldBe((HttpStatusCode.NotFound, "NOT_FOUND", "fr"));
        var file = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RepositoryPaths.Root, "docs", "i18n", "fr", "error-messages.json"))).RootElement;
        french.Title.ShouldBe(file.GetProperty("entries").GetProperty("NOT_FOUND").GetProperty("fr").GetString());
        var english = await Missing("en");
        (english.Status, english.Code, english.Title, english.Language)
            .ShouldBe((HttpStatusCode.NotFound, "NOT_FOUND", "The record wasn't found, or you aren't allowed to see it.", "en"), "the catalogue's English meaning, as before");
    }

    private async Task<(string? Domain, string? SubDomain, string? Screen)> Workflow(Guid tenant, string subject, string language)
    {
        var client = _factory.ClientFor(tenant, subject);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", language);
        var response = await client.GetAsync("/api/v1/identity/me/menu");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var menu = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var domain = menu.GetProperty("domains").EnumerateArray().Single(d => d.GetProperty("code").GetString() == "OPERATIONS");
        var sub = domain.GetProperty("subDomains").EnumerateArray().Single(s => s.GetProperty("code").GetString() == "WORKFLOW");
        var screen = sub.GetProperty("screens").EnumerateArray().Single(s => s.GetProperty("functionCode").GetString() == "WORKFLOW_MY_TASKS");
        return (domain.GetProperty("label").GetString(), sub.GetProperty("label").GetString(), screen.GetProperty("label").GetString());
    }
}
