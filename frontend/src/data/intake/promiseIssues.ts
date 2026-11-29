import { t as msg } from "../../i18n/messages";
import type { ReviewItem, SourceRef } from "../types";
import { endDate, sourceOf, valuesOf, type Decisions, type Value } from "./accept";
import { companyWords, sameCompany } from "./company";
import { issue, unchecked, type Issue } from "./issues";
import { sectionsIn, type Scanned } from "./scanned";
import { rowsOf } from "./tables";
import { escapeRegExp } from "./text";

export interface PromiseContext {
  docs: Scanned[];
  decisions: Decisions;
  secondReviewer: boolean;
  today: string;
}

interface Dated {
  item: ReviewItem;
  end: Value;
}

/** Whether a certification names this company as the importer, so the company received it. */
function importedBy(doc: Scanned, company: string) {
  const words = companyWords(company).join(" ");
  if (!words || sameCompany(doc.item.supplier, company)) return false;
  const name = new RegExp(`^.{0,80}?(?<![\\p{L}])${escapeRegExp(words)}(?![\\p{L}])`, "iu");
  return sectionsIn([doc]).some(({ section }) =>
    [...section.flat.matchAll(/\bimporter\b[ :]*/gi)].some((m) => name.test(section.flat.slice(m.index + m[0].length))));
}

/** Keep each supplier's longest-running certificate, so a renewed one replaces the old. */
function latestPerSupplier(certificates: Dated[]) {
  const latest = new Map<string, Dated>();
  for (const c of certificates) {
    const key = companyWords(c.item.supplier).join(" ");
    const held = latest.get(key);
    if (!held || held.end.value < c.end.value) latest.set(key, c);
  }
  return [...latest.values()];
}

/** A certification that runs longer than the certifications its issuer received from others. */
function coverageIssues(c: PromiseContext): Issue[] {
  const certificates = c.docs.filter((d) => d.item.docType === "CUSMA certification").flatMap((doc) => {
    const end = endDate(doc.item, c.decisions, c.secondReviewer);
    return end ? [{ doc, end }] : [];
  });
  return certificates.filter((ours) => ours.end.value >= c.today).flatMap((ours) => {
    const start = valuesOf(ours.doc.item, "validFrom", c.decisions, c.secondReviewer)[0]?.value ?? c.today;
    const received = certificates.filter((theirs) => importedBy(theirs.doc, ours.doc.item.supplier))
      .map((theirs) => ({ item: theirs.doc.item, end: theirs.end }));
    // A certificate that ended before our period began backs nothing in it, and expiry already reports it.
    const short = latestPerSupplier(received)
      .filter((theirs) => theirs.end.value < ours.end.value && theirs.end.value >= start)
      .sort((a, b) => a.end.value.localeCompare(b.end.value));
    if (!short.length) return [];
    const all = [{ item: ours.doc.item, end: ours.end }, ...short];
    const sources: SourceRef[] = all.map((x) => sourceOf(x.item, x.end.field));
    const list = short.map((x) => msg("promise.supplierEnds", x.item.supplier, x.end.value)).join("; ");
    return [issue(all.map((x) => x.item), sources, {
      topic: "Coverage", severity: "high",
      title: msg("promise.outlivesTitle", ours.doc.item.supplier, ours.end.value),
      body: `${msg("promise.outlivesBody", ours.doc.item.file, list)}${unchecked(all.every((x) => x.end.accepted))}`,
      nextStep: msg("promise.outlivesNext", short[0].end.value),
    })];
  });
}

const HS = /(?<![\w.-])(?:\d{4}[. ]\d{2}|\d{6})(?!\d)/;
const ITEM_CODE = /^([A-Z]{2,5}-\d{2,5}[A-Z]?)(?![\w-])/;

/** Goods a certification lists without a tariff code, when its other goods have one. */
function blankCodes(doc: Scanned): { goods: string; where: string }[] {
  const columns = new Map<string, number>();
  const rows = rowsOf(doc.reading).flatMap((row) => {
    const header = row.cells.findIndex((cell) => /\bHS\b|tariff classification/i.test(cell));
    if (header >= 0 && !row.cells.some((cell) => ITEM_CODE.test(cell))) {
      columns.set(row.table, header);
      return [];
    }
    const column = columns.get(row.table) ?? -1;
    const goods = row.cells.map((cell) => cell.match(ITEM_CODE)?.[1]).find(Boolean);
    return column >= 0 && goods && row.cells.length > column
      ? [{ goods, where: row.where, coded: HS.test(row.cells[column]) }] : [];
  });
  // A transcript without table bars: each item's text runs from its code to the next item.
  const plain = rows.length ? rows : sectionsIn([doc]).flatMap(({ section }) => {
    const starts = section.lines.flatMap((line, i) => {
      const goods = line.match(ITEM_CODE)?.[1];
      return goods ? [{ goods, i }] : [];
    });
    return starts.map(({ goods, i }, n) => {
      const block = section.lines.slice(i, starts[n + 1]?.i ?? i + 5).join(" ").split(/\bI certify\b|\bCertification\b/)[0];
      return { goods, where: section.where, coded: HS.test(block) };
    });
  });
  return plain.some((r) => r.coded) ? plain.filter((r) => !r.coded) : [];
}

function codeIssues(c: PromiseContext): Issue[] {
  return c.docs.filter((d) => d.item.docType === "CUSMA certification").flatMap((doc) =>
    blankCodes(doc).map(({ goods, where }) => issue([doc.item],
      [{ file: doc.item.file, where, documentId: doc.item.documentId }], {
        topic: "Classification", severity: "high",
        title: msg("promise.blankHsTitle", goods),
        body: msg("promise.blankHsBody", doc.item.file, doc.item.supplier),
        nextStep: msg("promise.blankHsNext"),
      })));
}

/** Gaps between what a certification promises and what stands behind it. */
export const promiseIssues = (c: PromiseContext): Issue[] => [...coverageIssues(c), ...codeIssues(c)];
