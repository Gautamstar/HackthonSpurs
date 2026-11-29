import type { TrackerCitation, TrackerOriginProof } from "../api/productTracker";
import { locationText, readingHref, receiptHref } from "../data/receiptRoutes";
import { t, type MessageKey } from "../i18n/messages";
import { CitationLink } from "./ReceiptSource";

/** Link every native workbook coordinate in the cited row or cost to its persisted reading. */
export function TrackerCells({ citation, label }: { citation: TrackerCitation; label: MessageKey }) {
  return <div className="tracker-citations">
    <span>{t(label)}</span>
    {citation.cells.length ? citation.cells.map((cell) => {
      const locator = { kind: "cells" as const, sheet: citation.sheet, range: cell };
      const at = locationText(locator);
      return <a key={cell} href={readingHref(citation.documentId, locator)}
        aria-label={t("tracker.openAt", t(label), at)}>{at}</a>;
    }) : <a href={readingHref(citation.documentId)}>{t("intake.openReceipt")}</a>}
  </div>;
}

/** Reopen the current origin evidence in the established Review and technical-reading screens. */
export function TrackerOriginSources({ proofs }: { proofs: TrackerOriginProof[] }) {
  if (!proofs.length) return null;
  return <ul className="private-proof__list">{proofs.map((proof) => <li key={proof.assertionId} className="tracker-citations">
    <a href={receiptHref("review", proof.documentId, proof.assertionId)}>
      {t("tracker.reviewOrigin", t(`receiptReview.field.${proof.field}`), proof.country, proof.version)}
    </a>
    {proof.source.evidence.map((evidence, i) =>
      <CitationLink key={i} receipt={proof.documentId} evidence={evidence} />)}
  </li>)}</ul>;
}
