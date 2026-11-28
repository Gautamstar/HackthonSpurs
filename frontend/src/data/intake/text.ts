import type { Locator, ReadResult } from "../../api/types";

/** Text that shares one position in the original: a page, a sheet row or a CSV row. */
export interface Section {
  where: string;
  method: "native" | "ocr";
  lines: string[];
  /** The lines joined with single spaces, so a label and its value can sit on different lines. */
  flat: string;
}

/** Short citation for a position in the original. */
export function locate(loc: Locator) {
  if (loc.kind === "page") return `p.${loc.page}`;
  if (loc.kind === "sheet") return loc.sheet;
  if (loc.kind === "cells") return `${loc.sheet}!${loc.range}`;
  return `row ${loc.row}`;
}

/** Remove the markdown marks an OCR transcript may carry. */
const clean = (line: string) => line.replace(/[*#`]+|\|/g, " ").replace(/-{3,}/g, " ").replace(/\s+/g, " ").trim();

export function sectionsOf(reading: ReadResult): Section[] {
  const map = new Map<string, Section>();
  for (const f of reading.fragments) {
    const where = locate(f.locator);
    const section = map.get(where) ?? { where, method: f.method, lines: [], flat: "" };
    section.lines.push(...f.text.split("\n").map(clean).filter((l) => l && !/^(?:page|página) \d+$/i.test(l)));
    section.flat = section.lines.join(" ");
    map.set(where, section);
  }
  return [...map.values()];
}

const MONTHS = ["january|janvier|enero|jan\\.?", "february|février|febrero|feb\\.?", "march|mars|marzo|mar\\.?",
  "april|avril|abril|apr\\.?", "may|mai|mayo", "june|juin|junio|jun\\.?", "july|juillet|julio|jul\\.?",
  "august|août|agosto|aug\\.?", "september|septembre|septiembre|sept?\\.?", "october|octobre|octubre|oct\\.?",
  "november|novembre|noviembre|nov\\.?", "december|décembre|diciembre|dec\\.?"];
const MONTH = MONTHS.join("|");

/** Matches an ISO date, a day/month/year date, or a date with a written month in English, French or Spanish. */
export const DATE = `(?:\\d{4}-\\d{2}-\\d{2}|\\d{1,2}/\\d{1,2}/\\d{4}|(?:${MONTH}) \\d{1,2},? \\d{4}|\\d{1,2}(?:er)? (?:de )?(?:${MONTH}) (?:de )?\\d{4})`;

/** Convert a matched date to YYYY-MM-DD, or return an empty string when it is not a real date. */
export function isoDate(raw: string) {
  let iso = raw.trim();
  const slashed = iso.match(/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/);
  if (slashed) {
    // Readable only when the order cannot change the date: 03/04/2026 stays unread.
    const [a, b] = [Number(slashed[1]), Number(slashed[2])];
    if (a <= 12 && b <= 12 && a !== b) return "";
    const [day, month] = a > 12 ? [a, b] : [b, a];
    iso = `${slashed[3]}-${String(month).padStart(2, "0")}-${String(day).padStart(2, "0")}`;
  } else if (!/^\d{4}-\d{2}-\d{2}$/.test(iso)) {
    const month = MONTHS.findIndex((m) => new RegExp(`(?:^|\\s)(?:${m})(?:\\s|,|$)`, "i").test(iso));
    const day = iso.match(/(?:^|\s)(\d{1,2})(?:er)?(?=[\s,])/)?.[1];
    const year = iso.match(/\d{4}$/)?.[0];
    if (month < 0 || !day || !year) return "";
    iso = `${year}-${String(month + 1).padStart(2, "0")}-${day.padStart(2, "0")}`;
  }
  const d = new Date(`${iso}T00:00:00Z`);
  return !Number.isNaN(d.getTime()) && d.toISOString().startsWith(iso) ? iso : "";
}

const COUNTRIES: [code: string, name: string, pattern: string][] = [
  ["CA", "Canada", "canada"],
  ["US", "United States", "united states(?: of america)?|U\\.?S\\.?A\\.?|états-unis"],
  ["MX", "Mexico", "mexico|méxico|mexique"],
  ["TW", "Taiwan", "taiwan|taïwan"],
  ["CN", "China", "china|chine"],
  ["IN", "India", "india|inde"],
  ["AE", "United Arab Emirates", "united arab emirates|émirats arabes unis|U\\.A\\.E\\."],
  ["KR", "South Korea", "south korea|korea|corée"],
  ["JP", "Japan", "japan|japon"],
  ["DE", "Germany", "germany|allemagne"],
  ["BR", "Brazil", "brazil|brésil"],
  ["TR", "Turkey", "turkey|türkiye|turquie"],
  ["VN", "Vietnam", "vietnam|viet nam"],
  ["RU", "Russia", "russia|russie"],
  ["NO", "Norway", "norway|norvège"],
  ["IS", "Iceland", "iceland|islande"],
  ["BH", "Bahrain", "bahrain|bahreïn"],
];
const ANY_COUNTRY = COUNTRIES.map((c) => c[2]).join("|");

/** Find the first country named in a piece of text. */
export function findCountry(text: string) {
  const hit = text.match(new RegExp(`(?<![\\p{L}])(?:${ANY_COUNTRY})(?![\\p{L}])`, "iu"));
  if (!hit) return undefined;
  const found = COUNTRIES.find((c) => new RegExp(`^(?:${c[2]})$`, "i").test(hit[0]));
  return found && { code: found[0], name: found[1], index: hit.index!, match: hit[0] };
}

/** Wording that says the origin is not known. */
export const UNKNOWN_ORIGIN = /(?<![\p{L}])(?:various|unknown|multiple sources|not determined|to be determined|tbd|n\/a|inconnue?|divers(?:es)?|non déterminée?|plusieurs sources|desconocid[oa]s?|varios|no determinad[oa])(?![\p{L}])/iu;

/** Read a typed or corrected origin as "Unknown" or a country name, or undefined when it is neither. */
export function normalizeOrigin(value: string) {
  const text = value.trim();
  if (UNKNOWN_ORIGIN.test(text)) return "Unknown";
  return COUNTRIES.find(([code]) => code === text.toUpperCase())?.[1] ?? findCountry(text)?.name;
}

export const escapeRegExp = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
