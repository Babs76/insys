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
using Insys.Finance.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// X1 (Ade, 2 January 2027; OQ-239): Finance's IExchangeRates, the spot rate in force on a business date, read on Finance's own role under
/// row-level security: the latest rate dated on or before the day among the versions in force, direct only, null when there is none.
/// </summary>
public sealed class ExchangeRatesTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Table = "finance.ref_exchange_rates_and_rate_types";
    private static readonly DateOnly Day = TestClock.Today;
    private IExchangeRates _rates = null!;
    private Guid _tenant;
    private Guid _other;
    private string _suffix = "";
    private string _from = "";
    private string _to = "";

    public async ValueTask InitializeAsync()
    {
        var factory = await fixture.Host();
        _rates = factory.Services.GetRequiredService<IExchangeRates>();
        _suffix = Guid.NewGuid().ToString("N")[..8];
        _tenant = Guid.CreateVersion7();
        _other = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(_tenant, "FX" + _suffix.ToUpperInvariant());
        await fixture.Database.SeedTenant(_other, "FY" + _suffix.ToUpperInvariant());

        // A currency pair of this run's own, so platform rows seeded here meet no other test.
        var letters = _suffix.Select(c => (char)('A' + Convert.ToInt32(c.ToString(), 16) % 26)).ToArray();
        (_from, _to) = ($"Q{letters[0]}{letters[1]}", $"Q{letters[2]}{letters[3]}");
        if (_from == _to)
        {
            _to = _from[..2] + (_from[2] == 'Z' ? 'Y' : 'Z');
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TheRateInForceOnTheBusinessDate_IsTheLatestRatedOnOrBeforeIt_NeverALaterOne_X1()
    {
        await Rate(_tenant, "OLD", 17m, Day.AddDays(-20));
        await Rate(_tenant, "NOW", 18.25m, Day.AddDays(-2));
        await Rate(_tenant, "LATER", 20m, Day.AddDays(1));
        // A version not yet effective, and one still a draft, are not in force.
        await Rate(_tenant, "NOT-YET", 30m, Day.AddDays(-1), effectiveFrom: Day.AddDays(1));
        await Rate(_tenant, "DRAFT", 40m, Day, status: "DRAFT");

        var spot = await _rates.Spot(_tenant, _from, _to, Day, CancellationToken.None);
        spot.ShouldNotBeNull();
        (spot.Rate, spot.RateDate, spot.FromCurrency, spot.ToCurrency).ShouldBe((18.25m, Day.AddDays(-2), _from, _to));
        (await _rates.Spot(_tenant, _from, _to, Day.AddDays(-10), CancellationToken.None))!.Rate.ShouldBe(17m);

        // Converted in decimal at that rate, not rounded.
        var converted = await _rates.Convert(_tenant, 1_000.333m, _from, _to, Day, CancellationToken.None);
        (converted!.Amount, converted.Currency, converted.Rate.Rate).ShouldBe((18_256.07725m, _to, 18.25m));
    }

    [Fact]
    public async Task WithNoRate_TheAnswerIsNull_ForTheCallerToFailClosed_AndNoInverseIsDerived_X1()
    {
        (await _rates.Spot(_tenant, _from, _to, Day, CancellationToken.None)).ShouldBeNull();
        await Rate(_tenant, "INVERSE", 0.05m, Day.AddDays(-1), from: _to, to: _from);
        (await _rates.Spot(_tenant, _from, _to, Day, CancellationToken.None)).ShouldBeNull();
        (await _rates.Convert(_tenant, 10m, _from, _to, Day, CancellationToken.None)).ShouldBeNull();
        await Rate(_tenant, "FUTURE", 18m, Day.AddDays(1));
        (await _rates.Spot(_tenant, _from, _to, Day, CancellationToken.None)).ShouldBeNull();

        // The same currency needs no rate.
        (await _rates.Convert(_tenant, 10m, _from, _from, Day, CancellationToken.None))!.Amount.ShouldBe(10m);
    }

    [Fact]
    public async Task ATenantsRates_AreNeverAnotherTenants_AndThePlatformsRateServesEveryTenant_UnderRowLevelSecurity_X1()
    {
        await Rate(_other, "OTHER", 99m, Day.AddDays(-1));
        (await _rates.Spot(_tenant, _from, _to, Day, CancellationToken.None)).ShouldBeNull();
        (await _rates.Spot(_other, _from, _to, Day, CancellationToken.None))!.Rate.ShouldBe(99m);

        // A platform rate serves every tenant; on the same rate date a tenant's own row comes first.
        await Rate(null, "PLATFORM", 18m, Day.AddDays(-3));
        (await _rates.Spot(_tenant, _from, _to, Day, CancellationToken.None))!.Rate.ShouldBe(18m);
        await Rate(_tenant, "OWN", 18.5m, Day.AddDays(-3));
        (await _rates.Spot(_tenant, _from, _to, Day, CancellationToken.None))!.Rate.ShouldBe(18.5m);
        (await _rates.Spot(_other, _from, _to, Day, CancellationToken.None))!.Rate.ShouldBe(99m);

        (await fixture.Database.ScalarAsOwner<bool>($"SELECT relforcerowsecurity FROM pg_class WHERE oid = '{Table}'::regclass")).ShouldBeTrue();
    }

    private Task Rate(Guid? tenant, string code, decimal rate, DateOnly rateDate, string status = "ACTIVE", DateOnly? effectiveFrom = null, string? from = null,
        string? to = null) =>
        fixture.Database.SeedStatic(tenant, Table, status, $"FX-{code}-{_suffix}", 1, effectiveFrom ?? Day.AddDays(-30), null,
            ("rate_type", "SPOT"), ("from_currency", from ?? _from), ("to_currency", to ?? _to), ("rate", rate), ("rate_date", rateDate), ("source", "TEST"));
}
