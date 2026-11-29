import type { ReadResult } from "../../api/types";
import type { ExtractedField, FieldKey, ReviewItem } from "../types";
import { classify, claimsIn, type DocKind } from "./classify";
import { companyOf } from "./company";
import { HS_CONTEXT, hsFields, type HsTarget } from "./hs";
import { originFields } from "./origin";
import { DATE, escapeRegExp, isoDate, locate, sectionsOf, type Section } from "./text";

/** What the app already knows, used to recognise parts and companies. Nothing is assumed beyond it. */
export interface Known {
  parts: string[];
  companies: string[];
  /** Items whose tariff codes are looked for. */
  hsTargets?: HsTarget[];
}

export interface Found {
  key: FieldKey;
  label: string;
  value: string;
  quote: string;
  part?: string;
}

const SEP = "\\s*(?:[:=]|\\bis\\b)?\\s*";
const ID = "([A-Z0-9]+(?:[-/][A-Z0-9]+)+|[A-Z]*\\d{4,}[A-Z0-9]*)";

interface Rule {
  key: FieldKey;
  label: string;
  /** The first capture group is the value. */
  pattern: RegExp;
  date?: boolean;
  only?: DocKind[];
}

const rule = (key: FieldKey, label: string, labels: string, value: string, extra: Partial<Rule> = {}): Rule =>
  ({ key, label, pattern: new RegExp(`(?:${labels})${SEP}${value}`, "i"), ...extra });

const DATED: DocKind[] = ["iso", "cusma", "declaration", "insurance", "certificate", "notice"];
const FROM = "valid from|date d'entrée en vigueur|blanket period(?: covered)?:? from|effective date|válido desde(?: / valid from:?)?|policy period";
const TO = "valid (?:to|until|through)|validity until|blanket period to|expiration date|expiry date|expires(?: on)?|expiry|next due(?: date)?|date d'expiration|valide jusqu'au|échéance du certificat(?: précédent)?|échu depuis le|expired on|válido hasta(?: / valid to:?)?|fecha de vencimiento";
/** "From X to Y" after a period label, where the second date is the end. */
const RANGE = `(?:blanket period|policy period|period covered|validity)(?: covered)?:? (?:from )?${DATE} (?:to|through|until|-|–|au|al)`;
const MATERIAL: DocKind[] = ["mill"];

const RULES: Rule[] = [
  rule("certificate", "Certificate number",
    "certificate (?:number|no\\.?|#)(?:\\s*/\\s*certificate no\\.?)?|certificado no\\.?(?:\\s*/\\s*certificate no\\.?:?)?|numéro de certificat|certificat(?: ISO 9001(?::2015)?)? n[°o]|policy number|cert\\. no\\.?", ID),
  rule("standard", "Standard", "\\b(?=ISO ?9001)", "(ISO ?9001(?::\\d{4})?)", { only: ["iso", "notice"] }),
  rule("organization", "Certified organization", "certified organi[sz]ation",
    "(.{3,60}?)(?= Valid| Certified| Certificate| Certificado| Standard| Scope| ISO ?9001|$)", { only: ["iso"] }),
  rule("validFrom", "Valid from", FROM, `(${DATE})`, { date: true, only: DATED }),
  rule("validTo", "Valid to", `${TO}|${RANGE}`, `(${DATE})`, { date: true, only: DATED }),
  rule("lot", "Lot or heat number", "numéro de lot|lot (?:number|no\\.?)|heat (?:number|no\\.?|#)", "([A-Z]*\\d[A-Z0-9-]{2,})", { only: MATERIAL }),
  rule("grade", "Material grade", "alliage ?/ ?état|material grade|\\balloy ?/ ?temper|\\bgrade", "(\\d{3,4}[A-Z0-9-]*|[A-Z]\\d{2,3}[A-Z0-9-]*)", { only: MATERIAL }),
  rule("recycled", "Recycled content", "contenu recyclé|recycled content", "(\\d{1,3}(?:[.,]\\d+)? ?%)"),
];

/** Two date headings followed by two dates, as a table reads once its lines are joined. */
function fromColumns(section: Section, kind: DocKind): Found[] {
  if (!DATED.includes(kind)) return [];
  const any = `${FROM}|issue date|${TO}`;
  const m = section.flat.match(new RegExp(`(?:(${FROM}|issue date)|(?:${TO}))[: ]+(?:${any})[: ]+(${DATE}) +(${DATE})`, "i"));
  if (!m) return [];
  const [from, to] = m[1] ? [m[2], m[3]] : [m[3], m[2]];
  return ([["validFrom", "Valid from", from], ["validTo", "Valid to", to]] as const).flatMap(([key, label, raw]) =>
    isoDate(raw) ? [{ key, label, value: isoDate(raw), quote: m[0] }] : []);
}

function fromRules(section: Section, kind: DocKind): Found[] {
  const columns = fromColumns(section, kind);
  const labelled = RULES.flatMap((r) => {
    if ((r.only && !r.only.includes(kind)) || (r.date && columns.length)) return [];
    const m = section.flat.match(r.pattern);
    if (!m) return [];
    const value = r.date ? isoDate(m[1]) : m[1].trim();
    return value ? [{ key: r.key, label: r.label, value, quote: m[0].trim() }] : [];
  });
  return [...columns, ...labelled];
}

/** Short stable fingerprint, so saved decisions follow a value without storing it in their keys. */
function fingerprint(text: string) {
  let h = 2166136261;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 16777619);
  return (h >>> 0).toString(36);
}

/** A statement in a document naming several parts becomes one value per part, each approved on its own. */
function perPart<T extends Found>(found: T[]): T[] {
  const parts = [...new Set(found.flatMap((f) => (f.key === "part" ? [f.value] : [])))];
  if (parts.length < 2) return found;
  return found.flatMap((f) => (f.key === "origin" && !f.part
    ? parts.map((part) => ({ ...f, part, label: `${f.label}, ${part}` }))
    : [f]));
}

function partsIn(section: Section, parts: string[]): Found[] {
  return parts.flatMap((part) => {
    const m = section.flat.match(new RegExp(`(?<![\\w-])${escapeRegExp(part)}(?![\\w-])`, "i"));
    return m ? [{ key: "part" as const, label: "Part number", value: part, quote: m[0], part }] : [];
  });
}

const LABELS: Record<DocKind, string> = {
  mill: "Mill certificate", iso: "ISO 9001 certificate", cusma: "CUSMA certification", declaration: "Origin declaration",
  insurance: "Insurance certificate", certificate: "Certificate", notice: "Supplier notice", invoice: "Invoice", claims: "Company claims", other: "Document",
};

const FRENCH = /(?<![a-z])(?:certificat(?![a-z])|numéro de|coulée|échéance|facture(?![a-z])|livraison)/i;

/** Turn a reading into a review item. Every value keeps the words it came from and its position. */
export function extract(id: string, file: string, reading: ReadResult, known: Known): ReviewItem {
  const sections = sectionsOf(reading);
  const all = sections.map((s) => s.flat).join(" ");
  const kind = classify(file, all);
  const supplier = companyOf(file, all, known.companies);
  const found = sections.flatMap((section) => [
    ...fromRules(section, kind),
    ...partsIn(section, known.parts),
    ...originFields(section, kind, known.parts),
    ...(kind === "claims" ? claimsIn(section) : []),
    ...(HS_CONTEXT.test(all) ? hsFields(section, known.hsTargets ?? []) : []),
  ].map((f) => ({ ...f, section })));

  const seen = new Set<string>();
  const fields: ExtractedField[] = [];
  const hits: { quote: string; id: string }[] = [];
  for (const { section, ...f } of perPart(found)) {
    // Different values for one label are all kept, so disagreements stay visible.
    const slug = `${f.key}:${f.label}:${f.part ?? ""}:${f.value}`.toLowerCase();
    if (seen.has(slug)) continue;
    seen.add(slug);
    const fieldId = `${f.key}-${fingerprint(slug)}`;
    fields.push({
      id: fieldId, key: f.key, part: f.part, label: f.label, value: f.value, quote: f.quote,
      where: section.where, basis: "rule", confidence: section.method === "ocr" ? 0.8 : 0.9,
    });
    hits.push({ quote: f.quote.toLowerCase(), id: fieldId });
  }

  const lines = sections.flatMap((s) => s.lines).slice(0, 200);
  return {
    id, documentId: id, file, docType: LABELS[kind], supplier,
    language: FRENCH.test(all) ? "fr" : "en",
    method: sections.some((s) => s.method === "ocr") ? "ocr" : "native",
    spreadsheet: !!reading.workbook || (reading.fragments.length > 0 && reading.fragments.every((f) => f.locator.kind !== "page")),
    previewLines: lines.map((text) => {
      const lower = text.toLowerCase();
      return { text, hit: hits.find((h) => lower.includes(h.quote) || (lower.length > 5 && h.quote.endsWith(lower)))?.id };
    }),
    fields,
    warnings: reading.warnings.map((w) => ({ where: locate(w.locator), message: w.message, code: w.code })),
  };
}
