import { useCallback } from "react";
import type { DocumentInventoryItem } from "../api/documentInventory";
import { describeProblem } from "../api/client";
import { getReviewPage } from "../api/reviews";
import { receiptHref } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { getLanguage } from "../i18n/locale";
import { t } from "../i18n/messages";

/** Inspect one completed receipt, not a guessed workspace-wide queue or a document-to-product association. */
export function ReceiptPending({ item }: { item: DocumentInventoryItem }) {
  const read = useCallback((signal: AbortSignal) => getReviewPage(item.id, 0, signal), [item.id]);
  const { state, reload } = usePrivateQuery(read);
  const when = new Intl.DateTimeFormat(getLanguage(), { dateStyle: "short", timeStyle: "short" }).format(new Date(item.createdAt));
  return <div className="hybrid-pending"><strong>{t("hybrid.receiptWork", when)}</strong>
    {state.kind === "loading" && <p role="status">{t("receiptReview.loading")}</p>}
    {state.kind === "error" && <><p role="alert">{describeProblem(state.code)}</p>
      <button className="btn btn--sm" onClick={reload}>{t("receiptReview.reloadList")}</button></>}
    {state.kind === "ready" && (() => {
      const pending = state.data.items.filter(i => !i.latestDecision);
      const first = pending.length === 1 && !state.data.extensionOmitted && state.data.nextOffset === null ? pending[0] : undefined;
      const unresolved = state.data.items.filter(i => i.latestDecision?.action === "unresolved" || i.source.status === "conflict").length;
      return <><p>{t("hybrid.fieldsLoaded", pending.length, unresolved)}</p>
        {(state.data.extensionOmitted || state.data.nextOffset !== null) && <p>{t("hybrid.partial")}</p>}
        <a href={receiptHref("review", item.id, first?.assertionId)}>
          {first ? t("hybrid.reviewField", t(`receiptReview.field.${first.source.field}`)) : t("receiptReview.openReview")}</a></>;
    })()}
  </div>;
}
