import type { MouseEvent } from "react";
import type { DirectoryCollection, DirectoryEntry } from "../../api/evidenceDirectory";
import { invoiceIdentity } from "../../data/invoiceArticles";
import { readingNotes } from "../../data/readingNotes";
import { directoryHref } from "../../data/directoryNavigation";
import type { LocalSavedChecks } from "../../data/useReceiptLinks";
import { SavedCheckToggle } from "../SavedCheckToggle";
import { FailureText } from "../../components/FailureReason";
import { isWorkIssue } from "../work/workTargets";
import { ficheSourceHref } from "../../data/ficheSource";
import { ficheHref } from "../../data/receiptRoutes";
import { getLanguage } from "../../i18n/locale";
import { t, type MessageKey } from "../../i18n/messages";
import { directoryFormat, directoryIssue, directoryKind, directoryLocation, directoryStatus,
  directoryTitle } from "./presentation";

const FIELD_LABELS = {
  productId: "directory.field.product", revision: "directory.field.revision", lineId: "directory.field.line",
  partId: "directory.field.part", lotId: "directory.field.lot", supplierId: "directory.field.supplier",
  quantity: "directory.field.quantity", quantityUnit: "directory.field.quantityUnit",
  unitCost: "directory.field.unitCost", extendedCost: "directory.field.extendedCost",
  currency: "directory.field.currency", description: "directory.field.description",
  validFrom: "directory.field.from", validTo: "directory.field.to", declaredOrigin: "directory.field.origin",
  documentType: "directory.type",
} as const satisfies Record<string, MessageKey>;
type FieldName = keyof typeof FIELD_LABELS;

const COLUMNS: Record<DirectoryCollection, readonly FieldName[]> = {
  documents: [], products: ["revision"], materials: ["productId", "revision", "lineId", "quantity", "quantityUnit", "extendedCost", "unitCost", "currency"],
  suppliers: ["supplierId"], certificates: ["partId", "lotId", "validFrom", "validTo"],
  results: ["productId", "revision", "partId", "description", "declaredOrigin", "quantity", "extendedCost", "currency"],
  exceptions: ["productId", "revision", "partId"],
};

/** Show only the origin readings on this declaration row, never an inferred country or proof verdict. */
function DeclaredOrigin({ fields }: Pick<DirectoryEntry, "fields">) {
  const readings = fields.filter(({ field }) => field === "declaredOrigin");
  const literals = [...new Set(readings.flatMap(({ literal }) => literal?.trim() ? [literal] : []))];
  const problem = readings.some(({ status }) => status === "conflict") ? "fiche.term.conflict" :
    readings.some(({ status }) => status === "unresolved") ? "fiche.term.unresolved" : undefined;
  return <span className="directory__meta">
    {t("directory.field.origin")}: <span>{literals.length ?
      literals.join(" · ") : t("directory.originNotShown")}</span>
    {problem && <> · {t(problem)}</>}
  </span>;
}

/** Render available literals verbatim; use explicit unknowns for important absent summary fields. */
function FieldSummary({ collection, entry }: { collection: DirectoryCollection; entry: DirectoryEntry }) {
  const shown = COLUMNS[collection].flatMap((name) => {
    const values = entry.fields.filter((field) => field.field === name && !!field.literal?.trim());
    const cost = name === "extendedCost" || name === "unitCost";
    return values.length || name === "supplierId" && collection === "suppliers" || name === "validTo" && collection === "certificates" ?
      [{ name, values: [...new Set(values.map(({ literal, unit }) => unit ?
        cost && literal?.trim().split(/\s+/).includes(unit) ? literal : `${literal} · ${unit}` :
        cost ? `${literal} · ${t("directory.costUnitMissing")}` : literal))] }] : [];
  });
  if (!shown.length) return <span className="muted">{t("directory.noSummary")}</span>;
  return <dl className="directory__facts">
    {shown.map(({ name, values }) => <div key={name} data-numeric={["quantity", "extendedCost", "unitCost"].includes(name) || undefined}><dt>{t(FIELD_LABELS[name])}</dt>
      {values.length ? values.map((value) => <dd key={value}>{value}</dd>) :
        <dd className="muted">{t("directory.notIdentified")}</dd>}
    </div>)}
  </dl>;
}

/** Remember the current directory navigation only for an ordinary same-tab link activation. */
function remember(event: MouseEvent<HTMLAnchorElement>, entry: DirectoryEntry, onOpen: (entry: DirectoryEntry) => void) {
  if (event.button === 0 && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey) onOpen(entry);
}

/** List source-scoped server rows in one accessible table; use opaque identities only for links and return focus. */
export function DirectoryTable({ collection, items, onOpen, invoiceArticles = false, savedChecks }: {
  invoiceArticles?: boolean; savedChecks?: LocalSavedChecks; collection: DirectoryCollection; items: DirectoryEntry[]; onOpen: (entry: DirectoryEntry) => void;
}) {
  const dates = new Intl.DateTimeFormat(getLanguage(), { dateStyle: "medium" });
  const documents = collection === "documents", attention = collection === "exceptions";
  const title = t(invoiceArticles ? "catalog.articles" : `directory.${collection}`);
  return <div className="directory__scroll" role="region" aria-label={t("directory.table", title)} tabIndex={0}>
    <table className="directory__table" data-layout={invoiceArticles ? "articles" : collection}>
      <caption className="visually-hidden">{title}</caption>
      <thead><tr>
        <th scope="col">{t(documents ? "directory.title" : invoiceArticles ? "demoArticles.article" : "directory.item")}</th>
        <th scope="col">{t("directory.status")}</th>
        <th scope="col">{t(documents ? "directory.received" : "directory.details")}</th>
        <th scope="col">{t(documents ? "directory.scopes" : invoiceArticles ? "catalog.document" : "directory.source")}</th>
        {(documents || attention) && <th scope="col">{t("demoUx.actions")}</th>}
      </tr></thead>
      <tbody>{items.map((entry) => {
        const { notes, problems } = documents ? readingNotes(entry, entry.issues) : { notes: [], problems: entry.issues };
        const ocrContext: string[] = problems.filter(code => !isWorkIssue(code) &&
          (code === "ocr_record_boundaries_unverified" || code === "unattributed_text"));
        const visibleProblems = problems.filter(code => !ocrContext.includes(code));
        const needsAttention = problems.length > 0 || entry.readingState === "Failed" ||
          ["partial", "unclassified", "unavailable"].includes(entry.status);
        const statusLabel = notes.length > 0 && !needsAttention ?
          <strong className="fiche-ready">{t("fiche.processingComplete")}</strong> : directoryStatus(entry);
        const source = ficheHref(entry.documentId, entry.rowKey, entry.projectionVersion);
        const issue = attention && entry.rowKey && entry.projectionVersion && entry.issues.find(isWorkIssue);
        const href = issue ? source + "&" + new URLSearchParams({ issue }) : source;
        const further = entry.locator && entry.rowKey && entry.projectionVersion ?
          ficheSourceHref({ documentId: entry.documentId, rowKey: entry.rowKey, projectionVersion: entry.projectionVersion }, entry.locator) : undefined;
        const number = invoiceArticles && invoiceIdentity(entry.fields, "invoiceNumber")?.literal;
        const revision = collection === "products" && entry.fields.find((field) => field.field === "revision" && field.normalized)?.literal;
        return <tr key={entry.id}>
          <th scope="row">
            <a href={href} data-directory-focus={entry.id} onClick={(event) => remember(event, entry, onOpen)}>
              {directoryTitle(entry, collection)}
              {revision && <> · {t("directory.revision", revision)}</>}
              {collection === "certificates" && <DeclaredOrigin fields={entry.fields} />}
            </a>
            {(entry.label || documents && entry.kind !== "document") &&
              <span className="directory__meta">{invoiceArticles ? entry.fields.find(f => f.field === "description" && f.status === "candidate")?.literal : directoryKind(entry.kind)}</span>}
          </th>
          <td><span className="directory__status">{statusLabel}</span>
            {visibleProblems.slice(0, 3).map(issue => <span key={issue} className="directory__meta">{entry.readingState === "Failed" ?
              <FailureText code={issue} /> : directoryIssue(issue, entry.readingState)}</span>)}
            {visibleProblems.length > 3 && <span className="directory__meta">{t("directory.moreIssues")}</span>}
            {notes.length + ocrContext.length > 0 && <details className="directory__meta reading-notes">
              <summary>{t("fiche.ocrNotes")}</summary>
              <ul>{[...notes, ...ocrContext].map(note => <li key={note}>{directoryIssue(note, entry.readingState)}</li>)}</ul>
            </details>}
          </td>
          <td className={documents ? "directory__date" : undefined}>{documents ? <>
            <time dateTime={entry.createdAt}>{dates.format(new Date(entry.createdAt))}</time>
            <span className="directory__meta">{directoryFormat(entry.mediaType)}</span>
          </> : <FieldSummary collection={collection} entry={entry} />}</td>
          <td className={documents ? "directory__scope-count" : undefined}>{invoiceArticles && <a className="directory__meta" href={ficheHref(entry.documentId)}
            onClick={event => remember(event, entry, onOpen)}>
            {[number, directoryFormat(entry.mediaType), entry.documentId.slice(0, 8)].filter(Boolean).join(" · ")}
          </a>}{documents
            ? entry.scopeCount === null || !["available", "partial", "unclassified"].includes(entry.status)
              ? <span className="muted">{t("directory.notIdentified")}</span> : entry.scopeCount
            : entry.locator ? <>
              <span>{directoryLocation(entry.locator)}</span>
              {further && <a className="directory__meta" href={further} onClick={(event) => remember(event, entry, onOpen)}>
                {entry.locator.kind === "page" ? t("directory.openPage", entry.locator.page ?? "") : t("directory.openSource")}
              </a>}
            </> : <span className="muted">{t("directory.noLocation")}</span>}
          </td>
          {documents && <td><div className="directory__row-actions">
            {(["products", "materials"] as const).map(c => <a key={c} href={directoryHref(c, { documentId: entry.documentId })}>
              {t(`directory.${c}`)}</a>)}
            {needsAttention &&
              <a href={directoryHref("exceptions", { documentId: entry.documentId })}>{t("demoUx.attention")}</a>}
            {savedChecks && entry.readingState === "Completed" &&
              <SavedCheckToggle id={entry.documentId} saved={savedChecks} />}
          </div></td>}
          {attention && <td><span className="directory__meta">{t(entry.readingState === "Failed" ||
            entry.status === "unclassified" || entry.issues.some(i => ["no_readable_text", "incomplete_or_unclassified_text"].includes(i))
            ? "demoUx.checkReading" : "demoUx.checkSource")}</span>
          <a href={href} data-attention-action onClick={event => remember(event, entry, onOpen)}>{t("demoUx.review")}</a></td>}
        </tr>;
      })}</tbody>
    </table>
  </div>;
}
