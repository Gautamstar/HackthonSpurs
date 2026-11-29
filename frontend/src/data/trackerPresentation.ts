import type { TrackerLine, TrackerResult } from "../api/productTracker";
import { getLanguage } from "../i18n/locale";
import { t, type MessageKey } from "../i18n/messages";
import { sameTrackerPin, trackerPin, type TrackerFocus } from "./trackerNavigation";

const originActions: ReadonlyMap<string, MessageKey> = new Map([
  ["origin_unlinked", "tracker.gap.originUnlinked"],
  ["origin_conflict", "tracker.gap.originConflict"],
  ["origin_bom_review_required", "fiche.term.origin_bom_review_required"],
  ["origin_unresolved", "tracker.gap.originUnresolved"],
  ["source_expired", "tracker.gap.originExpired"],
  ["source_not_current", "tracker.gap.originNotCurrent"],
  ["origin_type_unconfirmed", "tracker.gap.originType"],
  ["origin_validity_unconfirmed", "tracker.gap.originValidity"],
  ["source_scope_conflict", "tracker.gap.originScope"],
  ["metadata_conflict", "tracker.gap.originConflict"],
  ["bom_scope_unconfirmed", "tracker.gap.originScope"],
]);

/** Describe the server's reason for unknown origin without granting authority to this read-only surface. */
export function originAction(line: TrackerLine) {
  return t(originActions.get(line.originIssue ?? "") ?? "tracker.gap.originUnknown");
}

/** Find the precise launcher on the returned current scope, never using a label or stale physical index. */
export function trackerLauncher(result: TrackerResult, focus: TrackerFocus) {
  const matches = result.lines.flatMap((line, index) => {
    const pin = trackerPin(line.observation, result.bomReceiptId);
    return pin && sameTrackerPin(pin, focus.pin) ? [index] : [];
  });
  if (matches.length !== 1) return;
  return focus.channel === "priority" && highestComparableGap(result) === matches[0]
    ? "tracker-priority-action" : "tracker-material-action-" + matches[0];
}

/** Format an explicit server amount/currency, keeping null distinct from a real zero. */
export function trackerAmount(amount: number | null, currency: string | null) {
  if (amount === null || !Number.isFinite(amount) || !currency) return t("tracker.unknown");
  const formatted = new Intl.NumberFormat(getLanguage(), { maximumFractionDigits: 8 }).format(amount);
  return `${formatted} ${currency}`;
}

/** Provide a stable visible label without substituting a fabricated line or part identifier. */
export function trackerLineLabel(line: TrackerLine, index: number) {
  const identity = [line.lineId, line.partId].filter(Boolean).join(" · ");
  return identity || t("tracker.lineWithoutId", index + 1);
}

/** Validate the server's exact priority index; never rerank decimal costs or fall back on an old response. */
export function highestComparableGap(result: TrackerResult) {
  const index = result.priorityIndex;
  if (typeof index !== "number" || !Number.isInteger(index) || index < 0 || index >= result.lines.length ||
      !hasCoverageDenominator(result) || result.missingCostLineCount !== 0 ||
      !result.lines.every(line => line.extendedCost &&
        line.extendedCost.currency === result.currency && line.extendedCost.amount >= 0 &&
        line.extendedCost.basis === "material_per_finished_unit" && Number.isFinite(line.extendedCost.amount))) return;
  const line = result.lines[index];
  if (line.originStatus === "unknown" && line.extendedCost && line.extendedCost.amount > 0) return index;
}

/** Permit coverage only against a complete positive same-currency material denominator. */
export function hasCoverageDenominator(result: TrackerResult) {
  return result.denominatorComplete && !!result.currency && result.totalValue !== null &&
    Number.isFinite(result.totalValue) && result.totalValue > 0;
}

/** Localize one exact ISO calendar date in UTC, rejecting invalid dates and implied current dates. */
export function trackerDate(iso: string | null | undefined) {
  if (typeof iso !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(iso)) return;
  const date = new Date(iso + "T00:00:00Z");
  if (!Number.isFinite(date.getTime()) || date.toISOString().slice(0, 10) !== iso) return;
  return new Intl.DateTimeFormat(getLanguage(), { dateStyle: "medium", timeZone: "UTC" }).format(date);
}
