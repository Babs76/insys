/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : BuildingBlocks.Application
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
namespace Insys.BuildingBlocks.Application.Security;

/// <summary>A data key: its plaintext (kept in memory only) and its ciphertext under the KMS master key (stored).</summary>
public sealed record DataKey(byte[] Plaintext, byte[] Ciphertext);

/// <summary>
/// A key management service (ADR-018): for envelope encryption, it creates data keys under a master key and decrypts them; for signed documents
/// (DOC-005, ADR-029), it signs a digest with an asymmetric key that stays inside it. Huawei Cloud DEW KMS in production, OpenBao Transit, a local
/// key in development and CI. Calls are rate-limited by the provider, so callers cache decrypted data keys and call this rarely.
/// </summary>
public interface IKeyManagementService
{
    /// <summary>The master key's reference, recorded with every data key it protects.</summary>
    string MasterKeyRef { get; }

    Task<DataKey> CreateDataKey(CancellationToken cancellationToken);

    Task<byte[]> DecryptDataKey(byte[] ciphertext, CancellationToken cancellationToken);

    /// <summary>
    /// The public key of an asymmetric signing key held in the key service (DOC-005; ADR-029), as a DER SubjectPublicKeyInfo. The private key never
    /// leaves the key service: no operation returns it.
    /// </summary>
    Task<byte[]> SigningPublicKey(string keyRef, CancellationToken cancellationToken);

    /// <summary>
    /// Signs a SHA-256 digest with the signing key at <paramref name="keyRef"/>, inside the key service (digest in, signature out): an RSA PKCS #1 v1.5
    /// signature, or an ECDSA signature DER-encoded (RFC 3279), as <paramref name="scheme"/> says.
    /// </summary>
    Task<byte[]> SignDigest(string keyRef, byte[] sha256Digest, SigningScheme scheme, CancellationToken cancellationToken);
}

/// <summary>How a signing key signs a SHA-256 digest; chosen from the certificate issued for the key.</summary>
public enum SigningScheme
{
    RsaPkcs1Sha256,
    EcdsaSha256,
}

/// <summary>The key service has no signing key at the reference, or refused to sign with it. It names the reference only, never key material.</summary>
public sealed class SigningKeyUnavailableException(string keyRef, string reason) : Exception($"The signing key {keyRef} can't be used: {reason}")
{
    public string KeyRef { get; } = keyRef;
}

/// <summary>A stored data key: the ID that encrypted values carry, its ciphertext, and when it was created.</summary>
public sealed record StoredDataKey(string KeyId, string MasterKeyRef, byte[] Ciphertext, DateTimeOffset CreatedAt);

/// <summary>The register of data keys (integration.field_data_key): never their plaintext.</summary>
public interface IDataKeyStore
{
    Task<IReadOnlyList<StoredDataKey>> All(CancellationToken cancellationToken);

    /// <summary>Adds a key unless another instance added one after <paramref name="newerThan"/>; returns whether it was added.</summary>
    Task<bool> AddIfNoneNewer(StoredDataKey key, DateTimeOffset newerThan, CancellationToken cancellationToken);
}

/// <summary>A key service's public key as the platform keeps it: a DER SubjectPublicKeyInfo.</summary>
public static class PublicKeys
{
    /// <summary>A PEM "PUBLIC KEY" block, or the Base64 of the DER, as the key services return them; checked to be a SubjectPublicKeyInfo.</summary>
    public static byte[] FromPemOrBase64(string text)
    {
        var trimmed = text.Trim();
        byte[] der;
        if (trimmed.StartsWith("-----BEGIN", StringComparison.Ordinal))
        {
            var fields = System.Security.Cryptography.PemEncoding.Find(trimmed);
            if (!trimmed[fields.Label].SequenceEqual("PUBLIC KEY"))
            {
                throw new System.Security.Cryptography.CryptographicException("The key service returned a PEM block that is not a public key.");
            }

            der = Convert.FromBase64String(trimmed[fields.Base64Data].ToString());
        }
        else
        {
            der = Convert.FromBase64String(trimmed);
        }

        _ = System.Security.Cryptography.X509Certificates.PublicKey.CreateFromSubjectPublicKeyInfo(der, out var read);
        return read == der.Length ? der : throw new System.Security.Cryptography.CryptographicException("The public key has trailing data.");
    }
}
