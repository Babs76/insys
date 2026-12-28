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
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Insys.Seed;

// Usage: dotnet run --project tools/Insys.Seed -- --api http://localhost:5000 --signing-key <Authentication:DevelopmentSigningKey> --issuer <issuer> --operator-tenant <id> --platform-1 <subject> --platform-2 <subject>
// It signs its personas' tokens with the development key, which the API accepts only in Development and Testing, so it can't run against production.
// --upgrade-check true (with --platform-1 only, no --platform-2): the upgrade check, read only (UpgradeCheck.cs).
// --accounts true also makes the INSYS Preview's generic accounts; with Keycloak, their new passwords go to stdout as JSON, and nothing else does.
// Or, where the API takes only Keycloak's tokens: --api <url> --keycloak-url <url> [--keycloak-realm insys] --keycloak-admin <master realm admin> --operator-tenant <id>
// --platform-1 <Keycloak username> --platform-2 <Keycloak username>, with the admin's password in INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD (never on the command line).
var options = new Dictionary<string, string>(StringComparer.Ordinal);
for (var i = 0; i < args.Length - 1; i += 2)
{
    options[args[i].TrimStart('-')] = args[i + 1];
}

// --upgrade-check true: the upgrade check (UpgradeCheck, Ade, 26 November 2026), read only through the API as --platform-1, and nothing else. Its report
// goes to stdout; it exits 0 when every tenant checked can decide each approval type it can raise, 1 when some can't, 3 when the API couldn't be read.
// In Keycloak it signs in by impersonation: no password or other credential is changed on any account, and no client is enabled (Ade, 26 November 2026).
var upgradeCheck = options.GetValueOrDefault("upgrade-check") == "true";
// --segregation-conflicts true: OFTZA's segregation-of-duties conflicts, read only through the API as its first administrator (SegregationRead.cs;
// Ade, 28 November 2026), signing in by impersonation as the upgrade check does. Its report goes to stdout: rules and functions, never a user.
var segregationRead = options.GetValueOrDefault("segregation-conflicts") == "true";
// --reports-access true --environment <the API's ASPNETCORE_ENVIRONMENT>: the Preview's reports-access (ReportsAccess.cs; Ade, 29 November 2026). It adds
// only the report functions and catalogue rows OFTZA lacks, through the API, a maker and a different checker for each; it refuses unless the environment
// is Preview. In Keycloak it signs in by impersonation, as the upgrade check does: no password or other credential is changed, and no client is enabled.
var reportsAccess = options.GetValueOrDefault("reports-access") == "true";
// --french-oftza true --environment <env>: the Preview's french-oftza (FrenchOftza.cs, French plan step 5; Ade, 2 December 2026): OFTZA in English and
// French only, English the default, and its report names in French, through the API, a maker and a different checker for each; by impersonation.
var frenchOftza = options.GetValueOrDefault("french-oftza") == "true";
// --reports-menu true: read only, for verify: each of the four report roles' Preview account sees Reports in its menu and its catalogue's reports.
var reportsMenu = options.GetValueOrDefault("reports-menu") == "true";
// --roles-diff true: read only: for each OFTZA role with a template, what its template holds now that it lacks, and what it holds beyond (RolesDiff.cs).
var rolesDiff = options.GetValueOrDefault("roles-diff") == "true";
// --roles-sync true --environment <env> --expected <n>: the Preview's roles-sync (RolesDiff.cs): adds every function OFTZA's roles lack against their
// templates, the approved count only; by impersonation, as reports-access.
var rolesSync = options.GetValueOrDefault("roles-sync") == "true";
// --roles-prune true --environment <env> --expected <n>: the Preview's roles-prune (RolesDiff.cs, DE-058): ends the data-subject request functions the
// seven roles hold beyond their templates; by impersonation.
var rolesPrune = options.GetValueOrDefault("roles-prune") == "true";
var readOnly = upgradeCheck || segregationRead || reportsMenu || rolesDiff;
var impersonate = readOnly || reportsAccess || frenchOftza || rolesSync || rolesPrune;
var keycloak = options.TryGetValue("keycloak-url", out var keycloakUrl)
    ? new KeycloakSignIn(new HttpClient { BaseAddress = new Uri(keycloakUrl.TrimEnd('/') + "/") }, options.GetValueOrDefault("keycloak-realm", "insys"), options["keycloak-admin"],
        Environment.GetEnvironmentVariable("INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD") ?? throw new InvalidOperationException("Set INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD."),
        KeycloakSignIn.ModeFor(impersonate))
    : null;
foreach (var required in (keycloak is null ? new[] { "api", "signing-key", "issuer", "operator-tenant", "platform-1", "platform-2" } : ["api", "keycloak-admin", "operator-tenant", "platform-1", "platform-2"])
             .Where(r => !impersonate || r != "platform-2"))
{
    if (!options.ContainsKey(required))
    {
        Console.Error.WriteLine($"--{required} is required.");
        return 2;
    }
}

Persona As(Guid tenant, string subject)
{
    if (keycloak is not null)
    {
        // The platform's users are named as they are in Keycloak; a tenant's carry its code.
        var username = tenant == Guid.Parse(options["operator-tenant"]) ? subject : KeycloakSignIn.Username(OftzaSeed.TenantCode, subject);
        return new Persona(new HttpClient(keycloak.For(username)) { BaseAddress = new Uri(options["api"]) }) { Settle = Settle };
    }

    var client = new HttpClient { BaseAddress = new Uri(options["api"]) };
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(tenant, subject));
    return new Persona(client) { Settle = Settle };
}

string Token(Guid tenant, string subject)
{
    static string Part(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var unsigned = Part(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" })) + "."
        + Part(JsonSerializer.SerializeToUtf8Bytes(new { iss = options["issuer"], aud = "insys-core-api", sub = subject, tenant_id = tenant.ToString(), azp = "insys-web", nbf = now - 60, iat = now, exp = now + 7200 }));
    return unsigned + "." + Part(HMACSHA256.HashData(Encoding.UTF8.GetBytes(options["signing-key"]), Encoding.ASCII.GetBytes(unsigned)));
}

// A deployment's API relays its outbox itself, so the seed settles as the tests' DrainOutbox does: until /health's outbox-lag check says no
// event is pending. A fixed 3 s was too short for a slow relay (rotate-passwords run 41937659695: a checker's 404, and a rehearsal's 403 on
// a grant not yet applied). At most 30 s, so an event stuck elsewhere doesn't hold every step; a checker's own wait is longer (PendingWaitSeconds).
var health = new HttpClient { BaseAddress = new Uri(options["api"]), Timeout = TimeSpan.FromSeconds(10) };
var settles = 0;
async Task Settle()
{
    var deadline = DateTime.UtcNow.AddSeconds(30);
    string last = "no answer";
    settles++;
    while (DateTime.UtcNow < deadline)
    {
        try
        {
            using var response = await health.GetAsync("/health");   // 503 while a check is unhealthy, with the same body
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var lag = body.RootElement.GetProperty("checks").GetProperty("outbox-lag").GetProperty("data");
            if (lag.GetProperty("pending").GetInt32() == 0)
            {
                return;
            }

            last = $"{lag.GetProperty("pending").GetInt32()} pending, the oldest in {lag.GetProperty("slowestOutbox").GetString()} ({lag.GetProperty("lagSeconds").GetDouble():0}s)";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // No answer, or not the shape expected: wait as before.
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
    }

    // Counts and an outbox's name only: why a step waited its whole 30 s (batch 6: the seed against a deployed API was slow).
    Console.Error.WriteLine($"seed: settle {settles} waited 30s: {last}");
}

if (readOnly)
{
    try
    {
        var operatorId = Guid.Parse(options["operator-tenant"]);
        if (rolesDiff)
        {
            var platform = As(operatorId, options["platform-1"]);
            return await new OftzaSeed(new SeedContext(platform, platform, As, Settle, OwnRealm: keycloak is not null)).RolesDiff(Console.Out, Console.Error);
        }

        if (reportsMenu)
        {
            var platform = As(operatorId, options["platform-1"]);
            return await new OftzaSeed(new SeedContext(platform, platform, As, Settle, OwnRealm: keycloak is not null))
                .ReportsMenu(OftzaSeed.ReportMenuUsers, Console.Out, Console.Error);
        }

        return upgradeCheck
            ? await UpgradeCheck.RunAndReport(As(operatorId, options["platform-1"]), operatorId, Console.Out, Console.Error)
            : await SegregationRead.RunAndReport(As(operatorId, options["platform-1"]), tenant => As(tenant, OftzaSeed.FirstAdministrator), Console.Out, Console.Error);
    }
    catch (Exception e) when (e is SeedRefusedException or HttpRequestException)
    {
        Console.Error.WriteLine($"{(upgradeCheck ? "upgrade-check" : reportsMenu ? "reports-menu" : rolesDiff ? "roles-diff" : "segregation-conflicts")}: unread: {e.Message}");   // Keycloak's answer, never the request
        return UpgradeCheck.Unread;
    }
    finally
    {
        if (keycloak is not null)
        {
            // Only the sessions its impersonation opened; the user's own sign-ins are left alone. One not ended expires with the realm's session idle time.
            try
            {
                await keycloak.EndImpersonations();
            }
            catch (Exception e) when (e is SeedRefusedException or HttpRequestException)
            {
                Console.Error.WriteLine($"{(upgradeCheck ? "upgrade-check" : "segregation-conflicts")}: the impersonated session wasn't ended: {e.Message}");
            }
        }
    }
}

if (rolesSync || rolesPrune)
{
    var operatorId = Guid.Parse(options["operator-tenant"]);
    var platform = As(operatorId, options["platform-1"]);
    var sync = new OftzaSeed(new SeedContext(platform, platform, As, Settle, OwnRealm: keycloak is not null, Progress: line => Console.Error.WriteLine(line)));
    try
    {
        var environment = options.GetValueOrDefault("environment", "");
        var expected = int.Parse(options.GetValueOrDefault("expected", "-1"), System.Globalization.CultureInfo.InvariantCulture);
        return rolesPrune
            ? await sync.RolesPrune(environment, expected, Console.Out, Console.Error)
            : await sync.RolesSync(environment, expected, Console.Out, Console.Error);
    }
    finally
    {
        if (keycloak is not null)
        {
            try
            {
                await keycloak.EndImpersonations();
            }
            catch (Exception e) when (e is SeedRefusedException or HttpRequestException)
            {
                Console.Error.WriteLine($"{(rolesPrune ? "roles-prune" : "roles-sync")}: an impersonated session wasn't ended: {e.Message}");
            }
        }
    }
}

if (frenchOftza)
{
    var operatorId = Guid.Parse(options["operator-tenant"]);
    var platform = As(operatorId, options["platform-1"]);
    var french = new OftzaSeed(new SeedContext(platform, platform, As, Settle, OwnRealm: keycloak is not null, Progress: line => Console.Error.WriteLine(line)));
    try
    {
        return await french.FrenchOftza(options.GetValueOrDefault("environment", ""), options.GetValueOrDefault("compliance-maker", "compl01"),
            options.GetValueOrDefault("compliance-checker", "compl02"), Console.Out, Console.Error);
    }
    finally
    {
        if (keycloak is not null)
        {
            try
            {
                await keycloak.EndImpersonations();
            }
            catch (Exception e) when (e is SeedRefusedException or HttpRequestException)
            {
                Console.Error.WriteLine($"french-oftza: an impersonated session wasn't ended: {e.Message}");
            }
        }
    }
}

if (reportsAccess)
{
    var operatorId = Guid.Parse(options["operator-tenant"]);
    var platform = As(operatorId, options["platform-1"]);
    var access = new OftzaSeed(new SeedContext(platform, platform, As, Settle, OwnRealm: keycloak is not null, Progress: line => Console.Error.WriteLine(line)));
    try
    {
        return await access.ReportsAccess(options.GetValueOrDefault("environment", ""), options.GetValueOrDefault("compliance-maker", "compl01"),
            options.GetValueOrDefault("compliance-checker", "compl02"), Console.Out, Console.Error);
    }
    finally
    {
        if (keycloak is not null)
        {
            try
            {
                await keycloak.EndImpersonations();
            }
            catch (Exception e) when (e is SeedRefusedException or HttpRequestException)
            {
                Console.Error.WriteLine($"reports-access: an impersonated session wasn't ended: {e.Message}");
            }
        }
    }
}

// --only administrators: the tenant and its two first administrators, each signed in and reading /identity/me, and nothing after (the deployment
// smoke test, batch 6 (a)). --only personas: the tenant, its administrators, roles, configuration and personas, and nothing after.
var only = options.GetValueOrDefault("only");
if (only is not null and not ("administrators" or "personas"))
{
    Console.Error.WriteLine("--only takes administrators or personas, or is left out for the whole seed.");
    return 2;
}

if (only is not null && options.ContainsKey("accounts"))
{
    Console.Error.WriteLine("--accounts needs the whole seed: its portal accounts link to sample parties.");
    return 2;
}

var operatorTenant = Guid.Parse(options["operator-tenant"]);
var seed = new OftzaSeed(new SeedContext(As(operatorTenant, options["platform-1"]), As(operatorTenant, options["platform-2"]), As, Settle, OwnRealm: keycloak is not null, Accounts: options.ContainsKey("accounts"),
    Only: only, Progress: line => Console.Error.WriteLine(line)));
if (keycloak is not null)
{
    await keycloak.Start();
}

try
{
    await seed.Run();
}
catch (SeedRefusedException refused)
{
    Console.Error.WriteLine(refused.Message);
    return 1;
}
finally
{
    if (keycloak is not null)
    {
        await keycloak.Stop();
    }
}

// With --accounts true and Keycloak: each generic account's new password, as JSON on stdout and nowhere else, for the caller to encrypt at once.
if (keycloak is not null && options.ContainsKey("accounts"))
{
    var passwords = new List<object>();
    foreach (var (username, role) in OftzaSeed.PreviewAccounts)
    {
        // signIn: exactly what to type at the sign-in page, the tenant's code included; displayName: what INSYS shows for the account.
        var signIn = KeycloakSignIn.Username(OftzaSeed.TenantCode, username);
        passwords.Add(new { signIn, displayName = OftzaSeed.DisplayName(role), username, role, password = await keycloak.SetPassword(signIn) });
        if (OftzaSeed.SetUpTotpAtFirstSignIn.Contains(username))
        {
            await keycloak.RequireTotpSetUp(signIn);   // after the password, which clears required actions
        }
    }

    foreach (var (username, role) in OftzaSeed.OperatorAccounts)
    {
        var signIn = KeycloakSignIn.Username(OftzaSeed.OperatorTenantCode, username);
        passwords.Add(new { signIn, displayName = OftzaSeed.DisplayName(role), username, role, password = await keycloak.SetPassword(signIn) });
    }

    Console.Out.WriteLine(JsonSerializer.Serialize(new { tenant = OftzaSeed.TenantCode, accounts = passwords }));
    Console.Error.WriteLine($"{OftzaSeed.TenantCode}: {seed.TenantId}, with its {passwords.Count} accounts.");
    return 0;
}

Console.WriteLine(only is null ? $"{OftzaSeed.TenantCode}: {seed.TenantId}. Active, with its sample records." : $"{OftzaSeed.TenantCode}: {seed.TenantId}, with its {only} only (--only {only}).");
return 0;
