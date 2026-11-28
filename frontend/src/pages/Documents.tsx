import { useCallback, useEffect, useRef, useState, type DragEvent, type FormEvent } from "react";
import { ApiError } from "../api/errors";
import { getSearchStats, uploadAndIndexDocument } from "../api/search";
import { ACCEPT_ATTRIBUTE, type SearchStats } from "../api/types";
import { FileIcon } from "../components/icons";
import { useLang } from "../i18n";
import { DocumentInspector } from "./DocumentInspector";
import { DocumentReading } from "./DocumentReading";
import { SemanticSearchPanel } from "./SemanticSearchPanel";
import { StorageBucketPanel } from "./StorageBucketPanel";
import "../styles/ui.css";
import "./Documents.css";

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/** Upload, inspect, and semantically search workspace documents. */
export function Documents({ documentId, page, canUpload }: { documentId: string; page?: number; canUpload: boolean }) {
  const { t } = useLang();
  const [stats, setStats] = useState<SearchStats | null>(null);
  const [statsError, setStatsError] = useState<string | null>(null);
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [dragActive, setDragActive] = useState(false);
  const [uploading, setUploading] = useState(false);
  const [uploadNotice, setUploadNotice] = useState<string | null>(null);
  const [uploadError, setUploadError] = useState<string | null>(null);
  const [bucketRefresh, setBucketRefresh] = useState(0);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const inspectorRef = useRef<HTMLDivElement>(null);

  function openDocument(id: string) {
    const targetHash = "#/documents/" + encodeURIComponent(id);
    if (window.location.hash !== targetHash) window.location.hash = "/documents/" + encodeURIComponent(id);
    requestAnimationFrame(() => inspectorRef.current?.scrollIntoView({ behavior: "smooth", block: "start" }));
  }

  const loadStats = useCallback(async () => {
    setStatsError(null);
    try {
      setStats(await getSearchStats());
    } catch (err) {
      setStatsError(err instanceof ApiError ? err.problem.title : "Could not reach the backend API.");
    }
  }, []);

  useEffect(() => { void loadStats(); }, [loadStats]);

  function pickFile(file: File | null) {
    setSelectedFile(file);
    setUploadError(null);
    setUploadNotice(null);
  }

  function onDrop(e: DragEvent<HTMLLabelElement>) {
    e.preventDefault();
    setDragActive(false);
    const file = e.dataTransfer.files?.[0] ?? null;
    if (file) pickFile(file);
  }

  async function onUploadSubmit(e: FormEvent) {
    e.preventDefault();
    if (!canUpload || !selectedFile || uploading) return;
    setUploading(true);
    setUploadError(null);
    setUploadNotice(null);
    try {
      const { receipt, ocrRequested } = await uploadAndIndexDocument(selectedFile);
      setUploadNotice(
        ocrRequested
          ? `Uploaded ${selectedFile.name} (${receipt.id.slice(0, 8)}…) and queued for SPUR OCR & indexing.`
          : `Uploaded ${selectedFile.name} (${receipt.id.slice(0, 8)}…) to document storage.`,
      );
      setSelectedFile(null);
      if (fileInputRef.current) fileInputRef.current.value = "";
      window.location.hash = "/documents/" + encodeURIComponent(receipt.id);
      setBucketRefresh((n) => n + 1);
      await loadStats();
    } catch (err) {
      setUploadError(err instanceof ApiError ? err.problem.title : "Upload or indexing failed.");
    } finally {
      setUploading(false);
    }
  }

  const validDocId = /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(documentId);

  return (
    <div className="docs">
      <header className="docs__hero">
        <div>
          <h1>{t("docs.title")}</h1>
          <p className="docs__subtitle">{t("docs.subtitle")}</p>
        </div>
        <button type="button" className="btn btn--sm" onClick={() => void loadStats()}>{t("docs.refresh")}</button>
      </header>

      <section className="docs__metrics" aria-label="Indexing status">
        <div className="docs__metric">
          <span className="docs__metric-label">{t("docs.embeddings")}</span>
          <span className={`stamp ${stats?.embeddingsConfigured ? "docs__stamp--ok" : "docs__stamp--warn"}`}>
            {stats ? (stats.embeddingsConfigured ? stats.model : "SPUR_API_KEY unset") : statsError ? "Offline" : "Connecting…"}
          </span>
        </div>
        <div className="docs__metric">
          <span className="docs__metric-label">{t("docs.visionOcr")}</span>
          <span className={`stamp ${stats?.visionOcrConfigured ? "docs__stamp--ok" : "docs__stamp--muted"}`}>
            {stats ? (stats.visionOcrConfigured ? (stats.visionModel ?? "Enabled") : "Off") : "—"}
          </span>
        </div>
        <div className="docs__metric">
          <span className="docs__metric-label">{t("docs.indexedDocs")}</span>
          <span className="docs__metric-value">{stats ? `${stats.indexedDocuments} / ${stats.totalDocuments}` : "—"}</span>
        </div>
        <div className="docs__metric">
          <span className="docs__metric-label">{t("docs.vectorChunks")}</span>
          <span className="docs__metric-value">{stats ? stats.totalChunks.toLocaleString() : "—"}</span>
        </div>
      </section>

      {statsError && <div className="docs__alert docs__alert--error" role="alert">{statsError}</div>}

      <div className="docs__workspace">
        <SemanticSearchPanel onSelectDocument={openDocument} />

        {canUpload && (
          <section className="panel" aria-label={t("docs.uploadTitle")}>
            <div className="panel__head">
              <h2>{t("docs.uploadTitle")}</h2>
              <span className="muted small">{t("docs.uploadLimit")}</span>
            </div>
            <form onSubmit={(e) => void onUploadSubmit(e)}>
              <label
                htmlFor="document-file"
                className={`docs__dropzone ${dragActive ? "docs__dropzone--active" : ""}`}
                onDragOver={(e) => { e.preventDefault(); setDragActive(true); }}
                onDragLeave={() => setDragActive(false)}
                onDrop={onDrop}
              >
                <FileIcon size={24} className="docs__dropzone-icon" />
                <span className="docs__dropzone-title">{t("docs.dropTitle")}</span>
                <span className="docs__dropzone-hint">{t("docs.dropHint")}</span>
                <input
                  ref={fileInputRef}
                  id="document-file"
                  type="file"
                  className="visually-hidden"
                  accept={ACCEPT_ATTRIBUTE}
                  disabled={uploading}
                  onChange={(e) => pickFile(e.target.files?.[0] ?? null)}
                />
              </label>
              {selectedFile && (
                <div className="docs__selected">
                  <span className="docs__selected-name" title={selectedFile.name}>{selectedFile.name}</span>
                  <span className="muted small mono">{formatBytes(selectedFile.size)}</span>
                </div>
              )}
              <div className="docs__upload-actions">
                <button type="submit" className="btn btn--primary" disabled={!selectedFile || uploading}>
                  {uploading ? t("docs.uploading") : t("docs.uploadBtn")}
                </button>
                {selectedFile && !uploading && (
                  <button type="button" className="btn btn--sm" onClick={() => pickFile(null)}>{t("docs.clear")}</button>
                )}
              </div>
              {uploadNotice && <div className="docs__alert docs__alert--ok">{uploadNotice}</div>}
              {uploadError && <div className="docs__alert docs__alert--error" role="alert">{uploadError}</div>}
            </form>
          </section>
        )}
      </div>

      {documentId && (
        <div ref={inspectorRef}>
          {validDocId ? (
            page ? (
              <DocumentReading key={documentId} id={documentId} page={page} canReindex={canUpload} />
            ) : (
              <DocumentInspector
                key={documentId}
                id={documentId}
                canReindex={canUpload}
                onClose={() => { window.location.hash = "/documents"; }}
                onReindexed={() => void loadStats()}
              />
            )
          ) : (
            <div className="docs__alert docs__alert--error" role="alert">Invalid document link.</div>
          )}
        </div>
      )}

      <StorageBucketPanel refreshKey={bucketRefresh} />
    </div>
  );
}
