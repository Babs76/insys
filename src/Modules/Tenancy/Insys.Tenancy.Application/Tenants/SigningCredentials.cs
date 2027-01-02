/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Tenancy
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
using System.Security.Cryptography.X509Certificates;
using FluentValidation;
using Insys.BuildingBlocks.Application.Auditing;
using Insys.BuildingBlocks.Application.Context;
using Insys.BuildingBlocks.Application.Messaging;
using Insys.BuildingBlocks.Application.Security;
using Insys.BuildingBlocks.Domain;
using Insys.Tenancy.Domain.Tenants;
using Microsoft.Extensions.Logging;

namespace Insys.Tenancy.Application.Tenants;

// A tenant's signing credential (DOC-005, BIL-010; A-001 design note (i), row "Signing"; OQ-235 slice 4, decided by Ade on 2 January 2027: the
// certificate is the tenant's own). Platform operators load and approve it as the target tenant (TEN-007), as they do the tenant's other onboarding facts.

/// <param name="KeyRef">The tenant's signing key in the key service: a Transit key name (OpenBao), a key ID (DEW KMS), or a local reference.</param>
/// <param name="Certificate">The X.509 certificate the tenant's authority issued for that key: PEM ("-----BEGIN CERTIFICATE-----") or Base64 DER. Never a private key.</param>
public sealed record LoadSigningCredential(Guid TenantId, string KeyRef, string Certificate, long ExpectedVersion)
    : ICommand<SigningCredentialLoaded>, ITargetTenantRequest, IVersionedCommand
{
    public Guid TargetTenantId => TenantId;
}

/// <param name="RowVersion">The tenant's version after the load, for the next If-Match.</param>
public sealed record SigningCredentialLoaded(Guid Id, long RowVersion);

public sealed record ApproveSigningCredential(Guid TenantId, Guid CredentialId, long ExpectedVersion) : ICommand<long>, ITargetTenantRequest, IVersionedCommand
{
    public Guid TargetTenantId => TenantId;
}

public sealed record WithdrawSigningCredential(Guid TenantId, Guid CredentialId, string Reason, long ExpectedVersion) : ICommand<long>, ITargetTenantRequest, IVersionedCommand
{
    public Guid TargetTenantId => TenantId;
}

/// <param name="Status">PENDING (waiting for a second operator), APPROVED or WITHDRAWN.</param>
/// <param name="InForce">The one documents are signed under now: the latest approved, not withdrawn, whose certificate is valid.</param>
public sealed record SigningCredentialView(Guid Id, string KeyRef, string Subject, string Issuer, string SerialNumber, string ThumbprintSha256, DateTimeOffset NotBefore,
    DateTimeOffset NotAfter, [property: OneOf("PENDING", "APPROVED", "WITHDRAWN")] string Status, Guid LoadedBy, DateTimeOffset LoadedAt, Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt, Guid? WithdrawnBy, DateTimeOffset? WithdrawnAt, string? WithdrawalReason, bool InForce);

public sealed record ListSigningCredentials(Guid TenantId) : IQuery<IReadOnlyList<SigningCredentialView>>, ITargetTenantRequest
{
    public Guid TargetTenantId => TenantId;
}

public sealed class LoadSigningCredentialValidator : AbstractValidator<LoadSigningCredential>
{
    public LoadSigningCredentialValidator()
    {
        RuleFor(c => c.KeyRef).NotEmpty().MaximumLength(200).Must(k => k.All(ch => !char.IsControl(ch) && !char.IsWhiteSpace(ch)))
            .WithMessage("keyRef is the key's reference in the key service, without spaces.");
        RuleFor(c => c.Certificate).NotEmpty().MaximumLength(32_000);
    }
}

public sealed class WithdrawSigningCredentialValidator : AbstractValidator<WithdrawSigningCredential>
{
    public WithdrawSigningCredentialValidator() => RuleFor(c => c.Reason).NotEmpty().MaximumLength(2000);
}

/// <summary>The rules a signing credential's certificate meets, and which of a tenant's credentials is in force.</summary>
public static class SigningCredentials
{
    /// <summary>
    /// The certificate alone, read from PEM or Base64 DER: refused when it carries a private key (a PKCS #12 file or a PEM PRIVATE KEY block), when it is
    /// not yet valid or has expired, or when its key usage rules out signing.
    /// </summary>
    public static Result<(X509Certificate2 Certificate, SigningCertificate Facts)> Read(string text, DateTimeOffset now)
    {
        if (text.Contains("PRIVATE KEY", StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation(TenancyErrorCodes.SigningCertificateInvalid, "Load the certificate only: a private key is never given to the platform; it stays in the key service.");
        }

        X509Certificate2 certificate;
        try
        {
            var trimmed = text.Trim();
            var der = trimmed.StartsWith("-----BEGIN", StringComparison.Ordinal) ? Pem(trimmed) : Convert.FromBase64String(trimmed);
            certificate = X509CertificateLoader.LoadCertificate(der);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return Error.Validation(TenancyErrorCodes.SigningCertificateInvalid, "certificate is not an X.509 certificate in PEM or Base64 DER.");
        }

        if (certificate.HasPrivateKey)
        {
            certificate.Dispose();
            return Error.Validation(TenancyErrorCodes.SigningCertificateInvalid, "Load the certificate only: it carries a private key, which stays in the key service.");
        }

        if (now < certificate.NotBefore || now >= certificate.NotAfter)
        {
            var (from, to) = (certificate.NotBefore, certificate.NotAfter);
            certificate.Dispose();
            return Error.Validation(TenancyErrorCodes.SigningCertificateInvalid, $"The certificate is valid from {from:u} to {to:u}, not now.");
        }

        if (certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault() is { } usage
            && (usage.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) == 0)
        {
            certificate.Dispose();
            return Error.Validation(TenancyErrorCodes.SigningCertificateInvalid, "The certificate's key usage allows neither digital signature nor non-repudiation.");
        }

        return (certificate, new SigningCertificate(certificate.RawData, certificate.Subject, certificate.Issuer, certificate.SerialNumber,
            Convert.ToHexStringLower(SHA256.HashData(certificate.RawData)), certificate.NotBefore.ToUniversalTime(), certificate.NotAfter.ToUniversalTime()));
    }

    /// <summary>The one in force at an instant: the latest approved, not withdrawn, whose certificate is valid then; null when there is none.</summary>
    public static SigningCredential? InForce(IEnumerable<SigningCredential> credentials, DateTimeOffset at) =>
        credentials.Where(c => c.Status == SigningCredentialStatus.Approved && c.NotBefore <= at && at < c.NotAfter).MaxBy(c => c.ApprovedAt);

    private static byte[] Pem(string text)
    {
        var fields = PemEncoding.Find(text);
        return text[fields.Label].SequenceEqual("CERTIFICATE") ? Convert.FromBase64String(text[fields.Base64Data].ToString())
            : throw new CryptographicException("Not a CERTIFICATE block.");
    }
}

internal sealed class SigningCredentialHandlers(ITenantRepository tenants, IExecutionContext execution, IClock clock, IAuditTrail audit, IKeyManagementService keys,
    ILogger<SigningCredentialHandlers> logger) :
    ICommandHandler<LoadSigningCredential, SigningCredentialLoaded>,
    ICommandHandler<ApproveSigningCredential, long>,
    ICommandHandler<WithdrawSigningCredential, long>
{
    public async Task<Result<SigningCredentialLoaded>> Handle(LoadSigningCredential command, CancellationToken cancellationToken)
    {
        var operatorId = Operator.Require(execution);
        if (operatorId.IsFailure)
        {
            return operatorId.Error;
        }

        var tenant = await Operator.Load(tenants, command.TenantId, command.ExpectedVersion, cancellationToken);
        if (tenant.IsFailure)
        {
            return tenant.Error;
        }

        var now = clock.UtcNow;
        var read = SigningCredentials.Read(command.Certificate, now);
        if (read.IsFailure)
        {
            return read.Error;
        }

        using var certificate = read.Value.Certificate;
        // The certificate must be for the key the key service holds at the reference: its public key, compared as a SubjectPublicKeyInfo.
        byte[] held;
        try
        {
            held = await keys.SigningPublicKey(command.KeyRef, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning("The key service gave no signing key for a tenant's signing credential ({ExceptionType})", e.GetType().Name);
            return Error.Validation(TenancyErrorCodes.SigningKeyMismatch, "The key service has no signing key at that reference, or could not be asked for it.");
        }

        if (!held.AsSpan().SequenceEqual(certificate.PublicKey.ExportSubjectPublicKeyInfo()))
        {
            return Error.Validation(TenancyErrorCodes.SigningKeyMismatch, "The certificate was not issued for the key at that reference: their public keys differ.");
        }

        var loaded = tenant.Value.LoadSigningCredential(command.KeyRef, read.Value.Facts, operatorId.Value, now);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        audit.Record(new AuditEntry("TENANT", "LoadSigningCredential", nameof(Tenant), command.TenantId.ToString(),
            new Dictionary<string, string?>
            {
                ["credentialId"] = loaded.Value.ToString(), ["keyRef"] = command.KeyRef, ["subject"] = read.Value.Facts.Subject,
                ["thumbprintSha256"] = read.Value.Facts.ThumbprintSha256, ["notAfter"] = read.Value.Facts.NotAfter.ToString("O"),
            }));
        return new SigningCredentialLoaded(loaded.Value, tenant.Value.RowVersion);
    }

    public Task<Result<long>> Handle(ApproveSigningCredential command, CancellationToken cancellationToken) =>
        Change(command.TenantId, command.ExpectedVersion, "ApproveSigningCredential", command.CredentialId,
            (tenant, by) => tenant.ApproveSigningCredential(command.CredentialId, by, clock.UtcNow), cancellationToken);

    public Task<Result<long>> Handle(WithdrawSigningCredential command, CancellationToken cancellationToken) =>
        Change(command.TenantId, command.ExpectedVersion, "WithdrawSigningCredential", command.CredentialId,
            (tenant, by) => tenant.WithdrawSigningCredential(command.CredentialId, command.Reason, by, clock.UtcNow), cancellationToken);

    private async Task<Result<long>> Change(Guid tenantId, long expectedVersion, string action, Guid credentialId, Func<Tenant, Guid, Result> change,
        CancellationToken cancellationToken)
    {
        var operatorId = Operator.Require(execution);
        if (operatorId.IsFailure)
        {
            return operatorId.Error;
        }

        var tenant = await Operator.Load(tenants, tenantId, expectedVersion, cancellationToken);
        if (tenant.IsFailure)
        {
            return tenant.Error;
        }

        var result = change(tenant.Value, operatorId.Value);
        if (result.IsFailure)
        {
            return result.Error;
        }

        audit.Record(new AuditEntry("TENANT", action, nameof(Tenant), tenantId.ToString(), new Dictionary<string, string?> { ["credentialId"] = credentialId.ToString() }));
        return tenant.Value.RowVersion;
    }
}

internal sealed class ListSigningCredentialsHandler(ITenantRepository tenants, IClock clock) : IQueryHandler<ListSigningCredentials, IReadOnlyList<SigningCredentialView>>
{
    public async Task<Result<IReadOnlyList<SigningCredentialView>>> Handle(ListSigningCredentials query, CancellationToken cancellationToken)
    {
        if (await tenants.Get(query.TenantId, cancellationToken) is not { } tenant)
        {
            return Error.NotFound(ErrorCodes.NotFound, "The tenant was not found.");
        }

        var inForce = SigningCredentials.InForce(tenant.SigningCredentials, clock.UtcNow);
        return tenant.SigningCredentials.OrderByDescending(c => c.LoadedAt).Select(c => new SigningCredentialView(c.Id, c.KeyRef, c.Subject, c.Issuer, c.SerialNumber,
            c.ThumbprintSha256, c.NotBefore, c.NotAfter, c.Status.ToString().ToUpperInvariant(), c.LoadedBy, c.LoadedAt, c.ApprovedBy, c.ApprovedAt, c.WithdrawnBy,
            c.WithdrawnAt, c.WithdrawalReason, ReferenceEquals(c, inForce))).ToList();
    }
}
