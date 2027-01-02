/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Billing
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
using Insys.Billing.Infrastructure.StaticData;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Integration.Contracts;
using Microsoft.Extensions.Hosting;

namespace Insys.Billing.Infrastructure;

/// <summary>
/// INT-009 (OQ-252): a fiscalisation rule that requires fiscalisation names the connector that sends the documents; the STUB connector, which validates
/// with a made-up reference, is refused in Production (the platform's production mark is the host's Production environment).
/// </summary>
internal sealed class FiscalisationRuleValidator(IHostEnvironment environment) : IStaticRecordValidator
{
    public string Schema => "billing";

    public string Table => "cfg_fiscalisation_rules";

    public string Rules => $"A rule that requires fiscalisation names its connector. {FiscalConnectors.Stub} sends nothing to a tax authority and is refused in Production.";

    public IReadOnlyDictionary<string, string[]> Validate(StaticRecord record)
    {
        var errors = new Dictionary<string, string[]>();
        if (record is not FiscalisationRules rule)
        {
            return errors;
        }

        if (rule.FiscalisationRequired && string.IsNullOrWhiteSpace(rule.ConnectorCode))
        {
            errors["connectorCode"] = ["A rule that requires fiscalisation names the connector that sends the documents."];
        }
        else if (rule.ConnectorCode == FiscalConnectors.Stub && environment.IsProduction())
        {
            errors["connectorCode"] = [$"{FiscalConnectors.Stub} sends nothing to a tax authority and is not allowed in Production."];
        }

        return errors;
    }
}
