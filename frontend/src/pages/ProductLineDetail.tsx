import { useCallback, useState } from "react";
import { describeProblem } from "../api/client";
import { getProductLine, type ProductDetail, type ProductLine } from "../api/productLines";
import { readingHref, receiptHref } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t, type MessageKey } from "../i18n/messages";
import { LinkedCertificateComparison, ReviewedCertificate } from "./ReviewedCertificate";
import { ProductComparisonCard } from "./ProductComparisonCard";
import { AuditSuggester } from "../components/AuditSuggester";
import { ProductLinkForm } from "./ProductLinkForm";
import { CitationLink } from "./ReceiptSource";
import "./PrivateProducts.css";
import "./ReceiptReview.css";

const identityFields = ["productId", "lineId", "partId", "lotId", "supplierId"] as const;

/** Render the durable baseline and direct original citations for its workbook values, when available. */
function Baseline({ line, active }: { line: ProductLine; active: boolean }) {
  return <section className="panel private-proof">
    <h2>{t("privateProduct.baselineValue")} · {t(`privateProduct.basis.${line.basis}`)}</h2>
    {!active && <p role="alert">{t("privateProduct.inactiveBaseline")}</p>}
    <dl className="private-proof__fields">
      {identityFields.flatMap((field) => line.identity[field] ? [<div key={field}><dt>{t(`receiptReview.field.${field}`)}</dt>
        <dd className="receipt-review__literal">{line.identity[field]}</dd></div>] : [])}
      <div><dt>{t("privateProduct.baselineReason")}</dt><dd className="receipt-review__literal">{line.reason}</dd></div>
    </dl>
    {line.source && <ul>
      <li><a href={readingHref(line.source.documentId)}>{t("intake.openReceipt")}</a></li>
      <li><a href={receiptHref("review", line.source.documentId)}>{t("receiptReview.openReview")}</a></li>
    </ul>}
    {line.values.length > 0 && <details>
      <summary>{t("privateProduct.baselineValues")}</summary>
      <dl className="private-proof__fields">{line.values.map(({ field, value, unit, source }) => <div key={field}>
        <dt>{t(`receiptReview.field.${field}`)}</dt>
        <dd className="receipt-review__literal">{value} {unit}</dd>
        {line.source && source && <dd>{source.evidence.map((evidence, index) =>
          <CitationLink key={index} receipt={line.source!.documentId} evidence={evidence} />)}</dd>}
      </div>)}</dl>
    </details>}
  </section>;
}

/** Keep visible the explicit link history, even for a source that is no longer current. */
function LinkedSources({ detail }: { detail: ProductDetail }) {
  return <section className="panel private-proof">
    <h2>{t("privateProduct.linkedSources")}</h2>
    {detail.links.length ? <ul className="private-proof__list">{detail.links.map((link) => <li key={link.id}>
      <a className="mono" href={receiptHref("review", link.source.documentId)}>{link.source.documentId}</a>
      <p>{t(link.active ? "privateProduct.activeLink" : "privateProduct.inactiveLink")}</p>
      {link.uniquePartHsOnly && <p>{t("privateProduct.partOnlyScope")}</p>}
      {link.reviewedBlanketSupplier && <p>{t("privateProduct.blanketSupplier")}</p>}
      {link.documentType && <p>{t(`privateProduct.type.${link.documentType}` as MessageKey)}</p>}
      {link.documentDate && <p>{t("receiptReview.field.documentDate")} · <time>{link.documentDate}</time></p>}
      {link.validFrom && <p>{t("receiptReview.field.validFrom")} · <time>{link.validFrom}</time></p>}
      {link.validTo && <p>{t("receiptReview.field.validTo")} · <time>{link.validTo}</time></p>}
      {link.certificate && <ReviewedCertificate link={link} />}
      <p className="receipt-review__literal">{link.reason}</p>
    </li>)}</ul> : <p>{t("privateProduct.noLinks")}</p>}
  </section>;
}

/** Show one obtained line, its independent comparisons and admin-only mutation controls. */
function LoadedProductLine({ detail, canManage, reload }: { detail: ProductDetail; canManage: boolean; reload: () => void }) {
  const [linking, setLinking] = useState(false);
  const { line } = detail;

  return <>
    <h1>{line.identity.productId} · {line.identity.lineId} · {line.identity.partId}</h1>
    <p>{t("privateProduct.intro")}</p>
    {detail.comparisons.some(item => item.status === "conflict") && <p className="notice">
      {t("privateProduct.status.conflict")}: {detail.comparisons.filter(item => item.status === "conflict")
        .map(item => t(`receiptReview.field.${item.field}`)).join(" · ")}</p>}
    <LinkedCertificateComparison links={detail.links} />
    <Baseline line={line} active={detail.baselineActive} />
    <LinkedSources detail={detail} />
    {canManage && <AuditSuggester key={line.id} enabled defaultClaim={t("audit.productClaim", line.identity.productId, line.identity.partId)} />}
    {canManage && (linking ? <ProductLinkForm id={line.id} close={() => setLinking(false)} reload={reload} />
      : <button className="btn btn--primary" type="button" onClick={() => setLinking(true)}>{t("privateProduct.linkSource")}</button>)}
    {detail.comparisons.map((comparison) => <ProductComparisonCard key={comparison.field}
      detail={detail} comparison={comparison} canManage={canManage} reload={reload} />)}
  </>;
}

/** Load the named private line afresh on navigation and refresh. */
export function ProductLineDetail({ id, canManage }: { id: string; canManage: boolean }) {
  const read = useCallback((signal: AbortSignal) => getProductLine(id, signal), [id]);
  const { state, reload } = usePrivateQuery(read);
  return <section className="private-proof">
    <nav className="receipt-review__links" aria-label={t("privateProduct.links")}>
      <a href="#/products">{t("privateProduct.title")}</a>
      <a href="#/review">{t("reviewQueue.reviewQueue")}</a>
    </nav>
    {state.kind === "loading" && <p role="status">{t("privateProduct.loading")}</p>}
    {state.kind === "error" && <p role="alert">{describeProblem(state.code)}</p>}
    {state.kind === "ready" && <LoadedProductLine detail={state.data} canManage={canManage} reload={reload} />}
    {state.kind !== "loading" && <button className="btn" type="button" onClick={reload}>{t("receiptReview.reloadLatest")}</button>}
  </section>;
}
