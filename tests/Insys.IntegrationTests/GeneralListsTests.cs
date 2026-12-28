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
using Insys.General.Contracts;

namespace Insys.IntegrationTests;

/// <summary>
/// BR-034: paged lists for General (risk objects, proposals, a policy's endorsements, a claim's and all assessments) and a
/// search of the claim register. Each filters and pages, every record once, within the caller's scope (F103): a user
/// scoped to one product sees nothing of another's, and a record outside scope opened by ID is not found.
/// </summary>
public sealed class GeneralListsTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly Guid T = DatabaseFixture.TenantA;
    private const string In = "BR034-IN", Out = "BR034-OUT";

    private static readonly string[] Permissions =
    [
        GeneralPermissions.RiskRead, GeneralPermissions.QuoteRead, GeneralPermissions.PolicyRead, GeneralPermissions.EndorsementRead, GeneralPermissions.ClaimRead,
        ClaimsPermissions.ClaimRead, ClaimsPermissions.InstructionRead,
    ];

    private InsysApiFactory _factory = null!;
    private RowFiller _rows = null!;
    private HttpClient _all = null!;
    private HttpClient _scoped = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _rows = new RowFiller(fixture.Database, DateTimeOffset.UtcNow);
        await fixture.Database.UserWithPermissions(T, "br034-all", Permissions);
        var scoped = await fixture.Database.UserWithPermissions(T, "br034-scoped", Permissions);
        await fixture.Database.ExecuteAsOwner("UPDATE iam.user_role_assignment SET scope_products = ARRAY[@p] WHERE user_id = @u", ("p", In), ("u", scoped));
        _all = _factory.ClientFor(T, "br034-all");
        _scoped = _factory.ClientFor(T, "br034-scoped");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RiskObjects_FilterByTypeZoneAndPolicy_ThePolicyWithinScope_BR034()
    {
        var zone = "Z" + Guid.NewGuid().ToString("N")[..8];
        var vehicles = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            vehicles.Add(await Risk("VEHICLE", zone));
        }

        var building = await Risk("BUILDING", zone);
        var inScope = await Policy(In);
        var outOfScope = await Policy(Out);
        await Attach(inScope, vehicles[0]);
        await Attach(outOfScope, vehicles[1]);

        (await All(_all, $"general/risk-objects?riskZone={zone}&objectType=VEHICLE")).ShouldBe(Sorted([.. vehicles]));
        (await All(_all, $"general/risk-objects?riskZone={zone}")).ShouldBe(Sorted([.. vehicles, building]));
        (await All(_all, $"general/risk-objects?policyId={inScope}")).ShouldBe([vehicles[0]]);
        (await All(_scoped, $"general/risk-objects?policyId={inScope}")).ShouldBe([vehicles[0]]);
        (await All(_scoped, $"general/risk-objects?policyId={outOfScope}")).ShouldBeEmpty("the policy is outside the caller's scope");
    }

    [Fact]
    public async Task Proposals_FilterByQuoteAndStatus_ThroughTheirQuotesScope_BR034()
    {
        var quoteIn = await Quote(In);
        var quoteOut = await Quote(Out);
        var proposalIn = await Proposal(quoteIn, "SUBMITTED");
        var proposalOut = await Proposal(quoteOut, "ACCEPTED");

        (await All(_all, $"general/proposals?quoteId={quoteIn}")).ShouldBe([proposalIn]);
        (await All(_all, $"general/proposals?quoteId={quoteOut}&status=Accepted")).ShouldBe([proposalOut]);
        (await All(_all, $"general/proposals?quoteId={quoteOut}&status=Submitted")).ShouldBeEmpty();
        (await All(_scoped, $"general/proposals?quoteId={quoteOut}")).ShouldBeEmpty("its quote is outside the caller's scope");
        (await All(_scoped, "general/proposals")).ShouldNotContain(proposalOut);
    }

    [Fact]
    public async Task APolicysEndorsements_PageEveryOneOnce_AndAPolicyOutsideScopeIsNotFound_BR034()
    {
        var policy = await Policy(In);
        var other = await Policy(Out);
        var endorsements = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            endorsements.Add(await _rows.Insert(T, "general.endorsement", ("policy_id", policy), ("status", "DRAFT"), ("currency", "ZAR"),
                ("change_set", JsonDocument.Parse("[]").RootElement)));
        }

        await _rows.Insert(T, "general.endorsement", ("policy_id", other), ("status", "DRAFT"), ("currency", "ZAR"), ("change_set", JsonDocument.Parse("[]").RootElement));
        (await All(_all, $"general/policies/{policy}/endorsements")).ShouldBe(Sorted([.. endorsements]));
        (await _scoped.GetAsync($"/api/v1/general/policies/{other}/endorsements")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Assessments_ListByClaimStatusAndAssessor_OnlyOnClaimsInScope_BR034()
    {
        var claimIn = await Claim(In);
        var claimOut = await Claim(Out);
        var assessor = Guid.CreateVersion7();
        var assigned = await Assessment(claimIn, assessor, "ASSIGNED");
        var reported = await Assessment(claimIn, assessor, "REPORTED");
        var outside = await Assessment(claimOut, assessor, "ASSIGNED");

        (await All(_all, $"general/claims/{claimIn}/assessments")).ShouldBe(Sorted(assigned, reported));
        (await All(_all, $"general/assessments?assessorPartyId={assessor}")).ShouldBe(Sorted(assigned, reported, outside));
        (await All(_all, $"general/assessments?assessorPartyId={assessor}&status=Reported")).ShouldBe([reported]);
        (await All(_scoped, $"general/assessments?assessorPartyId={assessor}")).ShouldBe(Sorted(assigned, reported), "only on claims in scope");
        (await _scoped.GetAsync($"/api/v1/general/claims/{claimOut}/assessments")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _scoped.GetAsync($"/api/v1/general/assessments/{outside}")).StatusCode.ShouldBe(HttpStatusCode.NotFound, "read through its claim's scope");
    }

    [Fact]
    public async Task TheClaimRegister_IsSearchedByNumberDomainPolicyAndRegistrationTime_WithinScope_BR034()
    {
        var policy = Guid.CreateVersion7();
        var start = DateTimeOffset.UtcNow.AddDays(-10);
        var general = await Registered("GENERAL", policy, start, In);
        var life = await Registered("LIFE", policy, start.AddDays(2), In);
        var outside = await Registered("GENERAL", policy, start.AddDays(4), Out);

        (await All(_all, $"claims/claims?policyRef={policy}", "id")).ShouldBe(Sorted(general.Id, life.Id, outside.Id));
        (await All(_all, $"claims/claims?policyRef={policy}&domain=general", "id")).ShouldBe(Sorted(general.Id, outside.Id));
        (await All(_all, $"claims/claims?claimNumber={life.Number}", "id")).ShouldBe([life.Id]);
        var from = Uri.EscapeDataString(start.AddDays(1).ToString("O"));
        var to = Uri.EscapeDataString(start.AddDays(3).ToString("O"));
        (await All(_all, $"claims/claims?policyRef={policy}&registeredFrom={from}&registeredTo={to}", "id")).ShouldBe([life.Id]);
        (await All(_scoped, $"claims/claims?policyRef={policy}", "id")).ShouldBe(Sorted(general.Id, life.Id), "within the caller's scope");
        (await _all.GetAsync($"/api/v1/claims/claims?registeredFrom={to}&registeredTo={from}")).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task APolicysHolder_IsNamedWithTheirPartyNumber_OnTheListAndThePolicy_AndAnUnknownPartyIsNamedNothing_BR139()
    {
        var holder = await _rows.Insert(T, "party.party", ("party_kind", "INDIVIDUAL"), ("display_name", "Sample Policyholder BR139"), ("status_code", "ACTIVE"),
            ("merged_into_id", DBNull.Value));
        var number = await fixture.Database.ScalarAsOwner<string>("SELECT party_number FROM party.party WHERE tenant_id = @t AND id = @id", ("t", T), ("id", holder));
        var named = await _rows.Insert(T, "general.policy", ("product_code", In), ("currency", "ZAR"), ("policyholder_party_id", holder));
        var unknown = Guid.NewGuid();
        var unnamed = await _rows.Insert(T, "general.policy", ("product_code", In), ("currency", "ZAR"), ("policyholder_party_id", unknown));

        var listed = (await (await _all.GetAsync($"/api/v1/general/policies?policyholderPartyId={holder}")).Json()).GetProperty("items").EnumerateArray().Single();
        listed.GetProperty("id").GetGuid().ShouldBe(named);
        listed.GetProperty("policyholderName").GetString().ShouldBe("Sample Policyholder BR139");
        listed.GetProperty("policyholderNumber").GetString().ShouldBe(number);

        var view = await (await _all.GetAsync($"/api/v1/general/policies/{named}")).Json();
        view.GetProperty("policyholderName").GetString().ShouldBe("Sample Policyholder BR139");
        view.GetProperty("policyholderNumber").GetString().ShouldBe(number);

        var other = (await (await _all.GetAsync($"/api/v1/general/policies?policyholderPartyId={unknown}")).Json()).GetProperty("items").EnumerateArray().Single();
        other.GetProperty("id").GetGuid().ShouldBe(unnamed);
        other.GetProperty("policyholderName").ValueKind.ShouldBe(JsonValueKind.Null, "a party Party doesn't return is named nothing");
    }

    [Fact]
    public async Task QuotesPoliciesAndClaims_FilterByStatus_WithinScope_AndAnUnknownStatusIsABadRequest_DE053()
    {
        const string product = In;
        var referred = await _rows.Insert(T, "general.quote", ("period_start", new DateOnly(2027, 1, 1)), ("period_end", new DateOnly(2028, 1, 1)), ("valid_until", new DateOnly(2027, 1, 31)), ("product_code", product), ("status", "REFERRED"), ("premium", 100m), ("rating_request_id", Guid.NewGuid()), ("rating_version", 1), ("currency", "ZAR"));
        var draft = await _rows.Insert(T, "general.quote", ("period_start", new DateOnly(2027, 1, 1)), ("period_end", new DateOnly(2028, 1, 1)), ("valid_until", new DateOnly(2027, 1, 31)), ("product_code", product), ("status", "DRAFT"), ("currency", "ZAR"));
        var referredOut = await _rows.Insert(T, "general.quote", ("period_start", new DateOnly(2027, 1, 1)), ("period_end", new DateOnly(2028, 1, 1)), ("valid_until", new DateOnly(2027, 1, 31)), ("product_code", Out), ("status", "REFERRED"), ("premium", 100m), ("rating_request_id", Guid.NewGuid()), ("rating_version", 1), ("currency", "ZAR"));
        var inForce = await _rows.Insert(T, "general.policy", ("product_code", product), ("status", "IN_FORCE"), ("currency", "ZAR"));
        var cancelled = await _rows.Insert(T, "general.policy", ("product_code", product), ("status", "CANCELLED"), ("currency", "ZAR"));
        var assessing = await _rows.Insert(T, "general.claim", ("status", "UNDER_ASSESSMENT"), ("coverage_code", "OWN_DAMAGE"), ("product_code", product));
        var closed = await _rows.Insert(T, "general.claim", ("status", "CLOSED"), ("claim_number", "DE053-C2"), ("coverage_code", "OWN_DAMAGE"), ("product_code", product));

        var referredQuotes = await All(_all, "general/quotes?status=Referred");
        referredQuotes.ShouldContain(referred);
        referredQuotes.ShouldContain(referredOut);
        referredQuotes.ShouldNotContain(draft);
        (await All(_scoped, "general/quotes?status=Referred")).ShouldNotContain(referredOut, "outside the caller's scope");
        (await All(_all, "general/policies?status=InForce")).ShouldContain(inForce);
        (await All(_all, "general/policies?status=InForce")).ShouldNotContain(cancelled);
        (await All(_all, "general/policies?status=Cancelled")).ShouldContain(cancelled);
        (await All(_all, "general/claims?status=UnderAssessment")).ShouldContain(assessing);
        (await All(_all, "general/claims?status=UnderAssessment")).ShouldNotContain(closed);
        (await All(_all, "general/claims")).ShouldContain(closed, "no status lists every state");

        foreach (var list in new[] { "quotes", "policies", "claims" })
        {
            (await _all.GetAsync($"/api/v1/general/{list}?status=NotAStatus")).StatusCode.ShouldBe(HttpStatusCode.BadRequest, list);
        }
    }

    [Fact]
    public async Task EndorsementsAcrossPolicies_FilterByStatusAndPolicy_OnPoliciesWithinScope_DE035()
    {
        var policy = await Policy(In);
        var other = await Policy(Out);
        var rated = await Endorsement(policy, "RATED");
        var draft = await Endorsement(policy, "DRAFT");
        var ratedOut = await Endorsement(other, "RATED");

        var ratedAll = await All(_all, "general/endorsements?status=Rated");
        ratedAll.ShouldContain(rated);
        ratedAll.ShouldContain(ratedOut);
        ratedAll.ShouldNotContain(draft);
        (await All(_all, $"general/endorsements?policyId={policy}")).ShouldBe(Sorted(rated, draft));
        (await All(_scoped, "general/endorsements?status=Rated")).ShouldNotContain(ratedOut, "its policy is outside the caller's scope");
        (await All(_scoped, $"general/endorsements?policyId={other}")).ShouldBeEmpty();
    }

    [Fact]
    public async Task ThePolicyThatRenewedAnother_IsListedByTheOneItRenews_WithinScope_DE065()
    {
        var expired = await Policy(In);
        var renewal = await _rows.Insert(T, "general.policy", ("product_code", In), ("currency", "ZAR"), ("renewal_of_id", expired));
        var renewalOut = await _rows.Insert(T, "general.policy", ("product_code", Out), ("currency", "ZAR"), ("renewal_of_id", expired));
        await Policy(In);

        (await All(_all, $"general/policies?renewalOfId={expired}")).ShouldBe(Sorted(renewal, renewalOut));
        (await All(_scoped, $"general/policies?renewalOfId={expired}")).ShouldBe([renewal], "the other renewal's product is outside the caller's scope");
        (await All(_all, $"general/policies?renewalOfId={renewal}")).ShouldBeEmpty("nothing renewed the renewal yet");
    }

    [Fact]
    public async Task RecoveriesAcrossClaims_FilterByStatusAndClaim_OnClaimsWithinScope_DE054()
    {
        var claim = await Claim(In);
        var other = await Claim(Out);
        var open = await Recovery(claim, "OPEN");
        var pursuing = await Recovery(claim, "PURSUING");
        var openOut = await Recovery(other, "OPEN");

        var openAll = await All(_all, "general/recoveries?status=Open");
        openAll.ShouldContain(open);
        openAll.ShouldContain(openOut);
        openAll.ShouldNotContain(pursuing);
        (await All(_all, $"general/recoveries?claimId={claim}")).ShouldBe(Sorted(open, pursuing));
        (await All(_scoped, "general/recoveries?status=Open")).ShouldNotContain(openOut, "its claim is outside the caller's scope");
        (await All(_scoped, $"general/recoveries?claimId={other}")).ShouldBeEmpty();
        (await _all.GetAsync("/api/v1/general/recoveries?status=Lost")).StatusCode.ShouldBe(System.Net.HttpStatusCode.BadRequest);
    }

    private Task<Guid> Recovery(Guid claim, string status) => _rows.Insert(T, "general.recovery_case", ("claim_id", claim), ("recovery_type", "SALVAGE"),
        ("expected_amount", 1000m), ("recovered_amount", 0m), ("status", status));

    [Fact]
    public async Task PaymentInstructionsAcrossClaims_FilterByStatusAndHold_OnClaimsWithinScope_DE029()
    {
        var claim = await Registered("GENERAL", Guid.CreateVersion7(), DateTimeOffset.UtcNow, In);
        var outside = await Registered("GENERAL", Guid.CreateVersion7(), DateTimeOffset.UtcNow, Out);
        var approved = await Instruction(claim.Number, "APPROVED", held: false);
        var held = await Instruction(claim.Number, "APPROVED", held: true);
        var failed = await Instruction(claim.Number, "FAILED", held: false);
        var approvedOut = await Instruction(outside.Number, "APPROVED", held: false);

        var approvedAll = await All(_all, "claims/payment-instructions?status=Approved");
        approvedAll.ShouldContain(approved);
        approvedAll.ShouldContain(held);
        approvedAll.ShouldContain(approvedOut);
        approvedAll.ShouldNotContain(failed);
        (await All(_all, $"claims/payment-instructions?claimNumber={claim.Number}&held=true")).ShouldBe([held]);
        (await All(_all, $"claims/payment-instructions?claimNumber={claim.Number}&held=false")).ShouldBe(Sorted(approved, failed));
        (await All(_all, $"claims/payment-instructions?claimNumber={claim.Number}&status=Failed")).ShouldBe([failed]);
        (await All(_scoped, "claims/payment-instructions?status=Approved")).ShouldNotContain(approvedOut, "its claim is outside the caller's scope");
        (await _all.GetAsync("/api/v1/claims/payment-instructions?status=NotAStatus")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task EvidenceRequestsAcrossClaims_FilterByStatusTypeAndDomain_OnClaimsWithinScope_DE054()
    {
        var type = "E" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var general = await Registered("GENERAL", Guid.CreateVersion7(), DateTimeOffset.UtcNow, In);
        var life = await Registered("LIFE", Guid.CreateVersion7(), DateTimeOffset.UtcNow, In);
        var outside = await Registered("GENERAL", Guid.CreateVersion7(), DateTimeOffset.UtcNow, Out);
        var outstanding = await Evidence(general.Number, type, received: false);
        var received = await Evidence(general.Number, type, received: true);
        var lifeOutstanding = await Evidence(life.Number, type, received: false);
        var outsideOutstanding = await Evidence(outside.Number, type, received: false);

        (await All(_all, $"claims/evidence-requests?evidenceType={type}&status=REQUESTED")).ShouldBe(Sorted(outstanding, lifeOutstanding, outsideOutstanding));
        (await All(_all, $"claims/evidence-requests?evidenceType={type}&status=RECEIVED")).ShouldBe([received]);
        (await All(_all, $"claims/evidence-requests?evidenceType={type}&domain=LIFE")).ShouldBe([lifeOutstanding]);
        (await All(_all, $"claims/evidence-requests?claimNumber={general.Number}")).ShouldBe(Sorted(outstanding, received));
        (await All(_scoped, $"claims/evidence-requests?evidenceType={type}&status=REQUESTED")).ShouldBe(Sorted(outstanding, lifeOutstanding),
            "the one on a claim outside the caller's scope is left out");

        var item = (await (await _all.GetAsync($"/api/v1/claims/evidence-requests?claimNumber={life.Number}")).Json()).GetProperty("items")[0];
        (item.GetProperty("claimNumber").GetString(), item.GetProperty("domain").GetString(), item.GetProperty("evidenceType").GetString(), item.GetProperty("status").GetString())
            .ShouldBe((life.Number, "LIFE", type, "REQUESTED"));
        (await _all.GetAsync("/api/v1/claims/evidence-requests?status=LOST")).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    private async Task<Guid> Evidence(string claimNumber, string type, bool received)
    {
        (string, object)[] values = [("claim_number", claimNumber), ("evidence_type", type), ("status", received ? "RECEIVED" : "REQUESTED"),
            ("requested_at", DateTimeOffset.UtcNow)];
        return await _rows.Insert(T, "claims.claim_evidence",
            received ? [.. values, ("received_at", DateTimeOffset.UtcNow), ("document_id", Guid.CreateVersion7())] : values);
    }

    private static async Task<List<Guid>> All(HttpClient client, string list, string idProperty = "id")
    {
        var seen = new List<Guid>();
        string? cursor = null;
        var separator = list.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        for (var page = 0; page < 50; page++)
        {
            var response = await client.GetAsync($"/api/v1/{list}{separator}limit=2{(cursor is null ? "" : $"&cursor={cursor}")}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{list}: {await response.Content.ReadAsStringAsync()}");
            var body = await response.Json();
            seen.AddRange(body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty(idProperty).GetGuid()));
            if (body.GetProperty("nextCursor").ValueKind == JsonValueKind.Null)
            {
                return seen;
            }

            cursor = body.GetProperty("nextCursor").GetString();
        }

        throw new InvalidOperationException($"{list} did not end.");
    }

    private static List<Guid> Sorted(params Guid[] ids) => [.. ids.Order()];

    private Task<Guid> Risk(string type, string zone) => _rows.Insert(T, "general.risk_object", ("object_type", type), ("risk_zone", zone), ("status", "ACTIVE"),
        ("attributes", JsonDocument.Parse("{}").RootElement));

    private Task<Guid> Policy(string product) => _rows.Insert(T, "general.policy", ("product_code", product), ("currency", "ZAR"));

    private Task Attach(Guid policy, Guid risk) => _rows.Insert(T, "general.policy_risk", ("policy_id", policy), ("risk_object_id", risk), ("attached_from", new DateOnly(2026, 1, 1)));

    private Task<Guid> Quote(string product) => _rows.Insert(T, "general.quote", ("product_code", product), ("status", "DRAFT"), ("currency", "ZAR"));

    private Task<Guid> Proposal(Guid quote, string status) => _rows.Insert(T, "general.proposal", ("quote_id", quote), ("status", status),
        ("declarations", JsonDocument.Parse("{}").RootElement));

    private Task<Guid> Claim(string product) => _rows.Insert(T, "general.claim", ("status", "REGISTERED"), ("coverage_code", "OWN_DAMAGE"), ("product_code", product));

    private Task<Guid> Assessment(Guid claim, Guid assessor, string status) =>
        _rows.Insert(T, "general.loss_assessment", ("claim_id", claim), ("assessor_party_id", assessor), ("status", status), ("currency", "ZAR"),
            ("assessed_amount", 1000m), ("excess_applied", 0m), ("assessed_at", DateTimeOffset.UtcNow));

    private Task<Guid> Endorsement(Guid policy, string status) => _rows.Insert(T, "general.endorsement", ("policy_id", policy), ("status", status), ("currency", "ZAR"),
        ("change_set", JsonDocument.Parse("[]").RootElement), ("rating_request_id", Guid.NewGuid()), ("new_annual_premium", 1200m));

    private Task<Guid> Instruction(string claimNumber, string status, bool held) => held
        ? _rows.Insert(T, "claims.claim_payment_instruction", ("claim_number", claimNumber), ("status", status), ("amount", 100m), ("approved_amount", 100m), ("instruction_ref", Guid.NewGuid().ToString("N")), ("currency", "ZAR"),
            ("payee_party_id", Guid.NewGuid()), ("held_reason", "DUE_DILIGENCE"), ("held_at", DateTimeOffset.UtcNow))
        : _rows.Insert(T, "claims.claim_payment_instruction", ("claim_number", claimNumber), ("status", status), ("amount", 100m), ("approved_amount", 100m), ("instruction_ref", Guid.NewGuid().ToString("N")), ("currency", "ZAR"),
            ("payee_party_id", Guid.NewGuid()));

    private async Task<(Guid Id, string Number)> Registered(string domain, Guid policy, DateTimeOffset at, string product)
    {
        var number = $"BR34-{Guid.NewGuid():N}"[..20];
        var id = await _rows.Insert(T, "claims.claim_register", ("claim_number", number), ("domain", domain), ("policy_ref", policy), ("registered_at", at),
            ("product_code", product));
        return (id, number);
    }
}
