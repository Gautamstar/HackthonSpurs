import type { ReadResult } from "../../api/types";
import { locate } from "./text";

/** One table row, from spreadsheet cells or from a transcript line with column bars. */
export interface Row {
  /** Rows of one table share this: a sheet name, or one unbroken run of lines on a page. */
  table: string;
  where: string;
  cells: string[];
}

/** Zero-based column of a cell address such as "AB12". */
const columnOf = (letters: string) => [...letters].reduce((n, c) => n * 26 + c.charCodeAt(0) - 64, 0) - 1;

/** Every row the reader preserved, in document order. Nothing is guessed from plain running text. */
export function rowsOf(reading: ReadResult): Row[] {
  const sheets = new Map<string, Row>();
  const lines: Row[] = [];
  let run = 0;
  for (const { locator, text } of reading.fragments) {
    const address = locator.kind === "cells" ? locator.range.match(/^([A-Z]+)(\d+)$/) : null;
    if (locator.kind === "cells" && address) {
      const key = `${locator.sheet}!${address[2]}`;
      const row = sheets.get(key) ?? { table: locator.sheet, where: `${locator.sheet} row ${address[2]}`, cells: [] };
      row.cells[columnOf(address[1])] = text.trim();
      sheets.set(key, row);
      continue;
    }
    const where = locate(locator);
    for (const line of text.split("\n")) {
      if (!line.includes("|")) {
        if (line.trim()) run += 1;
        continue;
      }
      if (/^[\s|:-]+$/.test(line)) continue;
      const inner = line.trim().replace(/^\||\|$/g, "");
      lines.push({ table: `${where}#${run}`, where, cells: inner.split("|").map((c) => c.replace(/[*`]/g, "").trim()) });
    }
  }
  // A sparse row has holes where cells were blank.
  return [...[...sheets.values()].map((r) => ({ ...r, cells: Array.from(r.cells, (c) => c ?? "") })), ...lines];
}

/** Read an amount such as "1,234.50" or "1234.50"; undefined when the cell is not one plain number. */
export function amountOf(raw: string) {
  const plain = raw.trim().replace(/^(?:CAD|USD|\$) ?/i, "");
  if (!/^-?(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?$/.test(plain)) return undefined;
  return Number(plain.replace(/,/g, ""));
}
