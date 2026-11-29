import { LocalChecksHelp } from "../components/LocalChecksHelp";
import type { LocalSavedChecks } from "../data/useReceiptLinks";
import { t } from "../i18n/messages";

/** Toggle one verified receipt in the current account's browser checks, without mutating the server. */
export function SavedCheckToggle({ id, saved }: { id: string; saved: LocalSavedChecks }) {
  const included = saved.ids.includes(id.toLowerCase());
  return <div className="local-check-actions">
    <button type="button" className="btn btn--sm btn--ghost"
      onClick={() => (included ? saved.forget(id) : saved.include(id))}>
      {t(included ? "links.forget" : "links.add")}
    </button>
    <LocalChecksHelp text={t(included ? "links.forgetHint" : "links.addHint")} label={t("links.help")} />
  </div>;
}
