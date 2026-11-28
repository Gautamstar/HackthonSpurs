import { decimal } from "../i18n/number";
import { t as msg } from "../i18n/messages";
import { useState } from "react";
import { contextFor, draftText, ITEMS, loadDraft, saveDraft, statusOf, type Entry, type ItemKey } from "../data/certification";
import { logActivity } from "../data/settings";
import type { ProductEvidence } from "../data/types";
import { CertificationItem } from "./CertificationItem";
import "./CertificationDraft.css";

interface Props {
  product: ProductEvidence;
  manufacturer: string;
  canEdit: boolean;
  onOpenSuppliers: () => void;
}

/** Checklist of the certification data elements for one product, with an unsigned draft export. */
export function CertificationDraft({ product, manufacturer, canEdit, onOpenSuppliers }: Props) {
  const ctx = contextFor(product, manufacturer);
  const [draft, setDraft] = useState(() => loadDraft(ctx));
  const ready = ITEMS.filter((i) => statusOf(i.key, draft[i.key], ctx) === "ready").length;
  const unproven = ctx.unproven.pct;
  const source: Partial<Record<ItemKey, string>> = {
    producer: msg("certificationDraft.passportManufacturer"),
    importer: msg("certificationDraft.customerOnTheProductRecordCheckThey"),
    goods: msg("certificationDraft.productRecord"),
  };

  const change = (key: ItemKey, entry: Entry) => {
    const item = ITEMS.find((i) => i.key === key);
    const label = item ? msg(item.label) : key;
    if (entry.confirmed && !draft[key].confirmed) logActivity(msg("certificationDraft.confirmedCertificationItem"), msg("certificationDraft.for1", label, product.productId));
    const next = { ...draft, [key]: entry };
    setDraft(next);
    saveDraft(product.productId, next);
  };

  const download = () => {
    const a = document.createElement("a");
    a.href = URL.createObjectURL(new Blob([draftText(product.productId, draft)], { type: "text/plain" }));
    a.download = `${product.productId}-certification-draft.txt`;
    a.click();
    URL.revokeObjectURL(a.href);
    logActivity(msg("certificationDraft.exportedCertificationDraft"), product.productId);
  };

  return (
    <div className="cert">
      <div className="cert__bar">
        <p className="cert__count" role="status"><strong>{ready} {msg("certificationDraft.of")} {ITEMS.length}</strong> {msg("certificationDraft.itemsFilled")}</p>
        {canEdit ? (
          <button type="button" className="btn btn--primary" disabled={ready < ITEMS.length} onClick={download}>
            {msg("certificationDraft.exportDraft")}
          </button>
        ) : <span className="muted small">{msg("certificationDraft.onlyAdministratorsCanEditOrExport")}</span>}
      </div>
      <progress className="cert__progress" max={ITEMS.length} value={ready} aria-label={msg("certificationDraft.itemsFilledLabel")} />

      {unproven > 0.05 || product.findings.length ? (
        <div className="notice cert__warning">
          <p>
            {msg("certificationDraft.aFilledFormDoesNotMeanThe")} {decimal(unproven, 1)}{msg("certificationDraft.ofMaterialCostHasNoProofOf")} {product.findings.length} {product.findings.length === 1 ? msg("certificationDraft.findingIs") : msg("certificationDraft.findingsAre")} {msg("certificationDraft.open")}
          </p>
          <button type="button" className="btn btn--sm" onClick={onOpenSuppliers}>{msg("certificationDraft.seeSupplierDeclarations")}</button>
        </div>
      ) : (
        <p className="notice">{msg("certificationDraft.aFilledFormDoesNotMeanThe")}</p>
      )}

      <ol className="cert__list">
        {ITEMS.map((item) => (
          <CertificationItem key={item.key} item={item} entry={draft[item.key]} ctx={ctx} canEdit={canEdit}
            source={draft[item.key].value && draft[item.key].value === ctx.prefill[item.key].value ? source[item.key] : undefined}
            onChange={(entry) => change(item.key, entry)} />
        ))}
      </ol>
      <p className="muted small">
        {msg("certificationDraft.theCertifyingStatementSignatureAndDateAre")}
      </p>
    </div>
  );
}
