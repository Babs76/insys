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
using Insys.Life.Contracts;

namespace Insys.IntegrationTests;

/// <summary>BR-164: a Life proposal in the list carries its premium frequency, so its quoted premium (one instalment, OQ-164) can be given its period.</summary>
public sealed class LifeProposalListTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;

    [Fact]
    public async Task AProposalInTheList_CarriesItsPremiumFrequency_AndNoneWhileItHasNone_BR164()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "br164-reader", [LifePermissions.ProposalRead]);
        var applicant = Guid.NewGuid();
        var annual = await rows.Insert(T, "life.proposal", ("applicant_party_id", applicant), ("status", "DRAFT"), ("currency", "ZAR"), ("frequency", "ANNUAL"));
        var none = await rows.Insert(T, "life.proposal", ("applicant_party_id", applicant), ("status", "DRAFT"), ("currency", "ZAR"), ("frequency", ""));

        var response = await factory.ClientFor(T, "br164-reader").GetAsync($"/api/v1/life/proposals?applicantPartyId={applicant}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var items = (await response.Json()).GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("id").GetGuid());
        items[annual].GetProperty("frequency").GetString().ShouldBe("ANNUAL");
        items[none].GetProperty("frequency").ValueKind.ShouldBe(JsonValueKind.Null);
    }
}
