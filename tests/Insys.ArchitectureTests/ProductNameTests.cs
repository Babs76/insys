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
using System.Text.RegularExpressions;
using Insys.Testing;

namespace Insys.ArchitectureTests;

/// <summary>
/// SRS-004 (A-001, design note (a)): the product is OFTSure UIP in every text a user, an integrator or a sign-in page
/// shows. These files are where that text is kept or rendered. Code names stay Insys (namespaces, projects, the
/// repository, INSYS_* settings), and the inventory is docs/product/rename-inventory.md.
/// </summary>
public sealed partial class ProductNameTests
{
    private static readonly string[] UserVisibleFiles =
    [
        "docs/api/openapi-core.json",
        "docs/api/openapi-static-data.json",
        "docs/api/openapi-platform-operator.json",
        "docs/i18n/fr/error-messages.json",
        "docs/i18n/pt/error-messages.json",
        "docs/i18n/pt/function-catalogue.json",
        "docs/i18n/pt/sign-in-messages.properties",
        "db/migrations/R__error_message_translations.sql",
        "src/Host/Insys.Api/appsettings.json",
        "deploy/keycloak/insys-realm.json",
        "deploy/helm/insys/files/insys-realm.json",
        "deploy/smoke/values.yaml",
        "deploy/preview/values.yaml",
        "deploy/preview/backup.yaml",
        "deploy/smoke/run.sh",
    ];

    [Fact]
    public void UserVisibleText_NamesTheProductOFTSureUIP_NotINSYS_SRS004()
    {
        var found = UserVisibleFiles
            .SelectMany(file => File.ReadAllLines(Path.Combine(RepositoryPaths.Root, file))
                .Select((line, i) => (file, line: i + 1, text: line))
                .Where(l => !IsComment(l.text) && FormerName().IsMatch(l.text)))
            .Select(l => $"{l.file}:{l.line}")
            .ToList();
        found.ShouldBeEmpty("SRS-004: user-visible text says OFTSure UIP; only code names (Insys.*, INSYS_* settings) keep the former name");
    }

    [Fact]
    public void TheApiDocuments_AreTitledOFTSureUIP_SRS004()
    {
        foreach (var file in UserVisibleFiles.Where(f => f.StartsWith("docs/api/", StringComparison.Ordinal)))
        {
            File.ReadAllText(Path.Combine(RepositoryPaths.Root, file)).ShouldContain("\"title\": \"OFTSure UIP", Case.Sensitive, file);
        }
    }

    // A YAML or SQL comment is read by whoever maintains the file, not shown to a user.
    private static bool IsComment(string line) => line.TrimStart() is var t && (t.StartsWith('#') || t.StartsWith("--", StringComparison.Ordinal));

    // INSYS as a word, not a setting (INSYS_UPDATE_OPENAPI) or a code name.
    [GeneratedRegex(@"\bINSYS\b(?![_-])")]
    private static partial Regex FormerName();
}
