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
using Insys.General.Contracts;
using Insys.Party.Contracts;
using Insys.Rating.Contracts;
using Insys.Workflow.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// Co-insurance slice 1 (A-001 design note (c)) through the API, the outbox and General's contract, on a tenant of its own: the arrangement a quote is
/// offered on and its checks (GEN-009), the policy's figures at 100% and at the tenant's share (GEN-010), a share changed by an approved, effective-dated
/// endorsement, and a policy without an arrangement, 100% own share and unchanged (GEN-014). Slice 4: Reinsurance cedes only the tenant's share, and
/// re-cedes from the date of an endorsement that changes it (GEN-012); a policy without an arrangement cedes as before (GEN-014). Slice 2 (GEN-010,
/// decision A-1; Ade, 2 January 2027): leading, the tenant bills 100%, pays commission on it, and records each follower's payable, its share less
/// its share of commission and less the lead fee; following, it bills its own share and pays commission on it only if the arrangement says so.
/// Slice 3 (GEN-011; Ade's decisions record of 2 January 2027, row "228 slice 3"): a claim is kept at 100% with each share by the arrangement on its loss
/// date; leading, each follower owes its share of each payment, invoiced to it, less its share of each recovery, and is told at registration and at
/// payment; following, the tenant owes the lead its own share; a notice the tenant hasn't configured is dropped, not parked.
/// </summary>
public sealed class GeneralCoInsuranceTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly DateOnly From = Today.AddYears(-2);
    private const string Product = "CI-GMOT";

    private static readonly string[] MakerPermissions =
    [
        GeneralPermissions.RiskRead, GeneralPermissions.RiskCreate, GeneralPermissions.QuoteRead, GeneralPermissions.QuoteCreate, GeneralPermissions.QuoteUpdate,
        GeneralPermissions.PolicyRead, GeneralPermissions.PolicyCreate, GeneralPermissions.EndorsementRead, GeneralPermissions.EndorsementCreate,
        RatingPermissions.CalculationCreate, RatingPermissions.CalculationRead, Insys.Billing.Contracts.BillingPermissions.InvoiceRead,
        GeneralPermissions.ClaimRead, GeneralPermissions.ClaimCreate, GeneralPermissions.RecoveryUpdate, Insys.Billing.Contracts.BillingPermissions.AccountCreate,
    ];

    private InsysApiFactory _factory = null!;
    private Guid _tenant;
    private string _code = "";
    private HttpClient _maker = null!;
    private HttpClient _checker = null!;
    private RowFiller _rows = null!;
    private readonly Dictionary<(string, Guid), Guid> _deliveries = [];

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        _tenant = Guid.CreateVersion7();
        _code = "CI" + suffix.ToUpperInvariant();
        await fixture.Database.SeedTenant(_tenant, _code);
        await fixture.Database.UserWithPermissions(_tenant, $"ci-maker-{suffix}", MakerPermissions);
        var checker = await fixture.Database.UserWithPermissions(_tenant, $"ci-checker-{suffix}", WorkflowPermissions.ApprovalRead, WorkflowPermissions.ApprovalApprove);
        var approver = await fixture.Database.RoleWithPermissions(_tenant);
        await fixture.Database.AssignRole(_tenant, checker, approver);
        await Seed("workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", $"AUTH-END-{suffix}", ("role_code", approver),
            ("transaction_type", GeneralApprovals.EndorsementApprovalType), ("limit_value", 100_000_000m), ("delegation_allowed", false));
        _maker = _factory.ClientFor(_tenant, $"ci-maker-{suffix}");
        _checker = _factory.ClientFor(_tenant, $"ci-checker-{suffix}");
        await World();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task AQuotesArrangement_IsChecked_BecomesThePolicys_WithItsFiguresAtTheTenantsShare_AndAnApprovedEndorsementChangesItFromItsDate_GEN009_GEN010()
    {
        var vehicle = await Vehicle();
        var coInsurer = await Party(PartyRoleCodes.CoInsurer);
        var notCoInsurer = await Party(null);

        object Arrangement(Guid party, decimal own, decimal theirs) => new { ownRole = "Lead", ownSharePct = own, coInsurers = new[] { new { partyId = party, role = "Follower", sharePct = theirs } } };
        (await (await QuoteRequest(vehicle, Arrangement(notCoInsurer, 60m, 40m))).Code()).ShouldBe("GENERAL_COINSURER_ROLE_MISSING", "a co-insurer holds the CO_INSURER role");
        (await (await QuoteRequest(vehicle, Arrangement(coInsurer, 60m, 30m))).Code()).ShouldBe("GENERAL_COINSURANCE_NOT_100");
        (await (await QuoteRequest(vehicle, Arrangement(coInsurer, 40m, 60m))).Code()).ShouldBe("GENERAL_COINSURANCE_ABOVE_LEAD");

        var created = await QuoteRequest(vehicle, Arrangement(coInsurer, 60m, 40m));
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var quote = await created.Json();
        quote.GetProperty("coInsurance").GetProperty("ownSharePct").GetDecimal().ShouldBe(60m);
        quote.GetProperty("ownShare").ShouldSatisfyAllConditions(s => s.GetProperty("sharePct").GetDecimal().ShouldBe(60m),
            s => s.GetProperty("sumInsured").GetDecimal().ShouldBe(60_000m), s => s.GetProperty("annualPremium").ValueKind.ShouldBe(JsonValueKind.Null, "not yet rated"));

        var policyId = await Issue(quote.GetProperty("id").GetGuid());
        var policy = await Get($"/api/v1/general/policies/{policyId}");
        var annual = policy.GetProperty("annualPremium").GetDecimal();
        annual.ShouldBe(3_050m, "rated at 100%: 100,000 × 0.03 + 50");
        var version = policy.GetProperty("coInsurance").EnumerateArray().ShouldHaveSingleItem();
        version.GetProperty("effectiveFrom").GetString().ShouldBe(Today.ToString("yyyy-MM-dd"));
        version.GetProperty("ownRole").GetString().ShouldBe("Lead");
        version.GetProperty("coInsurers").EnumerateArray().Single().GetProperty("partyId").GetGuid().ShouldBe(coInsurer);
        policy.GetProperty("ownShare").ShouldSatisfyAllConditions(s => s.GetProperty("sharePct").GetDecimal().ShouldBe(60m),
            s => s.GetProperty("annualPremium").GetDecimal().ShouldBe(1_830m), s => s.GetProperty("sumInsured").GetDecimal().ShouldBe(60_000m),
            s => s.GetProperty("coverages").EnumerateArray().Sum(c => c.GetProperty("premium").GetDecimal()).ShouldBe(1_830m));
        (await Payload("general.GeneralPolicyIssued", policyId, "coInsurance")).ShouldNotBeNull().GetProperty("ownSharePct").GetDecimal().ShouldBe(60m);
        var contract = _factory.Services.GetRequiredService<IGeneralCoInsurance>();
        (await contract.InEffect(_tenant, policyId, Today, CancellationToken.None)).ShouldNotBeNull()
            .ShouldSatisfyAllConditions(v => v.OwnRole.ShouldBe(CoInsuranceRoles.Lead), v => v.CoInsurers.Single().Role.ShouldBe(CoInsuranceRoles.Follower));

        // After issue a share changes only by a CO_INSURANCE endorsement, effective-dated, approved by a second person.
        (await (await _maker.Send(HttpMethod.Post, $"/api/v1/general/policies/{policyId}/endorsements",
            new { endorsementType = "CO_INSURANCE", effectiveDate = Today, changes = Array.Empty<object>() }, idempotent: true)).Code()).ShouldBe("VALIDATION_FAILED");
        var effective = Today.AddDays(30);
        var changed = new
        {
            effectiveDate = effective,
            coInsurance = new { ownRole = "Follower", ownSharePct = 30m, coInsurers = new[] { new { partyId = coInsurer, role = "Lead", sharePct = 70m } } },
        };
        (await (await _maker.Send(HttpMethod.Post, $"/api/v1/general/policies/{policyId}/co-insurance-endorsements", changed, idempotent: true)).Code())
            .ShouldBe("GENERAL_CODE_NOT_IN_FORCE", "the tenant hasn't the CO_INSURANCE endorsement type yet");
        await Seed("general.cfg_endorsement_types", "EFFECTIVE", "CO_INSURANCE", ("premium_method", "NONE"), ("documents", Array.Empty<string>()), ("requires_underwriting", false));
        var drafted = await _maker.Send(HttpMethod.Post, $"/api/v1/general/policies/{policyId}/co-insurance-endorsements", changed, idempotent: true);
        drafted.StatusCode.ShouldBe(HttpStatusCode.Created, await drafted.Content.ReadAsStringAsync());
        var endorsement = await drafted.Json();
        var endorsementId = endorsement.GetProperty("id").GetGuid();
        (endorsement.GetProperty("status").GetString(), endorsement.GetProperty("premiumDelta").GetDecimal()).ShouldBe(("Rated", 0m));
        endorsement.GetProperty("newCoInsurance").GetProperty("ownRole").GetString().ShouldBe("Follower");
        (await _maker.PostAsync($"/api/v1/general/endorsements/{endorsementId}/submit", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        var approval = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", _tenant), ("r", GeneralApprovals.EndorsementBusinessRefType), ("i", endorsementId));
        (await _checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();

        (await Get($"/api/v1/general/endorsements/{endorsementId}")).GetProperty("status").GetString().ShouldBe("Applied");
        policy = await Get($"/api/v1/general/policies/{policyId}");
        policy.GetProperty("annualPremium").GetDecimal().ShouldBe(annual, "rating stays at 100%: the premium doesn't change");
        var versions = policy.GetProperty("coInsurance").EnumerateArray().ToList();
        versions.Count.ShouldBe(2);
        versions[1].ShouldSatisfyAllConditions(v => v.GetProperty("effectiveFrom").GetString().ShouldBe(effective.ToString("yyyy-MM-dd")),
            v => v.GetProperty("endorsementId").GetGuid().ShouldBe(endorsementId), v => v.GetProperty("ownSharePct").GetDecimal().ShouldBe(30m));
        policy.GetProperty("ownShare").GetProperty("sharePct").GetDecimal().ShouldBe(60m, "today the issued arrangement is still in effect");
        (await contract.InEffect(_tenant, policyId, effective.AddDays(-1), CancellationToken.None))!.OwnSharePct.ShouldBe(60m);
        (await contract.InEffect(_tenant, policyId, effective, CancellationToken.None))!.ShouldSatisfyAllConditions(v => v.OwnRole.ShouldBe(CoInsuranceRoles.Follower),
            v => v.OwnSharePct.ShouldBe(30m), v => v.EndorsementId.ShouldBe(endorsementId), v => v.CoInsurers.Single().Role.ShouldBe(CoInsuranceRoles.Lead));
        (await contract.Versions(_tenant, policyId, CancellationToken.None)).Count.ShouldBe(2);
        (await Payload("general.GeneralPolicyEndorsed", policyId, "coInsurance")).ShouldNotBeNull().GetProperty("ownSharePct").GetDecimal().ShouldBe(30m);
        (await contract.Versions(Guid.CreateVersion7(), policyId, CancellationToken.None)).ShouldBeEmpty("another tenant reads nothing (row-level security)");
    }

    [Fact]
    public async Task APolicyWithoutAnArrangement_Is100PercentOwnShare_WithItsFiguresAndEventsUnchanged_GEN014()
    {
        var created = await QuoteRequest(await Vehicle(), null);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var quote = await created.Json();
        quote.GetProperty("coInsurance").ValueKind.ShouldBe(JsonValueKind.Null);
        var policyId = await Issue(quote.GetProperty("id").GetGuid());

        var policy = await Get($"/api/v1/general/policies/{policyId}");
        policy.GetProperty("coInsurance").EnumerateArray().ShouldBeEmpty();
        var annual = policy.GetProperty("annualPremium").GetDecimal();
        annual.ShouldBe(3_050m);
        var share = policy.GetProperty("ownShare");
        (share.GetProperty("sharePct").GetDecimal(), share.GetProperty("annualPremium").GetDecimal(), share.GetProperty("sumInsured").GetDecimal())
            .ShouldBe((100m, annual, 100_000m), "100% own share: the figures are the policy's own");
        var coverages = policy.GetProperty("risks").EnumerateArray().SelectMany(r => r.GetProperty("coverages").EnumerateArray())
            .Select(c => (c.GetProperty("coverageCode").GetString(), c.GetProperty("sumInsured").GetDecimal(), c.GetProperty("premium").GetDecimal())).Order().ToList();
        share.GetProperty("coverages").EnumerateArray().Select(c => (c.GetProperty("coverageCode").GetString(), c.GetProperty("sumInsured").GetDecimal(), c.GetProperty("premium").GetDecimal()))
            .Order().ToList().ShouldBe(coverages);

        var issued = await Payload("general.GeneralPolicyIssued", policyId, null);
        issued.ShouldNotBeNull().GetProperty("annualPremium").GetDecimal().ShouldBe(annual);
        (issued.Value.TryGetProperty("coInsurance", out var none) ? none.ValueKind : JsonValueKind.Null).ShouldBe(JsonValueKind.Null, "the issue event carries no arrangement");
        var contract = _factory.Services.GetRequiredService<IGeneralCoInsurance>();
        (await contract.Versions(_tenant, policyId, CancellationToken.None)).ShouldBeEmpty();
        (await contract.InEffect(_tenant, policyId, Today, CancellationToken.None)).ShouldBeNull();
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM general.policy_co_insurance WHERE tenant_id = @t AND policy_id = @p", ("t", _tenant), ("p", policyId)))
            .ShouldBe(0);

        // GEN-014: Reinsurance cedes it exactly as before, on its 100% figures: 70% of 100,000 and of 3,050 under the 30% retention quota share.
        await _factory.DrainOutbox();
        (await Cessions(policyId)).ShouldBe(["100000.00:3050.00:70000.00:2135.00:none"]);
    }

    [Fact]
    public async Task Reinsurance_CedesOnlyTheTenantsShare_AndAnEndorsementThatChangesTheShareReCedesFromItsDate_GEN012()
    {
        var coInsurer = await Party(PartyRoleCodes.CoInsurer);
        var created = await QuoteRequest(await Vehicle(),
            new { ownRole = "Lead", ownSharePct = 60m, coInsurers = new[] { new { partyId = coInsurer, role = "Follower", sharePct = 40m } } });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var policyId = await Issue((await created.Json()).GetProperty("id").GetGuid());
        await _factory.DrainOutbox();

        // The tenant's 60%: 60,000 and 1,830; 70% of it is ceded. The followers' 40% is never ceded.
        var issued = await Cessions(policyId);
        issued.ShouldBe(["60000.00:1830.00:42000.00:1281.00:none"]);

        await Seed("general.cfg_endorsement_types", "EFFECTIVE", "CO_INSURANCE", ("premium_method", "NONE"), ("documents", Array.Empty<string>()), ("requires_underwriting", false));
        var drafted = await _maker.Send(HttpMethod.Post, $"/api/v1/general/policies/{policyId}/co-insurance-endorsements", new
        {
            effectiveDate = Today.AddDays(30),
            coInsurance = new { ownRole = "Follower", ownSharePct = 30m, coInsurers = new[] { new { partyId = coInsurer, role = "Lead", sharePct = 70m } } },
        }, idempotent: true);
        drafted.StatusCode.ShouldBe(HttpStatusCode.Created, await drafted.Content.ReadAsStringAsync());
        var endorsementId = (await drafted.Json()).GetProperty("id").GetGuid();
        (await _maker.PostAsync($"/api/v1/general/endorsements/{endorsementId}/submit", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        var approval = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", _tenant), ("r", GeneralApprovals.EndorsementBusinessRefType), ("i", endorsementId));
        (await _checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();

        // Re-ceded at the 30% in effect from the endorsement's date, as a new cession superseding the first, which stays as it was (REI-002).
        var cessions = await Cessions(policyId);
        cessions.Count.ShouldBe(2);
        cessions[0].ShouldBe(issued[0], "the superseded cession is never changed");
        cessions[1].ShouldBe("30000.00:915.00:21000.00:640.50:supersedes");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM integration.dead_letter_message WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(0L);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM integration.parked_delivery WHERE tenant_id = @t AND consumer LIKE 'reinsurance.%'", ("t", _tenant)))
            .ShouldBe(0L, "no Reinsurance delivery is parked");
    }

    [Fact]
    public async Task Leading_Bills100Percent_AndEachFollowersPayable_IsItsShareLessItsShareOfCommissionLessTheLeadFee_GEN010()
    {
        await Commission();
        var first = await Party(PartyRoleCodes.CoInsurer);
        var second = await Party(PartyRoleCodes.CoInsurer);
        var created = await QuoteRequest(await Vehicle(), new
        {
            ownRole = "Lead", ownSharePct = 60m, leadFeePct = 2.5m,
            coInsurers = new[] { new { partyId = first, role = "Follower", sharePct = 25m }, new { partyId = second, role = "Follower", sharePct = 15m } },
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var policyId = await Issue((await created.Json()).GetProperty("id").GetGuid());
        await SoldBy(policyId);
        await _factory.DrainOutbox();

        var version = (await Get($"/api/v1/general/policies/{policyId}")).GetProperty("coInsurance").EnumerateArray().Single();
        (version.GetProperty("leadFeePct").GetDecimal(), version.GetProperty("commissionOnOwnShare").GetBoolean()).ShouldBe((2.5m, false));
        (await Payload("general.GeneralPolicyIssued", policyId, "coInsurance")).ShouldNotBeNull().GetProperty("leadFeePct").GetDecimal().ShouldBe(2.5m);

        // Billed at 100%: the first monthly instalment of 3,050 is 254.17, and the 10% commission on it 25.42.
        (await Invoices(policyId)).ShouldBe(["254.17"]);
        (await Commissions(policyId)).ShouldBe(["25.42"]);

        // 25%: 63.54 of premium (63.5425), 1.59 lead fee (2.5% of 63.54 is 1.5885), 6.36 of commission (6.355), so 55.59 payable.
        // 15%: 38.13 (38.1255), 0.95 (0.95325), 3.81 (3.813), so 33.37. The tenant, as lead, keeps the remainder of every figure.
        var entries = await Payables($"policyRef={policyId}");
        entries.Select(e => e.GetProperty("coInsurerPartyId").GetGuid()).Distinct().Order().ShouldBe(new[] { first, second }.Order());
        Figures(entries, first).ShouldBe(["PREMIUM:63.54:0.00:1.59:61.95", "COMMISSION:0.00:6.36:0.00:-6.36"]);
        Figures(entries, second).ShouldBe(["PREMIUM:38.13:0.00:0.95:37.18", "COMMISSION:0.00:3.81:0.00:-3.81"]);
        entries.Where(e => e.GetProperty("coInsurerPartyId").GetGuid() == first).Sum(e => e.GetProperty("amount").GetDecimal()).ShouldBe(55.59m);
        entries.Where(e => e.GetProperty("coInsurerPartyId").GetGuid() == second).Sum(e => e.GetProperty("amount").GetDecimal()).ShouldBe(33.37m);
        (await Payables($"coInsurerPartyId={second}")).Count.ShouldBe(2);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM billing.outbox_event WHERE tenant_id = @t AND event_type = 'billing.CoInsurerPayableRecorded'",
            ("t", _tenant))).ShouldBe(4L, "each entry is published, for the co-insurer statements (GEN-013)");

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM integration.dead_letter_message WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(0L);

        // A credit note of 100.00 net on the invoice, and 10.00 of its commission clawed back: each follower's share is taken back, the lead fee with it.
        var invoice = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM billing.invoice WHERE tenant_id = @t AND policy_ref = @p", ("t", _tenant), ("p", policyId));
        var entitlement = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM commission.commission_entitlement WHERE tenant_id = @t AND policy_ref = @p",
            ("t", _tenant), ("p", policyId));
        var creditNote = Guid.CreateVersion7();
        var credit = new Insys.Billing.Contracts.CreditNoteIssued(creditNote, "CN-CI-1", invoice, Guid.CreateVersion7(), "GENERAL", policyId, Today, "ZAR", 100m, "CANCELLATION");
        var clawback = new Insys.Distribution.Contracts.CommissionClawedBack(Guid.CreateVersion7(), entitlement, "BRK-CI", "GENERAL", policyId, 10m, "ZAR", "POLICY_CANCELLED", Today);
        await Deliver(credit, "billing.CreditNoteIssued", creditNote);
        await Deliver(credit, "billing.CreditNoteIssued", creditNote); // a redelivery records nothing more
        await Deliver(clawback, "commission.CommissionClawedBack", clawback.ClawbackId);
        entries = await Payables($"coInsurerPartyId={first}");
        Figures(entries, first).ShouldBe(["PREMIUM:63.54:0.00:1.59:61.95", "COMMISSION:0.00:6.36:0.00:-6.36", "PREMIUM_CREDIT:-25.00:0.00:-0.63:-24.37",
            "COMMISSION_CLAWBACK:0.00:-2.50:0.00:2.50"], "25% of 100.00 is 25.00, its 2.5% lead fee 0.625, so 0.63; 25% of 10.00 is 2.50");
        entries.Sum(e => e.GetProperty("amount").GetDecimal()).ShouldBe(33.72m, "55.59 - 24.37 + 2.50");

        // Another tenant's module role reads none of the entries (row-level security).
        await using var connection = new Npgsql.NpgsqlConnection(fixture.Database.ConnectionFor("insys_billing"));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var set = new Npgsql.NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", connection, transaction))
        {
            set.Parameters.AddWithValue("t", Guid.CreateVersion7().ToString());
            await set.ExecuteScalarAsync();
        }

        await using var count = new Npgsql.NpgsqlCommand("SELECT count(*) FROM billing.co_insurer_payable WHERE policy_ref = @p", connection, transaction);
        count.Parameters.AddWithValue("p", policyId);
        ((long)(await count.ExecuteScalarAsync())!).ShouldBe(0L);
    }

    [Fact]
    public async Task ALeadFeeOf0_TheDefault_LeavesEachFollowersShareLessItsCommission_GEN010_GEN014()
    {
        await Commission();
        var follower = await Party(PartyRoleCodes.CoInsurer);
        var created = await QuoteRequest(await Vehicle(), new { ownRole = "Lead", ownSharePct = 60m, coInsurers = new[] { new { partyId = follower, role = "Follower", sharePct = 40m } } });
        var policyId = await Issue((await created.Json()).GetProperty("id").GetGuid());
        await SoldBy(policyId);
        await _factory.DrainOutbox();

        (await Invoices(policyId)).ShouldBe(["254.17"]);
        // 40%: 101.67 (101.668), no lead fee, 10.17 of the 25.42 commission (10.168).
        Figures(await Payables($"policyRef={policyId}"), follower).ShouldBe(["PREMIUM:101.67:0.00:0.00:101.67", "COMMISSION:0.00:10.17:0.00:-10.17"]);

        // A policy without an arrangement bills and pays commission as before, and owes no co-insurer anything.
        var plain = await Issue((await (await QuoteRequest(await Vehicle(), null)).Json()).GetProperty("id").GetGuid());
        await SoldBy(plain);
        await _factory.DrainOutbox();
        (await Invoices(plain)).ShouldBe(["254.17"]);
        (await Commissions(plain)).ShouldBe(["25.42"]);
        (await Payables($"policyRef={plain}")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Following_BillsTheOwnShareOnly_AndPaysCommissionOnItOnlyIfTheArrangementSaysSo_GEN010()
    {
        await Commission();
        var lead = await Party(PartyRoleCodes.CoInsurer);
        object Following(bool commission) => new
        {
            ownRole = "Follower", ownSharePct = 40m, commissionOnOwnShare = commission, coInsurers = new[] { new { partyId = lead, role = "Lead", sharePct = 60m } },
        };
        (await (await QuoteRequest(await Vehicle(), new
        {
            ownRole = "Follower", ownSharePct = 40m, leadFeePct = 1m, coInsurers = new[] { new { partyId = lead, role = "Lead", sharePct = 60m } },
        })).Code()).ShouldBe("GENERAL_COINSURANCE_INVALID", "a following tenant keeps no lead fee");

        var noCommission = await Issue((await (await QuoteRequest(await Vehicle(), Following(false))).Json()).GetProperty("id").GetGuid());
        var withCommission = await Issue((await (await QuoteRequest(await Vehicle(), Following(true))).Json()).GetProperty("id").GetGuid());
        await SoldBy(noCommission);
        await SoldBy(withCommission);
        await _factory.DrainOutbox();

        // 40% of 3,050 is 1,220 a year, 101.67 a month: the tenant bills its own share only.
        (await Invoices(noCommission)).ShouldBe(["101.67"]);
        (await Invoices(withCommission)).ShouldBe(["101.67"]);
        (await Commissions(noCommission)).ShouldBeEmpty("the lead normally pays the intermediary");
        (await Commissions(withCommission)).ShouldBe(["10.17"], "10% of the own share's 101.67");
        (await Payables($"policyRef={noCommission}")).ShouldBeEmpty("a following tenant owes no co-insurer");
        (await Payables($"policyRef={withCommission}")).ShouldBeEmpty();
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM integration.dead_letter_message WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(0L);
    }

    [Fact]
    public async Task Leading_AClaimIsKeptAt100Percent_WithEachShareByTheVersionOnTheLossDate_EachFollowerOwesItsSharePaidLessRecovered_InvoicedAndTold_GEN011()
    {
        var first = await Party(PartyRoleCodes.CoInsurer);
        var second = await Party(PartyRoleCodes.CoInsurer);
        var vehicle = await Vehicle();
        var created = await QuoteRequest(vehicle, new
        {
            ownRole = "Lead", ownSharePct = 60m,
            coInsurers = new[] { new { partyId = first, role = "Follower", sharePct = 25m }, new { partyId = second, role = "Follower", sharePct = 15m } },
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var policyId = await Issue((await created.Json()).GetProperty("id").GetGuid());
        await _factory.DrainOutbox();
        var issuedCessions = await Cessions(policyId);
        issuedCessions.ShouldBe(["60000.00:1830.00:42000.00:1281.00:none"], "the tenant cedes only its own share (GEN-012)");

        // From the 10th day the shares are 50%, 30% and 20%; the loss is on the 15th, so its claim is shared by the changed version, not today's.
        var effective = Today.AddDays(10);
        await Endorse(policyId, effective, new
        {
            ownRole = "Lead", ownSharePct = 50m,
            coInsurers = new[] { new { partyId = first, role = "Follower", sharePct = 30m }, new { partyId = second, role = "Follower", sharePct = 20m } },
        });
        await ClaimsWorld(configureNotices: true);
        await Account(first);
        await Account(second);
        var lossDate = Today.AddDays(15);
        var (claim, number) = await RegisteredClaim(policyId, vehicle, lossDate);

        // At registration each follower is told, so it can reserve; a General claim registers without a reserve, so it is 0 then (OQ-253 item 4).
        var losses = await Notices(claim, Insys.Communications.Contracts.NotificationTypes.CoInsurerLossNotice);
        losses.Keys.Order().ShouldBe(new[] { first, second }.Order());
        losses[first].ShouldBe($"claim_number={number}|currency=ZAR|loss_date={lossDate:yyyy-MM-dd}|policy_number={await PolicyNumber(policyId)}|reserve=0.00|reserve_share=0.00|share_pct=30");
        (await Notices(claim, Insys.Communications.Contracts.NotificationTypes.CoInsurerClaimPaid)).ShouldBeEmpty("nothing is paid yet");

        // The reserve at 100% is the Claims Framework's; each share of it is to the cent, and the lead keeps the remainder.
        await Reserve(number, 40_000.10m);
        var view = (await Get($"/api/v1/general/claims/{claim}")).GetProperty("coInsurance");
        (view.GetProperty("sequence").GetInt32(), view.GetProperty("effectiveFrom").GetString(), view.GetProperty("ownRole").GetString(), view.GetProperty("ownSharePct").GetDecimal())
            .ShouldBe((2, effective.ToString("yyyy-MM-dd"), "Lead", 50m));
        Shares(view).ShouldBe(["tenant:Lead:50:20000.05:0.00:0.00:0.00", $"{first}:Follower:30:12000.03:0.00:0.00:0.00", $"{second}:Follower:20:8000.02:0.00:0.00:0.00"],
            "30% of 40,000.10 is 12,000.03, 20% is 8,000.02");

        // Paid 35,000.02 (gross): 30% is 10,500.006, so 10,500.01; 20% is 7,000.004, so 7,000.00. Each follower owes its share, invoiced to it (X5), and is told.
        await Pay(claim, number, 35_000.02m);
        var entries = await ClaimShares($"claimRef={claim}");
        ClaimShareFigures(entries, first).ShouldBe(["RECEIVABLE:CLAIM_PAYMENT:30.0000:35000.02:10500.01:invoiced"]);
        ClaimShareFigures(entries, second).ShouldBe(["RECEIVABLE:CLAIM_PAYMENT:20.0000:35000.02:7000.00:invoiced"]);
        var invoices = await FollowerInvoices(entries);
        invoices.Select(i => i.Split(':')[1]).ShouldBe(["10500.01", "7000.00"]);
        invoices.ShouldAllBe(i => i.StartsWith("INV-") && i.EndsWith(":GEN_COINS"));
        (await fixture.Database.ScalarAsOwner<long>("SELECT last_number FROM billing.document_number_counter WHERE tenant_id = @t AND document_type = 'INVOICE'", ("t", _tenant)))
            .ShouldBe(await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM billing.invoice WHERE tenant_id = @t AND document_type = 'INVOICE'", ("t", _tenant)),
                "the followers' invoices take the tenant's unbroken invoice numbers (X5)");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM finance.journal WHERE tenant_id = @t AND source_domain = 'GEN_COINS'", ("t", _tenant))).ShouldBe(0L, "a follower's debt isn't premium, and isn't posted yet (OQ-253 item 9)");
        var paid = await Notices(claim, Insys.Communications.Contracts.NotificationTypes.CoInsurerClaimPaid);
        paid[first].ShouldBe($"amount_owed=10500.01|amount_paid=35000.02|claim_number={number}|currency=ZAR|loss_date={lossDate:yyyy-MM-dd}|paid_on={Today:yyyy-MM-dd}|policy_number={await PolicyNumber(policyId)}|share_pct=30");
        paid[second].ShouldContain("amount_owed=7000.00");

        // Recovered 2,000.05: 30% is 600.015, so 600.02, taken off what the first follower owes; 20% is 400.01.
        await Recover(claim, 2_000.05m);
        entries = await ClaimShares($"coInsurerPartyId={first}");
        ClaimShareFigures(entries, first).ShouldBe(["RECEIVABLE:CLAIM_PAYMENT:30.0000:35000.02:10500.01:invoiced", "RECEIVABLE:RECOVERY:30.0000:2000.05:-600.02:none"]);
        entries.Sum(e => e.GetProperty("amount").GetDecimal()).ShouldBe(9_899.99m, "its share paid less its share recovered");
        (await ClaimShares($"claimRef={claim}&direction=PAYABLE")).ShouldBeEmpty("leading, the tenant owes no co-insurer on the claim");
        (await _maker.GetAsync("/api/v1/billing/co-insurer-claim-shares?direction=OWED")).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        view = (await Get($"/api/v1/general/claims/{claim}")).GetProperty("coInsurance");
        Shares(view).ShouldBe(["tenant:Lead:50:2500.04:17500.01:1000.02:16499.99", $"{first}:Follower:30:1500.02:10500.01:600.02:9899.99",
            $"{second}:Follower:20:1000.02:7000.00:400.01:6599.99"], "the reserve left is 5,000.08; each share of it, of the payment and of the recovery");
        var hundred = view.GetProperty("atHundred");
        (hundred.GetProperty("reserve").GetDecimal(), hundred.GetProperty("paid").GetDecimal(), hundred.GetProperty("recovered").GetDecimal(), hundred.GetProperty("net").GetDecimal())
            .ShouldBe((5_000.08m, 35_000.02m, 2_000.05m, 32_999.97m), "kept at 100% (GEN-011)");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM billing.outbox_event WHERE tenant_id = @t AND event_type = 'billing.CoInsurerClaimShareRecorded'",
            ("t", _tenant))).ShouldBe(4L, "each entry is published, for the co-insurer statements (GEN-013)");

        // Reinsurance is unchanged: it cedes only the tenant's share, re-ceded at 50% from the endorsement's date (OQ-229, confirmed as built).
        (await Cessions(policyId)).ShouldBe([issuedCessions[0], "50000.00:1525.00:35000.00:1067.50:supersedes"]);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM integration.dead_letter_message WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(0L);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM integration.parked_delivery WHERE tenant_id = @t AND (consumer LIKE 'billing.%' OR consumer LIKE 'reinsurance.%')",
            ("t", _tenant))).ShouldBe(0L);

        // Another tenant's module role reads none of the entries (row-level security).
        await using var connection = new Npgsql.NpgsqlConnection(fixture.Database.ConnectionFor("insys_billing"));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var set = new Npgsql.NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", connection, transaction))
        {
            set.Parameters.AddWithValue("t", Guid.CreateVersion7().ToString());
            await set.ExecuteScalarAsync();
        }

        await using var count = new Npgsql.NpgsqlCommand("SELECT count(*) FROM billing.co_insurer_claim_share WHERE claim_ref = @c", connection, transaction);
        count.Parameters.AddWithValue("c", claim);
        ((long)(await count.ExecuteScalarAsync())!).ShouldBe(0L);
    }

    [Fact]
    public async Task Following_TheTenantOwesTheLeadItsOwnSharePaidLessRecovered_AndANoticeNotConfiguredIsDroppedNotParked_GEN011_GEN014()
    {
        var lead = await Party(PartyRoleCodes.CoInsurer);
        var follower = await Party(PartyRoleCodes.CoInsurer);
        var vehicle = await Vehicle();
        var leading = await Issue((await (await QuoteRequest(vehicle, new
        {
            ownRole = "Lead", ownSharePct = 60m, coInsurers = new[] { new { partyId = follower, role = "Follower", sharePct = 40m } },
        })).Json()).GetProperty("id").GetGuid());
        var otherVehicle = await Vehicle();
        var following = await Issue((await (await QuoteRequest(otherVehicle, new
        {
            ownRole = "Follower", ownSharePct = 30m,
            coInsurers = new[] { new { partyId = lead, role = "Lead", sharePct = 50m }, new { partyId = follower, role = "Follower", sharePct = 20m } },
        })).Json()).GetProperty("id").GetGuid());
        var plainVehicle = await Vehicle();
        var plain = await Issue((await (await QuoteRequest(plainVehicle, null)).Json()).GetProperty("id").GetGuid());
        await _factory.DrainOutbox();
        await ClaimsWorld(configureNotices: false);
        await Account(follower);

        // Leading, with neither notice configured: the follower still owes its share, but no notice is queued, and none waits for configuration.
        var (led, ledNumber) = await RegisteredClaim(leading, vehicle, Today);
        await Reserve(ledNumber, 1_000m);
        await Pay(led, ledNumber, 100.05m);
        ClaimShareFigures(await ClaimShares($"claimRef={led}"), follower).ShouldBe(["RECEIVABLE:CLAIM_PAYMENT:40.0000:100.05:40.02:invoiced"]);

        // Following: the tenant owes the lead its own 30% of each payment, less 30% of each recovery; the lead invoices it, so nothing is invoiced here.
        var (followed, followedNumber) = await RegisteredClaim(following, otherVehicle, Today);
        await Reserve(followedNumber, 1_000m);
        await Pay(followed, followedNumber, 100.05m);
        await Recover(followed, 10.01m);
        var owed = await ClaimShares($"claimRef={followed}");
        ClaimShareFigures(owed, lead).ShouldBe(["PAYABLE:CLAIM_PAYMENT:30.0000:100.05:30.02:none", "PAYABLE:RECOVERY:30.0000:10.01:-3.00:none"],
            "30% of 100.05 is 30.015, so 30.02; 30% of 10.01 is 3.003");
        owed.ShouldAllBe(e => e.GetProperty("coInsurerPartyId").GetGuid() == lead, "only the lead is owed; the other follower is the lead's to settle");
        Shares((await Get($"/api/v1/general/claims/{followed}")).GetProperty("coInsurance")).ShouldBe([
            "tenant:Follower:30:269.99:30.02:3.00:27.02", $"{lead}:Lead:50:449.97:50.02:5.01:45.01", $"{follower}:Follower:20:179.99:20.01:2.00:18.01"],
            "the reserve left is 899.95: 30% is 269.985, so 269.99, 20% 179.99, and the lead keeps 449.97");

        // A policy without an arrangement: its claim records no share, and its view has none (GEN-014).
        var (own, ownNumber) = await RegisteredClaim(plain, plainVehicle, Today);
        await Reserve(ownNumber, 1_000m);
        await Pay(own, ownNumber, 100m);
        (await ClaimShares($"claimRef={own}")).ShouldBeEmpty();
        (await Get($"/api/v1/general/claims/{own}")).GetProperty("coInsurance").ValueKind.ShouldBe(JsonValueKind.Null);

        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM communication.notification WHERE tenant_id = @t AND type_code IN ('CO_INSURER_LOSS_NOTICE', 'CO_INSURER_CLAIM_PAID')
            """, ("t", _tenant))).ShouldBe(0L, "the tenant turned the notices off by not configuring them: nothing is sent");
        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM integration.parked_delivery WHERE tenant_id = @t AND consumer LIKE '%QueueRequestedNotification%'
            """, ("t", _tenant))).ShouldBe(0L, "and nothing is parked waiting for the configuration");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM integration.dead_letter_message WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(0L);
    }

    /// <summary>A CO_INSURANCE endorsement drafted, submitted and approved by the checker: the arrangement changes from its date.</summary>
    private async Task Endorse(Guid policyId, DateOnly effective, object coInsurance)
    {
        await Seed("general.cfg_endorsement_types", "EFFECTIVE", "CO_INSURANCE", ("premium_method", "NONE"), ("documents", Array.Empty<string>()), ("requires_underwriting", false));
        var drafted = await _maker.Send(HttpMethod.Post, $"/api/v1/general/policies/{policyId}/co-insurance-endorsements", new { effectiveDate = effective, coInsurance },
            idempotent: true);
        drafted.StatusCode.ShouldBe(HttpStatusCode.Created, await drafted.Content.ReadAsStringAsync());
        var endorsementId = (await drafted.Json()).GetProperty("id").GetGuid();
        (await _maker.PostAsync($"/api/v1/general/endorsements/{endorsementId}/submit", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        var approval = await fixture.Database.ScalarAsOwner<Guid>("""
            SELECT id FROM workflow.approval WHERE tenant_id = @t AND business_ref_type = @r AND business_ref_id = @i AND status = 'REQUESTED'
            """, ("t", _tenant), ("r", GeneralApprovals.EndorsementBusinessRefType), ("i", endorsementId));
        (await _checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval}/approve", ifMatch: "\"1\"")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _factory.DrainOutbox();
    }

    /// <summary>
    /// What a claim needs: claim numbers and the INDEMNITY reserve type (Claims Framework), and, when asked, both co-insurer notices configured for email
    /// in English with an email provider.
    /// </summary>
    private async Task ClaimsWorld(bool configureNotices)
    {
        await Seed("claims.cfg_claim_numbering_schemes", "EFFECTIVE", "GENERAL", ("domain", "GENERAL"), ("prefix", "GEN"), ("sequence_length", 8));
        await fixture.Database.SeedStatic(_tenant, "claims.ref_reserve_types", "ACTIVE", "INDEMNITY", From, ("category", "INDEMNITY"), ("posting_rule", "CLAIM_PAID"));
        if (!configureNotices)
        {
            return;
        }

        await Seed("communication.cfg_channel_providers", "EFFECTIVE", "PRV-EMAIL", ("channel", "EMAIL"), ("provider_code", "MAIL-1"), ("sender_identity", "noreply@sender.test"),
            ("enabled", true));
        foreach (var type in new[] { Insys.Communications.Contracts.NotificationTypes.CoInsurerLossNotice, Insys.Communications.Contracts.NotificationTypes.CoInsurerClaimPaid })
        {
            await Seed("communication.cfg_notification_types", "EFFECTIVE", type, ("type_code", type), ("category", "SERVICE"), ("consent_purpose", DBNull.Value),
                ("channels", new[] { "EMAIL" }), ("portal_visible", false));
            await Seed("communication.cfg_notification_templates", "EFFECTIVE", $"{type}-EMAIL-en", ("type_code", type), ("channel", "EMAIL"), ("language", "en"),
                ("subject", "Claim {claim_number} on policy {policy_number}"), ("body", "Your share of {share_pct}% ({currency})"));
        }
    }

    /// <summary>A billing account for the co-insurer's party in ZAR, which its invoices for its shares of claims go on (OQ-253 item 7).</summary>
    private async Task Account(Guid party)
    {
        var opened = await _maker.Send(HttpMethod.Post, "/api/v1/billing/accounts/", new { payerPartyId = party, currency = "ZAR", collectionMethod = "DEBIT_ORDER" }, idempotent: true);
        opened.StatusCode.ShouldBe(HttpStatusCode.Created, await opened.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// The policy in force, and a claim on it notified on the loss date as General holds it (a loss date after the business date can only be seeded),
    /// registered through the API; the outbox drained.
    /// </summary>
    private async Task<(Guid Claim, string Number)> RegisteredClaim(Guid policy, Guid vehicle, DateOnly lossDate)
    {
        var claim = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            UPDATE general.policy SET status = 'IN_FORCE' WHERE tenant_id = @t AND id = @p;
            INSERT INTO general.claim (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, policy_id, risk_object_id, loss_date, notified_at,
                                       cause_code, peril_code, status, coverage_code, product_code)
            VALUES (@t, @c, 1, now(), 'seed', now(), 'seed', @p, @v, @loss, now(), 'COLLISION', 'ACC', 'FIRST_NOTIFICATION', 'OWN_DAMAGE', @product);
            """, ("t", _tenant), ("p", policy), ("c", claim), ("v", vehicle), ("loss", lossDate), ("product", Product));
        var registered = await _maker.PostAsync($"/api/v1/general/claims/{claim}/register", null);
        registered.StatusCode.ShouldBe(HttpStatusCode.OK, await registered.Content.ReadAsStringAsync());
        await _factory.DrainOutbox();
        return (claim, (await registered.Json()).GetProperty("claimNumber").GetString()!);
    }

    /// <summary>The claim's INDEMNITY reserve, as the Claims Framework holds it.</summary>
    private Task Reserve(string number, decimal amount) => fixture.Database.ExecuteAsOwner("""
        INSERT INTO claims.claim_financial_movement (tenant_id, id, created_at, created_by, claim_number, movement_type, reserve_type, amount, currency, movement_at)
        VALUES (@t, gen_random_uuid(), now(), 'seed', @n, 'RESERVE', 'INDEMNITY', @a, 'ZAR', now())
        """, ("t", _tenant), ("n", number), ("a", amount));

    /// <summary>
    /// The claim's settlement approved (no API approves one without its whole assessment, so an owner update stands for it) and paid: the Claims
    /// Framework's ClaimPaymentCompleted, delivered as the outbox would; the outbox drained.
    /// </summary>
    private async Task Pay(Guid claim, string number, decimal amount)
    {
        await fixture.Database.ExecuteAsOwner("""
            UPDATE general.claim SET status = 'APPROVED', settlement_amount = @a, settlement_currency = 'ZAR', settlement_reserve_type = 'INDEMNITY',
                                     settlement_payee_party_id = gen_random_uuid(), decision_code = 'SETTLE', decision_rationale = 'Assessed', decision_outcome = 'APPROVED'
            WHERE tenant_id = @t AND id = @c
            """, ("t", _tenant), ("c", claim), ("a", amount));
        var completed = new Insys.ClaimsFramework.Contracts.ClaimPaymentCompleted(Guid.CreateVersion7(), Guid.CreateVersion7(), number, "GENERAL", "INDEMNITY", amount, "ZAR", Today);
        await Deliver(completed, "claims.ClaimPaymentCompleted", completed.InstructionId);
        await _factory.DrainOutbox();
    }

    /// <summary>A salvage recovery being pursued on the claim (seeded as General holds it) and the money recovered, through the API; the outbox drained.</summary>
    private async Task Recover(Guid claim, decimal amount)
    {
        var recovery = Guid.CreateVersion7();
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO general.recovery_case (tenant_id, id, row_version, created_at, created_by, updated_at, updated_by, claim_id, recovery_type, expected_amount,
                                               recovered_amount, status, currency)
            VALUES (@t, @r, 1, now(), 'seed', now(), 'seed', @c, 'SALVAGE', @a, 0, 'PURSUING', 'ZAR')
            """, ("t", _tenant), ("r", recovery), ("c", claim), ("a", amount));
        var recorded = await _maker.Send(HttpMethod.Post, $"/api/v1/general/recoveries/{recovery}/recovered", new { amount, reserveType = "INDEMNITY" }, idempotent: true);
        recorded.StatusCode.ShouldBe(HttpStatusCode.OK, await recorded.Content.ReadAsStringAsync());
        await _factory.DrainOutbox();
    }

    /// <summary>The co-insurers' claim share entries through the API (BillingListCoInsurerClaimShares).</summary>
    private async Task<List<JsonElement>> ClaimShares(string query) =>
        (await Get($"/api/v1/billing/co-insurer-claim-shares?{query}")).GetProperty("items").EnumerateArray().ToList();

    /// <summary>A co-insurer's claim share entries, oldest first: direction, type, share, amount at 100%, amount and whether it is invoiced.</summary>
    private static List<string> ClaimShareFigures(IEnumerable<JsonElement> entries, Guid party) => entries.Where(e => e.GetProperty("coInsurerPartyId").GetGuid() == party)
        .Select(e => string.Join(':', e.GetProperty("direction").GetString(), e.GetProperty("entryType").GetString(),
            e.GetProperty("sharePct").GetDecimal().ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture), Money(e, "amountAt100"), Money(e, "amount"),
            e.GetProperty("invoiceId").ValueKind == JsonValueKind.Null ? "none" : "invoiced"))
        .ToList();

    /// <summary>The invoices of the claim payment entries, in the entries' order: number, net amount and source domain; each is the entry's own (its policyRef).</summary>
    private async Task<List<string>> FollowerInvoices(IEnumerable<JsonElement> entries)
    {
        var invoices = new List<string>();
        foreach (var entry in entries.Where(e => e.GetProperty("invoiceId").ValueKind != JsonValueKind.Null))
        {
            invoices.Add(await fixture.Database.ScalarAsOwner<string>("""
                SELECT invoice_number || ':' || net_amount || ':' || source_domain FROM billing.invoice WHERE tenant_id = @t AND id = @i AND policy_ref = @e
                """, ("t", _tenant), ("i", entry.GetProperty("invoiceId").GetGuid()), ("e", entry.GetProperty("id").GetGuid())) ?? "missing");
        }

        return invoices;
    }

    /// <summary>A claim view's shares, the tenant's first: party, role, share and its reserve, paid, recovered and net.</summary>
    private static List<string> Shares(JsonElement coInsurance) => coInsurance.GetProperty("shares").EnumerateArray().Select(s =>
    {
        var figures = s.GetProperty("figures");
        return string.Join(':', s.GetProperty("partyId").ValueKind == JsonValueKind.Null ? "tenant" : s.GetProperty("partyId").GetGuid().ToString(), s.GetProperty("role").GetString(),
            s.GetProperty("sharePct").GetDecimal().ToString("0.####", System.Globalization.CultureInfo.InvariantCulture), Money(figures, "reserve"), Money(figures, "paid"),
            Money(figures, "recovered"), Money(figures, "net"));
    }).ToList();

    /// <summary>The claim's notifications of the type, by recipient party: their merge values as sorted name=value pairs.</summary>
    private async Task<Dictionary<Guid, string>> Notices(Guid claim, string type)
    {
        var rows = await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(recipient_party_id::text || '#' || merge_values::text, '~') FROM communication.notification
            WHERE tenant_id = @t AND source_id = @c AND type_code = @type
            """, ("t", _tenant), ("c", claim), ("type", type));
        return (rows ?? "").Split('~', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split('#', 2)).ToDictionary(r => Guid.Parse(r[0]),
            r => string.Join('|', JsonDocument.Parse(r[1]).RootElement.EnumerateObject().Select(p => $"{p.Name}={p.Value.GetString()}").Order(StringComparer.Ordinal)));
    }

    private Task<string> PolicyNumber(Guid policy) =>
        fixture.Database.ScalarAsOwner<string>("SELECT policy_number FROM general.policy WHERE tenant_id = @t AND id = @p", ("t", _tenant), ("p", policy))!;

    /// <summary>Delivers an event to its consumers as the outbox would, once per call (each call is a new event; the inbox dedupes by the event's ID).</summary>
    private async Task Deliver<T>(T integrationEvent, string type, Guid aggregateId)
    {
        _deliveries.TryGetValue((type, aggregateId), out var eventId);
        eventId = eventId == Guid.Empty ? Guid.CreateVersion7() : eventId;
        _deliveries[(type, aggregateId)] = eventId;
        var envelope = new Insys.BuildingBlocks.Contracts.EventEnvelope(eventId, _tenant, type, 1, DateTimeOffset.UtcNow, "Test", aggregateId, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(integrationEvent, JsonSerializerOptions.Web));
        await _factory.Services.GetRequiredService<Insys.BuildingBlocks.Application.Messaging.IEventBus>().Deliver(envelope, CancellationToken.None);
    }

    /// <summary>A 10% premium commission plan for broker BRK-CI on the product (OQ-062).</summary>
    private async Task Commission()
    {
        await Seed("commission.cfg_commission_plans", "EFFECTIVE", "PLAN-CI", ("plan_code", "PLAN-CI"), ("basis", "PREMIUM"), ("rate", 10m), ("clawback_rule", "UNEARNED"));
        await Seed("commission.cfg_intermediary_product_permissions", "EFFECTIVE", "PERM-CI", ("intermediary", "BRK-CI"), ("product", Product),
            ("transactions_allowed", Array.Empty<string>()), ("plan_code", "PLAN-CI"));
    }

    /// <summary>The policy was sold by BRK-CI, set before its first invoice is issued (the outbox isn't drained yet).</summary>
    private Task SoldBy(Guid policy) =>
        fixture.Database.ExecuteAsOwner("UPDATE general.policy SET intermediary_code = 'BRK-CI' WHERE tenant_id = @t AND id = @p", ("t", _tenant), ("p", policy));

    private async Task<List<string>> Invoices(Guid policy) =>
        ((await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(net_amount::text, '|' ORDER BY due_date, id) FROM billing.invoice WHERE tenant_id = @t AND policy_ref = @p AND document_type = 'INVOICE'
            """, ("t", _tenant), ("p", policy))) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

    private async Task<List<string>> Commissions(Guid policy) =>
        ((await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(amount::text, '|' ORDER BY id) FROM commission.commission_entitlement WHERE tenant_id = @t AND policy_ref = @p
            """, ("t", _tenant), ("p", policy))) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>The co-insurers' payable entries through the API (BillingListCoInsurerPayables).</summary>
    private async Task<List<JsonElement>> Payables(string query) =>
        (await Get($"/api/v1/billing/co-insurer-payables?{query}")).GetProperty("items").EnumerateArray().ToList();

    /// <summary>A co-insurer's entries, oldest first: type, premium share, commission share, lead fee and amount.</summary>
    private static List<string> Figures(IEnumerable<JsonElement> entries, Guid party) => entries.Where(e => e.GetProperty("coInsurerPartyId").GetGuid() == party)
        .Select(e => string.Join(':', e.GetProperty("entryType").GetString(), Money(e, "premiumShare"), Money(e, "commissionShare"), Money(e, "leadFee"), Money(e, "amount")))
        .ToList();

    private static string Money(JsonElement e, string property) => e.GetProperty(property).GetDecimal().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The policy's cessions, oldest first: gross sum insured, gross premium, ceded sum insured, ceded premium, and whether it supersedes another.</summary>
    private async Task<List<string>> Cessions(Guid policy) =>
        ((await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(gross_sum_insured || ':' || gross_premium || ':' || ceded_sum_insured || ':' || ceded_premium || ':'
                              || CASE WHEN supersedes_id IS NULL THEN 'none' ELSE 'supersedes' END, '|' ORDER BY calculated_at, id)
            FROM reinsurance.cession WHERE tenant_id = @t AND source_id = @p
            """, ("t", _tenant), ("p", policy))) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

    private Task Seed(string table, string status, string code, params (string Column, object Value)[] fields) =>
        fixture.Database.SeedStatic(_tenant, table, status, code, From, fields);

    private async Task<JsonElement> Get(string url)
    {
        var response = await _maker.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{url}: {await response.Content.ReadAsStringAsync()}");
        return await response.Json();
    }

    private async Task<Guid> Party(string? role)
    {
        var party = await _rows.Insert(_tenant, "party.party", ("status_code", "ACTIVE"), ("party_kind", "ORGANISATION"), ("display_name", "Co-insurance test insurer"));
        if (role is not null)
        {
            await _rows.Insert(_tenant, "party.party_role", ("party_id", party), ("role_code", role), ("domain", "GENERAL"), ("context_type", "CO_INSURANCE"),
                ("context_id", Guid.CreateVersion7()), ("valid_from", From));
        }

        return party;
    }

    private async Task<Guid> Vehicle()
    {
        var response = await _maker.Send(HttpMethod.Post, "/api/v1/general/risk-objects",
            new { objectType = "VEHICLE", attributes = new { registration = "CI" + Random.Shared.Next(100_000, 999_999), vehicle_group = "G3", year = Today.Year - 2 } }, idempotent: true);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Json()).GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> QuoteRequest(Guid vehicle, object? coInsurance) => _maker.Send(HttpMethod.Post, "/api/v1/general/quotes", new
    {
        productCode = Product, proposerPartyId = Guid.CreateVersion7(), currency = "ZAR", periodStart = Today, periodEnd = Today.AddYears(1).AddDays(-1),
        risks = new[]
        {
            new
            {
                riskObjectId = vehicle, sumInsured = 100_000m,
                coverages = new object[] { new { coverageCode = "OWN_DAMAGE", sumInsured = 100_000m }, new { coverageCode = "THEFT", sumInsured = 50_000m } },
            },
        },
        coInsurance,
    }, idempotent: true);

    /// <summary>Rated at 100% through Rating, issued, accepted and issued as a policy.</summary>
    private async Task<Guid> Issue(Guid quote)
    {
        var calculated = await _maker.Send(HttpMethod.Post, "/api/v1/rating/calculations", new
        {
            requestRef = $"CI-{quote:N}"[..20], sourceDomain = GeneralRatingSubjects.SourceDomain, subjectType = GeneralRatingSubjects.Quote, subjectId = quote,
            productCode = Product, productVersion = 1, currency = "ZAR", frequency = "ANNUAL", values = new { sum_insured = 100_000m, vehicle_group = "G3" },
        }, idempotent: true);
        calculated.StatusCode.ShouldBe(HttpStatusCode.Created, await calculated.Content.ReadAsStringAsync());
        await _factory.DrainOutbox();
        foreach (var step in new[] { "issue", "accept" })
        {
            var moved = await _maker.PostAsync($"/api/v1/general/quotes/{quote}/{step}", null);
            moved.StatusCode.ShouldBe(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync());
        }

        var issued = await _maker.Send(HttpMethod.Post, "/api/v1/general/policies", new { quoteId = quote, billingFrequency = "MONTHLY", collectionMethod = "DEBIT_ORDER" },
            idempotent: true);
        issued.StatusCode.ShouldBe(HttpStatusCode.Created, await issued.Content.ReadAsStringAsync());
        return (await issued.Json()).GetProperty("id").GetGuid();
    }

    /// <summary>The policy's event of the type in general.outbox_event, or one of its properties; null when there is none.</summary>
    private async Task<JsonElement?> Payload(string eventType, Guid policy, string? property)
    {
        var json = await fixture.Database.ScalarAsOwner<string>("""
            SELECT payload::text FROM general.outbox_event WHERE tenant_id = @t AND event_type = @e AND payload ->> 'policyId' = @p ORDER BY occurred_at DESC LIMIT 1
            """, ("t", _tenant), ("e", eventType), ("p", policy.ToString()));
        if (json is null)
        {
            return null;
        }

        var root = JsonDocument.Parse(json).RootElement.Clone();
        return property is null ? root : root.TryGetProperty(property, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;
    }

    /// <summary>A published motor product rated at sum insured × 0.03 + 50, as GeneralProcessTests' (ApprovalEndingsTests' General world).</summary>
    private async Task World()
    {
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO product.cfg_product_definitions_and_versions (tenant_id, id, code, version, effective_from, record_status, created_by, change_reason,
                                                                     product_code, domain, name, coverages, family_code, class_code, cover_starts_on)
            VALUES (@t, gen_random_uuid(), @p, 1, @from, 'PUBLISHED', 'seed', 'published', @p, 'GENERAL', 'Motor', @coverages, 'GEN-MOTOR', 'MOTOR', 'ISSUE')
            """, ("t", _tenant), ("p", Product), ("from", From), ("coverages", new[] { "OWN_DAMAGE", "THEFT" }));
        await Seed("product.cfg_limit_and_deductible_schedules", "EFFECTIVE", "MOT-LIM", ("schedule_code", "MOT-LIM"), ("coverage", "OWN_DAMAGE"), ("limit_type", "LIMIT"),
            ("amount", 500_000m), ("rule", "FIXED"), ("currency", "ZAR"));
        await Seed("rating.cfg_rating_factor_definitions", "EFFECTIVE", "VEHICLE_GROUP", ("factor_code", "VEHICLE_GROUP"), ("data_type", "CODE"),
            ("source_attribute", "vehicle_group"));
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO rating.cfg_rating_tables (tenant_id, code, version, effective_from, record_status, created_by, change_reason, table_code, dimensions, values, interpolation)
            VALUES (@t, 'GMOT-BASE', 1, @from, 'EFFECTIVE', 'seed', 'seed', 'GMOT-BASE', ARRAY['VEHICLE_GROUP'], '[{"key":["G3"],"value":0.03}]', 'NONE')
            """, ("t", _tenant), ("from", From));
        await Seed("rating.cfg_premium_parameters", "EFFECTIVE", "GMOT-P1", ("parameter_code", "GMOT-BASE"), ("product_version", $"{Product} v1"), ("value", 1m), ("unit", "FACTOR"));
        await Seed("rating.cfg_premium_parameters", "EFFECTIVE", "GMOT-P2", ("parameter_code", "POLICY_FEE"), ("product_version", $"{Product} v1"), ("value", 50m), ("unit", "AMOUNT"));
        await Seed("rating.cfg_rounding_and_currency_precision_rules", "EFFECTIVE", "ZAR-2DP", ("rule_code", "ZAR-2DP"), ("currency", "ZAR"), ("step", 0.01m),
            ("method", "HALF_UP"), ("stage", "FINAL_PREMIUM"));
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO general.cfg_risk_object_types_and_attribute_schemas (tenant_id, code, version, effective_from, record_status, created_by, change_reason,
                                                                             object_type, attributes, validation)
            VALUES (@t, 'VEHICLE', 1, @from, 'EFFECTIVE', 'seed', 'seed', 'VEHICLE', '["registration:String(10):Y","vehicle_group:String(5):Y","year:Integer:Y"]',
                    '["year <= current_year"]')
            """, ("t", _tenant), ("from", From));
        await Seed("general.cfg_quote_validity_periods", "EFFECTIVE", "QV-GMOT", ("product_code", Product), ("days_valid", 30), ("re_rate_on_expiry", false));
        await Seed("general.cfg_policy_numbering_schemes", "EFFECTIVE", "GP", ("product_line", "GENERAL"), ("prefix", "GP"), ("sequence_length", 9));
        await Seed("tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE", ("tenant", _code), ("base_currency", "ZAR"), ("languages", new[] { "en" }), ("default_language", "en"),
            ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        await Seed("billing.ref_billing_frequencies", "ACTIVE", "MONTHLY", ("label", "Monthly"), ("periods_per_year", 12));
        await Seed("billing.ref_collection_methods", "ACTIVE", "DEBIT_ORDER", ("method_code", "DEBIT_ORDER"), ("payment_method", "DEBIT_ORDER"), ("lead_time", TimeSpan.FromDays(2)));
        // A 30% retention quota share on the product (GEN-012).
        await Seed("reinsurance.cfg_treaty_definitions", "EFFECTIVE", "CI-QS", ("treaty_code", "CI-QS"), ("type", "QUOTA_SHARE"), ("retention", "30"), ("capacity", 5_000_000m),
            ("period_from", Today.AddYears(-1)), ("period_to", Today.AddYears(1)), ("participants", JsonSerializer.SerializeToElement(new[] { new { reinsurer = "RE-1", share = 100 } })));
        await Seed("reinsurance.cfg_cession_rules", "EFFECTIVE", "CI-CR", ("rule_code", "CI-CR"), ("treaty", "CI-QS"), ("products", new[] { Product }),
            ("allocation_basis", "SUM_INSURED"));
    }
}
