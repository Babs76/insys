/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Testing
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

namespace Insys.Testing;

/// <summary>Reads stateTransitions from docs/specs/domain-model.json, so tests can compare an aggregate's state machine with the model.</summary>
public static class DomainModelSpec
{
    public static List<string> Transitions(string context, string aggregate)
    {
        using var model = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryPaths.Specs, "domain-model.json")));
        return model.RootElement.GetProperty("contexts").EnumerateArray()
            .Single(c => c.GetProperty("id").GetString() == context)
            .GetProperty("aggregates").EnumerateArray().Single(a => a.GetProperty("name").GetString() == aggregate)
            .GetProperty("stateTransitions").EnumerateArray()
            .Select(t => $"{Normalise(t.GetProperty("from").GetString()!)}-{t.GetProperty("trigger").GetString()}->{Normalise(t.GetProperty("to").GetString()!)}")
            .OrderBy(t => t, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>"Pending approval" becomes PendingApproval; triggers that are events ("Window ends") are left as they are.</summary>
    public static string Normalise(string state) => string.Concat(state.Split('-', ' ').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
}
