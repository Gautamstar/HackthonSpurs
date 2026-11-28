import type { ReviewField, ReviewSummary } from "../api/reviews";

/** Identify the explicitly measured fields that require a separate corrected unit. */
export function isMeasured(field: ReviewField) {
  return field === "unitCost" || field === "extendedCost" || field === "declaredValue" ||
    field === "quantity" || field === "netMass";
}

/** Identify cost bases without treating other measurements as currency. */
export function isCost(field: ReviewField) {
  return field === "unitCost" || field === "extendedCost" || field === "declaredValue";
}

/** Identify the distinct source fields that can speak to origin. */
export function isOrigin(field: ReviewField) {
  return field === "declaredOrigin" || field === "manufacturingOrigin";
}

/** Return the value from the latest persisted decision, never from an unreviewed or unsupported source. */
export function reviewedValue({ version, latestDecision: decision, source }: ReviewSummary) {
  if (!decision || decision.version !== version || source.status !== "candidate") return undefined;
  const value = decision.action === "accept" ? source.normalizedValue
    : decision.action === "correct" ? decision.correctedValue : null;
  const unit = decision.action === "correct" ? decision.correctedUnit : source.unit;
  if (value === null || (isMeasured(source.field) && !unit)) return undefined;
  return { value, unit };
}
