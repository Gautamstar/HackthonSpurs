import assert from "node:assert/strict";
import { fileURLToPath } from "node:url";
import { after, before, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";

const root = fileURLToPath(new URL("../", import.meta.url));
const bom = "10000000-0000-0000-0000-000000000001";
const costing = "20000000-0000-0000-0000-000000000002";
const origin = "30000000-0000-0000-0000-000000000003";
const productLine = "40000000-0000-0000-0000-000000000004";
const assertionId = "a".repeat(64);
const selection = { bomReceiptId: bom, costingReceiptId: costing, productKey: "PART+1 / A", revision: "Rev & 8" };
const source = { documentId: bom, sheet: "Inputs & BOM", cells: ["B12", "G12"] };
const cost = { amount: 5.25, currency: "CAD", basis: "material_per_finished_unit", source };
const result = {
  ...selection,
  denominatorComplete: true,
  totalValue: 12.5,
  knownValue: 12.5,
  regionalValue: 1,
  nonRegionalValue: 4.25,
  unknownOriginValue: 7.25,
  evidenceCoveragePercent: 42,
  regionalEvidencePercent: 8,
  costedLineCount: 2,
  missingCostLineCount: 0,
  currency: "CAD",
  costCompatibility: "revision_unconfirmed",
  finishedUnitCost: { amount: 77, currency: "USD", basis: "standard_cost_per_finished_unit", source: { ...source, documentId: costing } },
};
let vite;

before(async () => {
  globalThis.window = { addEventListener() {} };
  globalThis.document = { documentElement: { lang: "" } };
  Object.defineProperty(globalThis, "navigator", { value: { languages: ["en"] }, configurable: true });
  vite = await createServer({ root, appType: "custom", server: { middlewareMode: true, hmr: false } });
});
after(async () => { await vite?.close(); });

test("a website statement is a private, same-page citation and never a tracker calculation parameter", async () => {
  const { websiteLines } = await vite.ssrLoadModule("/src/data/trackerWebsite.ts");
  const { parseTrackerAddress, trackerQuery } = await vite.ssrLoadModule("/src/data/trackerAddress.ts");
  const fragment = (page, text) => ({ locator: { kind: "page", page }, text });
  const header = "Source URL: https://example.test/products\nCaptured: 2026-02-28";
  const claim = "Example marketing statement";
  const observed = websiteLines({ fragments: [fragment(1, header + "\n" + claim), fragment(2, claim)] });
  assert.deepEqual(observed, [{ page: 1, quote: claim, captured: "2026-02-28", url: "https://example.test/products", index: "1:3" }]);
  for (const bad of [header.replace("02-28","02-31"),header+"\n"+header,"Source URL: https://example.test/products"]) {
    assert.deepEqual(websiteLines({ fragments: [fragment(1,bad+"\n"+claim)] }), []);
  }
  const params = trackerQuery(selection).toString();
  assert.equal(parseTrackerAddress(params+"&webReceiptId="+bom+"&webLine=0:1").kind,"invalid");
  const cited = parseTrackerAddress(params+"&webReceiptId="+bom+"&webLine=1:3");
  assert.deepEqual(cited.website,{ receipt:bom, line:"1:3" });
  assert.equal(trackerQuery(cited.selection).toString(),params);
});

test("exact persisted source and scope selection round-trips without local browser state", async () => {
  const { parseTrackerAddress, trackerHref } = await vite.ssrLoadModule("/src/data/trackerAddress.ts");
  const address = trackerHref(selection);
  assert.ok(address.startsWith("#/products/tracker?"));
  assert.deepEqual(parseTrackerAddress(address.split("?")[1]), { kind: "result", selection });
  const integrated = { ...selection, costingReceiptId: undefined };
  assert.ok(!trackerHref(integrated).includes("costingReceiptId"));
  assert.deepEqual(parseTrackerAddress(trackerHref(integrated).split("?")[1]), { kind: "result", selection: integrated });
  assert.deepEqual(parseTrackerAddress(""), { kind: "pick" });
  assert.deepEqual(parseTrackerAddress("bomReceiptId=" + bom), { kind: "invalid" });
  assert.deepEqual(parseTrackerAddress(address.split("?")[1] + "&revision=other"), { kind: "invalid" });
});

test("material coverage uses the server denominator and keeps separate standard cost outside it", async () => {
  const { TrackerCoverage } = await vite.ssrLoadModule("/src/pages/TrackerCoverage.tsx");
  const html = renderToStaticMarkup(createElement(TrackerCoverage, { result }));
  assert.match(html, /Material value with origin evidence<\/dt><dd>42%<\/dd>/);
  assert.match(html, /Material value with regional origin evidence<\/dt><dd>8%<\/dd>/);
  assert.match(html, /Denominator: total BOM material value<\/dt><dd>12\.5 CAD<\/dd>/);
  assert.match(html, /77 USD/);
  assert.match(html, /Standard cost per finished unit/);
  assert.match(html, /revision cannot be confirmed/);
  assert.match(html, /not regional value content \(RVC\)/);
});

test("incomplete or zero denominators never relabel a known subtotal or fabricate coverage", async () => {
  const { TrackerCoverage } = await vite.ssrLoadModule("/src/pages/TrackerCoverage.tsx");
  const partial = renderToStaticMarkup(createElement(TrackerCoverage, {
    result: { ...result, denominatorComplete: false, totalValue: null, evidenceCoveragePercent: null,
      regionalEvidencePercent: null, missingCostLineCount: 1 },
  }));
  assert.match(partial, /Not calculable/);
  assert.match(partial, /Material value with regional origin evidence<\/dt><dd>Not calculable<\/dd>/);
  assert.match(partial, /Denominator: total BOM material value<\/dt><dd>Unknown<\/dd>/);
  assert.match(partial, /Known comparable material value<\/dt><dd>12\.5 CAD<\/dd>/);
  assert.match(partial, /unknown costs are not treated as zero/);
  const zero = renderToStaticMarkup(createElement(TrackerCoverage, {
    result: { ...result, totalValue: 0, knownValue: 0, evidenceCoveragePercent: null, regionalEvidencePercent: null },
  }));
  assert.match(zero, /Not calculable/);
  assert.match(zero, /Denominator: total BOM material value<\/dt><dd>0 CAD<\/dd>/);
});

test("prioritization focuses on missing costs and then comparable high-value unknown origins", async () => {
  const { rankTrackerGaps } = await vite.ssrLoadModule("/src/data/trackerPresentation.ts");
  const lines = [
    { extendedCost: cost, originStatus: "unknown" },
    { extendedCost: null, originStatus: "regional" },
    { extendedCost: { ...cost, amount: 9 }, originStatus: "unknown" },
    { extendedCost: { ...cost, amount: 1000, currency: "USD" }, originStatus: "unknown" },
    { extendedCost: cost, originStatus: "non_regional" },
  ];
  assert.deepEqual(rankTrackerGaps({ lines, currency: "CAD" }).map(({ index }) => index), [1, 2, 0, 3]);
  assert.deepEqual(rankTrackerGaps({ lines, currency: null }).map(({ index }) => index), [1, 0, 2, 3]);
});

test("each input keeps original citations and links to existing Review, origin and HS decisions", async () => {
  const { TrackerInputs } = await vite.ssrLoadModule("/src/pages/TrackerInputs.tsx");
  const lines = [{
    lineId: "10",
    partId: "INPUT-1",
    quantity: null,
    unit: null,
    supplier: "Example Supplier",
    lotId: null,
    extendedCost: cost,
    unitCost: null,
    suggestedHs: { value: "8302.30?", source: { ...source, cells: ["H12", "H11"] } },
    source,
    originCountry: "CA",
    originStatus: "regional",
    proofLineId: productLine,
    originProofs: [{
      documentId: origin, assertionId, version: 2, field: "manufacturingOrigin", country: "CA",
      source: { evidence: [{ locator: { kind: "page", page: 2 }, excerpt: "CA" }] },
    }],
  }, {
    lineId: "20",
    partId: "INPUT-2",
    supplier: null,
    quantity: 1,
    unit: "EA",
    lotId: null,
    extendedCost: null,
    unitCost: null,
    suggestedHs: null,
    source: { ...source, cells: ["B13"] },
    originCountry: null,
    originStatus: "unknown",
    originIssue: "origin_unlinked",
    proofLineId: null,
    originProofs: [],
  }];
  const html = renderToStaticMarkup(createElement(TrackerInputs, { lines }));
  assert.match(html, /Inputs \(2\)/);
  assert.ok(html.includes(`#/documents/${bom}/cell?sheet=Inputs+%26+BOM&amp;range=B12`));
  assert.ok(html.includes(`#/documents/${bom}/cell?sheet=Inputs+%26+BOM&amp;range=G12`));
  assert.ok(html.includes(`#/documents/${bom}/cell?sheet=Inputs+%26+BOM&amp;range=H12`));
  assert.ok(html.includes(`#/documents/${bom}/cell?sheet=Inputs+%26+BOM&amp;range=H11`));
  assert.ok(html.includes(`#/documents/${origin}/page/2`));
  assert.ok(html.includes(`#/review/${origin}/assertion/${assertionId}`));
  assert.ok(html.includes(`#/products/line/${productLine}`));
  assert.ok(html.includes(`#/review/${bom}`));
  assert.match(html, /Example Supplier/);
  assert.match(html, /Origin not established/);
  assert.match(html, /8302\.30\?/);
  assert.match(html, /not reviewed or a final classification/);
  assert.match(html, /Documentary HS suggestion<\/dt><dd>Unknown<\/dd>/);
  assert.match(html, /Create or find the cited private product line/);
});

test("Hybrid recommends an origin gap only with an entirely comparable cost basis", async () => {
  const { highestComparableGap } = await vite.ssrLoadModule("/src/data/trackerPresentation.ts");
  const line = amount => ({ extendedCost: { ...cost, amount }, originStatus: "unknown" });
  const scope = { ...result, lines: [line(1), line(8), { ...line(20), originStatus: "regional" }] };
  assert.equal(highestComparableGap(scope).index, 1);
  for (const patch of [{ denominatorComplete: false }, { totalValue: 0 }, { currency: null },
    { missingCostLineCount: 1 }, { lines: [line(8), { extendedCost: null }] },
    { lines: [line(8), { ...line(2), extendedCost: { ...cost, currency: "USD" } }] },
    { lines: [{ ...line(2), extendedCost: { ...cost, basis: "standard_cost_per_finished_unit" } }] }]) {
    assert.equal(highestComparableGap({ ...scope, ...patch }), undefined);
  }
});

test("certificate comparison never proposes an unlinked source and keeps restricted siblings visible", async () => {
  const { LinkedCertificateComparison } = await vite.ssrLoadModule("/src/pages/ReviewedCertificate.tsx");
  const link = (id, documentId, active, eligibleForReliance) => ({
    id, active, source: { documentId }, documentType: "Synthetic certificate", validTo: null,
    certificate: { eligibleForReliance, restriction: null, reviewedProofs: [] },
  });
  const first = link("one", bom, true, true), other = link("two", origin, false, true);
  const render = links => renderToStaticMarkup(createElement(LinkedCertificateComparison, { links }));
  assert.equal(render([first]), "");
  const output = render([first, other, { id: "not-a-certificate", certificate: null }]);
  for (const ref of [bom, origin]) assert.ok(output.includes("#/review/" + ref));
  assert.ok(!output.includes("not-a-certificate"));
  assert.ok(!output.includes("<button"));
  assert.notEqual(output, render([first, { ...other, active: true }]));
});
