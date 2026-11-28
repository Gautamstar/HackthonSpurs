import { SOON_DAYS, type CertificateDate } from "../data/intake/certificates";
import { sourceHref } from "../data/sourceHref";

/** Plain wording and tone for the time a document has left. */
function timeLeft(days: number) {
  const count = `${Math.abs(days)} ${Math.abs(days) === 1 ? "day" : "days"}`;
  if (days < 0) return { text: `Expired ${count} ago`, tone: "high", next: "Request a current document" };
  if (days === 0) return { text: "Expires today", tone: "medium", next: "Request the renewal" };
  if (days <= SOON_DAYS) return { text: `Expires in ${count}`, tone: "medium", next: "Request the renewal" };
  return { text: `${count} left`, tone: "ok", next: "" };
}

/** The end dates stated by uploaded documents, soonest first. */
export function ProblemsDates({ certificates, canUpload }: { certificates: CertificateDate[]; canUpload: boolean }) {
  return (
    <section className="panel pr__panel" aria-labelledby="pr-dates">
      <h2 id="pr-dates">Document end dates</h2>
      {!certificates.length ? (
        <p className="muted">
          No end dates yet.{" "}
          {canUpload ? <><a href="#/documents">Upload a certificate</a> to track when it expires.</>
            : "An administrator can upload certificates to track."}
        </p>
      ) : (
        <table className="pr__table">
          <thead>
            <tr>
              <th scope="col">Document</th>
              <th scope="col">Ends</th>
              <th scope="col">Time left</th>
              <th scope="col">Source</th>
            </tr>
          </thead>
          <tbody>
            {certificates.map((c) => {
              const left = timeLeft(c.days);
              return (
                <tr key={c.id}>
                  <th scope="row">
                    {c.subject}
                    <span className="pr__sub">{c.company}</span>
                  </th>
                  <td data-label="Ends">
                    <span className="mono">{c.end}</span>
                    <span className="pr__sub">{c.approved ? "Date approved" : "Date not reviewed"}</span>
                  </td>
                  <td data-label="Time left">
                    <span className={`stamp pr__tone--${left.tone}`}>{left.text}</span>
                    {left.next ? <span className="pr__sub">{left.next}</span> : null}
                  </td>
                  <td data-label="Source">
                    <a href={sourceHref(c.source)} className="pr__file">{c.source.file}</a>
                    <span className="pr__sub">{c.source.where}</span>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
    </section>
  );
}
