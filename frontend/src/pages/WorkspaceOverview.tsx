import { getDocumentInventory } from "../api/documentInventory";
import { describeProblem } from "../api/client";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { trackerHref, type TrackerSelection } from "../data/trackerAddress";
import { t } from "../i18n/messages";
import { KpiStrip } from "./KpiStrip";
import { ReceiptPending } from "./ReceiptPending";
import { ResumeWork } from "./work/ResumeWork";
import "./PrivateProducts.css";

/** Load only the first authorized inventory page; never imply that its counts are workspace totals. */
const readInventory = (signal: AbortSignal) => getDocumentInventory(undefined, signal);

/** Describe observations on actual returned receipts, including empty, failed and truncated reads. */
function CurrentWork() {
  const { state, reload } = usePrivateQuery(readInventory);
  if (state.kind === "loading") return <p role="status">{t("documentInventory.loading")}</p>;
  if (state.kind === "error") return <div><p role="alert">{describeProblem(state.code)}</p>
    <button className="btn" onClick={reload}>{t("documentInventory.refresh")}</button></div>;
  const items = state.data.items;
  const reading = items.filter(item => item.state === "Queued" || item.state === "Processing").length;
  const failed = items.filter(item => item.state === "Failed").length;
  const complete = items.find(item => item.state === "Completed");
  return <><p>{items.length ? t("hybrid.pageWork", items.length, reading, failed) : t("documentInventory.emptyPage")}</p>
    {complete && <ReceiptPending key={complete.id} item={complete} />}
    <a href="#/documents">{t("hybrid.allDocuments")}</a></>;
}

/** Open the core work areas without manufacturing a product revision or a pending review count. */
export function WorkspaceOverview({ real, lastScope, manufacturer = "", canScan = false }: {
  real: boolean; lastScope?: TrackerSelection; manufacturer?: string; canScan?: boolean;
}) {
  return <section className="private-proof"><header><h1>{t("hybrid.workspace")}</h1>
    <p>{t("hybrid.workspaceIntro")}</p></header>
  {real && canScan && <ResumeWork />}
  {real && canScan ? <KpiStrip manufacturer={manufacturer} /> : null}
  <section className="panel private-proof"><h2>{t("productEvidence.products")}</h2>
    <a className="btn btn--primary" href={lastScope ? trackerHref(lastScope) : "#/products"}>{lastScope ? t("hybrid.resume", lastScope.productKey, lastScope.revision) : t("hybrid.openProducts")}</a></section>
  <section className="panel private-proof"><h2>{t("hybrid.work")}</h2>
    {real ? <CurrentWork /> : <p>{t("documents.mockModeResultsAreInventedKeptIn")}</p>}
    <a href="#/review">{t("reviewQueue.reviewQueue")}</a></section></section>;
}
