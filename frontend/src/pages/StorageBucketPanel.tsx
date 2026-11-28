import { useCallback, useEffect, useState } from "react";
import { ApiError } from "../api/errors";
import {
  bucketObjectUrl,
  createSignedObjectUrl,
  deleteBucketObject,
  listBucketObjects,
  type BucketListResponse,
} from "../api/storage";
import { FileIcon } from "../components/icons";
import { useLang } from "../i18n";

function formatSize(bytes?: number | null): string {
  if (bytes == null) return "—";
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export function StorageBucketPanel({ refreshKey }: { refreshKey: number }) {
  const { lang } = useLang();
  const [data, setData] = useState<BucketListResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [copiedName, setCopiedName] = useState<string | null>(null);
  const [busyName, setBusyName] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setData(await listBucketObjects());
    } catch (err) {
      setError(err instanceof ApiError ? err.problem.title : "Could not load S3 storage bucket.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { void load(); }, [load, refreshKey]);

  async function handleSign(name: string) {
    setBusyName(name);
    setError(null);
    try {
      const { signedUrl } = await createSignedObjectUrl(name, 600);
      await navigator.clipboard.writeText(signedUrl);
      setCopiedName(name);
      setTimeout(() => setCopiedName((prev) => (prev === name ? null : prev)), 2000);
    } catch (err) {
      setError(err instanceof ApiError ? err.problem.title : "Could not create signed URL.");
    } finally {
      setBusyName(null);
    }
  }

  async function handleDelete(name: string) {
    setBusyName(name);
    setError(null);
    try {
      await deleteBucketObject(name);
      await load();
    } catch (err) {
      setError(err instanceof ApiError ? err.problem.title : "Could not delete object.");
    } finally {
      setBusyName(null);
    }
  }

  if (data && !data.configured) return null;

  return (
    <section className="panel" aria-label="Object storage bucket">
      <div className="panel__head">
        <div>
          <h2>{lang === "fr" ? "Compartiment de stockage objet (S3)" : "Object Storage Bucket (S3)"}</h2>
          <p className="muted small mono" style={{ margin: "2px 0 0" }}>
            {data ? `bucket: ${data.bucket} · ${data.objects.length} object(s)` : "Connecting…"}
          </p>
        </div>
        <button type="button" className="btn btn--sm" disabled={loading} onClick={() => void load()}>
          {loading ? (lang === "fr" ? "Chargement…" : "Loading…") : (lang === "fr" ? "Actualiser" : "Refresh")}
        </button>
      </div>

      {error && <div className="docs__alert docs__alert--error" role="alert">{error}</div>}

      {data && data.objects.length === 0 ? (
        <p className="docs__empty" style={{ marginTop: 12 }}>
          {lang === "fr"
            ? "Aucun fichier dans le compartiment. Téléversez un document ci-dessus pour le refléter automatiquement."
            : "No files in this bucket yet. Upload a document above to mirror it into S3 object storage."}
        </p>
      ) : data ? (
        <div className="docs__bucket-wrap">
          <table className="docs__bucket-table">
            <thead>
              <tr>
                <th>{lang === "fr" ? "Objet" : "Object"}</th>
                <th>{lang === "fr" ? "Type" : "Type"}</th>
                <th className="num">{lang === "fr" ? "Taille" : "Size"}</th>
                <th className="num">{lang === "fr" ? "Actions" : "Actions"}</th>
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
                      <a
                        className="btn btn--sm"
                        href={bucketObjectUrl(obj.name, true)}
                        target="_blank"
                        rel="noreferrer"
                      >
                        {lang === "fr" ? "Télécharger" : "Download"}
                      </a>
                      <button
                        type="button"
                        className="btn btn--sm"
                        disabled={busyName === obj.name}
                        onClick={() => void handleSign(obj.name)}
                      >
                        {copiedName === obj.name
                          ? (lang === "fr" ? "Lien copié" : "Signed URL copied")
                          : (lang === "fr" ? "Lien signé" : "Signed URL")}
                      </button>
                      <button
                        type="button"
                        className="btn btn--sm btn--ghost"
                        disabled={busyName === obj.name}
                        onClick={() => void handleDelete(obj.name)}
                      >
                        {lang === "fr" ? "Supprimer" : "Delete"}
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
