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
using System.Text.RegularExpressions;
using Insys.BuildingBlocks.Domain;
using Insys.Audit.Application;
using Insys.Audit.Contracts;
using Insys.Identity.Contracts;
using Insys.Testing;

namespace Insys.IntegrationTests;

/// <summary>BR-162: a history entry's event type and operation named in words, on a database of its own (it gives tenant A French).</summary>
public sealed partial class AuditEntryNamesTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly DateOnly From = new(2026, 1, 1);

    [Theory]
    [InlineData("IssuePolicy", "Issue policy")]
    [InlineData("RECORD_CHANGED", "Record changed")]
    [InlineData("RecordAMLCheck", "Record AML check")]
    [InlineData("RecordFicReport", "Record FIC report")]
    [InlineData("ExportToGeneralLedger", "Export to general ledger")]
    [InlineData("ChangeTier2MakerChecker", "Change tier 2 maker checker")]
    [InlineData("Expire", "Expire")]
    public void AnOperation_IsNamedInItsOwnWords_BR162(string code, string words) => AuditEntryNames.Words(code).ShouldBe(words);

    /// <summary>Every event type the code writes is named, eventType's known values are exactly those names, and no translation is stale.</summary>
    [Fact]
    public void EveryEventTypeWritten_IsNamed_AndNoTranslationIsStale_BR162()
    {
        var src = Path.Combine(RepositoryPaths.Root, "src");
        var written = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => WrittenEventType().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .Append("RECORD_CHANGED").Distinct().Order(StringComparer.Ordinal).ToList();
        written.ShouldNotBeEmpty();
        written.Where(t => !AuditEntryNames.EventTypes.ContainsKey(t)).ShouldBeEmpty("name each event type in AuditEntryNames.EventTypes and AuditEventView's KnownValues");

        var known = typeof(AuditEventView).GetProperty(nameof(AuditEventView.EventType))!.GetCustomAttributes(typeof(KnownValuesAttribute), false)
            .Cast<KnownValuesAttribute>().Single().Values;
        known.Order(StringComparer.Ordinal).ShouldBe(AuditEntryNames.EventTypes.Keys.Order(StringComparer.Ordinal));

        AuditEntryNames.Translations.Keys.ShouldContain("fr");
        AuditEntryNames.Translations.Keys.ShouldContain("pt", "NFR-022: Portuguese beside French");
        foreach (var (language, kinds) in AuditEntryNames.Translations)
        {
            kinds["eventTypes"].Where(n => AuditEntryNames.EventTypes.GetValueOrDefault(n.Key) != n.Value.En).Select(n => $"{language}:{n.Key}")
                .ShouldBeEmpty("review the translation and update its en");
            AuditEntryNames.EventTypes.Keys.Where(t => !kinds["eventTypes"].ContainsKey(t)).Select(t => $"{language}:{t}").ShouldBeEmpty();
            kinds["operations"].Where(n => AuditEntryNames.Words(n.Key) != n.Value.En).Select(n => $"{language}:{n.Key}").ShouldBeEmpty("review the translation and update its en");
        }
    }

    /// <summary>A record's history reads in the request's language: French event names for a tenant with French, English otherwise; the codes never change.</summary>
    [Fact]
    public async Task ARecordsHistory_NamesEachEntry_InTheRequestsLanguage_BR162()
    {
        var db = fixture.Database;
        var factory = await fixture.Host();
        foreach (var (code, name) in new[] { ("en", "English"), ("fr", "French") })
        {
            await db.SeedGlobalStatic("refdata.ref_languages", "ACTIVE", code, From, ("name", name));
        }

        await db.SeedStatic(DatabaseFixture.TenantA, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", From, ("tenant", "A"), ("base_currency", "ZAR"),
            ("languages", new[] { "en", "fr" }), ("default_language", "en"), ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        await db.UserWithPermissions(DatabaseFixture.TenantA, "names-admin", IdentityPermissions.UserRead, IdentityPermissions.UserCreate, AuditPermissions.Read);
        var admin = factory.ClientFor(DatabaseFixture.TenantA, "names-admin");
        var created = await admin.Send(HttpMethod.Post, "/api/v1/identity/users",
            new { username = "names-subject", displayName = "Names subject", idpCode = "OIDC", externalSubject = "names-subject", mfaEnrolled = false }, idempotent: true);
        var userId = (await created.Json()).GetProperty("id").GetGuid();
        await factory.DrainOutbox();

        async Task<(List<JsonElement> Items, string? Language)> History(string? language)
        {
            var client = factory.ClientFor(DatabaseFixture.TenantA, "names-admin");
            if (language is not null)
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", language);
            }

            var response = await client.GetAsync($"/api/v1/audit/records/UserAccount/{userId}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var body = await response.Json();
            DocumentedSchema.ResponseProblems(body, "core", "GetRecordHistory").ShouldBeEmpty();
            return ([.. body.GetProperty("items").EnumerateArray()], response.Content.Headers.ContentLanguage.FirstOrDefault());
        }

        var (english, spoken) = await History(null);
        spoken.ShouldBe("en");
        english.ShouldNotBeEmpty();
        english.ShouldAllBe(i => i.GetProperty("eventLabel").GetString() == AuditEntryNames.EventTypes[i.GetProperty("eventType").GetString()!]);
        english.ShouldAllBe(i => i.GetProperty("operationLabel").GetString() == AuditEntryNames.Words(i.GetProperty("operation").GetString()!));

        var (french, frSpoken) = await History("fr");
        frSpoken.ShouldBe("fr");
        french.Select(i => i.GetProperty("eventType").GetString()).ShouldBe(english.Select(i => i.GetProperty("eventType").GetString()), "the codes never change");
        french.ShouldAllBe(i => i.GetProperty("eventLabel").GetString() == AuditEntryNames.Translations["fr"]["eventTypes"][i.GetProperty("eventType").GetString()!].Text);
    }

    [GeneratedRegex("""new AuditEntry\("([A-Z_]+)",""")]
    private static partial Regex WrittenEventType();
}
