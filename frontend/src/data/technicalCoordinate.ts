import type { ReadResult } from "../api/types";
import type { ReceiptLocator } from "./receiptRoutes";

/** Verify page/cell presence against original fragments and explicit blank metadata, not just nonempty excerpts. */
export function containsCoordinate(result: ReadResult, target: ReceiptLocator) {
  if (target.kind === "cells") return result.fragments.some(({ locator: l }) =>
    l.kind === "cells" && l.sheet === target.sheet && l.range === target.range) ||
    !!result.workbook?.sheets.some(s => s.name === target.sheet && s.nonValueCells.some(c => c.address === target.range));
  if (target.kind === "csvCell") return [...result.fragments.map(f => f.locator), ...result.csv?.blankCells ?? []]
    .some(l => l.kind === "csvCell" && l.row === target.row && l.column === target.column);
  return result.fragments.some(({ locator: l }) => l.kind === "page" && l.page === target.page);
}
