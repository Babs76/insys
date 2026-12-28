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
using Insys.ClaimsFramework.Contracts;
using Insys.Finance.Contracts;
using Insys.Identity.Contracts;
using Insys.Party.Contracts;
using Insys.Testing;
using Insys.Workflow.Contracts;

namespace Insys.IntegrationTests;

/// <summary>DE-053: lists that mixed every state now take a status, filtered in the query so paging holds.</summary>
public sealed class StatusFilterTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly Guid T = DatabaseFixture.TenantA;

    [Fact]
    public async Task ProcessesUsersRequestsExportsReturnsAndFraudCases_FilterByStatus_DE053()
    {
        var factory = await fixture.Host();
        var rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "de053-reader", WorkflowPermissions.ProcessRead, IdentityPermissions.UserRead, PartyPermissions.DataSubjectRead,
            FinancePermissions.GlExportRead, FinancePermissions.TaxReturnRead, ClaimsPermissions.FraudCaseRead, IdentityPermissions.AccessReviewRead);
        var client = factory.ClientFor(T, "de053-reader");
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var someone = Guid.CreateVersion7();

        Task<Guid> Process(string state) => rows.Insert(T, "workflow.process_instance", ("process_code", "DE053"), ("process_version", 1), ("business_ref_type", "CLAIM"),
            ("business_ref_id", Guid.CreateVersion7()), ("state", state), ("started_at", now));
        var suspended = await Process("SUSPENDED:REVIEW");
        var running = await Process("REVIEW");
        await Check(client, "workflow/processes?status=Suspended", suspended, running);
        await Check(client, "workflow/processes?status=Running", running, suspended);

        var invited = await rows.Insert(T, "iam.user_account", ("username", "de053-invited"), ("display_name", "Invited"), ("status", "INVITED"), ("idp_code", "OIDC"),
            ("external_subject", "de053-invited"));
        var active = await fixture.Database.UserWithPermissions(T, "de053-active", IdentityPermissions.UserRead);
        await Check(client, "identity/users?status=Invited", invited, active);

        Task<Guid> Request(string number, string status) => rows.Insert(T, "party.data_subject_request", ("request_number", number), ("party_id", Guid.CreateVersion7()),
            ("request_type", "ACCESS"), ("received_on", today), ("due_on", today.AddDays(30)), ("status", status));
        var received = await Request("DSR-DE053-1", "RECEIVED");
        var refused = await Request("DSR-DE053-2", "REFUSED");
        await Check(client, "party/data-subject-requests?status=RECEIVED", received, refused);

        var sent = await rows.Insert(T, "finance.gl_export_batch", ("created_at", now), ("status", "SENT"));
        var acknowledged = await rows.Insert(T, "finance.gl_export_batch", ("created_at", now), ("status", "ACKNOWLEDGED"));
        await Check(client, "finance/gl-exports?status=Acknowledged", acknowledged, sent);

        Task<Guid> Return(string number, string status) => rows.Insert(T, "finance.tax_return", ("return_number", number), ("tax_code", "VAT"), ("account_code", "VAT"),
            ("currency", "ZAR"), ("period_start", today.AddDays(-30)), ("period_end", today), ("output_total", 10m), ("input_total", 5m), ("status", status), ("prepared_by", someone));
        var prepared = await Return("TR-DE053-1", "PREPARED");
        var rejected = await Return("TR-DE053-2", "REJECTED");
        await Check(client, "finance/tax-returns?status=PREPARED", prepared, rejected);

        Task<Guid> Fraud(string number, string status) => rows.Insert(T, "claims.fraud_case", ("case_number", number), ("domain", "GENERAL"), ("policy_ref", Guid.CreateVersion7()),
            ("indicator_codes", new[] { "LATE_NOTIFICATION" }), ("status", status), ("opened_by", someone), ("investigator_id", someone));
        var opened = await Fraud("FC-DE053-1", "OPENED");
        var investigating = await Fraud("FC-DE053-2", "INVESTIGATING");
        await Check(client, "claims/fraud-cases?status=INVESTIGATING", investigating, opened);

        Task<Guid> Review(string status) => rows.Insert(T, "iam.access_review", ("scope", "ALL_USERS"), ("reviewer_id", active), ("due_date", today.AddDays(10)),
            ("status", status), ("items_total", 0), ("items_revoked", 0));
        var openReview = await Review("OPEN");
        var completedReview = await Review("COMPLETED");
        await Check(client, "identity/access-reviews?status=Completed", completedReview, openReview);

        (await client.GetAsync("/api/v1/identity/users?status=NotAStatus")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task Check(HttpClient client, string list, Guid wanted, Guid other)
    {
        var seen = new List<Guid>();
        string? cursor = null;
        for (var page = 0; page < 100; page++)
        {
            var response = await client.GetAsync($"/api/v1/{list}&limit=50{(cursor is null ? "" : $"&cursor={cursor}")}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{list}: {await response.Content.ReadAsStringAsync()}");
            var body = await response.Json();
            seen.AddRange(body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
            if (body.GetProperty("nextCursor").ValueKind == JsonValueKind.Null)
            {
                break;
            }

            cursor = body.GetProperty("nextCursor").GetString();
        }

        seen.ShouldContain(wanted, list);
        seen.ShouldNotContain(other, list);
    }
}
