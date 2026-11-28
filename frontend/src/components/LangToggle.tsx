import { useLang, type Lang } from "../i18n";

const LANGS: { id: Lang; label: string }[] = [
  { id: "en", label: "EN" },
  { id: "fr", label: "FR" },
  { id: "es", label: "ES" },
];

/** Compact EN / FR / ES switcher in the top bar. */
export function LangToggle() {
  const { lang, setLang, t } = useLang();

  return (
    <div className="lang-toggle" role="group" aria-label={t("topBar.quickLanguageSwitch")}>
      {LANGS.map(({ id, label }) => (
        <button
          key={id}
          type="button"
          className={`lang-toggle__btn${lang === id ? " lang-toggle__btn--active" : ""}`}
          aria-label={t(`language.${id}`)}
          aria-pressed={lang === id}
          onClick={() => setLang(id)}
        >
          {label}
        </button>
      ))}
    </div>
  );
}
