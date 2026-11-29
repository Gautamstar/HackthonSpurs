import { OriginalPreview } from "./OriginalPreview";
import { describeProblem } from "../../api/client";
import type { ObservationPage } from "../../api/observations";
import { documentOriginalUrl } from "../../api/storage";
import type { TrackerScope } from "../../api/productTracker";
import { readingNotes } from "../../data/readingNotes";
import { readingHref } from "../../data/receiptRoutes";
import { getLanguage } from "../../i18n/locale";
import { t } from "../../i18n/messages";
import { ScopeLink } from "./FicheRelations";
import { Reasons, SourceLink } from "./FicheEvidence";
import { formatLabel, term } from "./labels";
import { usePrivateRead } from "./usePrivateRead";
import type { FicheInvoice } from "./useFicheInvoice";
import { ReadProblem } from "./ReadProblem";

interface Identity { label: string | null; kind: string; documentId: string }

/** Render actual receipt-local revisions; never quietly choose one of two ambiguous scopes. */
function FicheScopes({ doc }: { doc: ObservationPage }) {
  const request = usePrivateRead<{ scopes: TrackerScope[] }>("/api/product-lines/tracker/scopes?" +
    new URLSearchParams({ bomReceiptId: doc.documentId }));
  if (request.error) return <ReadProblem code={request.error} retry={request.retry} />;
  const scopes = request.data?.scopes.filter(s => s.source.documentId === doc.documentId);
  if (!scopes?.length) return null;
  return <section><h2>{t("fiche.scope")}</h2><ul>{scopes.map((scope, i) =>
    <li key={i}>{scopes.filter(other => other.productKey === scope.productKey && other.revision === scope.revision).length === 1 ?
      <ScopeLink scope={{ bomReceiptId: doc.documentId, productKey: scope.productKey, revision: scope.revision }} /> :
      <>{scope.productKey} · {scope.revision} · {t("fiche.multiScope")}</>}</li>)}</ul></section>;
}

/** Identify the document from its own private summary, retaining separate processing, original and issue states. */
export function FicheHeader({ doc, pending, invoice, canManage }: { canManage: boolean; doc: ObservationPage; pending: boolean; invoice?: FicheInvoice }) {
  const identity = usePrivateRead<{ items: Identity[] }>("/api/workspace/evidence/documents?" +
    new URLSearchParams({ documentId: doc.documentId, limit: "1" }));
  const item = identity.data?.items.find(i => i.documentId === doc.documentId);
  const known = item?.kind && !["document", "unknown", "unclassified"].includes(item.kind);
  const invoiceTitle = invoice && (item?.kind === "supplier_invoice" || !known && (!item?.label || item.label === item.kind));
  const title = invoiceTitle ? t("privateProduct.type.supplier_invoice") + " · " + invoice.number :
    item?.label && item.label !== item.kind ? item.label : known ? term(item!.kind) :
      t("fiche.file", formatLabel(doc.mediaType));
  const { notes, problems } = readingNotes(doc, doc.issues);
  const readyInvoice = invoiceTitle && doc.status === "available" && doc.readingState === "Completed" && !doc.failureCode && !problems.length;
  return <header className="fiche-heading">
    <p className="fiche-eyebrow">{t("fiche.heading")}</p><h1>{title}</h1>
    <p className="fiche-meta">{formatLabel(doc.mediaType)} · {new Date(doc.createdAt).toLocaleDateString(getLanguage())}
      {invoiceTitle ? <> · <SourceLink selection={invoice.selection} locator={invoice.citation} /></> :
        known && title !== term(item!.kind) && <> · {term(item!.kind)}</>}</p>
    {identity.error && <ReadProblem code={identity.error} retry={identity.retry} />}
    <h2>{t("fiche.about")}</h2>
    <p><strong className={readyInvoice ? "fiche-ready" : undefined}>
      {readyInvoice ? t("fiche.processingComplete") : term(doc.status)}</strong>{!pending && !invoice && <> · {t("fiche.counts", doc.rowCount, doc.fieldCount)}</>}</p>
    <p>{pending ? t("fiche.pending") : t("fiche.guide")}</p>
    {doc.failureCode && <p role="alert">{describeProblem(doc.failureCode)}</p>}
    {problems.length > 0 && <aside><h2>{t("fiche.issues")}</h2><Reasons codes={problems} /></aside>}
    {notes.length > 0 && <details className="reading-notes">
      <summary>{t("fiche.ocrNotes")}</summary><Reasons codes={notes} />
    </details>}
    {!pending && doc.readingState === "Completed" && formatLabel(doc.mediaType) === "XLSX" && <FicheScopes doc={doc} />}
    <div className="fiche-actions">{canManage && !pending && <a className="btn btn--primary"
      href={"#/passports/" + encodeURIComponent(doc.documentId)}>{t("receiptPassport.open")}</a>}
    <a href={readingHref(doc.documentId)}>{t("fiche.raw")}</a>
    {doc.originalDownloadAllowed && <a href={documentOriginalUrl(doc.documentId, true)} download>{t("fiche.original")}</a>}</div>
    {doc.originalDownloadAllowed && <OriginalPreview key={doc.documentId} id={doc.documentId} media={doc.mediaType} />}
  </header>;
}
