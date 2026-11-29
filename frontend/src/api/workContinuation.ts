import { getJson, toProblem } from "./client";
import { ApiError } from "./errors";
import type { RowSelection } from "./observations";
import { workspaceFetch } from "./workspaceFetch";

const path = "/api/workspace/continuation";

export type WorkTarget = RowSelection & (
  { kind: "row" } |
  { kind: "exception"; issueCode: string } |
  { kind: "review"; assertionId: string; assertionVersion: number }
);

export type WorkContinuationView = { version: number } & (
  { state: "ready"; target: WorkTarget } |
  { state: "empty" | "unavailable" | "read_only"; target: null }
);

export interface WorkOperation {
  operationId: string;
  expectedVersion: number;
  target: WorkTarget | null;
}

/** Read the current verified account pointer, without any actor or destination query inputs. */
export function readWorkContinuation(signal?: AbortSignal) {
  return getJson<WorkContinuationView>(path, signal);
}

/** Send exactly this versioned operation; replay expects the same UUID, version and selectors. */
export async function saveWorkContinuation(operation: WorkOperation, signal?: AbortSignal) {
  const response = await workspaceFetch(path, { method: "POST", signal,
    headers: { "Content-Type": "application/json" }, body: JSON.stringify(operation) });
  if (!response.ok) throw new ApiError(await toProblem(response));
}

/** Compare only the typed selectors for the exact work target, not its display text or object order. */
export function sameWorkTarget(left: WorkTarget | null, right: WorkTarget | null) {
  if (!left || !right) return left === right;
  if (left.kind !== right.kind || left.documentId !== right.documentId ||
      left.projectionVersion !== right.projectionVersion || left.rowKey !== right.rowKey) return false;
  if (left.kind === "exception" && right.kind === "exception") return left.issueCode === right.issueCode;
  if (left.kind === "review" && right.kind === "review")
    return left.assertionId === right.assertionId && left.assertionVersion === right.assertionVersion;
  return true;
}
