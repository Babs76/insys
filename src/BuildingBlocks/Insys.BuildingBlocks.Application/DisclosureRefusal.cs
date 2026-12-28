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
using Insys.BuildingBlocks.Contracts;
using Insys.BuildingBlocks.Domain;

namespace Insys.BuildingBlocks.Application;

/// <summary>
/// The refusal when a step's mandatory disclosures aren't acknowledged (F060): it names the point and the notices, and (DE-039) what the console needs to open
/// each notice already filled in: the notices with their jurisdiction, language and text version, the party, and the business record the step acts on
/// (null on a step with no record yet, a Health enrolment). Its code and wording are unchanged.
/// </summary>
public static class DisclosureRefusal
{
    public static Error For(string displayPoint, IReadOnlyList<DisclosureNotice> notices, Guid partyId, string? businessRefType, Guid? businessRefId) =>
        new(ErrorCodes.DisclosureRequired, $"The {displayPoint} disclosures aren't acknowledged yet.", ErrorKind.Conflict)
        {
            Extensions = new Dictionary<string, object?>
            {
                ["displayPoint"] = displayPoint,
                ["noticeTypes"] = notices.Select(n => n.NoticeType).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
                ["notices"] = notices,
                ["partyId"] = partyId,
                ["businessRefType"] = businessRefType,
                ["businessRefId"] = businessRefId,
            },
        };
}
