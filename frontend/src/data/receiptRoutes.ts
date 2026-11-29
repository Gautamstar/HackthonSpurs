import type { Locator } from "../api/types";
import { t } from "../i18n/messages";

export type ReceiptLocator = Extract<Locator, { kind: "page" | "cells" | "csvCell" }>;

export type DocumentAddress =
  | { kind: "fiche"; rowKey?: string; projectionVersion?: number }
  | { kind: "reading"; locator?: ReceiptLocator; quote?: string; rowKey?: string; projectionVersion?: number }
  | { kind: "invalid" };

/** Check the receipt UUID shape before opening a private route. */
export function isReceiptId(id: string) {
  return /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(id);
}

/** Check the opaque wire identity's shape without deriving it from source fields. */
export function isAssertionId(id: string) {
  return /^[0-9a-f]{64}$/.test(id);
}

/** Link to a receipt in a private workspace screen, optionally opening a saved assertion. */
export function receiptHref(screen: "review" | "products" | "problems", receipt: string, assertion?: string) {
  return "#/" + screen + "/" + encodeURIComponent(receipt) +
    (screen === "review" && assertion ? "/assertion/" + encodeURIComponent(assertion) : "");
}

/** Link to the provisional fiche or its exact physical row in a known projection. */
export function ficheHref(receipt: string, rowKey?: string | null, projectionVersion?: number | null) {
  const path = "#/documents/" + encodeURIComponent(receipt) + "/fiche";
  return rowKey && projectionVersion ? path + "?" + new URLSearchParams({ rowKey, projectionVersion: String(projectionVersion) }) : path;
}

/** Link to the technical reading or an exact supported page, workbook or CSV coordinate. */
export function readingHref(receipt: string, locator?: ReceiptLocator) {
  const base = "#/documents/" + encodeURIComponent(receipt);
  if (!locator) return base + "/reading";
  if (locator.kind === "page") return base + "/page/" + locator.page;
  if (locator.kind === "csvCell") return base + "/csv/" + locator.row + "?" + new URLSearchParams({ column: String(locator.column) });
  return base + "/cell?" + new URLSearchParams({ sheet: locator.sheet, range: locator.range });
}

/** Build a private link to a reading with a bounded visible text cue; never rewrite its source coordinate. */
export function citedReadingHref(receipt: string, locator?: ReceiptLocator, quote?: string) {
  const href = readingHref(receipt, locator);
  const cue = quote?.trim().slice(0, 200);
  return cue ? href + (href.includes("?") ? "&" : "?") + new URLSearchParams({ quote: cue }) : href;
}

/** Convert bounded, positive decimal coordinates into safe integers without coercion. */
function positive(value: string) {
  return /^[1-9][0-9]{0,9}$/.test(value) && Number(value) <= 2_147_483_647 ? Number(value) : undefined;
}

/** Read a supported page or exact workbook/CSV cell from a Documents address. */
export function parseReadingLocator(kind: string, value: string, query: string): ReceiptLocator | undefined {
  if (kind === "page" && /^(?:[1-9]|1[0-9]|20)$/.test(value)) return { kind: "page", page: Number(value) };
  const params = new URLSearchParams(query);
  if (kind === "csv") {
    const row = positive(value), column = positive(params.get("column") ?? "");
    if (row && column && params.getAll("column").length === 1) return { kind: "csvCell", row, column };
  }
  if (kind !== "cell") return undefined;
  const sheet = params.get("sheet") ?? "";
  const range = params.get("range") ?? "";
  if (params.getAll("sheet").length === 1 && params.getAll("range").length === 1 &&
      sheet.length > 0 && sheet.length <= 31 && /^[A-Z]{1,3}[1-9][0-9]{0,6}$/.test(range))
    return { kind: "cells", sheet, range };
}

/** Resolve a private document subroute and its optional versioned fiche return target. */
export function parseDocumentAddress(segments: string[], query: string): DocumentAddress {
  const [mode = "", value = ""] = segments;
  const params = new URLSearchParams(query);
  const rowKey = params.get("rowKey") ?? undefined;
  const rawVersion = params.get("projectionVersion");
  const projectionVersion = positive(rawVersion ?? "");
  const returnToRow = !!rowKey?.trim() && new TextEncoder().encode(rowKey).length <= 256 &&
    !Array.from(rowKey).some(char => char.charCodeAt(0) < 32 || char.charCodeAt(0) === 127) &&
    params.getAll("rowKey").length === 1 && params.getAll("projectionVersion").length === 1 && !!projectionVersion;
  const pinned = returnToRow ? { rowKey, projectionVersion } : {};
  const quote = params.getAll("quote").length === 1 ? params.get("quote")?.trim().slice(0, 200) || undefined : undefined;
  if ((mode === "" || mode === "fiche") && segments.length <= 1) {
    if (rowKey !== undefined && !returnToRow || rawVersion !== null && !returnToRow) return { kind: "invalid" };
    return { kind: "fiche", ...pinned };
  }
  if (mode === "reading" && segments.length === 1) return { kind: "reading", ...pinned, quote };
  const locator = parseReadingLocator(mode, value, query);
  return locator && segments.length === (mode === "cell" ? 1 : 2) ?
    { kind: "reading", locator, ...pinned, quote } : { kind: "invalid" };
}

/** Display the original coordinate, localizing only UI labels around it. */
export function locationText(locator: Locator): string {
  switch (locator.kind) {
    case "page": return t("documentReading.page") + locator.page;
    case "sheet": return locator.sheet;
    case "cells": return locator.sheet + " · " + locator.range;
    case "csvCell": return t("documentReading.row") + locator.row + t("documentReading.column") + locator.column;
  }
}
