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

  const copy = {
    en: {
      title: "Object Storage Bucket (S3)",
      loading: "Loading…",
      refresh: "Refresh",
      empty: "No files in this bucket yet. Upload a document above to mirror it into S3 object storage.",
      obj: "Object",
      type: "Type",
      size: "Size",
      actions: "Actions",
      download: "Download",
      copied: "Signed URL copied",
      sign: "Signed URL",
      del: "Delete",
    },
    fr: {
      title: "Compartiment de stockage objet (S3)",
      loading: "Chargement…",
      refresh: "Actualiser",
      empty: "Aucun fichier dans le compartiment. Téléversez un document ci-dessus pour le refléter automatiquement.",
      obj: "Objet",
      type: "Type",
      size: "Taille",
      actions: "Actions",
      download: "Télécharger",
      copied: "Lien copié",
      sign: "Lien signé",
      del: "Supprimer",
    },
    es: {
      title: "Almacenamiento de objetos (S3)",
      loading: "Cargando…",
      refresh: "Actualizar",
      empty: "Aún no hay archivos en este bucket. Sube un documento arriba para replicarlo en S3.",
      obj: "Objeto",
      type: "Tipo",
      size: "Tamaño",
      actions: "Acciones",
      download: "Descargar",
      copied: "Enlace copiado",
      sign: "URL firmada",
      del: "Eliminar",
    },
  }[lang];

  return (
    <section className="panel" aria-label="Object storage bucket">
      <div className="panel__head">
        <div>
          <h2>{copy.title}</h2>
          <p className="muted small mono" style={{ margin: "2px 0 0" }}>
            {data ? `bucket: ${data.bucket} · ${data.objects.length} object(s)` : "Connecting…"}
          </p>
        </div>
        <button type="button" className="btn btn--sm" disabled={loading} onClick={() => void load()}>
          {loading ? copy.loading : copy.refresh}
        </button>
      </div>

      {error && <div className="docs__alert docs__alert--error" role="alert">{error}</div>}

      {data && data.objects.length === 0 ? (
        <p className="docs__empty" style={{ marginTop: 12 }}>{copy.empty}</p>
      ) : data ? (
        <div className="docs__bucket-wrap">
          <table className="docs__bucket-table">
            <thead>
              <tr>
                <th>{copy.obj}</th>
                <th>{copy.type}</th>
                <th className="num">{copy.size}</th>
                <th className="num">{copy.actions}</th>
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
                        {copy.download}
                      </a>
                      <button
                        type="button"
                        className="btn btn--sm"
                        disabled={busyName === obj.name}
                        onClick={() => void handleSign(obj.name)}
                      >
                        {copiedName === obj.name ? copy.copied : copy.sign}
                      </button>
                      <button
                        type="button"
                        className="btn btn--sm btn--ghost"
                        disabled={busyName === obj.name}
                        onClick={() => void handleDelete(obj.name)}
                      >
                        {copy.del}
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
