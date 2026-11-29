import { useLang, type Lang } from "../i18n";
import { setPublicLanguage } from "../i18n/locale";

const LANGS: { id: Lang; label: string }[] = [
  { id: "en", label: "EN" },
  { id: "fr", label: "FR" },
  { id: "es", label: "ES" },
];

/**
 * Compact EN / FR / ES switcher in the top bar. Before sign-in there is no account to save the
 * choice to, so public pages switch the language for this visit only.
 */
export function LangToggle({ visitOnly = false }: { visitOnly?: boolean }) {
  const { lang, setLang: saveLang, t } = useLang();
  const setLang = visitOnly ? (next: Lang) => setPublicLanguage(next) : saveLang;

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
