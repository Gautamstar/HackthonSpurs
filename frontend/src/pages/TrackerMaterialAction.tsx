import type { TrackerLine } from "../api/productTracker";
import type { TrackerContext } from "../data/trackerAddress";
import { rememberTrackerFocus, trackerMaterialHref, trackerPin, type TrackerFocus } from "../data/trackerNavigation";
import { trackerLineLabel } from "../data/trackerPresentation";
import { t } from "../i18n/messages";

interface Props {
  line: TrackerLine;
  index: number;
  context?: TrackerContext;
  channel: TrackerFocus["channel"];
  inspect: () => void;
  expanded: boolean;
  describedBy?: string;
}

/** Offer the pinned material's evidence, or explain the gap and focus its genuine source details. */
export function TrackerMaterialAction({ line, index, context, channel, inspect, expanded, describedBy }: Props) {
  const label = trackerLineLabel(line, index);
  const id = channel === "priority" ? "tracker-priority-action" : "tracker-material-action-" + index;
  const style = channel === "priority" ? "btn btn--primary" : "btn btn--sm";
  const pin = context && trackerPin(line.observation, context.selection.bomReceiptId);
  if (pin && context) {
    const origin = { context, focus: { channel, pin } };
    return <a className={style} id={id} href={trackerMaterialHref(origin)} aria-describedby={describedBy} onClick={event => {
      if (!event.defaultPrevented && event.button === 0 && !event.ctrlKey && !event.metaKey &&
          !event.shiftKey && !event.altKey) rememberTrackerFocus(origin);
    }}>{t("tracker.inspectMaterial", label)}</a>;
  }
  return <>
    <small className="tracker-source-note">{t(line.observationIssue === "observation_ambiguous"
      ? "tracker.ambiguousObservation" : "tracker.noObservation")}</small>
    <button className={style} id={id} type="button" onClick={inspect} aria-expanded={expanded} aria-describedby={describedBy}
      aria-controls={`tracker-details-${index}`}>{t("tracker.inspectBomDetails", label)}</button>
  </>;
}
