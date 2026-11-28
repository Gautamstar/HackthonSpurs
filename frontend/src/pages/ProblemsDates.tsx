import { SOON_DAYS, type CertificateDate } from "../data/intake/certificates";
import { sourceHref } from "../data/sourceHref";
import { t as msg } from "../i18n/messages";

/** Plain wording and tone for the time a document has left. */
function timeLeft(days: number) {
  const n = Math.abs(days);
  const one = n === 1;
  if (days < 0) {
    return { text: msg(one ? "intake.expiredDayAgo" : "intake.expiredDaysAgo", n), tone: "high", next: msg("intake.requestCurrent") };
  }
  const next = msg("intake.requestRenewal");
  if (days === 0) return { text: msg("intake.expiresToday"), tone: "medium", next };
  if (days <= SOON_DAYS) return { text: msg(one ? "intake.expiresInDay" : "intake.expiresInDays", n), tone: "medium", next };
  return { text: msg(one ? "intake.dayLeft" : "intake.daysLeft", n), tone: "ok", next: "" };
}

/** The end dates stated by uploaded documents, soonest first. */
export function ProblemsDates({ certificates, canUpload }: { certificates: CertificateDate[]; canUpload: boolean }) {
  return (
    <section className="panel pr__panel" aria-labelledby="pr-dates">
      <h2 id="pr-dates">{msg("intake.documentEndDates")}</h2>
      {!certificates.length ? (
        <p className="muted">
          {msg("intake.noEndDates")}{" "}
          {canUpload ? <a href="#/documents">{msg("intake.uploadCertificate")}</a> : msg("intake.adminCanUpload")}
        </p>
      ) : (
        <table className="pr__table">
          <thead>
            <tr>
              <th scope="col">{msg("intake.document")}</th>
              <th scope="col">{msg("intake.ends")}</th>
              <th scope="col">{msg("intake.timeLeft")}</th>
              <th scope="col">{msg("bomTable.source")}</th>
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
                  <td data-label={msg("intake.ends")}>
                    <span className="mono">{c.end}</span>
                    <span className="pr__sub">{msg(c.approved ? "intake.dateApproved" : "intake.dateNotReviewed")}</span>
                  </td>
                  <td data-label={msg("intake.timeLeft")}>
                    <span className={`stamp pr__tone--${left.tone}`}>{left.text}</span>
                    {left.next ? <span className="pr__sub">{left.next}</span> : null}
                  </td>
                  <td data-label={msg("bomTable.source")}>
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
