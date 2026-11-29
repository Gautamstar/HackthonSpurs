import { useEffect, useMemo, useState } from "react";
import { observationsUrl, type ObservationPage } from "../api/observations";
import { draftDigest } from "../data/dpp/draftLink";
import { productsIn } from "../data/dpp/product";
import { useScannedReceipts } from "../data/intake/useReceiptScan";
import { t } from "../i18n/messages";
import { DppScope } from "./DppScope";
import { ReadProblem } from "./fiche/ReadProblem";
import { usePrivateRead } from "./fiche/usePrivateRead";

/** Resolve the opaque selector using only products recognized in this authorized, current receipt. */
export function OpenPrivateDraft({ id, token, version }: { id: string; token: string; version: number }) {
  const ids = useMemo(() => [id], [id]);
  const { docs, read, failed } = useScannedReceipts(ids, "");
  const pub = usePrivateRead<ObservationPage>(observationsUrl(id, version));
  const fingerprint = pub.data?.sourceFingerprint;
  const [match, setMatch] = useState<{ token: string; fingerprint: string; sheet?: string }>();
  useEffect(() => {
    if (!fingerprint || read !== 1) return;
    let active = true;
    void Promise.all(productsIn(docs).map(async p => ({ sheet: p.id, key: await draftDigest(id, version, fingerprint, p.id) })))
      .then(rows => {
        if (active) setMatch({ token, fingerprint, sheet: rows.find(r => r.key === token)?.sheet });
      }).catch(() => { if (active) setMatch({ token, fingerprint }); });
    return () => { active = false; };
  }, [docs, id, read, fingerprint, token, version]);
  if (pub.error) return <ReadProblem code={pub.error} retry={pub.retry} />;
  if (failed || pub.data && (!fingerprint || pub.data.documentId !== id || pub.data.projectionVersion !== version))
    return <p role="alert">{t("demoUx.staleDraft")}</p>;
  if (!fingerprint || !match || match.token !== token || match.fingerprint !== fingerprint) return <p role="status">{t("fiche.loading")}</p>;
  return match.sheet ? <DppScope anchor={{ documentId: id, sheet: match.sheet, row: 0 }} publication={{ documentId: id, version, fingerprint }} />
    : <p role="alert">{t("demoUx.staleDraft")}</p>;
}
