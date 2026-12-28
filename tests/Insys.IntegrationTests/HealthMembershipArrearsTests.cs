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
using Insys.Health.Contracts;

namespace Insys.IntegrationTests;

/// <summary>
/// BR-163: a membership in grace reads Active, so its view carries its arrears: since when, the grace's end, when it is suspended if still unpaid, and whether
/// claims are held (F006). A membership with nothing unpaid has none.
/// </summary>
public sealed class HealthMembershipArrearsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;

    [Fact]
    public async Task AMembershipInArrears_ShowsItsGraceAndHeldClaims_AndOneWithNothingUnpaidShowsNone_BR163()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "br163-reader", [HealthPermissions.MembershipRead]);
        var client = factory.ClientFor(T, "br163-reader");
        var inGrace = await rows.Insert(T, "health.membership", ("currency", "ZAR"), ("status", "ACTIVE"), ("arrears_since", new DateOnly(2026, 11, 1)),
            ("grace_until", new DateOnly(2026, 11, 30)), ("suspend_on", new DateOnly(2026, 12, 1)), ("suspended_for_arrears_on", DBNull.Value),
            ("termination_notice_ends", DBNull.Value));
        var paidUp = await rows.Insert(T, "health.membership", ("currency", "ZAR"), ("status", "ACTIVE"), ("arrears_since", DBNull.Value), ("grace_until", DBNull.Value),
            ("suspend_on", DBNull.Value), ("suspended_for_arrears_on", DBNull.Value), ("termination_notice_ends", DBNull.Value));

        var response = await client.GetAsync($"/api/v1/health/memberships/{inGrace}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var view = await response.Json();
        view.GetProperty("status").GetString().ShouldBe("Active");
        var arrears = view.GetProperty("arrears");
        arrears.GetProperty("arrearsSince").GetString().ShouldBe("2026-11-01");
        arrears.GetProperty("graceUntil").GetString().ShouldBe("2026-11-30");
        arrears.GetProperty("suspendOn").GetString().ShouldBe("2026-12-01");
        arrears.GetProperty("suspendedForArrearsOn").ValueKind.ShouldBe(JsonValueKind.Null);
        arrears.GetProperty("claimsHeld").GetBoolean().ShouldBeTrue();

        var paid = await (await client.GetAsync($"/api/v1/health/memberships/{paidUp}")).Json();
        paid.GetProperty("arrears").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    /// <summary>
    /// DE-057: a membership suspended for arrears that were then paid, where the grace rule does not reinstate on payment, waits for staff to decide; it is
    /// marked, and listed by asking for it. One still in arrears is not.
    /// </summary>
    [Fact]
    public async Task ASuspendedMembershipWhoseArrearsArePaid_IsMarkedAndListed_AsAwaitingReinstatement_DE057()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "de057-reader", [HealthPermissions.MembershipRead]);
        var client = factory.ClientFor(T, "de057-reader");
        var principal = Guid.NewGuid();
        var paidWhileSuspended = await rows.Insert(T, "health.membership", ("principal_party_id", principal), ("currency", "ZAR"), ("status", "SUSPENDED"),
            ("arrears_since", DBNull.Value), ("grace_until", DBNull.Value), ("suspend_on", DBNull.Value), ("suspended_for_arrears_on", new DateOnly(2026, 10, 1)),
            ("termination_notice_ends", new DateOnly(2026, 12, 31)));
        var stillOwing = await rows.Insert(T, "health.membership", ("principal_party_id", principal), ("currency", "ZAR"), ("status", "SUSPENDED"),
            ("arrears_since", new DateOnly(2026, 8, 1)), ("grace_until", new DateOnly(2026, 8, 31)), ("suspend_on", new DateOnly(2026, 9, 1)),
            ("suspended_for_arrears_on", new DateOnly(2026, 9, 1)), ("termination_notice_ends", new DateOnly(2026, 11, 30)));

        var view = await (await client.GetAsync($"/api/v1/health/memberships/{paidWhileSuspended}")).Json();
        (view.GetProperty("status").GetString(), view.GetProperty("awaitingReinstatement").GetBoolean(), view.GetProperty("arrears").ValueKind)
            .ShouldBe(("Suspended", true, JsonValueKind.Null));
        (await (await client.GetAsync($"/api/v1/health/memberships/{stillOwing}")).Json()).GetProperty("awaitingReinstatement").GetBoolean().ShouldBeFalse();

        async Task<Guid[]> Listed(string filter) =>
            (await (await client.GetAsync($"/api/v1/health/memberships?principalPartyId={principal}{filter}")).Json()).GetProperty("items").EnumerateArray()
            .Select(m => m.GetProperty("id").GetGuid()).ToArray();
        (await Listed("&awaitingReinstatement=true")).ShouldBe([paidWhileSuspended]);
        (await Listed("&awaitingReinstatement=false")).ShouldBe([stillOwing]);
        (await Listed("")).Length.ShouldBe(2);
    }
}
