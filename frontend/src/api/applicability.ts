import type { ObservedEvidence, ObservedLocation, RowSelection } from "./observations";
import type { TrackerSelection } from "../data/trackerAddress";

export interface RelatedRow extends RowSelection {
  label: string | null; kind: string; locator: ObservedLocation;
  trackerScope: TrackerSelection | null; sourceFingerprint: string;
}
export interface ApplicabilityCheck { field: string; equal: boolean; source: ObservedEvidence[]; target: ObservedEvidence[] }
interface Suggestion {
  target: RelatedRow; state: "candidate" | "restricted" | "ambiguous"; checks: ApplicabilityCheck[]; reasons: string[];
}
interface RecordedUse {
  linkId: string; lineId: string; target: RelatedRow | null; trackerScope: TrackerSelection | null;
  state: "usable" | "restricted" | "historical"; reasons: string[]; recordedAt: string;
  declaredOriginCheck?: ApplicabilityCheck | null;
  evidenceDocumentId: string; sourceAssertions: { assertionId: string; version: number }[];
  targetIdentity: { productId: string; lineId: string; partId: string; lotId?: string | null; supplierId?: string | null };
}
export interface ApplicabilityView {
  source: RelatedRow; asOf: string; recordedUses: RecordedUse[]; suggestions: Suggestion[];
  truncated: boolean; lookupState: "searched" | "limited" | "insufficient_identity" | "unsupported_kind";
}

/** Request the snapshot of recorded and possible counterparts for the exact selected source and version. */
export function applicabilityUrl({ documentId, rowKey, projectionVersion }: RowSelection) {
  return "/api/documents/" + encodeURIComponent(documentId) + "/applicability?" +
    new URLSearchParams({ rowKey, projectionVersion: String(projectionVersion) });
}
