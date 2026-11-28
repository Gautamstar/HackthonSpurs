import type { Locator } from "../api/types";
import { t } from "../i18n/messages";

export type ReceiptLocator = Extract<Locator, { kind: "page" | "cells" }>;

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

/** Link to a receipt and, when supplied, the page or exact worksheet cell that was cited. */
export function readingHref(receipt: string, locator?: ReceiptLocator) {
  const base = "#/documents/" + encodeURIComponent(receipt);
  if (!locator) return base;
  if (locator.kind === "page") return base + "/page/" + locator.page;
  return base + "/cell?" + new URLSearchParams({ sheet: locator.sheet, range: locator.range });
}

/** Read a supported page or exact single-cell locator from a Documents address. */
export function parseReadingLocator(kind: string, value: string, query: string): ReceiptLocator | undefined {
  if (kind === "page" && /^(?:[1-9]|1[0-9]|20)$/.test(value)) return { kind: "page", page: Number(value) };
  if (kind !== "cell") return undefined;
  const params = new URLSearchParams(query);
  const sheet = params.get("sheet") ?? "";
  const range = params.get("range") ?? "";
  if (sheet.length > 0 && sheet.length <= 31 && /^[A-Z]{1,3}[1-9][0-9]{0,6}$/.test(range))
    return { kind: "cells", sheet, range };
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
