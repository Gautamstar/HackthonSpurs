import { useState, type FormEvent } from "react";
import { linkProductSource, type LinkProductSource, type ProductSource } from "../api/productLines";
import { useProductWrite } from "../data/useProductWrite";
import { t } from "../i18n/messages";
import { ProductSourcePicker } from "./ProductSourcePicker";
import { ProductWriteNotice } from "./ProductWriteNotice";

/** Link a reviewed source row to one product id, keeping its versions and the human reason. */
export function ProductLinkForm({ id, close, reload }: { id: string; close: () => void; reload: () => void }) {
  const [source, setSource] = useState<ProductSource>();
  /** Post the supplied row snapshot for the current line. */
  const link = (input: LinkProductSource) => linkProductSource(id, input);
  const write = useProductWrite(link, () => { close(); reload(); });

  /** Send the selected source and typed reason once, without silently retrying conflicts. */
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!source || write.busy || write.pending || write.error?.stale) return;
    const reason = String(new FormData(event.currentTarget).get("reason") ?? "").trim();
    if (!reason) return;
    const limited = new FormData(event.currentTarget).has("uniquePartHsOnly");
    const blanket = new FormData(event.currentTarget).has("reviewedBlanketSupplier");
    void write.submit({ source, reason, ...(limited && { uniquePartHsOnly: true }),
      ...(blanket && { reviewedBlanketSupplier: true }), operationId: crypto.randomUUID() });
  }

  const pending = write.pending;
  return <section className="panel private-proof">
    <h3>{t("privateProduct.linkSource")}</h3>
    <form className="private-proof__form" onSubmit={submit}>
      <fieldset disabled={write.busy || Boolean(pending || write.error?.stale)}>
        <ProductSourcePicker workbookOnly={false} onSource={setSource} />
        <label>{t("privateProduct.linkReason")} <input name="reason" maxLength={500} required /></label>
        <div className="private-proof__controls">
          <button type="submit" className="btn btn--primary" disabled={!source}>{t("privateProduct.saveLink")}</button>
          <button type="button" className="btn" onClick={close}>{t("receiptReview.cancel")}</button>
        </div>
      </fieldset>
      <ProductWriteNotice busy={write.busy} error={write.error} reload={() => { close(); reload(); }}
        retry={pending ? () => void write.submit(pending) : undefined} />
    </form>
  </section>;
}
