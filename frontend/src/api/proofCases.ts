import { ApiError, toProblem } from "./client";
import type { RowSelection, ObservedLocation } from "./observations";
import type { ComparisonField, ProductDetail, RelianceAction } from "./productLines";
import type { ReviewAction, ReviewSource } from "./reviews";
import { workspaceFetch } from "./workspaceFetch";
import { ficheHref, isReceiptId } from "../data/receiptRoutes";

export type CaseAction = "establish" | "link" | "renew" | "rely";
export interface CaseClaim {
  assertionId: string; version: number; field: string; reviewAction: ReviewAction | null; assertion: ReviewSource;
  reviewedValue: string | null; reviewedUnit: string | null; locationKind: "row" | "metadata";
}
export interface CaseRow extends RowSelection {
  sourceFingerprint: string; locator: ObservedLocation; kind: string; productKey: string | null;
  revision: string | null; lineKey: string | null; partId: string | null; supplierId: string | null;
  lotId: string | null; assertions: CaseClaim[];
}
export interface ProofCaseView {
  caseId: string; expectedDigest: string; writesEnabled: boolean;
  target: CaseRow; source: CaseRow | null;
  baseline: { kind: "missing" | "legacy" | "scoped" | "ambiguous" | "unsupported"; lineId: string | null };
  renewableLinkId: string | null;
  events: { operationId: string; eventId: string; action: CaseAction; actorId: string; reason: string; recordedAt: string }[];
  eventsTruncated: boolean;
  blockers: string[]; availableActions: CaseAction[]; proof: ProductDetail | null;
}
export interface ProofIntent {
  action: CaseAction; reason: string; assertions?: { assertionId: string; version: number }[];
  legacyLineId?: string; linkId?: string; assertionId?: string; field?: ComparisonField; decision?: RelianceAction;
  revision?: string; expectedVersion?: number;
}
export interface CaseRequest extends ProofIntent { operationId: string; caseId: string; expectedDigest: string }
export interface CaseReceipt { action: CaseAction; operationId: string; eventId: string; lineId: string }

/** Carry a material and optional selected source using versioned server coordinates, never a free-form destination. */
function sourceQuery(source?: RowSelection) {
  return source ? new URLSearchParams({ sourceDocumentId: source.documentId,
    sourceProjectionVersion: String(source.projectionVersion), sourceRowKey: source.rowKey }) : new URLSearchParams();
}

/** Open a specific material's proof case, optionally comparing a separate source in the same private workspace. */
export function proofHref(target: RowSelection, source?: RowSelection) {
  const q = sourceQuery(source);
  q.set("case", "proof");
  return ficheHref(target.documentId, target.rowKey, target.projectionVersion) + "&" + q;
}

/** Build the API address solely from the pinned operands supplied to the proof workspace. */
export function caseUrl(target: RowSelection, source?: RowSelection) {
  const q = sourceQuery(source);
  q.set("projectionVersion", String(target.projectionVersion)); q.set("rowKey", target.rowKey);
  return "/api/documents/" + encodeURIComponent(target.documentId) + "/proof-case?" + q;
}

/** Reject partially supplied, repeated or invalid source selectors instead of falling back to another source. */
export function requestedCaseSource(query: URLSearchParams): RowSelection | undefined | false {
  const keys = ["sourceDocumentId", "sourceRowKey", "sourceProjectionVersion"];
  if (!keys.some(k => query.has(k))) return;
  if (keys.some(k => query.getAll(k).length !== 1)) return false;
  const [documentId, rowKey, version] = keys.map(k => query.get(k) ?? "");
  const selector = { documentId, rowKey, projectionVersion: Number(version) };
  return /^[1-9]\d{0,9}$/.test(version) && validCaseRow(selector) ? selector : false;
}

/** Check canonical UUID, integer generation and decoded UTF-8 bounds for one exact case row. */
export function validCaseRow(row: RowSelection) {
  return isReceiptId(row.documentId) && row.documentId !== "00000000-0000-0000-0000-000000000000" &&
    Number.isInteger(row.projectionVersion) && row.projectionVersion >= 1 && row.projectionVersion <= 2_147_483_647 &&
    typeof row.rowKey === "string" && !!row.rowKey && row.rowKey.trim() === row.rowKey &&
    new TextEncoder().encode(row.rowKey).length <= 256 &&
    !Array.from(row.rowKey).some(char => {
      const code = char.charCodeAt(0);
      return code < 32 || code >= 127 && code <= 159;
    });
}

/** Confirm two server/client selectors identify the same physical generation and row. */
export function sameCaseRow(first: RowSelection, second: RowSelection) {
  return first.documentId.toLowerCase() === second.documentId.toLowerCase() &&
    first.projectionVersion === second.projectionVersion && first.rowKey === second.rowKey;
}

/** Open a returned material/declaration pair in the same direction regardless of the inspected side. */
export function proofPairHref(first: RowSelection & { kind: string }, second: RowSelection & { kind: string }) {
  if (!validCaseRow(first) || !validCaseRow(second)) return;
  if (first.kind === "material" && second.kind === "declaration") return proofHref(first, second);
  if (second.kind === "material" && first.kind === "declaration") return proofHref(second, first);
}

/** Submit one explicit intent to the exact open case; a caller may replay an uncertain request unchanged. */
export async function postProofCase(url: string, request: CaseRequest, signal?: AbortSignal): Promise<CaseReceipt> {
  const res = await workspaceFetch(url, { method: "POST", signal, headers: { "Content-Type": "application/json" },
    body: JSON.stringify(request) });
  if (!res.ok) throw new ApiError(await toProblem(res));
  return res.json() as Promise<CaseReceipt>;
}
