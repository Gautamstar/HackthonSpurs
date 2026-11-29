import { useEffect } from "react";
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
      <h2 id={id + "-title"}>{t(title)}</h2>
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
 * The public introduction a signed-out visitor sees first: what Origin Vault does, how a file
 * becomes evidence, what it refuses to decide, and a way into the sign-in form.
 */
export function Landing({ onStart }: { onStart: () => void }) {
  useEffect(() => { document.title = t("landing.docTitle"); }, []);
  // The app routes on the hash, so this scrolls instead of following an in-page link.
  const showHow = () => document.getElementById("landing-how")?.scrollIntoView({
    behavior: matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth", block: "start",
  });

  return (
    <div className="landing">
      <header className="landing__bar">
        <p className="landing__brand"><LogoIcon size={20} /> Origin Vault</p>
        <div className="landing__bar-actions">
          <LangToggle visitOnly />
          <ThemeToggle />
          <button type="button" className="btn btn--sm" onClick={onStart}>{t("landing.signIn")}</button>
        </div>
      </header>

      <main>
        <section className="landing__hero" aria-labelledby="landing-title">
          <div className="landing__intro">
            <h1 id="landing-title">{t("landing.headline")}</h1>
            <p className="landing__lead">{t("landing.lead")}</p>
            <div className="landing__ctas">
              <button type="button" className="btn btn--primary landing__cta" onClick={onStart}>{t("landing.start")}</button>
              <button type="button" className="landing__textlink" onClick={showHow}>{t("landing.how")}</button>
            </div>
          </div>
          <LandingProof />
        </section>

        <Ruled id="landing-how" title="landing.howTitle" rows={STEPS} ordered />
        <Ruled id="landing-get" title="landing.getTitle" rows={OUTCOMES} />
        <Ruled id="landing-limits" title="landing.trustTitle" rows={LIMITS} />

        <section className="landing__close" aria-label={t("landing.start")}>
          <p>{t("landing.ctaBody")}</p>
          <button type="button" className="btn btn--primary landing__cta" onClick={onStart}>{t("landing.start")}</button>
        </section>
      </main>

      <footer className="landing__footer">{t("landing.footer")}</footer>
    </div>
  );
}
