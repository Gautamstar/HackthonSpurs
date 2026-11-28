import { t as msg } from "../../i18n/messages";
import { EVIDENCE } from "../evidence";
import type { BomLine, EvidenceType, Passport, PassportField, PassportLot, ReviewItem, SourceRef } from "../types";
import { endDate, inForce, sourceOf, valuesOf, type Decisions } from "./accept";
import { sameCompany } from "./company";
import { findCountry } from "./text";
import { word } from "./words";

interface ApplyContext {
  items: ReviewItem[];
  decisions: Decisions;
  secondReviewer: boolean;
  today: string;
}

interface PassportContext extends ApplyContext {
  /** The manufacturer and the suppliers in this product's bill of materials. */
  companies: string[];
}

/** What each kind of document can prove about origin, weakest first. */
const PROOF: Record<string, { type: EvidenceType; rank: number }> = {
  Invoice: { type: "invoice_states_origin", rank: 1 },
  "Origin declaration": { type: "supplier_origin_certification", rank: 2 },
  "CUSMA certification": { type: "supplier_origin_certification", rank: 2 },
  "Mill certificate": { type: "lot_specific_mill_test_report", rank: 3 },
};
const STRONG = new Set<EvidenceType>(["supplier_origin_certification", "lot_specific_mill_test_report"]);

interface Statement {
  type: EvidenceType;
  rank: number;
  /** Undefined when the document says the origin is unknown. */
  country?: string;
  source: SourceRef;
}

/** Approved origin statements by component. A document that is not in force proves no country. */
function statements(c: ApplyContext) {
  const byPart = new Map<string, Statement[]>();
  for (const item of c.items) {
    const proof = PROOF[item.docType];
    if (!proof) continue;
    const usable = inForce(item, c.decisions, c.secondReviewer, c.today);
    const mentioned = new Set(item.fields.flatMap((f) => (f.key === "part" ? [f.value] : [])));
    const approved = valuesOf(item, "part", c.decisions, c.secondReviewer).filter((v) => v.accepted).map((v) => v.value);
    for (const v of valuesOf(item, "origin", c.decisions, c.secondReviewer).filter((v) => v.accepted)) {
      const country = findCountry(v.value)?.code;
      if (v.value !== "Unknown" && (!country || !usable)) continue;
      // A statement not tied to a part applies only when the document is about a single part.
      const targets = v.field.part ? [v.field.part] : mentioned.size === 1 ? approved : [];
      for (const part of targets) {
        byPart.set(part, [...(byPart.get(part) ?? []), { ...proof, country, source: sourceOf(item, v.field) }]);
      }
    }
  }
  return byPart;
}

function updateLine(line: BomLine, found: Statement[]): BomLine {
  const stated = found.filter((s) => s.country).sort((a, b) => b.rank - a.rank);
  const best = stated[0];
  if (!best) {
    if (STRONG.has(line.evidence)) return { ...line, note: `${line.note} ${msg("intake.uploadSaysUnknown")}` };
    return { ...line, evidence: "unknown_origin", evidencedCountry: undefined, source: found[0].source,
      note: msg("intake.supplierSaysUnknown") };
  }
  const countries = new Set(stated.map((s) => s.country!));
  if (line.evidencedCountry) countries.add(line.evidencedCountry);
  if (found.some((s) => !s.country)) countries.add(msg("intake.unknownLower"));
  if (countries.size > 1) {
    return { ...line, evidence: "unknown_origin", evidencedCountry: undefined, source: best.source,
      note: msg("intake.originDisagreement", [...countries].join(", ")) };
  }
  if (line.evidence === "lot_dependent" && best.type === "lot_specific_mill_test_report") {
    return { ...line, source: best.source, note: msg("intake.oneLotOnly", best.country!) };
  }
  if (STRONG.has(line.evidence) && !STRONG.has(best.type)) return line;
  return { ...line, evidence: best.type, evidencedCountry: best.country, source: best.source,
    note: msg("intake.approvedAs", msg(EVIDENCE[best.type].label).toLowerCase()) };
}

export function applyToBom(bom: BomLine[], c: ApplyContext): BomLine[] {
  const byPart = statements(c);
  return bom.map((line) => {
    const found = byPart.get(line.componentId);
    return found ? updateLine(line, found) : line;
  });
}

const CERTIFICATES = new Set(["ISO 9001 certificate", "CUSMA certification"]);

/**
 * Add approved certificate and lot data to a passport. Existing fields keep their positions.
 * Documents about other companies or other components are left out.
 */
export function applyToPassport(passport: Passport, c: PassportContext): Passport {
  const fields: PassportField[] = [];
  const lots = new Map<string, PassportLot>(passport.lots.map((l) => [l.lot, l]));
  for (const item of c.items) {
    const first = (key: Parameters<typeof valuesOf>[1]) =>
      valuesOf(item, key, c.decisions, c.secondReviewer).find((v) => v.accepted);
    if (CERTIFICATES.has(item.docType) && c.companies.some((name) => sameCompany(name, item.supplier))) {
      const number = first("certificate");
      const end = endDate(item, c.decisions, c.secondReviewer);
      const approvedEnd = end?.accepted ? end : undefined;
      const lead = number ?? approvedEnd;
      if (!lead) continue;
      const expired = !!end && end.value < c.today;
      // An ISO certificate has a number to check. A CUSMA certification may have none.
      const numbered = !!number || (item.docType === "CUSMA certification" && !item.fields.some((f) => f.key === "certificate"));
      const label = `${word(item.docType)}, ${item.supplier}`;
      fields.push({
        label: fields.some((f) => f.label === label) ? `${label} (${item.file})` : label,
        value: [number && msg("intake.numberIs", number.value), approvedEnd && msg("intake.validToDate", approvedEnd.value)]
          .filter(Boolean).join(", "),
        status: expired ? "flagged" : numbered && approvedEnd ? "verified" : "pending",
        note: expired ? msg("intake.endDatePassed") : undefined,
        source: sourceOf(item, lead.field),
      });
    }
    // Part values only exist for this product's components, so an approved one ties the lot to it.
    const lot = item.docType === "Mill certificate" && first("part") ? first("lot") : undefined;
    if (lot) {
      const recycled = Number.parseFloat(first("recycled")?.value.replace(",", ".") ?? "");
      const cast = valuesOf(item, "origin", c.decisions, c.secondReviewer).find((v) => v.accepted && /melt|cast/i.test(v.field.label));
      const before = lots.get(lot.value);
      lots.set(lot.value, {
        ...before, lot: lot.value, form: before?.form ?? first("grade")?.value ?? msg("intake.fromUpload"),
        recycledPct: Number.isFinite(recycled) ? recycled : before?.recycledPct,
        castingCountry: (cast && findCountry(cast.value)?.code) ?? before?.castingCountry,
        source: sourceOf(item, lot.field),
      });
    }
  }
  return { ...passport, fields: [...passport.fields, ...fields], lots: [...lots.values()] };
}
