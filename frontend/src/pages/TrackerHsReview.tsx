import { useCallback, useState } from "react";
import { describeProblem } from "../api/client";
import type { TrackerCitation } from "../api/productTracker";
import { getReceiptReviewSet } from "../api/reviews";
import { receiptHref } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";

/** Resolve an exact cell on the selected physical row; a repeated code or shared header alone cannot select a decision. */
function LocatedReview({ citation }: { citation: TrackerCitation }) {
  const read = useCallback(async (signal: AbortSignal) => {
    const page = await getReceiptReviewSet(citation.documentId, signal);
    if (page.extensionOmitted) return null;
    const matches = page.items.filter(i => i.source.field === "suggestedHs" && i.workbookRow?.sheet === citation.sheet &&
      i.source.evidence.some(e => e.locator.kind === "cells" && e.locator.sheet === citation.sheet &&
        citation.cells.includes(e.locator.range) && Number(/^\$?[A-Z]+\$?(\d+)$/i.exec(e.locator.range)?.[1]) === i.workbookRow?.row));
    return matches.length === 1 ? matches[0] : null;
  }, [citation]);
  const { state } = usePrivateQuery(read);
  if (state.kind === "loading") return <p role="status">{t("tracker.loading")}</p>;
  if (state.kind === "error") return <p role="alert">{describeProblem(state.code)}</p>;
  const assertion = state.data;
  if (!assertion) return <p>{t("tracker.hsNotLocated")}</p>;
  return <>
    {assertion.latestDecision?.reason && <p>{t("receiptReview.reason")}: {assertion.latestDecision.reason}</p>}
    <a href={receiptHref("review", citation.documentId, assertion.assertionId)}>{t("tracker.hsReviewSource")}</a>
  </>;
}

/** Load the persisted review only on demand; do not approve, overwrite or synthesize classifications in Products. */
export function TrackerHsReview({ citation }: { citation: TrackerCitation }) {
  const [open, setOpen] = useState(false);
  return <details onToggle={e => setOpen(e.currentTarget.open)}>
    <summary>{t("tracker.hsReview")}</summary>
    {open && <LocatedReview citation={citation} />}
  </details>;
}
