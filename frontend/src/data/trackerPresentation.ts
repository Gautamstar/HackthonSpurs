import type { TrackerLine, TrackerResult } from "../api/productTracker";
import { getLanguage } from "../i18n/locale";
import { t } from "../i18n/messages";

/** Format an explicit server amount/currency, keeping null distinct from a real zero. */
export function trackerAmount(amount: number | null, currency: string | null) {
  if (amount === null || currency === null) return t("tracker.unknown");
  const formatted = new Intl.NumberFormat(getLanguage(), { maximumFractionDigits: 8 }).format(amount);
  return `${formatted} ${currency}`;
}

/** Prioritize missing costs, then unknown origin by comparable extended value; preserve scope/order otherwise. */
export function rankTrackerGaps({ lines, currency }: Pick<TrackerResult, "lines" | "currency">) {
  return lines.flatMap((line, index) => !line.extendedCost || line.originStatus === "unknown" ? [{
    index,
    costMissing: !line.extendedCost,
    originMissing: line.originStatus === "unknown",
    value: currency && currency === line.extendedCost?.currency ? line.extendedCost.amount : null,
  }] : []).sort((a, b) => Number(b.costMissing) - Number(a.costMissing) ||
    (b.value ?? -Infinity) - (a.value ?? -Infinity) || a.index - b.index);
}

/** Provide a stable visible label without substituting a fabricated line or part identifier. */
export function trackerLineLabel(line: TrackerLine, index: number) {
  const identity = [line.lineId, line.partId].filter(Boolean).join(" · ");
  return identity || t("tracker.lineWithoutId", index + 1);
}

/** Return a highest-value unresolved row only when the entire material cost basis is comparable. */
export function highestComparableGap(result: TrackerResult) {
  if (!result.denominatorComplete || !result.currency || result.totalValue === null || result.totalValue <= 0 ||
      result.missingCostLineCount !== 0 || !result.lines.every(line => line.extendedCost &&
        line.extendedCost.currency === result.currency && line.extendedCost.basis === "material_per_finished_unit" &&
        Number.isFinite(line.extendedCost.amount))) return undefined;
  return rankTrackerGaps(result).find(gap => gap.originMissing);
}
