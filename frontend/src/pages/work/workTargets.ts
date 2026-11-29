import type { WorkTarget } from "../../api/workContinuation";
import { ficheHref, isAssertionId, isReceiptId, receiptHref } from "../../data/receiptRoutes";
import { t, type MessageKey } from "../../i18n/messages";

const reasons = {
  missing_fields: "work.issue.missing",
  unresolved_fields: "work.issue.unresolved",
  ambiguous_columns: "work.issue.columns",
  incomplete_or_unclassified_text: "work.issue.incomplete",
  cost_basis_unavailable: "work.issue.basis",
  no_readable_text: "work.issue.unreadable",
} satisfies Record<string, MessageKey>;

/** Accept only actionable issue codes from the current API contract as possible pause reasons. */
export function isWorkIssue(code: string): code is keyof typeof reasons {
  return Object.prototype.hasOwnProperty.call(reasons, code);
}

/** Translate an actionable row issue without displaying an unknown machine code as a reason. */
export function workIssueLabel(code: string) {
  return isWorkIssue(code) ? t(reasons[code]) : t("work.issue.unknown");
}

/** Make a relative internal address for the saved exact row or exact review assertion. */
export function workHref(target: WorkTarget) {
  if (!isReceiptId(target.documentId) || !target.rowKey ||
      !Number.isInteger(target.projectionVersion) || target.projectionVersion < 1) return undefined;
  if (target.kind === "review")
    return isAssertionId(target.assertionId) && Number.isInteger(target.assertionVersion) && target.assertionVersion >= 0
      ? receiptHref("review", target.documentId, target.assertionId) : undefined;
  const row = ficheHref(target.documentId, target.rowKey, target.projectionVersion);
  if (target.kind === "exception")
    return isWorkIssue(target.issueCode) ? row + "&" + new URLSearchParams({ issue: target.issueCode }) : undefined;
  if (target.kind === "row") return row;
}

/** Read a preferred exception only when the caller supplied exactly one issue code in its fiche address. */
export function requestedWorkIssue(query: URLSearchParams) {
  const issues = query.getAll("issue");
  if (!issues.length) return undefined;
  return issues.length === 1 && isWorkIssue(issues[0]) ? issues[0] : null;
}
