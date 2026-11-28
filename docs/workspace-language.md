# Workspace language

After signing in, use the language selector in the sidebar's user panel to choose
English, Español or Français. The change applies in place, including to a form
already in progress. It does not submit that form, re-run OCR or change another
user's workspace. The browser stores the language for that account's ID on this
origin; it is not synchronized across devices. If no selection has been saved,
the app uses a supported browser language, otherwise English.

| Content | Owner and behavior |
| --- | --- |
| Sign-in, navigation, account controls, Products, Review, Documents, Search, Passports, Buyer access, Users and Settings | The [frontend catalogs](../frontend/src/i18n) contain the authored interface text, including accessibility labels. Only keep UI copy here, not document content or credentials. |
| HTTP errors and known receipt warnings | Maintain the stable definition and its three public translations as described in [backend resources](backend-resources.md). The generated browser lookup also lets an existing error change language without resubmitting a request. |
| Original evidence and account data | Names, OCR transcripts, document values and original warning details remain as recorded. A localized warning summary is presentation, not a correction to its source. |

For example, two clients may request the same protected resource with
`Accept-Language: es` and `Accept-Language: fr`. If neither is signed in, both
receive HTTP 401 and code `authentication_required`; only the safe title and
`Content-Language` differ. The API uses English when no supported language is
requested. Clients must branch on the code, not on a translated title.

## Verify the flow

Install the [frontend test prerequisites](../frontend/README.md), including
its locked npm dependencies, Docker, Python Playwright and Chromium. From the
Git root, run:

```sh
node tests/quality/test_ui_copy.mjs
python -B tests/quality/test_public_locales.py
python -B tests/integration/test_problem_languages.py
python -B tests/integration/test_workspace_language.py
```

The browser suite creates a disposable Compose project with generated test
credentials. It checks all eight private routes, account changes on one
browser, independent sessions, a pending upload error delivered after a
language change, and an existing synthetic receipt. It does not use live
provider credentials or access an existing demo database.
