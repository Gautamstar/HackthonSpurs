import type { DocKind } from "./classify";
import type { Found } from "./extract";
import { escapeRegExp, findCountry, UNKNOWN_ORIGIN, type Section } from "./text";

/** Wording that introduces a country the goods or metal came from. Addresses never count. */
const LABELLED = /(?:country of (?:origin|melt(?: and pour)?|smelt(?:ing)?(?: and cast(?:ing)?)?|cast(?:ing)?)|pays (?:de coulée|d'origine)|país de origen(?: \/ country of origin)?|billette coulée (?:au[x]?|en)|melted(?: and (?:poured|manufactured))? in)\s*:?\s*/i;

const DISTRIBUTOR = /does not certify (?:the )?(?:country of )?origin|ne certifie pas l'origine/i;

/** A token shaped like a part number, which starts another table row. */
const PART_LIKE = /(?<![\w-])[A-Z]+-[A-Z0-9-]*\d[A-Z0-9-]*/;
/** Lines that end a table: signature blocks and addresses. */
const AFTER_TABLE = /signature|signed|authori[sz]ed|signataire|firma|@|\b[A-Z]\d[A-Z] ?\d[A-Z]\d\b|\b[A-Z]{2} \d{5}\b|\b(?:street|road|avenue|blvd|suite|rue|calle)\b|\bSt\.?,|\btel(?:ephone)?\b|fictitious|fictive/i;

/** The text of one part's row: the rest of its line and up to two wrapped lines. */
function rowOf(lines: string[], part: string) {
  const own = new RegExp(`(?<![\\w-])${escapeRegExp(part)}(?![\\w-])`, "i");
  const start = lines.findIndex((l) => own.test(l));
  if (start < 0) return undefined;
  let row = "";
  for (let i = start; i < Math.min(lines.length, start + 3); i++) {
    const line = i === start ? lines[i].slice(lines[i].search(own) + part.length) : lines[i];
    if (i > start && AFTER_TABLE.test(line)) break;
    const next = line.search(PART_LIKE);
    row += ` ${next < 0 ? line : line.slice(0, next)}`;
    if (next >= 0 || UNKNOWN_ORIGIN.test(row) || findCountry(row)) break;
  }
  return `${part}${row}`.trim();
}

/** Country statements in one section. A table row is tied to its part; a labelled line is not. */
export function originFields(section: Section, kind: DocKind, parts: string[]): Found[] {
  const text = section.flat;
  const found: Found[] = [];
  const note = text.match(DISTRIBUTOR);
  if (note) found.push({ key: "originNote", label: "Origin certification", value: "Supplier does not certify origin", quote: note[0] });

  const labels = [...text.matchAll(new RegExp(LABELLED.source, "gi"))];
  if (!labels.length) return found;

  // A table: read each known part's own row, below the column heading.
  if (kind === "declaration") {
    const heading = section.lines.findIndex((l) => LABELLED.test(l));
    const body = section.lines.slice(Math.max(heading, 0));
    const before = found.length;
    for (const part of parts) {
      const row = rowOf(body, part);
      if (!row) continue;
      const value = UNKNOWN_ORIGIN.test(row) ? "Unknown" : findCountry(row)?.name;
      if (value) found.push({ key: "origin", label: `Origin of ${part}`, value, quote: row.slice(0, 140), part });
    }
    // With no row naming a country, a statement for the whole document may still apply.
    if (found.length > before) return found;
  }

  for (const label of labels) {
    const near = text.slice(label.index + label[0].length).slice(0, 40);
    const country = findCountry(near);
    const unknown = near.match(UNKNOWN_ORIGIN);
    const title = /coulée|melt|smelt|cast/i.test(label[0]) ? "Country of melt or casting" : "Country of origin";
    if (unknown && unknown.index! < 15 && (!country || unknown.index! < country.index)) {
      found.push({ key: "origin", label: title, value: "Unknown", quote: (label[0] + near.slice(0, unknown.index! + unknown[0].length)).trim() });
    } else if (country && country.index < 15) {
      found.push({ key: "origin", label: title, value: country.name, quote: (label[0] + near.slice(0, country.index + country.match.length)).trim() });
    }
  }
  return found;
}
