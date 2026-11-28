import { bucketOf, cad, neededDocument } from "../data/evidence";
import { SOON_DAYS, type CertificateDate } from "../data/intake/certificates";
import { sourceHref } from "../data/sourceHref";
import type { ProductEvidence } from "../data/types";
import { ProblemsDates } from "./ProblemsDates";
import "./Problems.css";

interface Props {
  product: ProductEvidence;
  certificates: CertificateDate[];
  /** Uploads that have no values yet, so nothing in them has been checked. */
  unread: number;
  canUpload: boolean;
}

const RANK = { high: 0, medium: 1 };

/** Everything still open for one product: dates first, then other problems, then parts lacking proof. */
export function Problems({ product, certificates, unread, canUpload }: Props) {
  // Findings with a due date already appear in the dates table.
  const findings = product.findings.filter((f) => !f.due).sort((a, b) => RANK[a.severity] - RANK[b.severity]);
  const unproven = product.bom.filter((l) => bucketOf(l) === "unproven").sort((a, b) => b.costCad - a.costCad);
  const expired = certificates.filter((c) => c.days < 0);
  const soon = certificates.filter((c) => c.days >= 0 && c.days <= SOON_DAYS);
  /** Note under a date count when some of its dates have not been approved. */
  const unreviewed = (list: CertificateDate[]) => {
    const n = list.filter((c) => !c.approved).length;
    return n ? `${n} not reviewed` : "";
  };
  const counts = [
    { label: "Past end dates", value: expired.length, tone: "high", note: unreviewed(expired) },
    { label: `Ending within ${SOON_DAYS} days`, value: soon.length, tone: "medium", note: unreviewed(soon) },
    { label: "Other problems", value: findings.length, tone: findings[0]?.severity ?? "medium" },
    { label: "Parts without origin proof", value: unproven.length, tone: "high" },
  ];

  return (
    <div className="pr">
      <header>
        <h1>Open problems</h1>
        <p className="muted">
          {product.productId} {product.description}. End dates come from your uploads.
        </p>
      </header>

      {unread ? (
        <p className="notice" role="status">
          {unread} {unread === 1 ? "upload is" : "uploads are"} not checked yet. <a href="#/review">See the review queue</a>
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
        <h2 id="pr-other">Other problems</h2>
        {!findings.length ? <p className="muted">None found in the current records.</p> : (
          <ul className="pr__list">
            {findings.map((f) => (
              <li key={f.code}>
                <span className={`stamp pr__tone--${f.severity}`}>{f.severity === "high" ? "High" : "Medium"}</span>
                <h3>{f.title}</h3>
                <p>{f.body}</p>
                <p><strong>Next step:</strong> {f.nextStep}</p>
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
        <h2 id="pr-parts">Parts without proof of CUSMA origin</h2>
        {!unproven.length ? <p className="muted">Every part has proof or a stated outside origin.</p> : (
          <table className="pr__table">
            <thead>
              <tr>
                <th scope="col">Part</th>
                <th scope="col">Supplier</th>
                <th scope="col">Document needed</th>
                <th scope="col" className="num">Cost per unit</th>
              </tr>
            </thead>
            <tbody>
              {unproven.map((l) => (
                <tr key={l.componentId}>
                  <th scope="row">
                    <span className="mono">{l.componentId}</span>
                    <span className="pr__sub">{l.description}</span>
                  </th>
                  <td data-label="Supplier">{l.supplier}</td>
                  <td data-label="Document needed">{neededDocument(l)}</td>
                  <td data-label="Cost per unit" className="num">{cad(l.costCad)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </div>
  );
}
