import { useEffect, useRef } from "react";
import type { ObservationPage, RowSelection } from "../api/observations";
import { observationsUrl } from "../api/observations";
import { ficheHref } from "../data/receiptRoutes";
import { t } from "../i18n/messages";
import { FicheHeader } from "./fiche/FicheHeader";
import { FicheFields, SourceLink, Reasons } from "./fiche/FicheEvidence";
import { FicheRelations } from "./fiche/FicheRelations";
import { ReadProblem } from "./fiche/ReadProblem";
import { term } from "./fiche/labels";
import { usePrivateRead } from "./fiche/usePrivateRead";
import { SaveWork, SelectedWorkIssue } from "./work/SaveWork";
import { requestedWorkIssue } from "./work/workTargets";
import "../styles/fiche.css";

interface FicheProps { documentId: string; rowKey?: string; projectionVersion?: number; canManage?: boolean }

/** Poll only nonterminal publications so admission leads to a business result without manual reselection. */
function isPending(page: ObservationPage) {
  return ["awaiting_reading", "awaiting_projection", "queued", "processing"].includes(page.status);
}

/** A cursor is not an authority; pass a bounded token to the server for receipt and generation validation. */
function cursorValue(value: unknown): string | undefined {
  return typeof value === "string" && /^[A-Za-z0-9_-]{32}$/.test(value) ? value : undefined;
}

/** Address a document's physical row page without saving private labels, user input or drafts. */
function pageHref(id: string, cursor?: string) {
  return ficheHref(id) + (cursor ? "?after=" + encodeURIComponent(cursor) : "");
}

/** Present published results before approval, or inspect one exact row and its two distinct relationship windows. */
export function DocumentFiche({ documentId, rowKey, projectionVersion, canManage = false }: FicheProps) {
  const query = new URLSearchParams(window.location.hash.split("?")[1]);
  const issue = requestedWorkIssue(query);
  const cursor = cursorValue(query.get("after"));
  const base = pageHref(documentId, cursor);
  const request = usePrivateRead<ObservationPage>(observationsUrl(documentId, projectionVersion, rowKey, cursor), isPending);
  const doc = request.data;
  const title = useRef<HTMLHeadingElement>(null);
  useEffect(() => { if (rowKey && doc) title.current?.focus(); }, [rowKey, doc]);
  if (request.error) return <section className="panel fiche"><ReadProblem code={request.error} retry={request.retry} />
    {(rowKey || cursor) && <a href={ficheHref(documentId)}>{t("fiche.openCurrent")}</a>}</section>;
  if (!doc) return <p role="status">{t("fiche.loading")}</p>;
  const selected = rowKey ? doc.items.find(row => row.rowKey === rowKey) : undefined;
  const selection: RowSelection | undefined = selected && { documentId, rowKey: selected.rowKey, projectionVersion: doc.projectionVersion };
  const workIssue = issue && selected?.issues.includes(issue) ? issue : undefined;
  const previous = history.state?.fichePage?.doc === documentId ? cursorValue(history.state.fichePage.previous) : undefined;
  return <article className="panel fiche">
    {selection && selected ? <>
      <a href={base}>{t("fiche.doc")}</a>
      <p className="fiche-eyebrow">{t("fiche.selected")} · {term(selected.kind)}</p>
      <h1 ref={title} tabIndex={-1}>{selected.label || term(selected.kind)}</h1>
      <p>{t("fiche.version", selection.projectionVersion)} · <SourceLink selection={selection} locator={selected.locator} workIssue={workIssue} /></p>
      {issue !== undefined && <SelectedWorkIssue code={issue} issues={selected.issues} />}
      {selected.issues.length > 0 && <aside><h2>{t("fiche.issues")}</h2><Reasons codes={selected.issues} /></aside>}
      {canManage && selected.kind !== "header" && <SaveWork selection={selection} issues={selected.issues} initialIssue={workIssue} />}
      <FicheFields selection={selection} fields={selected.fields} workIssue={workIssue} />
      <FicheRelations selection={selection} />
    </> : <>
      <FicheHeader key={documentId + doc.status} doc={doc} pending={isPending(doc)} />
      {doc.items.length > 0 ? <section><h2>{t("fiche.rows")}</h2>
        <ul className="fiche-rows">{doc.items.map(row => <li key={row.rowKey}>
          <a href={ficheHref(documentId, row.rowKey, doc.projectionVersion) + (cursor ? "&after=" + cursor : "")}>
            {row.label || term(row.kind)}</a>
          <span>{term(row.kind)} · <SourceLink selection={{ documentId, rowKey: row.rowKey,
            projectionVersion: doc.projectionVersion }} locator={row.locator} /></span>
          <Reasons codes={row.issues} />
        </li>)}</ul></section> : !isPending(doc) && <p>{t("fiche.empty")}</p>}
      {(cursor || doc.nextCursor) && <nav className="fiche-actions" aria-label={t("fiche.rows")}>
        {cursor && <a href={pageHref(documentId, previous)} onClick={event => {
          if (history.state?.fichePage?.doc === documentId && !event.ctrlKey && !event.metaKey) {
            event.preventDefault(); history.back();
          }
        }}>{t("fiche.previous")}</a>}
        {doc.nextCursor && <a href={pageHref(documentId, doc.nextCursor)} onClick={event => {
          if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
          event.preventDefault();
          history.pushState({ fichePage: { doc: documentId, previous: cursor } }, "", pageHref(documentId, doc.nextCursor!));
          window.dispatchEvent(new HashChangeEvent("hashchange"));
        }}>{t("fiche.next")}</a>}</nav>}
    </>}
  </article>;
}
