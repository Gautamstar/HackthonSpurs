import type { CaseRow, ProofCaseView } from "../../api/proofCases";
import { t } from "../../i18n/messages";
import { SourceLink } from "../fiche/FicheEvidence";
import { term } from "../fiche/labels";

/** Ask for exact assertion choices on the displayed row; do not select any evidence automatically. */
export function CaseSelection({ row, values, select }: { row: CaseRow; values: string[]; select: (ids: string[]) => void }) {
  const eligible = row.assertions.filter(c => c.version > 0 && c.reviewedValue !== null &&
    (c.reviewAction === "correct" || c.reviewAction === "accept"));
  return <fieldset><legend>{t("proof.choose")}</legend><p>{t("proof.chooseHint")}</p>
    {!eligible.length && <p>{t("proof.noneReviewed")}</p>}
    {eligible.map(c => <div key={c.assertionId} className="case-choice"><label>
      <input type="checkbox" checked={values.includes(c.assertionId)} onChange={e =>
        select(e.target.checked ? [...values, c.assertionId] : values.filter(id => id !== c.assertionId))} />
      <strong>{term(c.field)}</strong> · {c.reviewedValue ?? t("fiche.missing")} {c.reviewedUnit} · {t("privateProduct.version", c.version)}
    </label><small>{t("fiche.literal")}: {c.assertion.rawValue} · {t(c.locationKind === "metadata" ? "proof.meta" : "proof.row")}
      {c.assertion.evidence.map((e, i) => <span key={i}> · <SourceLink selection={row} locator={e.locator} /></span>)}</small></div>)}
  </fieldset>;
}

/** Identify the legacy line that would be adopted, and require explicit confirmation without changing its original history. */
export function AdoptChoice({ view, chosen, setChosen }: { view: ProofCaseView; chosen: boolean; setChosen: (v: boolean) => void }) {
  return <div className="case-choice"><label><input type="checkbox" checked={chosen} onChange={e => setChosen(e.target.checked)} />
    {t("proof.adopt", view.target.productKey ?? t("fiche.missing"), view.target.lineKey ?? t("fiche.missing"))}</label>
  {view.baseline.lineId && <a href={"#/products/line/" + encodeURIComponent(view.baseline.lineId)}>{t("proof.inspectBaseline")}</a>}
  </div>;
}
