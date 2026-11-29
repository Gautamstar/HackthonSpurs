import type { ProductEvidence, ReviewItem, SourceRef } from "../types";
import { sourceOf, valuesOf, type Decisions } from "./accept";

/** A person's choice of code, with the codes that were on file when it was made. */
export interface Resolution {
  code: string;
  reason: string;
  by: string;
  at: string;
  seen: string[];
}

export interface HsEvidence {
  /** The upload that states the code. A product record's code has no document behind it. */
  source?: SourceRef;
  /** Words the code was read from. */
  quote?: string;
  /** A person has approved this reading in the review queue. */
  reviewed: boolean;
}

export interface HsCandidate {
  code: string;
  evidence: HsEvidence[];
}

/** "reopened" means a code appeared after a person made their choice. */
export type HsStatus = "conflict" | "reopened" | "suggested" | "confirmed" | "missing";

export interface HsItem {
  key: string;
  id: string;
  description: string;
  finished: boolean;
  candidates: HsCandidate[];
  resolution?: Resolution;
  status: HsStatus;
}

/** Six digits written one way, so "731815" and "7318.15" are the same code. */
export function hsCode(raw: string) {
  const m = raw.trim().match(/^(\d{4})\.?(\d{2})$/);
  return m ? `${m[1]}.${m[2]}` : "";
}

/** The product and its components, under every number documents may use. */
export const hsTargets = (product: ProductEvidence) => [
  { id: product.productId, aliases: [product.productId, product.customerPart].filter(Boolean) },
  ...product.bom.map((l) => ({ id: l.componentId, aliases: [l.componentId] })),
];

function statusOf(candidates: HsCandidate[], resolution?: Resolution): HsStatus {
  if (resolution) return candidates.every((c) => resolution.seen.includes(c.code)) ? "confirmed" : "reopened";
  if (!candidates.length) return "missing";
  return candidates.length > 1 ? "conflict" : "suggested";
}

interface HsContext {
  product: ProductEvidence;
  items: ReviewItem[];
  decisions: Decisions;
  secondReviewer: boolean;
  resolutions: Record<string, Resolution>;
}

/** Every code on file for each item, kept side by side. Nothing is chosen automatically. */
export function hsItems(c: HsContext): HsItem[] {
  const lines = new Map(c.product.bom.map((l) => [l.componentId, l]));
  const items = hsTargets(c.product).map(({ id }) => {
    const line = lines.get(id);
    const byCode = new Map<string, HsEvidence[]>();
    const add = (raw: string, evidence: HsEvidence) => {
      const code = hsCode(raw);
      if (code) byCode.set(code, [...(byCode.get(code) ?? []), evidence]);
    };
    // The record's own source document proves origin, not classification, so it is not cited.
    if (line) add(line.suggestedHs, { reviewed: false });
    for (const item of c.items) {
      for (const v of valuesOf(item, "hs", c.decisions, c.secondReviewer).filter((v) => v.field.part === id)) {
        add(v.value, { source: sourceOf(item, v.field), quote: v.field.quote, reviewed: v.accepted });
      }
    }
    const candidates = [...byCode].map(([code, evidence]) => ({ code, evidence }));
    const key = `${c.product.productId}/${id}`;
    const resolution = c.resolutions[key];
    return {
      key, id, finished: !line, candidates, resolution,
      description: line?.description ?? c.product.description,
      status: statusOf(candidates, resolution),
    };
  });
  const order: HsStatus[] = ["reopened", "conflict", "missing", "suggested", "confirmed"];
  return items.sort((a, b) => Number(b.finished) - Number(a.finished) || order.indexOf(a.status) - order.indexOf(b.status));
}
