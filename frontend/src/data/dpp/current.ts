import type { Scanned } from "../intake/scanned";
import { sectionsOf } from "../intake/text";
import { isDraft } from "./product";

/** A stamp across a page. Ordinary prose such as "supersedes" does not count. */
const STAMP = /(?<![\p{L}])(?:SUPERSEDED|OBSOLETE|PÉRIMÉ|REMPLACÉ)(?![\p{L}])/u;
const SHEET = /(?:fiche technique|(?:technical )?data ?sheet)(.{0,90}?)r[ée]vision\s*:?\s*(\d{4}-\d{2}(?:-\d{2})?)/i;

/**
 * Documents that may stand behind an answer: no working drafts, nothing stamped as superseded, and
 * only the latest dated revision of a supplier's data sheet.
 */
export function currentDocs(docs: Scanned[]) {
  const kept = docs.filter((d) => !isDraft(d) && !d.reading.fragments.some((f) => STAMP.test(f.text)));
  const revision = (d: Scanned) => {
    const found = sectionsOf(d.reading).map((s) => s.flat.match(SHEET)).find(Boolean);
    return found && { sheet: `${d.item.supplier}|${found[1].trim().toLowerCase()}`, date: found[2] };
  };
  const latest = new Map<string, string>();
  for (const found of kept.map(revision)) {
    if (found && found.date > (latest.get(found.sheet) ?? "")) latest.set(found.sheet, found.date);
  }
  return kept.filter((d) => {
    const found = revision(d);
    return !found || found.date === latest.get(found.sheet);
  });
}
