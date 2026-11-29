import { describeProblem } from "../../api/client";
import { t } from "../../i18n/messages";

/** Explain an unsuccessful private read and offer a deliberate retry of that same request. */
export function ReadProblem({ code, retry }: { code: string; retry: () => void }) {
  return <div className="fiche-problem" role="alert"><strong>{t("fiche.readError")}</strong>
    <p>{describeProblem(code)}</p><button className="btn" type="button" onClick={retry}>{t("fiche.retry")}</button></div>;
}
