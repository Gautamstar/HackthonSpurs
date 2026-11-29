import { describeProblem } from "../api/client";
import { t } from "../i18n/messages";

/** Show pending delivery, a safe failure, or an explicit recovery action for a product write. */
export function ProductWriteNotice({ busy, error, retry, reload }: {
  busy: boolean; error?: { code: string; stale: boolean }; retry?: () => void; reload?: () => void;
}) {
  return <>
    {busy && <p role="status">{t("receiptReview.confirming")}</p>}
    {error && <p role="alert">{t("receiptReview.notConfirmed")} {describeProblem(error.code)}</p>}
    {retry && <button type="button" className="btn" disabled={busy} onClick={retry}>{t("receiptReview.retrySame")}</button>}
    {error?.stale && reload && <button type="button" className="btn" disabled={busy} onClick={reload}>
      {t("receiptReview.reloadLatest")}
    </button>}
  </>;
}
