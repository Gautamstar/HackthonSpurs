import { useEffect, useState } from "react";
import { apiMode } from "../api/client";
import { getSearchStats } from "../api/search";
import type { SearchStats } from "../api/types";
import { isReceiptId, readingHref, receiptHref, type ReceiptLocator } from "../data/receiptRoutes";
import { t } from "../i18n/messages";
import { getLanguage } from "../i18n/locale";
import { DocumentReading } from "./DocumentReading";
import { DocumentInventory } from "./DocumentInventory";
import { DocumentUploadPanel } from "./DocumentUploadPanel";
import { SemanticSearchPanel } from "./SemanticSearchPanel";
import { AuditSuggester } from "../components/AuditSuggester";
import { ProgressBar } from "../components/ProgressBar";
import { StorageBucketPanel } from "./StorageBucketPanel";
import "../styles/ui.css";
import "./Documents.css";

interface DocumentsProps {
  documentId: string;
  locator?: ReceiptLocator;
  /** Text cited by a finding, pointed out on the reading. */
  quote?: string;
  canUpload: boolean;
  rememberReceipt: (receipt: string) => void;
  /** Receipts this browser feeds into Open problems and the KPIs. */
  saved?: string[];
  forgetReceipt?: (receipt: string) => void;
}

/** Show the indexed document workspace, optional receipt/locator, and upload and storage controls for an authorized administrator. */
export function Documents({ documentId, locator, quote, canUpload, rememberReceipt, saved, forgetReceipt }: DocumentsProps) {
  const [stats, setStats] = useState<SearchStats>();
  const [statsError, setStatsError] = useState(false);
  const [refresh, setRefresh] = useState(0);
  const real = apiMode === "http";

  useEffect(() => {
    if (!real) return;
    const controller = new AbortController();
    void getSearchStats(controller.signal).then((value) => {
      if (!controller.signal.aborted) { setStats(value); setStatsError(false); }
    }).catch(() => {
      if (!controller.signal.aborted) { setStats(undefined); setStatsError(true); }
    });
    return () => controller.abort();
  }, [real, refresh]);

  /** Reopen the document workspace before selecting a different file. */
  function startUpload() {
    if (documentId) window.location.hash = "/documents";
  }

  /** Navigate to the newly accepted receipt and refresh status without treating it as indexed yet. */
  function openReceipt(id: string) {
    if (real) rememberReceipt(id);
    window.location.hash = readingHref(id);
    setRefresh((n) => n + 1);
  }

  const loadingState = t(statsError ? "docs.offline" : "docs.connecting");
  return (
    <section className="docs">
      <header className="docs__hero">
        <div>
          <h1>{t("docs.title")}</h1>
          <p className="docs__subtitle">{t(real ? "hybrid.inboxIntro" : "documents.mockModeResultsAreInventedKeptIn")}</p>
        </div>
        {real && <button type="button" className="btn btn--sm" onClick={() => setRefresh((n) => n + 1)}>{t("docs.refresh")}</button>}
      </header>
      {statsError && <div className="docs__alert docs__alert--error" role="alert">
        {t("documentsSearch.cannotCheckSearchAvailabilityRefreshToTry")}
      </div>}
      {!canUpload && <p className="notice">{t("documents.readOnlyAccessOpenAReceiptLink")}</p>}
      {documentId && (isReceiptId(documentId)
        ? <>
          <p><a href={receiptHref("review", documentId)}>{t(real ? "receiptReview.openReview" : "intake.reviewYourUploads")}</a></p>
          <DocumentReading key={documentId} id={documentId} locator={locator} quote={quote} canReindex={canUpload}
            onVerified={real ? rememberReceipt : undefined} />
        </>
        : <p className="docs__alert docs__alert--error" role="alert">{t("documents.invalidDocumentLink")}</p>)}
      {real && (documentId ? <a href="#/documents">{t("hybrid.allDocs")}</a> :
        <button className="btn btn--sm" onClick={() => document.getElementById("hybrid-inventory")?.focus()}>{t("hybrid.skipInventory")}</button>)}
      <div className={documentId ? "hybrid-docs-reading" : "hybrid-docs-inbox"}>
        {canUpload && <DocumentUploadPanel onSelect={startUpload} onAccepted={openReceipt}
          onQueued={(id) => { rememberReceipt(id); setRefresh((n) => n + 1); }} />}
        {real && !documentId && <div tabIndex={-1} id="hybrid-inventory"><DocumentInventory key={refresh} screen="documents"
          saved={saved && forgetReceipt ? { ids: saved, add: rememberReceipt, remove: forgetReceipt } : undefined} /></div>}
      </div>
      {real && <details className="panel hybrid-tools"><summary>{t("hybrid.searchTools")}</summary>
        <SemanticSearchPanel enabled={stats?.embeddingsConfigured === true} />
        {canUpload && <AuditSuggester enabled={real} />}
        {real && <section className="docs__metrics" aria-label={t("docs.indexingStatus")}>
          <div className="docs__metric">
            <span className="docs__metric-label">{t("docs.embeddings")}</span>
            <span className={`stamp ${stats?.embeddingsConfigured ? "docs__stamp--ok" : "docs__stamp--warn"}`}>
              {stats ? (stats.embeddingsConfigured ? stats.model : t("docs.off")) : loadingState}
            </span>
          </div>
          <div className="docs__metric">
            <span className="docs__metric-label">{t("docs.visionOcr")}</span>
            <span className={`stamp ${stats?.visionOcrConfigured ? "docs__stamp--ok" : "docs__stamp--muted"}`}>
              {typeof stats?.visionOcrConfigured === "boolean" ? (stats.visionOcrConfigured ? (stats.visionModel ?? t("docs.enabled")) : t("docs.off")) : "—"}
            </span>
          </div>
          <div className="docs__metric">
            <span className="docs__metric-label">{t("docs.indexedDocs")}</span>
            <span className="docs__metric-value">{stats ? `${stats.indexedDocuments} / ${stats.totalDocuments}` : "—"}</span>
            {stats && stats.totalDocuments > 0 && (
              <ProgressBar
                percent={(stats.indexedDocuments / stats.totalDocuments) * 100}
                tone={stats.indexedDocuments === stats.totalDocuments ? "ok" : "accent"}
                label={t("documentIndex.indexingProgress")}
              />
            )}
          </div>
          <div className="docs__metric">
            <span className="docs__metric-label">{t("docs.vectorChunks")}</span>
            <span className="docs__metric-value">{stats ? stats.totalChunks.toLocaleString(getLanguage()) : "—"}</span>
          </div>
        </section>}
        {canUpload && <StorageBucketPanel refreshKey={refresh} />}
      </details>}
    </section>
  );
}
