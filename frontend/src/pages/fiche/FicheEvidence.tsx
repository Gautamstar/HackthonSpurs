import type { ObservedEvidence, ObservedField, ObservedLocation, RowSelection } from "../../api/observations";
import { ficheSourceHref, sourceLabel } from "../../data/ficheSource";
import { t } from "../../i18n/messages";
import { term } from "./labels";
import { isWorkIssue } from "../work/workTargets";

/** Display an exact technical link for locator within the supplied pinned row, or disclose unavailable coordinates. */
export function SourceLink({ selection, locator, workIssue }: { selection: RowSelection; locator: ObservedLocation; workIssue?: string }) {
  const url = ficheSourceHref(selection, locator);
  const issue = workIssue && isWorkIssue(workIssue) ? "&" + new URLSearchParams({ issue: workIssue }) : "";
  return url ? <a href={url + issue}>{sourceLabel(locator)}</a> : <span>{sourceLabel(locator)}</span>;
}

/** Present every literal excerpt at its actual location in the selected publication, including cached formula evidence. */
export function EvidenceList({ selection, evidence, workIssue }: { selection: RowSelection; evidence: ObservedEvidence[]; workIssue?: string }) {
  return <ul className="fiche-evidence">{evidence.map((e, i) => <li key={i}>
    <SourceLink selection={selection} locator={e.locator} workIssue={workIssue} />
    {e.excerpt !== "" && <> · <q>{e.excerpt}</q></>}
    {e.cellSource === "formulaCache" && <> · {t("workbook.cache")}</>}
  </li>)}</ul>;
}

/** Show located fields without merging repeated names, replacing null with zero, or requiring attestation. */
export function FicheFields({ selection, fields, workIssue }: { selection: RowSelection; fields: ObservedField[]; workIssue?: string }) {
  return <div className="fiche-table-wrap"><table className="fiche-fields" aria-label={t("fiche.selected")}>
    <thead><tr>{(["field", "literal", "interpreted", "source"] as const).map(k =>
      <th key={k} scope="col">{t(`fiche.${k}`)}</th>)}</tr></thead>
    <tbody>{fields.map((f, i) => <tr key={i}>
      <th scope="row">{term(f.field)}</th><td data-label={t("fiche.literal")}>{f.literal ?? t("fiche.missing")}</td>
      <td data-label={t("fiche.interpreted")}>{f.normalized !== null && f.normalized !== f.literal && <strong>{f.normalized} </strong>}
        {f.unit && <span>{f.unit} · </span>}{term(f.status)}</td>
      <td data-label={t("fiche.source")}><EvidenceList selection={selection} evidence={f.evidence} workIssue={workIssue} /></td>
    </tr>)}</tbody></table></div>;
}

/** List concrete reported reasons as explanations, without creating a review queue for every value. */
export function Reasons({ codes }: { codes: string[] }) {
  return codes.length ? <ul className="fiche-reasons">{codes.map((code, i) => <li key={i}>{term(code)}</li>)}</ul> : null;
}
