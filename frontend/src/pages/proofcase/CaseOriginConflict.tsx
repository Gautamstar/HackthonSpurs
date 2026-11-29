import type { ProductDetail, ProductEvidenceClaim, ProductLink } from "../../api/productLines";
import { locationText, receiptHref } from "../../data/receiptRoutes";
import { t } from "../../i18n/messages";
import { term } from "../fiche/labels";

/** Separate cited value coordinates on the link's physical row from supporting evidence, regardless of list order. */
function ConflictCitation({ claim, location }: { claim: ProductEvidenceClaim; location: ProductLink["location"] }) {
  const values = new Set<string>(), context = new Set<string>();
  for (const { locator } of claim.source.evidence) {
    const text = locationText(locator);
    const valueRow = locator.kind === "cells" && location?.sheet === locator.sheet &&
      /^[A-Z]{1,3}([1-9][0-9]{0,6})$/.exec(locator.range)?.[1] === String(location.row);
    const valuePage = locator.kind === "page" && location?.page === locator.page;
    (valueRow || valuePage ? values : context).add(text);
  }
  return <>
    <a href={receiptHref("review", claim.documentId, claim.assertionId)}>{values.size
      ? t("proof.reviewConflictAt", [...values].join(" · ")) : t("proof.reviewConflictField", term(claim.source.field))}</a>
    {context.size > 0 && <small> {t("proof.reviewConflictContext", [...context].join(" · "))}</small>}
  </>;
}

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
      <p>{t("proof.literal", claim.source.rawValue)} · <ConflictCitation claim={claim}
        location={proof.links.find(link => link.id === claim.linkId && link.source.documentId === claim.documentId)?.location} /></p>
    </li>)}</ul>
  </section>;
}
