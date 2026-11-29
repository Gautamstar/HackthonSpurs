import type { TrackerResult } from "../api/productTracker";
import type { TrackerContext } from "../data/trackerAddress";
import { originAction, trackerAmount, trackerLineLabel } from "../data/trackerPresentation";
import { t, type MessageKey } from "../i18n/messages";
import { TrackerMaterialAction } from "./TrackerMaterialAction";

const resultActions: Record<string, MessageKey> = {
  bom_scope_unconfirmed: "tracker.gap.bomScope",
  bom_inputs_incomplete: "tracker.gap.bomInputs",
  bom_input_cost_unavailable: "tracker.gap.bomCosts",
  material_currency_mismatch: "tracker.gap.currency",
  material_zero_denominator: "tracker.gap.zero",
  material_value_out_of_bounds: "tracker.gap.bomCosts",
  costing_unavailable: "tracker.compatibility.unavailable",
  costing_revision_unconfirmed: "tracker.compatibility.revision_unconfirmed",
  costing_revision_mismatch: "tracker.compatibility.revision_mismatch",
};

/** Present the server-selected unresolved material and an exact investigation action, if comparable. */
export function TrackerPriority({ result, index, context, inspect, expanded, describedBy }: {
  result: TrackerResult; index: number; context: TrackerContext; inspect: () => void; expanded: boolean; describedBy: string;
}) {
  const line = result.lines[index];
  return <section className="tracker-priority" aria-labelledby="tracker-priority">
    <h3 id="tracker-priority">{t("hybrid.highest")}: {trackerLineLabel(line, index)}</h3>
    <p><strong>{trackerAmount(line.extendedCost?.amount ?? null, result.currency)}</strong> · {originAction(line)}</p>
    <TrackerMaterialAction line={line} index={index} context={context} channel="priority"
      inspect={inspect} expanded={expanded} describedBy={describedBy} />
  </section>;
}

/** Summarize what blocks progress; the full material table always remains in original physical order. */
export function TrackerGaps({ result, hasPriority }: { result: TrackerResult; hasPriority: boolean }) {
  const actions = [...new Set(result.issues.map(issue => Object.prototype.hasOwnProperty.call(resultActions, issue) ?
    resultActions[issue] : "tracker.gap.generic"))];
  const gaps = result.lines.some(line => line.originStatus === "unknown" || !line.extendedCost);
  return <section className="panel private-proof tracker-gaps" aria-labelledby="tracker-gaps">
    <h2 id="tracker-gaps">{t("tracker.gaps")}</h2>
    {actions.length > 0 && <ul className="tracker-actions">{actions.map(action => <li key={action}>{t(action)}</li>)}</ul>}
    {gaps && <p>{t(hasPriority ? "tracker.otherInputs" : "tracker.noSupportedPriority")}</p>}
    {!gaps && !actions.length && <p>{t(result.lines.length ? "tracker.noGaps" : "tracker.noInputs")}</p>}
  </section>;
}
