import { useState } from "react";
import type { ComparisonField, ProductEvidenceClaim, ProductLink, RelianceAction } from "../../api/productLines";
import type { ProofCaseView, ProofIntent } from "../../api/proofCases";
import { locationText, receiptHref } from "../../data/receiptRoutes";
import { t } from "../../i18n/messages";
import { term } from "../fiche/labels";

export type RelianceOperands = Pick<ProofIntent, "field" | "revision" | "expectedVersion" | "decision" | "assertionId" | "linkId">;

/** Require existing authorized coverage and current source pins, not a possible-match suggestion or display value. */
function eligibleSource(claim: ProductEvidenceClaim, field: ComparisonField, view: ProofCaseView) {
  if (!claim.eligibleForReliance || !view.proof) return false;
  if (field !== "suggestedHs" && !view.proof.trackerOriginAuthorizations?.some(pin =>
    pin.linkId === claim.linkId && pin.assertionId === claim.assertionId && pin.version === claim.version && pin.eligible)) return false;
  if (!view.source) return true;
  return view.source.documentId === claim.documentId && view.source.assertions.some(pin => pin.locationKind === "row" &&
    pin.assertionId === claim.assertionId && pin.version === claim.version && (pin.reviewAction === "accept" || pin.reviewAction === "correct"));
}

/** Identify a selected assertion on its exact authorized link even when the displayed values and cells repeat. */
function ref(claim: ProductEvidenceClaim) {
  return claim.linkId + "/" + claim.assertionId;
}

/** Describe the recorded link using its cited dates, type and rationale rather than an opaque identifier. */
function linkContext(link: ProductLink | undefined, concise: boolean) {
  if (!link) return "";
  const reason = concise && link.reason.length > 80 ? link.reason.slice(0, 80) + "…" : link.reason;
  return [link.documentType ? term(link.documentType) : "",
    link.documentDate ? t("proof.documentDate", link.documentDate) : "",
    link.validFrom ? t("proof.linkFrom", link.validFrom) : "",
    link.validTo ? t("proof.linkTo", link.validTo) : "", reason].filter(Boolean).join(" · ");
}

/** Select a comparison and one eligible current source or an explicit alternative for a reliance decision. */
export function CaseReliance({ view, change }: { view: ProofCaseView; change: (v?: RelianceOperands) => void }) {
  const [field, setField] = useState<ComparisonField>();
  const [choice, setChoice] = useState("");
  const comparisons = view.proof?.comparisons ?? [];
  const comparison = comparisons.find(c => c.field === field);
  const sources = comparison?.sources.filter(source => eligibleSource(source, comparison.field, view)) ?? [];
  const selected = sources.find(source => ref(source) === choice);
  const links = new Map(view.proof?.links.map(link => [link.id, link]));
  const descriptions = sources.map(source => {
    const reading = t("proof.relyValue", source.value, source.version,
      source.source.evidence.map(e => locationText(e.locator)).join(" · "));
    return [reading, linkContext(links.get(source.linkId), true)].filter(Boolean).join(" · ");
  });
  const identical = new Set(descriptions).size !== descriptions.length;

  /** Emit exact link reference and the last observed version for this displayed comparison. */
  function choose(value: string) {
    setChoice(value);
    if (!comparison || !value) return change(undefined);
    const claim = sources.find(s => value === ref(s));
    const decision: RelianceAction | undefined = claim ? "rely_on_source" :
      value === "unresolved" || value === "keep_baseline" && comparison.baselineEligibleForReliance ? value : undefined;
    if (!decision) return change(undefined);
    change({ field, revision: comparison.revision, expectedVersion: comparison.history[comparison.history.length - 1]?.version ?? 0,
      decision, ...(claim ? { linkId: claim.linkId, assertionId: claim.assertionId } : {}) });
  }

  return <fieldset><legend>{t("proof.comparison")}</legend>
    <label>{t("fiche.field")} <select value={field ?? ""} onChange={e => {
      setField(e.target.value as ComparisonField || undefined); setChoice(""); change(undefined);
    }}><option value="">{t("proof.select")}</option>
      {comparisons.map(c => <option value={c.field} key={c.field}>{term(c.field)}</option>)}</select></label>
    {comparison && <><p>{t("proof.baselineValue", comparison.baseline?.value ?? t("fiche.missing"))}</p>
      <label>{t("proof.choice")} <select value={choice} onChange={e => choose(e.target.value)}>
        <option value="">{t("proof.select")}</option>
        {sources.map((s, index) => <option key={ref(s)} value={ref(s)}>{t("proof.sourceNumber", index + 1)} · {descriptions[index]}</option>)}
        {comparison.baselineEligibleForReliance && <option value="keep_baseline">{t("proof.keep")}</option>}
        <option value="unresolved">{t("proof.unresolved")}</option>
      </select></label>
      {selected && <p>{t("proof.literal", selected.source.rawValue)} · {t("proof.current", selected.value)} ·
        {" "}<a href={receiptHref("review", selected.documentId, selected.assertionId)}>{t("proof.inspectSelected")}</a></p>}
      {identical && <p>{t("proof.identicalSources")}</p>}
      {sources.length > 1 && <details><summary>{t("proof.sourceDetails")}</summary>
        <ol>{sources.map((source, index) => <li key={ref(source)}>
          <a href={receiptHref("review", source.documentId, source.assertionId)}>{t("proof.inspectSource", index + 1)}</a>
          {" · "}{t("proof.literal", source.source.rawValue)} · {t("proof.current", source.value)}
          {links.has(source.linkId) && <p>{linkContext(links.get(source.linkId), false)}</p>}
        </li>)}</ol>
      </details>}
    </>}
  </fieldset>;
}
