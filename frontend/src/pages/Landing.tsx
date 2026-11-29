import { useEffect, useRef, type ReactNode } from "react";
import { t, type MessageKey } from "../i18n/messages";
import { LogoIcon } from "../components/icons";
import { LangToggle } from "../components/LangToggle";
import { ThemeToggle } from "../components/ThemeToggle";
import { LandingProof } from "./LandingProof";
import "./Landing.css";

type Row = [MessageKey, MessageKey];

/** The path a supplier file takes, from upload to a value a person has approved. */
const STEPS: Row[] = [
  ["landing.step1", "landing.step1Body"],
  ["landing.step2", "landing.step2Body"],
  ["landing.step3", "landing.step3Body"],
  ["landing.step4", "landing.step4Body"],
];

/** What the workspace produces once evidence is reviewed. */
const OUTCOMES: Row[] = [
  ["landing.get1", "landing.get1Body"],
  ["landing.get2", "landing.get2Body"],
  ["landing.get3", "landing.get3Body"],
  ["landing.get4", "landing.get4Body"],
];

/** The limits the product keeps, stated as plainly as what it does. */
const LIMITS: Row[] = [
  ["landing.trust1", "landing.trust1Body"],
  ["landing.trust2", "landing.trust2Body"],
  ["landing.trust3", "landing.trust3Body"],
];

/**
 * One titled section of ruled rows, each a short term and the sentence that explains it.
 * @param id - Anchor for the section; its heading gets the same id with "-title".
 * @param title - Message key of the section heading.
 * @param rows - Term and explanation message keys, in reading order.
 * @param ordered - True when the rows are steps that happen in sequence.
 */
function Ruled({ id, title, rows, ordered = false }: { id: string; title: MessageKey; rows: Row[]; ordered?: boolean }) {
  const List = ordered ? "ol" : "ul";
  return (
    <section id={id} className="landing__ruled" aria-labelledby={id + "-title"}>
      <h2 id={id + "-title"} tabIndex={-1}>{t(title)}</h2>
      <List className="landing__rows">
        {rows.map(([term, body]) => (
          <li key={term}>
            <strong>{t(term)}</strong>
            <p>{t(body)}</p>
          </li>
        ))}
      </List>
    </section>
  );
}

/**
 * Explain the workspace and its limits for a visitor who chose the introduction.
 * @param onStart - Return to sign-in for the same workspace route.
 * @param judgeButton - Optional public evaluation action next to the workspace entry.
 * @param judgeProblem - Failure if public sign-in was rejected.
 * @param judgeBusy - Prevent switching forms during the evaluation request.
 */
export function Landing({ onStart, judgeButton, judgeProblem, judgeBusy }: {
  onStart: () => void; judgeButton?: ReactNode; judgeProblem?: ReactNode; judgeBusy?: boolean;
}) {
  const heading = useRef<HTMLHeadingElement>(null);
  const title = t("landing.docTitle");
  useEffect(() => { document.title = title; }, [title]);
  useEffect(() => { heading.current?.focus(); }, []);

  /** Focus and reveal the workflow explanation without replacing the workspace hash. */
  function showHow() {
    const sectionHeading = document.getElementById("landing-how-title");
    sectionHeading?.focus({ preventScroll: true });
    sectionHeading?.scrollIntoView({
      behavior: matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth", block: "start",
    });
  }

  return (
    <div className="landing">
      <header className="landing__bar">
        <p className="landing__brand"><LogoIcon size={20} /> Origin Vault</p>
        <div className="landing__bar-actions">
          <LangToggle visitOnly />
          <ThemeToggle />
          <button type="button" className="btn btn--sm" disabled={judgeBusy} onClick={onStart}>{t("landing.signIn")}</button>
        </div>
      </header>

      <main>
        <section className="landing__hero" aria-labelledby="landing-title">
          <div className="landing__intro">
            <h1 id="landing-title" ref={heading} tabIndex={-1}>{t("landing.headline")}</h1>
            <p className="landing__lead">{t("landing.lead")}</p>
            <div className="landing__ctas">
              <button type="button" className="btn btn--primary landing__cta" disabled={judgeBusy} onClick={onStart}>{t("landing.start")}</button>
              {judgeButton}
              <button type="button" className="landing__textlink" onClick={showHow}>{t("landing.how")}</button>
            </div>
            {judgeProblem}
          </div>
          <LandingProof />
        </section>

        <Ruled id="landing-how" title="landing.howTitle" rows={STEPS} ordered />
        <Ruled id="landing-get" title="landing.getTitle" rows={OUTCOMES} />
        <Ruled id="landing-limits" title="landing.trustTitle" rows={LIMITS} />

        <section className="landing__close" aria-label={t("landing.start")}>
          <p>{t("landing.ctaBody")}</p>
          <button type="button" className="btn btn--primary landing__cta" disabled={judgeBusy} onClick={onStart}>{t("landing.start")}</button>
        </section>
      </main>

      <footer className="landing__footer">{t("landing.footer")}</footer>
    </div>
  );
}
