import { getJson, toProblem } from "./client";
import { ApiError } from "./errors";
import type { Locator } from "./types";
import { workspaceFetch } from "./workspaceFetch";

export type ReviewField = "productId" | "lineId" | "partId" | "lotId" | "supplier" | "supplierId" |
  "invoiceNumber" | "purchaseOrder" | "declaredOrigin" | "manufacturingOrigin" | "unitCost" |
  "extendedCost" | "declaredValue" | "quantity" | "netMass" | "suggestedHs" | "documentDate" | "documentType" | "validFrom" | "validTo";
export type ReviewAction = "accept" | "correct" | "reject" | "unresolved";

export interface CandidateEvidence {
  locator: Extract<Locator, { kind: "page" | "cells" }>;
  excerpt: string;
  cellSource?: "literal" | "formulaCache";
}

export interface ReviewSource {
  field: ReviewField;
  rawValue: string;
  normalizedValue: string | null;
  unit: string | null;
  status: "candidate" | "unresolved" | "conflict";
  evidence: CandidateEvidence[];
  rowContext?: { page: number; fragmentOrdinal: number; headerLine: number; rowLine: number; geometry?: boolean };
}

export interface DecisionRequest {
  operationId: string;
  expectedVersion: number;
  action: ReviewAction;
  correctedValue?: string;
  correctedUnit?: string;
  reason?: string;
}

export interface StoredDecision {
  version: number;
  operationId: string;
  action: ReviewAction;
  correctedValue: string | null;
  correctedUnit: string | null;
  reason: string | null;
  actorId: string;
  decidedAt: string;
}

export interface ReviewSummary {
  assertionId: string;
  source: ReviewSource;
  version: number;
  latestDecision: StoredDecision | null;
  workbookRow?: { sheet: string; headerRow: number; firstColumn: number; row: number };
}

export interface ReviewPage {
  documentId: string;
  projectionVersion: number;
  items: ReviewSummary[];
  nextOffset: number | null;
  extensionOmitted?: boolean;
}

export interface ReviewDetail extends ReviewSummary {
  documentId: string;
  projectionVersion: number;
  history: StoredDecision[];
  nextAfterVersion: number | null;
}

/** Build a same-origin path from the receipt and optional opaque assertion ID. */
function reviewPath(documentId: string, assertionId?: string) {
  const path = "/api/documents/" + encodeURIComponent(documentId) + "/reviews";
  return assertionId ? path + "/" + encodeURIComponent(assertionId) : path;
}

/** Read a receipt's current assertion page from the server-provided ordinal offset. */
export function getReviewPage(documentId: string, offset = 0, signal?: AbortSignal) {
  return getJson<ReviewPage>(reviewPath(documentId) + "?offset=" + offset + "&limit=25", signal);
}

/** Read the source, current head and history after the given version for a receipt assertion. */
export function getReviewDetail(documentId: string, assertionId: string, afterVersion = 0, signal?: AbortSignal) {
  return getJson<ReviewDetail>(reviewPath(documentId, assertionId) + "?afterVersion=" + afterVersion + "&limit=25", signal);
}

/** Append or replay the exact decision request for a receipt assertion using the workspace session. */
export async function postReviewDecision(documentId: string, assertionId: string, input: DecisionRequest) {
  const response = await workspaceFetch(reviewPath(documentId, assertionId) + "/decisions", {
    method: "POST",
    headers: { Accept: "application/json", "Content-Type": "application/json" },
    body: JSON.stringify(input),
  });
  if (!response.ok) throw new ApiError(await toProblem(response));
  return (await response.json()) as StoredDecision;
}

/** Read all current assertion heads for one receipt, preserving any projection limitation. */
export async function getReceiptReviewSet(documentId: string, signal: AbortSignal) {
  const items: ReviewSummary[] = [];
  let offset = 0;
  let projectionVersion: number | undefined;
  let extensionOmitted = false;
  for (;;) {
    const page = await getReviewPage(documentId, offset, signal);
    if (page.documentId !== documentId) throw new Error("review_source_changed");
    if (projectionVersion !== undefined && projectionVersion !== page.projectionVersion) throw new Error("review_projection_changed");
    projectionVersion = page.projectionVersion;
    extensionOmitted ||= page.extensionOmitted === true;
    items.push(...page.items);
    if (page.nextOffset === null) return { items, extensionOmitted };
    if (page.nextOffset <= offset || page.nextOffset > 5000) throw new Error("invalid_review_cursor");
    offset = page.nextOffset;
  }
}

/** Read all current assertion heads for one receipt, without emitting partial request results. */
export async function getReceiptReviews(documentId: string, signal: AbortSignal): Promise<ReviewSummary[]> {
  return (await getReceiptReviewSet(documentId, signal)).items;
}
