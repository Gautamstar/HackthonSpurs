import { useNotice } from "../i18n/useNotice";
import { t as msg } from "../i18n/messages";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { apiMode } from "../api/client";
import { ApiError } from "../api/errors";
import { getSearchStats, semanticSearch } from "../api/search";
import type { SearchStats, SemanticSearchHit, SemanticSearchResponse } from "../api/types";
import { SearchExcerpt } from "./SearchExcerpt";
import "./DocumentsSearch.css";
import "./Documents.css";

const RECEIPT_PATTERN = /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i;

/** Map API search errors to fixed messages that do not display provider diagnostics.
 * @param error - Request failure to classify.
 */
function searchError(error: unknown) {
  if (error instanceof ApiError && error.problem.code === "embeddings_not_configured") return msg("documentsSearch.semanticSearchIsNotEnabled");
  if (error instanceof ApiError && error.problem.code === "invalid_search") return msg("documentsSearch.enterAValidSearchQuery");
  return msg("documentsSearch.searchIsTemporarilyUnavailableTryAgainIn");
}

/** Render one search hit and link back to its exact OCR page in the source receipt.
 * @param props - Component inputs.
 * @param props.query - Submitted query used for highlighting.
 * @param props.hit - Ranked excerpt with a page locator.
 */
function SearchHit({ hit, query }: { hit: SemanticSearchHit; query: string }) {
  const { page } = hit.pageLocator;
  return (
    <li className="ds__hit">
      <div className="ds__hit-head">
        <a href={`#/documents/${hit.documentId}/page/${page}`}>{msg("documentsSearch.openReadingPage")} {page}</a>
        <span>{msg("documentsSearch.similarity")} {Math.round(hit.score * 100)}%</span>
      </div>
      <small>{msg("documentsSearch.document")} {hit.documentId.slice(0, 8)} · {hit.model}</small>
      <SearchExcerpt text={hit.text} query={query} />
    </li>
  );
}

/** Show a read-only search workspace; uploads stay on the Documents form.
 * @param props - Component inputs.
 * @param props.embedded - Show the panel inside the document workspace.
 * @param props.documentId - Optional receipt scope supplied by the route.
 */
export function DocumentsSearch({ documentId, embedded = false }: { documentId: string; embedded?: boolean }) {
  const [stats, setStats] = useState<SearchStats>();
  const [statsError, setStatsError] = useState(false);
  const [revision, setRevision] = useState(0);
  const [topK, setTopK] = useState(8);
  const [query, setQuery] = useState("");
  const [response, setResponse] = useState<SemanticSearchResponse>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useNotice();
  const active = useRef<AbortController | null>(null);

  useEffect(() => {
    if (apiMode !== "http") return;
    const controller = new AbortController();
    const { signal } = controller;
    void getSearchStats(signal).then((value) => {
      if (!signal.aborted) { setStats(value); setStatsError(false); }
    }).catch(() => {
      if (!signal.aborted) { setStats(undefined); setStatsError(true); }
    });
    return () => controller.abort();
  }, [revision]);

  useEffect(() => () => active.current?.abort(), []);

  const validScope = !documentId || RECEIPT_PATTERN.test(documentId);
  /** Submit the bounded query and render results only while this search view is active.
   * @param event - Semantic search form submission.
   */
  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!validScope || !query.trim() || active.current || !stats?.embeddingsConfigured) return;
    const controller = new AbortController();
    active.current = controller;
    setBusy(true);
    setError(null);
    setResponse(undefined);
    try {
      const value = await semanticSearch(query.trim(), documentId, topK, controller.signal);
      if (!controller.signal.aborted) setResponse(value);
    } catch (reason) {
      if (!controller.signal.aborted) setError(() => searchError(reason));
    } finally {
      if (!controller.signal.aborted) setBusy(false);
      active.current = null;
    }
  }

  return (
    <section className="ds">
      <header className="ds__header">
        <div>
          {embedded ? <h2>{msg("documentsSearch.semanticSearch")}</h2> : <h1>{msg("documentsSearch.semanticSearch")}</h1>}
          <p>{msg("documentsSearch.searchIndexedOCRTextEachExcerptLinks")}</p>
        </div>
        {!embedded && <a href="#/documents">{msg("documentsSearch.goToDocuments")}</a>}
      </header>
      {apiMode !== "http" ? <p className="notice">{msg("documentsSearch.searchRequiresTheLocalAPIAndSPUR")}</p> :
        <div className="panel">
          {stats && <p>{stats.embeddingsConfigured
            ? msg("documentsSearch.1IndexedDocuments2Excerpts3", stats.indexedDocuments, stats.totalDocuments, stats.totalChunks, stats.model)
            : msg("documentsSearch.semanticSearchIsNotEnabled")}</p>}
          {!stats && !statsError && <p role="status">{msg("documentsSearch.checkingSearchAvailability")}</p>}
          {statsError && <p role="alert">{msg("documentsSearch.cannotCheckSearchAvailabilityRefreshToTry")}</p>}
          <button className="btn btn--sm" type="button" onClick={() => setRevision((n) => n + 1)}>{msg("documentsSearch.refreshIndexStats")}</button>
          {documentId && validScope && <p>{msg("documentsSearch.searchingOneReceipt")} <a href="#/search">{msg("documentsSearch.searchAllDocuments")}</a></p>}
          {!validScope && <p role="alert">{msg("documents.invalidDocumentLink")} <a href="#/search">{msg("documentsSearch.searchAllDocuments")}</a></p>}
          <form onSubmit={submit}>
            <label htmlFor="semantic-query">{msg("documentsSearch.searchQuery")}</label>
            <div className="ds__search-row">
              <input className="ds__input" type="search" id="semantic-query" value={query} maxLength={1000} required
                disabled={busy || !stats?.embeddingsConfigured || !validScope}
                onChange={(event) => setQuery(event.target.value)} />
              <select className="ds__select" aria-label={msg("documentsSearch.resultLimit")} value={topK} disabled={busy}
                onChange={(e) => setTopK(Number(e.target.value))}>
                {[5, 8, 15].map((value) => <option key={value} value={value}>{msg("documentsSearch.top")} {value}</option>)}
              </select>
              <button type="submit" className="btn btn--primary"
                disabled={busy || !query.trim() || !stats?.embeddingsConfigured || !validScope}>
                {busy ? msg("documentsSearch.searching") : msg("documentsSearch.search")}
              </button>
            </div>
          </form>
          <div className="ds__samples" aria-label={msg("documentsSearch.exampleQueries")}>
            {[msg("documentsSearch.cUSMACountryOfOriginCertificate"), msg("documentsSearch.materialGradeAndHeatNumber"), msg("documentsSearch.supplierInvoiceAndTariffSurcharge"), msg("documentsSearch.iSO9001CalibrationRecord")].map((sample) =>
              <button className="btn btn--sm" type="button" disabled={busy} key={sample} onClick={() => setQuery(sample)}>{sample}</button>)}
          </div>
          <p className="ds__hint">{msg("documentsSearch.submittingSendsTheQueryTextToSPUR")}</p>
          {error && <p role="alert">{error}</p>}
          {response && <div aria-live="polite">
            <h2>{msg("documentsSearch.searchResults")}</h2>
            {response.results.length === 0
              ? <p>{msg("documentsSearch.noSearchableExcerptsForThisScope")}</p>
              : <ol className="ds__results">{response.results.map((hit) => <SearchHit key={hit.chunkId} hit={hit} query={response.query} />)}</ol>}
          </div>}
        </div>}
    </section>
  );
}
