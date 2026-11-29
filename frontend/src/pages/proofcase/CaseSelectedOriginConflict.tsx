import type { ObservedLocation } from "../../api/observations";
import type { CaseRow } from "../../api/proofCases";
import { ficheSourceHref, sourceLabel } from "../../data/ficheSource";
import { ficheHref } from "../../data/receiptRoutes";
import { withTrackerOrigin, type TrackerOrigin } from "../../data/trackerNavigation";
import { t } from "../../i18n/messages";

/** Read a canonical A1 cell's physical row without deriving it from a display name or a row key. */
function workbookRow(address?: string | null) {
  return /^[A-Z]{1,3}([1-9][0-9]{0,6})$/.exec(address ?? "")?.[1];
}

/** Locate one immutable declared-origin reading in its own physical row, never a reviewed value or a column heading. */
function printedOrigin(row: CaseRow): { value: string; citations: ObservedLocation[] } | undefined {
  const matches = row.assertions.filter(claim => claim.locationKind === "row" &&
    claim.field === "declaredOrigin" && claim.assertion.field === "declaredOrigin");
  if (matches.length !== 1) return;
  const { rawValue, evidence, rowContext } = matches[0].assertion;
  if (!rawValue.trim()) return;
  const physical = row.locator;
  if (physical.kind === "cells" && physical.sheet) {
    const number = physical.row == null ? workbookRow(physical.range) : String(physical.row);
    const citations = evidence.filter(({ locator, excerpt, cellSource }) => locator.kind === "cells" &&
      locator.sheet === physical.sheet && !!number && workbookRow(locator.range) === number &&
      excerpt === rawValue && cellSource !== "formulaCache").map(item => item.locator);
    if (citations.length) return { value: rawValue, citations };
  }
  if (physical.kind === "page" && rowContext && rowContext.page === physical.page &&
    rowContext.fragmentOrdinal === physical.fragment && rowContext.rowLine === (rowContext.geometry ? physical.row : physical.line) &&
    evidence.some(item => item.locator.kind === "page" && item.locator.page === physical.page))
    return { value: rawValue, citations: [physical] };
}

/** Open one side's cited original in its own tab, with a clearly labeled row fallback if the exact value is unavailable. */
function OriginalOrigin({ row, material, tracker }: { row: CaseRow | null; material?: boolean; tracker?: TrackerOrigin }) {
  const original = row ? printedOrigin(row) : undefined;
  const locations = original?.citations ?? (row ? [row.locator] : []);
  const helpId = material ? "case-origin-bom" : "case-origin-document";
  const links = new Map<string, ObservedLocation>();
  for (const locator of locations) {
    const href = row && ficheSourceHref(row, locator);
    if (href) links.set(withTrackerOrigin(href, tracker), locator);
  }
  return <section aria-labelledby={helpId}>
    <h3 id={helpId}>{t(material ? "proof.pairBom" : "proof.source")}</h3>
    <p>{original ? t("proof.literal", original.value) : t("proof.pairValueUnavailable")}</p>
    {links.size > 0 && <ul>{[...links].map(([href, locator]) => <li key={href}>
      <a href={href} target="_blank" rel="noopener">{t(original ?
        material ? "proof.pairOpenBom" : "proof.pairOpenDocument" :
        material ? "proof.pairOpenBomRow" : "proof.pairOpenDocumentRow", sourceLabel(locator))}</a>
    </li>)}</ul>}
  </section>;
}

/** Explain the selected pair's admission blocker separately from decisions on previously recorded links. */
export function CaseSelectedOriginConflict({ target, source, tracker }: {
  target: CaseRow; source: CaseRow | null; tracker?: TrackerOrigin;
}) {
  const material = ficheHref(target.documentId, target.rowKey, target.projectionVersion);
  return <section className="proof-pair-conflict" aria-labelledby="case-pair-conflict">
    <h2 id="case-pair-conflict">{t("proof.pairConflict")}</h2>
    <p>{t("proof.pairConflictBoundary")}</p>
    <div className="proof-pair-originals">
      <OriginalOrigin row={target} material tracker={tracker} />
      <OriginalOrigin row={source} />
    </div>
    <p>{t("proof.pairNextSource")}</p>
    <a href={withTrackerOrigin(material, tracker)}>{t("proof.pairSourceOptions")}</a>
  </section>;
}
