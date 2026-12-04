/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : INSYS
 * COMPONENT     : Integration tests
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
}
