import type { Found } from "./extract";
import type { Section } from "./text";

export type DocKind = "mill" | "iso" | "cusma" | "declaration" | "insurance" | "certificate" | "notice" | "invoice" | "claims" | "other";

const KINDS: [DocKind, RegExp][] = [
  ["claims", /company profile|capability statement|supplier questionnaire/i],
  ["notice", /report de l'audit|avis aux clients|audit (?:has been )?postponed|échu depuis/i],
  ["declaration", /supplier declaration|declaration of origin|déclaration d'origine/i],
  ["mill", /mill (?:test (?:report|certificate)|certificate(?! of registration))|certificat d'usine|material test report/i],
  ["cusma", /certification of origin/i],
  ["insurance", /certificate of (?:liability )?insurance/i],
  ["iso", /certificate of registration|certificado de registro|certificat(?: d['’]enregistrement)?(?: ?[—–-])? ISO ?9001/i],
  ["certificate", /calibration certificate|certificate of calibration|(?:company|welding|qualification) certificate|certificate of qualification/i],
  ["other", /packing (?:list|slip)|purchase order|delivery note|bon de livraison|\bquot(?:e|ation)\b/i],
  ["invoice", /\binvoice\b|\bfacture\b|\bfactura\b/i],
];

/** The kind whose wording appears first, which is normally the document's title. */
function firstIn(text: string) {
  return KINDS.map(([kind, pattern]) => ({ kind, at: text.search(pattern) }))
    .filter((k) => k.at >= 0)
    .sort((a, b) => a.at - b.at)[0]?.kind;
}

/** A saved page of a company website: named as one, or opening with its menu. */
const WEBSITE_NAME = /\bweb ?(?:site|page)\b|\bsite web\b|\bsitio web\b/i;
const WEBSITE_MENU = /\bHome\b.{0,100}\bAbout\b.{0,40}\bContact\b/;

/** Decide what a document is from its heading words, falling back to its filename. */
export function classify(file: string, text: string): DocKind {
  // An email can discuss a certificate without being one.
  if (/\.eml$/i.test(file)) return "other";
  const name = file.replace(/[_.-]+/g, " ");
  // A website is company material, whatever its pages mention.
  if (WEBSITE_NAME.test(name) || WEBSITE_MENU.test(text.slice(0, 300))) return "claims";
  return firstIn(text.slice(0, 600)) ?? firstIn(name) ?? firstIn(text) ?? "other";
}

export const ISO_CLAIM = "ISO 9001 certified";
export const REGION_CLAIM = "North American or Canadian supply";

const NEGATED = /(?<![\p{L}])(?:not|no|never|cannot|can't|non|pas|working toward|pursuing|in progress|planned|en cours|en proceso)(?![\p{L}])/iu;

const ISO = "ISO ?9001(?::\\d{4})?";
/** Calling the quality system "ours" under the standard presents it as in place. */
const OWN_SYSTEM = `our ${ISO}[ -](?:certified |registered )?quality (?:management )?system`
  + `|notre système (?:de management de la )?qualité ${ISO}|nuestro sistema de (?:gestión de (?:la )?)?calidad ${ISO}`;
const ISO_PATTERN = new RegExp(`${OWN_SYSTEM}|${ISO}[ -]{0,3}(?:certified|registered)|(?:certified|registered|certifiée?|certificad[oa]|enregistrée?) (?:to |selon |según |en )?(?:la norme |la norma )?${ISO}|${ISO} certified\\??:? yes`, "gi");
const REGION_PATTERN = /100 ?% (?:north american|canadian|nord[- ]américaine?|canadien(?:ne)?|norteamericano|canadiense)[ \w-]{0,30}|made in canada|fabriqué au canada|hecho en canadá/gi;

/** The first match whose own sentence does not deny it. */
function asserted(text: string, pattern: RegExp) {
  for (const m of text.matchAll(pattern)) {
    const before = text.slice(Math.max(0, m.index - 70), m.index).split(/[.!?;] /).pop()!;
    const after = text.slice(m.index + m[0].length, m.index + m[0].length + 20);
    if (!NEGATED.test(before + m[0]) && !/^\s*\??\s*:?\s*no(?![\p{L}])/iu.test(after)) return before + m[0];
  }
  return undefined;
}

/** Pick out statements a certificate or origin record would have to back up. */
export function claimsIn(section: Section): Found[] {
  return ([[ISO_CLAIM, "Quality claim", ISO_PATTERN], [REGION_CLAIM, "Origin claim", REGION_PATTERN]] as const)
    .flatMap(([value, label, pattern]) => {
      const quote = asserted(section.flat, pattern);
      return quote ? [{ key: "claim" as const, label, value, quote: quote.trim() }] : [];
    });
}
