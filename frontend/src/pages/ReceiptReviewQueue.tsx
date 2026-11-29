import { useSyncExternalStore } from "react";
import { describeProblem } from "../api/client";
import { isAssertionId, isReceiptId, locationText, readingHref, receiptHref } from "../data/receiptRoutes";
import { useReceiptQueue } from "../data/useReceiptQueue";
import { t } from "../i18n/messages";
import { ReceiptAssertion } from "./ReceiptAssertion";
import { DocumentInventory } from "./DocumentInventory";
import { ReceiptPicker } from "./ReceiptPicker";
import "./ReviewQueue.css";
import "./ReceiptReview.css";

/** Keep the source and decisions first on compact screens; keep the full list on desktop. */
const compact = () => window.matchMedia("(max-width: 760px)").matches;
const listen = (notify: () => void) => {
  const m = window.matchMedia("(max-width: 760px)");
  m.addEventListener("change", notify);
  return () => m.removeEventListener("change", notify);
};

/** Open, read and review persisted assertions for a server receipt, not the fixture queue. */
export function ReceiptReviewQueue({ receipt, assertion, canReview, bookmarks, rememberReceipt }: {
  receipt: string; assertion?: string; canReview: boolean; bookmarks: string[]; rememberReceipt: (id: string) => void;
}) {
  const valid = isReceiptId(receipt);
  return <div className="rq">
    <header className="rq__head">
      <h1>{t("reviewQueue.reviewQueue")}</h1>
      <p>{t("receiptReview.reviewIntro")}</p>
    </header>
    {!valid && <DocumentInventory screen="review" />}
    {!valid && <div className="panel">
      {receipt && <p role="alert">{t("documents.invalidDocumentLink")}</p>}
      <ReceiptPicker screen="review" />
      <p><a href="#/documents">{t("documents.documents")}</a> · <a href="#/products">{t("privateProduct.title")}</a> · {
        <a href="#/review/demo">{t("receiptReview.openFixture")}</a>
      }</p>
      {bookmarks.length > 0 && <nav aria-label={t("receiptReview.bookmarks")}>
        <h2>{t("receiptReview.bookmarks")}</h2>
        <ul>{bookmarks.map((id) => <li key={id}><a className="mono" href={receiptHref("review", id)}>{id}</a></li>)}</ul>
      </nav>}
    </div>}
    {valid && <ReceiptQueueColumns key={receipt} receipt={receipt} assertion={assertion} canReview={canReview}
      rememberReceipt={rememberReceipt} />}
  </div>;
}

/** Fill the existing document, source and values columns with the cited receipt and its selected server assertion. */
function ReceiptQueueColumns({ receipt, assertion, canReview, rememberReceipt }: {
  receipt: string; assertion?: string; canReview: boolean; rememberReceipt: (id: string) => void;
}) {
  const narrow = useSyncExternalStore(listen, compact, () => false);
  const list = useReceiptQueue(receipt, rememberReceipt);
  const selected = assertion ?? list.items[0]?.assertionId;
  return <>
    <details className="review-context" open={!narrow || undefined}><summary>{t("receiptReview.receiptLinks")}</summary>
      <nav className="receipt-review__links" aria-label={t("receiptReview.receiptLinks")}>
        <a href="#/review">{t("receiptReview.anotherReceipt")}</a>
        <a href={readingHref(receipt)}>{t("intake.openReceipt")}</a>
        <a href={receiptHref("products", receipt)}>{t("receiptReview.openTracker")}</a>
        <a href={receiptHref("problems", receipt)}>{t("receiptReview.openProblems")}</a>
        <a href="#/products">{t("privateProduct.title")}</a>
      </nav></details>
    <div className="rq__grid">
      <section className="rq__list" aria-labelledby="receipt-review-list">
        <h2 className="rq__colhead" id="receipt-review-list">{t("receiptReview.assertions")}</h2>
        {list.items.length > 0 && <small>{t("hybrid.fieldsLoaded", list.items.filter(i => !i.latestDecision).length,
          list.items.filter(i => i.latestDecision?.action === "unresolved" || i.source.status === "conflict").length)}</small>}
        <details className="review-field-picker" open={!narrow || undefined}>
          <summary>{t("hybrid.chooseField")}</summary>
          {list.items.length > 1 && <small>{t("hybrid.fieldCount", list.items.length)}</small>}
          <ul>{list.items.map((item) => {
            const locator = item.source.evidence[0]?.locator;
            return <li key={item.assertionId} data-assertion-id={item.assertionId}>
              <a className="doc-btn" aria-current={item.assertionId === selected || undefined}
                href={receiptHref("review", receipt, item.assertionId)}>
                <span className="doc-btn__name">{t(`receiptReview.field.${item.source.field}`)}</span>
                <span className="doc-btn__meta">{locator && locationText(locator)} · {
                  item.latestDecision ? t(`receiptReview.action.${item.latestDecision.action}`) : t("receiptReview.unreviewed")
                }</span>
              </a>
            </li>;
          })}</ul></details>
        <div className="receipt-review__body">
          {list.busy && <p role="status">{t("receiptReview.loading")}</p>}
          {list.error && <p role="alert">{describeProblem(list.error)}</p>}
          {list.extensionOmitted && <p role="status">{t("receiptReview.extensionOmitted")}</p>}
          {!list.busy && !list.error && !list.items.length && <p>{t("receiptReview.empty")}</p>}
          {list.nextOffset !== null && <button className="btn btn--sm" type="button" disabled={list.busy} onClick={list.loadMore}>
            {t("receiptReview.moreAssertions")}
          </button>}
          {list.error && list.nextOffset === null && <button className="btn btn--sm" type="button" onClick={list.reload}>
            {t("receiptReview.reloadList")}
          </button>}
        </div>
      </section>
      {selected && isAssertionId(selected) && <ReceiptAssertion key={selected} receipt={receipt} assertion={selected}
        canReview={canReview} onHead={list.updateHead} />}
      {selected !== undefined && !isAssertionId(selected) && <p role="alert">{t("receiptReview.invalidAssertion")}</p>}
    </div>
  </>;
}
