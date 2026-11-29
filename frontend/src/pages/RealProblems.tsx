import type { ReactNode } from "react";
import { t as msg, type MessageKey } from "../i18n/messages";
import { ReceiptEvidencePanel } from "./ReceiptEvidencePanel";
import { ReceiptFindings } from "./ReceiptFindings";
import "./Problems.css";

type Page = "found" | "reviewed" | "sample";

const PAGES: [Page, string, MessageKey][] = [
  ["found", "#/problems", "scan.pageFound"],
  ["reviewed", "#/problems/reviewed", "scan.pageReviewed"],
  ["sample", "#/problems/sample", "scan.pageSample"],
];

/** Open problems on a real workspace, one kind of result per page so they are never confused. */
export function RealProblems({ address, receipts, manufacturer, canScan, sample, onForget }: {
  /** The part of the address after "problems": empty, "reviewed", "sample" or a receipt id. */
  address: string; receipts: string[]; manufacturer: string; canScan: boolean; sample: ReactNode;
  /** Take a document out of this browser's list, so it stops feeding these checks. */
  onForget?: (id: string) => void;
}) {
  // Readers cannot run the checks, so they start with reviewed evidence.
  const page: Page = address === "sample" ? "sample" : address || !canScan ? "reviewed" : "found";
  return (
    <div className="pr">
      <header><h1>{msg("intake.openProblems")}</h1></header>
      <nav className="pr__pages" aria-label={msg("intake.openProblems")}>
        {PAGES.filter(([id]) => canScan || id !== "found").map(([id, href, label]) => (
          <a key={id} href={href} aria-current={id === page ? "page" : undefined}>{msg(label)}</a>
        ))}
      </nav>
      {page === "found" ? <ReceiptFindings receipts={receipts} manufacturer={manufacturer} onForget={onForget} />
        : page === "reviewed"
          ? <ReceiptEvidencePanel receipt={address === "reviewed" ? "" : address} screen="problems" />
          : sample}
    </div>
  );
}
