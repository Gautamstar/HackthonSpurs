import { namedIn, sameCompany } from "../intake/company";
import { sectionsIn, type Scanned } from "../intake/scanned";
import { rowsOf } from "../intake/tables";
import { escapeRegExp, findCountry } from "../intake/text";
import type { SourceRef } from "../types";
import type { BomRow, Fact, Lot } from "./model";

const LOT_NUMBER = /(?:num[ée]ro de lot|lot (?:number|no\.?|n[°º]\.?)|heat (?:number|no\.?))\s*:?\s*(\d{2}-\d{3,5})/gi;
const RECYCLED = /(?:contenu recyclé|recycled content)[^\d%]{0,20}?(\d{1,3}(?:[.,]\d+)?) ?%/gi;
const CAST = /(?:pays de coulée|coulée? (?=aux? |en |à )|cast(?:ing)? (?:in|country))\s*:?\s*(.{2,60})/i;
/** A line of a per-lot table: lot, recycled share, then carbon per kilogram. */
const LOT_ROW = /(?<![\w-])(\d{2}-\d{3,5})[ |]+(\d{1,3}(?:[.,]\d+)?) ?%[ |]+(\d+(?:[.,]\d+)?) ?kg ?CO[2₂]e?\/kg/gi;

const percent = (v: string) => `${v.replace(",", ".")} %`;
const perKg = (v: string) => `${v.replace(",", ".")} kg CO2e/kg`;

function add(list: Fact[], value: string, source: SourceRef) {
  if (!list.some((f) => f.value === value && f.source.file === source.file)) list.push({ value, source });
}

/** The lot's own recycled share. A figure introduced as typical describes the alloy instead. */
function recycledShare(text: string) {
  return [...text.matchAll(RECYCLED)].find((m) =>
    !/typi(?:cal|que)/i.test(`${text.slice(Math.max(0, m.index - 30), m.index).split(".").pop()}${m[0]}`))?.[1];
}

/**
 * Lots of the product's parts, gathered from mill certificates, per-lot tables and receiving
 * records. A lot belongs to one supplier, so equal numbers from two suppliers stay apart.
 */
export function lotsFor(docs: Scanned[], rows: BomRow[]): Lot[] {
  const lots = new Map<string, Lot>();
  const lot = (supplier: string, id: string) => {
    const held = lots.get(`${supplier}|${id}`) ?? { id, parts: [], recycled: [], carbon: [], cast: [], received: [] };
    lots.set(`${supplier}|${id}`, held);
    return held;
  };
  const suppliers = [...new Set(rows.map((r) => r.supplier))];
  const tie = (held: Lot, parts: string[]) => held.parts.push(...parts.filter((p) => !held.parts.includes(p)));

  for (const { item, section } of sectionsIn(docs)) {
    // Only the part's own supplier may say what was in a lot.
    const supplier = suppliers.find((name) => namedIn(name, item.supplier));
    if (!supplier) continue;
    const source = { file: item.file, where: section.where, documentId: item.documentId };
    for (const [, id, recycled, carbon] of section.flat.matchAll(LOT_ROW)) {
      add(lot(supplier, id).recycled, percent(recycled), source);
      add(lot(supplier, id).carbon, perKg(carbon), source);
    }
    // A page naming several lots cannot say which running text belongs to which, so none is taken.
    const ids = [...new Set([...section.flat.matchAll(LOT_NUMBER)].map((m) => m[1]))];
    if (ids.length !== 1) continue;
    const held = lot(supplier, ids[0]);
    tie(held, rows.filter((r) => r.supplier === supplier
      && new RegExp(`(?<![\\w-])${escapeRegExp(r.part)}(?![\\w-])`, "i").test(section.flat)).map((r) => r.part));
    const recycled = recycledShare(section.flat);
    if (recycled) add(held.recycled, percent(recycled), source);
    const country = findCountry(section.flat.match(CAST)?.[1] ?? "");
    if (country) add(held.cast, country.name, source);
  }

  // Receiving records say which lot of which part actually arrived.
  for (const { item, reading } of docs) {
    const open = new Map<string, Record<"part" | "lot" | "date" | "supplier", number>>();
    for (const row of rowsOf(reading)) {
      const find = (pattern: RegExp) => row.cells.findIndex((c) => pattern.test(c.trim()));
      const header = {
        part: find(/^(?:item|part(?: no\.?)?)$/i), lot: find(/^(?:heat ?\/ ?lot|lot|lot ?\/ ?heat)$/i),
        date: find(/^(?:date|received)$/i), supplier: find(/^(?:supplier|vendor|fournisseur)$/i),
      };
      if (header.part >= 0 && header.lot >= 0) {
        open.set(row.table, header);
        continue;
      }
      const at = open.get(row.table);
      const id = at && row.cells[at.lot]?.trim();
      const bom = at && rows.find((r) => r.part === row.cells[at.part]?.trim());
      if (!at || !id || !bom) continue;
      const named = row.cells[at.supplier]?.trim();
      if (named && !sameCompany(bom.supplier, named) && !namedIn(bom.supplier, named)) continue;
      const held = lot(bom.supplier, id);
      tie(held, [bom.part]);
      add(held.received, (row.cells[at.date] ?? "").slice(0, 10), { file: item.file, where: row.where, documentId: item.documentId });
    }
  }
  return [...lots.values()].filter((l) => l.parts.length).sort((a, b) => b.id.localeCompare(a.id));
}
