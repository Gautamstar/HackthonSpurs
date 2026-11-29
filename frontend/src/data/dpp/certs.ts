import { endDate } from "../intake/accept";
import { namedIn } from "../intake/company";
import { sectionsIn, type Scanned } from "../intake/scanned";
import type { SourceRef } from "../types";

export interface Certification {
  company: string;
  /** The maker or supplier name this certificate was matched to. */
  matched: string;
  standard: string;
  /** End date as written, when the document states one. */
  end?: string;
  expired: boolean;
  /** Read from the certificate itself, rather than from a letter about it. */
  original: boolean;
  /** A stated limit on what it covers. */
  limit?: string;
  source: SourceRef;
}

const WELDING = /\bCSA W47\.\d\b/i;
const LIMIT = /(?:applies to|valid for|limited to) ([\p{L} ]{3,40}? only(?: \([^)]{2,30}\))?)/iu;

/**
 * Quality and welding certifications of the maker and of this product's suppliers. Certificates of
 * other companies are left out, however valid they are.
 */
export function certificationsFor(docs: Scanned[], companies: string[], today: string): Certification[] {
  const found = docs.flatMap((doc): Certification[] => {
    const { item } = doc;
    const company = companies.find((name) => namedIn(name, item.supplier));
    if (!company) return [];
    const end = endDate(item, {}, false);
    const sections = sectionsIn([doc]);
    const welding = sections.find((s) => WELDING.test(s.section.flat) && /certificate|certification/i.test(s.section.flat));
    const iso = item.docType === "ISO 9001 certificate"
      || (item.docType === "Supplier notice" && item.fields.some((f) => f.key === "standard"));
    if (!iso && !(welding && end)) return [];
    const section = welding?.section ?? sections[0]?.section;
    return [{
      company: item.supplier, matched: company, standard: iso ? "ISO 9001" : welding!.section.flat.match(WELDING)![0],
      end: end?.value, expired: !!end && end.value < today, original: item.docType !== "Supplier notice",
      limit: welding?.section.flat.match(LIMIT)?.[1],
      source: { file: item.file, where: end?.field.where ?? section?.where ?? "p.1", documentId: item.documentId },
    }];
  });
  // A current certificate replaces an older one for the same company and standard.
  const latest = new Map<string, Certification>();
  for (const c of found) {
    const key = `${c.matched}|${c.standard}`;
    const held = latest.get(key);
    const order = held ? (c.end ?? "").localeCompare(held.end ?? "") : 1;
    if (order > 0 || (order === 0 && c.original && !held!.original)) latest.set(key, c);
  }
  return [...latest.values()];
}
