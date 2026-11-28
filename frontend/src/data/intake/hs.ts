import type { Found } from "./extract";
import { escapeRegExp, type Section } from "./text";

/** A product or component, with every number documents may call it by. */
export interface HsTarget {
  id: string;
  aliases: string[];
}

/** Wording that shows a document talks about tariff codes, so that other decimals are not read as codes. */
export const HS_CONTEXT = /\b(?:HS|HTS|SH)\b|harmoni[sz]ed|tariff|tarifaire|arancel/i;

/** Six digits as written, in chapters 01 to 97. Amounts with thousands separators do not match. */
const CODE = /(?<![\d.,$])(?:0[1-9]|[1-8]\d|9[0-7])\d{2}\.\d{2}(?![\d,]|\.\d)/;
/** A token shaped like a part number, which starts the next row. */
const PART_LIKE = /(?<![\w-])[A-Z]{2,}(?:-[A-Z0-9]+)+(?![\w-])/g;
const REACH = 160;

const wholeWord = (text: string) => new RegExp(`(?<![\\w-])${escapeRegExp(text)}(?![\\w-])`, "gi");

/** Codes written after an item's number and before another item's number. */
export function hsFields(section: Section, targets: HsTarget[]): Found[] {
  const text = section.flat;
  return targets.flatMap((target) => {
    const own = new Set(target.aliases.map((a) => a.toUpperCase()));
    return target.aliases.flatMap((alias) => [...text.matchAll(wholeWord(alias))].flatMap((m): Found[] => {
      const after = text.slice(m.index + m[0].length, m.index + m[0].length + REACH);
      const next = [...after.matchAll(PART_LIKE)].find((p) => !own.has(p[0].toUpperCase()));
      const code = (next ? after.slice(0, next.index) : after).match(CODE);
      if (!code) return [];
      const quote = `${m[0]}${after.slice(0, code.index! + code[0].length)}`.trim();
      return [{ key: "hs", label: `HS code, ${target.id}`, value: code[0], quote, part: target.id }];
    }));
  });
}
