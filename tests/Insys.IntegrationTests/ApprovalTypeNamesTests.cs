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
using System.Text.Json;
using Insys.BuildingBlocks.Contracts.Approvals;
using Insys.Testing;
using Insys.Workflow.Application;
using Shouldly;
using Xunit;

namespace Insys.IntegrationTests;

/// <summary>BR-138: the approval types' names, for the Inbox, on a database of its own (it gives tenant A French).</summary>
public sealed class ApprovalTypeNamesTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly DateOnly From = new(2026, 1, 1);

    /// <summary>Every approval type is listed once, in code order, named in English by default and in French for a tenant with French; the code never changes.</summary>
    [Fact]
    public async Task EveryApprovalType_IsNamed_InTheRequestsLanguage_AndEnglishOtherwise_BR138()
    {
        var db = fixture.Database;
        var host = await fixture.Host();
        await db.UserWithPermissions(DatabaseFixture.TenantA, "names-a", ["approval.read"]);
        await db.UserWithPermissions(DatabaseFixture.TenantA, "names-none", ["party.read"]);
        foreach (var (code, name) in new[] { ("en", "English"), ("fr", "French") })
        {
            await db.SeedGlobalStatic("refdata.ref_languages", "ACTIVE", code, From, ("name", name));
        }

        await db.SeedStatic(DatabaseFixture.TenantA, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", From, ("tenant", "A"), ("base_currency", "ZAR"),
            ("languages", new[] { "en", "fr" }), ("default_language", "en"), ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));

        async Task<(JsonElement Body, string? Language)> Names(string? language)
        {
            var client = host.ClientFor(DatabaseFixture.TenantA, "names-a");
            if (language is not null)
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", language);
            }

            var response = await client.GetAsync("/api/v1/workflow/approval-types");
            response.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Json(), response.Content.Headers.ContentLanguage.FirstOrDefault());
        }

        var (english, spoken) = await Names(null);
        spoken.ShouldBe("en");
        DocumentedSchema.ResponseProblems(english, "core", "WorkflowListApprovalTypes").ShouldBeEmpty();
        english.EnumerateArray().Select(t => t.GetProperty("code").GetString()).ShouldBe(ApprovalKinds.ApprovalTypes);
        english.EnumerateArray().Single(t => t.GetProperty("code").GetString() == "CLAIM_PAYMENT").GetProperty("label").GetString().ShouldBe("Claim payment");

        var (french, frSpoken) = await Names("fr-FR, en;q=0.5");
        frSpoken.ShouldBe("fr");
        french.EnumerateArray().Select(t => t.GetProperty("code").GetString()).ShouldBe(ApprovalKinds.ApprovalTypes, "the codes never change");
        french.EnumerateArray().Single(t => t.GetProperty("code").GetString() == "CLAIM_PAYMENT").GetProperty("label").GetString().ShouldBe("Paiement de sinistre");
        french.EnumerateArray().ShouldAllBe(t => t.GetProperty("label").GetString() != t.GetProperty("code").GetString());

        // A language the tenant doesn't have is answered in English.
        var (german, deSpoken) = await Names("de");
        deSpoken.ShouldBe("en");
        german.EnumerateArray().Single(t => t.GetProperty("code").GetString() == "REFUND").GetProperty("label").GetString().ShouldBe("Refund");

        // The read is the Inbox's: without approval.read it is refused.
        (await host.ClientFor(DatabaseFixture.TenantA, "names-none").GetAsync("/api/v1/workflow/approval-types")).StatusCode.ShouldBe(System.Net.HttpStatusCode.Forbidden);
    }

    /// <summary>Every declared approval type has an English name, and each translation's English is the code's, so a stale translation fails here.</summary>
    [Fact]
    public async Task EveryDeclaredType_HasAnEnglishName_AndNoTranslationIsStale_BR138()
    {
        await fixture.Host();   // the modules declare their approval types as the host starts
        ApprovalKinds.ApprovalTypes.Where(t => !ApprovalTypeNames.English.ContainsKey(t)).ShouldBeEmpty("every approval type is named in code");
        ApprovalTypeNames.English.Keys.Except(ApprovalKinds.ApprovalTypes).ShouldBeEmpty("no name for a type INSYS doesn't raise");
        ApprovalTypeNames.Translations.Keys.ShouldContain("fr");
        ApprovalTypeNames.Translations.Keys.ShouldContain("pt", "NFR-022: Portuguese beside French");
        foreach (var (language, names) in ApprovalTypeNames.Translations)
        {
            names.Where(n => ApprovalTypeNames.English.GetValueOrDefault(n.Key) != n.Value.En).Select(n => $"{language}:{n.Key}").ShouldBeEmpty("review the translation and update its en");
            ApprovalKinds.ApprovalTypes.Where(t => !names.ContainsKey(t)).Select(t => $"{language}:{t}").ShouldBeEmpty();
        }
    }
}
