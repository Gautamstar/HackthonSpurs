import type { CaseRow } from "../../api/proofCases";
import { t } from "../../i18n/messages";
import { SourceLink } from "../fiche/FicheEvidence";
import { term } from "../fiche/labels";
import { CaseClaimReview } from "./CaseClaimReview";
import type { CaseReviewNavigation } from "./useCaseReviewNavigation";

/** Display every exact cited claim and place each authorized editor alongside its original assertion. */
export function CaseClaims({ row, canManage, operand, navigation }: {
  row: CaseRow; canManage: boolean; operand: "target" | "source"; navigation: CaseReviewNavigation;
}) {
  return <details className="case-claims"><summary>{t("proof.claims", row.assertions.length)}</summary>
    <ul>{row.assertions.map(claim => <li key={claim.assertionId}>
      <strong>{term(claim.field)}</strong> · {t("proof.literal", claim.assertion.rawValue)} · {claim.reviewAction ?
        t("proof.reviewedVersion", t(`receiptReview.action.${claim.reviewAction}`), claim.version) : t("proof.pending")}
      {claim.reviewAction && <p>{t("proof.current", [claim.reviewedValue, claim.reviewedUnit].filter(Boolean).join(" ") || t("fiche.missing"))}</p>}
      <ul>{claim.assertion.evidence.map((e, i) => <li key={i}><SourceLink selection={row} locator={e.locator} /> · <q>{e.excerpt}</q></li>)}</ul>
      {canManage && <CaseClaimReview row={row} claim={claim} buttonId={`case-review-${operand}-${claim.assertionId}`}
        navigation={navigation} />}
    </li>)}</ul>
  </details>;
}
