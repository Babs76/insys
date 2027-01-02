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
using System.Globalization;
using System.Net;
using System.Text.Json;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Contracts;
using Insys.Finance.Contracts;
using Insys.General.Contracts;
using Insys.Reinsurance.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// REI-011, REI-012, REI-016, REI-023 (A-001; OQ-231 slice 4; Ade's decisions record of 2 January 2027), through the whole host: subject premium is the
/// tenant's own-share gross written premium on the treaty's classes, less returns and the facultative premium that inures to it; a layer's deposit is
/// charged by its instalments and adjusted on subject premium after the period; reinstatement premium and over-recoveries reach each participant's
/// account by its share; a second person closes an account into a numbered debit or credit note, posted once to Finance through the posting rules, and a
/// correction is a reversal; missing terms and posting rules park; every new table is the tenant's own and the ledgers insert-only.
/// </summary>
public sealed class ReinsuranceTechnicalAccountTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly DateOnly LossDate = Today.AddDays(-5);

    // The reinstatement test's treaty period: 365 days, both counted, 265 left from the loss date (as ReinsuranceReinstatementTests).
    private static readonly DateOnly PeriodFrom = LossDate.AddDays(-100);
    private static readonly DateOnly PeriodTo = LossDate.AddDays(264);

    // A treaty year that has ended: last calendar year.
    private static readonly DateOnly LastYearFrom = new(Today.Year - 1, 1, 1);
    private static readonly DateOnly LastYearTo = new(Today.Year - 1, 12, 31);
    private static readonly string LastYear = (Today.Year - 1).ToString(CultureInfo.InvariantCulture);

    private InsysApiFactory _factory = null!;
    private Guid _tenant;
    private string _suffix = "";
    private HttpClient _maker = null!;
    private HttpClient _checker = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        _suffix = Guid.NewGuid().ToString("N")[..8];
        _tenant = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(_tenant, "TA" + _suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(_tenant, $"ta-maker-{_suffix}", ReinsurancePermissions.AccountRead, ReinsurancePermissions.AccountCreate,
            ReinsurancePermissions.AccountApprove, ReinsurancePermissions.RecoveryRead, FinancePermissions.PeriodUpdate, FinancePermissions.JournalRead);
        await fixture.Database.UserWithPermissions(_tenant, $"ta-checker-{_suffix}", ReinsurancePermissions.AccountRead, ReinsurancePermissions.AccountApprove);
        _maker = _factory.ClientFor(_tenant, $"ta-maker-{_suffix}");
        _checker = _factory.ClientFor(_tenant, $"ta-checker-{_suffix}");
        await fixture.Database.SeedStatic(_tenant, "claims.ref_reserve_types", "ACTIVE", "INDEMNITY", Today.AddYears(-1), ("category", "INDEMNITY"),
            ("posting_rule", "CLAIM_PAID"));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task SubjectPremium_IsOwnShareGrossWritten_LessReturns_LessInuringFacultativePremium_OnTheTreatysClasses_REI012()
    {
        var product = await Treaty("TA-SP", PeriodFrom, PeriodTo, [("RE-A", 100m)], deductFacultative: true, premium: null);

        // Written 100 000.55 at a 60% own share (co-insured, GEN-012): 60 000.33; an endorsement returning 1 000.10 at 60%: 600.06.
        var coInsured = Guid.CreateVersion7();
        var share = new GeneralCoInsurance(PeriodFrom, "LEAD", 60m, [new GeneralCoInsurer(Guid.CreateVersion7(), "FOLLOWER", 40m)]);
        await Issue(coInsured, $"SP1-{_suffix}", product, 100_000.55m, PeriodFrom.AddDays(1), share);
        await Deliver("general.GeneralPolicyEndorsed", coInsured, new GeneralPolicyEndorsed(coInsured, $"SP1-{_suffix}", Guid.CreateVersion7(), "E1", PeriodFrom.AddDays(20),
            99_000.45m, -1_000.10m, "ZAR", product, 1, [], 1_000_000m, CoInsurance: share));

        // 50 000.00 written, of which a facultative arrangement takes 30% (15 000.00, inuring), then cancelled with a 5 000.00 refund.
        var facultative = Guid.CreateVersion7();
        await fixture.Database.SeedStatic(_tenant, "reinsurance.mst_facultative_arrangements", "ACTIVE", $"FAC-{_suffix}", Today.AddYears(-1),
            ("arrangement_code", "FAC-" + _suffix[..6]), ("risk_reference", $"SP2-{_suffix}"), ("reinsurer", "RE-F"), ("share", 30m), ("terms_ref", "test"));
        await Issue(facultative, $"SP2-{_suffix}", product, 50_000m, PeriodFrom.AddDays(2));
        await _factory.DrainOutbox();
        await Deliver("general.GeneralPolicyCancelled", facultative, new GeneralPolicyCancelled(facultative, $"SP2-{_suffix}", "REQUEST", PeriodFrom.AddDays(30), 5_000m,
            "ZAR", product, 1));

        // Not subject premium: another product, and premium written before the treaty period.
        await Issue(Guid.CreateVersion7(), $"SP3-{_suffix}", "OTHER-" + _suffix[..4], 70_000m, PeriodFrom.AddDays(3));
        await Issue(Guid.CreateVersion7(), $"SP4-{_suffix}", product, 80_000m, PeriodFrom.AddDays(-1));

        var response = await _maker.GetAsync("/api/v1/reinsurance/treaties/TA-SP/subject-premium");
        var premium = await Ok(response);
        DocumentedSchema.ResponseProblems(premium, "core", "ReinsuranceGetSubjectPremium").ShouldBeEmpty();
        (premium.GetProperty("written").GetDecimal(), premium.GetProperty("returned").GetDecimal(), premium.GetProperty("inuring").GetDecimal(),
                premium.GetProperty("subjectPremium").GetDecimal(), premium.GetProperty("entries").GetInt32())
            .ShouldBe((110_000.33m, 5_600.06m, 15_000m, 89_400.27m, 5));

        // The adjustment comes after the treaty period, not before.
        var early = await _maker.Send(HttpMethod.Post, "/api/v1/reinsurance/treaties/TA-SP/adjustment-premium", new { treatyVersion = 1 }, idempotent: true);
        early.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await early.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TheDeposit_IsChargedByItsInstalments_ThenAdjustedOnSubjectPremium_ToEachParticipantsShare_LessWhatWasCharged_REI011_REI012()
    {
        var product = await Treaty("TA-MDP", LastYearFrom, LastYearTo, [("RE-A", 60m), ("RE-B", 40m)], deductFacultative: false,
            premium: (100_000.01m, 90_000m, 1.5m, [(LastYearFrom, 50m), (LastYearFrom.AddMonths(6), 50m)]));

        // 100 000.01 in two halves: 50 000.01 and 50 000.00; each 60/40, the cent to the larger remainder.
        var charged = (await Post("/api/v1/reinsurance/treaties/TA-MDP/deposit-premium", new { treatyVersion = 1 })).EnumerateArray().Select(Line).ToList();
        charged.ShouldBe(["RE-A:DEPOSIT_PREMIUM:30000.01:I1", "RE-B:DEPOSIT_PREMIUM:20000.00:I1", "RE-A:DEPOSIT_PREMIUM:30000.00:I2", "RE-B:DEPOSIT_PREMIUM:20000.00:I2"],
            ignoreOrder: true);
        (await Post("/api/v1/reinsurance/treaties/TA-MDP/deposit-premium", new { treatyVersion = 1 })).GetArrayLength().ShouldBe(0, "each instalment is charged once");

        // Subject premium 7 654 321.09 × 1.5% = 114 814.81635 → 114 814.82, above the minimum: 68 888.89 and 45 925.93, less 60 000.01 and 40 000.00 charged.
        await Issue(Guid.CreateVersion7(), $"MDP-{_suffix}", product, 7_654_321.09m, LastYearFrom.AddDays(10));
        var adjusted = (await Post("/api/v1/reinsurance/treaties/TA-MDP/adjustment-premium", new { treatyVersion = 1 })).EnumerateArray().Select(Line).ToList();
        adjusted.ShouldBe(["RE-A:ADJUSTMENT_PREMIUM:8888.88:A1", "RE-B:ADJUSTMENT_PREMIUM:5925.93:A1"], ignoreOrder: true);
        (await Post("/api/v1/reinsurance/treaties/TA-MDP/adjustment-premium", new { treatyVersion = 1 })).GetArrayLength().ShouldBe(0, "only a difference is charged again");

        var layers = await _maker.GetAsync("/api/v1/reinsurance/treaties/TA-MDP/layer-premiums?treatyVersion=1");
        var all = await Ok(layers);
        DocumentedSchema.ResponseProblems(all, "core", "ReinsuranceGetLayerPremiums").ShouldBeEmpty();
        var layer = all.EnumerateArray().Single();
        (layer.GetProperty("depositCharged").GetDecimal(), layer.GetProperty("adjustmentCharged").GetDecimal(), layer.GetProperty("adjusted").GetBoolean(),
                layer.GetProperty("instalments").EnumerateArray().Count(i => i.GetProperty("charged").GetBoolean()))
            .ShouldBe((100_000.01m, 14_814.81m, true, 2));
    }

    [Fact]
    public async Task ReinstatementPremium_IsSplitByTheRecoverysShares_ToTheCent_AndTheRecoveryIsOnEachAccount_REI008_REI004_REI016()
    {
        var product = await Treaty("TA-RIP", PeriodFrom, PeriodTo, [("RE-A", 33.3333m), ("RE-B", 66.6667m)], deductFacultative: false, premium: null);

        // 150 000.00 recovered and 27 226.03 reinstatement premium due (as ReinsuranceReinstatementTests).
        await Settle(product, $"RIP-{_suffix}", Guid.CreateVersion7(), 250_000m);
        await _factory.DrainOutbox();

        var lines = await Lines("TA-RIP");
        lines.Where(l => l.Contains("REINSTATEMENT_PREMIUM", StringComparison.Ordinal)).ShouldBe(
            ["RE-A:REINSTATEMENT_PREMIUM:9075.33:1:1", "RE-B:REINSTATEMENT_PREMIUM:18150.70:1:1"], ignoreOrder: true);
        lines.Where(l => l.Contains(":RECOVERY:", StringComparison.Ordinal)).ShouldBe(["RE-A:RECOVERY:-49999.95:-", "RE-B:RECOVERY:-100000.05:-"], ignoreOrder: true);
    }

    [Fact]
    public async Task AnOverRecovery_IsReturnedToEachParticipantByItsShare_OQ243_REI010()
    {
        var product = await Treaty("TA-OVR", PeriodFrom, PeriodTo, [("RE-A", 33.3333m), ("RE-B", 66.6667m)], deductFacultative: false, premium: null,
            deductSalvage: true);
        var claim = Guid.CreateVersion7();
        await Settle(product, $"OVR-{_suffix}", claim, 250_000m);

        // Salvage of 50 000.00 lowers the net loss to 200 000.00: 100 000.00 recoverable, 50 000.00 over-recovered, returned 16 666.65 and 33 333.35.
        await Deliver("general.RecoveryRecorded", claim, new RecoveryRecorded(Guid.CreateVersion7(), claim, $"OVR-{_suffix}", "SALVAGE", 50_000m, "ZAR", "INDEMNITY"));
        await _factory.DrainOutbox();
        (await Lines("TA-OVR")).Where(l => l.Contains("RECOVERY_RETURNED", StringComparison.Ordinal)).Select(l => l[..l.LastIndexOf(':')])
            .ShouldBe(["RE-A:RECOVERY_RETURNED:16666.65", "RE-B:RECOVERY_RETURNED:33333.35"], ignoreOrder: true);
    }

    [Fact]
    public async Task AClosedAccount_IsANotePerParticipant_ClosedByASecondPerson_PostedOnce_AndCorrectedOnlyByAReversal_SRS002_REI016_REI023_FIN003()
    {
        await Ledger(withRules: true);
        await Treaty("TA-CLS", LastYearFrom, LastYearTo, [("RE-A", 60m), ("RE-B", 40m)], deductFacultative: false,
            premium: (100_000m, 100_000m, 1m, [(LastYearFrom, 100m)]));
        await Post("/api/v1/reinsurance/treaties/TA-CLS/deposit-premium", new { treatyVersion = 1 });

        var notes = new List<string>();
        foreach (var (reinsurer, deposit) in new[] { ("RE-A", 60_000m), ("RE-B", 40_000m) })
        {
            var requested = await _maker.Send(HttpMethod.Post, "/api/v1/reinsurance/technical-accounts",
                new { treatyCode = "TA-CLS", reinsurer, currency = "ZAR", periodCode = LastYear }, idempotent: true);
            requested.StatusCode.ShouldBe(HttpStatusCode.Created, await requested.Content.ReadAsStringAsync());
            var account = await requested.Json();
            DocumentedSchema.ResponseProblems(account, "core", "ReinsuranceCloseTechnicalAccount").ShouldBeEmpty();
            (account.GetProperty("status").GetString(), account.GetProperty("balance").GetDecimal(), account.GetProperty("lines").GetArrayLength())
                .ShouldBe(("PendingClose", deposit, 1));
            var id = account.GetProperty("id").GetGuid();

            var self = await _maker.Send(HttpMethod.Post, $"/api/v1/reinsurance/technical-accounts/{id}/decide", new { approve = true }, ifMatch: requested.ETag());
            self.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await self.Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
            var closed = await _checker.Send(HttpMethod.Post, $"/api/v1/reinsurance/technical-accounts/{id}/decide", new { approve = true }, ifMatch: requested.ETag());
            closed.StatusCode.ShouldBe(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
            var note = await closed.Json();
            (note.GetProperty("status").GetString(), note.GetProperty("noteKind").GetString()).ShouldBe(("Closed", "CREDIT"), "the tenant owes the deposit");
            notes.Add(note.GetProperty("noteNumber").GetString()!);
        }

        notes.ShouldBe([$"RCN-{Today.Year:D4}-000001", $"RCN-{Today.Year:D4}-000002"], "numbered without gaps per note type and year");

        // The same period can't be closed again while its account stands, and its lines are in no other account.
        var again = await _maker.Send(HttpMethod.Post, "/api/v1/reinsurance/technical-accounts",
            new { treatyCode = "TA-CLS", reinsurer = "RE-A", currency = "ZAR", periodCode = LastYear }, idempotent: true);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Ok(await _maker.GetAsync("/api/v1/reinsurance/technical-account-lines?treatyCode=TA-CLS&openOnly=true"))).GetProperty("items").GetArrayLength().ShouldBe(0);

        // Posted once each, through the posting rule, even when the events are delivered again.
        await _factory.DrainOutbox();
        await _factory.DrainOutbox();
        (await Journals()).ShouldBe("2:0:100000.00");

        // A correction is a reversal: requested with a reason, approved by a second person, by a note of the other kind; Finance reverses the journal.
        var first = (await Ok(await _maker.GetAsync("/api/v1/reinsurance/technical-accounts?treatyCode=TA-CLS&reinsurer=RE-A"))).GetProperty("items")[0];
        var id0 = first.GetProperty("id").GetGuid();
        var get = await _maker.GetAsync($"/api/v1/reinsurance/technical-accounts/{id0}");
        var reverse = await _maker.Send(HttpMethod.Post, $"/api/v1/reinsurance/technical-accounts/{id0}/reverse", new { reason = "Closed on the wrong deposit schedule" },
            ifMatch: get.ETag());
        reverse.StatusCode.ShouldBe(HttpStatusCode.OK, await reverse.Content.ReadAsStringAsync());
        var reversed = await _checker.Send(HttpMethod.Post, $"/api/v1/reinsurance/technical-accounts/{id0}/decide", new { approve = true }, ifMatch: reverse.ETag());
        reversed.StatusCode.ShouldBe(HttpStatusCode.OK, await reversed.Content.ReadAsStringAsync());
        var after = await reversed.Json();
        (after.GetProperty("status").GetString(), after.GetProperty("reversalNoteNumber").GetString(), after.GetProperty("noteNumber").GetString())
            .ShouldBe(("Reversed", $"RDN-{Today.Year:D4}-000001", notes[0]), "the closed note itself never changes");
        await _factory.DrainOutbox();
        (await Journals()).ShouldBe("3:1:40000.00");
        (await Ok(await _maker.GetAsync("/api/v1/reinsurance/technical-account-lines?treatyCode=TA-CLS&reinsurer=RE-A&openOnly=true"))).GetProperty("items")
            .GetArrayLength().ShouldBe(1, "the reversed account's line is open for a new account");

        foreach (var table in new[] { "technical_account_line", "technical_account_entry", "subject_premium" })
        {
            foreach (var privilege in new[] { "UPDATE", "DELETE" })
            {
                (await fixture.Database.ScalarAsOwner<bool>($"SELECT has_table_privilege('insys_reinsurance', 'reinsurance.{table}', '{privilege}')")).ShouldBeFalse($"{table} {privilege}");
            }
        }

        await Should.ThrowAsync<Npgsql.PostgresException>(() => fixture.Database.ExecuteAsOwner("DELETE FROM reinsurance.note_number_counter WHERE tenant_id = @t",
            ("t", _tenant)));
    }

    [Fact]
    public async Task MissingTerms_AreRefusedOrPark_AndAMissingPostingRule_KeepsTheNotesPostingAsAnException_A3_FIN007()
    {
        // A layer that states no minimum and deposit premium can't charge or adjust it: no platform default (A-3).
        await Treaty("TA-NOT", LastYearFrom, LastYearTo, [("RE-A", 100m)], deductFacultative: false, premium: null);
        var refused = await _maker.Send(HttpMethod.Post, "/api/v1/reinsurance/treaties/TA-NOT/deposit-premium", new { treatyVersion = 1 }, idempotent: true);
        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await refused.Code()).ShouldBe("RI_TREATY_NOT_SUPPORTED");

        // A return for a treaty version whose participants can't be applied parks, retried when the treaty is published.
        var delivered = await _factory.Services.GetRequiredService<IEventBus>().Deliver(Envelope("reinsurance.LayerOverRecoveryChanged", Guid.CreateVersion7(),
            new LayerOverRecoveryChanged(Guid.CreateVersion7(), "TA-NONE", 1, "TA-NONE-L1", 1, "CLAIM:X", 10m, 10m, "ZAR")), CancellationToken.None);
        delivered.Single(d => d.Consumer == "reinsurance.AccountLines.LayerOverRecoveryChanged").Status.ShouldBe(DeliveryStatus.Parked);

        // No posting rule for RI_DEPOSIT_PREMIUM: the note is issued, and Finance keeps its posting as a posting exception.
        await Ledger(withRules: false);
        await Treaty("TA-NPR", LastYearFrom, LastYearTo, [("RE-A", 100m)], deductFacultative: false, premium: (1_000m, 1_000m, 1m, [(LastYearFrom, 100m)]));
        await Post("/api/v1/reinsurance/treaties/TA-NPR/deposit-premium", new { treatyVersion = 1 });
        var requested = await _maker.Send(HttpMethod.Post, "/api/v1/reinsurance/technical-accounts",
            new { treatyCode = "TA-NPR", reinsurer = "RE-A", currency = "ZAR", periodCode = LastYear }, idempotent: true);
        var id = (await requested.Json()).GetProperty("id").GetGuid();
        (await _checker.Send(HttpMethod.Post, $"/api/v1/reinsurance/technical-accounts/{id}/decide", new { approve = true }, ifMatch: requested.ETag()))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM finance.posting_exception WHERE tenant_id = @t AND event_type = 'reinsurance.TechnicalAccountClosed'",
            ("t", _tenant))).ShouldBe(1L);
        (await Journals()).ShouldBe("0:0:0");
    }

    [Fact]
    public async Task AnotherTenant_SeesNoneOfTheAccountsLinesOrSubjectPremium_AndTheNewTablesAreTheTenantsOwn_TEN002_REI016()
    {
        await Treaty("TA-TI", LastYearFrom, LastYearTo, [("RE-A", 100m)], deductFacultative: false, premium: (1_000m, 1_000m, 1m, [(LastYearFrom, 100m)]));
        await Post("/api/v1/reinsurance/treaties/TA-TI/deposit-premium", new { treatyVersion = 1 });
        var requested = await _maker.Send(HttpMethod.Post, "/api/v1/reinsurance/technical-accounts",
            new { treatyCode = "TA-TI", reinsurer = "RE-A", currency = "ZAR", periodCode = LastYear }, idempotent: true);
        var id = (await requested.Json()).GetProperty("id").GetGuid();

        var other = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(other, "TO" + _suffix.ToUpperInvariant());
        await fixture.Database.UserWithPermissions(other, $"ta-other-{_suffix}", ReinsurancePermissions.AccountRead, ReinsurancePermissions.AccountApprove);
        var stranger = _factory.ClientFor(other, $"ta-other-{_suffix}");
        (await stranger.GetAsync($"/api/v1/reinsurance/technical-accounts/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Ok(await stranger.GetAsync("/api/v1/reinsurance/technical-account-lines?treatyCode=TA-TI"))).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await Ok(await stranger.GetAsync("/api/v1/reinsurance/technical-accounts"))).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await stranger.GetAsync("/api/v1/reinsurance/treaties/TA-TI/subject-premium")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await stranger.Send(HttpMethod.Post, $"/api/v1/reinsurance/technical-accounts/{id}/decide", new { approve = true }, ifMatch: requested.ETag()))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);

        foreach (var table in new[] { "technical_account", "technical_account_line", "technical_account_entry", "subject_premium", "note_number_counter" })
        {
            (await fixture.Database.ScalarAsOwner<bool>($"SELECT relforcerowsecurity FROM pg_class WHERE oid = 'reinsurance.{table}'::regclass")).ShouldBeTrue(table);
        }
    }

    /// <summary>
    /// An excess of loss treaty version over the period, with its participants, one layer of 200 000.00 over 100 000.00 with one reinstatement at 100% of a
    /// 50 000.00 premium pro rata as to time, optionally its minimum and deposit premium, and a cession rule naming a product.
    /// </summary>
    private async Task<string> Treaty(string treatyCode, DateOnly from, DateOnly to, (string Reinsurer, decimal Share)[] participants, bool deductFacultative,
        (decimal Deposit, decimal Minimum, decimal Rate, (DateOnly Due, decimal Pct)[] Instalments)? premium, bool deductSalvage = false)
    {
        var product = treatyCode + "-P";
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_definitions", "EFFECTIVE", treatyCode, from.AddDays(-30),
            ("treaty_code", treatyCode), ("type", "EXCESS_OF_LOSS"), ("retention", "0"), ("capacity", 0m), ("period_from", from), ("period_to", to),
            ("participants", JsonSerializer.SerializeToElement(participants.Select(p => new { reinsurer = p.Reinsurer, share = p.Share }))),
            ("deduct_facultative", deductFacultative), ("deduct_salvage_subrogation", deductSalvage), ("include_loss_adjustment_expenses", false));
        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_cession_rules", "EFFECTIVE", treatyCode + "-CR", from.AddDays(-30), ("rule_code", treatyCode + "-CR"),
            ("treaty", treatyCode), ("products", new[] { product }), ("allocation_basis", "SUM_INSURED"));
        (string, object)[] layer =
        [
            ("treaty", treatyCode), ("treaty_version", 1), ("layer_no", 1), ("retention", 100_000m), ("occurrence_limit", 200_000m), ("aggregate_deductible", 0m),
            ("currency", "ZAR"), ("reinstatements_unlimited", false), ("reinstatements", 1), ("reinstatement_rates", JsonSerializer.SerializeToElement(new[] { 100m })),
            ("reinstatement_pro_rata_time", true), ("premium", 50_000m),
        ];
        if (premium is { } p)
        {
            layer =
            [
                .. layer, ("deposit_premium", p.Deposit), ("minimum_premium", p.Minimum), ("adjustable_rate_pct", p.Rate),
                ("deposit_instalments", JsonSerializer.SerializeToElement(p.Instalments.Select(i => new
                {
                    dueDate = i.Due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), pct = i.Pct,
                }))),
            ];
        }

        await fixture.Database.SeedStatic(_tenant, "reinsurance.cfg_treaty_layers", "EFFECTIVE", $"{treatyCode}-L1", from.AddDays(-30), layer);
        return product;
    }

    /// <summary>Finance for the tenant: its base currency, accounts, this month's period open, and (with rules) the deposit premium's posting rule.</summary>
    private async Task Ledger(bool withRules)
    {
        await fixture.Database.SeedStatic(_tenant, "tenant.cfg_locale_defaults", "EFFECTIVE", "LOCALE-TA", Today.AddDays(-90), ("tenant", "A"), ("base_currency", "ZAR"),
            ("languages", new[] { "en" }), ("default_language", "en"), ("time_zone", "Africa/Johannesburg"), ("country", "ZA"));
        foreach (var account in new[] { "2300", "5100" })
        {
            await fixture.Database.SeedStatic(_tenant, "finance.mst_chart_of_accounts", "ACTIVE", $"ACC-{account}", Today.AddDays(-90), ("account_code", account),
                ("name", $"Account {account}"), ("type", "LIABILITY"), ("gl_account", "GL" + account), ("status", "ACTIVE"));
        }

        var month = new DateOnly(Today.Year, Today.Month, 1);
        await fixture.Database.SeedStatic(_tenant, "finance.cfg_accounting_calendar_and_periods", "EFFECTIVE", $"CAL-{month:yyyy-MM}", Today.AddDays(-90),
            ("period_code", $"{month:yyyy-MM}"), ("start_date", month), ("end_date", month.AddMonths(1).AddDays(-1)));
        if (withRules)
        {
            await fixture.Database.SeedStatic(_tenant, "finance.cfg_posting_rules", "EFFECTIVE", "PR-RI-DEP", Today.AddDays(-90), ("rule_code", "PR-RI-DEP"),
                ("transaction_type", TransactionTypes.ReinsuranceDepositPremium), ("debit_account", "5100"), ("credit_account", "2300"));
        }

        (await _maker.PostAsync($"/api/v1/finance/periods/{month:yyyy-MM}/open", null)).StatusCode.ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.Conflict);
    }

    /// <summary>journals:reversals:the net debit to the reinsurance premium account, of the tenant's technical accounts.</summary>
    private Task<string> Journals() => fixture.Database.ScalarAsOwner<string>("""
        SELECT count(DISTINCT j.id) || ':' || count(DISTINCT j.id) FILTER (WHERE j.reverses_journal_id IS NOT NULL) || ':'
          || COALESCE(sum(s.debit - s.credit) FILTER (WHERE s.account_code = '5100'), 0)::text
        FROM finance.journal j LEFT JOIN finance.subledger_entry s ON s.journal_id = j.id AND s.tenant_id = j.tenant_id
        WHERE j.tenant_id = @t AND EXISTS (SELECT 1 FROM finance.subledger_entry e WHERE e.journal_id = j.id AND e.business_ref_type = 'RI_ACCOUNT')
        """, ("t", _tenant))!;

    private async Task Issue(Guid policy, string number, string product, decimal premium, DateOnly start, GeneralCoInsurance? coInsurance = null) =>
        await Deliver("general.GeneralPolicyIssued", policy, new GeneralPolicyIssued(policy, number, product, 1, Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), "ANNUAL", "EFT", "ZAR", premium, start, start.AddYears(1).AddDays(-1), null, 1_000_000m, CoInsurance: coInsurance));

    /// <summary>A General claim paid today, its loss on <see cref="LossDate"/>, as Reinsurance hears it.</summary>
    private async Task Settle(string product, string claimNumber, Guid claim, decimal amount)
    {
        var policy = Guid.CreateVersion7();
        var delivered = await _factory.Services.GetRequiredService<IEventBus>().Deliver(Envelope("general.GeneralClaimSettled", policy,
            new GeneralClaimSettled(claim, claimNumber, amount, "ZAR", Today, policy, 0m, LossDate, null, "INDEMNITY", product)), CancellationToken.None);
        delivered.Single(d => d.Consumer == "reinsurance.ReinsurancePolicies.GeneralClaimSettled").Status.ShouldBe(DeliveryStatus.Processed);
    }

    private async Task Deliver<T>(string type, Guid aggregate, T payload) =>
        await _factory.Services.GetRequiredService<IEventBus>().Deliver(Envelope(type, aggregate, payload), CancellationToken.None);

    private EventEnvelope Envelope<T>(string type, Guid aggregate, T payload) =>
        new(Guid.CreateVersion7(), _tenant, type, 1, DateTimeOffset.UtcNow, "Test", aggregate, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(payload, JsonSerializerOptions.Web));

    private async Task<JsonElement> Post(string url, object body)
    {
        var response = await _maker.Send(HttpMethod.Post, url, body, idempotent: true);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{url}: {await response.Content.ReadAsStringAsync()}");
        return await response.Json();
    }

    /// <summary>reinsurer:kind:amount:item of each line of a treaty.</summary>
    private async Task<List<string>> Lines(string treatyCode) =>
        (await Ok(await _maker.GetAsync($"/api/v1/reinsurance/technical-account-lines?treatyCode={treatyCode}"))).GetProperty("items").EnumerateArray().Select(Line).ToList();

    private static string Line(JsonElement l) => string.Create(CultureInfo.InvariantCulture,
        $"{l.GetProperty("reinsurer").GetString()}:{l.GetProperty("kind").GetString()}:{l.GetProperty("amount").GetDecimal():0.00}:{l.GetProperty("itemKey").GetString()}");

    private static async Task<JsonElement> Ok(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Json();
    }
}
