import type { ReactNode } from "react";
import { t as msg, type MessageKey } from "../i18n/messages";
import { ContextualDpp } from "./ContextualDpp";
import { parseReceiptBuyer } from "../data/dpp/receiptBuyer";
import { isReceiptId } from "../data/receiptRoutes";
import { ReceiptPassport } from "./ReceiptPassport";
import { ReceiptPassportList } from "./ReceiptPassportList";
import "./Problems.css";

const PAGES: [boolean, string, MessageKey][] = [
  [false, "#/passports", "scan.pageFound"],
  [true, "#/passports/sample", "scan.pageSample"],
];

/** Passports on a real workspace: one built from uploads, with the sample product kept apart. */
export function RealPassports({ address, sample }: { address: string; sample: ReactNode }) {
  const showSample = address === "sample";
  const raw = window.location.hash.split("?")[1] ?? "";
  const params = new URLSearchParams(raw);
  const buyer = params.has("view") ? parseReceiptBuyer(params) : undefined;
  return (
    <div className="pr">
      <header><h1>{msg("dpp.heading")}</h1></header>
      <nav className="pr__pages" aria-label={msg("dpp.heading")}>
        {PAGES.map(([id, href, label]) => (
          <a key={href} href={href} aria-current={id === showSample ? "page" : undefined}>{msg(label)}</a>
        ))}
      </nav>
      {showSample ? sample : isReceiptId(address) && (!raw || params.has("view")) ?
        <ReceiptPassport key={window.location.hash} id={address} buyer={buyer} invalidBuyer={params.has("view") && !buyer} /> : address ? <ContextualDpp key={window.location.hash} id={address}
          query={raw} /> : <ReceiptPassportList />}
    </div>
  );
}
