/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Tests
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
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Insys.BuildingBlocks.Application.Security;
using Insys.BuildingBlocks.Infrastructure.Security;
using Insys.BuildingBlocks.Pdf;
using Microsoft.Extensions.Options;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Insys.BuildingBlocks.Tests;

/// <summary>
/// DOC-005, second half (ADR-029, signing): a PDF is signed through PDFsharp 6.2.4's IDigitalSigner with a key that stays in the key service. The key service
/// is given a SHA-256 digest and gives back a signature; the signature container verifies with the certificate over the document's signed byte ranges.
/// The certificates are throwaway ones made here, by a test authority, for the key service's public key: no private key is ever committed.
/// </summary>
public sealed class PdfSigningTests
{
    [Theory]
    [InlineData("tenant-a-signing")]
    [InlineData("ec:tenant-a-signing")]
    public async Task APdfSignedWithTheKeyServicesKey_VerifiesWithTheCertificate_OverItsSignedRanges_DOC005(string keyRef)
    {
        var keys = new RecordingKeyService(Local());
        var certificate = await TestAuthority.Issue(keys, keyRef, "Sample Insurer Ltd");

        var pdf = await Sign(keys, keyRef, certificate);

        var (content, cms) = SignedParts(pdf);
        var signed = new SignedCms(new ContentInfo(content), detached: true);
        signed.Decode(cms);
        signed.CheckSignature(verifySignatureOnly: true);
        signed.SignerInfos[0].Certificate!.Thumbprint.ShouldBe(certificate.Thumbprint);
        Encoding.Latin1.GetString(pdf).ShouldContain("/SubFilter/adbe.pkcs7.detached");
        Encoding.Latin1.GetString(pdf).ShouldContain("/Rect[0 0 0 0]", Case.Sensitive, "the signature itself is invisible (A-001 design note (i))");

        // A changed byte in a signed range no longer verifies.
        content[content.Length / 2] ^= 0x01;
        var tampered = new SignedCms(new ContentInfo(content), detached: true);
        tampered.Decode(cms);
        Should.Throw<CryptographicException>(() => tampered.CheckSignature(verifySignatureOnly: true));
    }

    [Fact]
    public async Task TheRenderer_GivesTheKeyServiceADigestAlone_AndGetsASignature_ThePrivateKeyNeverLeavesIt_DOC005()
    {
        var keys = new RecordingKeyService(Local());
        var certificate = await TestAuthority.Issue(keys, "tenant-b-signing", "Sample Insurer Ltd");
        keys.Calls.Clear();

        var pdf = await Sign(keys, "tenant-b-signing", certificate);

        keys.Calls.ShouldBe([("SignDigest", "tenant-b-signing", 32)], "one call, with a SHA-256 digest: no document content, no key material");
        certificate.HasPrivateKey.ShouldBeFalse();
        Should.Throw<ArgumentException>(() => new KeyServicePdfSigner(CertificateWithItsKey(), (_, _, _) => Task.FromResult(Array.Empty<byte>()), DateTimeOffset.UtcNow,
            CancellationToken.None)).Message.ShouldContain("no private key");
        typeof(IKeyManagementService).GetMethods().Select(m => m.Name).ShouldBe(
            ["get_MasterKeyRef", "CreateDataKey", "DecryptDataKey", "SigningPublicKey", "SignDigest"], ignoreOrder: true,
            "no operation returns a signing key's private key");
        pdf.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task ACertificateNotForTheKeyServicesKey_IsRefused_BeforeAnythingIsWritten_DOC005()
    {
        var keys = Local();
        var other = await TestAuthority.Issue(keys, "tenant-c-other", "Sample Insurer Ltd");

        await Should.ThrowAsync<CryptographicException>(() => Sign(keys, "tenant-c-signing", other));
    }

    [Fact]
    public async Task AnEcdsaSignatureGivenAsRAndS_IsWrittenDerEncoded_AndVerifies_DOC005()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var certificate = TestAuthority.IssueFor(key.ExportSubjectPublicKeyInfo(), "Sample Insurer Ltd");
        var signer = new KeyServicePdfSigner(certificate, (digest, _, _) => Task.FromResult(key.SignHash(digest, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)),
            DateTimeOffset.UtcNow, CancellationToken.None);
        using var document = Document();
        using var output = new MemoryStream();

        await KeyServicePdfSigner.Sign(document, signer, new PdfSignatureDetails("Test", "OFTSure UIP"), output);

        var (content, cms) = SignedParts(output.ToArray());
        var signed = new SignedCms(new ContentInfo(content), detached: true);
        signed.Decode(cms);
        signed.CheckSignature(verifySignatureOnly: true);
    }

    private static LocalKeyManagementService Local() => new(Options.Create(new FieldProtectionOptions()));

    private static async Task<byte[]> Sign(IKeyManagementService keys, string keyRef, X509Certificate2 certificate)
    {
        var signer = new KeyServicePdfSigner(certificate, (digest, algorithm, ct) => keys.SignDigest(keyRef, digest,
            algorithm == PdfSignatureAlgorithm.RsaPkcs1Sha256 ? SigningScheme.RsaPkcs1Sha256 : SigningScheme.EcdsaSha256, ct), DateTimeOffset.UtcNow, CancellationToken.None);
        using var document = Document();
        using var output = new MemoryStream();
        await KeyServicePdfSigner.Sign(document, signer, new PdfSignatureDetails("Test", "OFTSure UIP"), output);
        return output.ToArray();
    }

    private static PdfDocument Document()
    {
        PdfFonts.Register();
        var document = new PdfDocument();
        var page = document.AddPage();
        using (var graphics = XGraphics.FromPdfPage(page))
        {
            graphics.DrawString("A sample document", new XFont(PdfFonts.Family, 12, XFontStyleEx.Regular), XBrushes.Black, 50, 50);
        }

        return document;
    }

    /// <summary>The bytes the signature covers (its /ByteRange) and the signature container (its /Contents, less the placeholder's padding).</summary>
    internal static (byte[] Content, byte[] Cms) SignedParts(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var range = Regex.Match(text, @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]");
        range.Success.ShouldBeTrue("the PDF carries a signature");
        var (a, b, c, d) = (int.Parse(range.Groups[1].Value), int.Parse(range.Groups[2].Value), int.Parse(range.Groups[3].Value), int.Parse(range.Groups[4].Value));
        var content = pdf.AsSpan(a, b).ToArray().Concat(pdf.AsSpan(c, d).ToArray()).ToArray();
        var hex = text.Substring(a + b + 1, c - (a + b) - 2);
        return (content, Convert.FromHexString(hex));
    }

    private static X509Certificate2 CertificateWithItsKey()
    {
        using var rsa = RSA.Create(2048);
        return new CertificateRequest("CN=With its key", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1));
    }

    /// <summary>Records each call and what it was given: the key reference and the digest's length.</summary>
    private sealed class RecordingKeyService(IKeyManagementService inner) : IKeyManagementService
    {
        public List<(string Operation, string KeyRef, int Bytes)> Calls { get; } = [];

        public string MasterKeyRef => inner.MasterKeyRef;

        public Task<DataKey> CreateDataKey(CancellationToken cancellationToken) => inner.CreateDataKey(cancellationToken);

        public Task<byte[]> DecryptDataKey(byte[] ciphertext, CancellationToken cancellationToken) => inner.DecryptDataKey(ciphertext, cancellationToken);

        public Task<byte[]> SigningPublicKey(string keyRef, CancellationToken cancellationToken)
        {
            Calls.Add(("SigningPublicKey", keyRef, 0));
            return inner.SigningPublicKey(keyRef, cancellationToken);
        }

        public Task<byte[]> SignDigest(string keyRef, byte[] sha256Digest, SigningScheme scheme, CancellationToken cancellationToken)
        {
            Calls.Add(("SignDigest", keyRef, sha256Digest.Length));
            return inner.SignDigest(keyRef, sha256Digest, scheme, cancellationToken);
        }
    }
}

/// <summary>A throwaway certificate authority, made fresh in each test run, that issues a certificate for a key service's public key.</summary>
internal static class TestAuthority
{
    private static readonly Lazy<(RSA Key, X500DistinguishedName Name)> Authority = new(() => (RSA.Create(2048), new X500DistinguishedName("CN=Test Signing Authority")));

    public static async Task<X509Certificate2> Issue(IKeyManagementService keys, string keyRef, string subject) =>
        IssueFor(await keys.SigningPublicKey(keyRef, CancellationToken.None), subject);

    public static X509Certificate2 IssueFor(byte[] subjectPublicKeyInfo, string subject)
    {
        var request = new CertificateRequest(new X500DistinguishedName($"CN={subject}"), PublicKey.CreateFromSubjectPublicKeyInfo(subjectPublicKeyInfo, out _),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        return request.Create(Authority.Value.Name, X509SignatureGenerator.CreateForRSA(Authority.Value.Key, RSASignaturePadding.Pkcs1), DateTimeOffset.UtcNow.AddHours(-1),
            DateTimeOffset.UtcNow.AddDays(30), Serial());
    }

    /// <summary>A positive serial number, as RFC 5280 asks.</summary>
    private static byte[] Serial()
    {
        var serial = RandomNumberGenerator.GetBytes(8);
        serial[0] = (byte)((serial[0] & 0x7F) | 0x01);
        return serial;
    }
}
