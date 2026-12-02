/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : INSYS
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
using Insys.Seed;
using Insys.Testing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Insys.IntegrationTests;

/// <summary>Workstream F: the sample tenant, through the governed API alone.</summary>
public sealed class OftzaSeedTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private Task<(OftzaSeed Seed, Persona Admin)> Run() => Start(fixture, only: null, accounts: true);

    /// <summary>The seed against this fixture's host, as Program.cs runs it; <paramref name="only"/> as its --only flag.</summary>
    internal static async Task<(OftzaSeed Seed, Persona Admin)> Start(DatabaseFixture fixture, string? only, bool accounts)
    {
        var db = fixture.Database;
        var host = await fixture.Host();
        string[] platform = ["tenant.read", "tenant.create", "tenant.update", "user.read", "user.create", "user.update", "approval.read", "approval.approve", "static_data.read", "static_data.create", "static_data.update", "static_data.approve"];
        await db.UserWithPermissions(DatabaseFixture.Operator, "seed-platform-1", platform);
        var second = await db.UserWithPermissions(DatabaseFixture.Operator, "seed-platform-2", platform);
        var role = await db.RoleWithPermissions(DatabaseFixture.Operator);
        await db.AssignRole(DatabaseFixture.Operator, second, role);
        await db.SeedStatic(DatabaseFixture.Operator, "workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", "AUTH-SEED-ADM", new DateOnly(2026, 1, 1), ("role_code", role),
            ("transaction_type", "TENANT_ADMINISTRATOR"), ("limit_value", 1m), ("delegation_allowed", false));
        // As the operator's bootstrap gives PLATFORM_ADMIN (db/bootstrap/operator.sql): the other administrator's privileged role assignments.
        await db.SeedStatic(DatabaseFixture.Operator, "workflow.cfg_delegation_and_approval_authority", "EFFECTIVE", "AUTH-SEED-PRIV", new DateOnly(2026, 1, 1), ("role_code", role),
            ("transaction_type", "PRIVILEGED_ROLE"), ("limit_value", 1m), ("delegation_allowed", false));
        var seed = new OftzaSeed(new SeedContext(new Persona(host.StrictClientFor(DatabaseFixture.Operator, "seed-platform-1")), new Persona(host.StrictClientFor(DatabaseFixture.Operator, "seed-platform-2")),
            (tenant, subject) => new Persona(host.StrictClientFor(tenant, subject, "insys-web")), () => host.DrainOutbox(), async () =>
            {
                await host.Services.GetRequiredService<Insys.Billing.Infrastructure.BillingJobs>().Run(CancellationToken.None);
                await host.DrainOutbox();
                await host.Services.GetRequiredService<Insys.Life.Infrastructure.LifeJobs>().Run(CancellationToken.None);
                await host.Services.GetRequiredService<Insys.General.Infrastructure.GeneralJobs>().Run(CancellationToken.None);
                await host.DrainOutbox();
            }, Accounts: accounts, Only: only));
        try
        {
            await seed.Run();
        }
        catch (SeedRefusedException refused)
        {
            throw new InvalidOperationException("GAPS " + string.Join(" | ", seed.Gaps) + " :: " + refused.Message[..Math.Min(refused.Message.Length, 1500)]);
        }

        return (seed, new Persona(host.ClientFor(seed.TenantId, OftzaSeed.FirstAdministrator)));
    }

    [Fact]
    public async Task TheSeed_MakesASampleTenant_WithTwoAdministrators_AndARunAgainChangesNothing()
    {
        var (seed, _) = await Run();

        // Ade, 18 November 2026: the sample tenant's configuration is complete, so nothing it raises parks for missing configuration, fails or is dead-lettered.
        var stuck = await fixture.Database.ScalarAsOwner<string?>("""
            SELECT string_agg(format('%s %s %s (%s, %s)', status, coalesce(prerequisite_code, ''), coalesce(prerequisite_item, ''), consumer, event_type), ' | '
                              ORDER BY status, consumer, prerequisite_item)
            FROM integration.parked_delivery WHERE tenant_id = @t AND status IN ('PARKED', 'FAILING', 'RETRYING', 'DEAD_LETTERED')
            """, ("t", seed.TenantId));
        stuck.ShouldBeNull("every delivery for the sample tenant is handled");

        (await fixture.Database.ScalarAsOwner<bool>("SELECT sample FROM tenant.tenant WHERE id = @t", ("t", seed.TenantId))).ShouldBeTrue();

        // French plan 3b (Ade, 2 December 2026): the sample code names the file translates carry French beside their unchanged English label.
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(code || '=' || label || '/' || (labels ->> 'fr') || '/' || coalesce(labels ->> 'en', '-'), ', ' ORDER BY code)
              FROM general.ref_peril_codes WHERE tenant_id = @t
            """, ("t", seed.TenantId))).ShouldBe("ACC=Accident/Accident/-, FIRE=Fire/Incendie/-");
        (await fixture.Database.ScalarAsOwner<string>("SELECT labels ->> 'fr' FROM general.cfg_endorsement_types WHERE tenant_id = @t AND code = 'CHANGE_SI'", ("t", seed.TenantId)))
            .ShouldBe("Modification du capital assuré");
        var reportNames = await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM reporting.cfg_report_catalogue_and_access_rules WHERE tenant_id = @t AND (labels ->> 'fr') IS NOT NULL AND (labels ->> 'en') IS NULL
            """, ("t", seed.TenantId));
        reportNames.ShouldBe(OftzaSeed.ReportCatalogue.Count, "every report name has a French label, and no English one beside its name");
        SampleTranslations.Keys.Count.ShouldBe(9 + OftzaSeed.ReportCatalogue.Count, "the file covers the nine General code names and every report");
        // The seed's own locale defaults, one version (french-oftza, which may have run first on this shared tenant, adds its own with fr).
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM tenant.cfg_locale_defaults WHERE tenant_id = @t AND NOT ('fr' = ANY (languages))", ("t", seed.TenantId))).ShouldBe(1L);

        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM iam.user_account WHERE tenant_id = @t AND username LIKE 'oftza-%'", ("t", seed.TenantId))).ShouldBeGreaterThan(15L, "a persona per role template");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM iam.user_role_assignment WHERE tenant_id = @t AND role_code = 'TENANT_ADMIN'", ("t", seed.TenantId))).ShouldBe(4L, "the seed's two administrators, and the Preview's ADMIN01 and ADMIN02");
        var users = await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM iam.user_account WHERE tenant_id = @t", ("t", seed.TenantId));
        (await fixture.Database.ScalarAsOwner<string>("SELECT status FROM tenant.tenant WHERE id = @t", ("t", seed.TenantId))).ShouldBe("ACTIVE");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.party WHERE tenant_id = @t", ("t", seed.TenantId))).ShouldBe(30L, "20 people, 5 companies, 3 providers and 2 brokers");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(DISTINCT product_code) FROM product.cfg_product_definitions_and_versions WHERE tenant_id = @t AND record_status = 'PUBLISHED'", ("t", seed.TenantId))).ShouldBe(5L, "motor, household, funeral, term and the medical scheme, all by the real route");
        async Task<long> Count(string sql) => await fixture.Database.ScalarAsOwner<long>(sql, ("t", seed.TenantId));
        (await Count("SELECT count(*) FROM life.policy WHERE tenant_id = @t")).ShouldBe(12L);
        (await Count("SELECT count(*) FROM life.policy WHERE tenant_id = @t AND status = 'LAPSED'")).ShouldBe(2L);
        // OQ-164 (beta check, 19 November 2026): Life reads a rated premium as one instalment at the policy's frequency. Every sample Life policy is
        // monthly, and its premium is a monthly instalment by the sample rates (sum assured × the age band's rate + the 50 policy fee; every holder is
        // 41 to 65 next birthday): funeral 30,000 × 0.005 + 50 = 200; term 1,000,000 × 0.0012 + 50 = 1,250; term 500,000 × 0.0012 + 50 = 650.
        // The two migrated policies keep their source system's 150. A missed instalment in arrears is the policy's own instalment.
        var lifePremiums = await fixture.Database.ScalarAsOwner<string>(
            "SELECT string_agg(line, '; ' ORDER BY line) FROM (SELECT p.product_code || ' ' || b.sum_assured::numeric(18,0) || ' ' || p.premium_frequency || ' ' || b.premium || ' x' || count(*) AS line "
            + "FROM life.policy p JOIN life.policy_benefit b ON b.tenant_id = p.tenant_id AND b.policy_id = p.id WHERE p.tenant_id = @t "
            + "GROUP BY p.product_code, b.sum_assured, p.premium_frequency, b.premium) lines", ("t", seed.TenantId));
        lifePremiums.ShouldBe("OFT-FUNERAL 30000 MONTHLY 200.00 x3; OFT-TERM 1000000 MONTHLY 1250.00 x3; OFT-TERM 500000 MONTHLY 150.00 x2; OFT-TERM 500000 MONTHLY 650.00 x4");
        (await Count("SELECT count(*) FROM billing.invoice i JOIN life.policy p ON p.tenant_id = i.tenant_id AND p.id = i.policy_ref WHERE i.tenant_id = @t AND i.source_domain = 'LIFE' AND i.total_amount = 100")).ShouldBe(0L,
            "a sample overdue Life premium is the policy's own instalment, not a fixed 100");
        (await Count("SELECT count(*) FROM general.policy WHERE tenant_id = @t")).ShouldBe(12L);
        (await Count("SELECT count(*) FROM general.policy WHERE tenant_id = @t AND status = 'CANCELLED'")).ShouldBe(2L);
        (await Count("SELECT count(*) FROM general.renewal WHERE tenant_id = @t")).ShouldBe(2L, "two policies near their end await renewal");
        (await Count("SELECT count(*) FROM health.membership WHERE tenant_id = @t")).ShouldBe(12L);
        (await Count("SELECT count(*) FROM health.membership WHERE tenant_id = @t AND status = 'SUSPENDED'")).ShouldBe(2L);
        (await Count("SELECT count(*) FROM health.membership WHERE tenant_id = @t AND status = 'TERMINATED'")).ShouldBe(2L);
        (await Count("SELECT count(DISTINCT status) FROM general.claim WHERE tenant_id = @t")).ShouldBeGreaterThanOrEqualTo(4L, "claims at each main stage");
        (await Count("SELECT count(*) FROM general.claim WHERE tenant_id = @t AND status = 'DECLINED'")).ShouldBe(1L);
        (await Count("SELECT count(*) FROM life.claim WHERE tenant_id = @t")).ShouldBe(5L);
        (await Count("SELECT count(*) FROM health.medical_claim WHERE tenant_id = @t AND status = 'PAID'")).ShouldBe(2L);
        (await Count("SELECT count(*) FROM payment.payout_batch WHERE tenant_id = @t AND status IN ('RELEASED', 'SETTLED')")).ShouldBeGreaterThanOrEqualTo(1L, "released by a second person");
        (await Count("SELECT count(*) FROM payment.payment WHERE tenant_id = @t AND status = 'FAILED'")).ShouldBe(1L, "one collection bounced");
        (await Count("SELECT count(*) FROM payment.payment WHERE tenant_id = @t AND status = 'UNKNOWN'")).ShouldBe(1L, "one with no clear answer");
        (await Count("SELECT count(*) FROM finance.journal WHERE tenant_id = @t")).ShouldBeGreaterThan(50L, "the records' journals");
        (await Count("SELECT count(*) FROM billing.refund_request WHERE tenant_id = @t")).ShouldBe(1L);
        (await Count("SELECT count(*) FROM health.provider_statement WHERE tenant_id = @t")).ShouldBe(1L);
        (await Count("SELECT count(DISTINCT u.username) FROM iam.user_account u JOIN iam.user_role_assignment r ON r.tenant_id = u.tenant_id AND r.user_id = u.id AND r.status = 'ACTIVE' WHERE u.tenant_id = @t AND u.username ~ '^[a-z]+0[12]$'")).ShouldBe((long)OftzaSeed.PreviewAccounts.Count, "every Preview account, its role in force");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(DISTINCT u.username) FROM iam.user_account u JOIN iam.user_role_assignment r ON r.tenant_id = u.tenant_id AND r.user_id = u.id AND r.status = 'ACTIVE' WHERE u.tenant_id = @t AND u.username IN ('operator01', 'operator02', 'steward01', 'steward02')",
            ("t", DatabaseFixture.Operator))).ShouldBe(4L, "the operator tenant's four, their roles in force");
        (await Count("SELECT count(*) FROM iam.user_subject_link WHERE tenant_id = @t AND status = 'ACTIVE'")).ShouldBe(6L, "a member, a broker and a provider on their portals, as personas and as Preview accounts");
        (await Count("SELECT count(*) FROM reinsurance.cession WHERE tenant_id = @t")).ShouldBeGreaterThan(0L, "General policies ceded to the treaty");
        (await Count("SELECT count(*) FROM commission.commission_statement WHERE tenant_id = @t")).ShouldBe(1L);
        (await Count("SELECT count(*) FROM workflow.service_case WHERE tenant_id = @t")).ShouldBe(5L, "a claim disputed through a complaint, an enquiry, a provider's dispute, and a complaint decided and appealed");
        (await Count("SELECT count(DISTINCT family) FROM workflow.service_case WHERE tenant_id = @t")).ShouldBe(4L, "cases of each family");
        (await Count("SELECT count(*) FROM finance.tax_return WHERE tenant_id = @t")).ShouldBe(1L, "one VAT return prepared");
        (await Count("SELECT count(*) FROM finance.accounting_period WHERE tenant_id = @t AND status = 'CLOSED'")).ShouldBe(1L, "last month closed");

        // BR-140: a channel per portal, so a portal user's calls pass the channel check (CHANNEL_NOT_ENABLED before).
        (await Count("SELECT count(*) FROM channel.cfg_channel_definitions WHERE tenant_id = @t AND record_status IN ('PUBLISHED', 'EFFECTIVE', 'ACTIVE') AND audience IN ('CUSTOMER', 'BROKER', 'PROVIDER')")).ShouldBe(3L);
        var host = await fixture.Host();
        foreach (var (subject, client) in new[] { ("oftza-member", "member-portal"), ("oftza-broker", "broker-portal"), ("oftza-provider", "provider-portal") })
        {
            // Signed in with a second factor, as the broker and provider portals require (BR-008): what's left to refuse is the channel.
            var me = await host.ClientFor(seed.TenantId, subject, client, multiFactor: true).GetAsync("/api/v1/identity/me");
            me.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, $"{subject} on {client}: {await me.Content.ReadAsStringAsync()}");
        }

        // BR-142 and BR-143: a bordereaux layout for the quota share, and consent purposes.
        (await Count("SELECT count(*) FROM reinsurance.cfg_bordereaux_layouts WHERE tenant_id = @t AND record_status IN ('PUBLISHED', 'EFFECTIVE', 'ACTIVE') AND treaty = 'OFT-QS-1'")).ShouldBe(1L);
        (await Count("SELECT count(*) FROM party.cfg_consent_purposes WHERE tenant_id = @t AND record_status IN ('PUBLISHED', 'EFFECTIVE', 'ACTIVE') AND jurisdiction = 'ZA'")).ShouldBe(2L);

        // Legal hold (Ade, 25 October 2026): only the compliance officer approves a release, never the tenant administrator; and the sample reasons are in force.
        (await fixture.Database.ScalarAsOwner<string>("SELECT string_agg(DISTINCT role_code, ',') FROM workflow.cfg_delegation_and_approval_authority WHERE tenant_id = @t AND transaction_type = 'LEGAL_HOLD_RELEASE' AND record_status NOT IN ('WITHDRAWN', 'RETIRED')",
            ("t", seed.TenantId))).ShouldBe("COMPLIANCE_OFFICER");
        (await fixture.Database.ScalarAsOwner<string>("SELECT string_agg(code, ',' ORDER BY code) FROM document.ref_legal_hold_reason_codes WHERE tenant_id = @t AND record_status = 'ACTIVE' AND authority_role = 'COMPLIANCE_OFFICER'",
            ("t", seed.TenantId))).ShouldBe(string.Join(',', OftzaSeed.LegalHoldReasons.Select(r => r.Code).Order(StringComparer.Ordinal)));

        // SRS-002 (Ade, 20 November 2026): the addendum's three BLOCK rules are in force, so INSYS refuses a role or a user holding both sides; no seeded
        // role holds both functions of one.
        (await fixture.Database.ScalarAsOwner<string>("SELECT string_agg(code || '=' || function_a || '/' || function_b, ',' ORDER BY code) FROM iam.cfg_segregation_of_duties_conflict_rules WHERE tenant_id = @t AND record_status IN ('PUBLISHED', 'EFFECTIVE') AND conflict = 'BLOCK'",
            ("t", seed.TenantId))).ShouldBe(string.Join(',', OftzaSeed.SegregationOfDuties.OrderBy(r => r.Code, StringComparer.Ordinal).Select(r => $"{r.Code}={r.FunctionA}/{r.FunctionB}")));
        (await Count("""
            SELECT count(*) FROM iam.cfg_segregation_of_duties_conflict_rules r
            WHERE r.tenant_id = @t AND r.conflict = 'BLOCK' AND r.record_status IN ('PUBLISHED', 'EFFECTIVE')
              AND EXISTS (SELECT 1 FROM iam.cfg_role_function_assignments a JOIN iam.cfg_role_function_assignments b ON b.tenant_id = a.tenant_id AND b.role_code = a.role_code
                          WHERE a.tenant_id = r.tenant_id AND a.function_code = r.function_a AND b.function_code = r.function_b
                            AND a.record_status NOT IN ('WITHDRAWN', 'RETIRED') AND b.record_status NOT IN ('WITHDRAWN', 'RETIRED'))
            """)).ShouldBe(0L);
        // OQ-197: the seed's rules are the platform baseline, and no seeded user holds both sides of one through all their roles, so nobody is refused a
        // release or verify side for segregation of duties.
        OftzaSeed.SegregationOfDuties.ShouldBe(Insys.Identity.Domain.Users.SegregationOfDutiesBaseline.Rules.Select(r => (r.Code, r.FunctionA, r.FunctionB)).ToList());
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(DISTINCT u.username || ':' || r.function_b, ',') FROM iam.user_account u
            CROSS JOIN unnest(@a::text[], @b::text[]) AS r(function_a, function_b)
            WHERE u.tenant_id = @t
              AND EXISTS (SELECT 1 FROM iam.user_role_assignment x JOIN iam.cfg_role_function_assignments g ON g.tenant_id = x.tenant_id AND g.role_code = x.role_code
                          WHERE x.tenant_id = u.tenant_id AND x.user_id = u.id AND x.status = 'ACTIVE' AND g.function_code = r.function_a
                            AND g.record_status NOT IN ('WITHDRAWN', 'RETIRED'))
              AND EXISTS (SELECT 1 FROM iam.user_role_assignment x JOIN iam.cfg_role_function_assignments g ON g.tenant_id = x.tenant_id AND g.role_code = x.role_code
                          WHERE x.tenant_id = u.tenant_id AND x.user_id = u.id AND x.status = 'ACTIVE' AND g.function_code = r.function_b
                            AND g.record_status NOT IN ('WITHDRAWN', 'RETIRED'))
            """, ("t", seed.TenantId), ("a", OftzaSeed.SegregationOfDuties.Select(r => r.FunctionA).ToArray()),
            ("b", OftzaSeed.SegregationOfDuties.Select(r => r.FunctionB).ToArray()))).ShouldBeNull("no seeded user holds both sides of a baseline rule");

        // BR-146: the four Life accounts left in arrears show at once, in both buckets (B1, 1 to 30 days; B2, 31 and over), whatever the business date.
        (await Count("SELECT count(DISTINCT bucket_code) FROM billing.arrears_case WHERE tenant_id = @t AND bucket_code IN ('B1', 'B2')")).ShouldBe(2L);
        var inArrears = await host.StrictClientFor(seed.TenantId, "oftza-finance-officer", "insys-web").GetAsync("/api/v1/billing/accounts?status=InArrears&limit=100");
        var arrearsBody = await inArrears.Content.ReadAsStringAsync();
        inArrears.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, arrearsBody);
        System.Text.Json.JsonDocument.Parse(arrearsBody).RootElement.GetProperty("items").GetArrayLength().ShouldBeGreaterThanOrEqualTo(4, arrearsBody);

        // BR-141: a product manager approves another product manager's rating change; a reinsurance officer can't approve it; and nobody approves their own.
        const string Rounding = "/api/v1/rating/static/rounding-and-currency-precision-rules";
        var product01 = host.StrictClientFor(seed.TenantId, "product01");
        var drafted = await product01.Send(HttpMethod.Post, Rounding, new { code = "ZAR-BR141", ruleCode = "ZAR-BR141", currency = "ZAR", step = 0.01m, method = "HALF_UP", stage = "FINAL_PREMIUM", changeReason = "BR-141 test" }, idempotent: true);
        drafted.StatusCode.ShouldBe(System.Net.HttpStatusCode.Created, await drafted.Content.ReadAsStringAsync());
        (await product01.Send(HttpMethod.Post, $"{Rounding}/ZAR-BR141/versions/1/submit", ifMatch: drafted.ETag())).StatusCode.ShouldBe(System.Net.HttpStatusCode.OK);
        await host.DrainOutbox();
        var own = await product01.Send(HttpMethod.Post, $"{Rounding}/ZAR-BR141/versions/1/approve");
        own.StatusCode.ShouldBe(System.Net.HttpStatusCode.Forbidden);
        (await own.Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await host.StrictClientFor(seed.TenantId, "reins02").Send(HttpMethod.Post, $"{Rounding}/ZAR-BR141/versions/1/approve")).StatusCode.ShouldBe(System.Net.HttpStatusCode.Forbidden, "rating isn't the reinsurance officer's area");
        var approvedByPeer = await host.StrictClientFor(seed.TenantId, "product02").Send(HttpMethod.Post, $"{Rounding}/ZAR-BR141/versions/1/approve");
        approvedByPeer.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, await approvedByPeer.Content.ReadAsStringAsync());

        // BR-141 for the other module roles (Ade, 14 November), shown for the distribution administrator: its own area's table, a second of the role approves.
        const string Hierarchy = "/api/v1/distribution/static/distribution-hierarchy";
        var dist01 = host.StrictClientFor(seed.TenantId, "dist01");
        var node = await dist01.Send(HttpMethod.Post, Hierarchy, new { code = "OFT-BR141", nodeCode = "OFT-BR141", overridingCommission = false, changeReason = "BR-141 test" }, idempotent: true);
        node.StatusCode.ShouldBe(System.Net.HttpStatusCode.Created, await node.Content.ReadAsStringAsync());
        (await dist01.Send(HttpMethod.Post, $"{Hierarchy}/OFT-BR141/versions/1/submit", ifMatch: node.ETag())).StatusCode.ShouldBe(System.Net.HttpStatusCode.OK);
        await host.DrainOutbox();
        (await (await dist01.Send(HttpMethod.Post, $"{Hierarchy}/OFT-BR141/versions/1/approve")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await host.StrictClientFor(seed.TenantId, "product02").Send(HttpMethod.Post, $"{Hierarchy}/OFT-BR141/versions/1/approve")).StatusCode.ShouldBe(System.Net.HttpStatusCode.Forbidden, "distribution isn't the product manager's area");
        var byDist02 = await host.StrictClientFor(seed.TenantId, "dist02").Send(HttpMethod.Post, $"{Hierarchy}/OFT-BR141/versions/1/approve");
        byDist02.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, await byDist02.Content.ReadAsStringAsync());

        // Role templates A and B (signed 3 November 2026): underwriters rate, evaluate and acknowledge themselves, audited; the line configuration managers change Health configuration, one making and the other approving.
        string By(string column, string username) => $"{column} IN (SELECT x FROM iam.user_account u, LATERAL (VALUES (u.username), (u.external_subject), (u.id::text)) v(x) WHERE u.tenant_id = @t AND u.username = '{username}' AND x IS NOT NULL)";
        (await Count($"SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND operation = 'EvaluateRuleSet' AND {By("actor_id", "oftza-life-underwriter")}")).ShouldBeGreaterThan(0L, "the Life underwriter evaluates the rules, audited");
        (await Count($"SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND operation = 'CalculatePremium' AND {By("actor_id", "oftza-general-underwriter")}")).ShouldBeGreaterThan(0L, "the General underwriter rates the quote, audited");
        (await Count($"SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND operation IN ('EvaluateRuleSet', 'CalculatePremium') AND {By("actor_id", "oftza-product-manager")}")).ShouldBe(0L, "the product manager no longer rates the business");
        (await Count($"SELECT count(*) FROM channel.disclosure_acknowledgement WHERE tenant_id = @t AND {By("recorded_by", "oftza-integration-administrator")}")).ShouldBe(0L, "nor does the integration administrator record acknowledgements");
        (await Count($"SELECT count(*) FROM channel.disclosure_acknowledgement WHERE tenant_id = @t AND {By("recorded_by", "oftza-health-membership-administrato")}")).ShouldBeGreaterThan(0L, "the membership administrator records them at enrolment");
        (await Count($"SELECT count(*) FROM health.cfg_contribution_rules WHERE tenant_id = @t AND code = 'CR-OFT' AND record_status = 'PUBLISHED' AND {By("created_by", OftzaSeed.LineConfigurationMaker)} AND {By("approved_by", OftzaSeed.LineConfigurationChecker)}"))
            .ShouldBe(1L, "a live tenant's own line configuration managers change its configuration under maker-checker");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM party.bank_account WHERE tenant_id = @t AND status = 'ACTIVE'", ("t", seed.TenantId))).ShouldBeGreaterThanOrEqualTo(5L, "each provider, broker and payee, verified by a second person");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM commission.mst_intermediary_register WHERE tenant_id = @t AND record_status = 'ACTIVE'", ("t", seed.TenantId))).ShouldBe(2L);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM health.mst_provider_register WHERE tenant_id = @t AND record_status = 'ACTIVE' AND party_id IS NOT NULL", ("t", seed.TenantId))).ShouldBe(3L);
        foreach (var loader in new[] { OftzaSeed.LoaderMaker, OftzaSeed.LoaderChecker })
        {
            (await fixture.Database.ScalarAsOwner<string>("SELECT status FROM iam.user_account WHERE tenant_id = @t AND username = @u", ("t", seed.TenantId), ("u", loader))).ShouldBe("DISABLED", "it ends disabled");
            (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM iam.user_role_assignment r JOIN iam.user_account u ON u.tenant_id = r.tenant_id AND u.id = r.user_id WHERE r.tenant_id = @t AND u.username = @u AND r.status = 'ACTIVE'", ("t", seed.TenantId), ("u", loader))).ShouldBe(0L, "with its roles revoked");
        }

        // The administrators hold exactly TENANT_ADMIN's template.
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM iam.user_role_assignment r JOIN iam.user_account u ON u.tenant_id = r.tenant_id AND u.id = r.user_id WHERE r.tenant_id = @t AND u.username LIKE 'oftza-admin-%' AND r.role_code <> 'TENANT_ADMIN'", ("t", seed.TenantId))).ShouldBe(0L);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM iam.user_role_assignment WHERE tenant_id = @t AND status = 'PENDING_APPROVAL'", ("t", seed.TenantId))).ShouldBe(0L, "no assignment is left waiting, or bypassed");

        // The AI-2 evaluation set (batch 7.3) is drawn from this tenant: its products' premiums and the catalogue's worded refusals.
        await AssistEvaluationSet.Check(await fixture.Host(), seed.TenantId, "product01");

        var again = await Run();
        again.Seed.TenantId.ShouldBe(seed.TenantId);
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM iam.user_account WHERE tenant_id = @t", ("t", seed.TenantId))).ShouldBe(users);
    }

    [Fact]
    public void AnIdNumber_HasAValidChecksum_AnImpossibleDate_AndACitizenshipDigitNotInUse()
    {
        SampleParties.People.Select(p => p.IdNumber).Distinct().Count().ShouldBe(SampleParties.People.Count);
        foreach (var person in SampleParties.People)
        {
            person.IdNumber.Length.ShouldBe(13);
            person.IdNumber[2..6].ShouldBe("0230", "30 February doesn't exist");
            person.IdNumber[10].ShouldBe('9', "0 and 1 are the digits in use");
            SampleParties.LuhnDigit(person.IdNumber[..12]).ShouldBe(person.IdNumber[12]);
            person.Mobile.ShouldStartWith("+270", customMessage: "not a diallable number");
            person.Email.ShouldEndWith("@example.test");
            person.Surname.ShouldContain("Sample");
        }

        SampleParties.LuhnDigit("800101500908").ShouldBe('7', "a known valid example: 8001015009087");
    }

    /// <summary>
    /// The Preview's french-oftza (French plan step 5; Ade, 2 December 2026): for a tenant seeded in English, Afrikaans, isiZulu and isiXhosa and
    /// before its report names had French, it adds French to the register, makes the locale defaults English and French only (English the
    /// default) by the two administrators, and gives every report name its French by two compliance officers; a second run changes nothing; it
    /// refuses another environment and the same user as maker and checker.
    /// </summary>
    [Fact]
    public async Task FrenchOftza_MakesTheTenantEnglishAndFrench_ThroughMakerAndChecker_AndOnlyOnThePreview()
    {
        var (seed, _) = await Run();
        // As the Preview's OFTZA is: seeded before the report names had French (the guard on approved versions off for this one statement only).
        await fixture.Database.ExecuteAsOwner($"""
            DO $$ BEGIN
              SET LOCAL session_replication_role = replica;
              UPDATE reporting.cfg_report_catalogue_and_access_rules SET labels = labels - 'fr' WHERE tenant_id = '{seed.TenantId}';
            END $$
            """);
        async Task<string?> Locale() => await fixture.Database.ScalarAsOwner<string>("""
            SELECT array_to_string(languages, ',') || ' default ' || default_language FROM tenant.cfg_locale_defaults
             WHERE tenant_id = @t AND record_status IN ('APPROVED', 'ACTIVE', 'PUBLISHED', 'EFFECTIVE') ORDER BY version DESC LIMIT 1
            """, ("t", seed.TenantId));   // the newest approved version: a freshly seeded tenant's starts today, so the change starts tomorrow
        (await Locale()).ShouldBe("en,af,zu,xh default en");

        Task<long> Approvals(string type, string maker, string checker) => fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM workflow.approval a
            JOIN iam.user_account m ON m.tenant_id = a.tenant_id AND m.id = a.maker_id AND m.username = @m
            JOIN iam.user_account c ON c.tenant_id = a.tenant_id AND c.id = a.checker_id AND c.username = @c
            WHERE a.tenant_id = @t AND a.approval_type = @type AND a.status = 'APPROVED'
            """, ("t", seed.TenantId), ("type", type), ("m", maker), ("c", checker));
        Task<long> AdminApprovals() => Approvals("STATIC_DATA_T1", OftzaSeed.FirstAdministrator, OftzaSeed.SecondAdministrator);
        Task<long> ComplianceApprovals() => Approvals("STATIC_DATA_T2", "compl01", "compl02");
        var (adminApprovals, complianceApprovals) = (await AdminApprovals(), await ComplianceApprovals());

        var refused = new StringWriter();
        (await seed.FrenchOftza("Production", "compl01", "compl02", TextWriter.Null, refused)).ShouldBe(OftzaSeed.AccessRefused);
        refused.ToString().ShouldContain("not Preview");
        (await seed.FrenchOftza(OftzaSeed.PreviewEnvironment, "compl01", "compl01", TextWriter.Null, TextWriter.Null)).ShouldBe(OftzaSeed.AccessRefused);
        (await Locale()).ShouldBe("en,af,zu,xh default en", "a refusal changes nothing");

        var output = new StringWriter();
        var error = new StringWriter();
        (await seed.FrenchOftza(OftzaSeed.PreviewEnvironment, "compl01", "compl02", output, error)).ShouldBe(OftzaSeed.AccessDone, error.ToString() + output);
        output.ToString().ShouldContain($"report names to give French {OftzaSeed.ReportCatalogue.Count} of {OftzaSeed.ReportCatalogue.Count}");
        output.ToString().ShouldContain("every report name has its French");
        (await Locale()).ShouldBe("en,fr default en");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM refdata.ref_languages WHERE tenant_id IS NULL AND code = 'fr'")).ShouldBeGreaterThan(0L);
        (await fixture.Database.ScalarAsOwner<string>("""
            SELECT labels ->> 'fr' FROM reporting.cfg_report_catalogue_and_access_rules
             WHERE tenant_id = @t AND code = 'RENEWALS' AND record_status IN ('APPROVED', 'ACTIVE', 'PUBLISHED', 'EFFECTIVE') ORDER BY version DESC LIMIT 1
            """, ("t", seed.TenantId))).ShouldBe("Renouvellements et fidélisation");
        (await AdminApprovals() - adminApprovals).ShouldBe(1L, "the locale defaults, drafted and approved by the two administrators");
        (await ComplianceApprovals() - complianceApprovals).ShouldBe(OftzaSeed.ReportCatalogue.Count, "each report name, approved by a second compliance officer");

        var again = new StringWriter();
        (await seed.FrenchOftza(OftzaSeed.PreviewEnvironment, "compl01", "compl02", again, TextWriter.Null)).ShouldBe(OftzaSeed.AccessDone);
        again.ToString().ShouldContain("nothing to change; nothing was changed.");
    }

    /// <summary>
    /// The Preview's reports-access (Ade, 29 November 2026; OQ-206 (a)): for a tenant seeded before the report catalogue and the templates' report functions,
    /// it adds only what's missing, through the API with a maker and a different checker; a second run adds nothing; it refuses another environment and the
    /// same user as maker and checker; afterwards each of the four roles' accounts sees Reports in its menu and exactly its catalogue's reports.
    /// </summary>
    [Fact]
    public async Task ReportsAccess_AddsOnlyWhatTheTenantLacks_ThroughMakerAndChecker_AndOnlyOnThePreview_OQ206()
    {
        var (seed, _) = await Run();
        string[] removedFunctions = ["OPERATIONS_ANALYST:REPORTS", "OPERATIONS_ANALYST:REPORTS_RUN", "OPERATIONS_ANALYST:REPORTS_EXPORT", "AUDITOR:REPORTS"];
        string[] removedReports = ["LIFE_POLICIES", "BROKER_COMMISSION"];
        // Two of the approval authority rows new since the Preview's OFTZA was seeded, with the seed's values, to compare after.
        string[] removedAuthority = ["AUTH-PAYOUT_RETRY-FINANCE_MANAGER", "AUTH-PARTY_MATCH_RESOLUTION-DATA_PROTECTION_OFFICER"];
        const string authorityValues = """
            SELECT string_agg(code || ' ' || role_code || ' ' || transaction_type || ' ' || limit_value || ' ' || coalesce(currency, '-') || ' ' || delegation_allowed, '; ' ORDER BY code)
            FROM workflow.cfg_delegation_and_approval_authority WHERE tenant_id = @t AND code = ANY (@c) AND record_status IN ('PUBLISHED', 'EFFECTIVE')
            """;
        var seeded = await fixture.Database.ScalarAsOwner<string>(authorityValues, ("t", seed.TenantId), ("c", removedAuthority));
        seeded.ShouldNotBeNull("the seed makes both rows");
        // A tenant seeded before them: these rows never existed (the guard on approved versions is off for this one statement only).
        await fixture.Database.ExecuteAsOwner("""
            DO $$ BEGIN
              SET LOCAL session_replication_role = replica;
              DELETE FROM iam.cfg_role_function_assignments WHERE tenant_id = current_setting('insys.test_tenant')::uuid AND code = ANY (string_to_array(current_setting('insys.test_functions'), ','));
              DELETE FROM reporting.cfg_report_catalogue_and_access_rules WHERE tenant_id = current_setting('insys.test_tenant')::uuid AND code = ANY (string_to_array(current_setting('insys.test_reports'), ','));
              DELETE FROM workflow.cfg_delegation_and_approval_authority WHERE tenant_id = current_setting('insys.test_tenant')::uuid AND code = ANY (string_to_array(current_setting('insys.test_authority'), ','));
            END $$
            """.Replace("current_setting('insys.test_tenant')", $"'{seed.TenantId}'").Replace("current_setting('insys.test_functions')", $"'{string.Join(',', removedFunctions)}'")
            .Replace("current_setting('insys.test_reports')", $"'{string.Join(',', removedReports)}'")
            .Replace("current_setting('insys.test_authority')", $"'{string.Join(',', removedAuthority)}'"));
        var platform = new Persona((await fixture.Host()).StrictClientFor(DatabaseFixture.Operator, "seed-platform-1"));
        async Task<long> InForce(string table, string[] codes) => await fixture.Database.ScalarAsOwner<long>(
            $"SELECT count(*) FROM {table} WHERE tenant_id = @t AND code = ANY (@c) AND record_status IN ('APPROVED', 'ACTIVE', 'PUBLISHED', 'EFFECTIVE')", ("t", seed.TenantId), ("c", codes));
        (await InForce("iam.cfg_role_function_assignments", removedFunctions)).ShouldBe(0L);
        Task<long> ComplianceApprovalCount() => fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM workflow.approval a
            JOIN iam.user_account m ON m.tenant_id = a.tenant_id AND m.id = a.maker_id AND m.username = 'compl01'
            JOIN iam.user_account c ON c.tenant_id = a.tenant_id AND c.id = a.checker_id AND c.username = 'compl02'
            WHERE a.tenant_id = @t AND a.approval_type = 'STATIC_DATA_T2'
            """, ("t", seed.TenantId));

        // roles-diff (read only): exactly the removed functions are what the roles lack against their templates now; nothing beyond them anywhere,
        // so its rules are the seed's own (a freshly seeded role is its template).
        var before = (await seed.RoleDifferences())!;
        before.Where(d => d.Missing.Count > 0).Select(d => $"{d.Role}: {string.Join(", ", d.Missing)}").ToList()
            .ShouldBe(["AUDITOR: REPORTS", "OPERATIONS_ANALYST: REPORTS, REPORTS_EXPORT, REPORTS_RUN"]);
        before.Where(d => d.Extra.Count > 0).Select(d => $"{d.Role}: {string.Join(", ", d.Extra)}").ShouldBeEmpty();
        before.Select(d => d.Role).ShouldContain("DATA_PROTECTION_OFFICER");
        before.Select(d => d.Role).ShouldContain("TENANT_ADMIN");

        var refused = new StringWriter();
        (await seed.ReportsAccess("Production", "compl01", "compl02", TextWriter.Null, refused)).ShouldBe(OftzaSeed.AccessRefused);
        refused.ToString().ShouldContain("not Preview");
        (await seed.ReportsAccess(OftzaSeed.PreviewEnvironment, "compl01", "compl01", TextWriter.Null, TextWriter.Null)).ShouldBe(OftzaSeed.AccessRefused, "maker and checker are different users");
        (await InForce("iam.cfg_role_function_assignments", removedFunctions)).ShouldBe(0L, "a refusal changes nothing");

        // Counted from here: the fixture's tenant is shared, and other tests (french-oftza) add their own compliance approvals to it.
        var complianceBefore = await ComplianceApprovalCount();
        var output = new StringWriter();
        var error = new StringWriter();
        (await seed.ReportsAccess(OftzaSeed.PreviewEnvironment, "compl01", "compl02", output, error)).ShouldBe(OftzaSeed.AccessDone, error.ToString());
        output.ToString().ShouldContain("role functions to add 4 (AUDITOR:REPORTS, OPERATIONS_ANALYST:REPORTS, OPERATIONS_ANALYST:REPORTS_EXPORT, OPERATIONS_ANALYST:REPORTS_RUN)");
        output.ToString().ShouldContain("catalogue rows to add 2 (LIFE_POLICIES, BROKER_COMMISSION)");
        output.ToString().ShouldContain("approval authority to add 2 (PAYOUT_RETRY:FINANCE_MANAGER, PARTY_MATCH_RESOLUTION:DATA_PROTECTION_OFFICER)");
        (await fixture.Database.ScalarAsOwner<string>(authorityValues, ("t", seed.TenantId), ("c", removedAuthority))).ShouldBe(seeded, "the same codes and values as the seed's");
        (await Approvals("STATIC_DATA_T1", OftzaSeed.FirstAdministrator, OftzaSeed.SecondAdministrator)).ShouldBeGreaterThanOrEqualTo(3L, "the role functions' import and the two authority rows");
        var check = new StringWriter();
        await UpgradeCheck.RunAndReport(platform, DatabaseFixture.Operator, check, TextWriter.Null);
        // OFTZA's own line: the fixture's other tenants (TENA, TENB) have no approval authority of their own and are listed whatever this does.
        check.ToString().ShouldContain($"{OftzaSeed.TenantCode} Active: none", Case.Sensitive, check.ToString());
        (await InForce("iam.cfg_role_function_assignments", removedFunctions)).ShouldBe(4L);
        (await InForce("reporting.cfg_report_catalogue_and_access_rules", removedReports)).ShouldBe(2L);
        // Maker-checker (SRS-002): the catalogue rows drafted by compl01 and approved by compl02, the role functions by the two administrators.
        async Task<long> Approvals(string type, string maker, string checker) => await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM workflow.approval a
            JOIN iam.user_account m ON m.tenant_id = a.tenant_id AND m.id = a.maker_id AND m.username = @maker
            JOIN iam.user_account c ON c.tenant_id = a.tenant_id AND c.id = a.checker_id AND c.username = @checker
            WHERE a.tenant_id = @t AND a.approval_type = @type
            """, ("t", seed.TenantId), ("type", type), ("maker", maker), ("checker", checker));
        (await Approvals("STATIC_DATA_T2", "compl01", "compl02")).ShouldBe(complianceBefore + 2, "each catalogue row approved by a second compliance officer");
        (await Approvals("STATIC_DATA_T1", OftzaSeed.FirstAdministrator, OftzaSeed.SecondAdministrator)).ShouldBeGreaterThanOrEqualTo(1L, "the role functions' import approved by the second administrator");

        (await seed.RoleDifferences())!.Where(d => d.Missing.Count > 0 || d.Extra.Count > 0).Select(d => d.Role).ShouldBeEmpty("every role is its template again");

        var again = new StringWriter();
        (await seed.ReportsAccess(OftzaSeed.PreviewEnvironment, "compl01", "compl02", again, TextWriter.Null)).ShouldBe(OftzaSeed.AccessDone);
        again.ToString().ShouldContain("nothing to add; nothing was changed.");

        static int Listed(string role) => OftzaSeed.ReportCatalogue.Count(r => r.Roles.Contains(role));
        var menu = new StringWriter();
        (await seed.ReportsMenu(OftzaSeed.ReportMenuUsers, menu, TextWriter.Null)).ShouldBe(OftzaSeed.AccessDone, menu.ToString());
        menu.ToString().ShouldContain($"reports-menu: OPERATIONS_ANALYST: PASS: Reports in the menu yes; reports listed {Listed("OPERATIONS_ANALYST")} of {Listed("OPERATIONS_ANALYST")}");
        menu.ToString().ShouldContain($"reports-menu: FINANCE_MANAGER: PASS: Reports in the menu yes; reports listed {Listed("FINANCE_MANAGER")} of {Listed("FINANCE_MANAGER")}");
        menu.ToString().ShouldContain($"reports-menu: COMPLIANCE_OFFICER: PASS: Reports in the menu yes; reports listed {Listed("COMPLIANCE_OFFICER")} of {Listed("COMPLIANCE_OFFICER")}");
        menu.ToString().ShouldContain($"reports-menu: AUDITOR: PASS: Reports in the menu yes; reports listed {Listed("AUDITOR")} of {Listed("AUDITOR")}");

        // The demo roles (Ade, 30 November 2026): the demo accounts see Reports. Roles made before the report functions lack them, and catalogue rows
        // made before lack the demo roles: reports-access adds the functions in the administrators' import and widens each row by a new version from
        // today, drafted by one compliance officer and approved by another, the rest of the row unchanged.
        string[] removedDemo = ["DEMO_CHECKER:REPORTS", "DEMO_MAKER:REPORTS_EXPORT"];
        string[] narrowed = ["RENEWALS", "TRIAL_BALANCE"];
        (await InForce("iam.cfg_role_function_assignments", removedDemo)).ShouldBe(2L, "the seed's demo roles take the report functions from the templates");
        await fixture.Database.ExecuteAsOwner($"""
            DO $$ BEGIN
              SET LOCAL session_replication_role = replica;
              DELETE FROM iam.cfg_role_function_assignments WHERE tenant_id = '{seed.TenantId}' AND code IN ('{string.Join("', '", removedDemo)}');
              UPDATE reporting.cfg_report_catalogue_and_access_rules SET roles = array_remove(array_remove(roles, 'DEMO_MAKER'), 'DEMO_CHECKER'), effective_from = '2026-01-01'
              WHERE tenant_id = '{seed.TenantId}' AND code IN ('{string.Join("', '", narrowed)}') AND record_status IN ('PUBLISHED', 'EFFECTIVE');
            END $$
            """);
        var t2Before = await Approvals("STATIC_DATA_T2", "compl01", "compl02");
        var demo = new StringWriter();
        var demoError = new StringWriter();
        (await seed.ReportsAccess(OftzaSeed.PreviewEnvironment, "compl01", "compl02", demo, demoError)).ShouldBe(OftzaSeed.AccessDone, demoError + " " + demo);
        demo.ToString().ShouldContain("role functions to add 2 (DEMO_CHECKER:REPORTS, DEMO_MAKER:REPORTS_EXPORT); catalogue rows to add 0;");
        demo.ToString().ShouldContain("catalogue rows to widen to the demo roles 2 (RENEWALS, TRIAL_BALANCE)");
        (await InForce("iam.cfg_role_function_assignments", removedDemo)).ShouldBe(2L);
        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM reporting.cfg_report_catalogue_and_access_rules WHERE tenant_id = @t AND code = ANY (@c) AND record_status IN ('PUBLISHED', 'EFFECTIVE')
              AND effective_to IS NULL AND version = 2 AND roles @> ARRAY['DEMO_MAKER', 'DEMO_CHECKER']::text[] AND roles @> ARRAY['FINANCE_MANAGER', 'AUDITOR']::text[]
            """, ("t", seed.TenantId), ("c", narrowed))).ShouldBe(2L, "each widened by its next version, the other roles kept");
        (await Approvals("STATIC_DATA_T2", "compl01", "compl02")).ShouldBe(t2Before + 2, "each widened row approved by a second compliance officer");
        demo.ToString().ShouldContain("reports-access: DEMO_MAKER: accounts holding it 1 (");
        demo.ToString().ShouldContain("demouser01 (");
        demo.ToString().ShouldContain("reports-access: DEMO_CHECKER: accounts holding it 1 (");
        demo.ToString().ShouldContain("demouser02 (");
        var demoMenu = new StringWriter();
        (await seed.ReportsMenu(OftzaSeed.DemoMenuUsers, demoMenu, TextWriter.Null)).ShouldBe(OftzaSeed.AccessDone, demoMenu.ToString());
        demoMenu.ToString().ShouldContain($"reports-menu: DEMO_MAKER: PASS: Reports in the menu yes; reports listed {Listed("DEMO_MAKER")} of {Listed("DEMO_MAKER")}");
        demoMenu.ToString().ShouldContain($"reports-menu: DEMO_CHECKER: PASS: Reports in the menu yes; reports listed {Listed("DEMO_CHECKER")} of {Listed("DEMO_CHECKER")}");
        Listed("DEMO_MAKER").ShouldBe(OftzaSeed.ReportCatalogue.Count, "every report, the fraud cases too (OQ-211)");
        var demoAgain = new StringWriter();
        (await seed.ReportsAccess(OftzaSeed.PreviewEnvironment, "compl01", "compl02", demoAgain, TextWriter.Null)).ShouldBe(OftzaSeed.AccessDone);
        demoAgain.ToString().ShouldContain("nothing to add; nothing was changed.");

        // roles-sync (Ade, 29 November 2026): a role missing template functions, as the Preview's OFTZA was, gets them back in one import by the two
        // administrators: the party match decision (PARTY_MATCH_RESOLUTION's checker) and a workflow function. Only the approved count is added.
        string[] removedRoleFunctions = ["DATA_PROTECTION_OFFICER:PARTY_DECIDE_MATCH", "FINANCE_MANAGER:WORKFLOW_MY_TASKS"];
        await fixture.Database.ExecuteAsOwner($"""
            DO $$ BEGIN
              SET LOCAL session_replication_role = replica;
              DELETE FROM iam.cfg_role_function_assignments WHERE tenant_id = '{seed.TenantId}' AND code IN ('{string.Join("', '", removedRoleFunctions)}');
            END $$
            """);
        (await InForce("iam.cfg_role_function_assignments", removedRoleFunctions)).ShouldBe(0L);
        (await seed.RoleDifferences())!.Where(d => d.Missing.Count > 0).Select(d => $"{d.Role}: {string.Join(", ", d.Missing)}").ToList()
            .ShouldBe(["DATA_PROTECTION_OFFICER: PARTY_DECIDE_MATCH", "FINANCE_MANAGER: WORKFLOW_MY_TASKS"]);
        (await seed.RolesSync("Production", 2, TextWriter.Null, TextWriter.Null)).ShouldBe(OftzaSeed.AccessRefused);
        var stale = new StringWriter();
        (await seed.RolesSync(OftzaSeed.PreviewEnvironment, 3, TextWriter.Null, stale)).ShouldBe(OftzaSeed.AccessRefused, "only the approved count is added");
        stale.ToString().ShouldContain("not the 3 approved");
        (await InForce("iam.cfg_role_function_assignments", removedRoleFunctions)).ShouldBe(0L, "a refusal changes nothing");
        var synced = new StringWriter();
        var syncError = new StringWriter();
        (await seed.RolesSync(OftzaSeed.PreviewEnvironment, 2, synced, syncError)).ShouldBe(OftzaSeed.AccessDone, syncError.ToString());
        synced.ToString().ShouldContain($"functions added 2, drafted by {OftzaSeed.FirstAdministrator}, approved by {OftzaSeed.SecondAdministrator}");
        (await InForce("iam.cfg_role_function_assignments", removedRoleFunctions)).ShouldBe(2L);
        (await seed.RoleDifferences())!.Where(d => d.Missing.Count > 0).Select(d => d.Role).ShouldBeEmpty();
        var afterSync = new StringWriter();
        await UpgradeCheck.RunAndReport(platform, DatabaseFixture.Operator, afterSync, TextWriter.Null);
        afterSync.ToString().ShouldContain($"{OftzaSeed.TenantCode} Active: none", Case.Sensitive, afterSync.ToString());
        (await seed.RolesSync(OftzaSeed.PreviewEnvironment, 2, synced, TextWriter.Null)).ShouldBe(OftzaSeed.AccessDone);
        synced.ToString().ShouldContain("nothing to add; nothing was changed.");

        // roles-prune (Ade, 29 November 2026, DE-058): two data-subject request functions a role holds beyond its template since before today, as seven
        // of the Preview's OFTZA roles have since 24 November, are ended by an approved new version running to the next business day; nothing else changes.
        string[] heldBeyond = ["CLAIMS_HANDLER:PARTY_DATA_SUBJECT_REQUESTS", "LIFE_UNDERWRITER:PARTY_EXPORT_DATA_SUBJECT_REQUEST"];
        foreach (var code in heldBeyond)
        {
            var (role, function) = (code[..code.IndexOf(':')], code[(code.IndexOf(':') + 1)..]);
            // A time-ordered id from before the run, as the API gives every version it makes (StaticDataService): the approval closes this version and
            // approves the next in one save, and EF orders the two updates by id, so a random id sorting after the new version's would overlap them.
            var earlier = Guid.CreateVersion7(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            await fixture.Database.ExecuteAsOwner($"""
                DO $$ BEGIN
                  SET LOCAL session_replication_role = replica;
                  INSERT INTO iam.cfg_role_function_assignments
                  SELECT (jsonb_populate_record(NULL::iam.cfg_role_function_assignments, to_jsonb(r) || jsonb_build_object('id', '{earlier}', 'code', '{code}', 'role_code', '{role}', 'function_code', '{function}', 'effective_from', '2026-01-01', 'version', 1))).*
                  FROM iam.cfg_role_function_assignments r WHERE r.tenant_id = '{seed.TenantId}' AND r.code = 'DATA_PROTECTION_OFFICER:{function}' AND r.record_status IN ('PUBLISHED', 'EFFECTIVE') LIMIT 1;
                END $$
                """);
        }

        (await InForce("iam.cfg_role_function_assignments", heldBeyond)).ShouldBe(2L);
        (await seed.RolesPrune("Production", 2, TextWriter.Null, TextWriter.Null)).ShouldBe(OftzaSeed.AccessRefused);
        (await seed.RolesPrune(OftzaSeed.PreviewEnvironment, 56, TextWriter.Null, TextWriter.Null)).ShouldBe(OftzaSeed.AccessRefused, "only the approved count is ended");
        var pruned = new StringWriter();
        var pruneError = new StringWriter();
        (await seed.RolesPrune(OftzaSeed.PreviewEnvironment, 2, pruned, pruneError)).ShouldBe(OftzaSeed.AccessDone, pruneError.ToString());
        pruned.ToString().ShouldContain("data-subject request functions to end 2 (approved: 2) (CLAIMS_HANDLER:PARTY_DATA_SUBJECT_REQUESTS, LIFE_UNDERWRITER:PARTY_EXPORT_DATA_SUBJECT_REQUEST)");
        pruned.ToString().ShouldContain($"rows ended 2, drafted by {OftzaSeed.FirstAdministrator}, approved by {OftzaSeed.SecondAdministrator}");
        // Each now ends on the next business day: one version in force, from today to tomorrow.
        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM iam.cfg_role_function_assignments WHERE tenant_id = @t AND code = ANY (@c) AND record_status IN ('PUBLISHED', 'EFFECTIVE')
              AND effective_to = effective_from + 1 AND effective_from <= current_date + 1
            """, ("t", seed.TenantId), ("c", heldBeyond))).ShouldBe(2L);
        (await Approvals("STATIC_DATA_T1", OftzaSeed.FirstAdministrator, OftzaSeed.SecondAdministrator)).ShouldBeGreaterThanOrEqualTo(6L, "the role functions, the two authority rows, roles-sync and roles-prune's two");
        // The data protection officer keeps all eight.
        (await InForce("iam.cfg_role_function_assignments", [.. OftzaSeed.DataSubjectRequestFunctions.Select(f => $"DATA_PROTECTION_OFFICER:{f}")])).ShouldBe(8L);
    }
}
