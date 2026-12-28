/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Testing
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
using System.Text;
using System.Text.Json;
using Insys.BuildingBlocks.Api.Functions;

namespace Insys.Testing;

/// <summary>
/// Generates db/migrations/R__function_catalogue.sql (ADR-026) from the code: the taxonomy (BusinessTaxonomy) and every
/// function the modules declare, with the permissions their operations require, as the router built them. Read it only
/// after a host has built its endpoints. A function that changed gets a new version from the day the script runs, one
/// removed is closed; nothing is updated in place (SDM-002). Then the roles, SoD rules and channel rows still holding
/// permissions are converted (iam.adopt_function_catalogue, idempotent).
/// </summary>
public static class FunctionCatalogueSeed
{
    private const string FirstDay = "DATE '2026-10-01'";

    public static string FilePath => Path.Combine(RepositoryPaths.Migrations, "R__function_catalogue.sql");

    public static string Generate()
    {
        var functions = FunctionRegistry.All();
        var unknown = functions.Select(f => f.Function.SubDomain).Distinct().Except(BusinessTaxonomy.SubDomains(functions.Select(f => f.Function.SubDomain))
            .Select(d => d.Code)).ToList();
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException($"Functions name sub-domains the taxonomy does not have: {string.Join(", ", unknown)}");
        }

        var s = new StringBuilder(SourceHeader.Render("Migrations"));
        s.Append("""
            -- =====================================================================
            -- GENERATED from the code's function declarations and BusinessTaxonomy; do not edit.
            -- Regenerate with: INSYS_UPDATE_SNAPSHOTS=1 dotnet test --filter-class "*FunctionCatalogueTests"
            -- Repeatable script: the migration runner re-runs it when its content changes.
            -- New codes are added as version 1 from 1 October 2026, global and ACTIVE. A row that changed gets a new
            -- version from today and the old one is closed; a code no longer declared is closed (SDM-002).
            -- Then iam.adopt_function_catalogue() converts what still holds permissions (ADR-026 §7).
            -- =====================================================================

            """);

        var translations = CatalogueTranslations.Load();
        Table(s, "iam.ref_business_domains", ["domain_code", "icon"], BusinessTaxonomy.Domains.Select(d =>
            new Row(d.Code, translations.Labels("domain:" + d.Code, d.Label), d.Order, [Text(d.Code), Text(d.Icon)])));
        Table(s, "iam.ref_business_sub_domains", ["sub_domain_code", "domain_code", "icon"],
            BusinessTaxonomy.SubDomains(functions.Select(f => f.Function.SubDomain)).Select(d =>
                new Row(d.Code, translations.Labels("sub-domain:" + d.Code, d.Label), d.Order, [Text(d.Code), Text(d.DomainCode), Text(d.Icon)])));
        Table(s, "iam.ref_function_catalogue",
            ["function_code", "sub_domain_code", "process_area", "interaction_type", "function_kind", "parent_function_code", "audiences", "route_key",
             "required_permissions", "required_feature", "privileged", "allowed_while_onboarding"],
            functions.Select(f => new Row(f.Function.Code, translations.Labels("function:" + f.Function.Code, Label(f.Function)), f.Order,
            [
                Text(f.Function.Code), Text(f.Function.SubDomain), Text(f.Function.ProcessArea), Text(f.Function.InteractionType),
                Text(f.Function.Kind.ToString().ToUpperInvariant()), Text(f.Function.Parent), Array(f.Function.Audiences), Text(f.Function.RouteKey),
                Array(f.Permissions), Text(f.Function.Feature), Bool(f.Function.Privileged), Bool(f.AllowedWhileOnboarding),
            ])));

        s.Append("SELECT iam.adopt_function_catalogue();\n");
        translations.ThrowIfUnused();
        return s.ToString();
    }

    /// <summary>A row: its code, its labels by language (English first, then each translation of that English), its order and its other columns.</summary>
    private sealed record Row(string Code, IReadOnlyDictionary<string, string> Labels, int Order, IReadOnlyList<string> Values);

    private static void Table(StringBuilder s, string table, IReadOnlyList<string> columns, IEnumerable<Row> rows)
    {
        var temp = "release_" + table[(table.IndexOf('.') + 1)..];
        var all = string.Join(", ", columns);
        var compared = string.Join(", ", columns.Select(c => "r." + c));
        var current = string.Join(", ", columns.Select(c => "c." + c));
        s.Append($"-- {table}\n");
        s.Append($"DROP TABLE IF EXISTS pg_temp.{temp};\n");
        s.Append($"CREATE TEMP TABLE {temp} AS SELECT code, labels, sort_order, {all} FROM {table} WITH NO DATA;\n");
        s.Append($"INSERT INTO {temp} (code, labels, sort_order, {all}) VALUES\n");
        s.Append(string.Join(",\n", rows.Select(r =>
            $"  ({Text(r.Code)}, {Text(JsonSerializer.Serialize(r.Labels))}::jsonb, {r.Order}, {string.Join(", ", r.Values)})")));
        s.Append(";\n");
        s.Append($"""
            UPDATE {table} c
               SET effective_to = CASE WHEN c.effective_from < current_date THEN current_date END,
                   record_status = CASE WHEN c.effective_from < current_date THEN c.record_status ELSE 'RETIRED' END
             WHERE c.tenant_id IS NULL AND c.record_status = 'ACTIVE' AND c.effective_to IS NULL
               AND NOT EXISTS (SELECT 1 FROM {temp} r WHERE r.code = c.code
                               AND ROW(r.labels, r.sort_order, {compared}) IS NOT DISTINCT FROM ROW(c.labels, c.sort_order, {current}));
            INSERT INTO {table} (tenant_id, code, version, effective_from, record_status, record_source, record_class, created_by, approved_at,
                                 approved_by, change_reason, labels, sort_order, {all})
            SELECT NULL, r.code, COALESCE(v.latest, 0) + 1, CASE WHEN v.latest IS NULL THEN {FirstDay} ELSE current_date END, 'ACTIVE', 'insys-core',
                   'PUBLIC', 'migration', now(), 'migration', 'Generated from the code''s declarations (ADR-026)', r.labels, r.sort_order, {compared}
              FROM {temp} r LEFT JOIN (SELECT code, max(version) AS latest FROM {table} WHERE tenant_id IS NULL GROUP BY code) v ON v.code = r.code
             WHERE NOT EXISTS (SELECT 1 FROM {table} c WHERE c.tenant_id IS NULL AND c.code = r.code AND c.record_status = 'ACTIVE' AND c.effective_to IS NULL);
            DROP TABLE pg_temp.{temp};


            """);
    }

    /// <summary>
    /// The English label of a function, written for people, as the navigation names it (BR-009, OQ-100). A static data function's comes from its catalogue module ("Beneficiary management",
    /// "Approve beneficiary management"). Any other's comes from its code, without the portal and module it already sits under, and a verb comes first (PARTY_BANK_ACCOUNT_VERIFY: "Verify bank account").
    /// Other languages come through labels. The business reviews the wording before go-live.
    /// </summary>
    public static string Label(FunctionDeclaration function)
    {
        if (function.Code.StartsWith("SD_", StringComparison.Ordinal))
        {
            var module = SentenceCase(function.ProcessArea);
            if (function.Code.EndsWith("_VIEW", StringComparison.Ordinal))
            {
                return module;
            }

            if (function.Code.EndsWith("_MAINTAIN", StringComparison.Ordinal))
            {
                return "Maintain " + Lower(module);
            }

            if (function.Code.EndsWith("_APPROVE", StringComparison.Ordinal))
            {
                return "Approve " + Lower(module);
            }
        }

        return function.Kind == FunctionKind.Screen && PortalScreens.TryGetValue(function.Code, out var shown) ? shown : Label(function.Code, function.Kind == FunctionKind.Screen);
    }

    /// <summary>
    /// BR-137: a portal screen's label is written for the public, not made from its code ("Your clients", not "Party parties"). The business reviews the
    /// wording before go-live; PortalScreens_AreAllLabelledForThePublic keeps every portal screen here.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> PortalScreens = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["BROKER_PORTAL_BILLING_INVOICES"] = "Your clients' invoices",
        ["BROKER_PORTAL_CASES"] = "Complaints and enquiries",
        ["BROKER_PORTAL_DISCLOSURES"] = "Disclosures to acknowledge",
        ["BROKER_PORTAL_DISTRIBUTION_STATEMENTS"] = "Your commission statements",
        ["BROKER_PORTAL_DOCUMENTS_CONTENT"] = "Open a document",
        ["BROKER_PORTAL_DOCUMENTS_LIST"] = "Your documents",
        ["BROKER_PORTAL_GENERAL_CLAIMS"] = "Your clients' general insurance claims",
        ["BROKER_PORTAL_GENERAL_POLICIES"] = "Your clients' general insurance policies",
        ["BROKER_PORTAL_GENERAL_QUOTES"] = "Your general insurance quotes",
        ["BROKER_PORTAL_GENERAL_RENEWALS"] = "Your clients' renewals",
        ["BROKER_PORTAL_GENERAL_RISK_OBJECTS"] = "Insured items",
        ["BROKER_PORTAL_LIFE_CLAIMS"] = "Your clients' life claims",
        ["BROKER_PORTAL_LIFE_POLICIES"] = "Your clients' life policies",
        ["BROKER_PORTAL_PARTY_PARTIES"] = "Your clients",
        ["CUSTOMER_PORTAL_BILLING_INVOICES"] = "Your invoices",
        ["CUSTOMER_PORTAL_CASES"] = "Your complaints and enquiries",
        ["CUSTOMER_PORTAL_COMMUNICATIONS_DEVICES"] = "Your devices",
        ["CUSTOMER_PORTAL_COMMUNICATIONS_NOTIFICATIONS"] = "Your notifications",
        ["CUSTOMER_PORTAL_COMMUNICATIONS_PREFERENCES"] = "How we contact you",
        ["CUSTOMER_PORTAL_DATA_SUBJECT_REQUESTS"] = "Requests about your personal information",
        ["CUSTOMER_PORTAL_DISCLOSURES"] = "Information to acknowledge",
        ["CUSTOMER_PORTAL_DOCUMENTS_CONTENT"] = "Open a document",
        ["CUSTOMER_PORTAL_DOCUMENTS_LIST"] = "Your documents",
        ["CUSTOMER_PORTAL_GENERAL_CLAIMS"] = "Your general insurance claims",
        ["CUSTOMER_PORTAL_GENERAL_POLICIES"] = "Your general insurance policies",
        ["CUSTOMER_PORTAL_GENERAL_RENEWALS"] = "Your renewals",
        ["CUSTOMER_PORTAL_HEALTH_CHRONIC"] = "Your chronic condition registrations",
        ["CUSTOMER_PORTAL_HEALTH_CLAIMS"] = "Your medical claims",
        ["CUSTOMER_PORTAL_HEALTH_MEMBERSHIPS"] = "Your medical cover",
        ["CUSTOMER_PORTAL_LIFE_CLAIMS"] = "Your life claims",
        ["CUSTOMER_PORTAL_LIFE_POLICIES"] = "Your life policies",
        ["PROVIDER_PORTAL_DISPUTES"] = "Your disputes",
        ["PROVIDER_PORTAL_DOCUMENTS_CONTENT"] = "Open a document",
        ["PROVIDER_PORTAL_DOCUMENTS_LIST"] = "Your documents",
        ["PROVIDER_PORTAL_HEALTH_CHRONIC"] = "Chronic registrations you requested",
        ["PROVIDER_PORTAL_HEALTH_CLAIMS"] = "Your claims",
        ["PROVIDER_PORTAL_HEALTH_CREDIT_NOTES"] = "Your credit notes",
        ["PROVIDER_PORTAL_HEALTH_PREAUTHORISATIONS"] = "Preauthorisations",
        ["PROVIDER_PORTAL_HEALTH_RECOVERIES"] = "Amounts to recover",
        ["PROVIDER_PORTAL_HEALTH_REFERRALS"] = "Referrals",
        ["PROVIDER_PORTAL_HEALTH_REMITTANCES"] = "Your remittances",
    };

    /// <summary>Words after the first in lower case, except acronyms (API, UI): "Integration and API Management" is "Integration and API management".</summary>
    private static string SentenceCase(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select((w, i) => i == 0 || IsAcronym(w) ? w : w.ToLowerInvariant()));
    }

    private static string Lower(string text) => IsAcronym(text.Split(' ')[0]) ? text : char.ToLowerInvariant(text[0]) + text[1..];

    private static bool IsAcronym(string word) => word.Length > 1 && word.All(c => !char.IsLetter(c) || char.IsUpper(c));

    private static readonly string[] Prefixes = ["PROVIDER_PORTAL_", "BROKER_PORTAL_", "CUSTOMER_PORTAL_", "PORTAL_"];

    private static readonly HashSet<string> Modules = new(StringComparer.Ordinal)
    {
        "HEALTH", "GENERAL", "LIFE", "PARTY", "CASE", "CASES", "FINANCE", "PAYMENTS", "CLAIMS", "WORKFLOW", "BILLING", "COMPLIANCE", "PRODUCT", "DOCUMENTS", "REINSURANCE", "COMMUNICATIONS", "DISTRIBUTION",
        "COMMISSION", "IDENTITY", "RATING", "INTEGRATION", "ANALYTICS", "TENANCY", "PLATFORM",
    };

    private static readonly HashSet<string> TrailingVerbs = new(StringComparer.Ordinal)
    {
        "APPROVE", "REJECT", "VERIFY", "UPDATE", "CREATE", "DELETE", "CLOSE", "REOPEN", "RENEW", "WITHDRAW", "CANCEL", "GENERATE", "DELIVER", "SUBMIT", "REVIEW", "READ", "VIEW", "EDIT", "ACTIVATE", "SUSPEND", "RETRY", "DISCARD", "RELEASE", "REVERSE",
        "ASSIGN", "ACKNOWLEDGE", "PUBLISH", "RETIRE", "LINK", "END", "ESCALATE", "RESOLVE",
    };

    private static readonly Dictionary<string, string> Acronyms = new(StringComparer.Ordinal) { ["gl"] = "GL", ["fic"] = "FIC", ["pep"] = "PEP", ["api"] = "API", ["kyc"] = "KYC", ["mfa"] = "MFA", ["sla"] = "SLA", ["ifrs"] = "IFRS", ["vat"] = "VAT" };

    /// <param name="screen">A portal's screen keeps its module word: a portal has General, Life and Health claims side by side.</param>
    public static string Label(string code, bool screen = false)
    {
        var portal = Prefixes.FirstOrDefault(p => code.StartsWith(p, StringComparison.Ordinal));
        var plain = portal is null ? code : code[portal.Length..];
        var tokens = plain.Split('_', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (tokens.Count > 1 && Modules.Contains(tokens[0]) && !(screen && portal is not null))
        {
            tokens.RemoveAt(0);
        }

        if (tokens.Count > 1 && TrailingVerbs.Contains(tokens[^1]) && tokens[0] is not ("COMPLETE" or "REQUEST" or "RECORD" or "RUN" or "PREPARE"))
        {
            tokens.Insert(0, tokens[^1]);
            tokens.RemoveAt(tokens.Count - 1);
        }

        var words = tokens.Select(w => w.ToLowerInvariant()).Select(w => Acronyms.GetValueOrDefault(w, w)).ToList();
        words[0] = char.ToUpperInvariant(words[0][0]) + words[0][1..];
        return string.Join(' ', words);
    }

    private static string Text(string? value) => value is null ? "NULL" : $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";

    private static string Array(IReadOnlyList<string> values) =>
        values.Count == 0 ? "ARRAY[]::text[]" : $"ARRAY[{string.Join(", ", values.Select(Text))}]::text[]";

    private static string Bool(bool value) => value ? "true" : "false";
}
