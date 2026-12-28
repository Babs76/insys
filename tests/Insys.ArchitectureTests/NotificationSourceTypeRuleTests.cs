/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : ArchitectureTests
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
using System.Reflection;
using System.Text.RegularExpressions;
using Insys.Communications.Application.Triggers;
using Insys.Communications.Contracts;
using Insys.Testing;

namespace Insys.ArchitectureTests;

/// <summary>
/// DE-052: the notifications list declares the source types INSYS's own notices use, so a console offers them all. A module that queues a notice
/// about a new kind of record must add it to <see cref="NotificationSourceTypes.Known"/>.
/// </summary>
public sealed partial class NotificationSourceTypeRuleTests
{
    [Fact]
    public void EverySourceTypeANoticeIsQueuedWith_IsDeclared_DE052()
    {
        var source = string.Join('\n', Directory.EnumerateFiles(Path.Combine(RepositoryPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText));
        var literal = QueuedWithLiteral().Matches(source).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        literal.ShouldContain("HEALTH_SCHEME", "the rule reads the modules' notice requests");
        var triggers = typeof(TriggerSources).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!);

        literal.Concat(triggers).Except(NotificationSourceTypes.Known).ShouldBeEmpty("add it to NotificationSourceTypes.Known");
    }

    [GeneratedRegex("""NotificationRequested\(\s*[\w.]+,\s*[\w.]+,\s*"([A-Z_]+)"\s*,""")]
    private static partial Regex QueuedWithLiteral();
}
