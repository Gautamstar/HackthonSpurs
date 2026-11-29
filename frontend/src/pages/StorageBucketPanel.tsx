import { useCallback, useEffect, useState } from "react";
import { ApiError } from "../api/errors";
import { getKnownBackendMessage } from "../api/backendMessages.generated";
import {
  bucketObjectUrl,
  createSignedObjectUrl,
  deleteBucketObject,
  listBucketObjects,
  type BucketListResponse,
} from "../api/storage";
import { FileIcon } from "../components/icons";
import { getLanguage } from "../i18n/locale";
import { t, type MessageKey } from "../i18n/messages";
import { decimal } from "../i18n/number";
import { useNotice } from "../i18n/useNotice";

/** Format the legacy object size if the storage response includes it. */
function formatSize(bytes?: number | null): string {
  if (bytes == null) return "—";
  if (bytes < 1024) return t("documentInspector.b", bytes);
  if (bytes < 1024 * 1024) return t("documentInspector.kB", decimal(bytes / 1024, 1));
  return t("documentInspector.mB", decimal(bytes / (1024 * 1024), 1));
}

/** Translate safe server codes or the action-specific fallback without exposing provider diagnostics. */
function storageError(reason: unknown, fallback: MessageKey) {
  return (reason instanceof ApiError && getKnownBackendMessage(reason.problem.code, getLanguage())) || t(fallback);
}

/** Display the separate legacy bucket for administrators; reload when refreshKey advances. */
export function StorageBucketPanel({ refreshKey }: { refreshKey: number }) {
  const [data, setData] = useState<BucketListResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useNotice();
  const [copiedName, setCopiedName] = useState<string | null>(null);
  const [busyName, setBusyName] = useState<string | null>(null);

  const load = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const result = await listBucketObjects(signal);
      if (!signal?.aborted) setData(result);
    } catch (reason) {
      if (signal?.aborted) return;
      if (reason instanceof ApiError && [403, 404].includes(reason.problem.status)) {
        setData({ configured: false, bucket: "", objects: [] });
      } else {
        setError(() => storageError(reason, "storage.listError"));
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [setError]);

  useEffect(() => {
    const controller = new AbortController();
    void load(controller.signal);
    return () => controller.abort();
  }, [load, refreshKey]);

  /** Copy a temporary link for the exact object name only after both request and clipboard succeed. */
  async function handleSign(name: string) {
    setBusyName(name);
    setError(null);
    try {
      const { signedUrl } = await createSignedObjectUrl(name, 600);
      await navigator.clipboard.writeText(signedUrl);
      setCopiedName(name);
      setTimeout(() => setCopiedName((prev) => (prev === name ? null : prev)), 2000);
    } catch (err) {
      setError(() => storageError(err, "storage.signError"));
    } finally {
      setBusyName(null);
    }
  }

  /** Delete the named legacy object and refresh the list after confirmed success. */
  async function handleDelete(name: string) {
    setBusyName(name);
    setError(null);
    try {
      await deleteBucketObject(name);
      await load();
    } catch (err) {
      setError(() => storageError(err, "storage.deleteError"));
    } finally {
      setBusyName(null);
    }
  }

  if (data && !data.configured) return null;

  return (
    <section className="panel" aria-label={t("storage.title")}>
      <div className="panel__head">
        <div>
          <h2>{t("storage.title")}</h2>
          <p className="muted small mono" style={{ margin: "2px 0 0" }}>
            {data ? t("storage.summary", data.bucket, data.objects.length) : t("docs.connecting")}
          </p>
        </div>
        <button type="button" className="btn btn--sm" disabled={loading} onClick={() => void load()}>
          {loading ? t("storage.loading") : t("storage.refresh")}
        </button>
      </div>

      {error && <div className="docs__alert docs__alert--error" role="alert">{error}</div>}

      {data && data.objects.length === 0 ? (
        <p className="docs__empty" style={{ marginTop: 12 }}>{t("storage.empty")}</p>
      ) : data ? (
        <div className="docs__bucket-wrap">
          <table className="docs__bucket-table">
            <thead>
              <tr>
                <th>{t("storage.obj")}</th>
                <th>{t("storage.type")}</th>
                <th className="num">{t("storage.size")}</th>
                <th className="num">{t("storage.actions")}</th>
              </tr>
            </thead>
            <tbody>
              {data.objects.map((obj) => (
                <tr key={obj.name}>
                  <td className="mono small">
                    <span className="docs__bucket-name">
                      <FileIcon size={14} />
                      <span>{obj.name}</span>
                    </span>
                  </td>
                  <td className="muted small">{obj.mimeType ?? "—"}</td>
                  <td className="num small mono">{formatSize(obj.size)}</td>
                  <td className="num">
                    <div className="docs__bucket-actions">
                      <a className="btn btn--sm" href={bucketObjectUrl(obj.name, true)} target="_blank" rel="noreferrer">
                        {t("storage.download")}
                      </a>
                      <button
                        type="button"
                        className="btn btn--sm"
                        disabled={busyName !== null}
                        onClick={() => void handleSign(obj.name)}
                      >
                        {copiedName === obj.name ? t("storage.copied") : t("storage.sign")}
                      </button>
                      <button
                        type="button"
                        className="btn btn--sm btn--ghost"
                        disabled={busyName !== null}
                        onClick={() => void handleDelete(obj.name)}
                      >
                        {t("storage.del")}
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </section>
  );
}
