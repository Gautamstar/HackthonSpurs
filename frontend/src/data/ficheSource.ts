import { ficheCursor } from "./fichePaging";
import type { ObservedLocation, RowSelection } from "../api/observations";
import { locationText, readingHref, type ReceiptLocator } from "./receiptRoutes";
import { t } from "../i18n/messages";

/** Translate only supported source coordinates; never substitute the first cell or page for a missing locator. */
export function receiptLocation(loc: ObservedLocation): ReceiptLocator | undefined {
  if (loc.kind === "cells" && loc.sheet && loc.range && /^[A-Z]{1,3}[1-9][0-9]{0,6}$/.test(loc.range))
    return { kind: "cells", sheet: loc.sheet, range: loc.range };
  if (loc.kind === "csvCell" && loc.row && loc.column) return { kind: "csvCell", row: loc.row, column: loc.column };
  if (loc.kind === "page" && loc.page) return { kind: "page", page: loc.page };
}

/** Format the finest published coordinate, keeping physical visual bands distinct from transcript lines. */
export function sourceLabel(loc: ObservedLocation) {
  const base = receiptLocation(loc);
  if (!base && loc.kind === "csvCell" && loc.row && !loc.column) return t("fiche.csvRow", loc.row);
  if (!base) return t("fiche.unavailableLocation");
  const labels = [locationText(base)];
  if (loc.kind === "page") {
    if (loc.fragment) labels.push(t("fiche.fragment", loc.fragment));
    if (loc.line) labels.push(t("fiche.line", loc.line));
    if (loc.row) labels.push(t("fiche.band", loc.row));
  }
  return labels.join(" · ");
}

/** Open the exact source and carry only the pinned row identity, never an excerpt or arbitrary return URL. */
export function ficheSourceHref(selection: RowSelection, loc: ObservedLocation) {
  const target = receiptLocation(loc);
  if (!target) return;
  const [path, existing] = readingHref(selection.documentId, target).split("?");
  const query = new URLSearchParams(existing);
  const [origin, current = ""] = window.location.hash.split("?");
  const cursor = ficheCursor(new URLSearchParams(current).get("after"));
  if (cursor && origin === "#/documents/" + encodeURIComponent(selection.documentId) + "/fiche") query.set("after", cursor);
  query.set("rowKey", selection.rowKey);
  query.set("projectionVersion", String(selection.projectionVersion));
  if (loc.kind === "page") for (const key of ["fragment", "line", "row"] as const)
    if (loc[key]) query.set(key, String(loc[key]));
  return path + "?" + query;
}

/** Read a bounded, same-receipt back target and exact page qualifiers from the technical view's query. */
export function sourceContext(documentId: string, query: URLSearchParams) {
  const rowKey = query.get("rowKey");
  const version = query.get("projectionVersion") ?? "";
  if (!rowKey || rowKey.length > 256 || !/^[1-9]\d{0,8}$/.test(version)) return;
  const selection = { documentId, rowKey, projectionVersion: Number(version) };
  const number = (key: string) => /^[1-9]\d{0,6}$/.test(query.get(key) ?? "") ? Number(query.get(key)) : undefined;
  return { selection, fragment: number("fragment"), line: number("line"), row: number("row") };
}
