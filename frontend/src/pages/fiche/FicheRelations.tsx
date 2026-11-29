import { applicabilityUrl, type ApplicabilityCheck, type ApplicabilityView, type RelatedRow } from "../../api/applicability";
import { proofPairHref, sameCaseRow } from "../../api/proofCases";
import type { RowSelection } from "../../api/observations";
import { ficheHref, receiptHref } from "../../data/receiptRoutes";
import { trackerHref, type TrackerSelection } from "../../data/trackerAddress";
import { withTrackerOrigin, type TrackerOrigin } from "../../data/trackerNavigation";
import { ficheCursor } from "../../data/fichePaging";
import { comparisonDisclosureKey } from "../../data/ficheNavigation";
import { sourceLabel } from "../../data/ficheSource";
import { getLanguage } from "../../i18n/locale";
import { t } from "../../i18n/messages";
import { EvidenceList, Reasons } from "./FicheEvidence";
import { term } from "./labels";
import { ReadProblem } from "./ReadProblem";
import { usePrivateRead } from "./usePrivateRead";

/** Link only a server-resolved scope to the exact BOM revision without reopening the picker. */
export function ScopeLink({ scope }: { scope: TrackerSelection }) {
  return <a href={trackerHref(scope)}>{t("fiche.tracker", scope.productKey, scope.revision)}</a>;
}

/** Show the pair's cited values under the receipt and version of their own side, without creating a decision. */
function ComparedValues({ checks, here, other, tracker, recordedLink }: {
  checks: ApplicabilityCheck[]; here: RowSelection; other: RowSelection; tracker?: TrackerOrigin; recordedLink?: string;
}) {
  const disclosure = comparisonDisclosureKey([recordedLink ? "recorded" : "proposed", recordedLink ?? "",
    other.documentId, other.projectionVersion, other.rowKey]);
  const differencesFirst = [...checks.filter(c => !c.equal), ...checks.filter(c => c.equal)];
  return <details data-fiche-comparison={disclosure}><summary>{t("fiche.why")}</summary>{differencesFirst.map((c, i) => <section key={i}>
    <h3>{term(c.field)} · {t(c.equal ? "fiche.match" : "fiche.different")}</h3>
    <p>{t("fiche.this")}</p><EvidenceList selection={here} evidence={c.source} tracker={tracker} />
    <p>{t("fiche.other")}</p><EvidenceList selection={other} evidence={c.target} />
  </section>)}</details>;
}

/** Name and open the counterpart row at the exact receipt and projection returned by the API. */
function Counterpart({ target }: { target: RelatedRow }) {
  return <a href={ficheHref(target.documentId, target.rowKey, target.projectionVersion)}>
    {target.label || term(target.kind)} · {sourceLabel(target.locator)}</a>;
}

/** Offer a comparison of this exact pair only, without turning a suggested match into a confirmed link. */
function PairCase({ here, other, workIssue, tracker }: {
  here: RelatedRow; other: RelatedRow | null; workIssue?: string; tracker?: TrackerOrigin;
}) {
  const href = other ? proofPairHref(here, other) : undefined;
  const cursor = ficheCursor(new URLSearchParams(window.location.hash.split("?")[1]).get("after"));
  const context = (here.kind === "declaration" ? "&from=declaration" : "") + (cursor ? "&after=" + cursor : "") +
    (workIssue ? "&issue=" + encodeURIComponent(workIssue) : "");
  return href && <p><a href={withTrackerOrigin(href + context, here.kind === "material" ? tracker : undefined)}>{t("proof.pair")}</a></p>;
}

/** Distinguish actual recorded use and historical authority from unapproved identity comparisons for selection. */
export function FicheRelations({ selection, workIssue, tracker }: { selection: RowSelection; workIssue?: string; tracker?: TrackerOrigin }) {
  const request = usePrivateRead<ApplicabilityView>(applicabilityUrl(selection));
  const view = request.data;
  if (request.error) return <ReadProblem code={request.error} retry={request.retry} />;
  if (!view) return <p role="status">{t("fiche.lookup")}</p>;
  if (!sameCaseRow(selection, view.source) || tracker && view.source.sourceFingerprint !== tracker.focus.pin.sourceFingerprint)
    return <p role="alert">{t(tracker ? "tracker.materialUnavailableHelp" : "proof.invalid")}</p>;
  return <section className="fiche-relations" aria-label={t("fiche.used")}>
    {!tracker && view.source.trackerScope && <p><ScopeLink scope={view.source.trackerScope} /></p>}
    <h2>{t("fiche.used")}</h2><p>{t("fiche.asOf", view.asOf)}</p>
    {!view.recordedUses.length && <p>{t("fiche.noUse")}</p>}
    <ul>{view.recordedUses.map(use => <li key={use.linkId}>
      <strong>{term(use.state)}</strong> · {use.target ? <Counterpart target={use.target} /> :
        <>{[use.targetIdentity.productId, use.targetIdentity.lineId, use.targetIdentity.partId].filter(Boolean).join(" · ")}
          <p>{t("fiche.history")}</p></>}
      <Reasons codes={use.reasons} />{use.trackerScope && <ScopeLink scope={use.trackerScope} />}
      {use.target && use.declaredOriginCheck?.field === "declaredOrigin" && use.declaredOriginCheck.equal === false &&
        Array.isArray(use.declaredOriginCheck.source) && use.declaredOriginCheck.source.length > 0 &&
        Array.isArray(use.declaredOriginCheck.target) && use.declaredOriginCheck.target.length > 0 &&
        <ComparedValues checks={[use.declaredOriginCheck]} here={selection} other={use.target} tracker={tracker} recordedLink={use.linkId} />}
      <PairCase workIssue={workIssue} here={view.source} other={use.target} tracker={tracker} />
      <details><summary>{t("fiche.saved", new Date(use.recordedAt).toLocaleDateString(getLanguage()))}</summary>
        <ul>{use.sourceAssertions.map(a => <li key={a.assertionId}><a href={receiptHref("review", use.evidenceDocumentId, a.assertionId)}>
          {t("fiche.stored", a.version)}</a></li>)}</ul></details>
    </li>)}</ul>
    <h2>{t("fiche.ideas")}</h2><p>{t("fiche.neverProof")}</p>
    {view.lookupState === "insufficient_identity" || view.lookupState === "unsupported_kind" ?
      <p>{term(view.lookupState)}</p> : !view.suggestions.length && !view.truncated && <p>{t("fiche.noIdeas")}</p>}
    {view.truncated && <p role="note">{t("fiche.limited")}</p>}
    <ul>{view.suggestions.map(s => <li key={s.target.documentId + "/" + s.target.rowKey}>
      <strong>{term(s.state)}</strong> · <Counterpart target={s.target} />
      <Reasons codes={s.reasons} />
      <PairCase workIssue={workIssue} here={view.source} other={s.target} tracker={tracker} />
      <ComparedValues checks={s.checks} here={selection} other={s.target} tracker={tracker} />
    </li>)}</ul>
  </section>;
}
