import { useEffect, useRef, useState } from "react";
import { ApiError } from "../api/client";
import { getReviewPage, type ReviewPage, type ReviewSummary } from "../api/reviews";

/** Page current review summaries for a receipt; refresh an inspected row only from a confirmed server head. */
export function useReceiptQueue(receipt: string, onVerified: (receipt: string) => void) {
  const [page, setPage] = useState<ReviewPage>();
  const [busy, setBusy] = useState(true);
  const [error, setError] = useState<string>();
  const [revision, setRevision] = useState(0);
  const controllerRef = useRef<AbortController>(null);
  const reads = useRef(false);

  useEffect(() => {
    const controller = new AbortController();
    controllerRef.current = controller;
    getReviewPage(receipt, 0, controller.signal).then((result) => {
      if (!controller.signal.aborted) {
        setPage(result);
        onVerified(receipt);
      }
    }).catch((err: unknown) => {
      if (!controller.signal.aborted) setError(err instanceof ApiError ? err.problem.code : "unknown_error");
    }).finally(() => {
      if (!controller.signal.aborted) setBusy(false);
    });
    return () => controller.abort();
  }, [receipt, revision, onVerified]);

  /** Append the server's next batch, refusing to combine pages from distinct projections. */
  async function loadMore() {
    const controller = controllerRef.current;
    if (!page || page.nextOffset === null || reads.current || !controller) return;
    const offset = page.nextOffset;
    reads.current = true;
    setBusy(true);
    setError(undefined);
    try {
      const result = await getReviewPage(receipt, offset, controller.signal);
      if (result.projectionVersion !== page.projectionVersion)
        return reload();
      if (result.nextOffset !== null && (result.nextOffset <= offset || result.nextOffset > 5000))
        throw new Error("invalid_review_cursor");
      if (!controller.signal.aborted) setPage((previous) => previous && { ...result,
        items: [...previous.items, ...result.items], extensionOmitted: previous.extensionOmitted || result.extensionOmitted });
    } catch (err) {
      if (!controller.signal.aborted) setError(err instanceof ApiError ? err.problem.code : "unknown_error");
    } finally {
      reads.current = false;
      if (!controller.signal.aborted) setBusy(false);
    }
  }

  /** Reload the current projection starting at its first page. */
  function reload() {
    setPage(undefined);
    setError(undefined);
    setBusy(true);
    setRevision((current) => current + 1);
  }

  /** Replace the matching summary when a server read confirms its current version. */
  function updateHead(head: ReviewSummary) {
    setPage((previous) => previous && {
      ...previous,
      items: previous.items.map((item) => item.assertionId === head.assertionId && item.version <= head.version ? head : item),
    });
  }

  return { items: page?.items ?? [], nextOffset: page?.nextOffset ?? null, extensionOmitted: page?.extensionOmitted,
    busy, error, loadMore, reload, updateHead };
}
