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
/// REI-004 (A-001; OQ-231 slice 1), through the whole host: a treaty's share split across its participating reinsurers, totalling exactly 100%, checked
/// when the treaty is drafted; each cession and recovery recorded with each participant's part, insert-only; a treaty whose participants don't total 100%
/// parked as configuration (ADR-022); a cession calculated before REI-004 keeps no parts, and its recoveries are split by its treaty version.
/// </summary>
public sealed class ReinsuranceParticipantTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly Today = TestClock.Today;
    private InsysApiFactory _factory = null!;
    private Guid _tenant;
    private string _suffix = "";
    private HttpClient _reader = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _suffix = Guid.NewGuid().ToString("N")[..8];
        _tenant = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(_tenant, "RP" + _suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(_tenant, $"rp-{_suffix}", ReinsurancePermissions.CessionRead, ReinsurancePermissions.RecoveryRead,
            StaticDataPermissions.Read, StaticDataPermissions.Create, StaticDataPermissions.Update);
        _reader = _factory.ClientFor(_tenant, $"rp-{_suffix}");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ACessionAndItsRecovery_AreSplitAcrossTheTreatysParticipants_AndThePartsTotalThem_REI004()
    {
        await Treaty("RP-QS", "RP-MOT", new { reinsurer = "RE-A", share = 60 }, new { reinsurer = "RE-B", share = 40 });
        var policy = Guid.CreateVersion7();
        await Deliver(Issued(policy, "RP-MOT", 1_000_000m, 3_050.05m), "general.GeneralPolicyIssued", "GeneralPolicy", policy);

        // 70% under the 30% retention: 700,000.00 and 2,135.04 (2,135.035 rounded half away from zero), split 60/40.
        var cession = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM reinsurance.cession WHERE tenant_id = @t AND source_id = @p", ("t", _tenant), ("p", policy));
        var read = await Get($"/api/v1/reinsurance/cessions/{cession}");
        DocumentedSchema.ResponseProblems(read, "core", "ReinsuranceGetCession").ShouldBeEmpty();
        (read.GetProperty("cededSumInsured").GetDecimal(), read.GetProperty("cededPremium").GetDecimal()).ShouldBe((700_000m, 2_135.04m));
        Parts(read, "cededSumInsured", "cededPremium").ShouldBe(["1:RE-A:60:420000.00:1281.02:ZAR", "2:RE-B:40:280000.00:854.02:ZAR"],
            "2,135.04 × 60% is 1,281.024 and × 40% is 854.016: cut to 1,281.02 and 854.01, the cent left to RE-B's larger remainder");
        var listed = (await Get($"/api/v1/reinsurance/cessions?sourceDomain=GENERAL&policyRef={policy}")).GetProperty("items").EnumerateArray().Single();
        Parts(listed, "cededSumInsured", "cededPremium").Count.ShouldBe(2);

        await Deliver(new GeneralClaimSettled(Guid.CreateVersion7(), $"GC-{_suffix}", 10_000.01m, "ZAR", Today, policy), "general.GeneralClaimSettled", "GeneralClaim",
            policy);
        var recovery = (await Get($"/api/v1/reinsurance/recoveries?claimNumber=GC-{_suffix}")).GetProperty("items").EnumerateArray().Single();
        recovery.GetProperty("recoverable").GetDecimal().ShouldBe(7_000.01m);
        Parts(recovery, "recoverable").ShouldBe(["1:RE-A:60:4200.01:ZAR", "2:RE-B:40:2800.00:ZAR"]);
        var one = await Get($"/api/v1/reinsurance/recoveries/{recovery.GetProperty("id").GetGuid()}");
        DocumentedSchema.ResponseProblems(one, "core", "ReinsuranceGetRecovery").ShouldBeEmpty();
        Parts(one, "recoverable").Count.ShouldBe(2);
    }

    [Fact]
    public async Task ATreatyWithOneReinsurerAt100Percent_CedesExactlyAsBefore_AllToIt_REI004()
    {
        await Treaty("RP-ONE", "RP-ONE-P", new { reinsurer = "RE-1", share = 100 });
        var policy = Guid.CreateVersion7();
        await Deliver(Issued(policy, "RP-ONE-P", 100_000m, 3_050m), "general.GeneralPolicyIssued", "GeneralPolicy", policy);

        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT c.ceded_sum_insured || ':' || c.ceded_premium || '|' || string_agg(p.reinsurer || ':' || p.share_pct || ':' || p.ceded_sum_insured || ':' || p.ceded_premium, ',')
            FROM reinsurance.cession c JOIN reinsurance.cession_participant p ON p.tenant_id = c.tenant_id AND p.cession_id = c.id
            WHERE c.tenant_id = @t AND c.source_id = @p GROUP BY c.ceded_sum_insured, c.ceded_premium
            """, ("t", _tenant), ("p", policy))).ShouldBe("70000.00:2135.00|RE-1:100.0000:70000.00:2135.00");
    }

    [Fact]
    public async Task ATreatyWhoseParticipantsDontTotal100Percent_IsParked_AsConfiguration_ADR022_REI004()
    {
        await Treaty("RP-BAD", "RP-BAD-P", new { reinsurer = "RE-A", share = 60 }, new { reinsurer = "RE-B", share = 30 });
        var policy = Guid.CreateVersion7();
        var outcome = (await Deliver(Issued(policy, "RP-BAD-P", 100_000m, 3_050m), "general.GeneralPolicyIssued", "GeneralPolicy", policy))
            .Single(d => d.Consumer == "reinsurance.ReinsurancePolicies.GeneralPolicyIssued");
        outcome.Status.ShouldBe(DeliveryStatus.Parked);
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT prerequisite_code || ' ' || prerequisite_item FROM integration.parked_delivery WHERE tenant_id = @t AND consumer = 'reinsurance.ReinsurancePolicies.GeneralPolicyIssued'
            """, ("t", _tenant))).ShouldBe($"{PrerequisiteCodes.TreatyNotApplicable} RI_TREATY_NOT_SUPPORTED");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM reinsurance.cession WHERE tenant_id = @t AND source_id = @p", ("t", _tenant), ("p", policy))).ShouldBe(0L);
    }

    [Fact]
    public async Task ACessionCalculatedBeforeREI004_KeepsNoParts_AndItsRecoveryIsSplitByItsOwnTreatyVersion_REI004()
    {
        // Version 1 of the treaty, 50/50, which the old cession was calculated under; version 2 changes the split and is the one in force.
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_definitions", "EFFECTIVE", "RP-OLD", 1, Today.AddYears(-1), Today.AddDays(-10),
            ("treaty_code", "RP-OLD"), ("type", "QUOTA_SHARE"), ("retention", "30"), ("capacity", 5_000_000m), ("period_from", Today.AddYears(-1)),
            ("period_to", Today.AddYears(1)), ("participants", Participants(new { reinsurer = "RE-A", share = 50 }, new { reinsurer = "RE-B", share = 50 })));
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_definitions", "EFFECTIVE", "RP-OLD", 2, Today.AddDays(-9), null,
            ("treaty_code", "RP-OLD"), ("type", "QUOTA_SHARE"), ("retention", "30"), ("capacity", 5_000_000m), ("period_from", Today.AddYears(-1)),
            ("period_to", Today.AddYears(1)), ("participants", Participants(new { reinsurer = "RE-A", share = 90 }, new { reinsurer = "RE-C", share = 10 })));
        var (cession, policy) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await fixture.Database.ExecuteAsOwner("""
            INSERT INTO reinsurance.cession (tenant_id, id, created_at, created_by, treaty_code, source_type, source_id, period_start, period_end, ceded_sum_insured,
              ceded_premium, currency, rule_code, rule_version, calculated_at, product_code, treaty_version, gross_sum_insured, gross_premium, ceded_share)
            VALUES (@t, @id, now(), 'seed', 'RP-OLD', 'GENERAL_POLICY', @p, @from, @to, 70000, 2135, 'ZAR', 'RP-OLD-CR', 1, now(), 'RP-OLD-P', 1, 100000, 3050, 0.7)
            """, ("t", _tenant), ("id", cession), ("p", policy), ("from", Today.AddDays(-30)), ("to", Today.AddDays(334)));

        var read = await Get($"/api/v1/reinsurance/cessions/{cession}");
        read.GetProperty("participants").GetArrayLength().ShouldBe(0, "nothing is made up for a cession calculated before REI-004");

        await Deliver(new GeneralClaimSettled(Guid.CreateVersion7(), $"GO-{_suffix}", 1_000m, "ZAR", Today, policy), "general.GeneralClaimSettled", "GeneralClaim", policy);
        var recovery = (await Get($"/api/v1/reinsurance/recoveries?claimNumber=GO-{_suffix}")).GetProperty("items").EnumerateArray().Single();
        Parts(recovery, "recoverable").ShouldBe(["1:RE-A:50:350.00:ZAR", "2:RE-B:50:350.00:ZAR"], "split as version 1, the version the cession was calculated under");
    }

    [Fact]
    public async Task ATreatyDraft_IsRefused_UnlessItsParticipantsTotalExactly100Percent_EachOnce_REI004()
    {
        async Task<HttpResponseMessage> Draft(string code, params object[] participants) =>
            await _reader.Send(HttpMethod.Post, "/api/v1/reinsurance/static/treaty-definitions", new
            {
                code, treatyCode = code, type = "QUOTA_SHARE", retention = "30", capacity = 5_000_000m, periodFrom = Today, periodTo = Today.AddYears(1),
                participants, effectiveFrom = Today, changeReason = "REI-004 test",
            }, idempotent: true);

        foreach (var (code, participants) in new (string, object[])[]
                 {
                     ("RP-D90", [new { reinsurer = "RE-A", share = 60 }, new { reinsurer = "RE-B", share = 30 }]),
                     ("RP-DDUP", [new { reinsurer = "RE-A", share = 50 }, new { reinsurer = "RE-A", share = 50 }]),
                     ("RP-DSTR", [new { reinsurer = "RE-A", share = "100%" }]),
                     ("RP-DNONE", []),
                 })
        {
            var refused = await Draft(code, participants);
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, $"{code}: {await refused.Content.ReadAsStringAsync()}");
            (await refused.Json()).GetProperty("errors").GetProperty("participants").GetArrayLength().ShouldBe(1, code);
        }

        var drafted = await Draft("RP-DOK", new { reinsurer = "RE-A", share = 33.3333m }, new { reinsurer = "RE-B", share = 33.3333m }, new { reinsurer = "RE-C", share = 33.3334m });
        drafted.StatusCode.ShouldBe(HttpStatusCode.Created, await drafted.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TheParts_AreInsertOnly_ForTheModuleRole_REI004()
    {
        foreach (var table in new[] { "reinsurance.cession_participant", "reinsurance.recovery_participant" })
        {
            foreach (var privilege in new[] { "UPDATE", "DELETE" })
            {
                (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_reinsurance', '{table}', '{privilege}')")).ShouldBeFalse($"{table} {privilege}");
            }

            (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_reinsurance', '{table}', 'INSERT')")).ShouldBeTrue(table);
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT relforcerowsecurity FROM pg_class WHERE oid = '{table}'::regclass")).ShouldBeTrue(table);
        }
    }

    /// <summary>A treaty version in force with the participants given, and a cession rule naming the product (as GeneralCoInsuranceTests').</summary>
    private async Task Treaty(string treatyCode, string product, params object[] participants)
    {
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_definitions", "EFFECTIVE", treatyCode, Today.AddDays(-30), ("treaty_code", treatyCode),
            ("type", "QUOTA_SHARE"), ("retention", "30"), ("capacity", 5_000_000m), ("period_from", Today.AddYears(-1)), ("period_to", Today.AddYears(1)),
            ("participants", Participants(participants)));
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_cession_rules", "EFFECTIVE", treatyCode + "-CR", Today.AddDays(-30), ("rule_code", treatyCode + "-CR"),
            ("treaty", treatyCode), ("products", new[] { product }), ("allocation_basis", "SUM_INSURED"));
    }

    private static JsonElement Participants(params object[] participants) => JsonSerializer.SerializeToElement(participants);

    private GeneralPolicyIssued Issued(Guid policy, string product, decimal sumInsured, decimal premium) =>
        new(policy, $"GP-{policy.ToString("N")[..8]}", product, 1, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "MONTHLY", "DEBIT_ORDER", "ZAR",
            premium, Today, Today.AddYears(1).AddDays(-1), null, sumInsured);

    private async Task<IReadOnlyList<ConsumerDelivery>> Deliver<T>(T integrationEvent, string type, string aggregateType, Guid aggregateId) where T : IIntegrationEvent =>
        await _factory.Services.GetRequiredService<IEventBus>().Deliver(new EventEnvelope(Guid.CreateVersion7(), _tenant, type, 1, DateTimeOffset.UtcNow, aggregateType,
            aggregateId, Guid.CreateVersion7(), null, JsonSerializer.SerializeToElement(integrationEvent, JsonSerializerOptions.Web)), CancellationToken.None);

    private async Task<JsonElement> Get(string url)
    {
        var response = await _reader.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{url}: {await response.Content.ReadAsStringAsync()}");
        return await response.Json();
    }

    /// <summary>A view's participants: sequence, reinsurer, share, the amounts named, and currency.</summary>
    private static List<string> Parts(JsonElement view, params string[] amounts) =>
        view.GetProperty("participants").EnumerateArray().Select(p => string.Join(':', new[]
            {
                p.GetProperty("sequence").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), p.GetProperty("reinsurer").GetString()!,
                p.GetProperty("sharePct").GetDecimal().ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
            }.Concat(amounts.Select(a => p.GetProperty(a).GetDecimal().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))
            .Append(p.GetProperty("currency").GetString()!))).ToList();
}
