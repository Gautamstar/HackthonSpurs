import { useEffect, useState } from "react";
import { api, ApiError } from "../api/client";
import { getReceiptReviews, type ReviewSummary } from "../api/reviews";
import { groupReceiptEvidence, type EvidenceGroup } from "./receiptEvidence";

type EvidenceState = { kind: "loading" } | { kind: "error"; code: string }
  | { kind: "ready"; items: ReviewSummary[]; groups: EvidenceGroup[] };

/** Fetch all current T6 heads afresh and group only using persisted native heading coordinates. */
export function useReceiptEvidence(receipt: string) {
  const [state, setState] = useState<EvidenceState>({ kind: "loading" });
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    /** Read current review heads then recover workbook grouping evidence only if needed. */
    async function check() {
      try {
        const items = await getReceiptReviews(receipt, signal);
        const native = items.some((item) => item.source.evidence[0]?.locator.kind === "cells");
        const published = native ? await api.result(receipt, signal) : undefined;
        if (!signal.aborted) setState({ kind: "ready", items, groups: groupReceiptEvidence(items, published?.reading.fragments ?? []) });
      } catch (err) {
        if (!signal.aborted) setState({ kind: "error", code: err instanceof ApiError ? err.problem.code : "unknown_error" });
      }
    }
    void check();
    return () => controller.abort();
  }, [receipt, revision]);

  /** Replace the displayed evidence with a new server read; do not keep a stale success during failure. */
  function reload() {
    setState({ kind: "loading" });
    setRevision((current) => current + 1);
  }

  return { state, reload };
}
