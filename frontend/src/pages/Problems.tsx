import { bucketOf, cad, neededDocument } from "../data/evidence";
import { SOON_DAYS, type CertificateDate } from "../data/intake/certificates";
import { sourceHref } from "../data/sourceHref";
import { t as msg } from "../i18n/messages";
import type { ReactNode } from "react";
import type { ProductEvidence } from "../data/types";
import { ProblemsDates } from "./ProblemsDates";
import "./Problems.css";

interface Props {
  product: ProductEvidence;
  certificates: CertificateDate[];
  /** Uploads that have no values yet, so nothing in them has been checked. */
  unread: number;
  canUpload: boolean;
  receiptPanel?: ReactNode;
}

const RANK = { high: 0, medium: 1 };

/** Everything still open for one product: dates first, then other problems, then parts lacking proof. */
export function Problems({ product, certificates, unread, canUpload, receiptPanel }: Props) {
  // Findings with a due date already appear in the dates table.
  const findings = product.findings.filter((f) => !f.due).sort((a, b) => RANK[a.severity] - RANK[b.severity]);
  const unproven = product.bom.filter((l) => bucketOf(l) === "unproven").sort((a, b) => b.costCad - a.costCad);
  const expired = certificates.filter((c) => c.days < 0);
  const soon = certificates.filter((c) => c.days >= 0 && c.days <= SOON_DAYS);
  /** Note under a date count when some of its dates have not been approved. */
  const unreviewed = (list: CertificateDate[]) => {
    const n = list.filter((c) => !c.approved).length;
    return n ? msg("intake.notReviewedCount", n) : "";
  };
  const counts = [
    { label: msg("intake.pastEndDates"), value: expired.length, tone: "high", note: unreviewed(expired) },
    { label: msg("intake.endingWithin", SOON_DAYS), value: soon.length, tone: "medium", note: unreviewed(soon) },
    { label: msg("intake.otherProblems"), value: findings.length, tone: findings[0]?.severity ?? "medium" },
    { label: msg("intake.partsWithoutProof"), value: unproven.length, tone: "high" },
  ];

  return (
    <div className="pr">
      <header>
        <h1>{msg("intake.openProblems")}</h1>
        {!receiptPanel && <p className="muted">
          {product.productId} {product.description}. {msg("intake.datesFromUploads")}
        </p>}
      </header>

      {receiptPanel}

      {unread ? (
        <p className="notice" role="status">
          {msg(unread === 1 ? "intake.oneUnchecked" : "intake.uncheckedUploads", unread)} <a href="#/review">{msg("intake.seeReviewQueue")}</a>
        </p>
      ) : null}

      <dl className="pr__counts">
        {counts.map((c) => (
          <div key={c.label} className={c.value ? `pr__tone--${c.tone}` : undefined}>
            <dt>
              {c.label}
              {c.note ? <span className="pr__sub">{c.note}</span> : null}
            </dt>
            <dd>{c.value}</dd>
          </div>
        ))}
      </dl>

      <ProblemsDates certificates={certificates} canUpload={canUpload} />

      <section className="panel pr__panel" aria-labelledby="pr-other">
        <h2 id="pr-other">{msg("intake.otherProblems")}</h2>
        {!findings.length ? <p className="muted">{msg("intake.noneFound")}</p> : (
          <ul className="pr__list">
            {findings.map((f) => (
              <li key={f.code}>
                <span className={`stamp pr__tone--${f.severity}`}>{msg(f.severity === "high" ? "intake.high" : "intake.medium")}</span>
                <h3>{f.title}</h3>
                <p>{f.body}</p>
                <p><strong>{msg("intake.nextStep")}</strong> {f.nextStep}</p>
                <p className="pr__sources small">
                  {[...new Map(f.sources.map((s) => [`${s.documentId ?? s.file}|${s.where}`, s])).entries()].map(([key, s]) => (
                    <a key={key} href={sourceHref(s)} className="pr__file">{s.file}, {s.where}</a>
                  ))}
                </p>
              </li>
            ))}
          </ul>
        )}
      </section>

      <section className="panel pr__panel" aria-labelledby="pr-parts">
        <h2 id="pr-parts">{msg("intake.partsWithoutCusma")}</h2>
        {!unproven.length ? <p className="muted">{msg("intake.everyPartCovered")}</p> : (
          <table className="pr__table">
            <thead>
              <tr>
                <th scope="col">{msg("intake.part")}</th>
                <th scope="col">{msg("bomTable.supplier")}</th>
                <th scope="col">{msg("intake.documentNeeded")}</th>
                <th scope="col" className="num">{msg("intake.costPerUnit")}</th>
              </tr>
            </thead>
            <tbody>
              {unproven.map((l) => (
                <tr key={l.componentId}>
                  <th scope="row">
                    <span className="mono">{l.componentId}</span>
                    <span className="pr__sub">{l.description}</span>
                  </th>
                  <td data-label={msg("bomTable.supplier")}>{l.supplier}</td>
                  <td data-label={msg("intake.documentNeeded")}>{neededDocument(l)}</td>
                  <td data-label={msg("intake.costPerUnit")} className="num">{cad(l.costCad)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </div>
  );
}
