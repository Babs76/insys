# Translations (French plan, Ade, 2 December 2026; Portuguese, NFR-022, Ade, 2 January 2027)

English is the code's own and stays the default. Each other language has a folder here, with one reviewable file per source of text:

- `fr/function-catalogue.json`: the menu's labels (domains, sub-domains and functions). `tests/Insys.Testing/CatalogueTranslations.cs` merges it into `db/migrations/R__function_catalogue.sql` when the catalogue is regenerated (`INSYS_UPDATE_SNAPSHOTS=1 dotnet test --project tests/Insys.IntegrationTests --filter "FullyQualifiedName~.FunctionCatalogueTests."`).
- `fr/error-messages.json`: the error responses' titles, one per code. `tests/Insys.Testing/ErrorMessageTranslations.cs` generates `db/migrations/R__error_message_translations.sql` from it (global message catalogue rows); details stay English, marked `detailLanguage: "en"`.
- `src/Modules/Workflow/Insys.Workflow.Application/i18n/fr/approval-types.json`: the approval types' names (BR-138), kept beside the code that embeds it (the image build leaves `docs` out); `ApprovalTypeNamesTests` fails when an entry's `en` differs from the code's.
- `src/Modules/Audit/Insys.Audit.Application/i18n/fr/audit-entry-names.json`: history entries' event type names, and later their operation names (BR-162), beside the code that embeds it; `AuditEntryNamesTests` fails when an entry's `en` differs from the code's.
- `fr/terms-from-3c.md`: terms chosen while drafting 3c, for the glossary.
- `fr/sample-data.json`: the sample tenant's code names (OFTZA's General code lists and the report names). The seed (`tools/Insys.Seed/SampleTranslations.cs`, the file embedded) adds only their `fr` labels; on the Preview, step 5 applies them through maker-checker.
- `fr/glossary.json`: the shared French insurance terms (BR-174): the front end's step 3 draft and the 3c terms merged, with the differences between them and a proposal for each, waiting for Ade (3 December 2026).

## Portuguese (NFR-022, A-001; Ade, 2 January 2027)

Portuguese is supported as French is, with the same files under `pt/` beside each French one: `pt/function-catalogue.json`, `pt/error-messages.json`, `pt/glossary.json`, `src/Modules/Workflow/Insys.Workflow.Application/i18n/pt/approval-types.json`, `src/Modules/Audit/Insys.Audit.Application/i18n/pt/audit-entry-names.json` and `src/Modules/Documents/Insys.Documents.Application/i18n/pt/document-formats.json`. The code is `pt`, as French is `fr`; the text is European Portuguese (the pt-PT norm, post-1990 spelling: prémio, registo, fatura, utilizador, ata adicional), not Brazilian. `pt/sign-in-messages.properties` is the draft of the sign-in theme's own words for the console, which owns the theme (BR-168), to add as `messages_pt.properties`. There is no `pt/sample-data.json`: the sample tenant offers no Portuguese (OQ-251). Everything is `draft-ai`, AI-drafted on 2 January 2027, for the professional insurance translator's review.

## Entries

Each entry keeps the English it translates and a status: `draft-ai` (drafted by AI, not reviewed) or `reviewed` (by the professional insurance translator, from January 2027). When the English of a code changes, regenerating fails until the entry is reviewed and its `en` updated, so a stale translation never reaches a menu. French (and Portuguese) is served only to a tenant that has it among its languages, for a request in that language.
