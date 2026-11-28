import { decimal } from "../i18n/number";
import { useNotice } from "../i18n/useNotice";
import { t as msg } from "../i18n/messages";
import { useCallback, useEffect, useState } from "react";
import { describeProblem } from "../api/client";
import { ApiError } from "../api/errors";
import { getDocumentDetail, reindexDocument } from "../api/search";
import { documentOriginalUrl } from "../api/storage";
import type { DocumentDetailView } from "../api/types";
import { SearchExcerpt } from "./SearchExcerpt";

/** Format a stored original size in bytes for the inspector. */
function formatBytes(bytes: number): string {
  if (bytes < 1024) return msg("documentInspector.b", bytes);
  if (bytes < 1024 * 1024) return msg("documentInspector.kB", decimal(bytes / 1024, 1));
  return msg("documentInspector.mB", decimal(bytes / (1024 * 1024), 1));
}

/** Inspect receipt id; canReindex controls administration, onClose hides the panel and onReindexed refreshes status. */
export function DocumentInspector({
  id,
  canReindex,
  onClose,
  onReindexed,
}: {
  id: string;
  canReindex: boolean;
  onClose: () => void;
  onReindexed: () => void;
}) {
  const [detail, setDetail] = useState<DocumentDetailView | null>(null);
  const [loading, setLoading] = useState(true);
  const [reindexing, setReindexing] = useState(false);
  const [error, setError] = useNotice();
  const [notice, setNotice] = useNotice();

  const load = useCallback(async (signal: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const current = await getDocumentDetail(id, signal);
      if (!signal.aborted) setDetail(current);
    } catch (err) {
      if (signal.aborted) return;
      setDetail(null);
      setError(() => err instanceof ApiError ? describeProblem(err.problem.code) : msg("documentInspector.couldNotLoadDocumentChunks"));
    } finally {
      if (!signal.aborted) setLoading(false);
    }
  }, [id, setError]);

  useEffect(() => {
    setNotice(null);
    const controller = new AbortController();
    void load(controller.signal);
    return () => controller.abort();
  }, [load, setNotice]);

  /** Request fresh vectors from the stored reading without reading the original again. */
  async function handleReindex() {
    setReindexing(true);
    setError(null);
    setNotice(null);
    try {
      await reindexDocument(id);
      setDetail(null);
      setNotice(() => msg("documentInspector.reIndexQueuedFromTheExistingOCR"));
      onReindexed();
    } catch (err) {
      setError(() => err instanceof ApiError ? describeProblem(err.problem.code) : msg("documentInspector.reIndexingFailed"));
    } finally {
      setReindexing(false);
    }
  }

  return (
    <section className="panel docs__inspector" aria-label={msg("documentInspector.documentInspector")}>
      <div className="panel__head">
        <div>
          <h2>{detail?.sourceName ?? msg("documentInspector.document", id.slice(0, 8))}</h2>
          <p className="muted small mono" style={{ margin: "2px 0 0" }}>
            {id}
            {detail ? msg("documentInspector.12ChunkS", detail.mediaType, formatBytes(detail.byteCount), detail.chunks.length) : ""}
          </p>
        </div>
        <div className="docs__inspector-actions">
          {detail && <a
            className="btn btn--sm"
            href={documentOriginalUrl(id, true)}
            target="_blank"
            rel="noreferrer"
            style={{ display: "inline-flex", alignItems: "center", textDecoration: "none" }}
          >
            {msg("documentInspector.openOriginal")}
          </a>}
          {canReindex && <button type="button" className="btn btn--sm" disabled={reindexing || loading || !detail} onClick={() => void handleReindex()}>
            {reindexing ? msg("documentInspector.reIndexing") : msg("documentInspector.reIndex")}
          </button>}
          <button type="button" className="btn btn--sm btn--ghost" onClick={onClose}>
            {msg("documentInspector.close")}
          </button>
        </div>
      </div>

      {notice && <div className="docs__alert docs__alert--ok">{notice}</div>}
      {error && <div className="docs__alert docs__alert--error" role="alert">{error}</div>}

      {loading ? (
        <p className="muted small" style={{ margin: "14px 0 0" }}>{msg("documentInspector.loadingExtractedChunks")}</p>
      ) : detail && detail.chunks.length === 0 ? (
        <p className="docs__empty" style={{ marginTop: 14 }}>
          {msg("documentInspector.noChunksIndexedForThisDocumentYet")}
        </p>
      ) : detail ? (
        <div className="docs__chunks">
          {detail.chunks.map((chunk) => (
            <article key={chunk.chunkId} className="docs__chunk">
              <div className="docs__hit-head">
                <span className="chip docs__chip--loc">{chunk.locator}</span>
                <span className="muted small mono">{msg("documentInspector.chunk")}{chunk.chunkIndex + 1} · {chunk.model}</span>
              </div>
              <SearchExcerpt text={chunk.text} />
            </article>
          ))}
        </div>
      ) : null}
    </section>
  );
}
