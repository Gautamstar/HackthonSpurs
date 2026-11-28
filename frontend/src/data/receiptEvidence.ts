import type { ReviewSummary } from "../api/reviews";
import type { Fragment } from "../api/types";

type Cell = { sheet: string; address: string; column: number; row: number };
type HeaderBlock = { sheet: string; row: number; first: string; last: string };
export type EvidenceGroup = {
  key: string;
  line?: { sheet: string; row: number; header: HeaderBlock };
  items: ReviewSummary[];
};

/** Read a literal single-cell locator as coordinates; no string value supplies an identity. */
function cell(sheet: string, address: string): Cell | undefined {
  const match = /^([A-Z]{1,3})([1-9][0-9]{0,6})$/.exec(address);
  if (!match) return undefined;
  let column = 0;
  for (const character of match[1]) column = column * 26 + character.charCodeAt(0) - 64;
  return { sheet, address, column, row: Number(match[2]) };
}

/** Identify contiguous, occupied native text cells on each heading row as structural evidence, not label semantics. */
function headerBlocks(fragments: Fragment[]) {
  const rows = new Map<string, Cell[]>();
  const textCells = new Map<string, string>();
  const blocks = new Map<string, HeaderBlock>();
  for (const fragment of fragments) {
    const loc = fragment.locator;
    if (loc.kind !== "cells" || fragment.method !== "native" || fragment.cell?.kind !== "text" || !fragment.text.trim()) continue;
    const coordinate = cell(loc.sheet, loc.range);
    if (!coordinate) continue;
    const rowKey = JSON.stringify([loc.sheet, coordinate.row]);
    const row = rows.get(rowKey) ?? [];
    row.push(coordinate);
    rows.set(rowKey, row);
    textCells.set(JSON.stringify([loc.sheet, loc.range]), fragment.text);
  }
  for (const row of rows.values()) {
    row.sort((left, right) => left.column - right.column);
    for (let begin = 0; begin < row.length;) {
      let end = begin + 1;
      while (end < row.length && row[end].column === row[end - 1].column + 1) end++;
      const { sheet, address: first, row: headerRow } = row[begin];
      const block = { sheet, row: headerRow, first, last: row[end - 1].address };
      for (let index = begin; index < end; index++) blocks.set(JSON.stringify([sheet, row[index].address]), block);
      begin = end;
    }
  }
  return { blocks, textCells };
}

/** Group by same physical worksheet row and verifiable contiguous heading block within one receipt.
 * Do not group printed assertions by shared page, make inter-document joins or compare text IDs to a demo BOM.
 */
export function groupReceiptEvidence(items: ReviewSummary[], fragments: Fragment[]): EvidenceGroup[] {
  const { blocks, textCells } = headerBlocks(fragments);
  const groups = new Map<string, EvidenceGroup>();
  for (const item of items) {
    const [primary, heading] = item.source.evidence;
    const value = primary?.locator;
    const label = heading?.locator;
    const coord = value?.kind === "cells" ? cell(value.sheet, value.range) : undefined;
    const headCoord = label?.kind === "cells" ? cell(label.sheet, label.range) : undefined;
    let line: EvidenceGroup["line"];
    if (coord && headCoord && coord.sheet === headCoord.sheet && coord.column === headCoord.column && coord.row > headCoord.row) {
      const headingKey = JSON.stringify([headCoord.sheet, headCoord.address]);
      const block = blocks.get(headingKey);
      if (block && textCells.get(headingKey) === heading.excerpt)
        line = { sheet: coord.sheet, row: coord.row, header: block };
    }
    const key = line ? JSON.stringify([line.sheet, line.row, line.header.first, line.header.last]) : item.assertionId;
    const group = groups.get(key) ?? { key, line, items: [] };
    group.items.push(item);
    groups.set(key, group);
  }
  return [...groups.values()];
}
