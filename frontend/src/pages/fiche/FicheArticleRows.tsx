import { reviewedPart, useReviewedParts } from "../../data/dpp/reviewedPart";
import { isPrintedComponent } from "../../data/printedBom";
import type { DirectoryEntry } from "../../api/evidenceDirectory";
import type { ObservedField, RowSelection } from "../../api/observations";
import { receiptLocation } from "../../data/ficheSource";
import { ficheHref } from "../../data/receiptRoutes";
import { t } from "../../i18n/messages";
import { directoryTitle, directoryStatus } from "../directory/presentation";
import { articlePassportHref } from "./articlePassport";
import { Reasons, SourceLink } from "./FicheEvidence";
import { term } from "./labels";

/** Preserve every different printed literal and mark non-candidates without resolving them. */
function literals(fields: ObservedField[], names: readonly string[], units?: "cost" | "quantity") {
  return [...new Set(fields.flatMap(field => {
    if (!names.includes(field.field) || !field.literal?.trim()) return [];
    const unit = field.unit?.trim();
    const currencyPrinted = units === "cost" && !!unit && field.literal.trim().split(/\s+/).includes(unit);
    const value = field.literal + (units && unit && !currencyPrinted ? " · " + unit :
      units === "cost" && !unit ? " · " + t("demoArticles.noCurrency") : "");
    return [field.status === "candidate" ? value : value + " · " + term(field.status)];
  }))];
}

/** Keep the printed BOM unit beside its quantity, rather than showing both the printed and normalized unit. */
function quantities(entry: DirectoryEntry) {
  if (isPrintedComponent(entry)) {
    const amount = literals(entry.fields, ["quantity"]);
    const unit = literals(entry.fields, ["unit", "quantityUnit"]);
    if (amount.length === 1 && unit.length === 1) return [amount[0] + " " + unit[0]];
  }
  return literals(entry.fields, ["quantity", "quantityUnit"], "quantity");
}

/** Render an absent summary value without inventing data from nearby rows or other files. */
function Values({ values }: { values: string[] }) {
  return values.length > 0 ? values.map(value => <span key={value}>{value}</span>) :
    <span className="muted">{t("demoArticles.missing")}</span>;
}

/** Provide private preparation or explain the existing administrator-only permission. */
export function ArticlePassport({ href, canManage, onOpen, showUnavailable = false }: {
  href?: string; canManage: boolean; onOpen?: () => void; showUnavailable?: boolean;
}) {
  if (!href) return showUnavailable ? <small>{t("demoArticles.passportUnavailable")}</small> : null;
  return canManage ? <a className="article-results__passport" data-article-passport={href}
    href={href} onClick={(event) => {
      if (!event.defaultPrevented && event.button === 0 && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey)
        onOpen?.();
    }}>{t(href.includes("?") ? "demoArticles.passport" : "receiptPassport.open")}</a> :
    <small>{t("demoArticles.adminRequired")}</small>;
}

/** Render the bounded, document-scoped results with exact row and source actions. */
export function FicheArticleRows({ entries, canManage, onPassport }: {
  entries: DirectoryEntry[]; canManage: boolean; onPassport?: (href: string) => void;
}) {
  const scope = entries.find(isPrintedComponent)?.documentId;
  const reviews = useReviewedParts(scope);
  return <div className="article-results__scroll" tabIndex={0} role="region" aria-label={t("demoArticles.tableRegion")}>
    {reviews.failed && <p role="status">{t("reviewedPart.unavailable")}</p>}
    <table className="article-results__table">
      <caption className="visually-hidden">{t("demoArticles.title")}</caption>
      <thead><tr>{(["article", "description", "supplier", "quantity", "cost", "origin", "reading"] as const)
        .map(col => <th key={col} scope="col">{t(`demoArticles.${col}`)}</th>)}</tr></thead>
      <tbody>{entries.map(entry => {
        const selection: RowSelection = { documentId: entry.documentId, rowKey: entry.rowKey!,
          projectionVersion: entry.projectionVersion! };
        const correction = scope === entry.documentId ? reviewedPart(entry, reviews.items) : undefined;
        const title = correction?.value ?? directoryTitle(entry, "results");
        const identifiers = literals(entry.fields, ["partId", "productId", "revision"]).filter(value => value !== title && value !== correction?.raw);
        const lots = literals(entry.fields, ["lotId"]);
        const hasCost = entry.fields.some(field => ["unitCost", "extendedCost"].includes(field.field) && field.literal?.trim());
        const passport = entry.locator ? articlePassportHref(selection, {
          rowKey: selection.rowKey, label: entry.label, kind: entry.kind, scopeKey: entry.scopeKey,
          locator: entry.locator, fields: entry.fields, issues: entry.issues,
        }) : undefined;
        const source = entry.locator && receiptLocation(entry.locator) ? entry.locator :
          entry.fields.flatMap(field => field.evidence).find(evidence => !!receiptLocation(evidence.locator))?.locator ?? entry.locator;
        return <tr key={entry.id}>
          <th scope="row">
            <a href={ficheHref(selection.documentId, selection.rowKey, selection.projectionVersion)}>{title}</a>
            {correction && <small>{t("reviewedPart.original", correction.raw)}</small>}
            <span className="article-results__type">{term(entry.kind)}</span>
            {identifiers.map(value => <span key={value}>{value}</span>)}
            {lots.map(lot => <span key={lot}>{t("directory.field.lot")}: {lot}</span>)}
            {passport?.includes("?") ? <ArticlePassport href={passport} canManage={canManage} onOpen={() => onPassport?.(passport)} /> :
              !passport && <ArticlePassport canManage={canManage} showUnavailable />}
          </th>
          <td><Values values={literals(entry.fields, ["description"])} /></td>
          <td><Values values={literals(entry.fields, ["supplier", "supplierId", "supplierName"])} /></td>
          <td className="article-results__numeric"><Values values={quantities(entry)} /></td>
          <td className="article-results__numeric">{hasCost ? <dl>
            {(["unitCost", "extendedCost"] as const).map(field => entry.fields.some(value => value.field === field && value.literal?.trim()) &&
              <div key={field}><dt>{term(field)}</dt><dd><Values values={literals(entry.fields, [field], "cost")} /></dd></div>)}
          </dl> : <Values values={[]} />}</td>
          <td><Values values={literals(entry.fields, ["declaredOrigin"])} /></td>
          <td>
            <strong>{directoryStatus(entry)}</strong>
            <Reasons codes={entry.issues} />
            {source ? <div><SourceLink selection={selection} locator={source} fields={entry.fields} /></div> :
              <span className="muted">{t("fiche.unavailableLocation")}</span>}
          </td>
        </tr>;
      })}</tbody>
    </table>
  </div>;
}
