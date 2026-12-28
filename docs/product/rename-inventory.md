# Rename inventory: INSYS to OFTSure UIP (SRS-004)

The product is named OFTSure UIP in every user-visible text (SRS addendum A-001, SRS-004; design note (a), approved by Ade on 28 December 2026). This is where the back end keeps that text. `ProductNameTests` refuses the former name in the files that hold it.

## Changed (branch `a001-rename`)
| Where | What a user sees |
|---|---|
| `src/BuildingBlocks/Insys.BuildingBlocks.Api/ApiDocuments.cs` | The three API documents' titles: OFTSure UIP API, OFTSure UIP static data API, OFTSure UIP platform operator API |
| API descriptions in the modules' `*Module.cs` files and `StaticDataEndpoints.cs` | Operation and field descriptions in `docs/api/openapi-*.json` |
| `src/BuildingBlocks/Insys.BuildingBlocks.Domain/ErrorCodes.cs`, `docs/i18n/fr/error-messages.json` | Error messages in English and French, and so `db/migrations/R__error_message_translations.sql` and `docs/api/error-codes.json` |
| Identity and Assist validation and refusal messages | Messages returned to the caller |
| `src/Host/Insys.Api/appsettings.json` | AI Assist's prompts, so the model names the product correctly in its explanations |
| `deploy/keycloak/insys-realm.json`, `deploy/helm/insys/files/insys-realm.json` | The realm's display name and the clients' names on Keycloak's pages |
| `deploy/smoke/values.yaml`, `deploy/preview/values.yaml` | The realm display name in the smoke test and on the Preview, at its next upgrade |
| `deploy/preview/backup.yaml`, `deploy/preview/preview.sh` | The Preview's nightly backup notice and its alert email's sender and subject; the sender name of Keycloak's email on the Preview |
| `deploy/smoke/run.sh` | The smoke test's check of the sign-in page's title |
| Source file headers | `PRODUCT : OFTSure UIP` (`4a0320d`) |

## Stays, and why
| What | Why |
|---|---|
| `Insys.*` namespaces, projects, the `insys` repository, database schemas, the `insys` realm and client ids | Code names stay (CLAUDE.md, SRS-004) |
| `INSYS_*` settings and environment variables | Code names |
| Versioned migrations up to V0163, headers included | An applied migration is never edited (ADR-021) |
| The Keycloak login theme (`deploy/helm/insys/files/keycloak-theme/insys/`, its `insysProductName=INSYS Demo`) | The console owns the theme: it is copied from `insys-console` at an approved commit with its hashes (BR-168). The console renames it, and the back end then syncs the new commit. |
| `INSYS AI-1 SAMPLE PRODUCT DOCUMENT` and `INSYS AI-3 SAMPLE TENANT DOCUMENT` | Markers inside the development stand-in's sample documents, matched by the stand-in. They are never shown to a user. |
| Code comments and documentation history | Not shown to users. Documents already issued stay as issued (design note (a)). |
