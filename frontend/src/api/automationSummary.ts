import { toProblem } from "./client";
import { ApiError } from "./errors";
import { workspaceFetch } from "./workspaceFetch";

export interface AutomationSummary {
  totalDocuments: number;
  availableDocuments: number;
  partialDocuments: number;
  pendingDocuments: number;
  unavailableDocuments: number;
  unclassifiedDocuments: number;
}

export const automationBuckets = [
  "availableDocuments", "partialDocuments", "pendingDocuments", "unavailableDocuments", "unclassifiedDocuments",
] as const;

/** Check that a response value represents a displayable, exact document count. */
function isCount(value: unknown): value is number {
  return typeof value === "number" && Number.isSafeInteger(value) && value >= 0;
}

/** Validate the entire partition before rendering any counts from the response body. */
function isSummary(body: unknown): body is AutomationSummary {
  if (!body || typeof body !== "object" || Array.isArray(body)) return false;
  const { totalDocuments, ...counts } = body as Record<string, unknown>;
  if (!isCount(totalDocuments)) return false;
  let remaining = totalDocuments;
  for (const key of automationBuckets) {
    const value = counts[key];
    if (!isCount(value) || value > remaining) return false;
    remaining -= value;
  }
  return remaining === 0;
}

/** Fetch an uncached workspace-wide snapshot; signal cancels it when the private view closes. */
export async function getAutomationSummary(signal: AbortSignal): Promise<AutomationSummary> {
  const response = await workspaceFetch("/api/workspace/automation-summary", {
    signal, cache: "no-store", headers: { Accept: "application/json" },
  });
  if (!response.ok) throw new ApiError(await toProblem(response));
  const body: unknown = await response.json();
  if (!isSummary(body)) throw new Error("Invalid automation summary");
  return body;
}
