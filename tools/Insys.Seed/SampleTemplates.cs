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
using System.Text.Json;

namespace Insys.Seed;

/// <summary>
/// The sample tenant's document templates in the layout format (DOC-005; A-001 design note (i)). OQ-235 slice 1 item 3, decided by Ade on 30 December 2026:
/// the seed rewrites them in the new format. Each layout is saved as a template body, and the template is a version naming it; a tenant seeded before
/// layouts gets a new version, approved by the second administrator as every Tier 1 change is (SDM-003). A template already naming a layout is left as it is.
/// The wording is invented sample wording, labelled so.
/// </summary>
public sealed partial class OftzaSeed
{
    private const string TemplatesRoute = "documents/static/document-templates";

    /// <summary>The policy schedule, for every product: the General and the Life parts are optional blocks, so each line prints its own.</summary>
    internal static readonly object ScheduleLayout = Layout("Policy schedule (sample wording)",
    [
        Fields(("Policy number", "{policy_number}"), ("Product", "{product_code} version {product_version}"), ("Currency", "{currency}")),
        Optional(Fields(("Period of insurance", "{period_start} to {period_end}"), ("Annual premium", "{annual_premium}"))),
        Optional(Table("coverages", "No coverages.", ("Coverage", "coverage_code", false), ("Sum insured", "sum_insured", true), ("Annual premium", "premium", true))),
        Optional(Fields(("Inception date", "{inception_date}"), ("Premium", "{premium} {frequency}"), ("Sum assured", "{sum_assured}"))),
        Optional(Table("benefits", "No benefits.", ("Benefit", "benefit_code", false), ("Sum assured", "sum_assured", true), ("Premium", "premium", true),
            ("From", "start_date", false), ("To", "end_date", false))),
        new { type = "TEXT", text = "This schedule is a sample. It forms part of your policy and is read with its wording." },
        new { type = "CLAUSES" },
        new { type = "SIGNATURE", label = "For the insurer" },
    ]);

    internal static readonly string[] ScheduleFields = ["policy_number", "product_code", "product_version", "currency"];

    internal static readonly object CertificateLayout = Layout("Certificate of insurance (sample wording)",
    [
        new { type = "TEXT", text = "This certifies that policy {policy_number} is in force for the period of insurance below." },
        Fields(("Policy number", "{policy_number}"), ("Product", "{product_code}"), ("Period of insurance", "{period_start} to {period_end}")),
        Optional(Table("coverages", "No coverages.", ("Coverage", "coverage_code", false), ("Sum insured", "sum_insured", true))),
        new { type = "SIGNATURE", label = "For the insurer" },
    ]);

    internal static readonly string[] CertificateFields = ["policy_number", "product_code", "period_start", "period_end"];

    internal static readonly object RenewalLayout = Layout("Renewal notice (sample wording)",
    [
        new { type = "TEXT", text = "Your policy {policy_number} ({product_code}) ends on {period_end}. We invite you to renew it." },
        new { type = "TEXT", text = "Contact us or your broker before the end date to renew. This notice is a sample." },
    ]);

    internal static readonly string[] RenewalFields = ["policy_number", "product_code", "period_end"];

    internal static readonly object RemittanceLayout = Layout("Remittance advice (sample wording)",
    [
        Fields(("Payment run", "{run_code}"), ("Provider", "{provider_id}"), ("Released on", "{released_on}")),
        Fields(("Claims paid (gross)", "{gross_amount} {currency}"), ("Less offsets", "{offset_amount} {currency}"), ("Plus repayments", "{repaid_amount} {currency}"),
            ("Amount paid", "{amount} {currency}")),
    ]);

    internal static readonly string[] RemittanceFields = ["run_code", "provider_id", "released_on", "gross_amount", "offset_amount", "repaid_amount", "amount", "currency"];

    /// <summary>
    /// A template in the layout format: the body saved (by a deterministic key, so a rerun gets the same body back), then a version naming it. A tenant whose
    /// newest version names no layout (seeded before layouts) gets a new version from today; one already naming a layout is moved on as any row is.
    /// </summary>
    private async Task LayoutTemplate(string code, string documentType, object layout, string[] mergeFields)
    {
        var versions = $"/api/v1/{TemplatesRoute}/{Uri.EscapeDataString(code)}/versions";
        var existing = await _maker.Exists(versions) ? await _maker.Send(HttpMethod.Get, versions) : default;
        var hasVersions = existing.ValueKind == JsonValueKind.Array && existing.GetArrayLength() > 0;
        if (hasVersions && Newest(existing).GetProperty("bodyRef").GetString() is { } bodyRef && bodyRef.StartsWith("document:", StringComparison.Ordinal))
        {
            await Static(TemplatesRoute, code, new { templateCode = code, language = "en", documentType, bodyRef, mergeFields });
            return;
        }

        // The administrator saves the body (DOCUMENTS_SAVE_TEMPLATE_BODY is the tenant administrator's; the loaders hold only static data functions).
        var saved = await (_adminMaker ?? _maker).Send(HttpMethod.Post, "/api/v1/documents/template-bodies", new { layout }, key: $"{TenantCode}:template-body:{code}:layout-1");
        var body = saved.GetProperty("bodyRef").GetString()!;
        if (!hasVersions)
        {
            await Static(TemplatesRoute, code, new { templateCode = code, language = "en", documentType, bodyRef = body, mergeFields });
            return;
        }

        // A later version can't start before the one in force, nor (Tier 1) before today (SDM-005, SDM-013).
        var from = DateOnly.Parse(Newest(existing).GetProperty("effectiveFrom").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        var start = from < Today ? Today : from.AddDays(1);
        await Static(_maker, _checker, TemplatesRoute, code,
            new { templateCode = code, language = "en", documentType, bodyRef = body, mergeFields, effectiveFrom = start.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) },
            newVersion: true, reason: "The sample templates in the layout format (DOC-005; Ade, 30 December 2026)");
    }

    /// <summary>
    /// A tenant seeded before layouts, whose loading is over: its four templates rewritten in the layout format by its administrators (the loaders' steps that
    /// made them don't run again). A template already naming a layout is left as it is.
    /// </summary>
    private async Task RewriteTemplates()
    {
        if (!_loadersDone)
        {
            return;
        }

        await LayoutTemplate("OFT-TPL-1", "POLICY_SCHEDULE", ScheduleLayout, ScheduleFields);
        await LayoutTemplate("OFT-TPL-CERT", "CERTIFICATE", CertificateLayout, CertificateFields);
        await LayoutTemplate("OFT-TPL-RENEWAL", "RENEWAL_NOTICE", RenewalLayout, RenewalFields);
        await LayoutTemplate("OFT-TPL-RA", "REMITTANCE_ADVICE", RemittanceLayout, RemittanceFields);
    }

    private static object Layout(string heading, object[] blocks) => new
    {
        format = "layout/1",
        page = new { size = "A4", orientation = "PORTRAIT" },
        header = new { logo = true, letterhead = true },
        footer = new { text = "OFTZA sample insurer (invented)", pageNumbers = true },
        blocks = new object[] { new { type = "HEADING", text = heading } }.Concat(blocks).ToArray(),
    };

    private static object Fields(params (string Label, string Value)[] rows) =>
        new { type = "FIELDS", rows = rows.Select(r => new { label = r.Label, value = r.Value }).ToArray() };

    private static object Table(string source, string emptyText, params (string Header, string Field, bool Right)[] columns) =>
        new { type = "TABLE", source, emptyText, columns = columns.Select(c => new { header = c.Header, field = c.Field, align = c.Right ? "RIGHT" : "LEFT" }).ToArray() };

    /// <summary>A block drawn only when the data has its fields: Life and General send different ones.</summary>
    private static object Optional(object block)
    {
        var json = JsonSerializer.SerializeToNode(block)!.AsObject();
        json["optional"] = true;
        return json;
    }
}
