import { useCallback } from "react";
import type { DirectoryEntry } from "../../api/evidenceDirectory";
import { getReceiptReviewSet, type ReviewSummary } from "../../api/reviews";
import { usePrivateQuery } from "../usePrivateQuery";

/** Read decision heads once per printed receipt, without loading review data for unrelated documents. */
export function useReviewedParts(receipt?: string) {
  const read = useCallback(async (signal: AbortSignal) => receipt ? getReceiptReviewSet(receipt, signal) : undefined, [receipt]);
  const { state } = usePrivateQuery(read);
  return { loading: !!receipt && state.kind === "loading", failed: !!receipt && (state.kind === "error" || state.kind === "ready" && state.data?.extensionOmitted === true),
    items: state.kind === "ready" && !state.data?.extensionOmitted ? state.data?.items ?? [] : [] };
}

/** Bind a single corrected part to the same printed BOM cell, never by similarity or shared part number. */
export function reviewedPart(entry: DirectoryEntry, heads: ReviewSummary[]) {
  if (entry.kind !== "material" || entry.locator?.kind !== "page") return;
  const fields = entry.fields.filter(f => f.field === "partId");
  const loc = entry.locator;
  if (fields.length !== 1 || !fields[0].literal || !loc.page || !loc.fragment || !loc.line) return;
  const matches = heads.filter(({ source }) => source.field === "partId" && source.rawValue === fields[0].literal &&
    source.rowContext?.geometry !== true && source.rowContext?.page === loc.page &&
    source.rowContext?.fragmentOrdinal === loc.fragment && source.rowContext?.rowLine === loc.line);
  if (matches.length !== 1) return;
  const { latestDecision: decision, version, assertionId } = matches[0];
  if (decision?.action !== "correct" || version < 1 || decision.version !== version || !decision.correctedValue?.trim()) return;
  return { value: decision.correctedValue, raw: fields[0].literal, assertionId, version };
}

export type ReviewedPart = NonNullable<ReturnType<typeof reviewedPart>>;
