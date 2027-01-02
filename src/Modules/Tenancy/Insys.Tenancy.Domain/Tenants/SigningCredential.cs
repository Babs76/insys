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
using Insys.BuildingBlocks.Domain;

namespace Insys.Tenancy.Domain.Tenants;

public enum SigningCredentialStatus
{
    Pending,
    Approved,
    Withdrawn,
}

/// <summary>The certificate's facts, read from it when it is loaded: it is kept whole (DER, public only) beside them.</summary>
public sealed record SigningCertificate(byte[] Der, string Subject, string Issuer, string SerialNumber, string ThumbprintSha256, DateTimeOffset NotBefore,
    DateTimeOffset NotAfter);

/// <summary>
/// A tenant's signing credential (DOC-005, BIL-010; A-001 design note (i), row "Signing"; OQ-235 slice 4): the reference of its asymmetric key in the key
/// service and the certificate its chosen authority issued for that key, loaded by a platform operator and approved by a second (SRS-002). Only the public
/// certificate is held: the private key never leaves the key service. Part of the tenant register's aggregate, as its status history is.
/// </summary>
public sealed class SigningCredential : Entity<Guid>, ITenantScoped
{
    private SigningCredential()
    {
    }

    public Guid TenantId { get; private set; }

    public string KeyRef { get; private set; } = "";

    public byte[] Certificate { get; private set; } = [];

    public string Subject { get; private set; } = "";

    public string Issuer { get; private set; } = "";

    public string SerialNumber { get; private set; } = "";

    public string ThumbprintSha256 { get; private set; } = "";

    public DateTimeOffset NotBefore { get; private set; }

    public DateTimeOffset NotAfter { get; private set; }

    public SigningCredentialStatus Status { get; private set; }

    public Guid LoadedBy { get; private set; }

    public DateTimeOffset LoadedAt { get; private set; }

    public Guid? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public Guid? WithdrawnBy { get; private set; }

    public DateTimeOffset? WithdrawnAt { get; private set; }

    public string? WithdrawalReason { get; private set; }

    internal static SigningCredential Load(Guid tenantId, string keyRef, SigningCertificate certificate, Guid by, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), TenantId = tenantId, KeyRef = Guard.MaxLength(Guard.NotNullOrWhiteSpace(keyRef), 200), Certificate = certificate.Der,
        Subject = Guard.MaxLength(certificate.Subject, 500), Issuer = Guard.MaxLength(certificate.Issuer, 500), SerialNumber = Guard.MaxLength(certificate.SerialNumber, 100),
        ThumbprintSha256 = certificate.ThumbprintSha256, NotBefore = certificate.NotBefore, NotAfter = certificate.NotAfter, Status = SigningCredentialStatus.Pending,
        LoadedBy = by, LoadedAt = now,
    };

    internal Result Approve(Guid by, DateTimeOffset now)
    {
        if (Status != SigningCredentialStatus.Pending)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "Only a signing credential waiting for approval can be approved.");
        }

        var different = MakerChecker.EnsureDifferentPeople(LoadedBy.ToString(), by.ToString());
        if (different.IsFailure)
        {
            return different;
        }

        if (now >= NotAfter)
        {
            return Error.Validation(TenancyErrorCodes.SigningCertificateInvalid, "The certificate has expired; load a current one.");
        }

        Status = SigningCredentialStatus.Approved;
        ApprovedBy = by;
        ApprovedAt = now;
        return Result.Success();
    }

    internal Result Withdraw(Guid by, string reason, DateTimeOffset now)
    {
        if (Status == SigningCredentialStatus.Withdrawn)
        {
            return Error.Conflict(ErrorCodes.InvalidStateTransition, "The signing credential is already withdrawn.");
        }

        Status = SigningCredentialStatus.Withdrawn;
        WithdrawnBy = by;
        WithdrawnAt = now;
        WithdrawalReason = Guard.MaxLength(Guard.NotNullOrWhiteSpace(reason), 2000);
        return Result.Success();
    }
}
