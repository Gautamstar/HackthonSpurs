import type { ProductLink } from "../api/productLines";
import { receiptHref } from "../data/receiptRoutes";
import { t } from "../i18n/messages";

/** Explain documentary eligibility for this linked row and reopen its cited human reviews. */
export function ReviewedCertificate({ link }: { link: ProductLink }) {
  const certificate = link.certificate;
  if (!certificate) return null;
  const eligible = link.active && certificate.eligibleForReliance;
  return <section data-certificate-eligible={eligible}>
    <h3>{t(eligible ? "privateProduct.certificateCurrent" : "privateProduct.certificateNotCurrent")}</h3>
    {certificate.restriction && <p>{t(`privateProduct.restriction.${certificate.restriction}`)}</p>}
    <p>{t("privateProduct.certificateScope")}</p>
    <ul>{certificate.reviewedProofs.map((proof) => <li key={proof.assertionId}>
      <a href={receiptHref("review", link.source.documentId, proof.assertionId)}>{t(`receiptReview.field.${proof.field}`)}</a>
      {" · "}<span className="receipt-review__literal">{proof.value}</span>
    </li>)}</ul>
  </section>;
}
