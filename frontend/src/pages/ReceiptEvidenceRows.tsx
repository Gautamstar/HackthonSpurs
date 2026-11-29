import type { ReviewSummary } from "../api/reviews";
import { receiptHref } from "../data/receiptRoutes";
import type { EvidenceGroup } from "../data/receiptEvidence";
import { isCost, isOrigin, reviewedValue } from "../data/reviews";
import { t } from "../i18n/messages";
import { CitationLink } from "./ReceiptSource";

/** Render a private citation and its persisted reviewed value or an explicit gap; never render candidate values as facts. */
function EvidenceRow({ receipt, item }: { receipt: string; item: ReviewSummary }) {
  const latest = item.latestDecision;
  const value = reviewedValue(item);
  const original = item.source.evidence[0];
  const locator = original?.locator;
  return <tr data-assertion-id={item.assertionId} data-source-sheet={locator?.kind === "cells" ? locator.sheet : undefined}
    data-source-cell={locator?.kind === "cells" ? locator.range : undefined}>
    <th scope="row">{t(`receiptReview.field.${item.source.field}`)}</th>
    <td className="receipt-review__literal" data-reviewed-value>{value?.value ?? t("receiptReview.noReviewedValue")}</td>
    <td data-reviewed-unit>{value?.unit ?? "—"}</td>
    <td>{latest ? t(`receiptReview.action.${latest.action}`) : t("receiptReview.unreviewed")}
      {!value && item.source.status !== "candidate" && <> · {t(`receiptReview.source.${item.source.status}`)}</>}</td>
    <td>{original && <CitationLink receipt={receipt} evidence={original} />}
      {original?.cellSource === "formulaCache" && <> · {t("workbook.cache")}</>}
    </td>
    <td><a href={receiptHref("review", receipt, item.assertionId)}>{t("receiptReview.inspectAssertion")}</a></td>
  </tr>;
}

/** Render source line groups and gap notices without manufacturing missing or conflicting data. */
export function ReceiptEvidenceRows({ groups, receipt, gapsOnly }: { groups: EvidenceGroup[]; receipt: string; gapsOnly: boolean }) {
  return <div className="receipt-review__groups">
    {groups.map(({ key, line, items }) => {
      const gaps = items.filter((item) => !reviewedValue(item));
      const rows = gapsOnly ? gaps : items;
      const missingCost = Boolean(line) && !items.some((item) => isCost(item.source.field));
      const missingOrigin = Boolean(line) && !items.some((item) => isOrigin(item.source.field));
      if (gapsOnly && !rows.length && !missingCost && !missingOrigin) return null;
      return <section key={key} className="receipt-review__line">
        <h3>{line ? t("receiptReview.sourceLine", line.sheet, line.row, line.header.first, line.header.last)
          : t("receiptReview.independentSource")}</h3>
        {missingCost && <p>{t("receiptReview.missingCost")}</p>}
        {missingOrigin && <p>{t("receiptReview.missingOrigin")}</p>}
        {rows.length > 0 && <div className="receipt-review__table"><table>
          <thead><tr>
            <th scope="col">{t("receiptReview.assertions")}</th>
            <th scope="col">{t("receiptReview.humanValue")}</th>
            <th scope="col">{t("receiptReview.unit")}</th>
            <th scope="col">{t("receiptReview.latest")}</th>
            <th scope="col">{t("receiptReview.source")}</th>
            <th scope="col">{t("reviewQueue.reviewQueue")}</th>
          </tr></thead>
          <tbody>{rows.map((item) => <EvidenceRow key={item.assertionId} receipt={receipt} item={item} />)}</tbody>
        </table></div>}
      </section>;
    })}
  </div>;
}
