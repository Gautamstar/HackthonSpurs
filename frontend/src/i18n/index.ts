import { setLanguage, useLanguage, type Language } from "./locale";
import { t } from "./messages";

export type Lang = Language;
export type { MessageKey } from "./messages";

/** Subscribe new workspace controls to the same per-account locale and API language. */
export function useLang() {
  return { lang: useLanguage(), setLang: setLanguage, t };
}
