import type { ProductDetail, ProductEvidenceClaim } from "../../api/productLines";
import { locationText, receiptHref } from "../../data/receiptRoutes";
import { t } from "../../i18n/messages";
import { term } from "../fiche/labels";

/** Explain current server-restricted source claims without granting authority to an unselected or historical link. */
export function CaseOriginConflict({ proof }: { proof: ProductDetail | null }) {
  if (!proof) return null;
  const disputed = new Set(proof.trackerOriginAuthorizations?.filter(pin =>
    !pin.eligible && pin.restriction === "origin_conflict").map(pin => pin.linkId + "/" + pin.assertionId + "/" + pin.version));
  const unique = new Map<string, ProductEvidenceClaim>();
  for (const group of proof.comparisons) {
    if (group.field !== "declaredOrigin" && group.field !== "manufacturingOrigin") continue;
    for (const source of group.sources) {
      if (disputed.has(source.linkId + "/" + source.assertionId + "/" + source.version))
        unique.set(source.documentId + "/" + source.assertionId + "/" + source.version, source);
    }
  }
  if (!unique.size) return null;
  return <section className="proof-origin-conflict" aria-labelledby="case-origin-conflict">
    <h2 id="case-origin-conflict">{t("proof.originConflict")}</h2>
    <p>{t("proof.originConflictHelp")}</p>
    <ul>{[...unique].map(([key, claim]) => <li key={key}>
      <strong>{term(claim.source.field)}</strong> · {t("proof.current", claim.value)} · {t("privateProduct.version", claim.version)}
      <p>{t("proof.literal", claim.source.rawValue)} · <a href={receiptHref("review", claim.documentId, claim.assertionId)}>
        {t("proof.reviewConflictAt", claim.source.evidence.map(e => locationText(e.locator)).join(" · ") || t("fiche.unavailableLocation"))}
      </a></p>
    </li>)}</ul>
  </section>;
}
