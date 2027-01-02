/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Seed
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

namespace Insys.Seed;

/// <summary>
/// Workstream F's sample tenant, OFTZA (docs/plans/workstream-f-oftza-seed.md). All of it invented. It goes through the governed API, a maker and a checker for every static row,
/// and a run again skips what exists by its code. OFTZA is a sample tenant, so it reaches only stubs.
/// </summary>
public sealed partial class OftzaSeed(SeedContext context)
{
    public const string TenantCode = "OFTZA";
    public const string FirstAdministrator = "oftza-admin-1";
    public const string SecondAdministrator = "oftza-admin-2";
    public const string LoaderMaker = "oftza-seed-loader-1";
    public const string LoaderChecker = "oftza-seed-loader-2";
    private const string LoaderRole = "OFTZA_SEED_LOADER";
    public const string LineConfigurationRole = "LINE_CONFIGURATION_MANAGER";
    public const string LineConfigurationMaker = "oftza-line-configuration-manager";
    public const string LineConfigurationChecker = "oftza-line-configuration-checker";

    private const string Reason = "OFTZA sample data (invented)";
    private Persona _maker = null!;
    private Persona _checker = null!;
    private readonly List<string> _templates = [];

    /// <summary>Each role's functions, as Roles() assigned them: a portal channel's rows follow its role's (BR-140).</summary>
    private readonly Dictionary<string, List<string>> _roleFunctions = new(StringComparer.Ordinal);

    /// <summary>Sample legal hold reasons (§18.1), each the compliance officer's; invented, not a regulator's list. Codes are at most 15 characters.</summary>
    public static readonly (string Code, string Label)[] LegalHoldReasons =
    [
        ("LITIGATION", "Pending or expected litigation (sample)"),
        ("REG_INQUIRY", "Regulatory inquiry (sample)"),
        ("INVESTIGATION", "Internal or fraud investigation (sample)"),
        ("DISPUTE", "Complaint or ombud dispute (sample)"),
    ];

    public const string ReportCatalogueRoute = "compliance/static/report-catalogue-and-access-rules";

    /// <summary>
    /// OFTZA's report catalogue (OQ-206 (a), Ade, 29 November 2026): each report wired into the framework and the roles that may run it. Export only
    /// where the report holds no more than the dashboard shows. The operational registers are the analyst's, commission and the ledger finance's;
    /// compliance and audit read all. The Preview's reports-access adds any row of it OFTZA lacks (ReportsAccess.cs).
    /// </summary>
    public static readonly IReadOnlyList<(string Code, string Name, bool Export, string[] Roles)> ReportCatalogue = BuildReportCatalogue();

    private static (string, string, bool, string[])[] BuildReportCatalogue()
    {
        // The two demo roles (OftzaSeedDemo) on every report, the fraud cases too (Ade, 30 November 2026: the demo accounts see Reports; OQ-211,
        // decided 1 December 2026).
        string[] all = ["OPERATIONS_ANALYST", "FINANCE_MANAGER", "COMPLIANCE_OFFICER", "AUDITOR", DemoMaker, DemoChecker],
            finance = ["FINANCE_MANAGER", "COMPLIANCE_OFFICER", "AUDITOR", DemoMaker, DemoChecker],
            operations = ["OPERATIONS_ANALYST", "COMPLIANCE_OFFICER", "AUDITOR", DemoMaker, DemoChecker],
            // OQ-230 item 10 (Ade, 2 January 2027): the sales manager runs the Sales reports beside the operations roles (decision 9; OQ-245 item 4).
            sales = [.. operations, "SALES_MANAGER"];
        return
        [
            ("RENEWALS", "Renewals and retention", true, all), ("CLAIMS_INCURRED", "Claims incurred by month", true, all),
            ("WRITTEN_PREMIUM", "Written premium by month", true, all), ("TRIAL_BALANCE", "Trial balance", true, finance),
            ("LIFE_POLICIES", "Life policy register", true, operations), ("GENERAL_POLICIES", "General policy register", true, operations),
            ("CLAIMS_REGISTER", "Claims register", true, operations), ("ARREARS_AGEING", "Arrears ageing", true, all),
            ("BROKER_COMMISSION", "Commission by broker", true, finance),
            // The Life batch (reports 2, 3, 4 and 12; Ade, 28 November 2026): registers and claims, the analyst's, compliance's and audit's.
            ("LIFE_NEW_BUSINESS", "Life new business pipeline", true, operations), ("LIFE_POLICY_LOANS", "Life policy loans", true, operations),
            ("LIFE_GROUP_SCHEMES", "Group schemes register", true, operations), ("LIFE_CLAIMS", "Life claims by type", true, operations),
            // The General batch (reports 6, 8, 13 and 11's General part): the analyst's, compliance's and audit's.
            ("GENERAL_CONVERSION", "Quote conversion (General)", true, operations), ("GENERAL_ACCUMULATION", "Risk accumulation", true, operations),
            ("GENERAL_ASSESSMENTS", "Outstanding loss assessments (General)", true, operations),
            ("GENERAL_OPEN_CLAIMS", "Open claims ageing (General)", true, operations),
            // Report 17: fraud investigations are compliance's and audit's, not the analyst's, and not exported; the demo roles too (OQ-211).
            ("FRAUD_CASES", "Fraud cases", false, ["COMPLIANCE_OFFICER", "AUDITOR", DemoMaker, DemoChecker]),
            // The Health batch (reports 9, 14, 15, 16 and 30): counts and amounts only; provider payments are finance's.
            ("HEALTH_MEMBERSHIPS", "Health membership register", true, operations), ("HEALTH_CLAIMS_PAID", "Health claims, claimed against paid", true, operations),
            ("HEALTH_PREAUTHS", "Health pre-authorisations", true, operations), ("HEALTH_CARE_MGMT", "Health care management", true, operations),
            ("HEALTH_PROVIDER_PAY", "Health provider payments", true, finance),
            // The Billing and Payments batch (reports 22 to 25): money, finance's.
            ("COLLECTIONS", "Collections", true, finance), ("REFUNDS", "Refunds", true, finance), ("PAYOUTS", "Payouts", true, finance),
            ("RECON_EXCEPTIONS", "Bank reconciliation exceptions", true, finance),
            // Finance (27), Reinsurance (19, 29) and Analytics (31): the ledger and the treaties finance's; the loss ratio everyone's who sees claims and premium.
            ("JOURNALS", "Journals and posting exceptions", true, finance), ("RE_RECOVERIES", "Reinsurance recoveries on claims", true, finance),
            ("RE_CESSIONS", "Reinsurance cessions", true, finance), ("LOSS_RATIO", "Loss ratio by product and month", true, all),
            // Reports batch 1 (Ade, 29 December 2026, decision 11), export allowed: the claims registers the analyst's, money and the treaties finance's.
            // Sales (decision 9): the sales and operations roles; the sales manager since its template (OQ-230 item 10).
            ("CLAIM_RESERVE_MOVES", "Reserve movement register", true, operations), ("GENERAL_CLAIM_TAT", "Claims turnaround by status", true, operations),
            ("GENERAL_CLAIM_STATUS", "Claims status register with history", true, operations), ("GENERAL_PROV_LOAD", "Service provider workload", true, operations),
            ("RE_RISK_PROFILE", "Treaty risk profile", true, finance), ("RE_FAC_OUTWARD", "Facultative outward premium register", true, finance),
            ("CASH_MOVEMENTS", "Payments and receipts combined", true, finance), ("INTERMEDIARY_COMM", "Commission per intermediary", true, finance),
            ("SALES_PIPELINE", "Pipeline", true, sales), ("SALES_CONVERSION", "Conversion", true, sales),
        ];
    }

    /// <summary>The portals' channels (BR-140, F005): each portal role's functions allowed on the channel of its Keycloak client.</summary>
    private static readonly (string Channel, string Audience, string Name, string ClientId, string Role)[] PortalChannels =
    [
        ("MEMBER_WEB", "CUSTOMER", "Member portal", "member-portal", "MEMBER"),
        ("BROKER_WEB", "BROKER", "Broker portal", "broker-portal", "BROKER"),
        ("PROVIDER_WEB", "PROVIDER", "Provider portal", "provider-portal", "PROVIDER"),
    ];
    private Persona? _adminMaker;
    private Persona? _adminChecker;
    private bool _loadersDone;

    public Guid TenantId { get; private set; }

    private DateOnly? _today;

    /// <summary>
    /// The tenant's business date (ADR-025), read once a run from /identity/me after the administrators exist: every date the seed sends
    /// (effective, loss and due dates, periods) is the one the tenant's rules judge by. Never the machine's UTC date, which is a day behind
    /// Johannesburg from 22:00 to 24:00 UTC, and differs from a test host's fixed date once a run passes midnight UTC.
    /// </summary>
    private DateOnly Today => _today ?? throw new InvalidOperationException("The tenant's business date is read after the first administrators exist.");

    public async Task Run()
    {
        TenantId = await Tenant();
        // Global rows the platform owns, shared with every tenant: plain reference data, as a platform steward would load it.
        await Static(context.PlatformMaker, context.PlatformChecker, "static-data/static/currencies/global", "ZAR", new { name = "South African rand", minorUnits = 2, active = true });
        await Static(context.PlatformMaker, context.PlatformChecker, "static-data/static/countries/global", "ZA", new { alpha3 = "ZAF", name = "South Africa", active = true });
        foreach (var (code, name) in new[] { ("en", "English"), ("af", "Afrikaans"), ("zu", "isiZulu"), ("xh", "isiXhosa") })
        {
            await Static(context.PlatformMaker, context.PlatformChecker, "static-data/static/languages/global", code, new { name });
        }

        await Static(context.PlatformMaker, context.PlatformChecker, "static-data/static/time-zones/global", "ZA-JHB", new { zone = "Africa/Johannesburg", country = "ZA" });
        foreach (var feature in new[] { "LIFE", "GENERAL", "HEALTH", "REINSURANCE", "BROKER_PORTAL", "PROVIDER_PORTAL", "CUSTOMER_PORTAL" })
        {
            await Static(context.PlatformMaker, context.PlatformChecker, "tenancy/static/feature-entitlements/global", $"{TenantCode}:{feature}", new { tenant = TenantCode, feature, enabled = true });
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Stage(string name) => context.Progress?.Invoke($"seed: {name} done at {clock.Elapsed.TotalSeconds:0}s ({Persona.Throttled.Count} calls refused 429 so far, {Persona.Throttled.Waited.TotalSeconds:0}s waited)");
        Stage("tenant and global reference data");
        await FirstAdministrators();
        Stage("first administrators");
        _maker = context.Tenant(TenantId, FirstAdministrator);
        _today = DateOnly.Parse((await _maker.Send(HttpMethod.Get, "/api/v1/identity/me")).GetProperty("tenant").GetProperty("businessDate").GetString()!,
            System.Globalization.CultureInfo.InvariantCulture);
        _checker = context.Tenant(TenantId, SecondAdministrator);
        if (context.Only == "administrators")
        {
            // The deployment smoke test (batch 6 (a), Ade 20 November 2026): both administrators signed in and read as themselves, then stop.
            await _checker.Send(HttpMethod.Get, "/api/v1/identity/me");
            Stage("administrators signed in");
            return;
        }

        await SegregationRules();
        await Roles();
        if (context.Accounts)
        {
            await DemoRoles();   // with the Preview's accounts only (Ade, 23 November 2026)
        }

        Stage("roles");
        await Loaders();
        await Locale();
        await Configuration();
        Stage("loaders, locale and configuration");
        await Personas();
        Stage("personas");
        if (context.Only == "personas")
        {
            return;
        }

        await Products();
        await RewriteTemplates();
        Stage("products");
        await Parties();
        await LineConfiguration();
        await FromReadiness();
        if (context.Accounts && !_loadersDone)
        {
            await DemoAuthority();
        }

        await Channels();
        await Missing();
        Stage("parties, line configuration and readiness");
        await Activate();
        await AfterActivation();
        await EndLoaders();
        Stage("activation");
        await Business();
        Stage("business");
        if (context.Accounts)
        {
            await Accounts();
            Stage("accounts");
        }
    }

    /// <summary>What readiness still lists after the sample values above: filled so a demo can run, with authority for the types the guide's samples don't name on the tenant administrator.</summary>
    private async Task FromReadiness()
    {
        if (_loadersDone)
        {
            return;
        }

        List<string> Missing(List<JsonElement> checks, string code) => checks.Where(c => c.GetProperty("code").GetString() == code).SelectMany(c => c.GetProperty("missing").EnumerateArray()).Select(m => m.GetString()!).ToList();
        var checks = await Checks();
        var rule = 100;
        foreach (var type in Missing(checks, "POSTING_RULES"))
        {
            await Static("finance/static/posting-rules", $"PR-{++rule}", new { ruleCode = $"PR-{rule}", transactionType = type, debitAccount = "1100", creditAccount = "1200" });
        }

        foreach (var type in Missing(checks, "APPROVAL_AUTHORITY"))
        {
            await Static("workflow/static/delegation-and-approval-authority", $"AUTH-{type}-ADMIN", new { roleCode = "TENANT_ADMIN", transactionType = type, limitValue = 100_000m, delegationAllowed = false, currency = "ZAR" });
        }

        foreach (var reason in Missing(checks, "HEALTH_DECLINE_REASONS"))
        {
            await Static("claims-framework/static/claim-decision-reason-codes", reason, new { decisionType = "DECLINE", customerWording = "Your claim could not be paid (sample wording)." });
        }

        await Static("life/static/claims-authority-limits", "LCL-DEATH", new { role = "CLAIMS_MANAGER", claimType = "DEATH", limitValue = 500_000m });
        await Static("payments/static/tenant-bank-accounts", "OFT-BANK", new { accountRef = "OFT-BANK", bank = "SAMPLE BANK", accountNumber = "000000000", currency = "ZAR", purpose = "COLLECTIONS", glAccount = "1200" });
        await Static("integration/static/disclosure-and-notice-texts", "DISC-PROPOSAL", new { noticeType = "POLICY_TERMS", jurisdiction = "ZA", language = "en", text = "Invented sample terms, not legal wording.", textVersion = 1, displayPoint = "PROPOSAL" });
        var finance = context.Tenant(TenantId, "oftza-finance-manager");
        var first = new DateOnly(Today.Year, Today.Month, 1);
        foreach (var start in Enumerable.Range(-11, 13).Select(first.AddMonths))
        {
            await Static("finance/static/accounting-calendar-and-periods", $"CAL-{start:yyyy-MM}", new { periodCode = $"{start:yyyy-MM}", startDate = start, endDate = start.AddMonths(1).AddDays(-1) });
        }

        if ((await finance.Send(HttpMethod.Get, $"/api/v1/finance/periods/{first:yyyy-MM}")).GetProperty("status").GetString() == "Future")
        {
            await finance.Send(HttpMethod.Post, $"/api/v1/finance/periods/{first:yyyy-MM}/open", idempotent: false);
        }

        var integration = context.Tenant(TenantId, "oftza-integration-administrator");
        var endpoints = await integration.Send(HttpMethod.Get, "/api/v1/payments/callback-endpoints");
        if ((endpoints.ValueKind == JsonValueKind.Array ? endpoints : endpoints.GetProperty("items")).GetArrayLength() == 0)
        {
            await integration.Send(HttpMethod.Post, "/api/v1/payments/callback-endpoints", new { providerCode = "SIMULATOR" }, key: $"{TenantCode}:callback-endpoint:SIMULATOR");
        }
    }

    /// <summary>
    /// Every staff role's functions on the back-office channel, as readiness lists what is uncovered; and each portal role's functions on its
    /// portal's channel (BR-140), which readiness doesn't list: until a portal user holds it, a portal role counts as staff there, so it is
    /// left off the back-office channel.
    /// </summary>
    private async Task Channels()
    {
        if (_loadersDone)
        {
            return;
        }

        var portalRoles = PortalChannels.Select(p => p.Role).ToHashSet(StringComparer.Ordinal);
        var missing = (await Checks()).Where(c => c.GetProperty("code").GetString() == "CHANNELS").SelectMany(c => c.GetProperty("missing").EnumerateArray()).Select(m => m.GetString()!)
            .Where(m => !portalRoles.Contains(m.Split(": ", 2)[0])).ToList();
        foreach (var (channel, _, _, _, role) in PortalChannels)
        {
            var functions = _roleFunctions[role];
            await Import("integration/static/channel-transaction-permissions", $"CTP-{channel}-{functions[0]}",
                functions.Select(f => (object)new { channelCode = channel, roleCode = role, functionCode = f, allowed = true, code = $"CTP-{channel}-{f}", changeReason = Reason }).ToList());
        }

        if (missing.Count > 0)
        {
            var parts = missing.Select(m => m.Split(": ", 2)).ToList();
            await Import("integration/static/channel-transaction-permissions", $"CTP-{parts[0][0]}-{parts[0][1]}",
                parts.Select(p => (object)new { channelCode = "STF", roleCode = p[0], functionCode = p[1], allowed = true, code = $"CTP-{p[0]}-{p[1]}", changeReason = Reason }).ToList());
        }
    }

    private async Task<List<JsonElement>> Checks() =>
        (await context.PlatformMaker.Send(HttpMethod.Get, $"/api/v1/tenancy/tenants/{TenantId}/readiness")).GetProperty("steps").EnumerateArray().SelectMany(s => s.GetProperty("checks").EnumerateArray()).ToList();

    /// <summary>Says at once everything a step would refuse, rather than one step at a time. END_TO_END_TESTS's run and the waived checks come later.</summary>
    private async Task Missing()
    {
        var gaps = (await Checks()).Where(c => !c.GetProperty("ready").GetBoolean() && !(c.TryGetProperty("warning", out var w) && w.ValueKind == JsonValueKind.True))
            .Select(c => $"{c.GetProperty("code").GetString()}: {string.Join(",", c.GetProperty("missing").EnumerateArray().Take(8).Select(m => m.GetString()))}").ToList();
        Console.Error.WriteLine("Readiness gaps: " + string.Join(" | ", gaps));
        Gaps = gaps;
    }

    public IReadOnlyList<string> Gaps { get; private set; } = [];

    /// <summary>Walks every onboarding step, then activates. A step that isn't ready stops the seed, naming what is missing.</summary>
    private async Task Activate()
    {
        var url = $"/api/v1/tenancy/tenants/{TenantId}";
        var tenant = await context.PlatformMaker.Send(HttpMethod.Get, url);
        if (tenant.GetProperty("status").GetString() != "Onboarding")
        {
            return;
        }

        string Etag(JsonElement t) => $"\"{t.GetProperty("rowVersion").GetInt64()}\"";
        var steps = tenant.GetProperty("onboardingSteps").EnumerateArray().Select(x => x.GetString()!).SkipWhile(x => x != tenant.GetProperty("onboardingStep").GetString()).ToList();
        foreach (var step in steps)
        {
            tenant = await context.PlatformMaker.Send(HttpMethod.Get, url);
            if (step == "END_TO_END_TESTS")
            {
                var run = (await Checks()).Single(c => c.GetProperty("code").GetString() == "SMOKE_RUN");
                if (!run.GetProperty("ready").GetBoolean())
                {
                    if (!run.TryGetProperty("attestation", out var recorded) || recorded.ValueKind != JsonValueKind.Object)
                    {
                        await context.PlatformMaker.Send(HttpMethod.Post, $"{url}/smoke-run", new { runReference = "OFTZA-SEED", runDate = Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), outcome = "PASSED", ranBy = "Seed" }, Etag(tenant), idempotent: false);
                        tenant = await context.PlatformMaker.Send(HttpMethod.Get, url);
                    }

                    await context.PlatformChecker.Send(HttpMethod.Post, $"{url}/smoke-run/approve", ifMatch: Etag(tenant), idempotent: false);
                    tenant = await context.PlatformMaker.Send(HttpMethod.Get, url);
                }
            }

            object body = step switch
            {
                "INTEGRATION_AND_REPORTING" => new { step, attestations = new[] { new { check = "WEBHOOKS_OR_NONE", note = "Sample tenant: no partners" } } },
                _ => new { step },
            };
            await context.PlatformMaker.Send(HttpMethod.Post, $"{url}/complete-onboarding-step", body, Etag(tenant), idempotent: false);
        }

        tenant = await context.PlatformMaker.Send(HttpMethod.Get, url);
        await context.PlatformMaker.Send(HttpMethod.Post, $"{url}/activate", new { reason = "OFTZA sample tenant" }, Etag(tenant), idempotent: false);
    }

    /// <summary>About 30 invented parties, with details that reach no one (docs/plans/workstream-f-oftza-seed.md, Fake personal details), by a persona who registers parties.</summary>
    private async Task Parties()
    {
        if (_loadersDone)
        {
            return;
        }

        await Static("party/static/identity-document-types", "ZA-NID", new { country = "ZA", docType = "NATIONAL_ID", label = "National identity number", formatPattern = "^[0-9]{13}$" });
        await Static("party/static/party-types-and-legal-forms", "PTY", new { partyKind = "ORGANISATION", label = "Private company (sample)" });
        var clerk = context.Tenant(TenantId, "oftza-general-underwriter");
        foreach (var person in SampleParties.People)
        {
            var id = await Party(clerk, $"{person.FirstNames} {person.Surname}", person.IdNumber, person.IdNumber, new
            {
                individual = new { firstNames = person.FirstNames, surname = person.Surname, birthDate = person.BirthDate }, confirmNew = true, reason = "Sample party (invented)",
            });
            var url = $"/api/v1/party/parties/{id}";
            if ((await clerk.Send(HttpMethod.Get, url)).GetProperty("identifiers").GetArrayLength() == 0)
            {
                await clerk.Send(HttpMethod.Post, $"{url}/identifiers", new { docType = "NATIONAL_ID", country = "ZA", number = person.IdNumber }, await PartyVersion(clerk, url), key: $"{TenantCode}:identifier:{person.IdNumber}");
            }

            if ((await clerk.Send(HttpMethod.Get, url)).GetProperty("addresses").GetArrayLength() == 0)
            {
                await clerk.Send(HttpMethod.Post, $"{url}/addresses", new { addressType = "RESIDENTIAL", line1 = "1 Sample Street", line2 = (string?)null, city = "Sampleton", subdivision = (string?)null, postalCode = "0000", country = "ZA", validFrom = "2020-01-01" }, await PartyVersion(clerk, url), key: $"{TenantCode}:address:{person.IdNumber}");
            }

            foreach (var (type, value, primary) in new[] { ("EMAIL", person.Email, true), ("MOBILE", person.Mobile, false) })
            {
                if (!(await clerk.Send(HttpMethod.Get, url)).GetProperty("contactPoints").EnumerateArray().Any(c => c.GetProperty("channelType").GetString() == type))
                {
                    await clerk.Send(HttpMethod.Post, $"{url}/contact-points", new { channelType = type, value, isPrimary = primary }, await PartyVersion(clerk, url), key: $"{TenantCode}:contact:{person.IdNumber}:{type}");
                }
            }
        }

        foreach (var name in SampleParties.Companies)
        {
            await Party(clerk, name, name, null, new { organisation = new { legalName = name, legalFormCode = "PTY" }, confirmNew = true, reason = "Sample party (invented)" });
        }

        await context.Settle();
    }

    /// <summary>The party, found if an earlier run made it, by its identifier, then by its exact name for one stopped before its identifier went on. The key returns the original within the API's 24 hours; the search covers past them.</summary>
    private static async Task<Guid> Party(Persona clerk, string name, string businessKey, string? idNumber, object body)
    {
        const string search = "/api/v1/party/parties/search";
        if (idNumber is not null && (await clerk.Send(HttpMethod.Post, search, new { identifier = new { docType = "NATIONAL_ID", country = "ZA", number = idNumber }, limit = 2 }, idempotent: false)).GetProperty("items") is { } byNumber && byNumber.GetArrayLength() > 0)
        {
            return byNumber[0].GetProperty("id").GetGuid();
        }

        foreach (var party in (await clerk.Send(HttpMethod.Post, search, new { name, limit = 50 }, idempotent: false)).GetProperty("items").EnumerateArray())
        {
            if (party.GetProperty("displayName").GetString() == name)
            {
                return party.GetProperty("id").GetGuid();
            }
        }

        return (await clerk.Send(HttpMethod.Post, "/api/v1/party/parties", body, key: $"{TenantCode}:party:{businessKey}")).GetProperty("id").GetGuid();
    }

    /// <summary>
    /// The party's version for a write, read once what earlier writes raised has been applied: a consumer of the party's own events
    /// (IdentityVerificationPolicy on PartyIdentifierAdded) changes it too, and a version read before that lands is refused (412,
    /// rotate-passwords run 42057678256). A 412 that happens all the same is retried on the fresh version (Persona.Send).
    /// </summary>
    private async Task<string> PartyVersion(Persona persona, string url)
    {
        await context.Settle();
        return $"\"{(await persona.Send(HttpMethod.Get, url)).GetProperty("rowVersion").GetInt64()}\"";
    }

    /// <summary>The sample products, each by the real route: registered, validated, simulated against its test case, approved by a second person (invented wording and rates, labelled so).</summary>
    private async Task Products()
    {
        if (_loadersDone)
        {
            return;
        }

        await Static("workflow/static/delegation-and-approval-authority", "AUTH-PRODUCT_PUBLICATION", new { roleCode = "TENANT_ADMIN", transactionType = "PRODUCT_PUBLICATION", limitValue = 0m, delegationAllowed = false });
        await Static("rating/static/rounding-and-currency-precision-rules", "ZAR-2DP", new { ruleCode = "ZAR-2DP", currency = "ZAR", step = 0.01m, method = "HALF_UP", stage = "FINAL_PREMIUM" });
        // DOC-005: the templates in the layout format (OQ-235 slice 1 item 3, decided by Ade on 30 December 2026: the seed rewrites them).
        await LayoutTemplate("OFT-TPL-1", "POLICY_SCHEDULE", ScheduleLayout, ScheduleFields);
        await LayoutTemplate("OFT-TPL-CERT", "CERTIFICATE", CertificateLayout, CertificateFields);

        await Static("product-factory/static/coverage-and-benefit-library", "OWN_DAMAGE", new { type = "COVERAGE", name = "Own damage (sample)", basis = "INDEMNITY", measure = "SUM_INSURED", domain = "GENERAL" });
        await RatedProduct("OFT-MOTOR", "General", "GENERAL", "MOTOR", "Motor insurance (sample)", "Motor comprehensive (invented sample)", ["OWN_DAMAGE"], "VEHICLE_GROUP", "vehicle_group", [("G3", 0.03m)], "OFT-MOT", 100_000, "G3", 3050m, "GENERAL_UNDERWRITER");

        await Static("product-factory/static/coverage-and-benefit-library", "BUILDINGS", new { type = "COVERAGE", name = "Buildings (sample)", basis = "INDEMNITY", measure = "SUM_INSURED", domain = "GENERAL" });
        await Static("product-factory/static/coverage-and-benefit-library", "CONTENTS", new { type = "COVERAGE", name = "Contents (sample)", basis = "INDEMNITY", measure = "SUM_INSURED", domain = "GENERAL" });
        // OFT-HOME also has a percentage loading, a discount and a loading schedule, and monthly premium bounds (Ade, 17 November): sample configuration, invented
        // and not a rate, so the AI-2 evaluation set covers those lines. No premium tax until compliance says which applies. Its test case is 1,000,000 BRICK:
        // 2000 by the table, 10% loading 2200, fee 2250.
        await RatedProduct("OFT-HOME", "General", "GENERAL", "PROPERTY", "Household insurance (sample)", "Household (invented sample)", ["BUILDINGS", "CONTENTS"], "CONSTRUCTION", "construction", [("BRICK", 0.002m), ("THATCH", 0.006m)], "OFT-HOM", 1_000_000, "BRICK", 2250m, "GENERAL_UNDERWRITER",
            extras: async version =>
            {
                const string sample = "Sample: invented for the AI-2 evaluation, not a rate";
                await Static("rating/static/premium-parameters", "OFT-HOM-P3", new { parameterCode = "OFT-HOM-LOAD", productVersion = version, value = 10m, unit = "PERCENT", description = sample });
                await Static("rating/static/discount-and-loading-schedules", "OFT-HOM-NCD", new { type = "DISCOUNT", basis = "PERCENT", value = 15m, stackingOrder = 1, description = sample });
                await Static("rating/static/discount-and-loading-schedules", "OFT-HOM-FLOOD", new { type = "LOADING", basis = "AMOUNT", value = 120m, stackingOrder = 2, description = sample });
                await Static("rating/static/premium-bounds", "OFT-HOM-MONTHLY", new { productCode = "OFT-HOME", currency = "ZAR", frequency = "MONTHLY", minimum = 800m, maximum = 10_000m, description = sample });
            });

        // Rates by age band next birthday, invented and not actuarial.
        await Static("product-factory/static/coverage-and-benefit-library", "DEATH", new { type = "BENEFIT", name = "Death (sample)", basis = "FIXED_BENEFIT", measure = "SUM_ASSURED", domain = "LIFE" });
        await Static("product-factory/static/coverage-and-benefit-library", "FUNERAL", new { type = "BENEFIT", name = "Funeral (sample)", basis = "FIXED_BENEFIT", measure = "SUM_ASSURED", domain = "LIFE" });
        await Static("rules/static/eligibility-rule-sets", "OFT-LIFE-ADULT", new { rulesetCode = "OFT-LIFE-ELIG", conditions = "age_next >= 18 AND age_next <= 65", outcome = "ELIGIBLE" });
        (string, decimal)[] funeral = [("18-40", 0.002m), ("41-65", 0.005m)];
        (string, decimal)[] term = [("18-40", 0.0004m), ("41-65", 0.0012m)];
        await RatedProduct("OFT-FUNERAL", "Life", "LIFE", "LIFE-FUNERAL", "Funeral (sample)", "Funeral cover (invented sample)", ["FUNERAL"], "AGE_BAND", "age_band", funeral, "OFT-FUN", 30_000, "18-40", 110m, "LIFE_UNDERWRITER", "OFT-LIFE-ELIG");
        await RatedProduct("OFT-TERM", "Life", "LIFE", "LIFE-RISK", "Life risk (sample)", "Term life (invented sample)", ["DEATH"], "AGE_BAND", "age_band", term, "OFT-TRM", 1_000_000, "18-40", 450m, "LIFE_UNDERWRITER", "OFT-LIFE-ELIG");

        await Static("product-factory/static/coverage-and-benefit-library", "MEDICAL", new { type = "BENEFIT", name = "Medical scheme benefits (sample)", basis = "REIMBURSEMENT", measure = "LIMIT", domain = "HEALTH" });
        // Publication needs a passing test case; a member's contribution itself comes from the scheme's contribution rules.
        await RatedProduct("OFT-HEALTH", "Health", "HEALTH", "HEALTH-MED", "Medical scheme (sample)", "Medical scheme (invented sample)", ["MEDICAL"], "PLAN_OPTION", "plan_option", [("ESS", 0.01m), ("PLUS", 0.02m)], "OFT-HLT", 100_000, "ESS", 1050m, "HEALTH_MEMBERSHIP_ADMINISTRATOR");
    }

    /// <summary>A product with one rating factor, one table, a fee of 50, a test case and its schedule template, then published.</summary>
    private async Task RatedProduct(string product, string domain, string line, string family, string familyName, string name, string[] coverages, string factor, string attribute,
        (string Key, decimal Rate)[] rates, string prefix, int sumInsured, string testKey, decimal expected, string underwriter, string? eligibility = null,
        Func<string, Task>? extras = null)
    {
        var version = $"{product} v1";
        await Static("product-factory/static/product-taxonomy", family, new { line, familyCode = family, familyName });
        await Static("rating/static/rating-factor-definitions", factor, new { factorCode = factor, dataType = "CODE", sourceAttribute = attribute });
        await Static("rating/static/rating-tables", $"{prefix}-BASE", new { tableCode = $"{prefix}-BASE", dimensions = new[] { factor }, values = rates.Select(r => new { key = new[] { r.Key }, value = r.Rate }).ToArray(), interpolation = "NONE" });
        await Static("rating/static/premium-parameters", $"{prefix}-P1", new { parameterCode = $"{prefix}-BASE", productVersion = version, value = 1m, unit = "FACTOR" });
        await Static("rating/static/premium-parameters", $"{prefix}-P2", new { parameterCode = "POLICY_FEE", productVersion = version, value = 50m, unit = "AMOUNT" });
        if (extras is not null)
        {
            await extras(version);
        }

        var inputs = new Dictionary<string, object> { ["currency"] = "ZAR", ["frequency"] = "MONTHLY", ["sum_insured"] = sumInsured, [attribute] = testKey };
        await Static("rating/static/rating-test-case-library", $"{prefix}-T1", new { caseId = $"{prefix}-T1", productVersion = version, inputs, expectedPremium = expected, tolerance = 0.01m });
        await Static("product-factory/static/product-template-assignments", $"{prefix}-SCH", new { productCode = product, documentType = "POLICY_SCHEDULE", template = "OFT-TPL-1", language = "en" });
        if (domain == "General")
        {
            // A General policy's issue documents are its schedule and its certificate (GeneralDocuments.IssueDocuments).
            await Static("product-factory/static/product-template-assignments", $"{prefix}-CERT", new { productCode = product, documentType = "CERTIFICATE", template = "OFT-TPL-CERT", language = "en" });
        }

        await Static("tenancy/static/tenant-product-availability", $"AVAIL-{family}", new { tenant = TenantCode, productFamily = family, enabled = true });
        await Static("rules/static/authority-matrices", $"AM-{product}", new { roleCode = underwriter, productCode = product, maxSumAssured = 1_000_000m, decisionTypes = new[] { "STD" } });
        await Publish(product, domain, family, name, coverages, eligibility);
    }

    /// <summary>Registers, validates, simulates and submits a version, wherever an earlier run left it; a second person approves it.</summary>
    private async Task Publish(string product, string domain, string family, string name, string[] coverages, string? eligibility)
    {
        var manager = context.Tenant(TenantId, "oftza-product-manager");
        var v1 = $"/api/v1/product-factory/products/{product}/versions/1";
        var today = Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (!await manager.Exists(v1))
        {
            await manager.Send(HttpMethod.Post, "/api/v1/product-factory/products", new { productCode = product, domain, familyCode = family, name, coverages, effectiveFrom = today }, key: $"{TenantCode}:product:{product}");
        }

        for (var pass = 0; pass < 7; pass++)
        {
            await context.Settle();
            var version = await manager.Send(HttpMethod.Get, v1);
            var etag = $"\"{version.GetProperty("rowVersion").GetInt64()}\"";
            switch (version.GetProperty("status").GetString())
            {
                case "Draft" when eligibility is not null && version.GetProperty("eligibilityRulesetCode").ValueKind == JsonValueKind.Null:
                    await manager.Send(HttpMethod.Put, v1, new { name, coverages, effectiveFrom = today, eligibilityRulesetCode = eligibility }, ifMatch: etag, idempotent: false);
                    break;
                case "Draft":
                    await manager.Send(HttpMethod.Post, $"{v1}/validate", ifMatch: etag, idempotent: false);
                    break;
                case "Validated":
                    await manager.Send(HttpMethod.Post, $"{v1}/simulations", key: $"{TenantCode}:simulation:{product}");
                    await manager.Send(HttpMethod.Post, $"{v1}/submit", new { reason = "Sample product" }, ifMatch: etag, idempotent: false);
                    break;
                case "Submitted" or "PendingApproval":
                    // PRODUCT_MANAGER's template names this approval but holds no approve function, so a second administrator gives it.
                    await Until($"approving the publication of {product}", async () =>
                    {
                        var approvals = (await _adminChecker!.Send(HttpMethod.Get, "/api/v1/workflow/approvals?status=Requested")).GetProperty("items").EnumerateArray()
                            .Where(a => a.GetProperty("approvalType").GetString() == "PRODUCT_PUBLICATION").ToList();
                        foreach (var approval in approvals)
                        {
                            await _adminChecker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval.GetProperty("id").GetGuid()}/approve", ifMatch: $"\"{approval.GetProperty("rowVersion").GetInt64()}\"", idempotent: false);
                        }

                        return approvals.Count > 0 || (await manager.Send(HttpMethod.Get, v1)).GetProperty("status").GetString() is not ("Submitted" or "PendingApproval");
                    });
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>
    /// The two seed administrators hold only TENANT_ADMIN's template. Two loader users, a maker and its checker, hold the other modules' non-privileged static data functions for the
    /// length of the seed, and are disabled with their roles revoked as its last step (Ade, 2 November).
    /// </summary>
    private async Task Loaders()
    {
        _adminMaker = _maker;
        _adminChecker = _checker;
        // Loading is over once the tenant has left onboarding and its loaders have ended (a scheme's rule waits for activation). Short of that, they are put back below, by the routes an administrator would use.
        if ((await context.PlatformMaker.Send(HttpMethod.Get, $"/api/v1/tenancy/tenants/{TenantId}")).GetProperty("status").GetString() != "Onboarding" && !await AnyLoaderLive())
        {
            _loadersDone = true;
            return;
        }

        var functions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var summary in (await context.PlatformMaker.Send(HttpMethod.Get, "/api/v1/identity/role-templates")).EnumerateArray())
        {
            var other = await context.PlatformMaker.Send(HttpMethod.Get, $"/api/v1/identity/role-templates/{summary.GetProperty("code").GetString()}?tenantId={TenantId}");
            functions.UnionWith(other.GetProperty("functions").EnumerateArray()
                .Where(f => f.GetProperty("code").GetString()!.StartsWith("SD_", StringComparison.Ordinal) && !f.GetProperty("privileged").GetBoolean() && f.GetProperty("audiences").EnumerateArray().Any(a => a.GetString() == "STAFF"))
                .Select(f => f.GetProperty("code").GetString()!));
        }

        functions.UnionWith(["WORKFLOW_APPROVALS", "WORKFLOW_APPROVE"]);
        await Static("identity/static/authentication-and-session-policies", "OFTZA-AUTH", new { policyCode = "OFTZA-AUTH", mfaRequiredRoles = Array.Empty<string>(), sessionTimeout = "PT30M", lockoutAttempts = 5 });
        await Static("identity/static/roles-and-permission-sets", LoaderRole, new { roleCode = LoaderRole });
        await Import("identity/static/role-function-assignments", $"{LoaderRole}:{functions.Order(StringComparer.Ordinal).First()}",
            functions.Order(StringComparer.Ordinal).Select(f => (object)new { roleCode = LoaderRole, functionCode = f, code = $"{LoaderRole}:{f}", changeReason = Reason }).ToList());
        // The templates decide most approvals. These four need one role holding approval and the type's own function, which no template combines (BR-114), so a sample role does.
        string[] approving = ["WORKFLOW_APPROVALS", "WORKFLOW_APPROVE", "WORKFLOW_REJECT", "PARTY_APPROVE_ENHANCED_DD", "PARTY_OVERRIDE_RISK_CLASS", "PARTY_UNBLOCK_DUE_DILIGENCE", "GENERAL_PROPOSE_NON_RENEWAL"];
        await Static("identity/static/roles-and-permission-sets", "OFTZA_APPROVER", new { roleCode = "OFTZA_APPROVER" });
        await Import("identity/static/role-function-assignments", "OFTZA_APPROVER:WORKFLOW_APPROVALS", approving.Select(f => (object)new { roleCode = "OFTZA_APPROVER", functionCode = f, code = $"OFTZA_APPROVER:{f}", changeReason = Reason }).ToList());
        _templates.Add("OFTZA_APPROVER");
        foreach (var type in new[] { "DUE_DILIGENCE_ENHANCED", "DUE_DILIGENCE_RISK_OVERRIDE", "DUE_DILIGENCE_UNBLOCK", "GENERAL_NON_RENEWAL" })
        {
            await Static("workflow/static/delegation-and-approval-authority", $"AUTH-{type}", new { roleCode = "OFTZA_APPROVER", transactionType = type, limitValue = 100_000m, delegationAllowed = false, currency = "ZAR" });
        }

        foreach (var type in new[] { "STATIC_DATA_T1", "STATIC_DATA_T2" })
        {
            await Static("workflow/static/delegation-and-approval-authority", $"AUTH-LOADER-{type}", new { roleCode = LoaderRole, transactionType = type, limitValue = 1m, delegationAllowed = false });
        }

        // The approvals a role template names need authority in force, or a privileged assignment could wait for ever (WFL-004).
        await Static("workflow/static/delegation-and-approval-authority", "AUTH-PRIVILEGED_ROLE", new { roleCode = "TENANT_ADMIN", transactionType = "PRIVILEGED_ROLE", limitValue = 1m, delegationAllowed = false });
        var maker = await LiveLoader(LoaderMaker);
        var checker = await LiveLoader(LoaderChecker);
        await EnsureUser(maker, LoaderRole);
        await EnsureUser(checker, LoaderRole);
        _adminMaker = _maker;
        _adminChecker = _checker;
        _maker = context.Tenant(TenantId, maker);
        _checker = context.Tenant(TenantId, checker);
        // Each signs in, as a person would: a user still Invited can't be disabled, and on a rerun with nothing left to approve the checker would otherwise never call.
        await _maker.Send(HttpMethod.Get, "/api/v1/workflow/approvals?status=Requested");
        await _checker.Send(HttpMethod.Get, "/api/v1/workflow/approvals?status=Requested");
    }

    private async Task<bool> AnyLoaderLive()
    {
        var users = (await _adminMaker!.Send(HttpMethod.Get, "/api/v1/identity/users?limit=200")).GetProperty("items").EnumerateArray();
        return users.Any(u => u.GetProperty("username").GetString()!.StartsWith("oftza-seed-loader-", StringComparison.Ordinal) && u.GetProperty("status").GetString() != "Disabled");
    }

    private async Task EndLoaders()
    {
        foreach (var name in new[] { LoaderMaker, LoaderChecker }.SelectMany(first => LoaderNames(first).Take(50)))
        {
            if (await User(name) is not { } found)
            {
                continue;
            }

            var id = found.GetProperty("id").GetGuid();
            var user = await _adminMaker!.Send(HttpMethod.Get, $"/api/v1/identity/users/{id}");
            if (user.GetProperty("roleAssignments").EnumerateArray().Any(a => a.GetProperty("status").GetString() == "Active"))
            {
                await _adminMaker.Send(HttpMethod.Post, $"/api/v1/identity/users/{id}/revoke-role", new { roleCode = LoaderRole }, await Version(id), idempotent: false);
            }

            if ((await _adminMaker.Send(HttpMethod.Get, $"/api/v1/identity/users/{id}")).GetProperty("status").GetString() != "Disabled")
            {
                await _adminMaker.Send(HttpMethod.Post, $"/api/v1/identity/users/{id}/disable", new { reason = "The seed has finished loading." }, await Version(id), idempotent: false);
            }
        }
    }

    private async Task<JsonElement?> User(string name, Persona? who = null)
    {
        foreach (var user in (await (who ?? _adminMaker ?? _maker).Send(HttpMethod.Get, "/api/v1/identity/users?limit=200")).GetProperty("items").EnumerateArray())
        {
            if (user.GetProperty("username").GetString() == name)
            {
                return user;
            }
        }

        return null;
    }

    /// <summary>The user's version for a write, read once what earlier writes raised has been applied (see PartyVersion).</summary>
    private async Task<string> Version(Guid user, Persona? who = null)
    {
        await context.Settle();
        return $"\"{(await (who ?? _adminMaker ?? _maker).Send(HttpMethod.Get, $"/api/v1/identity/users/{user}")).GetProperty("rowVersion").GetInt64()}\"";
    }

    /// <summary>A user with one role, picked up from wherever an earlier run stopped. A privileged role waits for a second person, as in real use: the second administrator approves it.</summary>
    /// <summary>The loader to use: this name, or if that user is disabled, the next unused one. Disabling is final (IAM-005: no route or transition leads back), so a disabled loader is replaced, never revived.</summary>
    private async Task<string> LiveLoader(string name)
    {
        foreach (var candidate in LoaderNames(name))
        {
            if (await User(candidate) is not { } user || user.GetProperty("status").GetString() != "Disabled")
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Unreachable: the names don't end.");
    }

    private static IEnumerable<string> LoaderNames(string name)
    {
        yield return name;
        for (var n = 2; ; n++)
        {
            yield return $"{name}-{n}";
        }
    }

    /// <param name="admin">Who makes the user and assigns the role; the tenant's first administrator by default.</param>
    /// <param name="checker">Who approves a privileged assignment; the second administrator by default.</param>
    private async Task EnsureUser(string name, string role, Persona? admin = null, Persona? checker = null)
    {
        admin ??= _adminMaker ?? _maker;
        checker ??= _adminChecker ?? _checker;
        var user = (await User(name, admin))?.GetProperty("id").GetGuid()
            ?? (await admin.Send(HttpMethod.Post, "/api/v1/identity/users", Person(name, DisplayName(role)), key: $"{TenantCode}:user:{name}")).GetProperty("id").GetGuid();
        async Task<List<JsonElement>> Assignments() => (await admin.Send(HttpMethod.Get, $"/api/v1/identity/users/{user}")).GetProperty("roleAssignments").EnumerateArray().Where(a => a.GetProperty("roleCode").GetString() == role).ToList();
        var assignments = await Assignments();
        // A revoked assignment stays on record, so it's the live ones that count: an administrator assigns the role again, with the same approvals as the first time.
        if (!assignments.Any(a => a.GetProperty("status").GetString() is "Active" or "PendingApproval"))
        {
            await admin.Send(HttpMethod.Post, $"/api/v1/identity/users/{user}/assign-role", new { roleCode = role }, await Version(user, admin), idempotent: false);
            await context.Settle();
            assignments = await Assignments();
        }

        foreach (var assignment in assignments.Where(a => a.GetProperty("status").GetString() == "PendingApproval"))
        {
            var id = assignment.GetProperty("id").GetGuid();
            await Approve(checker, id, $"approving {role} for {name}",
                async () => (await Assignments()).Any(a => a.GetProperty("id").GetGuid() == id && a.GetProperty("status").GetString() == "PendingApproval"));
            await context.Settle();
        }
    }

    private async Task<Guid> Tenant()
    {
        var tenants = await context.PlatformMaker.Send(HttpMethod.Get, "/api/v1/tenancy/tenants");
        foreach (var existing in tenants.GetProperty("items").EnumerateArray())
        {
            if (existing.GetProperty("tenantCode").GetString() == TenantCode)
            {
                return existing.GetProperty("id").GetGuid();
            }
        }

        var created = await context.PlatformMaker.Send(HttpMethod.Post, "/api/v1/tenancy/tenants", new
        {
            tenantCode = TenantCode, legalName = "OFT Insurance South Africa (sample)", isolationProfile = "A", timeZone = "Africa/Johannesburg", sample = true,
        }, key: $"{TenantCode}:tenant");
        return created.GetProperty("id").GetGuid();
    }

    /// <summary>Two platform administrators provide the first two, as for any tenant (OQ-067).</summary>
    private async Task FirstAdministrators()
    {
        var requests = await context.PlatformMaker.Send(HttpMethod.Get, $"/api/v1/identity/tenant-administrators?tenantId={TenantId}");
        var existing = (requests.ValueKind == JsonValueKind.Array ? requests : requests.GetProperty("items")).EnumerateArray().FirstOrDefault();
        Guid request;
        if (existing.ValueKind != JsonValueKind.Undefined)
        {
            var status = existing.GetProperty("status").GetString();
            if (status == "Provisioned")
            {
                return;
            }

            request = existing.GetProperty("id").GetGuid();
            if (status is "IdentityParked" or "IdentityFailed")
            {
                // An earlier run's identities, parked while the API couldn't reach Keycloak (rotate-passwords run 41983797927): retried now,
                // as the operator does once the cause is fixed (BR-018), rather than on the parking job's periodic check.
                await context.PlatformMaker.Send(HttpMethod.Post, $"/api/v1/identity/tenant-administrators/{request}/retry-identity", idempotent: false);
                await context.Settle();
                return;
            }
        }
        else
        {
            request = (await context.PlatformMaker.Send(HttpMethod.Post, "/api/v1/identity/tenant-administrators",
                new { tenantId = TenantId, administrators = new[] { Person(FirstAdministrator, FirstAdministrator), Person(SecondAdministrator, SecondAdministrator) }, functions = await AdministratorFunctions() }, key: $"{TenantCode}:first-administrators")).GetProperty("id").GetGuid();
        }

        await context.Settle();
        await Approve(context.PlatformChecker, request, "approving the tenant's administrators");
        await context.Settle();
    }

    /// <summary>A user as the seed makes one: in INSYS's own realm, Identity creates the Keycloak user and its subject; otherwise the subject is the name, as the development key signs it.</summary>
    private object Person(string name, string displayName) => context.OwnRealm
        ? new { username = name, displayName, idpCode = "KEYCLOAK", externalSubject = (string?)null, email = (string?)$"{name}@example.test", mfaEnrolled = true }
        : new { username = name, displayName, idpCode = "OIDC", externalSubject = (string?)name, email = (string?)null, mfaEnrolled = true };

    /// <summary>Exactly TENANT_ADMIN's template, with what this tenant can hold.</summary>
    private async Task<string[]> AdministratorFunctions()
    {
        var template = await context.PlatformMaker.Send(HttpMethod.Get, $"/api/v1/identity/role-templates/TENANT_ADMIN?tenantId={TenantId}");
        return [.. template.GetProperty("functions").EnumerateArray().Select(f => f.GetProperty("code").GetString()!).Order(StringComparer.Ordinal)];
    }

    private Task Locale() => _loadersDone ? Task.CompletedTask : Static("tenancy/static/locale-defaults", "LOCALE", new
    {
        tenant = TenantCode, baseCurrency = "ZAR", languages = new[] { "en", "af", "zu", "xh" }, defaultLanguage = "en", timeZone = "Africa/Johannesburg", country = "ZA",
    });

    /// <summary>
    /// The role-templates addendum's three segregation-of-duties rules (SRS-002), in force before any role or user, so that INSYS refuses a role or a user
    /// holding both sides (Ade, 20 November 2026). Since OQ-197 they are the platform baseline (SegregationOfDutiesBaseline), in force whatever the tenant's
    /// rows; the seed still records them as the tenant's rows, which OftzaSeedTests pins to the baseline.
    /// </summary>
    public static readonly IReadOnlyList<(string Code, string FunctionA, string FunctionB)> SegregationOfDuties =
    [
        ("SOD_CLAIM_PAYMENT", "CLAIMS_DRAFT_INSTRUCTION", "CLAIMS_RELEASE_INSTRUCTION"),
        ("SOD_PAYOUT_BATCH", "PAYMENTS_BUILD_BATCH", "PAYMENTS_RELEASE_BATCH"),
        ("SOD_PAYEE_ACCOUNT", "PARTY_ADD_BANK_ACCOUNT", "PARTY_BANK_ACCOUNT_VERIFY"),
    ];

    private async Task SegregationRules()
    {
        foreach (var (code, functionA, functionB) in SegregationOfDuties)
        {
            await Static("identity/static/segregation-of-duties-conflict-rules", code, new { functionA, functionB, conflict = "BLOCK" });
        }
    }

    /// <summary>Every signed-off role template for tenant users (OQ-111), with the functions available to this tenant. The template's privileged functions are only those it names.</summary>
    private async Task Roles()
    {
        foreach (var summary in (await context.PlatformMaker.Send(HttpMethod.Get, "/api/v1/identity/role-templates")).EnumerateArray())
        {
            var template = await context.PlatformMaker.Send(HttpMethod.Get, $"/api/v1/identity/role-templates/{summary.GetProperty("code").GetString()}?tenantId={TenantId}");
            var code = template.GetProperty("code").GetString()!;
            code = code[..Math.Min(code.Length, 30)];
            if (template.GetProperty("actorType").GetString() == "PLATFORM" || code == "TENANT_ADMIN")
            {
                continue;
            }

            _templates.Add(code);
            await Static("identity/static/roles-and-permission-sets", code, new { roleCode = code });
            var functions = template.GetProperty("functions").EnumerateArray().Where(f => !f.TryGetProperty("available", out var a) || a.ValueKind != JsonValueKind.False).Select(f => f.GetProperty("code").GetString()!).ToList();
            await Import("identity/static/role-function-assignments", $"{code}:{functions[0]}", functions.Select(f => (object)new { roleCode = code, functionCode = f, code = $"{code}:{f}", changeReason = Reason }).ToList());
            _roleFunctions[code] = functions;
        }
    }

    /// <summary>An import by the book (BR-016): all its lines drafted, submitted as one change, approved in Workflow by the checker, then put in force together.</summary>
    /// <param name="keyScope">The idempotency keys' scope: the tenant code for the seed; another for a later action (reports-access), so its first request is never a replay of the seed's.</param>
    private async Task Import(string route, string firstCode, IReadOnlyList<object> lines, string keyScope = TenantCode)
    {
        var path = $"/api/v1/{route}";
        var first = $"{path}/{Uri.EscapeDataString(firstCode)}/versions";
        if ((await _maker.Send(HttpMethod.Get, first)).GetArrayLength() == 0)
        {
            await _maker.Send(HttpMethod.Post, $"{path}/imports", new { fileRef = "oftza-seed", lines }, key: $"{keyScope}:{route}:import:{firstCode}");
        }

        for (var pass = 0; pass < 6; pass++)
        {
            await context.Settle();
            var state = (await _maker.Send(HttpMethod.Get, first))[0];
            var batch = state.GetProperty("importBatchId").GetGuid();
            switch (state.GetProperty("recordStatus").GetString())
            {
                case "DRAFT":
                    await _maker.Send(HttpMethod.Post, $"{path}/imports/{batch}/submit", idempotent: false);
                    break;
                case "SUBMITTED" or "PENDING_APPROVAL":
                    await Approve(_checker, state.GetProperty("changeRequestId").GetGuid(), $"approving the import into {path}",
                        async () => (await _maker.Send(HttpMethod.Get, first))[0].GetProperty("recordStatus").GetString() is "SUBMITTED" or "PENDING_APPROVAL");
                    break;
                case "APPROVED" or "VALIDATED":
                    await _maker.Send(HttpMethod.Post, $"{path}/imports/{batch}/activate", idempotent: false);
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>
    /// Approves what waits on this record, once its approval is recorded: waited for while the record still waits (stillPending), so
    /// an approval an earlier run already gave, with the record not yet moved on, isn't waited for to the end.
    /// </summary>
    private Task Approve(Persona checker, Guid businessRef, string what, Func<Task<bool>> stillPending) => Until(what, async () =>
    {
        var approvals = (await checker.Send(HttpMethod.Get, $"/api/v1/workflow/approvals?status=Requested&businessRefId={businessRef}")).GetProperty("items").EnumerateArray().ToList();
        foreach (var approval in approvals)
        {
            await checker.Send(HttpMethod.Post, $"/api/v1/workflow/approvals/{approval.GetProperty("id").GetGuid()}/approve", ifMatch: $"\"{approval.GetProperty("rowVersion").GetInt64()}\"", idempotent: false);
        }

        return approvals.Count > 0 || !await stillPending();
    });

    /// <summary>
    /// Approves what waits on this record, for a step that always asks for an approval: waited for until Workflow has one for the
    /// record in any status. One already decided (an earlier run's) ends the wait; none at all means it isn't recorded yet.
    /// </summary>
    private Task Approve(Persona checker, Guid businessRef, string what) => Approve(checker, businessRef, what, async () =>
        (await checker.Send(HttpMethod.Get, $"/api/v1/workflow/approvals?businessRefId={businessRef}")).GetProperty("items").GetArrayLength() == 0);

    /// <summary>How long a checker waits for what the maker's step records for it, through the API's outbox (PendingWaitSeconds).</summary>
    private TimeSpan PendingWait => TimeSpan.FromSeconds(context.PendingWaitSeconds);

    /// <summary>
    /// A checker's step after a maker's: the change request or approval it decides is recorded by an event, through the API's outbox,
    /// so it can lag the maker's call (rotate-passwords run 41937659695: 404, "no change request is pending"). Tried, then retried after
    /// each Settle (the tests drain the outbox there; a deployment's API relays it itself), until done or PendingWait has passed.
    /// </summary>
    private async Task Until(string what, Func<Task<bool>> attempt)
    {
        var deadline = DateTime.UtcNow + PendingWait;
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!await attempt())
        {
            if (waited.Elapsed.TotalSeconds >= 5 && waited.Elapsed.TotalSeconds < 6.5)
            {
                context.Progress?.Invoke($"seed: still waiting after 5s: {what}");
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new SeedPendingTimeoutException($"{what}: nothing to decide after {PendingWait.TotalSeconds:0} s. The maker's step is recorded for its checker by the API's outbox relay and its consumer: is the relay running, or is the event parked?");
            }

            await context.Settle();
        }

        if (waited.Elapsed.TotalSeconds >= 5)
        {
            context.Progress?.Invoke($"seed: waited {waited.Elapsed.TotalSeconds:0}s: {what}");
        }
    }

    /// <summary>One user per role template, named for it, so a demo can sign in as any role, and a second line configuration manager to approve the first's changes.</summary>
    private async Task Personas()
    {
        foreach (var template in _templates)
        {
            await EnsureUser("oftza-" + template.ToLowerInvariant().Replace('_', '-'), template);
        }

        await EnsureUser(LineConfigurationChecker, LineConfigurationRole);
    }

    /// <summary>What every onboarding step's readiness asks of a tenant. The sample values are for the business to confirm (OQ-112), in rand.</summary>
    private async Task Configuration()
    {
        if (_loadersDone)
        {
            return;
        }

        await Static("tenancy/static/organisation-structure", "OFTZA-ROOT", new { nodeCode = "OFTZA-ROOT", type = "LEGAL_ENTITY", name = "OFT Insurance South Africa (sample)" });
        await Static("integration/static/channel-definitions", "CH-STF", new { channelCode = "STF", audience = "STAFF", name = "Back office", clientIds = new[] { "insys-web", KeycloakSignIn.ClientId } });
        foreach (var (channel, audience, name, clientId, _) in PortalChannels)
        {
            await Static("integration/static/channel-definitions", $"CH-{channel}", new { channelCode = channel, audience, name, clientIds = new[] { clientId } });
        }
        // Consent purposes (BR-143, POPIA s69), so a party's marketing consent can be recorded and withdrawn.
        foreach (var (purpose, label) in new[] { ("MKT_EMAIL", "Marketing by email"), ("MKT_SMS", "Marketing by SMS") })
        {
            await Static("party/static/consent-purposes", purpose, new { purposeCode = purpose, label, legalBasis = "CONSENT", jurisdiction = "ZA", defaultValue = false, retentionPeriod = "P5Y" });
        }
        // Legal hold (Ade, 25 October 2026): the compliance officer approves a hold's release, so readiness's fallback below never gives LEGAL_HOLD_RELEASE to
        // the tenant administrator. Sample reasons (all invented, and marked so); a code is at most 15 characters (document.ref_legal_hold_reason_codes.code).
        // OFTZA's report catalogue (OQ-206 (a), ReportCatalogue).
        foreach (var (code, name, export, roles) in ReportCatalogue)
        {
            await Static(ReportCatalogueRoute, code, new { reportCode = code, name, exportAllowed = export, roles });
        }

        await Static("workflow/static/delegation-and-approval-authority", "AUTH-LEGAL_HOLD_RELEASE-COMPLIANCE_OFFICER",
            new { roleCode = "COMPLIANCE_OFFICER", transactionType = "LEGAL_HOLD_RELEASE", limitValue = 0m, delegationAllowed = false });
        foreach (var (reason, label) in LegalHoldReasons)
        {
            await Static("documents/static/legal-hold-reason-codes", reason, new { label, authorityRole = "COMPLIANCE_OFFICER" });
        }

        await Static("finance/static/chart-of-accounts-subledger", "ACC-1100", new { accountCode = "1100", name = "Premium receivable (sample)", type = "ASSET", glAccount = "1100", status = "ACTIVE" });
        await Static("workflow/static/business-calendars", "CAL-ZA", new { calendarCode = "CAL-ZA", workingDays = new[] { "MON", "TUE", "WED", "THU", "FRI" }, hours = "08:00-17:00", holidayCalendar = "ZA", timeZone = "Africa/Johannesburg" });
        await Static("workflow/static/task-types-and-work-queues", "OFTZA-TASKS", new { queueCode = "OFTZA-TASKS", taskTypes = new[] { "REVIEW" }, assignmentRule = "MANUAL_PULL" });
        await Static("workflow/static/workflow-definitions", "COMPLAINT", new { processCode = "COMPLAINT", states = new[] { "HANDLE", "DONE" }, transitions = new[] { new { from = "HANDLE", to = "DONE" } }, domainValidation = "" });
        await Static("workflow/static/case-types", "COMPLAINT", new { caseTypeCode = "COMPLAINT", family = "COMPLAINT", processCode = "COMPLAINT", linkTypes = new[] { "POLICY", "CLAIM" }, requiresCategory = true, reviewCaseTypeCode = "COMPLAINT_REVIEW", appealRoute = "PPR_NFO", ombudSchemeCodes = Array.Empty<string>(), portalAudiences = new[] { "CUSTOMER", "BROKER" } });
        foreach (var (step, duration) in new[] { ("ACKNOWLEDGE", "P2D"), ("RESOLVE", "P42D") })
        {
            await Static("workflow/static/case-timelines", $"COMPLAINT-{step}", new { caseTypeCode = "COMPLAINT", step, duration, basis = "CALENDAR", extensionAllowed = false });
        }

        // In force from before the oldest sample policy: the migrated Life policy began a year ago, and analytics and reinsurance read the frequency on its
        // inception date (BILLING_FREQUENCY_NOT_IN_FORCE MONTHLY parked both while it began on the seed's day).
        await Static("billing/static/billing-frequencies", "MONTHLY", new { label = "Monthly", periodsPerYear = 12, effectiveFrom = "2020-01-01" });
        await Static("billing/static/collection-methods", "DEBIT_ORDER", new { methodCode = "DEBIT_ORDER", paymentMethod = "DEBIT_ORDER", leadTime = "P2D" });
        await Static("billing/static/document-numbering-schemes", "INV", new { documentType = "INVOICE", prefix = "INV", sequenceLength = 8, resetRule = "NEVER" });
        await Static("billing/static/arrears-ageing-buckets", "B1", new { bucketCode = "B1", daysFrom = 1, daysTo = 30, action = "REMINDER" });
        await Static("billing/static/arrears-ageing-buckets", "B2", new { bucketCode = "B2", daysFrom = 31, daysTo = 9999, action = "LAPSE" });
        foreach (var (method, direction) in new[] { ("DEBIT_ORDER", "COLLECT"), ("EFT", "PAY") })
        {
            await Static("payments/static/payment-methods", method, new { methodCode = method, direction, currencies = new[] { "ZAR" }, countries = new[] { "ZA" } });
        }

        await Static("payments/static/payment-provider-and-bank-register", "SIMULATOR", new { providerCode = "SIMULATOR", type = "PAYMENT_GATEWAY", supportedMethods = new[] { "DEBIT_ORDER", "EFT" }, credentialRef = "vault:simulator" });
        await Static("payments/static/payment-status-mappings", "SIM-PAID", new { providerCode = "SIMULATOR", providerStatus = "PAID", platformStatus = "SUCCEEDED", final = true });
        await Static("claims-framework/static/claim-numbering-schemes", "CLM", new { domain = "GENERAL", prefix = "CLM", sequenceLength = 8 });
        await Static("claims-framework/static/reserve-types", "INDEMNITY", new { category = "INDEMNITY", postingRule = "CLAIM_RESERVE_UP" });
        foreach (var account in new[] { ("1100", "ASSET", "Premium receivable"), ("1200", "ASSET", "Bank"), ("2100", "LIABILITY", "Claims reserve"), ("4000", "INCOME", "Premium"), ("5000", "EXPENSE", "Claims") })
        {
            if (account.Item1 != "1100")
            {
                await Static("finance/static/chart-of-accounts-subledger", $"ACC-{account.Item1}", new { accountCode = account.Item1, name = account.Item3 + " (sample)", type = account.Item2, glAccount = account.Item1, status = "ACTIVE" });
            }
        }

        var rule = 0;
        foreach (var (type, debit, credit) in new[]
                 {
                     ("PREMIUM_DUE", "1100", "4000"), ("PAYMENT_RECEIVED", "1200", "1100"), ("REFUND_PAID", "1100", "1200"), ("CLAIM_RESERVE_UP", "5000", "2100"), ("CLAIM_RESERVE_DOWN", "2100", "5000"),
                     ("CLAIM_PAID", "2100", "1200"), ("CLAIM_PAID_REVERSED", "1200", "2100"), ("RECOVERY_RAISED", "1100", "2100"), ("RECOVERY_OFFSET", "1200", "1100"),
                 })
        {
            await Static("finance/static/posting-rules", $"PR-{++rule}", new { ruleCode = $"PR-{rule}", transactionType = type, debitAccount = debit, creditAccount = credit });
        }

        // The rows follow the templates' Approves (Ade, 25 November 2026): claim payments are the claims manager's and the finance manager's, not the finance
        // officer's, and refunds the finance manager's (ClaimConfiguration).
        foreach (var (type, role, limit) in new[] { ("CLAIM_SETTLEMENT", "CLAIMS_MANAGER", 250_000m), ("LIFE_CLAIM", "CLAIMS_MANAGER", 500_000m), ("CLAIM_PAYMENT", "CLAIMS_MANAGER", 100_000m), ("CLAIM_PAYMENT", "FINANCE_MANAGER", 100_000m), ("PAYOUT_RELEASE", "FINANCE_MANAGER", 5_000_000m), ("COMMISSION_STATEMENT", "FINANCE_MANAGER", 5_000_000m),
                     ("PAYOUT_RETRY", "FINANCE_MANAGER", 5_000_000m), ("COMMISSION_CLAWBACK_INVOICE", "FINANCE_MANAGER", 5_000_000m),
                     ("CREDIT_NOTE", "FINANCE_MANAGER", 250_000m), ("DEAD_LETTER_DISCARD", "FINANCE_MANAGER", 1m), // DE-008, OQ-062 (Ade, 24 November 2026)
                     // DE-002 (Ade, 24 November 2026): the Health approvals no template could approve, at the credit note's and the settlement's sample limits.
                     ("PROVIDER_CREDIT_NOTE", "FINANCE_MANAGER", 250_000m), ("PROVIDER_RECOVERY_WRITE_OFF", "FINANCE_MANAGER", 250_000m),
                     ("PROVIDER_RECOVERY_FINDING", "HEALTH_CLAIMS_ASSESSOR", 250_000m),
                     // PAY-006 (OQ-233): a payment's reversal, the finance manager's, as the template names it, at the payout release's sample limit.
                     ("PAYMENT_REVERSAL", "FINANCE_MANAGER", 5_000_000m) })
        {
            await Static("workflow/static/delegation-and-approval-authority", $"AUTH-{type}-{role}", new { roleCode = role, transactionType = type, limitValue = limit, delegationAllowed = false, currency = "ZAR" });
        }

        // DE-002 (Ade, 24 November 2026): approvals with no amount, as the other such types (a limit of 0). OQ-201 (Ade, 26 November 2026): the disclosure
        // setting's change, raised on every tenant, is the compliance officer's to approve.
        // CLM-011 (OQ-232 slice 4): a claim's reopen, the claims manager's, as the template names it.
        foreach (var (type, role) in new[] { ("GENERAL_NON_RENEWAL", "GENERAL_UNDERWRITER"), ("PARTY_MATCH_RESOLUTION", "DATA_PROTECTION_OFFICER"),
                     ("DISCLOSURE_SETTING_CHANGE", "COMPLIANCE_OFFICER"), ("CLAIM_REOPEN", "CLAIMS_MANAGER") })
        {
            await Static("workflow/static/delegation-and-approval-authority", $"AUTH-{type}-{role}", new { roleCode = role, transactionType = type, limitValue = 0m, delegationAllowed = false });
        }

        await Static("party/static/due-diligence-settings", "GATES", new { gatesEnabled = true, adverseMediaEnabled = false });
        foreach (var (partner, type) in new[] { ("OFT-SCR", "SCREENING"), ("OFT-IDV", "IDENTITY_VERIFICATION") })
        {
            await Static("integration/static/partner-register", partner, new { partnerCode = partner, partnerType = type, legalName = $"{type} (stub)", status = "ACTIVE" });
        }
        foreach (var type in new[] { "CASE_ACKNOWLEDGED", "CASE_UPDATE", "CASE_DECISION" })
        {
            await Static("communications/static/notification-types", $"NT-{type}", new { typeCode = type, category = "SERVICE", channels = new[] { "EMAIL" }, portalVisible = true });
            await Static("communications/static/notification-templates", $"NTT-{type}", new { typeCode = type, channel = "EMAIL", language = "en", subject = "Case {case_number}", body = "Case {case_number} (sample)." });
        }

        // Every other notice the platform sends, by email (Ade, 18 November 2026), each with a sample English template naming one business reference.
        foreach (var (type, reference) in NoticeTypes)
        {
            await Static("communications/static/notification-types", $"NT-{type}", new { typeCode = type, category = "SERVICE", channels = new[] { "EMAIL" }, portalVisible = true });
            await Static("communications/static/notification-templates", $"NTT-{type}", new { typeCode = type, channel = "EMAIL", language = "en", subject = $"{{{reference}}} (sample)", body = $"A sample {type} notice about {{{reference}}}." });
        }

        // WFL-007 (OQ-232 slice 2; Ade, 2 January 2027): the approval emails to approvers and requesters, staff notices by email, with default English and
        // French templates (the French an AI draft until reviewed). Business references only: the approval's type, record type, level and decision.
        foreach (var (type, en, fr) in ApprovalNoticeTemplates)
        {
            await Static("communications/static/notification-types", $"NT-{type}", new { typeCode = type, category = "SERVICE", channels = new[] { "EMAIL" }, portalVisible = false });
            await Static("communications/static/notification-templates", $"NTT-{type}", new { typeCode = type, channel = "EMAIL", language = "en", subject = en.Subject, body = en.Body });
            await Static("communications/static/notification-templates", $"NTT-{type}-FR", new { typeCode = type, channel = "EMAIL", language = "fr", subject = fr.Subject, body = fr.Body });
        }

        // The stand-in email provider: the platform's stub channel, which records a message and sends nothing (OQ-088). Sample tenants only; a live tenant names its own.
        await Static("communications/static/channel-providers", "OFT-EMAIL", new { channel = "EMAIL", providerCode = "STUB", senderIdentity = "OFTZA sample (stub, sends nothing)", enabled = true });

        await Static("finance/static/gl-export-layouts", "GL", new { layoutCode = "GL", targetSystem = "SAMPLE", format = "CSV", schedule = "MONTHLY" });
        foreach (var point in new[] { "QUOTE", "ISSUE", "RENEWAL", "CLAIM" })
        {
            await Static("integration/static/disclosure-and-notice-texts", $"DISC-{point}", new { noticeType = "POLICY_TERMS", jurisdiction = "ZA", language = "en", text = "Invented sample terms, not legal wording.", textVersion = 1, displayPoint = point });
        }
    }

    /// <summary>The platform's notices other than the case ones, each with a business reference its template may merge (MergeFields).</summary>
    public static readonly (string Type, string Reference)[] NoticeTypes =
    [
        ("PAYMENT_REMINDER", "account_number"), ("PAYMENT_FINAL_NOTICE", "account_number"), ("RENEWAL_INVITATION", "policy_number"), ("RENEWAL_REMINDER", "policy_number"),
        ("CLAIM_STATUS", "claim_number"), ("HEALTH_CLAIM_DECISION", "claim_number"), ("PREAUTH_DECISION", "auth_number"), ("CLAIM_DECISION_RIGHTS", "claim_number"),
        ("GRACE_NOTICE", "policy_number"), ("NON_PAYMENT_CANCELLATION", "policy_number"), ("CONTRIBUTION_SUSPENSION", "member_number"), ("SCHEME_RENEWAL_NOTICE", "scheme_number"),
        ("NON_RENEWAL_NOTICE", "policy_number"), ("BROKER_CHANGE_NOTICE", "policy_number"), ("PROVIDER_RECOVERY_NOTICE", "recovery_number"),
        ("RECEIPT_NOTICE", "receipt_number"), // BIL-005 (OQ-233)
        ("CANCELLATION_NOTICE", "policy_number"), // DOC-008 (OQ-237)
    ];

    /// <summary>
    /// WFL-007 (OQ-232 slice 2): the approval emails' default templates, English and French (AI draft, to be reviewed with the other French). Merge fields:
    /// approval_type, record_type, level, required_levels and decision.
    /// </summary>
    public static readonly (string Type, (string Subject, string Body) En, (string Subject, string Body) Fr)[] ApprovalNoticeTemplates =
    [
        ("APPROVAL_REQUESTED",
            ("Approval waiting for you: {approval_type}", "An approval of type {approval_type} ({record_type}) is waiting for your decision at level {level} of {required_levels}. Open your approvals in OFTSure UIP to decide it."),
            ("Approbation en attente : {approval_type}", "Une approbation de type {approval_type} ({record_type}) attend votre décision au niveau {level} sur {required_levels}. Ouvrez vos approbations dans OFTSure UIP pour la traiter.")),
        ("APPROVAL_LEVEL_DECIDED",
            ("Your request: level {level} of {required_levels} approved", "Level {level} of {required_levels} of your request for approval ({approval_type}, {record_type}) was approved. It now waits for the next level."),
            ("Votre demande : niveau {level} sur {required_levels} approuvé", "Le niveau {level} sur {required_levels} de votre demande d'approbation ({approval_type}, {record_type}) a été approuvé. Elle attend maintenant le niveau suivant.")),
        ("APPROVAL_DECIDED",
            ("Your request was decided: {decision}", "Your request for approval ({approval_type}, {record_type}) was decided: {decision}. Open your requests in OFTSure UIP to see the decision and its reason."),
            ("Votre demande a été traitée : {decision}", "Votre demande d'approbation ({approval_type}, {record_type}) a été traitée : {decision}. Ouvrez vos demandes dans OFTSure UIP pour voir la décision et son motif.")),
    ];

    /// <summary>A static row by the book: a draft, submitted, approved by the checker, then put in force. A row already there is left as it is.</summary>
    private Task Static(string route, string code, object fields) => Static(_maker, _checker, route, code, fields);

    /// <param name="newVersion">The code exists and this is its next version (roles-prune's end-dated version): drafted even though versions exist.</param>
    private async Task Static(Persona maker, Persona checker, string route, string code, object fields, string keyScope = TenantCode, bool newVersion = false,
        string reason = Reason)
    {
        var path = $"/api/v1/{route}";
        var row = $"{path}/{Uri.EscapeDataString(code)}/versions";
        if (newVersion || !await maker.Exists(row) || (await maker.Send(HttpMethod.Get, row)).GetArrayLength() == 0)
        {
            var body = JsonSerializer.SerializeToElement(fields, JsonSerializerOptions.Web).EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value);
            SampleTranslations.AddLabels(route, code, body);
            body["code"] = code;
            body["changeReason"] = reason;
            await maker.Send(HttpMethod.Post, path, body, key: $"{keyScope}:{route}:{code}");
        }

        // Each pass moves the newest version on from wherever an earlier run left it: draft, submitted, approved. A tier 3 row moves on by itself.
        for (var pass = 0; pass < 6; pass++)
        {
            await context.Settle();
            var state = Newest(await maker.Send(HttpMethod.Get, row));
            var version = $"{row}/{state.GetProperty("version").GetInt32()}";
            var etag = $"\"{state.GetProperty("rowVersion").GetInt64()}\"";
            switch (state.GetProperty("recordStatus").GetString())
            {
                case "DRAFT":
                    await maker.Send(HttpMethod.Post, $"{version}/submit", ifMatch: etag, idempotent: false);
                    break;
                case "SUBMITTED" or "PENDING_APPROVAL" when newVersion:
                    // A later version (roles-prune): decided in Workflow by its change request, as an import's is (the version route's approve found
                    // nothing for it in the integration test).
                    await Approve(checker, state.GetProperty("changeRequestId").GetGuid(), $"approving {route}/{code} version {state.GetProperty("version").GetInt32()}",
                        async () => Newest(await maker.Send(HttpMethod.Get, row)).GetProperty("recordStatus").GetString() is "SUBMITTED" or "PENDING_APPROVAL");
                    break;
                case "SUBMITTED" or "PENDING_APPROVAL":
                    await Until($"approving {route}/{code} version {state.GetProperty("version").GetInt32()}", async () =>
                    {
                        try
                        {
                            await checker.Send(HttpMethod.Post, $"{version}/approve", idempotent: false);
                            return true;
                        }
                        catch (SeedRefusedException refused) when (refused.Status == HttpStatusCode.NotFound)
                        {
                            // Not recorded yet, or decided meanwhile (an earlier run's approval): the row says which.
                            return Newest(await maker.Send(HttpMethod.Get, row)).GetProperty("recordStatus").GetString() is not ("SUBMITTED" or "PENDING_APPROVAL");
                        }
                    });
                    break;
                case "APPROVED" or "VALIDATED":
                    await maker.Send(HttpMethod.Post, $"{version}/activate", ifMatch: etag, idempotent: false);
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>A code's newest version: the versions list is oldest first (StaticDataService.Versions orders by version), and a code that already has
    /// versions moves on by its newest (roles-prune's end-dated version; before, the seed's codes had one version only).</summary>
    private static JsonElement Newest(JsonElement versions) => versions[versions.GetArrayLength() - 1];
}
