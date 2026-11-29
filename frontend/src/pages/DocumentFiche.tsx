import { directoryHref, type DirectoryNavigation } from "../data/directoryNavigation";
import { changeFichePage, ficheCursor, pageHref, visitedPages } from "../data/fichePaging";
import { followFicheLink } from "../data/ficheNavigation";
import { useFicheInvoice } from "./fiche/useFicheInvoice";
import { useFicheFocus } from "./fiche/useFicheFocus";
import type { ObservationPage, RowSelection } from "../api/observations";
import { observationsUrl } from "../api/observations";
import { proofHref, requestedCaseSource, sameCaseRow, validCaseRow } from "../api/proofCases";
import { ficheHref } from "../data/receiptRoutes";
import { matchesTrackerObservation, withTrackerOrigin, type TrackerOrigin } from "../data/trackerNavigation";
import { t } from "../i18n/messages";
import { FicheArticleResults } from "./fiche/FicheArticleResults";
import { ArticlePassport, FicheArticleRows } from "./fiche/FicheArticleRows";
import { articlePassportHref } from "./fiche/articlePassport";
import { FicheHeader } from "./fiche/FicheHeader";
import { FicheFields, SourceLink, Reasons } from "./fiche/FicheEvidence";
import { FicheRelations } from "./fiche/FicheRelations";
import { ReadProblem } from "./fiche/ReadProblem";
import { term } from "./fiche/labels";
import { usePrivateRead } from "./fiche/usePrivateRead";
import { ProofCasePanel } from "./proofcase/ProofCasePanel";
import { SaveWork, SelectedWorkIssue } from "./work/SaveWork";
import { requestedWorkIssue } from "./work/workTargets";
import "../styles/fiche.css";

interface FicheProps { documentId: string; rowKey?: string; projectionVersion?: number; canManage?: boolean; tracker?: TrackerOrigin; navigation: DirectoryNavigation }

/** Poll only nonterminal publications so admission leads to a business result without manual reselection. */
function isPending(page: ObservationPage) {
  return ["awaiting_reading", "awaiting_projection", "queued", "processing"].includes(page.status);
}

/** Present published results before approval, or inspect one exact row and its two distinct relationship windows. */
export function DocumentFiche({ documentId, rowKey, projectionVersion, canManage = false, tracker, navigation }: FicheProps) {
  const query = new URLSearchParams(window.location.hash.split("?")[1]);
  const issue = requestedWorkIssue(query);
  const cursor = ficheCursor(query.get("after"));
  const base = pageHref(documentId, cursor);
  const cases = query.getAll("case");
  const source = cases.length ? requestedCaseSource(query) : undefined;
  const target = rowKey && projectionVersion ? { documentId, rowKey, projectionVersion } : undefined;
  const from = query.getAll("from");
  const validFrom = !from.length || from.length === 1 && from[0] === "declaration" && !!source;
  const valid = !cases.length || validFrom && cases.length === 1 && cases[0] === "proof" && source !== false && !!target && validCaseRow(target);
  const request = usePrivateRead<ObservationPage>(valid ?
    observationsUrl(documentId, projectionVersion, rowKey, cursor, tracker?.focus.pin.sourceFingerprint) : null,
  tracker ? undefined : isPending);
  const doc = request.data;
  const { invoice, printedBom, loading: checkingInvoice } = useFicheInvoice(!rowKey && !cursor && doc?.documentId === documentId ? doc : undefined);
  const { panel, heading } = useFicheFocus(window.location.hash, !!doc, rowKey);
  if (!valid) return <article className="panel fiche"><h1>{t("proof.title")}</h1>
    <p role="alert">{t("proof.invalid")}</p><a href={base}>{t("fiche.openCurrent")}</a></article>;
  if (request.error) return <section className="panel fiche"><ReadProblem code={request.error} retry={request.retry} />
    {!tracker && (rowKey || cursor) && <a href={ficheHref(documentId)}>{t("fiche.openCurrent")}</a>}</section>;
  if (!doc) return <p role="status">{t("fiche.loading")}</p>;
  const selected = rowKey ? doc.items.find(row => row.rowKey === rowKey) : undefined;
  const selection: RowSelection | undefined = selected && { documentId: doc.documentId, rowKey: selected.rowKey, projectionVersion: doc.projectionVersion };
  if (tracker && !matchesTrackerObservation(doc, tracker.focus.pin))
    return <article className="panel fiche"><h1>{t("tracker.materialUnavailable")}</h1>
      <p role="alert">{t("tracker.materialUnavailableHelp")}</p></article>;
  const workIssue = issue && selected?.issues.includes(issue) ? issue : undefined;
  const origin = query.get("from") === "declaration" && source ? source : selection;
  const returnIssue = origin === source ? issue : workIssue;
  const backHref = origin && withTrackerOrigin(ficheHref(origin.documentId, origin.rowKey, origin.projectionVersion) +
    (cursor ? "&after=" + cursor : "") + (returnIssue ? "&issue=" + encodeURIComponent(returnIssue) : ""), tracker);
  if (cases.length) return selection && target && sameCaseRow(selection, target) && selected?.kind === "material" ?
    <ProofCasePanel target={target} source={source || undefined} canManage={canManage} backHref={backHref!} tracker={tracker} /> :
    <article className="panel fiche"><h1>{t("proof.title")}</h1><p role="alert">{t("proof.invalid")}</p>
      <a href={base}>{t("fiche.openCurrent")}</a></article>;
  const prior = visitedPages(documentId, cursor);
  const previous = prior[prior.length - 1] ?? null;
  const physical = <>
    {doc.items.length > 0 ? <section><h2>{t("fiche.rows")}</h2>
      <ul className="fiche-rows">{doc.items.map(row => <li key={row.rowKey}>
        <a href={ficheHref(documentId, row.rowKey, doc.projectionVersion) + (cursor ? "&after=" + cursor : "")}>
          {row.label || term(row.kind)}</a>
        <span>{term(row.kind)} · <SourceLink selection={{ documentId, rowKey: row.rowKey,
          projectionVersion: doc.projectionVersion }} locator={row.locator} fields={row.fields} /></span>
        <Reasons codes={row.issues} unavailableValue={row.unavailableValue} />
      </li>)}</ul></section> : !isPending(doc) && <p>{t("fiche.empty")}</p>}
    {(cursor || doc.nextCursor) && <nav className="fiche-actions" aria-label={t("fiche.rows")}>
      {cursor && <a href={pageHref(documentId, previous)} onClick={event =>
        changeFichePage(event, documentId, previous, prior.slice(0, -1))}>{t(prior.length ? "fiche.previous" : "fiche.first")}</a>}
      {doc.nextCursor && <a href={pageHref(documentId, doc.nextCursor)} onClick={event =>
        changeFichePage(event, documentId, doc.nextCursor!, [...prior, cursor ?? null])}>{t("fiche.next")}</a>}</nav>}
  </>;
  return <article ref={panel} onClick={followFicheLink} className="panel fiche">
    {selection && selected ? <>
      <a href={base} data-fiche-return>{t("fiche.doc")}</a>
      <p className="fiche-eyebrow">{t("fiche.selected")} · {term(selected.kind)}</p>
      <h1 ref={heading} tabIndex={-1}>{selected.label || term(selected.kind)}</h1>
      <p>{t("fiche.version", selection.projectionVersion)} · <SourceLink selection={selection} locator={selected.locator} fields={selected.fields} workIssue={workIssue} tracker={tracker} /></p>
      {issue !== undefined && <SelectedWorkIssue code={issue} issues={selected.issues} />}
      {selected.kind === "material" && validCaseRow(selection) && <a href={withTrackerOrigin(proofHref(selection) + (cursor ? "&after=" + cursor : "") + (workIssue ? "&issue=" + workIssue : ""), tracker)}>
        {t("proof.open")}</a>}
      {(selected.issues.length > 0 || selected.unavailableValue) && <aside><h2>{t("fiche.issues")}</h2>
        <Reasons codes={selected.issues} unavailableValue={selected.unavailableValue} /></aside>}
      {canManage && selected.kind !== "header" && <SaveWork selection={selection} issues={selected.issues} initialIssue={workIssue} />}
      <div><ArticlePassport href={articlePassportHref(selection, selected)} canManage={canManage} /></div>
      <FicheFields selection={selection} fields={selected.fields} workIssue={workIssue} tracker={tracker} />
      <FicheRelations selection={selection} workIssue={workIssue} tracker={tracker} />
    </> : <>
      <FicheHeader key={documentId + doc.status} doc={doc} pending={isPending(doc)} invoice={invoice} canManage={canManage} />
      {checkingInvoice ? <p role="status">{t("fiche.loading")}</p> : invoice ?
        <section className="article-results" aria-labelledby="invoice-articles">
          <div className="article-results__heading"><h2 id="invoice-articles">{t("demoArticles.title")}</h2>
            <a href={directoryHref("exceptions", { documentId })}>{t("demoArticles.exceptions")}</a></div>
          <FicheArticleRows entries={[invoice.item]} canManage={canManage} />
        </section> : !cursor && !isPending(doc) && doc.rowCount > 0 && (doc.status === "available" || doc.status === "partial") ?
          <FicheArticleResults key={doc.documentId + ":" + doc.projectionVersion + ":" + printedBom} doc={doc} printedBom={printedBom} navigation={navigation} canManage={canManage}
            refreshPublication={request.retry}>{physical}</FicheArticleResults> : <>
            {!isPending(doc) && <p><a href={directoryHref("exceptions", { documentId })}>{t("demoArticles.exceptions")}</a></p>}
            {physical}
          </>}
    </>}
  </article>;
}
