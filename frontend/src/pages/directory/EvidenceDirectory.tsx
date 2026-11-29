import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { describeProblem } from "../../api/client";
import { getDirectoryPage, type DirectoryCollection, type DirectoryEntry, type DirectoryFilters,
  type DirectoryScope } from "../../api/evidenceDirectory";
import { readInvoiceArticles } from "../../data/invoiceArticles";
import { catalogHref, CURSOR_HISTORY_LIMIT, directoryHref, type DirectoryNavigation, type DirectoryView } from "../../data/directoryNavigation";
import { ficheHref } from "../../data/receiptRoutes";
import { usePrivateQuery } from "../../data/usePrivateQuery";
import { t } from "../../i18n/messages";
import { DirectoryControls } from "./DirectoryControls";
import type { LocalSavedChecks } from "../../data/useReceiptLinks";
import { DirectoryTable } from "./DirectoryTable";
import "./Directory.css";

/** Render one authorized collection with an optional physical scope and a returnable in-tab list view. */
export function EvidenceDirectory({ collection, scope, navigation, action, beforeFilters, catalog, savedChecks }: {
  catalog?: "articles" | "revisions";
  collection: DirectoryCollection; scope?: DirectoryScope; navigation: DirectoryNavigation; action?: ReactNode; beforeFilters?: ReactNode; savedChecks?: LocalSavedChecks;
}) {
  const articles = catalog === "articles";
  const href = catalog ? catalogHref(!articles, scope) : directoryHref(collection, scope);
  const [view, setView] = useState(() => navigation.read(href));
  const { filters, cursors, page, focusId } = view;
  const cursor = cursors[cursors.length - 1];
  const documentId = scope?.documentId;
  const scopeKey = scope?.scopeKey;
  const read = useCallback((signal: AbortSignal) => {
    const current = documentId ? { documentId, scopeKey } : undefined;
    return articles ? readInvoiceArticles(filters, current, cursor, signal) : getDirectoryPage(collection, filters, current, cursor, signal);
  }, [articles, collection, filters, documentId, scopeKey, cursor]);
  const { state, reload } = usePrivateQuery(read);
  const area = useRef<HTMLElement>(null);
  const title = useRef<HTMLHeadingElement>(null);
  const recovery = useRef<HTMLButtonElement>(null);
  const ready = state.kind === "ready" ? state.data : undefined;
  const invalidPage = !!cursor && state.kind === "error" && state.code === "invalid_evidence_directory_request";

  /** Save only the active view coordinates, never private response data. */
  function change(next: DirectoryView) {
    navigation.save(href, next);
    setView(next);
  }

  /** Start a new server query with no cursor from the previous search or sort. */
  function apply(next: DirectoryFilters) {
    change({ filters: next, cursors: [undefined], page: 1 });
    title.current?.focus();
  }

  /** Remember which exact row and table the user intentionally opened. */
  function open(entry: DirectoryEntry) {
    navigation.link(entry.documentId, { collection, href });
    navigation.save(href, { ...view, focusId: entry.id });
  }

  /** Return to page one using the same query, e.g. after a stale cursor. */
  function resetPage() {
    change({ filters, cursors: [undefined], page: 1 });
    title.current?.focus();
  }

  /** Follow the server cursor and keep only a bounded backward trail. */
  function advance(next: string) {
    change({ filters, cursors: [...cursors, next].slice(-CURSOR_HISTORY_LIMIT), page: page + 1 });
    title.current?.focus();
  }

  /** Load the preceding visited cursor for this same query. */
  function previous() {
    change({ filters, cursors: cursors.slice(0, -1), page: page - 1 });
    title.current?.focus();
  }

  useEffect(() => {
    if (!focusId) return;
    if (invalidPage) { recovery.current?.focus(); return; }
    if (!ready) return;
    const anchor = Array.from(area.current?.querySelectorAll<HTMLAnchorElement>("[data-directory-focus]") ?? [])
      .find(link => link.dataset.directoryFocus === focusId);
    (anchor ?? title.current)?.focus();
    navigation.save(href, { ...view, focusId: undefined });
  }, [focusId, href, invalidPage, navigation, ready, view]);

  return <section className="directory" ref={area}>
    <header className="directory__heading">
      <div><h1 ref={title} tabIndex={-1}>{t(catalog ? "demoUx.products" : `directory.${collection}`)}</h1>
        <p>{t(articles ? "catalog.invoiceIntro" : `directory.intro.${collection}`)}</p></div>
      {action}
      {scope && <p className="directory__scope">
        <a href={ficheHref(scope.documentId)}>{t("directory.thisDocument")}</a>
        {" · "}{t(scope.scopeKey ? "directory.filteredScope" : "directory.filteredDocument")}
        {" · "}<a href={catalog ? catalogHref(!articles) : directoryHref(collection)}>{t("directory.clearScope")}</a>
      </p>}
    </header>
    {catalog && <nav className="pr__pages" aria-label={t("demoUx.products")}>
      <a href={catalogHref(false, scope)} aria-current={articles ? "page" : undefined}>{t("catalog.articles")}</a>
      <a href={catalogHref(true, scope)} aria-current={!articles ? "page" : undefined}>{t("catalog.revisions")}</a>
    </nav>}
    {beforeFilters}
    <DirectoryControls collection={collection} initial={filters} onApply={apply} />
    {state.kind === "loading" && <p role="status">{t("directory.loading")}</p>}
    {state.kind === "error" && <div className="directory__feedback">
      <p role="alert">{invalidPage ? t("directory.stalePage") : describeProblem(state.code)}</p>
      {invalidPage ? <button className="btn" ref={recovery} type="button" onClick={resetPage}>{t("directory.firstPage")}</button> :
        <button className="btn" type="button" onClick={reload}>{t("directory.retry")}</button>}
    </div>}
    {ready && <>
      {ready.items.length > 0 && <p className="directory__scroll-hint">{t("demoArticles.scroll")}</p>}
      {ready.items.length > 0 ? <DirectoryTable collection={articles ? "materials" : collection} invoiceArticles={articles} items={ready.items} onOpen={open} savedChecks={savedChecks} /> :
        <p className="directory__feedback" role="status">{articles && ready.nextCursor ? t("catalog.continue") : page > 1 ? t("directory.emptyPage") :
          t(filters.q || filters.kind || filters.status || scope ? "directory.noMatches" : articles ? "catalog.empty" : `directory.empty.${collection}`)}</p>}
      {(page > 1 || ready.nextCursor) && <nav className="directory__pager" aria-label={t("directory.pages")}>
        <button className="btn" type="button" disabled={cursors.length <= 1} onClick={previous}>{t("documentInventory.previous")}</button>
        <span>{t("directory.page", page)}</span>
        <button className="btn" type="button" disabled={!ready.nextCursor}
          onClick={() => { if (ready.nextCursor) advance(ready.nextCursor); }}>{t("documentInventory.next")}</button>
        {page > 1 && cursors.length <= 1 && <button className="btn" type="button" onClick={resetPage}>{t("directory.firstPage")}</button>}
      </nav>}
    </>}
  </section>;
}
