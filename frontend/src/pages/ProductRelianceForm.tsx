import { useState, type FormEvent } from "react";
import { saveProductReliance, type ProductComparison, type RelianceAction, type SaveReliance } from "../api/productLines";
import { useProductWrite } from "../data/useProductWrite";
import { t } from "../i18n/messages";
import { ProductWriteNotice } from "./ProductWriteNotice";

/** Record an explicit action, optional source, and reason against the displayed comparison revision. */
export function ProductRelianceForm({ id, comparison, reload }: {
  id: string; comparison: ProductComparison; reload: () => void;
}) {
  const [action, setAction] = useState<RelianceAction>("unresolved");
  const [sourceId, setSourceId] = useState("");
  /** Persist the exact decision input against this product line. */
  const writeReliance = (input: SaveReliance) => saveProductReliance(id, input);
  const write = useProductWrite(writeReliance, reload);
  const eligible = comparison.sources.filter((claim) => claim.eligibleForReliance);

  /** Submit a deliberate reason and compare-and-set version, without choosing a source on the user's behalf. */
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (write.pending || write.error?.stale || write.busy) return;
    const reason = String(new FormData(event.currentTarget).get("reason") ?? "").trim();
    if (!reason) return;
    const input: SaveReliance = {
      operationId: crypto.randomUUID(), field: comparison.field, revision: comparison.revision, action, reason,
      expectedVersion: Math.max(0, ...comparison.history.map((item) => item.version)),
    };
    if (action === "rely_on_source") {
      if (!eligible.some((claim) => claim.assertionId === sourceId)) return;
      input.assertionId = sourceId;
    }
    void write.submit(input);
  }

  const pending = write.pending;
  return <form className="private-proof__form" onSubmit={submit}>
    <fieldset disabled={write.busy || Boolean(pending || write.error?.stale)}>
      <label>{t("privateProduct.relianceAction")}
        <select aria-label={t("privateProduct.relianceAction")} value={action} onChange={(event) => {
          setAction(event.target.value as RelianceAction);
          setSourceId("");
        }}>
          <option value="unresolved">{t("privateProduct.action.unresolved")}</option>
          <option value="keep_baseline" disabled={!comparison.baselineEligibleForReliance}>{t("privateProduct.action.keep_baseline")}</option>
          <option value="rely_on_source" disabled={!eligible.length}>{t("privateProduct.action.rely_on_source")}</option>
        </select>
      </label>
      {action === "rely_on_source" && <label>{t("privateProduct.relianceSource")}
        <select aria-label={t("privateProduct.relianceSource")} required value={sourceId} onChange={(event) => setSourceId(event.target.value)}>
          <option value="">{t("privateProduct.selectClaim")}</option>
          {eligible.map((claim) => <option key={claim.assertionId} value={claim.assertionId}>
            {claim.value} {claim.unit} · {claim.documentId}
          </option>)}
        </select>
      </label>}
      <label>{t("privateProduct.relianceReason")} <input name="reason" required maxLength={500} /></label>
      <button type="submit" className="btn btn--primary">{t("privateProduct.saveReliance")}</button>
    </fieldset>
    <ProductWriteNotice busy={write.busy} error={write.error} reload={reload}
      retry={pending ? () => void write.submit(pending) : undefined} />
  </form>;
}
