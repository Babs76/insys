/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Pdf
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
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Signatures;

namespace Insys.BuildingBlocks.Pdf;

/// <summary>How the key behind a certificate signs a SHA-256 digest.</summary>
public enum PdfSignatureAlgorithm
{
    RsaPkcs1Sha256,
    EcdsaSha256,
}

/// <summary>What a signature says besides its certificate and signing time: the reason and the signer's application.</summary>
public sealed record PdfSignatureDetails(string Reason, string AppName);

/// <summary>
/// A PDF signature whose private key stays in a key service (DOC-005; ADR-029): PDFsharp 6.2.4's <see cref="IDigitalSigner"/>, implemented here because
/// the package's own signer needs the private key in the process. It hashes the document's signed byte ranges (SHA-256), writes the CMS signed
/// attributes (content type, signing time, message digest, signing certificate v2 of RFC 5035), and hands only the SHA-256 digest of those attributes to
/// <c>signDigest</c>. The signature that comes back is checked against the certificate before it is used, so a key that isn't the certificate's is never
/// written into a document. The result is a detached PKCS #7 (adbe.pkcs7.detached) SignedData carrying the certificate.
/// </summary>
public sealed class KeyServicePdfSigner : IDigitalSigner
{
    private const string Sha256 = "2.16.840.1.101.3.4.2.1";
    private const string Data = "1.2.840.113549.1.7.1";
    private const string SignedData = "1.2.840.113549.1.7.2";
    private const string ContentType = "1.2.840.113549.1.9.3";
    private const string MessageDigest = "1.2.840.113549.1.9.4";
    private const string SigningTimeAttribute = "1.2.840.113549.1.9.5";
    private const string SigningCertificateV2 = "1.2.840.113549.1.9.16.2.47";
    private const string RsaEncryption = "1.2.840.113549.1.1.1";
    private const string EcdsaWithSha256 = "1.2.840.10045.4.3.2";

    private readonly X509Certificate2 _certificate;
    private readonly Func<byte[], PdfSignatureAlgorithm, CancellationToken, Task<byte[]>> _signDigest;
    private readonly DateTimeOffset _signingTime;
    private readonly CancellationToken _cancellationToken;

    public KeyServicePdfSigner(X509Certificate2 certificate, Func<byte[], PdfSignatureAlgorithm, CancellationToken, Task<byte[]>> signDigest, DateTimeOffset signingTime,
        CancellationToken cancellationToken)
    {
        if (certificate.HasPrivateKey)
        {
            throw new ArgumentException("The certificate must carry no private key: the key stays in the key service.", nameof(certificate));
        }

        _certificate = certificate;
        _signDigest = signDigest;
        _signingTime = signingTime;
        _cancellationToken = cancellationToken;
        Algorithm = AlgorithmOf(certificate);
    }

    public PdfSignatureAlgorithm Algorithm { get; }

    public string CertificateName => _certificate.GetNameInfo(X509NameType.SimpleName, false);

    /// <summary>The key's algorithm, from the certificate: RSA (PKCS #1 v1.5) or ECDSA. Any other key is refused.</summary>
    public static PdfSignatureAlgorithm AlgorithmOf(X509Certificate2 certificate)
    {
        using var rsa = certificate.GetRSAPublicKey();
        if (rsa is not null)
        {
            return PdfSignatureAlgorithm.RsaPkcs1Sha256;
        }

        using var ec = certificate.GetECDsaPublicKey();
        return ec is not null ? PdfSignatureAlgorithm.EcdsaSha256 : throw new CryptographicException("The certificate's key is neither RSA nor ECDSA.");
    }

    /// <summary>
    /// Signs <paramref name="document"/> as it is saved to <paramref name="output"/>: an invisible signature field (the visible block, when there is one, is
    /// drawn in the layout), PDF 1.7.
    /// </summary>
    public static async Task Sign(PdfDocument document, KeyServicePdfSigner signer, PdfSignatureDetails details, Stream output)
    {
        DigitalSignatureHandler.ForDocument(document, signer, new DigitalSignatureOptions { Reason = details.Reason, AppName = details.AppName });
        await document.SaveAsync(output, false);
    }

    /// <summary>Room for the signature: the certificate, a 4096-bit signature and the attributes, with a margin.</summary>
    public Task<int> GetSignatureSizeAsync() => Task.FromResult(_certificate.RawData.Length + 2048);

    public async Task<byte[]> GetSignatureAsync(Stream stream)
    {
        // PDFsharp's RangedStream reads from the start only once positioned, and can't seek or report its position otherwise.
        stream.Position = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, _cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
        }

        var attributes = SignedAttributes(hash.GetHashAndReset());
        var signed = EncodeSet(attributes, Asn1Tag.SetOf);
        var signature = Checked(signed, await _signDigest(SHA256.HashData(signed), Algorithm, _cancellationToken));
        return Container(attributes, signature);
    }

    /// <summary>The key service's signature, verified with the certificate; an ECDSA signature given as r‖s is written DER-encoded, as CMS needs.</summary>
    private byte[] Checked(byte[] signed, byte[] signature)
    {
        if (Algorithm == PdfSignatureAlgorithm.RsaPkcs1Sha256)
        {
            using var rsa = _certificate.GetRSAPublicKey()!;
            return rsa.VerifyData(signed, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1) ? signature : throw Mismatch();
        }

        using var ec = _certificate.GetECDsaPublicKey()!;
        if (ec.VerifyData(signed, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
        {
            return signature;
        }

        if (ec.VerifyData(signed, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
        {
            var half = signature.Length / 2;
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteIntegerUnsigned(signature.AsSpan(0, half));
                writer.WriteIntegerUnsigned(signature.AsSpan(half));
            }

            return writer.Encode();
        }

        throw Mismatch();
    }

    private static CryptographicException Mismatch() => new("The key service's signature does not verify with the certificate: the key is not the certificate's.");

    private List<byte[]> SignedAttributes(byte[] contentDigest)
    {
        byte[] Attribute(string oid, Action<AsnWriter> value)
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(oid);
                using (writer.PushSetOf())
                {
                    value(writer);
                }
            }

            return writer.Encode();
        }

        return
        [
            Attribute(ContentType, w => w.WriteObjectIdentifier(Data)),
            Attribute(SigningTimeAttribute, w => w.WriteUtcTime(_signingTime)),
            Attribute(MessageDigest, w => w.WriteOctetString(contentDigest)),
            // SigningCertificateV2 { certs: [ ESSCertIDv2 { hashAlgorithm: SHA-256 (the default, so absent), certHash } ] }
            Attribute(SigningCertificateV2, w =>
            {
                using (w.PushSequence())
                using (w.PushSequence())
                using (w.PushSequence())
                {
                    w.WriteOctetString(SHA256.HashData(_certificate.RawData));
                }
            }),
        ];
    }

    private static byte[] EncodeSet(IEnumerable<byte[]> values, Asn1Tag tag)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSetOf(tag))
        {
            foreach (var value in values)
            {
                writer.WriteEncodedValue(value);
            }
        }

        return writer.Encode();
    }

    private byte[] Container(List<byte[]> attributes, byte[] signature)
    {
        var explicit0 = new Asn1Tag(TagClass.ContextSpecific, 0, true);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(SignedData);
            using (writer.PushSequence(explicit0))
            using (writer.PushSequence())
            {
                writer.WriteInteger(1);
                using (writer.PushSetOf())
                {
                    AlgorithmIdentifier(writer, Sha256, withNull: false);
                }

                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(Data);
                }

                using (writer.PushSetOf(explicit0))
                {
                    writer.WriteEncodedValue(_certificate.RawData);
                }

                using (writer.PushSetOf())
                using (writer.PushSequence())
                {
                    writer.WriteInteger(1);
                    using (writer.PushSequence())
                    {
                        writer.WriteEncodedValue(_certificate.IssuerName.RawData);
                        writer.WriteInteger(_certificate.SerialNumberBytes.Span);
                    }

                    AlgorithmIdentifier(writer, Sha256, withNull: false);
                    writer.WriteEncodedValue(EncodeSet(attributes, explicit0));
                    if (Algorithm == PdfSignatureAlgorithm.RsaPkcs1Sha256)
                    {
                        AlgorithmIdentifier(writer, RsaEncryption, withNull: true);
                    }
                    else
                    {
                        AlgorithmIdentifier(writer, EcdsaWithSha256, withNull: false);
                    }

                    writer.WriteOctetString(signature);
                }
            }
        }

        return writer.Encode();
    }

    private static void AlgorithmIdentifier(AsnWriter writer, string oid, bool withNull)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
            if (withNull)
            {
                writer.WriteNull();
            }
        }
    }
}
