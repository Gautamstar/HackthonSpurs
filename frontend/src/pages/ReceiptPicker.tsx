import { useState, type FormEvent } from "react";
import { isReceiptId, receiptHref } from "../data/receiptRoutes";
import { t } from "../i18n/messages";

/** Open a known workspace receipt without requiring any entries saved on this device. */
export function ReceiptPicker({ screen }: { screen: "review" | "products" | "problems" }) {
  const [input, setInput] = useState("");
  const [invalid, setInvalid] = useState(false);

  /** Validate the submitted ID before navigating to the matching screen. */
  function open(event: FormEvent) {
    event.preventDefault();
    const id = input.trim();
    if (!isReceiptId(id)) return setInvalid(true);
    window.location.hash = receiptHref(screen, id);
  }

  return <form className="receipt-review__picker" onSubmit={open}>
    <label>{t("receiptReview.receiptId")} <input required value={input} maxLength={36}
      autoCapitalize="none" autoComplete="off" spellCheck={false} onChange={(event) => {
        setInput(event.target.value);
        setInvalid(false);
      }} /></label>
    <button className="btn" type="submit">{t("receiptReview.openById")}</button>
    {invalid && <p role="alert">{t("documents.invalidDocumentLink")}</p>}
  </form>;
}
