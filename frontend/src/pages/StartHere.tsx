import { useState } from "react";
import { startTour } from "../data/tourSteps";
import { t, type MessageKey } from "../i18n/messages";
import "./StartHere.css";

const HIDDEN_KEY = "origin-vault:start-here-hidden";

/** The path a first-time visitor follows, from raw documents to a passport a buyer can open. */
const STEPS: { href: string; title: MessageKey; body: MessageKey }[] = [
  { href: "#/documents", title: "start.upload.title", body: "start.upload.body" },
  { href: "#/problems", title: "start.problems.title", body: "start.problems.body" },
  { href: "#/review", title: "start.review.title", body: "start.review.body" },
  { href: "#/passports", title: "start.passport.title", body: "start.passport.body" },
];

/** Read whether this browser has hidden the guide. Blocked storage simply shows it. */
function readHidden() {
  try { return localStorage.getItem(HIDDEN_KEY) === "1"; } catch { return false; }
}

/** A short, numbered guide on the Workspace page for someone opening the app for the first time. */
export function StartHere() {
  const [hidden, setHidden] = useState(readHidden);
  const toggle = (next: boolean) => {
    setHidden(next);
    try { localStorage.setItem(HIDDEN_KEY, next ? "1" : "0"); } catch { /* It stays as chosen until reload. */ }
  };

  if (hidden) {
    return <p className="start__show"><button type="button" className="btn btn--sm btn--ghost" onClick={() => toggle(false)}>
      {t("start.showGuide")}</button></p>;
  }
  return (
    <section className="panel start" aria-labelledby="start-title">
      <div className="start__head">
        <h2 id="start-title">{t("start.title")}</h2>
        <div className="start__actions">
          <button type="button" className="btn btn--sm" onClick={startTour}>{t("start.tour")}</button>
          <button type="button" className="btn btn--sm btn--ghost" onClick={() => toggle(true)}>{t("start.hide")}</button>
        </div>
      </div>
      <p className="muted">{t("start.intro")}</p>
      <ol className="start__steps">
        {STEPS.map((step, index) => (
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
    </section>
  );
}
