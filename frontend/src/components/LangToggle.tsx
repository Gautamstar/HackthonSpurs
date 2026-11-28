import { useLang } from "../i18n";

/** Compact EN / FR switcher in the top bar. */
export function LangToggle() {
  const { lang, setLang } = useLang();

  return (
    <div className="lang-toggle" role="group" aria-label="Language">
      <button
        type="button"
        className={`lang-toggle__btn${lang === "en" ? " lang-toggle__btn--active" : ""}`}
        aria-pressed={lang === "en"}
        onClick={() => setLang("en")}
      >
        EN
      </button>
      <button
        type="button"
        className={`lang-toggle__btn${lang === "fr" ? " lang-toggle__btn--active" : ""}`}
        aria-pressed={lang === "fr"}
        onClick={() => setLang("fr")}
      >
        FR
      </button>
    </div>
  );
}
