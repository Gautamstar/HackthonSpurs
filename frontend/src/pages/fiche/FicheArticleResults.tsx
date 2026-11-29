import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { getDirectoryPage, type DirectoryEntry, type DirectoryFilters } from "../../api/evidenceDirectory";
import type { ObservationPage } from "../../api/observations";
import { validCaseRow } from "../../api/proofCases";
import { CURSOR_HISTORY_LIMIT, DEFAULT_DIRECTORY_FILTERS, directoryHref, type DirectoryNavigation, type DirectoryView } from "../../data/directoryNavigation";
import { ficheHref } from "../../data/receiptRoutes";
import { usePrivateQuery } from "../../data/usePrivateQuery";
import { t } from "../../i18n/messages";
import { DirectoryControls } from "../directory/DirectoryControls";
import { FicheArticleRows } from "./FicheArticleRows";
import "./FicheArticleResults.css";

/** Surface the recognized invoice item on the untouched first page without changing its cursor or any explicit order. */
function invoiceFirst(entries: DirectoryEntry[], rowKey?: string) {
  const index = rowKey ? entries.findIndex(row => row.rowKey === rowKey && row.kind === "material") : -1;
  return index > 0 ? [entries[index], ...entries.slice(0, index), ...entries.slice(index + 1)] : entries;
}

/** Search and page a whole receipt through the published Results collection, without reading each row again. */
export function FicheArticleResults({ doc, canManage, navigation, refreshPublication, invoiceRowKey, children }: {
  doc: ObservationPage; canManage: boolean; navigation: DirectoryNavigation;
  refreshPublication: () => void; invoiceRowKey?: string; children?: ReactNode;
}) {
  const { documentId, projectionVersion } = doc;
  const key = ficheHref(documentId) + "|articles|" + projectionVersion;
  const [view, setView] = useState(() => navigation.read(key));
  const { filters, cursors, page, focusId } = view;
  const cursor = cursors[cursors.length - 1];
  const read = useCallback((signal: AbortSignal) => getDirectoryPage("results", filters, { documentId }, cursor, signal),
    [documentId, filters, cursor]);
  const { state, reload } = usePrivateQuery(read);
  const root = useRef<HTMLElement>(null);
  const title = useRef<HTMLHeadingElement>(null);
  const restored = useRef(false);
  const ready = state.kind === "ready" ? state.data : undefined;
  const changed = !!ready?.items.some(row => row.documentId !== documentId || row.projectionVersion !== projectionVersion ||
    !row.rowKey || !validCaseRow({ documentId, rowKey: row.rowKey, projectionVersion }));
  const defaultView = page === 1 && !cursor && !filters.q && !filters.kind && !filters.status &&
    filters.sort === DEFAULT_DIRECTORY_FILTERS.sort;
  const staleCursor = !!cursor && state.kind === "error" && state.code === "invalid_evidence_directory_request";

  /** Retain filters and the bounded cursor trail only in the current authorized workspace. */
  function change(next: DirectoryView) {
    navigation.save(key, next);
    setView(next);
    title.current?.focus();
  }

  /** A filter or sort change always restarts the server cursor chain. */
  function apply(next: DirectoryFilters) {
    change({ filters: next, cursors: [undefined], page: 1 });
  }

  useEffect(() => {
    if (!ready || changed || !focusId || restored.current) return;
    const action = [...(root.current?.querySelectorAll<HTMLAnchorElement>("[data-article-passport]") ?? [])]
      .find(anchor => anchor.dataset.articlePassport === focusId);
    (action ?? title.current)?.focus();
    navigation.save(key, { ...view, focusId: undefined });
    restored.current = true;
  }, [changed, focusId, key, navigation, ready, view]);

  return <section className="article-results" ref={root} aria-labelledby="article-results-title">
    <div className="article-results__heading">
      <div><h2 ref={title} id="article-results-title" tabIndex={-1}>{t("demoArticles.title")}</h2>
        <p>{t("demoArticles.intro")}</p></div>
      <a href={directoryHref("exceptions", { documentId })}>{t("demoArticles.exceptions")}</a>
    </div>
    <DirectoryControls collection="results" initial={filters} onApply={apply} />
    {state.kind === "loading" && <p role="status">{t("directory.loading")}</p>}
    {state.kind === "error" && <div className="directory__feedback">
      <p role="alert">{t(staleCursor ? "directory.stalePage" : "demoArticles.unavailable")}</p>
      <button className="btn" type="button" onClick={staleCursor ? () => apply(filters) : reload}>
        {t(staleCursor ? "directory.firstPage" : "directory.retry")}</button>
    </div>}
    {changed && <div className="directory__feedback">
      <p role="alert">{t("demoArticles.changed")}</p>
      <button className="btn" type="button" onClick={() => { apply(filters); reload(); refreshPublication(); }}>{t("directory.retry")}</button>
    </div>}
    {ready && !changed && <>
      {ready.items.length ? <>
        <p className="article-results__mobile-hint">{t("demoArticles.scroll")}</p>
        <FicheArticleRows entries={invoiceFirst(ready.items, defaultView ? invoiceRowKey : undefined)} canManage={canManage}
          onPassport={href => navigation.save(key, { ...view, focusId: href })} />
      </> : <p role="status">{t(page > 1 ? "directory.emptyPage" : filters.q || filters.kind || filters.status ?
        "directory.noMatches" : "demoArticles.empty")}</p>}
      {(page > 1 || ready.nextCursor) && <nav aria-label={t("directory.pages")} className="directory__pager">
        <button className="btn" type="button" disabled={cursors.length <= 1}
          onClick={() => change({ filters, cursors: cursors.slice(0, -1), page: page - 1 })}>{t("documentInventory.previous")}</button>
        <span>{t("directory.page", page)}</span>
        <button className="btn" type="button" disabled={!ready.nextCursor} onClick={() => {
          if (ready.nextCursor) change({ filters, cursors: [...cursors, ready.nextCursor].slice(-CURSOR_HISTORY_LIMIT), page: page + 1 });
        }}>{t("documentInventory.next")}</button>
        {page > 1 && cursors.length <= 1 && <button className="btn" type="button" onClick={() => apply(filters)}>{t("directory.firstPage")}</button>}
      </nav>}
    </>}
    {children && !changed && <details className="article-results__source" open={state.kind === "error" || undefined}>
      <summary>{t("demoArticles.physicalRows")}</summary>{children}</details>}
  </section>;
}
