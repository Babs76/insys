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
using Insys.BuildingBlocks.Api.StaticData;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.General.Contracts;
using Insys.Reinsurance.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// REI-005, REI-006, REI-009, REI-010 (A-001; OQ-231 slice 2; Ade's decisions record of 2 January 2027), through the whole host: an excess of loss treaty
/// recovers per occurrence and layer, on the ultimate net loss its own flags define; claims sharing an event code are one occurrence, a claim with none is
/// its own; the occurrence is recalculated when a claim's payment, event code or salvage changes; a treaty without its terms is parked (no platform
/// default, A-3); layers are tier 1 static data under maker-checker; a claim's event code change is audited; every new table is the tenant's own.
/// </summary>
public sealed class ReinsuranceExcessOfLossTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly DateOnly LossDate = Today.AddDays(-5);
    private InsysApiFactory _factory = null!;
    private Guid _tenant;
    private string _suffix = "";
    private HttpClient _reader = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _suffix = Guid.NewGuid().ToString("N")[..8];
        _tenant = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(_tenant, "XL" + _suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(_tenant, $"xl-{_suffix}", ReinsurancePermissions.RecoveryRead, StaticDataPermissions.Read, StaticDataPermissions.Create,
            StaticDataPermissions.Update, StaticDataPermissions.Approve, GeneralPermissions.ClaimRead, GeneralPermissions.ClaimUpdate);
        await fixture.Database.UserWithPermissions(_tenant, $"xl-checker-{_suffix}", StaticDataPermissions.Read, StaticDataPermissions.Approve);
        _reader = _factory.ClientFor(_tenant, $"xl-{_suffix}");
        foreach (var (code, category) in new[] { ("INDEMNITY", "INDEMNITY"), ("FEES", "EXPENSE") })
        {
            await fixture.Database.SeedStatic(_tenant, "claims.ref_reserve_types", "ACTIVE", code, Today.AddYears(-1), ("category", category), ("posting_rule", "CLAIM_PAID"));
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ClaimsSharingAnEventCode_AreOneOccurrence_AndRecoverOncePerLayer_AndAClaimWithNoCodeIsItsOwn_REI005_REI009()
    {
        var product = await Treaty("XL-EV", (false, false, false), (1, 100_000m, 400_000m, null), (2, 500_000m, 1_000_000m, null));

        // 80 000.00 of the storm: within the first layer's retention, nothing yet.
        (await Settle(product, $"XA-{_suffix}", 80_000m, "STORM")).ShouldBe(0);
        // 120 000.50 more of the same storm: one occurrence of 200 000.50, 100 000.50 into the first layer, recovered on this claim.
        (await Settle(product, $"XB-{_suffix}", 120_000.50m, "STORM")).ShouldBe(1);
        var recovery = await One($"XB-{_suffix}");
        DocumentedSchema.ResponseProblems(await Get($"/api/v1/reinsurance/recoveries/{recovery.GetProperty("id").GetGuid()}"), "core", "ReinsuranceGetRecovery").ShouldBeEmpty();
        recovery.GetProperty("recoverable").GetDecimal().ShouldBe(100_000.50m);
        recovery.GetProperty("occurrenceKey").GetString().ShouldBe("EVENT:STORM");
        Layers(recovery).ShouldBe(["1:100000.50"]);
        // 80 000.00 with no event: its own occurrence, within the retention.
        (await Settle(product, $"XC-{_suffix}", 80_000m, null)).ShouldBe(0);

        var rows = (await Get($"/api/v1/reinsurance/layer-recoveries?treatyCode=XL-EV")).GetProperty("items").EnumerateArray()
            .Select(r => $"{r.GetProperty("occurrenceKey").GetString()}:{r.GetProperty("layerNo").GetInt32()}:{r.GetProperty("ultimateNetLoss").GetDecimal():0.00}:{r.GetProperty("layerLoss").GetDecimal():0.00}:{r.GetProperty("recoverable").GetDecimal():0.00}:{r.GetProperty("identified").GetDecimal():0.00}")
            .Order(StringComparer.Ordinal).ToList();
        rows.ShouldBe([$"CLAIM:XC-{_suffix}:1:80000.00:0.00:0.00:0.00", $"CLAIM:XC-{_suffix}:2:80000.00:0.00:0.00:0.00", "EVENT:STORM:1:200000.50:100000.50:100000.50:100000.50",
            "EVENT:STORM:2:200000.50:0.00:0.00:0.00"]);

        var capacity = await Get("/api/v1/reinsurance/treaties/XL-EV/layers");
        DocumentedSchema.ResponseProblems(capacity, "core", "ReinsuranceGetTreatyLayers").ShouldBeEmpty();
        capacity.EnumerateArray().Select(l => $"{l.GetProperty("layerNo").GetInt32()}:{l.GetProperty("occurrences").GetInt32()}:{l.GetProperty("recoverable").GetDecimal():0.00}:{l.GetProperty("remainingAggregate").ValueKind}")
            .ShouldBe(["1:1:100000.50:Null", "2:0:0.00:Null"]);
    }

    [Fact]
    public async Task EachNetLossFlag_ChangesTheUltimateNetLoss_AndSalvageRecalculatesIt_REI010_REI006()
    {
        // Expenses included and salvage deducted; an annual aggregate limit of 250 000.00 on the layer.
        var product = await Treaty("XL-NL", (false, true, true), (1, 100_000m, 400_000m, 250_000m));
        var (claim, number) = (Guid.CreateVersion7(), $"XN-{_suffix}");

        (await Settle(product, number, 300_000m, null, claim: claim)).ShouldBe(1);
        (await One(number)).GetProperty("recoverable").GetDecimal().ShouldBe(200_000m);
        // 20 000.01 paid under an expense reserve type: a loss adjustment expense, included by this treaty: 20 000.01 more.
        (await Settle(product, number, 20_000.01m, null, claim: claim, reserveType: "FEES")).ShouldBe(1);
        (await Recoveries(number)).Select(r => r.GetProperty("recoverable").GetDecimal()).Order().ShouldBe([20_000.01m, 200_000m]);
        // A second loss of 200 000.00 reaches the aggregate: 100 000.00 into the layer, 29 999.99 left of the 250 000.00.
        (await Settle(product, $"XO-{_suffix}", 200_000m, null)).ShouldBe(1);
        (await One($"XO-{_suffix}")).GetProperty("recoverable").GetDecimal().ShouldBe(29_999.99m);

        // Salvage of 50 000.00 on the first claim: its net loss falls to 270 000.01 and its layer loss to 170 000.01; recalculated, the later occurrence
        // recovers 79 999.99 of the aggregate, and nothing is identified again on the first claim, whose over-recovery is shown.
        await Deliver(new RecoveryRecorded(Guid.CreateVersion7(), claim, number, "SALVAGE", 50_000m, "ZAR", "INDEMNITY"), "general.RecoveryRecorded", "RecoveryCase", claim);
        (await Recoveries(number)).Count.ShouldBe(2);
        var first = (await Get($"/api/v1/reinsurance/layer-recoveries?treatyCode=XL-NL&occurrenceKey=CLAIM:{number}")).GetProperty("items").EnumerateArray().Single();
        (first.GetProperty("ultimateNetLoss").GetDecimal(), first.GetProperty("recoverable").GetDecimal(), first.GetProperty("overRecovered").GetDecimal())
            .ShouldBe((270_000.01m, 170_000.01m, 50_000m));
        first.GetProperty("basis").GetProperty("claims")[0].GetProperty("salvageAndSubrogation").GetDecimal().ShouldBe(50_000m);
        var second = (await Get($"/api/v1/reinsurance/layer-recoveries?treatyCode=XL-NL&occurrenceKey=CLAIM:XO-{_suffix}")).GetProperty("items").EnumerateArray().Single();
        (second.GetProperty("recoverable").GetDecimal(), second.GetProperty("identified").GetDecimal()).ShouldBe((79_999.99m, 29_999.99m),
            "the aggregate freed is shown on the later occurrence, and identified when that occurrence next changes");
        (await Get("/api/v1/reinsurance/treaties/XL-NL/layers"))[0].GetProperty("remainingAggregate").GetDecimal().ShouldBe(0m);
    }

    [Fact]
    public async Task ATreatyWithoutItsNetLossFlagsOrLayers_IsParked_NoPlatformDefault_A3_REI010()
    {
        var withoutFlags = await Treaty("XL-NF", null, (1, 100_000m, 400_000m, null));
        var withoutLayers = await Treaty("XL-NLY", (true, true, true));
        foreach (var product in new[] { withoutFlags, withoutLayers })
        {
            var policy = Guid.CreateVersion7();
            var outcome = (await Deliver(new GeneralClaimSettled(Guid.CreateVersion7(), $"XP-{product}", 900_000m, "ZAR", Today, policy, 0m, LossDate, null, "INDEMNITY", product),
                "general.GeneralClaimSettled", "GeneralClaim", policy)).Single(d => d.Consumer == "reinsurance.ReinsurancePolicies.GeneralClaimSettled");
            outcome.Status.ShouldBe(DeliveryStatus.Parked, product);
        }

        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(DISTINCT prerequisite_code || ' ' || prerequisite_item, ',') FROM integration.parked_delivery
            WHERE tenant_id = @t AND consumer = 'reinsurance.ReinsurancePolicies.GeneralClaimSettled'
            """, ("t", _tenant))).ShouldBe($"{PrerequisiteCodes.TreatyNotApplicable} RI_TREATY_NOT_SUPPORTED");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM reinsurance.layer_recovery WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(0L);
    }

    [Fact]
    public async Task TreatyLayers_NeedASecondPersonsApproval_SRS002_REI005()
    {
        const string url = "/api/v1/reinsurance/static/treaty-layers";
        var code = $"XL-L-{_suffix}";
        var created = await _reader.Send(HttpMethod.Post, url, new
        {
            code, treaty = "XL-MC", treatyVersion = 1, layerNo = 1, retention = 1_000_000m, occurrenceLimit = 4_000_000m, aggregateLimit = 8_000_000m,
            aggregateDeductible = 0m, currency = "ZAR", effectiveFrom = Today, changeReason = "REI-005 test",
        }, idempotent: true);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        (await _reader.Send(HttpMethod.Post, $"{url}/{code}/versions/1/submit", ifMatch: created.ETag())).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        var self = await _reader.Send(HttpMethod.Post, $"{url}/{code}/versions/1/approve");
        self.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await self.Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await _factory.ClientFor(_tenant, $"xl-checker-{_suffix}").Send(HttpMethod.Post, $"{url}/{code}/versions/1/approve")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AClaimsEventCodeChange_IsAudited_AndRecalculatesTheOccurrencesItLeftAndJoined_REI005()
    {
        var product = await Treaty("XL-CH", (false, false, false), (1, 100_000m, 400_000m, null));
        await fixture.Database.SeedStatic(_tenant, "general.mst_catastrophe_event_register", "ACTIVE", "FLOOD-1", Today.AddDays(-30), ("event_code", "FLOOD-1"),
            ("name", "River flood"), ("peril", "FLOOD"), ("date_from", LossDate.AddDays(-1)), ("date_to", LossDate.AddDays(1)), ("area", new[] { "ZZ-01" }));
        await fixture.Database.SeedStatic(_tenant, "general.mst_catastrophe_event_register", "ACTIVE", "FLOOD-0", Today.AddDays(-30), ("event_code", "FLOOD-0"),
            ("peril", "FLOOD"), ("date_from", LossDate.AddDays(-60)), ("date_to", LossDate.AddDays(-50)), ("area", new[] { "ZZ-01" }));
        var (claim, number) = await SeededClaim();

        (await Settle(product, $"XE-{_suffix}", 60_000m, "FLOOD-1")).ShouldBe(0);
        (await Settle(product, number, 150_000m, null, claim: claim)).ShouldBe(1, "alone, 50 000.00 above the retention");

        var outside = await _reader.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/event", new { eventCode = "FLOOD-0", reason = "Wrong event" }, ifMatch: "\"1\"");
        outside.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, "the loss date is outside the event's dates");
        var set = await _reader.Send(HttpMethod.Post, $"/api/v1/general/claims/{claim}/event", new { eventCode = "FLOOD-1", reason = "Same flood as XE" }, ifMatch: "\"1\"");
        set.StatusCode.ShouldBe(HttpStatusCode.OK, await set.Content.ReadAsStringAsync());
        (await set.Json()).GetProperty("catEventCode").GetString().ShouldBe("FLOOD-1");
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT coalesce(details ->> 'from', '-') || '>' || (details ->> 'to') || ':' || (details ->> 'reason') FROM audit.audit_event
            WHERE tenant_id = @t AND operation = 'SetClaimEvent' AND target_id = @c
            """, ("t", _tenant), ("c", claim.ToString()))).ShouldBe("->FLOOD-1:Same flood as XE");
        // The flood's occurrence is now 210 000.00: 110 000.00 into the layer, identified on the claim that moved; its own occurrence falls to nothing.
        var recoveries = await Recoveries(number);
        recoveries.Select(r => $"{r.GetProperty("occurrenceKey").GetString()}:{r.GetProperty("recoverable").GetDecimal():0.00}").Order(StringComparer.Ordinal)
            .ShouldBe([$"CLAIM:{number}:50000.00", "EVENT:FLOOD-1:110000.00"]);
        var left = (await Get($"/api/v1/reinsurance/layer-recoveries?treatyCode=XL-CH&occurrenceKey=CLAIM:{number}")).GetProperty("items").EnumerateArray().Single();
        (left.GetProperty("ultimateNetLoss").GetDecimal(), left.GetProperty("overRecovered").GetDecimal()).ShouldBe((0m, 50_000m));
    }

    [Fact]
    public async Task AnotherTenant_SeesNoneOfTheLayersOrTheirRecoveries_AndTheNewTablesAreTheTenantsOwn_TEN002_REI005()
    {
        var product = await Treaty("XL-TI", (false, false, false), (1, 10_000m, 400_000m, null));
        (await Settle(product, $"XT-{_suffix}", 50_000m, null)).ShouldBe(1);

        var other = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(other, "XO" + _suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(other, $"xl-other-{_suffix}", ReinsurancePermissions.RecoveryRead);
        var stranger = _factory.ClientFor(other, $"xl-other-{_suffix}");
        var list = await stranger.GetAsync("/api/v1/reinsurance/layer-recoveries?treatyCode=XL-TI");
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await list.Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await stranger.GetAsync("/api/v1/reinsurance/treaties/XL-TI/layers")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await stranger.GetAsync($"/api/v1/reinsurance/recoveries?claimNumber=XT-{_suffix}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await (await stranger.GetAsync($"/api/v1/reinsurance/recoveries?claimNumber=XT-{_suffix}")).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);

        foreach (var table in new[] { "reinsurance.xl_claim", "reinsurance.layer_recovery", "reinsurance.recovery_layer", "reinsurance.cfg_treaty_layers" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT relforcerowsecurity FROM pg_class WHERE oid = '{table}'::regclass")).ShouldBeTrue(table);
        }

        foreach (var privilege in new[] { "UPDATE", "DELETE" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_reinsurance', 'reinsurance.recovery_layer', '{privilege}')")).ShouldBeFalse(privilege);
        }
    }

    /// <summary>An excess of loss treaty version in force with its flags (null: none stated) and layers, one reinsurer at 100%, and a cession rule naming a product.</summary>
    private async Task<string> Treaty(string treatyCode, (bool Facultative, bool Salvage, bool Expenses)? flags,
        params (int No, decimal Retention, decimal Limit, decimal? Aggregate)[] layers)
    {
        var product = treatyCode + "-P";
        (string, object)[] fields =
        [
            ("treaty_code", treatyCode), ("type", "EXCESS_OF_LOSS"), ("retention", "0"), ("capacity", 0m), ("period_from", Today.AddYears(-1)), ("period_to", Today.AddYears(1)),
            ("participants", JsonSerializer.SerializeToElement(new[] { new { reinsurer = "RE-1", share = 100 } })),
        ];
        if (flags is { } f)
        {
            fields = [.. fields, ("deduct_facultative", f.Facultative), ("deduct_salvage_subrogation", f.Salvage), ("include_loss_adjustment_expenses", f.Expenses)];
        }

        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_definitions", "EFFECTIVE", treatyCode, Today.AddDays(-30), fields);
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_cession_rules", "EFFECTIVE", treatyCode + "-CR", Today.AddDays(-30), ("rule_code", treatyCode + "-CR"),
            ("treaty", treatyCode), ("products", new[] { product }), ("allocation_basis", "SUM_INSURED"));
        foreach (var layer in layers)
        {
            (string, object)[] terms =
            [
                ("treaty", treatyCode), ("treaty_version", 1), ("layer_no", layer.No), ("retention", layer.Retention), ("occurrence_limit", layer.Limit),
                ("aggregate_deductible", 0m), ("currency", "ZAR"), ("reinstatements", 0), ("reinstatements_unlimited", false),
            ];
            await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_layers", "EFFECTIVE", $"{treatyCode}-L{layer.No}", Today.AddDays(-30),
                layer.Aggregate is { } aggregate ? [.. terms, ("aggregate_limit", aggregate)] : terms);
        }

        return product;
    }

    /// <summary>A General claim paid, as Reinsurance hears it; how many recoveries it identified.</summary>
    private async Task<int> Settle(string product, string claimNumber, decimal amount, string? eventCode, Guid? claim = null, string reserveType = "INDEMNITY")
    {
        var before = (await Recoveries(claimNumber)).Count;
        var policy = Guid.CreateVersion7();
        var delivered = (await Deliver(new GeneralClaimSettled(claim ?? Guid.CreateVersion7(), claimNumber, amount, "ZAR", Today, policy, 0m, LossDate, eventCode, reserveType,
            product), "general.GeneralClaimSettled", "GeneralClaim", policy)).Single(d => d.Consumer == "reinsurance.ReinsurancePolicies.GeneralClaimSettled");
        delivered.Status.ShouldBe(DeliveryStatus.Processed, claimNumber);
        return (await Recoveries(claimNumber)).Count - before;
    }

    /// <summary>A General policy and a registered claim on it, in this tenant, as General holds them; row version 1.</summary>
    private async Task<(Guid Claim, string Number)> SeededClaim()
    {
        var (policy, claim) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var number = $"XS-{_suffix}";
        const string audit = "row_version, created_at, created_by, updated_at, updated_by";
        const string stamp = "1, now(), 'seed', now(), 'seed'";
        await fixture.Database.ExecuteAsOwner($"""
            INSERT INTO general.policy (tenant_id, id, {audit}, policy_number, product_code, product_version, rating_version, policyholder_party_id, status,
                                        period_start, period_end, currency, annual_premium, billing_account_ref, cover_starts_on)
            VALUES (@t, @p, {stamp}, @pn, 'XL-CH-P', 1, 1, gen_random_uuid(), 'IN_FORCE', current_date - 100, current_date + 265, 'ZAR', 1200, gen_random_uuid(), 'ISSUE');
            INSERT INTO general.claim (tenant_id, id, {audit}, claim_number, policy_id, loss_date, notified_at, cause_code, peril_code, status, coverage_code, product_code)
            VALUES (@t, @c, {stamp}, @cn, @p, @loss, now(), 'FLOOD', 'FLOOD', 'REGISTERED', 'BUILDINGS', 'XL-CH-P');
            """, ("t", _tenant), ("p", policy), ("c", claim), ("pn", "GP-" + policy.ToString("N")[..12]), ("cn", number), ("loss", LossDate));
        return (claim, number);
    }

    private async Task<IReadOnlyList<ConsumerDelivery>> Deliver<T>(T integrationEvent, string type, string aggregateType, Guid aggregateId) where T : IIntegrationEvent =>
        await _factory.Services.GetRequiredService<IEventBus>().Deliver(new EventEnvelope(Guid.CreateVersion7(), _tenant, type, 1, DateTimeOffset.UtcNow, aggregateType,
            aggregateId, Guid.CreateVersion7(), null, JsonSerializer.SerializeToElement(integrationEvent, JsonSerializerOptions.Web)), CancellationToken.None);

    private async Task<List<JsonElement>> Recoveries(string claimNumber) =>
        (await Get($"/api/v1/reinsurance/recoveries?claimNumber={claimNumber}")).GetProperty("items").EnumerateArray().ToList();

    private async Task<JsonElement> One(string claimNumber) => (await Recoveries(claimNumber)).Single();

    private static List<string> Layers(JsonElement recovery) =>
        recovery.GetProperty("layers").EnumerateArray()
            .Select(l => $"{l.GetProperty("layerNo").GetInt32()}:{l.GetProperty("amount").GetDecimal().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}").ToList();

    private async Task<JsonElement> Get(string url)
    {
        var response = await _reader.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{url}: {await response.Content.ReadAsStringAsync()}");
        return await response.Json();
    }
}
