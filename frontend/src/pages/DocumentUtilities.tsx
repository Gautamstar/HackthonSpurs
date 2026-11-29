import { useCallback, useState } from "react";
import { AuditSuggester } from "../components/AuditSuggester";
import { getSearchStats } from "../api/search";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { getLanguage } from "../i18n/locale";
import { t } from "../i18n/messages";
import { SemanticSearchPanel } from "./SemanticSearchPanel";
import { StorageBucketPanel } from "./StorageBucketPanel";

/** Load the existing diagnostics when requested, separately from the business tables. */
function UtilityPanels({ canManage }: { canManage: boolean }) {
  const read = useCallback((signal: AbortSignal) => getSearchStats(signal), []);
  const { state, reload } = usePrivateQuery(read);
  const stats = state.kind === "ready" ? state.data : undefined;
  const loading = t(state.kind === "error" ? "docs.offline" : "docs.connecting");
  return <>
    {state.kind === "error" && <div className="docs__alert docs__alert--error" role="alert">
      {t("documentsSearch.cannotCheckSearchAvailabilityRefreshToTry")}
      <button type="button" className="btn btn--sm" onClick={reload}>{t("directory.retry")}</button>
    </div>}
    <SemanticSearchPanel enabled={stats?.embeddingsConfigured === true} />
    {canManage && <AuditSuggester enabled={stats?.embeddingsConfigured === true} />}
    <section className="docs__metrics" aria-label={t("docs.indexingStatus")}>
      <div className="docs__metric">
        <span className="docs__metric-label">{t("docs.embeddings")}</span>
        <span className={`stamp ${stats?.embeddingsConfigured ? "docs__stamp--ok" : "docs__stamp--warn"}`}>
          {stats ? (stats.embeddingsConfigured ? stats.model : t("docs.off")) : loading}
        </span>
      </div>
      <div className="docs__metric">
        <span className="docs__metric-label">{t("docs.visionOcr")}</span>
        <span className={`stamp ${stats?.visionOcrConfigured ? "docs__stamp--ok" : "docs__stamp--muted"}`}>
          {stats ? (stats.visionOcrConfigured ? stats.visionModel ?? t("docs.enabled") : t("docs.off")) : loading}
        </span>
      </div>
      <div className="docs__metric">
        <span className="docs__metric-label">{t("docs.indexedDocs")}</span>
        <span className="docs__metric-value">{stats ? `${stats.indexedDocuments} / ${stats.totalDocuments}` : "—"}</span>
      </div>
      <div className="docs__metric">
        <span className="docs__metric-label">{t("docs.vectorChunks")}</span>
        <span className="docs__metric-value">{stats ? stats.totalChunks.toLocaleString(getLanguage()) : "—"}</span>
      </div>
    </section>
    {canManage && <StorageBucketPanel refreshKey={0} />}
  </>;
}

/** Keep separate OCR search and storage tools available without loading them on directory entry. */
export function DocumentUtilities({ canManage }: { canManage: boolean }) {
  const [opened, setOpened] = useState(false);
  return <details className="panel hybrid-tools" onToggle={(event) => setOpened(event.currentTarget.open)}>
    <summary>{t("hybrid.searchTools")}</summary>
    {opened && <UtilityPanels canManage={canManage} />}
  </details>;
}
