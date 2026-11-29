import type { BomLine, EvidenceType, ReviewItem, SourceRef } from "../types";
import { inForce, sourceOf, valuesOf, type Decisions } from "./accept";
import { PROOF, STRONG } from "./proof";
import type { Resolution } from "./hsCodes";
import { findCountry, normalizeOrigin } from "./text";
import { t as msg } from "../../i18n/messages";

/** The choice that leaves a line without proof while better evidence is requested. */
export const UNPROVEN = "unproven";

/** Show a country code as the rules' country name, or say the origin is unknown. */
export const countryName = (code?: string) => (code ? normalizeOrigin(code) ?? code : msg("intake.valueUnknown"));

/** Why a statement cannot be chosen as proof. */
export type Blocked = "bom" | "notProof" | "unreviewed" | "notInForce" | "unknown" | "oneLot";

export interface Statement {
  id: string;
  /** A country code, or undefined when the document says the origin is not known. */
  country?: string;
  /** What kind of upload says it. Product records have none. */
  docType?: string;
  evidence?: EvidenceType;
  source?: SourceRef;
  quote?: string;
  blocked?: Blocked;
}

export type OriginStatus = "conflict" | "reopened" | "resolved";

export interface OriginConflict {
  key: string;
  line: BomLine;
  statements: Statement[];
  resolution?: Resolution;
  status: OriginStatus;
}

interface OriginContext {
  productId: string;
  /** The product record's own lines, before uploads are applied. */
  bom: BomLine[];
  items: ReviewItem[];
  decisions: Decisions;
  secondReviewer: boolean;
  today: string;
  resolutions: Record<string, Resolution>;
}

/** What the product record claims, and what its own evidence shows. */
function recordStatements(line: BomLine): Statement[] {
  const claimed = findCountry(line.originPerBom)?.code;
  const claim: Statement[] = claimed ? [{ id: `bom|${claimed}`, country: claimed, blocked: "bom" }] : [];
  if (!line.evidencedCountry) return claim;
  return [...claim, {
    id: `record|${line.evidencedCountry}`, country: line.evidencedCountry, evidence: line.evidence,
    source: line.source, blocked: STRONG.has(line.evidence) ? undefined : "notProof",
  }];
}

/** What one upload says about one component's origin. */
function uploadStatements(item: ReviewItem, line: BomLine, c: OriginContext): Statement[] {
  const part = line.componentId;
  const mentioned = [...new Set(item.fields.flatMap((f) => (f.key === "part" ? [f.value] : [])))];
  const only = mentioned.length === 1 && mentioned[0] === part;
  const origins = valuesOf(item, "origin", c.decisions, c.secondReviewer)
    .filter((v) => (v.field.part ? v.field.part === part : only));
  // A supplier that will not certify an origin leaves it unknown for the parts it lists.
  const notes = origins.length || !mentioned.includes(part)
    ? [] : valuesOf(item, "originNote", c.decisions, c.secondReviewer);
  const proof = PROOF[item.docType];
  const partOk = valuesOf(item, "part", c.decisions, c.secondReviewer).some((v) => v.accepted && v.value === part);
  return [...origins, ...notes].flatMap((v): Statement[] => {
    const country = v.field.key === "origin" ? findCountry(v.value)?.code : undefined;
    if (v.field.key === "origin" && v.value !== "Unknown" && !country) return [];
    const blocked: Blocked | undefined = !country ? "unknown"
      : !proof ? "notProof"
        : !v.accepted || (!v.field.part && !partOk) ? "unreviewed"
          : !inForce(item, c.decisions, c.secondReviewer, c.today) ? "notInForce"
            : line.evidence === "lot_dependent" && proof.type === "lot_specific_mill_test_report" ? "oneLot"
              : undefined;
    return [{
      id: `${item.id}|${country ?? "unknown"}`, country, docType: item.docType, evidence: proof?.type,
      source: sourceOf(item, v.field), quote: v.field.quote, blocked,
    }];
  });
}

function statusOf(statements: Statement[], resolution?: Resolution): OriginStatus {
  if (!resolution) return "conflict";
  const newer = statements.some((s) => !resolution.seen.includes(s.id));
  const gone = resolution.code !== UNPROVEN && !statements.some((s) => s.id === resolution.code && !s.blocked);
  return newer || gone ? "reopened" : "resolved";
}

/** Components whose sources name different origins, or a country that another source calls unknown. */
export function originConflicts(c: OriginContext): OriginConflict[] {
  return c.bom.flatMap((line) => {
    const all = [...recordStatements(line), ...c.items.flatMap((item) => uploadStatements(item, line, c))];
    const statements = [...new Map(all.map((s) => [s.id, s])).values()];
    const key = `origin/${c.productId}/${line.componentId}`;
    const resolution = c.resolutions[key];
    if (new Set(statements.map((s) => s.country ?? "")).size < 2 && !resolution) return [];
    return [{ key, line, statements, resolution, status: statusOf(statements, resolution) }];
  });
}
