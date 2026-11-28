import { useState, type FormEvent } from "react";
import { describeProblem } from "../api/client";
import { ApiError } from "../api/errors";
import { suggestHsCodes } from "../api/search";
import type { HsCodeSuggestion, HsCodeSuggestionResponse } from "../api/types";
import type { ConfirmedHsCode } from "../data/hsStore";
import { useLang } from "../i18n";
import { useNotice } from "../i18n/useNotice";
import { FileIcon } from "./icons";
import "./HsCodeSuggester.css";

interface HsCodeSuggesterProps {
  defaultProductId: string;
  defaultProductName: string;
  enabled: boolean;
  confirmedItems: ConfirmedHsCode[];
  onConfirm: (productId: string, suggestion: HsCodeSuggestion) => void;
  onRemove: (key: string) => void;
}

/** Suggest HS codes for the initial productId and name; expose confirmation and removal only through private callbacks. */
export function HsCodeSuggester({
  defaultProductId,
  defaultProductName,
  enabled,
  confirmedItems,
  onConfirm,
  onRemove,
}: HsCodeSuggesterProps) {
  const { lang, t } = useLang();
  const [productId, setProductId] = useState(defaultProductId);
  const [notes, setNotes] = useState(defaultProductName);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useNotice();
  const [unavailable, setUnavailable] = useState(false);
  const [result, setResult] = useState<HsCodeSuggestionResponse | null>(null);

  const confirmedKeys = new Set(confirmedItems.map((i) => i.key));

  /** Request advice only on explicit submission; report unavailable providers without synthesizing a result. */
  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    if (!enabled || unavailable || !productId.trim() || loading) return;
    setLoading(true);
    setError(null);
    try {
      setResult(await suggestHsCodes(productId.trim(), notes.trim(), undefined, lang));
    } catch (err) {
      setResult(null);
      if (err instanceof ApiError && [404, 405, 501].includes(err.problem.status)) {
        setUnavailable(true);
      } else {
        setError(() => err instanceof ApiError && err.problem.code !== "unknown_error"
          ? describeProblem(err.problem.code) : t("hs.failure"));
      }
    } finally {
      setLoading(false);
    }
  }

  return (
    <section className="panel panel--flush hs" aria-labelledby="hs-title">
      <div className="hs__head">
        <div>
          <p className="hs__eyebrow">{t("hs.eyebrow")}</p>
          <h2 id="hs-title">{t("hs.title")}</h2>
        </div>
        <span className="muted small">{t("hs.rule")}</span>
      </div>

      <div className="hs__body">
        {(!enabled || unavailable) && <p role="status">{t("hs.unavailable")}</p>}
        <form className="hs__form" onSubmit={(e) => void onSubmit(e)}>
          <input
            type="text"
            className="hs__input"
            value={productId}
            onChange={(e) => setProductId(e.target.value)}
            placeholder={t("hs.productPlaceholder")}
            maxLength={100}
            aria-label={t("hs.productId")}
          />
          <input
            type="text"
            className="hs__input hs__input--wide"
            value={notes}
            onChange={(e) => setNotes(e.target.value)}
            placeholder={t("hs.notesPlaceholder")}
            maxLength={1000}
            aria-label={t("hs.description")}
          />
          <button type="submit" className="btn btn--sm btn--primary" disabled={!enabled || unavailable || loading || !productId.trim()}>
            {loading ? t("hs.analyzing") : t("hs.btn")}
          </button>
        </form>

        {error && <div className="hs__conflicts" role="alert">{error}</div>}

        {result && (
          <>
            <div className="hs__meta">
              <span>{t("hs.analyzedChunks", result.retrievedChunks)}</span>
              <span className="mono">{t("hs.model", result.model)}</span>
            </div>

            {result.conflicts.length > 0 && (
              <div className="hs__conflicts" role="alert">
                <strong>{t("hs.conflicts")}</strong>
                <ul>
                  {result.conflicts.map((c, i) => <li key={i}>{c}</li>)}
                </ul>
              </div>
            )}

            {result.suggestions.length === 0 ? (
              <p className="muted small" style={{ margin: 0 }}>
                {t("hs.noCandidates")}
              </p>
            ) : (
              <div className="hs__list">
                {result.suggestions.map((s) => {
                  const key = `hs:${result.productId}:${s.code}`;
                  const isConfirmed = confirmedKeys.has(key);
                  return (
                    <article key={s.code} className="hs__card">
                      <div className="hs__card-top">
                        <div className="hs__code-row">
                          <span className="hs__code">{s.code}</span>
                          <span className="hs__desc">{s.description}</span>
                        </div>
                        <span className="chip docs__chip--loc">
                          {s.relation} · {Math.round(s.confidence * 100)}%
                        </span>
                      </div>

                      <p className="hs__reason">{s.reasoning}</p>

                      {s.sources.length > 0 && (
                        <div className="hs__sources">
                          {s.sources.map((src) => (
                            <a
                              key={src.chunkId}
                              className="hs__source-chip"
                              href={`#/documents/${encodeURIComponent(src.documentId)}`}
                            >
                              <FileIcon size={12} />
                              <span>{src.sourceName} · {src.locator}</span>
                            </a>
                          ))}
                        </div>
                      )}

                      <div className="hs__card-foot">
                        <span className={`stamp ${isConfirmed ? "pp__status--verified" : "pp__status--pending"}`}>
                          {isConfirmed ? t("hs.verified") : t("hs.unverified")}
                        </span>
                        <button
                          type="button"
                          className={`btn btn--sm ${isConfirmed ? "btn--ok" : "btn--primary"}`}
                          onClick={() => (isConfirmed ? onRemove(key) : onConfirm(result.productId, s))}
                        >
                          {isConfirmed ? t("hs.confirmed") : t("hs.confirmBtn")}
                        </button>
                      </div>
                    </article>
                  );
                })}
              </div>
            )}
          </>
        )}
      </div>
    </section>
  );
}
