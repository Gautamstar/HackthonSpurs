import type { ObservedEvidence, ObservedField, ObservedLocation, ObservedRow, RowSelection } from "../../api/observations";
import { ficheSourceHref, receiptLocation, sourceLabel } from "../../data/ficheSource";
import { withTrackerOrigin, type TrackerOrigin } from "../../data/trackerNavigation";
import { t } from "../../i18n/messages";
import { term } from "./labels";
import { isWorkIssue } from "../work/workTargets";

/** Display an exact technical link for locator within the supplied pinned row, or disclose unavailable coordinates. */
export function SourceLink({ selection, locator, workIssue, fields, tracker }: {
  selection: RowSelection; locator: ObservedLocation; workIssue?: string; fields?: ObservedField[]; tracker?: TrackerOrigin;
}) {
  const url = ficheSourceHref(selection, locator);
  const issue = workIssue && isWorkIssue(workIssue) ? "&" + new URLSearchParams({ issue: workIssue }) : "";
  if (url) return <a href={withTrackerOrigin(url + issue, tracker)}>{sourceLabel(locator)}</a>;
  const hasCitedFields = locator.kind === "csvCell" && !!locator.row && !locator.column &&
    fields?.some(field => field.evidence.some(item => !!receiptLocation(item.locator)));
  return <span>{sourceLabel(locator)}{hasCitedFields && <> · {t("fiche.fieldSources")}</>}</span>;
}

/** Present every literal excerpt at its actual location in the selected publication, including cached formula evidence. */
export function EvidenceList({ selection, evidence, workIssue, tracker }: {
  selection: RowSelection; evidence: ObservedEvidence[]; workIssue?: string; tracker?: TrackerOrigin;
}) {
  return <ul className="fiche-evidence">{evidence.map((e, i) => <li key={i}>
    <SourceLink selection={selection} locator={e.locator} workIssue={workIssue} tracker={tracker} />
    {e.excerpt !== "" && <> · <q>{e.excerpt}</q></>}
    {e.cellSource === "formulaCache" && <> · {t("workbook.cache")}</>}
  </li>)}</ul>;
}

/** Show located fields without merging repeated names, replacing null with zero, or requiring attestation. */
export function FicheFields({ selection, fields, workIssue, tracker }: {
  selection: RowSelection; fields: ObservedField[]; workIssue?: string; tracker?: TrackerOrigin;
}) {
  return <div className="fiche-table-wrap"><table className="fiche-fields" aria-label={t("fiche.selected")}>
    <thead><tr>{(["field", "literal", "interpreted", "source"] as const).map(k =>
      <th key={k} scope="col">{t(`fiche.${k}`)}</th>)}</tr></thead>
    <tbody>{fields.map((f, i) => <tr key={i}>
      <th scope="row">{term(f.field)}</th><td data-label={t("fiche.literal")}>{f.literal ?? t("fiche.missing")}</td>
      <td data-label={t("fiche.interpreted")}>{f.normalized !== null && f.normalized !== f.literal && <strong>{f.normalized} </strong>}
        {f.unit && <span>{f.unit} · </span>}{term(f.status)}</td>
      <td data-label={t("fiche.source")}><EvidenceList selection={selection} evidence={f.evidence} workIssue={workIssue} tracker={tracker} /></td>
    </tr>)}</tbody></table></div>;
}

/** Explain codes and, when the read API supplies it, the unavailable value at this row's literal label. */
export function Reasons({ codes, unavailableValue }: { codes: string[]; unavailableValue?: ObservedRow["unavailableValue"] }) {
  const label = unavailableValue?.label;
  const otherReasons = label ? codes.filter(code => code !== "unattributed_text") : codes;
  return label || otherReasons.length ? <ul className="fiche-reasons">
    {label && <li>{t("fiche.noVerifiedRowValue", label)}</li>}
    {otherReasons.map((code, i) => <li key={i}>{term(code)}</li>)}
  </ul> : null;
}
