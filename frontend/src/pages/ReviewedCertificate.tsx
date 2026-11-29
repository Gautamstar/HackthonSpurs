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

/** Compare the current and restricted certificates returned for this line; never build a candidate list. */
export function LinkedCertificateComparison({ links }: { links: ProductLink[] }) {
  const certificates = links.filter(link => link.certificate);
  if (certificates.length < 2) return null;
  return <section className="panel private-proof">
    <h2>{t("hybrid.compareLinked")}</h2>
    <div className="private-proof__compare">{certificates.map(link => {
      const eligible = link.active && link.certificate?.eligibleForReliance === true;
      return <div key={link.id}>
        <strong>{link.documentType || t("tracker.unknown")}</strong>
        <p>{t(eligible ? "privateProduct.certificateCurrent" : "privateProduct.certificateNotCurrent")}</p>
        {link.certificate?.restriction && <p>{t(`privateProduct.restriction.${link.certificate.restriction}`)}</p>}
        <p>{t("receiptReview.field.validTo")}: {link.validTo ?? t("tracker.unknown")}</p>
        <a href={receiptHref("review", link.source.documentId)}>{t("receiptReview.openReview")}</a>
      </div>;
    })}</div>
  </section>;
}
