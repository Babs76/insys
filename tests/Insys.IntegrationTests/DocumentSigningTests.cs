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
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Insys.BuildingBlocks.Api.StaticData;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Application.Security;
using Insys.BuildingBlocks.Contracts;
using Insys.Documents.Contracts;
using Insys.Documents.Domain.Documents;
using Insys.Integration.Infrastructure.Parking;
using Insys.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;

namespace Insys.IntegrationTests;

/// <summary>
/// DOC-005, second half, and BIL-010 (A-001 design note (i), row "Signing"; OQ-235 slice 4, decided by Ade on 2 January 2027; ADR-029, signing): a document
/// type the tenant marks signed is issued as a PDF signed with the tenant's key, which stays in the key service, under the certificate the tenant's authority
/// issued for it, loaded by one platform operator and approved by another. No type is signed by default; the pro forma invoice always is. A signed type
/// shows a visible block unless its setting turns it off. Without a credential in force a signed type parks instead of issuing unsigned. Each test has a
/// tenant of its own; the certificates are throwaway ones issued here by a test authority for the key service's public key, and no private key is committed.
/// </summary>
public sealed class DocumentSigningTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Signing = "/api/v1/documents/static/document-signing";
    private static readonly DateOnly From = TestClock.Today.AddDays(-30);
    private static readonly string[] Administrator =
    [
        StaticDataPermissions.Read, StaticDataPermissions.Create, StaticDataPermissions.Update, StaticDataPermissions.Approve, DocumentPermissions.DocumentRead,
        DocumentPermissions.DocumentCreate,
    ];

    private InsysApiFactory _factory = null!;
    private HttpClient _operator = null!;
    private HttpClient _checker = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await fixture.Host();
        await fixture.Database.UserWithPermissions(DatabaseFixture.Operator, "signing-operator", TenancyPermissions.Read, TenancyPermissions.Update);
        await fixture.Database.UserWithPermissions(DatabaseFixture.Operator, "signing-checker", TenancyPermissions.Read, TenancyPermissions.Update);
        _operator = _factory.ClientFor(DatabaseFixture.Operator, "signing-operator");
        _checker = _factory.ClientFor(DatabaseFixture.Operator, "signing-checker");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ASignedType_IsIssuedAsAPdfSignedInTheKeyService_ThatVerifiesWithTheTenantsCertificate_WithTheVisibleBlock_DOC005()
    {
        var (tenant, client) = await Tenant("SG");
        await SigningSetting(tenant, "SIG_CERT", signed: true, visible: true);
        await Template(tenant, "TPL-SIG-CERT", "SIG_CERT");
        var certificate = await Credential(tenant, $"tenant-{tenant:N}");

        var bytes = await Generated(client, "TPL-SIG-CERT", "SIG_CERT");

        var (content, cms) = SignedParts(bytes).ShouldNotBeNull("a signed type's PDF carries a signature");
        var signed = new SignedCms(new ContentInfo(content), detached: true);
        signed.Decode(cms);
        signed.CheckSignature(verifySignatureOnly: true);
        signed.SignerInfos[0].Certificate!.Thumbprint.ShouldBe(certificate.Thumbprint, "signed under the tenant's certificate");
        Encoding.Latin1.GetString(bytes).ShouldContain("/Rect[0 0 0 0]", Case.Sensitive, "the signature itself is invisible (A-001 design note (i))");
        using var pdf = PdfDocument.Open(bytes);
        var text = Text(pdf);
        text.ShouldContain("Digitally signed by Sample Insurer Ltd on");
        text.ShouldContain("For the insurer");
    }

    [Fact]
    public async Task AnUnsignedType_IsUnchanged_AndTheVisibleBlockShowsOnlyWhenItsSettingHasItOn_DOC005()
    {
        var (tenant, client) = await Tenant("SU");
        await Credential(tenant, $"tenant-{tenant:N}");
        await Template(tenant, "TPL-SIG-NONE", "SIG_NONE");
        await SigningSetting(tenant, "SIG_OFF", signed: false, visible: true);
        await Template(tenant, "TPL-SIG-OFF", "SIG_OFF");
        await SigningSetting(tenant, "SIG_HIDDEN", signed: true, visible: false);
        await Template(tenant, "TPL-SIG-HIDDEN", "SIG_HIDDEN");

        // No type is signed by default (Ade, 2 January 2027): one with no setting, or a setting that doesn't sign it, is drawn as before.
        foreach (var (template, type) in new[] { ("TPL-SIG-NONE", "SIG_NONE"), ("TPL-SIG-OFF", "SIG_OFF") })
        {
            var plain = await Generated(client, template, type);
            SignedParts(plain).ShouldBeNull($"{type} is not signed");
            Encoding.Latin1.GetString(plain).ShouldNotContain("/Sig");
            using var read = PdfDocument.Open(plain);
            Text(read).ShouldNotContain("Digitally signed");
            Text(read).ShouldContain("For the insurer");
        }

        // A signed type whose setting turns the block off is signed all the same, with nothing said in its layout.
        var hidden = await Generated(client, "TPL-SIG-HIDDEN", "SIG_HIDDEN");
        var (content, cms) = SignedParts(hidden).ShouldNotBeNull();
        var signed = new SignedCms(new ContentInfo(content), detached: true);
        signed.Decode(cms);
        signed.CheckSignature(verifySignatureOnly: true);
        using var pdf = PdfDocument.Open(hidden);
        Text(pdf).ShouldNotContain("Digitally signed");
    }

    [Fact]
    public async Task ASignedType_WithNoCredentialInForce_IsNotIssuedUnsigned_StaffAreRefused_AndAnEventsDocumentParks_ThenIsSigned_DOC005_ADR022()
    {
        var (tenant, client) = await Tenant("SP");
        await SigningSetting(tenant, "SIG_PARK", signed: true, visible: true);
        await Template(tenant, "TPL-SIG-PARK", "SIG_PARK");
        (await (await Generate(client, "TPL-SIG-PARK", "SIG_PARK")).Code()).ShouldBe(DocumentErrorCodes.SigningNotInForce);

        // A Life policy's schedule, signed in this tenant: raised without a credential it parks, and is generated, signed, once one is approved.
        await Category(tenant, "POLICY_SCHEDULE");
        await SigningSetting(tenant, "POLICY_SCHEDULE", signed: true, visible: true);
        await Template(tenant, "TPL-SIG-LIFE", "POLICY_SCHEDULE");
        await fixture.Database.SeedStatic(tenant, "product.cfg_product_template_assignments", "EFFECTIVE", "TA-SIG-LIFE-S", From, ("product_code", "LIFE-SIG"),
            ("document_type", "POLICY_SCHEDULE"), ("template", "TPL-SIG-LIFE"), ("language", "en"));
        var issued = Issued();
        var envelope = await Deliver(tenant, issued);
        (await Parked(envelope)).ShouldBe($"PARKED {PrerequisiteCodes.DocumentSigningNotInForce} POLICY_SCHEDULE");
        (await fixture.Database.ScalarAsOwner<long>("SELECT count(*) FROM document.document WHERE business_ref_id = @p", ("p", issued.PolicyId))).ShouldBe(0,
            "nothing is issued unsigned");

        // A withdrawn credential is not in force either.
        var withdrawn = await Load(tenant, $"tenant-{tenant:N}-old", await Issue($"tenant-{tenant:N}-old"));
        await Approve(tenant, withdrawn);
        (await _operator.Send(HttpMethod.Post, $"/api/v1/tenancy/tenants/{tenant}/signing-credentials/{withdrawn}/withdraw", new { reason = "Key rotated" },
            ifMatch: await TenantETag(tenant))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await (await Generate(client, "TPL-SIG-PARK", "SIG_PARK")).Code()).ShouldBe(DocumentErrorCodes.SigningNotInForce);

        await Credential(tenant, $"tenant-{tenant:N}");
        await fixture.Database.ExecuteAsOwner("UPDATE integration.parked_delivery SET retry_requested_at = now() WHERE tenant_id = @t AND event_id = @e",
            ("t", tenant), ("e", envelope));
        await _factory.Services.GetRequiredService<ParkingJob>().RunForTenant(tenant, CancellationToken.None);
        (await Parked(envelope)).ShouldBe($"RESOLVED {PrerequisiteCodes.DocumentSigningNotInForce} POLICY_SCHEDULE");
        var schedule = await fixture.Database.ScalarAsOwner<Guid>("SELECT id FROM document.document WHERE business_ref_id = @p", ("p", issued.PolicyId));
        var content = await client.GetAsync($"/api/v1/documents/documents/{schedule}/content?purpose=Test");
        SignedParts(await content.Content.ReadAsByteArrayAsync()).ShouldNotBeNull("issued signed once the credential is in force");
    }

    [Fact]
    public async Task TheProFormaInvoice_IsAlwaysSigned_AndNoSettingCanTurnItsSigningOff_BIL010()
    {
        var (tenant, client) = await Tenant("SF");
        await Template(tenant, "TPL-SIG-PF", "PRO_FORMA_INVOICE");
        (await (await Generate(client, "TPL-SIG-PF", "PRO_FORMA_INVOICE")).Code()).ShouldBe(DocumentErrorCodes.SigningNotInForce,
            "signed without any setting, so it waits for a credential");
        await Credential(tenant, $"tenant-{tenant:N}");
        var bytes = await Generated(client, "TPL-SIG-PF", "PRO_FORMA_INVOICE");
        SignedParts(bytes).ShouldNotBeNull();
        using (var pdf = PdfDocument.Open(bytes))
        {
            Text(pdf).ShouldContain("Digitally signed by Sample Insurer Ltd on", Case.Sensitive, "the visible block is on by default");
        }

        // Through the static data API (Tier 1): a setting that doesn't sign the pro forma is refused.
        await fixture.Database.UserWithPermissions(tenant, "signing-admin", Administrator);
        var admin = _factory.ClientFor(tenant, "signing-admin");
        var refused = await admin.Send(HttpMethod.Post, Signing, new
        {
            code = "PRO_FORMA_INVOICE", documentType = "PRO_FORMA_INVOICE", signed = false, visibleSignature = true, effectiveFrom = TestClock.TodayText,
            changeReason = "BIL-010 test",
        }, idempotent: true);
        ((int)refused.StatusCode).ShouldBe(422, await refused.Content.ReadAsStringAsync());
        (await refused.Json()).GetProperty("errors").GetProperty("signed")[0].GetString()!.ShouldContain("always signed");
    }

    [Fact]
    public async Task ASignedTypesSetting_IsTier1_ApprovedByADifferentPerson_DOC005_SDM003()
    {
        var (tenant, _) = await Tenant("SA");
        await fixture.Database.UserWithPermissions(tenant, "signing-maker", Administrator);
        await fixture.Database.UserWithPermissions(tenant, "signing-approver", Administrator);
        var maker = _factory.ClientFor(tenant, "signing-maker");
        var checker = _factory.ClientFor(tenant, "signing-approver");
        var created = await maker.Send(HttpMethod.Post, Signing, new
        {
            code = "CERTIFICATE", documentType = "CERTIFICATE", signed = true, visibleSignature = true, effectiveFrom = TestClock.TodayText, changeReason = "DOC-005 test",
        }, idempotent: true);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        (await maker.Send(HttpMethod.Post, $"{Signing}/CERTIFICATE/versions/1/submit", ifMatch: created.ETag())).IsSuccessStatusCode.ShouldBeTrue();
        await _factory.DrainOutbox();
        (await (await maker.Send(HttpMethod.Post, $"{Signing}/CERTIFICATE/versions/1/approve")).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        (await checker.Send(HttpMethod.Post, $"{Signing}/CERTIFICATE/versions/1/approve")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.DrainOutbox();

        // One setting a document type: a second code for a type another code already covers is refused when it is submitted.
        var second = await maker.Send(HttpMethod.Post, Signing, new
        {
            code = "CERTIFICATE_2", documentType = "CERTIFICATE", signed = false, visibleSignature = true, effectiveFrom = TestClock.TodayText, changeReason = "DOC-005 test",
        }, idempotent: true);
        second.StatusCode.ShouldBe(HttpStatusCode.Created, await second.Content.ReadAsStringAsync());
        var submitted = await maker.Send(HttpMethod.Post, $"{Signing}/CERTIFICATE_2/versions/1/submit", ifMatch: second.ETag());
        ((int)submitted.StatusCode).ShouldBe(422, await submitted.Content.ReadAsStringAsync());
        (await submitted.Content.ReadAsStringAsync()).ShouldContain("already has a signing setting");
    }

    [Fact]
    public async Task ACredential_IsTheTenantsCertificateForItsKeyInTheKeyService_NeverAPrivateKey_ApprovedByASecondOperator_DOC005_SRS002()
    {
        var (tenant, _) = await Tenant("SC");
        var keyRef = $"tenant-{tenant:N}";
        var url = $"/api/v1/tenancy/tenants/{tenant}/signing-credentials";

        // A certificate for another key, one that carries a private key, one expired, and text that isn't a certificate are refused.
        async Task<string?> Refusal(object body) => await (await _operator.Send(HttpMethod.Post, url, body, ifMatch: await TenantETag(tenant), idempotent: true)).Code();
        (await Refusal(new { keyRef, certificate = Pem(await Issue($"{keyRef}-other")) })).ShouldBe("SIGNING_KEY_MISMATCH");
        (await Refusal(new { keyRef = $"ec:{keyRef}", certificate = Pem(await Issue(keyRef)) })).ShouldBe("SIGNING_KEY_MISMATCH");
        using (var withKey = RSA.Create(2048))
        {
            (await Refusal(new { keyRef, certificate = Pem(await Issue(keyRef)) + withKey.ExportPkcs8PrivateKeyPem() })).ShouldBe("SIGNING_CERTIFICATE_INVALID");
        }

        (await Refusal(new { keyRef, certificate = Pem(await Issue(keyRef, expired: true)) })).ShouldBe("SIGNING_CERTIFICATE_INVALID");
        (await Refusal(new { keyRef, certificate = "not a certificate" })).ShouldBe("SIGNING_CERTIFICATE_INVALID");

        var certificate = await Issue(keyRef);
        var id = await Load(tenant, keyRef, certificate);
        var pending = (await (await _operator.GetAsync(url)).Json()).EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == id);
        (pending.GetProperty("status").GetString(), pending.GetProperty("inForce").GetBoolean()).ShouldBe(("PENDING", false));
        pending.GetProperty("thumbprintSha256").GetString().ShouldBe(Convert.ToHexStringLower(SHA256.HashData(certificate.RawData)));
        (await fixture.Database.ScalarAsOwner<byte[]>("SELECT certificate FROM tenant.signing_credential WHERE id = @i", ("i", id))).ShouldBe(certificate.RawData,
            "the public certificate, as issued; nothing else");
        (await _factory.Services.GetRequiredService<ITenantSigningCredentials>().InForce(tenant, DateTimeOffset.UtcNow, CancellationToken.None)).ShouldBeNull(
            "not in force until a second operator approves it");

        (await (await _operator.Send(HttpMethod.Post, $"{url}/{id}/approve", ifMatch: await TenantETag(tenant))).Code()).ShouldBe("MAKER_CHECKER_SAME_PERSON");
        await Approve(tenant, id);
        var inForce = await _factory.Services.GetRequiredService<ITenantSigningCredentials>().InForce(tenant, DateTimeOffset.UtcNow, CancellationToken.None);
        inForce.ShouldNotBeNull();
        (inForce.Id, inForce.KeyRef, inForce.SignerName).ShouldBe((id, keyRef, "Sample Insurer Ltd"));
        await _factory.DrainOutbox();
        (await fixture.Database.ScalarAsOwner<long>(
            "SELECT count(*) FROM audit.audit_event WHERE tenant_id = @t AND operation IN ('LoadSigningCredential', 'ApproveSigningCredential') AND outcome = 'SUCCESS'",
            ("t", tenant))).ShouldBe(2, "audited in the tenant (IAM-006)");

        // A tenant's staff can't reach the platform operator's endpoints.
        await fixture.Database.UserWithPermissions(tenant, "tenant-staff", TenancyPermissions.Read, TenancyPermissions.Update);
        ((int)(await _factory.ClientFor(tenant, "tenant-staff").GetAsync(url)).StatusCode).ShouldBeOneOf(403, 404);
    }

    [Fact]
    public async Task OneTenantsSigningCredentialAndSettings_NeverSignAnotherTenantsDocuments_DOC005()
    {
        var (first, firstClient) = await Tenant("SX");
        var (second, secondClient) = await Tenant("SY");
        var certificate = await Credential(first, $"tenant-{first:N}");
        await SigningSetting(first, "SIG_ISO", signed: true, visible: true);
        await Template(first, "TPL-SIG-ISO", "SIG_ISO");
        await Template(second, "TPL-SIG-ISO", "SIG_ISO");

        // The second tenant has no setting signing the type: its document is unsigned, though the first's is signed.
        SignedParts(await Generated(secondClient, "TPL-SIG-ISO", "SIG_ISO")).ShouldBeNull();
        SignedParts(await Generated(firstClient, "TPL-SIG-ISO", "SIG_ISO")).ShouldNotBeNull();

        // Signed in the second tenant too, it has no credential of its own, so the first's is never used: it is refused, and parks from an event.
        await SigningSetting(second, "SIG_ISO", signed: true, visible: true);
        (await (await Generate(secondClient, "TPL-SIG-ISO", "SIG_ISO")).Code()).ShouldBe(DocumentErrorCodes.SigningNotInForce);
        var credentials = _factory.Services.GetRequiredService<ITenantSigningCredentials>();
        (await credentials.InForce(second, DateTimeOffset.UtcNow, CancellationToken.None)).ShouldBeNull();
        (await credentials.InForce(first, DateTimeOffset.UtcNow, CancellationToken.None))!.Certificate.ShouldBe(certificate.RawData);

        // Row-level security: in the second tenant, the first's credential and setting rows can't be seen.
        (await CountInTenant("insys_tenant", second, "SELECT count(*) FROM tenant.signing_credential")).ShouldBe(0);
        (await CountInTenant("insys_tenant", first, "SELECT count(*) FROM tenant.signing_credential")).ShouldBe(1);
        (await CountInTenant("insys_document", second, $"SELECT count(*) FROM document.cfg_document_signing WHERE tenant_id = '{first}'")).ShouldBe(0);
    }

    /// <summary>A count read as a module's own role, in a tenant, so row-level security applies.</summary>
    private async Task<long> CountInTenant(string role, Guid tenant, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(fixture.Database.ConnectionFor(role));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var set = new Npgsql.NpgsqlCommand("SELECT set_config('app.tenant_id', @t, true)", connection, transaction))
        {
            set.Parameters.AddWithValue("t", tenant.ToString());
            await set.ExecuteScalarAsync();
        }

        await using var count = new Npgsql.NpgsqlCommand(sql, connection, transaction);
        return (long)(await count.ExecuteScalarAsync())!;
    }

    /// <summary>A tenant of the test's own, with its category, letterhead lines and a document user.</summary>
    private async Task<(Guid Tenant, HttpClient Client)> Tenant(string prefix)
    {
        var tenant = Guid.CreateVersion7();
        await fixture.Database.SeedTenant(tenant, prefix + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant());
        await fixture.Database.UserWithPermissions(tenant, "signing-user", Administrator);
        await fixture.Database.SeedStatic(tenant, "document.cfg_letterhead_settings", "EFFECTIVE", "DEFAULT", From, ("setting_code", "DEFAULT"),
            ("letterhead_lines", new[] { "Sample Insurer Ltd", "1 Sample Street" }));
        foreach (var type in new[] { "SIG_CERT", "SIG_NONE", "SIG_OFF", "SIG_HIDDEN", "SIG_PARK", "SIG_ISO", "PRO_FORMA_INVOICE" })
        {
            await Category(tenant, type);
        }

        return (tenant, _factory.ClientFor(tenant, "signing-user"));
    }

    private Task Category(Guid tenant, string code) =>
        fixture.Database.SeedStatic(tenant, "document.ref_document_categories", "ACTIVE", code, From, ("category_code", code), ("label", code), ("classification", "PERSONAL"),
            ("domain", "ALL"), ("allowed_roles", Array.Empty<string>()));

    private Task SigningSetting(Guid tenant, string type, bool signed, bool visible) =>
        fixture.Database.SeedStatic(tenant, "document.cfg_document_signing", "EFFECTIVE", type, From, ("document_type", type), ("signed", signed), ("visible_signature", visible));

    /// <summary>A template of the type whose layout has a heading, a field and a SIGNATURE block, in force from a month ago.</summary>
    private async Task Template(Guid tenant, string code, string type)
    {
        var layout = JsonSerializer.Serialize(new
        {
            format = "layout/1", page = new { size = "A4" }, header = new { letterhead = true }, footer = new { pageNumbers = true },
            blocks = new object[] { new { type = "HEADING", text = "Document {policy_number}" }, new { type = "SIGNATURE", label = "For the insurer" } },
        }, JsonSerializerOptions.Web);
        var stored = await _factory.ClientFor(tenant, "signing-user").Send(HttpMethod.Post, "/api/v1/documents/template-bodies", new { layout = JsonDocument.Parse(layout).RootElement },
            idempotent: true);
        stored.StatusCode.ShouldBe(HttpStatusCode.Created, await stored.Content.ReadAsStringAsync());
        await fixture.Database.SeedStatic(tenant, "document.cfg_document_templates", "EFFECTIVE", code, From, ("template_code", code), ("language", "en"), ("document_type", type),
            ("body_ref", (await stored.Json()).GetProperty("bodyRef").GetString()!), ("merge_fields", new[] { "policy_number" }));
    }

    private static Task<HttpResponseMessage> Generate(HttpClient client, string template, string type) =>
        client.Send(HttpMethod.Post, "/api/v1/documents/documents/generate", new
        {
            templateCode = template, language = "en", categoryCode = type, businessRefType = "GENERAL_POLICY", businessRefId = Guid.CreateVersion7(),
            data = new { policy_number = "GP-SIG-1" },
        }, idempotent: true);

    private static async Task<byte[]> Generated(HttpClient client, string template, string type)
    {
        var generated = await Generate(client, template, type);
        generated.StatusCode.ShouldBe(HttpStatusCode.Created, await generated.Content.ReadAsStringAsync());
        var content = await client.GetAsync($"/api/v1/documents/documents/{(await generated.Json()).GetProperty("id").GetGuid()}/content?purpose=Test");
        content.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await content.Content.ReadAsByteArrayAsync();
    }

    /// <summary>A certificate loaded for the key at the reference and approved by a second operator; the key is made in the key service on first use.</summary>
    private async Task<X509Certificate2> Credential(Guid tenant, string keyRef)
    {
        var certificate = await Issue(keyRef);
        await Approve(tenant, await Load(tenant, keyRef, certificate));
        return certificate;
    }

    private async Task<Guid> Load(Guid tenant, string keyRef, X509Certificate2 certificate)
    {
        var loaded = await _operator.Send(HttpMethod.Post, $"/api/v1/tenancy/tenants/{tenant}/signing-credentials", new { keyRef, certificate = Pem(certificate) },
            ifMatch: await TenantETag(tenant), idempotent: true);
        loaded.StatusCode.ShouldBe(HttpStatusCode.Created, await loaded.Content.ReadAsStringAsync());
        return (await loaded.Json()).GetProperty("id").GetGuid();
    }

    private async Task Approve(Guid tenant, Guid credential)
    {
        var approved = await _checker.Send(HttpMethod.Post, $"/api/v1/tenancy/tenants/{tenant}/signing-credentials/{credential}/approve", ifMatch: await TenantETag(tenant));
        approved.StatusCode.ShouldBe(HttpStatusCode.NoContent, await approved.Content.ReadAsStringAsync());
    }

    private async Task<string> TenantETag(Guid tenant) => (await _operator.GetAsync($"/api/v1/tenancy/tenants/{tenant}")).ETag();

    /// <summary>A throwaway certificate for the key service's key at the reference, issued by a test authority made for this run.</summary>
    private async Task<X509Certificate2> Issue(string keyRef, bool expired = false)
    {
        var publicKey = await _factory.Services.GetRequiredService<IKeyManagementService>().SigningPublicKey(keyRef, CancellationToken.None);
        var request = new CertificateRequest(new X500DistinguishedName("CN=Sample Insurer Ltd, O=Sample Insurer Ltd"),
            PublicKey.CreateFromSubjectPublicKeyInfo(publicKey, out _), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        var now = DateTimeOffset.UtcNow;
        var serial = RandomNumberGenerator.GetBytes(8);
        serial[0] = (byte)((serial[0] & 0x7F) | 0x01);
        return request.Create(new X500DistinguishedName("CN=Test Signing Authority"), X509SignatureGenerator.CreateForRSA(AuthorityKey.Value, RSASignaturePadding.Pkcs1),
            expired ? now.AddDays(-30) : now.AddHours(-1), expired ? now.AddDays(-1) : now.AddDays(30), serial);
    }

    private static readonly Lazy<RSA> AuthorityKey = new(() => RSA.Create(2048));

    private static string Pem(X509Certificate2 certificate) => certificate.ExportCertificatePem();

    private static string Text(PdfDocument pdf) => string.Join(" ", pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));

    /// <summary>The bytes a PDF's signature covers and its signature container, or null when it has none.</summary>
    private static (byte[] Content, byte[] Cms)? SignedParts(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var range = Regex.Match(text, @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]");
        if (!range.Success)
        {
            return null;
        }

        var (a, b, c, d) = (int.Parse(range.Groups[1].Value), int.Parse(range.Groups[2].Value), int.Parse(range.Groups[3].Value), int.Parse(range.Groups[4].Value));
        return ([.. pdf.AsSpan(a, b), .. pdf.AsSpan(c, d)], Convert.FromHexString(text.Substring(a + b + 1, c - (a + b) - 2)));
    }

    private static Insys.Life.Contracts.LifePolicyIssued Issued()
    {
        var policy = Guid.CreateVersion7();
        return new Insys.Life.Contracts.LifePolicyIssued(policy, $"LSIG-{policy.ToString("N")[..8]}", Guid.CreateVersion7(), "LIFE-SIG", 1, Guid.CreateVersion7(),
            Guid.CreateVersion7(), Guid.CreateVersion7(), "MONTHLY", "DEBIT_ORDER", "ZAR", 100m, TestClock.Today, null, 500_000m, null, null);
    }

    private async Task<Guid> Deliver(Guid tenant, Insys.Life.Contracts.LifePolicyIssued issued)
    {
        var envelope = new EventEnvelope(Guid.CreateVersion7(), tenant, "life.LifePolicyIssued", 1, DateTimeOffset.UtcNow, "LifePolicy", issued.PolicyId, Guid.CreateVersion7(), null,
            JsonSerializer.SerializeToElement(issued, JsonSerializerOptions.Web));
        await _factory.Services.GetRequiredService<IEventBus>().Deliver(envelope, CancellationToken.None);
        return envelope.EventId;
    }

    private async Task<string?> Parked(Guid eventId) =>
        (await fixture.Database.ScalarAsOwner<string>(
            "SELECT status || ' ' || coalesce(prerequisite_code || ' ' || prerequisite_item, '') FROM integration.parked_delivery WHERE event_id = @e AND consumer = @c",
            ("e", eventId), ("c", "document.LifeDocumentPolicies.LifePolicyIssued")))?.Trim();
}
