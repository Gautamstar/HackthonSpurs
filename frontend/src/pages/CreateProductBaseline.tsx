import { useState, type FormEvent } from "react";
import { comparisonFields, createProductLine, productLineHref } from "../api/productLines";
import type { CreateProductLine, ProductIdentity, ProductSource, ProductValue } from "../api/productLines";
import { useProductWrite } from "../data/useProductWrite";
import { t } from "../i18n/messages";
import { ProductSourcePicker } from "./ProductSourcePicker";
import { ProductWriteNotice } from "./ProductWriteNotice";

const requiredIdentity = ["productId", "lineId", "partId"] as const;
const optionalIdentity = ["lotId", "supplierId"] as const;

/** Enter a manual baseline or select an explicitly reviewed workbook row inside the workspace. */
export function CreateProductBaseline({ onClose }: { onClose: () => void }) {
  const [basis, setBasis] = useState<"manual" | "workbook">("manual");
  const [source, setSource] = useState<ProductSource>();
  const write = useProductWrite(createProductLine, (line) => { window.location.hash = productLineHref(line.id); });

  /** Read the current form into a single validated create request, without populating defaults from the fixture. */
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (write.busy || write.pending) return;
    const data = new FormData(event.currentTarget);
    /** Get a trimmed string value for the named form field. */
    const text = (field: string) => String(data.get(field) ?? "").trim();
    const reason = text("reason");
    if (!reason) return;
    const input: CreateProductLine = { reason, operationId: crypto.randomUUID() };
    if (basis === "workbook") {
      if (!source) return;
      input.source = source;
    } else {
      if (requiredIdentity.some((field) => !text(field))) return;
      const identity: ProductIdentity = { productId: text("productId"), lineId: text("lineId"), partId: text("partId") };
      for (const field of optionalIdentity) if (text(field)) identity[field] = text(field);
      const values: ProductValue[] = comparisonFields.flatMap((field) => {
        const value = text(field);
        return value ? [{ field, value }] : [];
      });
      input.identity = identity;
      input.values = values;
    }
    void write.submit(input);
  }

  const pending = write.pending;
  return <section className="panel private-proof">
    <h2>{t("privateProduct.createBaseline")}</h2>
    <form className="private-proof__form" onSubmit={submit}>
      <fieldset disabled={write.busy || Boolean(pending)}>
        <label>{t("privateProduct.basis")}
          <select aria-label={t("privateProduct.basis")} value={basis} onChange={(event) => {
            setBasis(event.target.value === "workbook" ? "workbook" : "manual");
            setSource(undefined);
          }}>
            <option value="manual">{t("privateProduct.basis.manual")}</option>
            <option value="workbook">{t("privateProduct.basis.workbook")}</option>
          </select>
        </label>
        {basis === "manual" ? <div className="private-proof__fields">
          {[...requiredIdentity, ...optionalIdentity, ...comparisonFields].map((field) => <label key={field}>
            {t(`receiptReview.field.${field}`)}
            <input name={field} required={field === "productId" || field === "lineId" || field === "partId"}
              maxLength={64} autoComplete="off" pattern={field === "productId" || field === "lineId" || field === "partId" ? ".*\\S.*" : undefined} />
          </label>)}
        </div> : <ProductSourcePicker workbookOnly onSource={setSource} />}
        <label>{t("privateProduct.baselineReason")} <input name="reason" required maxLength={500} pattern=".*\S.*" /></label>
        <div className="private-proof__controls">
          <button className="btn btn--primary" type="submit" disabled={basis === "workbook" && !source}>
            {t("privateProduct.saveBaseline")}
          </button>
          <button className="btn" type="button" onClick={onClose}>{t("receiptReview.cancel")}</button>
        </div>
      </fieldset>
      <ProductWriteNotice busy={write.busy} error={write.error}
        retry={pending ? () => void write.submit(pending) : undefined} />
    </form>
  </section>;
}
