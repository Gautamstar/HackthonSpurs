import { t as msg } from "../../i18n/messages";
import type { Scanned } from "../intake/scanned";
import { rowsOf, type Row } from "../intake/tables";
import { fieldColumns, isDraft } from "./product";
import { findCountry } from "../intake/text";
import type { SourceRef } from "../types";
import type { Certification } from "./certs";
import type { Fact, Lot } from "./model";

export interface DraftProblem {
  field: string;
  written: string;
  why: string;
  sources: SourceRef[];
}

export interface DraftEvidence {
  mass: Fact[];
  lots: Lot[];
  certifications: Certification[];
  chosen: Record<string, string>;
}

/** The chosen lots once every part has one; until then every lot is still possible. */
function possibleLots({ lots, chosen }: DraftEvidence) {
  const picked = (l: Lot) => l.parts.some((p) => chosen[p] === l.id);
  const settled = lots.flatMap((l) => l.parts).every((p) => !!chosen[p]);
  return { lots: settled ? lots.filter(picked) : lots, settled };
}

const number = (text: string) => Number.parseFloat(text.replace(",", "."));

/** Rows of a passport draft that names this product: a table of requested fields and values. */
function draftRows(doc: Scanned, productId: string) {
  const rows = rowsOf(doc.reading);
  if (!isDraft(doc) || !rows.some((r) => r.cells.join(" ").includes(productId))) return [];
  let at: { field: number; value: number } | undefined;
  return rows.flatMap((row: Row) => {
    const header = fieldColumns(row);
    if (header) {
      at = header;
      return [];
    }
    if (!at || !row.cells[at.field] || !row.cells[at.value]) return [];
    return [{
      field: row.cells[at.field].trim(), written: row.cells[at.value].trim(), all: row.cells.join(" "),
      source: { file: doc.item.file, where: row.where, documentId: doc.item.documentId },
    }];
  });
}

/** Say why one drafted value disagrees with the documents, if it does. */
function disagreement(row: { field: string; written: string; all: string }, e: DraftEvidence) {
  if (/\bmasse?\b/i.test(row.field) && !/%/.test(row.field)) {
    const other = e.mass.find((m) => number(m.value) !== number(row.written));
    return other && { why: msg("dpp.draftMass", other.value), sources: [other.source] };
  }
  const lotKey = /recycled|recyclé/i.test(row.field) ? "recycled"
    : /carbone?.*(?:alumin|material|mati[eè]re)/i.test(row.field) ? "carbon" : undefined;
  if (lotKey) {
    const raw = number(row.written);
    const drafted = lotKey === "recycled" && raw <= 1 ? raw * 100 : raw;
    const possible = possibleLots(e);
    const others = possible.lots.flatMap((l) => l[lotKey].filter((f) => number(f.value) !== drafted).map((f) => ({ l, f })));
    if (!others.length) return undefined;
    const list = [...new Set(others.map(({ l, f }) => msg("dpp.lotValue", l.id, f.value)))].join("; ");
    const typical = /typical|typique/i.test(row.all) ? `${msg("dpp.draftTypical")} ` : "";
    return { why: `${typical}${msg(possible.settled ? "dpp.draftLots" : "dpp.draftDepends", list)}`, sources: others.map(({ f }) => f.source) };
  }
  if (/origine?.*(?:alumin|m[eé]tal|material|mati[eè]re)/i.test(row.field)) {
    const drafted = findCountry(row.written)?.name ?? "Canada";
    const possible = possibleLots(e);
    const others = possible.lots.flatMap((l) => l.cast.filter((f) => f.value !== drafted).map((f) => ({ l, f })));
    if (!others.length) return undefined;
    return {
      why: msg(possible.settled ? "dpp.draftCast" : "dpp.draftDepends", others.map(({ l, f }) => msg("dpp.lotValue", l.id, f.value)).join("; ")),
      sources: others.map(({ f }) => f.source),
    };
  }
  if (/certificat/i.test(row.field) && /\bvalid\b|\bcurrent\b/i.test(row.written)) {
    const expired = e.certifications.find((c) => c.expired && row.written.toLowerCase().includes(c.company.split(" ")[0].toLowerCase()));
    return expired && { why: msg("dpp.draftExpired", expired.company, expired.standard, expired.end!), sources: [expired.source] };
  }
  return undefined;
}

/** Values in an existing passport draft that the documents do not support. */
export function draftProblems(docs: Scanned[], productId: string, e: DraftEvidence): DraftProblem[] {
  return docs.flatMap((doc) => draftRows(doc, productId).flatMap((row) => {
    const found = disagreement(row, e);
    return found ? [{ field: row.field, written: row.written, why: found.why, sources: [row.source, ...found.sources] }] : [];
  }));
}
