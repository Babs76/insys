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
using Insys.Seed;
using Insys.Testing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Insys.IntegrationTests;

/// <summary>
/// French plan step 5 on a database of its own: the versions it makes would otherwise be on the tenant the other seed tests share and count.
/// </summary>
public sealed class OftzaSeedFrenchTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    /// <summary>
    /// The Preview's french-oftza (French plan step 5; Ade, 2 December 2026): for a tenant seeded in English, Afrikaans, isiZulu and isiXhosa and
    /// before its report names had French, it adds French to the register, makes the locale defaults English and French only (English the
    /// default) by the two administrators, and gives every report name its French by two compliance officers; a second run changes nothing; it
    /// refuses another environment and the same user as maker and checker.
    /// </summary>
    [Fact]
    public async Task FrenchOftza_MakesTheTenantEnglishAndFrench_ThroughMakerAndChecker_AndOnlyOnThePreview()
    {
        var (seed, _) = await OftzaSeedTests.Start(fixture, only: null, accounts: true);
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
}
