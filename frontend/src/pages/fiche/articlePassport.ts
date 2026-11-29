import type { ObservedRow, RowSelection } from "../../api/observations";
import { validCaseRow } from "../../api/proofCases";
import { anchorFor } from "../../data/dpp/anchor";

/** Offer the same exact workbook anchor that the private passport route will revalidate. */
export function articlePassportHref(selection: RowSelection, row: ObservedRow) {
  if (row.rowKey !== selection.rowKey || !validCaseRow(selection)) return;
  if (row.kind === "material" && row.locator.kind === "page" && row.fields.some(f => f.field === "partId" &&
    f.status === "candidate" && f.literal?.trim() && f.evidence.some(e => e.locator.page === row.locator.page)))
    return "#/passports/" + encodeURIComponent(selection.documentId);
  if (!anchorFor(selection.documentId, row)) return;
  return "#/passports/" + encodeURIComponent(selection.documentId) + "?" + new URLSearchParams({
    rowKey: selection.rowKey, projectionVersion: String(selection.projectionVersion),
  });
}
