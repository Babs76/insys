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
using Insys.Health.Contracts;

namespace Insys.IntegrationTests;

/// <summary>BR-130: a preauthorisation in the list carries its membership's currency, as its view does.</summary>
public sealed class HealthPreauthorisationListTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;

    [Fact]
    public async Task APreauthorisationInTheList_CarriesItsMembershipsCurrency_BR130()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "br130-reader", [HealthPermissions.PreauthRead]);
        var membership = await rows.Insert(T, "health.membership", ("currency", "NAD"), ("status", "ACTIVE"));
        var preauth = await rows.Insert(T, "health.preauthorisation", ("membership_id", membership), ("status", "REQUESTED"), ("diagnosis_codes", new[] { "Z00.0" }));

        var response = await factory.ClientFor(T, "br130-reader").GetAsync($"/api/v1/health/preauthorisations?membershipId={membership}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var item = (await response.Json()).GetProperty("items").EnumerateArray().Single();
        item.GetProperty("id").GetGuid().ShouldBe(preauth);
        item.GetProperty("currency").GetString().ShouldBe("NAD");
    }
}
