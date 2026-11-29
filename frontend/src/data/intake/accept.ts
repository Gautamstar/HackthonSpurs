import type { ExtractedField, FieldKey, ReviewDecision, ReviewItem, SourceRef } from "../types";
import { isoDate, normalizeOrigin } from "./text";

export type Decisions = Record<string, ReviewDecision>;

/** Stable key for one field of one review item. */
export const decisionKey = (itemId: string, fieldId: string) => `${itemId}/${fieldId}`;

export interface Value {
  field: ExtractedField;
  value: string;
  /** A person has approved it, so it may change product records. */
  accepted: boolean;
}

/** Current values of one kind on an item, leaving out rejected ones and using corrections. */
export function valuesOf(item: ReviewItem, key: FieldKey, decisions: Decisions, secondReviewer: boolean): Value[] {
  return item.fields.filter((f) => f.key === key).flatMap((field) => {
    const d = decisions[decisionKey(item.id, field.id)];
    if (d?.status === "rejected") return [];
    const accepted = d?.status === "approved" || (d?.status === "corrected" && !secondReviewer);
    // A correction still waiting for a second reviewer must not change any check yet.
    const raw = accepted ? d?.value ?? field.value : field.value;
    const value = key === "origin" ? normalizeOrigin(raw) ?? raw : key === "validTo" ? isoDate(raw) || raw : raw;
    return [{ field, value, accepted }];
  });
}

export const sourceOf = (item: ReviewItem, field: ExtractedField): SourceRef =>
  ({ file: item.file, where: field.where, documentId: item.documentId, quote: field.quote });

/** Documents whose dates say whether something is still in force. */
export const DATED_TYPES = new Set(["ISO 9001 certificate", "CUSMA certification", "Origin declaration",
  "Insurance certificate", "Certificate", "Supplier notice"]);

/** Origin documents that prove no country unless a person has approved an end date that has not passed. */
export const NEEDS_END_DATE = new Set(["CUSMA certification", "Origin declaration"]);

/** The earliest end date a dated document states, if it states a readable one. */
export function endDate(item: ReviewItem, decisions: Decisions, secondReviewer: boolean): Value | undefined {
  if (!DATED_TYPES.has(item.docType)) return undefined;
  return valuesOf(item, "validTo", decisions, secondReviewer)
    .filter((v) => isoDate(v.value) === v.value)
    .sort((a, b) => a.value.localeCompare(b.value))[0];
}

/** Whether a document may still be relied on. A passed date always rules it out. */
export function inForce(item: ReviewItem, decisions: Decisions, secondReviewer: boolean, now: string) {
  const end = endDate(item, decisions, secondReviewer);
  if (end && end.value < now) return false;
  return !NEEDS_END_DATE.has(item.docType) || !!end?.accepted;
}

/** Today as YYYY-MM-DD in the viewer's time zone. */
export function today(now = new Date()) {
  return new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
}
