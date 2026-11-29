import assert from "node:assert/strict";
import { fileURLToPath } from "node:url";
import { after, before, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";

let vite, websiteLines, Choices;
before(async () => {
  globalThis.window = { addEventListener() {} };
  globalThis.document = { documentElement: { lang: "" } };
  Object.defineProperty(globalThis, "navigator", { value: { languages: ["en"] }, configurable: true });
  vite = await createServer({ root: fileURLToPath(new URL("../", import.meta.url)), appType: "custom",
    optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false } });
  ({ websiteLines } = await vite.ssrLoadModule("/src/data/trackerWebsite.ts"));
  ({ WebsiteClaimChoices: Choices } = await vite.ssrLoadModule("/src/pages/TrackerWebsite.tsx"));
});
after(async () => { await vite?.close(); });

/** Create a private printed fragment on the given synthetic page. */
function fragment(text, page = 1) { return { locator: { kind: "page", page }, text }; }

const header = "Source URL: https://capture.example.test/items\nCaptured: 2026-02-28";
const quote = "A printed claim, not origin evidence";
test("malformed duplicates, invalid dates, embedded credentials and split markers are not attributable", () => {
  for (const text of [header + "\nCaptured: unknown", header + "\n Source URL : ftp://untrusted.invalid",
    header.replace("02-28", "02-30"), header.replace("https://", "https://fixture@example.test/"),
    header.replace("https://", "https:///invalid host/")]) {
    assert.deepEqual(websiteLines({ fragments: [fragment(text + "\n" + quote)] }), []);
  }
  assert.deepEqual(websiteLines({ fragments: [fragment(header.split("\n")[0]), fragment("Captured: 2026-02-28\n" + quote)] }), []);
});
test("equal text in distinct captures on the same printed page remains visibly distinguishable before selection", () => {
  const lines = websiteLines({ fragments: [fragment(header + "\n" + quote),
    fragment(header.replace("02-28", "03-01") + "\n" + quote)] });
  assert.deepEqual(lines.map(x => x.index), ["1:3", "2:3"]);
  const html = renderToStaticMarkup(createElement("select", null, createElement(Choices, { lines })));
  assert.match(html, /2026-02-28 · capture\.example\.test · page 1, excerpt 1, line 3/);
  assert.match(html, /2026-03-01 · capture\.example\.test · page 1, excerpt 2, line 3/);
  assert.doesNotMatch(html, /href=|<a\s/);
});
