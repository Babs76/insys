/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Identity.Tests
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
using Insys.Testing;

namespace Insys.Identity.Tests;

/// <summary>
/// French plan step 1 (Ade, 2 December 2026): the sign-in page offers English and French, English by default, and the language chosen there
/// reaches the console in the ID token only. The rule that tokens carry only sub and tenant_id means the access token (OQ-014); the ID token is
/// the console's own, and the API refuses it by audience. deploy/helm/tests/keycloak-locale.sh signs in through a real Keycloak to prove it.
/// </summary>
public sealed class RealmLanguageTests
{
    private static readonly JsonElement Realm =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryPaths.Root, "deploy", "keycloak", "insys-realm.json"))).RootElement;

    private static readonly string[] ConsoleClients = ["broker-portal", "insys-web", "member-portal", "provider-portal"];

    [Fact]
    public void TheSignInPage_OffersEnglishAndFrench_WithEnglishTheDefault()
    {
        Realm.GetProperty("internationalizationEnabled").GetBoolean().ShouldBeTrue();
        Realm.GetProperty("supportedLocales").EnumerateArray().Select(l => l.GetString()).ShouldBe(["en", "fr"]);
        Realm.GetProperty("defaultLocale").GetString().ShouldBe("en");
    }

    [Fact]
    public void TheLocaleClaim_IsInTheIdTokenOnly_NeverTheAccessToken_OQ014()
    {
        var scope = Realm.GetProperty("clientScopes").EnumerateArray().Single(s => s.GetProperty("name").GetString() == "console-locale");
        var mapper = scope.GetProperty("protocolMappers").EnumerateArray().ShouldHaveSingleItem();
        var config = mapper.GetProperty("config");
        config.GetProperty("user.attribute").GetString().ShouldBe("locale");
        config.GetProperty("claim.name").GetString().ShouldBe("locale");
        config.GetProperty("id.token.claim").GetString().ShouldBe("true");
        config.GetProperty("access.token.claim").GetString().ShouldBe("false");
        config.GetProperty("userinfo.token.claim").GetString().ShouldBe("false");
        config.GetProperty("introspection.token.claim").GetString().ShouldBe("false");
    }

    [Fact]
    public void OnlyTheFourConsoleClients_GetTheLocaleClaim()
    {
        Realm.GetProperty("clients").EnumerateArray()
            .Where(c => c.TryGetProperty("defaultClientScopes", out var s) && s.EnumerateArray().Any(x => x.GetString() == "console-locale"))
            .Select(c => c.GetProperty("clientId").GetString()).Order().ShouldBe(ConsoleClients);
    }
}
