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
/// REI-007, REI-008, REI-009 (A-001; OQ-231 slice 3; Ade's decisions record of 2 January 2027), through the whole host: when a recovery uses a layer's
/// cover, the reinstatement premium due is calculated at each reinstatement's own rate, pro rata as to amount and, where the layer says so, as to time,
/// recorded insert-only with the recovery and raised for the technical accounts; reinstatements restore the cover up to their number (or without limit);
/// a stability clause adjusts the retention and limit by the tenant's index only beyond its franchise; missing terms or index values park (A-3); the
/// terms and index values are tier 1 static data under maker-checker; every new table is the tenant's own.
/// </summary>
public sealed class ReinsuranceReinstatementTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly DateOnly LossDate = Today.AddDays(-5);

    // A treaty period of 365 days, both counted, with 265 of them left from the loss date.
    private static readonly DateOnly PeriodFrom = LossDate.AddDays(-100);
    private static readonly DateOnly PeriodTo = LossDate.AddDays(264);
    private InsysApiFactory _factory = null!;
    private Guid _tenant;
    private string _suffix = "";
    private HttpClient _reader = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _suffix = Guid.NewGuid().ToString("N")[..8];
        _tenant = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(_tenant, "RI" + _suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(_tenant, $"ri-{_suffix}", ReinsurancePermissions.RecoveryRead, StaticDataPermissions.Read, StaticDataPermissions.Create,
            StaticDataPermissions.Update, StaticDataPermissions.Approve);
        await fixture.Database.UserWithPermissions(_tenant, $"ri-checker-{_suffix}", StaticDataPermissions.Read, StaticDataPermissions.Approve);
        _reader = _factory.ClientFor(_tenant, $"ri-{_suffix}");
        await fixture.Database.SeedStatic(_tenant, "claims.ref_reserve_types", "ACTIVE", "INDEMNITY", Today.AddYears(-1), ("category", "INDEMNITY"),
            ("posting_rule", "CLAIM_PAID"));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ReinstatementPremium_IsProRataAsToAmountAndTime_AtEachReinstatementsRate_AndTheLayerIsExhaustedAfterTheLast_REI008_REI009()
    {
        // A limit of 200 000.00 over a retention of 100 000.00, one reinstatement at 100% of a 50 000.00 premium, pro rata as to time.
        var product = await Treaty("RI-ONE", Reinstated(1, [100m], true, 50_000m));

        // 250 000.00: 150 000.00 into the layer, 75% of the first reinstatement: 50 000.00 × 100% × 150 000 / 200 000 × 265 / 365 = 27 226.0273...
        (await Settle(product, $"RA-{_suffix}", 250_000m)).ShouldBe(1);
        var first = await One($"RA-{_suffix}");
        DocumentedSchema.ResponseProblems(await Get($"/api/v1/reinsurance/recoveries/{first.GetProperty("id").GetGuid()}"), "core", "ReinsuranceGetRecovery").ShouldBeEmpty();
        first.GetProperty("recoverable").GetDecimal().ShouldBe(150_000m);
        Lines(first).ShouldBe(["1:1:150000.00:100.0000:265/365:27226.03"]);

        // 400 000.00: the limit of 200 000.00; the last 50 000.00 of the reinstatement (9 075.34), then 150 000.00 of the reinstated cover, not reinstated.
        (await Settle(product, $"RB-{_suffix}", 400_000m)).ShouldBe(1);
        var second = await One($"RB-{_suffix}");
        second.GetProperty("recoverable").GetDecimal().ShouldBe(200_000m);
        Lines(second).ShouldBe(["1:1:50000.00:100.0000:265/365:9075.34"]);

        // 300 000.00: 200 000.00 into the layer, but only 50 000.00 of the cover is left, and no reinstatement.
        (await Settle(product, $"RC-{_suffix}", 300_000m)).ShouldBe(1);
        var third = await One($"RC-{_suffix}");
        third.GetProperty("recoverable").GetDecimal().ShouldBe(50_000m);
        Lines(third).ShouldBeEmpty();
        (await Settle(product, $"RD-{_suffix}", 300_000m)).ShouldBe(0, "the layer is exhausted");

        var layer = (await Get("/api/v1/reinsurance/treaties/RI-ONE/layers")).EnumerateArray().Single();
        DocumentedSchema.ResponseProblems(await Get("/api/v1/reinsurance/treaties/RI-ONE/layers"), "core", "ReinsuranceGetTreatyLayers").ShouldBeEmpty();
        (layer.GetProperty("reinstatements").GetInt32(), layer.GetProperty("capacity").GetDecimal(), layer.GetProperty("recoverable").GetDecimal(),
                layer.GetProperty("remainingCapacity").GetDecimal(), layer.GetProperty("reinstated").GetDecimal(), layer.GetProperty("reinstatementPremium").GetDecimal())
            .ShouldBe((1, 400_000m, 400_000m, 0m, 200_000m, 36_301.37m));

        // Recorded insert-only, and raised for the technical accounts of slice 4 once per recovery that made premium due.
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM reinsurance.reinstatement_premium WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(2L);
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg((payload ->> 'premium') || ' ' || (payload ->> 'currency') || ' ' || (payload -> 'lines' -> 0 ->> 'reinstatementNo'), ',' ORDER BY payload ->> 'premium')
            FROM reinsurance.outbox_event WHERE tenant_id = @t AND event_type = 'reinsurance.ReinstatementPremiumDue'
            """, ("t", _tenant))).ShouldBe("27226.03 ZAR 1,9075.34 ZAR 1");
        foreach (var privilege in new[] { "UPDATE", "DELETE" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_reinsurance', 'reinsurance.reinstatement_premium', '{privilege}')"))
                .ShouldBeFalse(privilege);
        }
    }

    [Fact]
    public async Task EachReinstatement_IsAtItsOwnRate_AsToAmountOnly_WhenTheLayerIsntProRataAsToTime_AndUnlimitedReinstatementsNeverExhaustTheLayer_REI008_REI009()
    {
        var product = await Treaty("RI-UNL", Reinstated(null, [100m, 25.5m], false, 80_000m));

        // 700 000.00: at most the limit per occurrence, 200 000.00, into the layer: the whole first reinstatement, at 100%, as to amount only.
        (await Settle(product, $"RU1-{_suffix}", 700_000m)).ShouldBe(1);
        Lines(await One($"RU1-{_suffix}")).ShouldBe(["1:1:200000.00:100.0000:265/365:80000.00"]);
        // 250 000.01: 150 000.01 more, the second reinstatement's 75%, at 25.5%: 80 000.00 × 25.5% × 150 000.01 / 200 000.00 = 15 300.001...
        (await Settle(product, $"RU2-{_suffix}", 250_000.01m)).ShouldBe(1);
        Lines(await One($"RU2-{_suffix}")).ShouldBe(["1:2:150000.01:25.5000:265/365:15300.00"]);
        // Then the last rate for every later reinstatement, and the layer never runs out.
        (await Settle(product, $"RU3-{_suffix}", 300_000m)).ShouldBe(1);
        Lines(await One($"RU3-{_suffix}")).ShouldBe(["1:2:49999.99:25.5000:265/365:5100.00", "1:3:150000.01:25.5000:265/365:15300.00"]);

        var layer = (await Get("/api/v1/reinsurance/treaties/RI-UNL/layers")).EnumerateArray().Single();
        (layer.GetProperty("reinstatementsUnlimited").GetBoolean(), layer.GetProperty("capacity").ValueKind, layer.GetProperty("remainingCapacity").ValueKind,
            layer.GetProperty("reinstated").GetDecimal()).ShouldBe((true, JsonValueKind.Null, JsonValueKind.Null, 550_000.01m));
    }

    [Fact]
    public async Task Indexation_AdjustsTheRetentionAndLimit_ByTheTenantsIndex_OnlyBeyondTheFranchise_REI007()
    {
        // The index is 100 on the period's first day and 110 from the day the claims are paid: a 10% move.
        await IndexValue("CPI" + _suffix[..4], PeriodFrom.AddDays(-10), 100m);
        await IndexValue("CPI" + _suffix[..4], Today, 110m);
        var beyond = await Treaty("RI-IX5", Reinstated(0, [], null, null), ("CPI" + _suffix[..4], 5m));
        var within = await Treaty("RI-IX15", Reinstated(0, [], null, null), ("CPI" + _suffix[..4], 15m));

        // Beyond a 5% franchise: 110 000.00 xs 220 000.00; 300 000.00 puts 190 000.00 into the layer.
        (await Settle(beyond, $"RX1-{_suffix}", 300_000m)).ShouldBe(1);
        (await One($"RX1-{_suffix}")).GetProperty("recoverable").GetDecimal().ShouldBe(190_000m);
        var basis = (await Get("/api/v1/reinsurance/layer-recoveries?treatyCode=RI-IX5")).GetProperty("items")[0].GetProperty("basis");
        (basis.GetProperty("retention").GetDecimal(), basis.GetProperty("occurrenceLimit").GetDecimal(), basis.GetProperty("indexation").GetProperty("applied").GetBoolean(),
            basis.GetProperty("indexation").GetProperty("ratio").GetDecimal(), basis.GetProperty("indexation").GetProperty("baseDate").GetString())
            .ShouldBe((110_000m, 220_000m, true, 1.1m, PeriodFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        // Within a 15% franchise: as stated, 100 000.00 xs 200 000.00, so 200 000.00.
        (await Settle(within, $"RX2-{_suffix}", 300_000m)).ShouldBe(1);
        (await One($"RX2-{_suffix}")).GetProperty("recoverable").GetDecimal().ShouldBe(200_000m);
    }

    [Fact]
    public async Task AMissingIndexValue_OrLayerTermsNotStated_Parks_NoPlatformDefault_A3_REI007_REI008()
    {
        // The index has a value only from the claims' payment day, none on the treaty period's first day.
        var index = "NOX" + _suffix[..4];
        await IndexValue(index, Today, 104m);
        var noIndexValue = await Treaty("RI-NIX", Reinstated(0, [], null, null), (index, 5m));
        var policy = Guid.CreateVersion7();
        var parked = (await Deliver(new GeneralClaimSettled(Guid.CreateVersion7(), $"RP1-{_suffix}", 300_000m, "ZAR", Today, policy, 0m, LossDate, null, "INDEMNITY",
            noIndexValue), policy)).Single(d => d.Consumer == Consumer);
        parked.Status.ShouldBe(DeliveryStatus.Parked);

        var unstated = await Treaty("RI-NTM", []);
        policy = Guid.CreateVersion7();
        (await Deliver(new GeneralClaimSettled(Guid.CreateVersion7(), $"RP2-{_suffix}", 300_000m, "ZAR", Today, policy, 0m, LossDate, null, "INDEMNITY", unstated), policy))
            .Single(d => d.Consumer == Consumer).Status.ShouldBe(DeliveryStatus.Parked);

        (await fixture.Database.ScalarAsOwner<string>($"""
            SELECT string_agg(prerequisite_code || ' ' || prerequisite_item, ',' ORDER BY prerequisite_code) FROM integration.parked_delivery
            WHERE tenant_id = @t AND consumer = '{Consumer}'
            """, ("t", _tenant))).ShouldBe(
            $"{PrerequisiteCodes.TreatyIndexValueMissing} {index}:{PeriodFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)},{PrerequisiteCodes.TreatyNotApplicable} RI_TREATY_NOT_SUPPORTED");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM reinsurance.layer_recovery WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(0L);
    }

    [Fact]
    public async Task ReinstatementTermsAndIndexValues_NeedASecondPersonsApproval_AndInconsistentTermsAreRefused_SRS002_REI008_REI007()
    {
        const string layers = "/api/v1/reinsurance/static/treaty-layers";
        var refused = await _reader.Send(HttpMethod.Post, layers, new
        {
            code = $"RI-BAD-{_suffix}", treaty = "RI-MC", treatyVersion = 1, layerNo = 1, retention = 1_000_000m, occurrenceLimit = 4_000_000m, aggregateDeductible = 0m,
            currency = "ZAR", reinstatements = 2, reinstatementsUnlimited = false, reinstatementRates = new[] { 100m }, reinstatementProRataTime = true, premium = 1m,
            effectiveFrom = Today, changeReason = "REI-008 test",
        }, idempotent: true);
        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await refused.Content.ReadAsStringAsync());
        (await refused.Content.ReadAsStringAsync()).ShouldContain("one rate per reinstatement");

        await MakerChecker(layers, new
        {
            code = $"RI-L-{_suffix}", treaty = "RI-MC", treatyVersion = 1, layerNo = 1, retention = 1_000_000m, occurrenceLimit = 4_000_000m, aggregateDeductible = 0m,
            currency = "ZAR", reinstatements = 2, reinstatementsUnlimited = false, reinstatementRates = new[] { 100m, 50m }, reinstatementProRataTime = true,
            premium = 250_000m, effectiveFrom = Today, changeReason = "REI-008 test",
        }, $"RI-L-{_suffix}");
        await MakerChecker("/api/v1/reinsurance/static/treaty-index-values", new
        {
            code = $"CPI-{_suffix}", indexCode = "CPI", valueDate = Today, indexValue = 112.4m, effectiveFrom = Today, changeReason = "REI-007 test",
        }, $"CPI-{_suffix}");
    }

    [Fact]
    public async Task AnotherTenant_SeesNoneOfTheReinstatementPremiumOrIndexValues_AndTheNewTablesAreTheTenantsOwn_TEN002_REI008()
    {
        var product = await Treaty("RI-TI", Reinstated(1, [100m], false, 10_000m));
        await IndexValue("TIX" + _suffix[..4], Today, 100m);
        (await Settle(product, $"RT-{_suffix}", 150_000m)).ShouldBe(1);

        var other = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(other, "RO" + _suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(other, $"ri-other-{_suffix}", ReinsurancePermissions.RecoveryRead, StaticDataPermissions.Read);
        var stranger = _factory.ClientFor(other, $"ri-other-{_suffix}");
        (await (await stranger.GetAsync($"/api/v1/reinsurance/recoveries?claimNumber=RT-{_suffix}")).Json()).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await stranger.GetAsync("/api/v1/reinsurance/treaties/RI-TI/layers")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var mine = await _reader.GetAsync("/api/v1/reinsurance/static/treaty-index-values");
        (await mine.Content.ReadAsStringAsync()).ShouldContain($"TIX{_suffix[..4]}-{TodayText}");
        var theirs = await stranger.GetAsync("/api/v1/reinsurance/static/treaty-index-values");
        theirs.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await theirs.Content.ReadAsStringAsync()).ShouldNotContain($"TIX{_suffix[..4]}");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM reinsurance.reinstatement_premium WHERE tenant_id = @t", ("t", _tenant))).ShouldBe(1L);

        foreach (var table in new[] { "reinsurance.reinstatement_premium", "reinsurance.cfg_treaty_index_values" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT relforcerowsecurity FROM pg_class WHERE oid = '{table}'::regclass")).ShouldBeTrue(table);
        }

    }

    private const string Consumer = "reinsurance.ReinsurancePolicies.GeneralClaimSettled";

    private static string TodayText => Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static (string Column, object Value)[] Reinstated(int? count, decimal[] rates, bool? proRataTime, decimal? premium)
    {
        (string, object)[] terms = [("reinstatements_unlimited", count is null)];
        if (count is { } n)
        {
            terms = [.. terms, ("reinstatements", n)];
        }

        if (rates.Length > 0)
        {
            terms = [.. terms, ("reinstatement_rates", JsonSerializer.SerializeToElement(rates))];
        }

        if (proRataTime is { } time)
        {
            terms = [.. terms, ("reinstatement_pro_rata_time", time)];
        }

        return premium is { } p ? [.. terms, ("premium", p)] : terms;
    }

    /// <summary>
    /// An excess of loss treaty version in force over <see cref="PeriodFrom"/> to <see cref="PeriodTo"/>, no net loss deduction, one reinstated layer of 200 000.00
    /// over a retention of 100 000.00 with <paramref name="reinstatement"/> as its terms (none: not stated), one reinsurer at 100%, optionally a stability clause,
    /// and a cession rule naming a product.
    /// </summary>
    private async Task<string> Treaty(string treatyCode, (string Column, object Value)[] reinstatement, (string Index, decimal Franchise)? indexation = null)
    {
        var product = treatyCode + "-P";
        (string, object)[] fields =
        [
            ("treaty_code", treatyCode), ("type", "EXCESS_OF_LOSS"), ("retention", "0"), ("capacity", 0m), ("period_from", PeriodFrom), ("period_to", PeriodTo),
            ("participants", JsonSerializer.SerializeToElement(new[] { new { reinsurer = "RE-1", share = 100 } })), ("deduct_facultative", false),
            ("deduct_salvage_subrogation", false), ("include_loss_adjustment_expenses", false),
        ];
        if (indexation is { } clause)
        {
            fields = [.. fields, ("index_code", clause.Index), ("index_franchise_pct", clause.Franchise)];
        }

        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_definitions", "EFFECTIVE", treatyCode, Today.AddDays(-30), fields);
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_cession_rules", "EFFECTIVE", treatyCode + "-CR", Today.AddDays(-30), ("rule_code", treatyCode + "-CR"),
            ("treaty", treatyCode), ("products", new[] { product }), ("allocation_basis", "SUM_INSURED"));
        (string, object)[] layer =
        [
            ("treaty", treatyCode), ("treaty_version", 1), ("layer_no", 1), ("retention", 100_000m), ("occurrence_limit", 200_000m), ("aggregate_deductible", 0m),
            ("currency", "ZAR"),
        ];
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_layers", "EFFECTIVE", $"{treatyCode}-L1", Today.AddDays(-30), [.. layer, .. reinstatement]);
        return product;
    }

    private Task IndexValue(string index, DateOnly on, decimal value) =>
        fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_index_values", "EFFECTIVE", $"{index}-{on.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}",
            Today.AddYears(-2), ("index_code", index), ("value_date", on), ("index_value", value));

    private async Task MakerChecker(string url, object body, string code)
    {
        var created = await _reader.Send(HttpMethod.Post, url, body, idempotent: true);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        (await _reader.Send(HttpMethod.Post, $"{url}/{code}/versions/1/submit", ifMatch: created.ETag())).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        var self = await _reader.Send(HttpMethod.Post, $"{url}/{code}/versions/1/approve");
        self.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await self.Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await _factory.ClientFor(_tenant, $"ri-checker-{_suffix}").Send(HttpMethod.Post, $"{url}/{code}/versions/1/approve")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>A General claim paid today, with its loss on <see cref="LossDate"/>, as Reinsurance hears it; how many recoveries it identified.</summary>
    private async Task<int> Settle(string product, string claimNumber, decimal amount)
    {
        var before = (await Recoveries(claimNumber)).Count;
        var policy = Guid.CreateVersion7();
        var delivered = (await Deliver(new GeneralClaimSettled(Guid.CreateVersion7(), claimNumber, amount, "ZAR", Today, policy, 0m, LossDate, null, "INDEMNITY", product),
            policy)).Single(d => d.Consumer == Consumer);
        delivered.Status.ShouldBe(DeliveryStatus.Processed, claimNumber);
        return (await Recoveries(claimNumber)).Count - before;
    }

    private async Task<IReadOnlyList<ConsumerDelivery>> Deliver(GeneralClaimSettled settled, Guid policy) =>
        await _factory.Services.GetRequiredService<IEventBus>().Deliver(new EventEnvelope(Guid.CreateVersion7(), _tenant, "general.GeneralClaimSettled", 1,
            DateTimeOffset.UtcNow, "GeneralClaim", policy, Guid.CreateVersion7(), null, JsonSerializer.SerializeToElement(settled, JsonSerializerOptions.Web)),
            CancellationToken.None);

    private async Task<List<JsonElement>> Recoveries(string claimNumber) =>
        (await Get($"/api/v1/reinsurance/recoveries?claimNumber={claimNumber}")).GetProperty("items").EnumerateArray().ToList();

    private async Task<JsonElement> One(string claimNumber) => (await Recoveries(claimNumber)).Single();

    /// <summary>layer:reinstatement:amount:rate:days/period:premium for each reinstatement line of a recovery.</summary>
    private static List<string> Lines(JsonElement recovery) =>
        recovery.GetProperty("reinstatements").EnumerateArray().Select(l => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{l.GetProperty("layerNo").GetInt32()}:{l.GetProperty("reinstatementNo").GetInt32()}:{l.GetProperty("amountReinstated").GetDecimal():0.00}:{l.GetProperty("ratePct").GetDecimal():0.0000}:{l.GetProperty("daysRemaining").GetInt32()}/{l.GetProperty("daysInPeriod").GetInt32()}:{l.GetProperty("premium").GetDecimal():0.00}"))
            .ToList();

    private async Task<JsonElement> Get(string url)
    {
        var response = await _reader.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{url}: {await response.Content.ReadAsStringAsync()}");
        return await response.Json();
    }
}
