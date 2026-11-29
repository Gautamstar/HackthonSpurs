import { useState, type FormEvent } from "react";
import { describeProblem } from "../api/client";
import { ApiError } from "../api/errors";
import { suggestAuditFindings } from "../api/search";
import type { AuditSuggestionResponse } from "../api/types";
import { citedReadingHref, isReceiptId, parseReadingLocator } from "../data/receiptRoutes";
import { useLang } from "../i18n";
import { useNotice } from "../i18n/useNotice";
import { FileIcon } from "./icons";
import "./HsCodeSuggester.css";

/** Link a finding source to its receipt, carrying the cited words so the reading highlights them. */
function auditSourceHref(documentId: string, locator: string, quote: string): string {
  const page = locator.match(/^page (\d+)$/)?.[1];
  return citedReadingHref(documentId, page ? parseReadingLocator("page", page, "") : undefined, quote);
}

/** Audit one claim against indexed evidence; findings stay advisory until a person checks the sources. */
export function AuditSuggester({ enabled, defaultClaim }: { enabled: boolean; defaultClaim?: string }) {
  const { lang, t } = useLang();
  const [claim, setClaim] = useState(defaultClaim ?? "");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useNotice();
  const [unavailable, setUnavailable] = useState(false);
  const [result, setResult] = useState<AuditSuggestionResponse | null>(null);

  /** Run the audit only on explicit submission; an unconfigured workspace reports unavailable, never a fake result. */
  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    if (!enabled || unavailable || !claim.trim() || loading) return;
    setLoading(true);
    setError(null);
    try {
      setResult(await suggestAuditFindings(claim.trim(), lang));
    } catch (err) {
      setResult(null);
      if (err instanceof ApiError && err.problem.code === "audit_chat_not_configured") {
        setUnavailable(true);
      } else {
        setError(() => err instanceof ApiError && err.problem.code !== "unknown_error"
          ? describeProblem(err.problem.code) : t("audit.failure"));
      }
    } finally {
      setLoading(false);
    }
  }

  return (
    <section className="panel panel--flush hs" aria-labelledby="audit-title">
      <div className="hs__head">
        <div>
          <p className="hs__eyebrow">{t("audit.rule")}</p>
          <h2 id="audit-title">{t("audit.title")}</h2>
        </div>
      </div>
      <div className="hs__body">
        {(!enabled || unavailable) && <p role="status">{t("audit.unavailable")}</p>}
        <p className="muted small" id="audit-transfer-notice">{t("audit.externalNotice")}</p>
        <form aria-describedby="audit-transfer-notice" className="hs__form" onSubmit={(e) => void onSubmit(e)}>
          <input
            type="text"
            className="hs__input hs__input--wide"
            value={claim}
            onChange={(e) => setClaim(e.target.value)}
            placeholder={t("audit.claimPlaceholder")}
            maxLength={1000}
            aria-label={t("audit.claim")}
          />
          <button type="submit" className="btn btn--sm btn--primary" aria-describedby="audit-transfer-notice" disabled={!enabled || unavailable || loading || !claim.trim()}>
            {loading ? t("audit.analyzing") : t("audit.btn")}
          </button>
        </form>
        {error && <div className="hs__conflicts" role="alert">{error}</div>}
        {result && (
          <>
            <div className="hs__meta">
              <span>{t("audit.analyzedChunks", result.retrievedChunks)}</span>
              <span className="mono">{t("audit.model", result.model)}</span>
              {result.usedFallback && <span>{t("audit.usedFallback")}</span>}
            </div>
            {result.findings.length === 0 ? (
              <p className="muted small" style={{ margin: 0 }}>{t("audit.noFindings")}</p>
            ) : (
              <div className="hs__list">
                {result.findings.map((f, i) => (
                  <article key={i} className="hs__card">
                    <div className="hs__card-top">
                      <span className="hs__code">{t(`audit.kind.${f.kind}`)}</span>
                      <span className="chip docs__chip--loc">{Math.round(f.confidence * 100)}%</span>
                    </div>
                    <p className="hs__reason"><strong>{t("audit.evidence")}:</strong> {f.evidence}</p>
                    {f.reasoning && <p className="hs__reason">{t("audit.reason")}: {f.reasoning}</p>}
                    {f.sources.length > 0 && (
                      <div className="hs__sources">
                        {f.sources.filter(src => isReceiptId(src.documentId)).map((src) => (
                          <a key={src.chunkId} className="hs__source-chip"
                            href={auditSourceHref(src.documentId, src.locator, f.evidence)}>
                            <FileIcon size={12} />
                            <span>{src.sourceName} · {src.locator}</span>
                          </a>
                        ))}
                      </div>
                    )}
                    <span className="stamp pp__status--pending">{t("audit.advisory")}</span>
                  </article>
                ))}
              </div>
            )}
          </>
        )}
      </div>
    </section>
  );
}
