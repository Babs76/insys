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
using System.Reflection;
using System.Text.RegularExpressions;
using Insys.BuildingBlocks.Api;
using Insys.BuildingBlocks.Api.Functions;
using Insys.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.IntegrationTests;

/// <summary>
/// The function catalogue has one source: the functions the modules declare, with the permissions their operations
/// require as the router builds them (ADR-026). The repeatable seed is generated from them, and the database catalogue
/// matches. To accept a change, run with INSYS_UPDATE_SNAPSHOTS=1.
/// </summary>
public sealed class FunctionCatalogueTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task SeedScript_IsGeneratedFromTheDeclarations_ADR026()
    {
        await fixture.Host();
        var expected = FunctionCatalogueSeed.Generate();
        if (Environment.GetEnvironmentVariable("INSYS_UPDATE_SNAPSHOTS") == "1")
        {
            await File.WriteAllTextAsync(FunctionCatalogueSeed.FilePath, expected);
        }

        File.Exists(FunctionCatalogueSeed.FilePath).ShouldBeTrue("Run the tests once with INSYS_UPDATE_SNAPSHOTS=1 to generate the seed.");
        (await File.ReadAllTextAsync(FunctionCatalogueSeed.FilePath)).ShouldBe(expected,
            "Functions in code changed. Run with INSYS_UPDATE_SNAPSHOTS=1 and commit db/migrations/R__function_catalogue.sql.");
    }

    [Fact]
    public async Task DatabaseCatalogue_HasEveryFunction_WithTheSamePermissions_ADR026()
    {
        await fixture.Host();
        var mismatches = new List<string>();
        foreach (var f in FunctionRegistry.All())
        {
            var row = await fixture.Database.ScalarAsOwner<string>("""
                SELECT array_to_string(required_permissions, ',') || '|' || allowed_while_onboarding FROM iam.ref_function_catalogue
                WHERE tenant_id IS NULL AND function_code = @code AND record_status = 'ACTIVE' AND effective_to IS NULL
                """, ("code", f.Function.Code));
            var expected = $"{string.Join(',', f.Permissions)}|{(f.AllowedWhileOnboarding ? "true" : "false")}";
            if (row != expected)
            {
                mismatches.Add($"{f.Function.Code}: database '{row}', code '{expected}'");
            }
        }

        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public async Task StaticDataFunctions_AreLabelledByTheirCatalogueModule_BR020()
    {
        await fixture.Host();
        var labels = new List<string>();
        foreach (var code in new[] { "SD_BILLING_AND_PREMIUM_RECEIVABLES_VIEW", "SD_BILLING_AND_PREMIUM_RECEIVABLES_MAINTAIN", "SD_INTEGRATION_AND_API_MANAGEMENT_APPROVE" })
        {
            labels.Add((await fixture.Database.ScalarAsOwner<string>("""
                SELECT labels->>'en' FROM iam.ref_function_catalogue
                WHERE tenant_id IS NULL AND code = @code AND record_status = 'ACTIVE' AND effective_to IS NULL
                """, ("code", code)))!);
        }

        labels.ShouldBe(["Billing and premium receivables", "Maintain billing and premium receivables", "Approve integration and API management"]);
    }

    /// <summary>BR-137: every portal screen is labelled for the public in English, French and Portuguese (NFR-022), never made from its code ("Party parties").</summary>
    [Fact]
    public async Task PortalScreens_AreAllLabelledForThePublic_BR137()
    {
        await fixture.Host();
        var screens = await fixture.Database.ScalarAsOwner<string>("""
            SELECT string_agg(code || '=' || coalesce(labels->>'en', '') || '|' || coalesce(labels->>'fr', '') || '|' || coalesce(labels->>'pt', ''), ';' ORDER BY code) FROM iam.ref_function_catalogue
            WHERE tenant_id IS NULL AND code ~ '^(CUSTOMER|BROKER|PROVIDER)_PORTAL_' AND function_kind = 'SCREEN' AND record_status = 'ACTIVE' AND effective_to IS NULL
            """);
        var rows = screens!.Split(';').Select(r => (Code: r[..r.IndexOf('=')], Labels: r[(r.IndexOf('=') + 1)..].Split('|')))
            .Select(r => (r.Code, En: r.Labels[0], Fr: r.Labels[1], Pt: r.Labels[2])).ToList();
        rows.Select(r => r.Code).Order(StringComparer.Ordinal).ShouldBe(FunctionCatalogueSeed.PortalScreens.Keys.Order(StringComparer.Ordinal), "every portal screen has a public label");
        rows.Where(r => r.En != FunctionCatalogueSeed.PortalScreens[r.Code] || r.Fr.Length == 0 || r.Pt.Length == 0).Select(r => r.Code).ShouldBeEmpty("NFR-022: in Portuguese too");
        rows.Single(r => r.Code == "BROKER_PORTAL_PARTY_PARTIES").En.ShouldBe("Your clients");
        rows.Single(r => r.Code == "CUSTOMER_PORTAL_HEALTH_CHRONIC").En.ShouldBe("Your chronic condition registrations");
    }

    [Fact]
    public async Task EveryScreenAndAction_RequiresAPermission_AndEveryActionHasAScreen_ADR026()
    {
        await fixture.Host();
        var functions = FunctionRegistry.All();
        var codes = functions.Select(f => f.Function.Code).ToHashSet(StringComparer.Ordinal);
        // A privileged action a rule checks, rather than an operation, needs no permission (TENANT_SWITCH_OFF_MONEY_JOBS, OQ-098).
        functions.Where(f => f.Function.Kind != FunctionKind.Job && f.Permissions.Count == 0 && !(f.Function.Privileged && f.Function.Endpoints.Count == 0))
            .Select(f => f.Function.Code).ToList().ShouldBe([]);
        functions.Where(f => f.Function.Kind == FunctionKind.Action && (f.Function.Parent is null || !codes.Contains(f.Function.Parent)))
            .Select(f => f.Function.Code).ToList().ShouldBeEmpty();
    }

    /// <summary>BR-148: the premium Explain is an action of the premium calculations screen, so a rating reader granted it is offered it in the menu.</summary>
    [Fact]
    public async Task ThePremiumExplain_IsAnActionOfThePremiumCalculationsScreen_BR148()
    {
        await fixture.Host();
        var explain = FunctionRegistry.All().Single(f => f.Function.Code == "ASSIST_EXPLAIN_PREMIUM").Function;
        explain.Parent.ShouldBe("RATING_CALCULATIONS");
        var screen = FunctionRegistry.All().Single(f => f.Function.Code == "RATING_CALCULATIONS").Function;
        (explain.SubDomain, explain.ProcessArea).ShouldBe((screen.SubDomain, screen.ProcessArea));
    }

    /// <summary>
    /// A permission only reaches a role through a function (ADR-026 §7), so one that is checked and that no function grants can
    /// never be held: its check always refuses. Checked means on an endpoint, named by AlsoChecks, or a constant of a
    /// ...Permissions class that the source uses (a handler's HasPermission, a role lookup, an approval's required permission).
    /// </summary>
    [Fact]
    public async Task EveryPermissionChecked_IsGrantedByAFunction_ADR026()
    {
        var host = await fixture.Host();
        _ = host.CreateClient();
        var granted = FunctionRegistry.All().SelectMany(f => f.Permissions).ToHashSet(StringComparer.Ordinal);
        var ungranted = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var endpoint in host.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true && e.Metadata.GetMetadata<PlatformOperatorEndpointMetadata>() is null))
        {
            foreach (var permission in endpoint.Metadata.OfType<RequiredPermissionMetadata>().Select(m => m.Permission)
                .Where(p => p is not (EndpointSecurityExtensions.SignedInUser or EndpointSecurityExtensions.SignedProviderCallback))
                .Concat(endpoint.Metadata.OfType<AdditionalPermissionMetadata>().Select(m => m.Permission)))
            {
                if (!granted.Contains(permission))
                {
                    ungranted.Add($"{permission} (endpoint {endpoint.RoutePattern.RawText})");
                }
            }
        }

        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "Insys.*.dll"))
        {
            Assembly.LoadFrom(file);
        }

        var source = string.Concat(Directory.EnumerateFiles(Path.Combine(RepositoryPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText));
        var classes = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name?.StartsWith("Insys.", StringComparison.Ordinal) == true)
            .SelectMany(a => a.GetTypes()).Where(t => t is { IsAbstract: true, IsSealed: true } && t.Name.EndsWith("Permissions", StringComparison.Ordinal)).ToList();
        classes.Count.ShouldBeGreaterThan(20, "the ...Permissions classes were not found");
        foreach (var type in classes)
        {
            foreach (var constant in type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f is { IsLiteral: true } && f.FieldType == typeof(string)))
            {
                var permission = (string)constant.GetRawConstantValue()!;
                if (!granted.Contains(permission) && Regex.IsMatch(source, $@"\b{type.Name}\.{constant.Name}\b"))
                {
                    ungranted.Add($"{permission} ({type.Name}.{constant.Name})");
                }
            }
        }

        ungranted.ShouldBeEmpty("no role can ever hold these: declare a function that grants each (FunctionMap.Permission), or remove the check");
    }

    /// <summary>
    /// A route with no function skips the function check (tenant status, enablement, feature, grant, ADR-026 §2), and the channel
    /// check looks its rules up by function, so on a channel-scoped command it refuses every caller (BR-117). Every route with a
    /// permission declares a function in the catalogue. Those for any signed-in user and signed provider callbacks have neither.
    /// </summary>
    [Fact]
    public async Task EveryPermissionedRoute_DeclaresAFunctionInTheCatalogue_BR117()
    {
        var host = await fixture.Host();
        _ = host.CreateClient();
        var catalogue = FunctionRegistry.All().Select(f => f.Function.Code).ToHashSet(StringComparer.Ordinal);
        var routes = host.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true
                && e.Metadata.GetMetadata<RequiredPermissionMetadata>()?.Permission is not (null or EndpointSecurityExtensions.SignedInUser or EndpointSecurityExtensions.SignedProviderCallback)
                && e.Metadata.GetMetadata<StaticDataDecisionFunctionMetadata>() is null)
            .ToList();
        routes.Count(e => e.Metadata.GetMetadata<ChannelScopedMetadata>() is not null).ShouldBeGreaterThan(0, "the channel-scoped commands are among them");

        routes.Where(e => e.Metadata.GetMetadata<RequiredFunctionMetadata>() is not { Codes.Length: > 0 }).Select(e => e.DisplayName).ShouldBeEmpty("a route with no function");
        routes.SelectMany(e => e.Metadata.GetMetadata<RequiredFunctionMetadata>()?.Codes ?? []).Where(c => !catalogue.Contains(c)).Distinct().ShouldBeEmpty("a function not in the catalogue");
    }

    /// <summary>
    /// The catalogue holds only functions that exist in the release: every operation a function names is an endpoint of
    /// this build, and every JOB function is one a consumer or daily job runs under. Planned functions are not catalogued.
    /// </summary>
    [Fact]
    public async Task Catalogue_HoldsOnlyFunctionsThatExistInTheRelease_ADR026()
    {
        var factory = await fixture.Host();
        var names = factory.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .Select(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IEndpointNameMetadata>()?.EndpointName).OfType<string>();
        FunctionRegistry.Unmatched(names).ShouldBeEmpty("a function names an operation this build does not have");

        string[] jobs =
        [
            .. Insys.BuildingBlocks.Application.Context.JobFunctions.All.Values,
            Insys.Life.Infrastructure.LifeJobs.Function, Insys.General.Infrastructure.GeneralJobs.Function, Insys.Health.Infrastructure.HealthJobs.Function,
            Insys.Billing.Infrastructure.BillingJobs.Function, Insys.Payments.Infrastructure.PaymentJobs.Function,
            Insys.Integration.Infrastructure.Webhooks.WebhookJobs.Function, Insys.Communications.Infrastructure.NotificationSender.Function,
            Insys.Workflow.Infrastructure.CaseTimelineJobs.Function, Insys.Party.Infrastructure.DueDiligenceJobs.Function,
            Insys.Sales.Infrastructure.SalesCampaignJobs.Function,
        ];
        FunctionRegistry.All().Where(f => f.Function.Kind == FunctionKind.Job).Select(f => f.Function.Code).Order(StringComparer.Ordinal)
            .ShouldBe(jobs.Distinct().Order(StringComparer.Ordinal), "every JOB function is one a consumer or daily job runs under, and every one is catalogued");
    }
}
