/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Identity.Tests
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
using Insys.Identity.Domain.Access;
using Shouldly;
using Xunit;

namespace Insys.Identity.Tests;

/// <summary>OQ-190 (Ade, 19 November 2026): Identity's one rule for functions that need another.</summary>
public sealed class FunctionRequirementsTests
{
    [Fact]
    public void TheDraftRun_WithoutItsReview_IsMissingTheReview_OQ190() =>
        FunctionRequirements.Missing(["PRODUCTS", "ASSIST_PRODUCT_DRAFT_RUN"]).ShouldBe([("ASSIST_PRODUCT_DRAFT_RUN", "ASSIST_PRODUCT_DRAFT_REVIEW")]);

    [Fact]
    public void TheDraftRun_WithItsReview_OrTheReviewAlone_MissesNothing_OQ190()
    {
        FunctionRequirements.Missing(["ASSIST_PRODUCT_DRAFT_RUN", "ASSIST_PRODUCT_DRAFT_REVIEW"]).ShouldBeEmpty();
        FunctionRequirements.Missing(["ASSIST_PRODUCT_DRAFT_REVIEW"]).ShouldBeEmpty();
    }

    [Fact]
    public void TheReview_IsNeededByTheDraftRun_OQ190() => FunctionRequirements.NeededBy("ASSIST_PRODUCT_DRAFT_REVIEW").ShouldBe(["ASSIST_PRODUCT_DRAFT_RUN"]);
}
