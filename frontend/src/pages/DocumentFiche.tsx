import { changeFichePage, ficheCursor, pageHref, visitedPages } from "../data/fichePaging";
import { followFicheLink } from "../data/ficheNavigation";
import { useFicheFocus } from "./fiche/useFicheFocus";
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

/** Present published results before approval, or inspect one exact row and its two distinct relationship windows. */
export function DocumentFiche({ documentId, rowKey, projectionVersion, canManage = false }: FicheProps) {
  const query = new URLSearchParams(window.location.hash.split("?")[1]);
  const issue = requestedWorkIssue(query);
  const cursor = ficheCursor(query.get("after"));
  const base = pageHref(documentId, cursor);
  const request = usePrivateRead<ObservationPage>(observationsUrl(documentId, projectionVersion, rowKey, cursor), isPending);
  const doc = request.data;
  const { panel, heading } = useFicheFocus(window.location.hash, !!doc, rowKey);
  if (request.error) return <section className="panel fiche"><ReadProblem code={request.error} retry={request.retry} />
    {(rowKey || cursor) && <a href={ficheHref(documentId)}>{t("fiche.openCurrent")}</a>}</section>;
  if (!doc) return <p role="status">{t("fiche.loading")}</p>;
  const selected = rowKey ? doc.items.find(row => row.rowKey === rowKey) : undefined;
  const selection: RowSelection | undefined = selected && { documentId, rowKey: selected.rowKey, projectionVersion: doc.projectionVersion };
  const workIssue = issue && selected?.issues.includes(issue) ? issue : undefined;
  const prior = visitedPages(documentId, cursor);
  const previous = prior[prior.length - 1] ?? null;
  return <article ref={panel} onClick={followFicheLink} className="panel fiche">
    {selection && selected ? <>
      <a href={base} data-fiche-return>{t("fiche.doc")}</a>
      <p className="fiche-eyebrow">{t("fiche.selected")} · {term(selected.kind)}</p>
      <h1 ref={heading} tabIndex={-1}>{selected.label || term(selected.kind)}</h1>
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
        {cursor && <a href={pageHref(documentId, previous)} onClick={event =>
          changeFichePage(event, documentId, previous, prior.slice(0, -1))}>{t(prior.length ? "fiche.previous" : "fiche.first")}</a>}
        {doc.nextCursor && <a href={pageHref(documentId, doc.nextCursor)} onClick={event =>
          changeFichePage(event, documentId, doc.nextCursor!, [...prior, cursor ?? null])}>{t("fiche.next")}</a>}</nav>}
    </>}
  </article>;
}
