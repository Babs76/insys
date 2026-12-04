# French readiness inventory (1 December 2026)

Status: **inventory for Ade, nothing built.** It follows the 1 November survey (`2026-11-01-country-readiness-survey.md`, §4).

What was measured:
- **Back end:** `main` at `ee4fbbb`.
- **Front end:** `insys-console` `origin/main` at `7095394` (27 November).

Counts are measured with the commands in the appendix. Days are estimates.

**Update, 4 December 2026: superseded on "no French text".** French was built after this inventory and is on the Preview (D-54). Measured on back-end `main` at `b8f7f96`, every entry AI-drafted (`draft-ai`) for the translator's review in January 2027:
- `docs/i18n/fr/error-messages.json`: 295 messages. `function-catalogue.json`: 839 entries (menu and function labels, the 40 portal screens' public labels among them, BR-137). `glossary.json`: 162 terms. `sample-data.json`: 40 entries.
- `src/Modules/Workflow/Insys.Workflow.Application/i18n/fr/approval-types.json`: 33 approval type names (BR-138).
- On branch, not merged: 31 history event type names (BR-162). History operation names (several hundred, from the code's command names) have no French yet and read in English.
- Front end: 29 `fr.ts` files beside their `en.ts` on `insys-console` `origin/main` (counted as files, not strings; the Mac mini is off, so not re-measured there).

The rest of this report is as measured on 1 December.

**In short:** the mechanism for a second language is mostly there, and no French text exists anywhere. No non-English string is loaded by a migration, the seed or the code.
- **Correction to the localisation addendum:** §8 says sample af, zu and xh translations are loaded. That no longer holds. The seed loads those language codes, but no translated text.
- **Correction to the survey:** its estimate of 5 to 7 days of code is now about 12 to 18. The front end and the reports are counted this time.

## The survey's claims, checked again
| Claim | Now |
|---|---|
| Request language from `Accept-Language`, then the tenant's default, then English | Holds (`BuildingBlocks.Api/Security.cs:398`) |
| Static data `labels` per language | Holds: 296 `labels jsonb` columns, no non-English label loaded |
| Error messages: the mechanism works, no French | Holds: 295 codes (the survey said about 250), and no rows in the translation bundles |
| Documents: party's language, then the tenant's default, then English | Holds (`DocumentLanguages.cs`). The renderer is still the plain-text stand-in that prints raw merge-field names (OQ-056) |
| Notifications: the same chain | Holds (`Queueing.cs:48`) |
| Disclosures: no fallback | **Partly changed.** `DisclosureLanguage.Choose` (`Integration.Application/Disclosures.cs:163`) tries the party's language, then the tenant's default, then the only text if there is just one. There's still no English fallback: with two or more texts and no match, nothing is chosen |
| Text in code in `CasePortal.cs` | Holds, now at lines 129 to 130 |
| `TriggerFormats` writes the same format in every locale | Holds. It also gives XOF and RWF two decimals (`"0.00"`) |
| Function labels in English | Holds; a `labels` column now exists |
| `fr` isn't loaded | Holds |

## Inventory
| # | What and where | Measured | Second-language mechanism | French today |
|---|---|---|---|---|
| 1 | Error titles: `docs/api/error-codes.json`, `R__error_code_catalogue.sql` | 295 codes, each with a `messageKey`. 103 have English `means` and `remedy`; 192 show their kind's generic title | Yes: `channel.ref_ui_label_and_translation_bundles`, read in `MessageCatalogue.cs:69`. Details stay English, marked `detailLanguage: "en"` (`Problems.cs:173`) | No |
| 1b | Detail texts written in code | About 1,400 to 1,460 `Error.*` call sites (the count depends on which factory methods are included), plus 74 FluentValidation `.WithMessage(` | Only through one `<key>.detail` row per code. Details with values inserted can't be translated as they are | No |
| 2 | `refdata.ref_languages` | No `fr` in `db`, `tools` or `src`. The seed loads en, af, zu and xh (`OftzaSeed.cs:137`) | Yes, a data row | No |
| 3 | Wording in one language, with no language column | `claims.ref_claim_decision_reason_codes.customer_wording`, `rules.ref_decision_reason_codes.customer_wording`, `general.cfg_non_renewal_reasons.customer_wording`, `health.ref_claim_adjustment_reason_codes.member_wording` and `.provider_wording`, `workflow.ref_ombud_schemes.referral_information` and `name`, `rules.cfg_question_bank_and_questionnaires.text` and `.options`, and `wording_ref` in four clause and exclusion libraries | None: `labels` covers the display label only | No |
| 3b | Tables that do carry a language | `channel.ref_ui_label_and_translation_bundles`, `channel.cfg_disclosure_and_notice_texts`, `document.cfg_document_templates`, `product.cfg_product_template_assignments`, `communication.cfg_notification_templates`, `communication.notification`, `document.generation_request`, `channel.disclosure_acknowledgement`, `party.individual.preferred_language`, `tenant.cfg_locale_defaults.languages` | Yes | No |
| 4 | Templates the seed makes | 18 notification template codes and 4 document templates, every one `language = "en"`, all sample texts | Yes, chosen by the chain | No |
| 5 | Disclosure texts | 5 seed rows (proposal, quote, issue, renewal, claim), jurisdiction ZA, English, invented sample terms | By jurisdiction and language, with no English fallback | No. SN, CI, CD and RW each need their own |
| 6 | Merged values (`Communications.Application/Triggers/TriggerFormats.cs:48-52`) | 17 call sites (6 amounts, 8 dates, 3 numbers) | None. `ITenantFormatting` exists (country and locale) but isn't used here | n/a |
| 7 | Function catalogue (`R__function_catalogue.sql`) | 14 domains, 81 sub-domains and 744 functions (221 screens, 506 actions, 17 jobs): 839 labels, all `{"en": …}`. Also 185 distinct English `process_area` values outside `labels` | Yes for labels; none for `process_area` | No |
| 8 | Role templates and reports | 25 role templates (`Identity.Api/RoleTemplates.cs`, a plain `Name`). 32 report descriptors in 10 `Reports.cs` files, with 252 column labels and 72 parameter labels, and 32 report names in the seed's catalogue | None | No |
| 9 | Text in code shown to customers | `CasePortal.cs:129-130` (the review sentence, the raw `{reviewType}` and an ISO duration such as `P42D`), `:136` (the ombud line), `:354-355` | None | No |
| 10 | Keycloak sign-in theme | `deploy/helm/insys/files/keycloak-theme/insys/login/messages/messages_en.properties`: 7 keys. The parent theme ships its own French. The realm's `internationalizationEnabled` and `supportedLocales` are unset | Yes (Keycloak) | No |
| 11 | Front end | 31 resource files, about 7,354 keys and at least 22,000 words. No `fr` file. Only `en` is loaded, with `fallbackLng: 'en'` | Yes (i18next) | No |
| 11b | Front-end formatting | Dates and counts follow the tenant's locale (`runtime.tsx:334`). **Amounts are fixed to `en-US` by decision D-36** (`format.ts:75`), so they show `3,050.00`, not `3 050,00` | Needs D-36 changed | n/a |
| 12 | AI Assist (D-4, English first) | Number reading is English only (`NumberVerifier.cs:41`), so `1 234,50` isn't read. Personal-data detection labels and role titles are English. AIA-091 (French overlay texts are pack data) isn't in `requirements.json` | Decided: English first | No |

## Estimate
| Item | Code (estimate) | To translate (measured) | Needs a specialist |
|---|---|---|---|
| 1, 1b | 2 to 3 days: worded titles for the 192 generic codes, keyed details | 295 titles, and up to 295 details | Insurance French |
| 2 | A quarter of a day | 1 row | |
| 3 | 2 to 3 days: a language per wording row, chosen on read | Each tenant's own rows | Insurance French |
| 4 | Half a day of tests (the template engine, OQ-056, is separate) | 22 templates, with real wording still to write | Insurance French, and legal review of statutory notices |
| 5 | Half a day to a day: decide the fallback, test with a French party | Texts per country | **A local lawyer** (CIMA, the DRC, Rwanda) |
| 6 | 1 to 2 days: format by the party's language and the currency's decimals | | |
| 7, 8 | 1 to 2 days: `labels` for `process_area`, reports and role templates | 839 + 185 + 25 + 32 + 324 | Insurance French |
| 9 | 1 day: into templates or keys, durations in words | About 4 sentences | |
| 10 | A quarter of a day | 7 keys | |
| 11 | 1 to 2 days: load `fr`, revisit D-36 for amounts | About 7,354 keys | Insurance French |
| 12 | 2 to 3 days, later and by decision | Detection labels, number words | |

**Total (estimate):** about 12 to 18 days of code. About 9,100 strings to translate, plus each tenant's own wording, by a person who knows insurance French. Disclosures and statutory notices need a local lawyer in each country.

**Decisions for Ade, when a French-speaking tenant is near:** the disclosure fallback (item 5), D-36 for amounts (11b), and whether D-4 (AI Assist in English first) still stands.

## Appendix: measuring commands
```bash
jq '.codes|length' docs/api/error-codes.json; jq '[.codes[]|select(.means!=null)]|length' docs/api/error-codes.json
rg -o --glob '!*.g.cs' -g '*.cs' '\bError\.(Validation|Conflict|NotFound|Forbidden|PreconditionFailed)\(' src | wc -l
rg -n "'fr'|\"fr\"" db tools src --glob '!*.g.cs'
rg -c "^\s+labels\s+jsonb" db/migrations/*.sql
rg -n 'language = "' tools/Insys.Seed
grep -o '"[a-z][a-z]":' db/migrations/R__function_catalogue.sql | sort | uniq -c
rg -o "ReportColumnKind\.[A-Z]" src/Modules/*/Insys.*.Infrastructure/Persistence/Reports.cs | wc -l
rg -o --glob '!*.g.cs' 'TriggerFormats\.(Amount|Date|Number)\(' src | sort | uniq -c
grep -cE '^[A-Za-z0-9_.-]+\s*=' deploy/helm/insys/files/keycloak-theme/insys/login/messages/messages_en.properties
# the front end, from origin/main:
cat $(find packages apps \( -name en.ts -o -path '*/en/*.ts' \) | grep -v test) | grep -cE "^\s*'[^']+'\s*:"
```
