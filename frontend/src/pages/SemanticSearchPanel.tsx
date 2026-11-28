import { useEffect, useRef, useState, type FormEvent } from "react";
import { describeProblem } from "../api/client";
import { ApiError } from "../api/errors";
import { semanticSearch } from "../api/search";
import type { SemanticSearchHit } from "../api/types";
import { FileIcon, SearchIcon } from "../components/icons";
import { readingHref } from "../data/receiptRoutes";
import { t } from "../i18n/messages";
import { useNotice } from "../i18n/useNotice";
import { SearchExcerpt } from "./SearchExcerpt";

const SAMPLE_QUERIES = [
  "documentsSearch.cUSMACountryOfOriginCertificate", "documentsSearch.materialGradeAndHeatNumber",
  "documentsSearch.supplierInvoiceAndTariffSurcharge", "documentsSearch.iSO9001CalibrationRecord",
] as const;

/** Search excerpts from the Documents layout only when the compatible index is enabled. */
export function SemanticSearchPanel({ enabled }: { enabled: boolean }) {
  const [query, setQuery] = useState("");
  const [topK, setTopK] = useState(8);
  const [searching, setSearching] = useState(false);
  const [error, setError] = useNotice();
  const [hits, setHits] = useState<SemanticSearchHit[] | null>(null);
  const [lastQuery, setLastQuery] = useState("");
  const [activeModel, setActiveModel] = useState<string | null>(null);

  const active = useRef<AbortController | null>(null);
  useEffect(() => () => active.current?.abort(), []);

  /** Submit the user-entered query; discard any response after navigation. */
  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    const trimmed = query.trim();
    if (!enabled || !trimmed || active.current) return;
    const controller = new AbortController();
    const { signal } = controller;
    active.current = controller;
    setHits(null);
    setSearching(true);
    setError(null);
    try {
      const res = await semanticSearch(trimmed, "", topK, signal);
      if (signal.aborted) return;
      setHits(res.results);
      setLastQuery(res.query);
      setActiveModel(res.model);
    } catch (reason) {
      if (!signal.aborted) setError(() => reason instanceof ApiError
        ? describeProblem(reason.problem.code) : t("documentsSearch.searchIsTemporarilyUnavailableTryAgainIn"));
    } finally {
      if (!signal.aborted) setSearching(false);
      active.current = null;
    }
  }


  return (
    <section className="panel" aria-label={t("search.title")}>
      <div className="panel__head">
        <h2>{t("search.title")}</h2>
        {activeModel && <span className="muted small mono">{activeModel}</span>}
      </div>

      <form className="docs__search-form" onSubmit={onSubmit}>
        <div className="docs__search-wrap">
          <SearchIcon size={16} className="docs__search-icon" />
          <input
            type="search"
            className="docs__search-input"
            value={query}
            maxLength={1000}
            disabled={!enabled || searching}
            onChange={(e) => setQuery(e.target.value)}
            placeholder={t("search.placeholder")}
            aria-label={t("search.title")}
          />
        </div>
        <select
          className="docs__select"
          value={topK}
          onChange={(e) => setTopK(Number(e.target.value))}
          aria-label={t("documentsSearch.resultLimit")}
          disabled={searching}
        >
          <option value={5}>{t("documentsSearch.top")} 5</option>
          <option value={8}>{t("documentsSearch.top")} 8</option>
          <option value={15}>{t("documentsSearch.top")} 15</option>
        </select>
        <button type="submit" className="btn btn--primary" disabled={!enabled || searching || !query.trim()}>
          {searching ? t("search.searching") : t("search.btn")}
        </button>
      </form>

      <div className="docs__samples">
        <span className="muted small">{t("search.try")}</span>
        {SAMPLE_QUERIES.map((key) => (
          <button
            key={key}
            type="button"
            className="docs__pill"
            disabled={!enabled || searching}
            onClick={() => setQuery(t(key))}
          >
            {t(key)}
          </button>
        ))}
      </div>

      <p className="muted small">{t(enabled ? "documentsSearch.submittingSendsTheQueryTextToSPUR" : "documentsSearch.semanticSearchIsNotEnabled")}</p>
      {error && <div className="docs__alert docs__alert--error" role="alert">{error}</div>}

      <div className="docs__results">
        {hits === null ? (
          <p className="docs__empty">{t("search.empty")}</p>
        ) : hits.length === 0 ? (
          <p className="docs__empty">{t("search.noHits")}</p>
        ) : (
          <>
            <div className="docs__results-meta">
              <span className="muted small">
                {t(hits.length === 1 ? "search.oneResultFor" : "search.resultsFor", hits.length)}{" "}
                <strong className="strong">“{lastQuery}”</strong>
              </span>
            </div>
            {hits.map((hit, idx) => {
              const pct = Math.round(hit.score * 100);
              const tier = pct >= 70 ? "high" : pct >= 50 ? "mid" : "low";
              return (
                <article key={hit.chunkId} className="docs__hit">
                  <div className="docs__hit-head">
                    <div className="docs__hit-meta">
                      <span className="docs__rank">#{idx + 1}</span>
                      <FileIcon size={15} className="docs__hit-icon" />
                      <span className="docs__hit-title">
                        {hit.sourceName ?? t("documentInspector.document", hit.documentId.slice(0, 8))}
                      </span>
                      <span className="chip docs__chip--loc">{hit.locator}</span>
                    </div>
                    <div className="docs__score">
                      <span className="docs__score-bar" aria-hidden="true">
                        <span
                          className={`docs__score-fill docs__score-fill--${tier}`}
                          style={{ width: `${Math.max(8, pct)}%` }}
                        />
                      </span>
                      <span className={`chip docs__chip--score docs__chip--${tier}`}>
                        {pct}{t("search.match")}
                      </span>
                    </div>
                  </div>
                  <SearchExcerpt text={hit.text} query={lastQuery} />
                  <div className="docs__hit-foot">
                    <span className="mono">{hit.documentId.slice(0, 8)}… · {t("documentInspector.chunk")}{hit.chunkIndex + 1}</span>
                    <a className="docs__link-btn" href={readingHref(hit.documentId, hit.pageLocator)}>
                      {t("search.viewDoc")}
                    </a>
                  </div>
                </article>
              );
            })}
          </>
        )}
      </div>
    </section>
  );
}
