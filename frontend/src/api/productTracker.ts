import { getJson } from "./client";
import type { RowSelection } from "./observations";
import type { ReviewSource } from "./reviews";
import { trackerQuery, type TrackerSelection } from "../data/trackerAddress";

export interface TrackerCitation {
  documentId: string;
  sheet: string;
  cells: string[];
}

export interface TrackerScope {
  productKey: string;
  revision: string;
  drawingId: string | null;
  status: string | null;
  source: TrackerCitation;
}

export interface TrackerCost {
  amount: number;
  currency: string;
  basis: "per_input_unit" | "material_per_finished_unit" | "standard_cost_per_finished_unit";
  source: TrackerCitation;
}

export interface TrackerOriginProof {
  documentId: string;
  assertionId: string;
  version: number;
  field: "manufacturingOrigin" | "declaredOrigin";
  country: string;
  source: ReviewSource;
}

export interface TrackerObservation extends RowSelection {
  sourceFingerprint: string;
}

export interface TrackerLine {
  lineId: string | null;
  partId: string | null;
  description: string | null;
  quantity: number | null;
  unit: string | null;
  lotId: string | null;
  supplierId: string | null;
  supplier: string | null;
  unitCost: TrackerCost | null;
  extendedCost: TrackerCost | null;
  suggestedHs: { value: string; source: TrackerCitation } | null;
  source: TrackerCitation;
  originStatus: "regional" | "non_regional" | "unknown";
  originCountry: string | null;
  originProofs: TrackerOriginProof[];
  proofLineId: string | null;
  originIssue: string | null;
  observation?: TrackerObservation | null;
  observationIssue?: string | null;
}

export interface TrackerResult {
  productKey: string;
  revision: string;
  bomReceiptId: string;
  costingReceiptId: string | null;
  bomRevision: Omit<TrackerScope, "productKey"> | null;
  costCompatibility: "not_selected" | "revision_unconfirmed" | "revision_mismatch" | "revision_matched" | "unavailable";
  finishedUnitCost: TrackerCost | null;
  currency: string | null;
  denominatorComplete: boolean;
  totalValue: number | null;
  knownValue: number | null;
  regionalValue: number | null;
  nonRegionalValue: number | null;
  unknownOriginValue: number | null;
  evidenceCoveragePercent: number | null;
  regionalEvidencePercent: number | null;
  costedLineCount: number;
  missingCostLineCount: number;
  lines: TrackerLine[];
  issues: string[];
  asOf?: string | null;
  costBasisDate?: { date: string; source: TrackerCitation } | null;
  priorityIndex?: number | null;
}

const base = "/api/product-lines/tracker";

/** Read only exact product/revision choices observed in the selected native BOM receipt. */
export function getTrackerScopes(bomReceiptId: string, signal: AbortSignal) {
  return getJson<{ scopes: TrackerScope[] }>(`${base}/scopes?${new URLSearchParams({ bomReceiptId })}`, signal);
}

/** Load the requested tracker from persisted workspace sources; never infer values on the client. */
export function getTracker(selection: TrackerSelection, signal: AbortSignal) {
  return getJson<TrackerResult>(`${base}?${trackerQuery(selection)}`, signal);
}
