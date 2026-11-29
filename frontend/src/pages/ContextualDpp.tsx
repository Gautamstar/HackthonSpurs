import { DppScope } from "./DppScope";
import { OpenPrivateDraft } from "./OpenPrivateDraft";
import { parseDraft } from "../data/dpp/draftLink";
import { observationsUrl, type ObservationPage } from "../api/observations";
import { directoryHref } from "../data/directoryNavigation";
import { anchorFor } from "../data/dpp/anchor";
import { ficheHref, isReceiptId, parseDocumentAddress, receiptHref } from "../data/receiptRoutes";
import { t } from "../i18n/messages";
import { ReadProblem } from "./fiche/ReadProblem";
import { usePrivateRead } from "./fiche/usePrivateRead";

/** Preserve the receipt, offer the exact review path and keep the public sample separate from private preparation. */
function NextSteps({ id }: { id: string }) {
  return <aside className="panel private-proof"><h2>{t("demoPassport.next")}</h2>
    <nav className="fiche-actions" aria-label={t("demoPassport.next")}>
      <a href={receiptHref("review", id)}>{t("demoPassport.review")}</a>
      <a href={directoryHref("exceptions", { documentId: id })}>{t("demoPassport.attention")}</a>
    </nav>
    <p>{t("demoPassport.noQr")} <a href="#/passports/sample?view=qr">{t("demoPassport.sample")}</a></p>
  </aside>;
}

/** Read the exact authorized receipt/row/version from the private route; malformed or stale links never choose another product. */
export function ContextualDpp({ id, query }: { id: string; query: string }) {
  const params = new URLSearchParams(query);
  const parsed = parseDocumentAddress(["fiche"], query);
  const pin = isReceiptId(id) && params.size === 2 && parsed.kind === "fiche" && parsed.rowKey && parsed.projectionVersion
    ? { rowKey: parsed.rowKey, version: parsed.projectionVersion } : undefined;
  const result = usePrivateRead<ObservationPage>(pin ? observationsUrl(id, pin.version, pin.rowKey) : null);
  const draft = isReceiptId(id) && parseDraft(query);
  if (draft) return <div className="private-proof" data-passport-scope="receipt">
    <a href={ficheHref(id)}>{t("demoPassport.backTable")}</a><p className="notice">{t("demoPassport.scope")}</p>
    <OpenPrivateDraft key={query} id={id} token={draft.token} version={draft.version} /><NextSteps id={id} /></div>;
  if (!pin) return <p role="alert">{t("documents.invalidDocumentLink")} <a href="#/documents">{t("documents.documents")}</a></p>;
  const page = result.data;
  const row = page?.documentId === id && page.projectionVersion === pin.version &&
    page.items.length === 1 && page.items[0].rowKey === pin.rowKey ? page.items[0] : undefined;
  const anchor = row && anchorFor(id, row);
  return <div className="private-proof" data-passport-scope="receipt">
    <nav className="fiche-actions" aria-label={t("directory.navigation")}>
      <a href={ficheHref(id, pin.rowKey, pin.version)}>{t("demoPassport.backItem")}</a>
      <a href={ficheHref(id)}>{t("demoPassport.backTable")}</a></nav>
    <p className="notice">{t("demoPassport.scope")}</p>
    {result.error ? <ReadProblem code={result.error} retry={result.retry} /> :
      !page ? <p role="status">{t("fiche.loading")}</p> : anchor ? <DppScope anchor={anchor} publication={page.sourceFingerprint ? { documentId: id, version: pin.version, fingerprint: page.sourceFingerprint } : undefined} /> :
        <p className="notice">{t("demoPassport.noMatch")}</p>}
    <NextSteps id={id} />
  </div>;
}
