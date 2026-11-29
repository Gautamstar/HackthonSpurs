import { startTour } from "../data/tourSteps";
import { t, type MessageKey } from "../i18n/messages";
import "./StartHere.css";

/** The path a first-time visitor follows, from raw documents to a passport a buyer can open. */
const STEPS: { href: string; title: MessageKey; body: MessageKey }[] = [
  { href: "#/documents?upload=1", title: "start.upload.title", body: "start.upload.body" },
  { href: "#/exceptions", title: "start.problems.title", body: "start.problems.body" },
  { href: "#/review", title: "start.review.title", body: "start.review.body" },
  { href: "#/passports", title: "start.passport.privateTitle", body: "start.passport.privateBody" },
];

/** Keep the guide secondary and link to the actual routes available to this role.
 * @param canUpload - Whether the current account may upload documents.
 */
export function StartHere({ canUpload }: { canUpload: boolean }) {
  const steps: typeof STEPS = canUpload ? STEPS : [
    { href: "#/documents", title: "directory.documents", body: "hybrid.inboxIntro" }, STEPS[1],
  ];
  return (
    <details className="panel start">
      <summary className="start__head">{t("start.title")}</summary>
      <p className="muted">{t("start.intro")}</p>
      <ol className="start__steps">
        {steps.map((step, index) => (
          <li key={step.href}>
            <a className="start__step" href={step.href}>
              <span className="start__num" aria-hidden="true">{index + 1}</span>
              <span>
                <strong>{t(step.title)}</strong>
                <span className="start__body">{t(step.body)}</span>
              </span>
            </a>
          </li>
        ))}
      </ol>
      <button type="button" className="btn btn--sm" onClick={(event) => startTour(event.currentTarget)}>{t("start.tour")}</button>
    </details>
  );
}
