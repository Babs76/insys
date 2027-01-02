/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : IntegrationTests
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
using Insys.Testing;

namespace Insys.IntegrationTests;

/// <summary>
/// The error code catalogue has one source: the [ErrorCode] constants in code (item 8). The repeatable seed is
/// generated from them, and the database catalogue matches. To accept new codes, run with INSYS_UPDATE_SNAPSHOTS=1.
/// </summary>
public sealed class ErrorCodeCatalogueTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task SeedScript_IsGeneratedFromTheCodeConstants()
    {
        var expected = ErrorCodeSeed.Generate();
        if (Environment.GetEnvironmentVariable("INSYS_UPDATE_SNAPSHOTS") == "1")
        {
            await File.WriteAllTextAsync(ErrorCodeSeed.FilePath, expected);
        }

        File.Exists(ErrorCodeSeed.FilePath).ShouldBeTrue("Run the tests once with INSYS_UPDATE_SNAPSHOTS=1 to generate the seed.");
        (await File.ReadAllTextAsync(ErrorCodeSeed.FilePath)).ShouldBe(expected,
            "Error codes in code changed. Run with INSYS_UPDATE_SNAPSHOTS=1 and commit db/migrations/R__error_code_catalogue.sql.");
    }

    /// <summary>
    /// French plan 3c (Ade, 2 December 2026): the error titles in other languages are generated from docs/i18n/&lt;language&gt;/error-messages.json, each
    /// checked against the code's English meaning now, and loaded as global message catalogue rows.
    /// </summary>
    [Fact]
    public async Task TheTranslatedErrorTitles_AreGeneratedFromTheReviewableFiles()
    {
        var expected = ErrorMessageTranslations.Generate();
        if (Environment.GetEnvironmentVariable("INSYS_UPDATE_SNAPSHOTS") == "1")
        {
            await File.WriteAllTextAsync(ErrorMessageTranslations.FilePath, expected);
        }

        File.Exists(ErrorMessageTranslations.FilePath).ShouldBeTrue("Run the tests once with INSYS_UPDATE_SNAPSHOTS=1 to generate it.");
        (await File.ReadAllTextAsync(ErrorMessageTranslations.FilePath)).ShouldBe(expected,
            "Translations or error codes changed. Run with INSYS_UPDATE_SNAPSHOTS=1 and commit db/migrations/R__error_message_translations.sql.");
        var codes = ErrorCodeSeed.Entries().Count;
        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM channel.ref_ui_label_and_translation_bundles
             WHERE tenant_id IS NULL AND language = 'fr' AND record_status = 'ACTIVE' AND effective_to IS NULL
            """)).ShouldBe(codes, "every error code has a French title");
        (await fixture.Database.ScalarAsOwner<long>("""
            SELECT count(*) FROM channel.ref_ui_label_and_translation_bundles
             WHERE tenant_id IS NULL AND language = 'pt' AND record_status = 'ACTIVE' AND effective_to IS NULL
            """)).ShouldBe(codes, "NFR-022: every error code has a Portuguese title");
    }

    /// <summary>docs/api/error-codes.json, the codes with their wording for the front end (Ade, 18 November), is generated from the same constants.</summary>
    [Fact]
    public async Task TheFrontEndsErrorList_IsGeneratedFromTheCodeConstants_WithTheirWording()
    {
        var expected = ErrorCodeSeed.GenerateJson();
        if (Environment.GetEnvironmentVariable("INSYS_UPDATE_SNAPSHOTS") == "1")
        {
            await File.WriteAllTextAsync(ErrorCodeSeed.JsonPath, expected);
        }

        File.Exists(ErrorCodeSeed.JsonPath).ShouldBeTrue("Run the tests once with INSYS_UPDATE_SNAPSHOTS=1 to generate docs/api/error-codes.json.");
        (await File.ReadAllTextAsync(ErrorCodeSeed.JsonPath)).ShouldBe(expected,
            "Error codes or their wording changed. Run with INSYS_UPDATE_SNAPSHOTS=1 and commit docs/api/error-codes.json.");
    }

    [Fact]
    public async Task DatabaseCatalogue_HasEveryCode_WithTheSameStatusAndRetryFlag()
    {
        var mismatches = new List<string>();
        foreach (var entry in ErrorCodeSeed.Entries())
        {
            var row = await fixture.Database.ScalarAsOwner<string>("""
                SELECT http_status || '|' || retryable || '|' || message_key FROM integration.ref_error_code_catalogue
                WHERE tenant_id IS NULL AND error_code = @code AND record_status = 'ACTIVE'
                """, ("code", entry.Code));
            var expected = $"{entry.HttpStatus}|{(entry.Retryable ? "true" : "false")}|{entry.MessageKey}";
            if (row != expected)
            {
                mismatches.Add($"{entry.Code}: database '{row}', code '{expected}'");
            }
        }

        mismatches.ShouldBeEmpty();
    }
}
