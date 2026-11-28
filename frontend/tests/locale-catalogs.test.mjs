import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";

/** Read the bundled UI catalog for language; test the authored files rather than generated output. */
function readCatalog(language) {
  return JSON.parse(readFileSync(new URL(`../src/i18n/${language}.json`, import.meta.url), "utf8"));
}

/** List all indexed substitutions in copy, in canonical order so languages may reorder them. */
function placeholders(copy) {
  return Array.from(copy.matchAll(/\{(\d+)\}/g), (match) => match[1]).sort();
}

const english = readCatalog("en");
for (const language of ["es", "fr"]) {
  test(`${language} has every source key, no extras and the same interpolation slots`, () => {
    const translated = readCatalog(language);
    assert.deepEqual(Object.keys(translated).sort(), Object.keys(english).sort());
    for (const [key, source] of Object.entries(english)) {
      assert.equal(typeof translated[key], "string", key);
      assert.ok(translated[key].trim(), key);
      assert.deepEqual(placeholders(translated[key]), placeholders(source), key);
    }
  });
}
