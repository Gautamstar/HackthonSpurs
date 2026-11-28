import { useCallback, useEffect, useState } from "react";
import { MESSAGES, type Lang, type MessageKey } from "./messages";

export type { Lang, MessageKey };

const KEY = "origin-vault-lang";
const SYNC_EVENT = "origin-vault:lang-changed";

function detectInitialLang(): Lang {
  const hashQuery = window.location.hash.split("?")[1];
  if (hashQuery) {
    const param = new URLSearchParams(hashQuery).get("lang");
    if (param === "fr" || param === "en") return param;
  }
  try {
    const stored = localStorage.getItem(KEY);
    if (stored === "fr" || stored === "en") return stored;
  } catch {
    // ignore storage errors
  }
  return navigator.language?.toLowerCase().startsWith("fr") ? "fr" : "en";
}

export function setAppLang(next: Lang) {
  document.documentElement.lang = next;
  try {
    localStorage.setItem(KEY, next);
  } catch {
    // ignore storage errors
  }
  window.dispatchEvent(new CustomEvent<Lang>(SYNC_EVENT, { detail: next }));
}

export function useLang() {
  const [lang, setLangState] = useState<Lang>(detectInitialLang);

  useEffect(() => {
    document.documentElement.lang = lang;
  }, [lang]);

  useEffect(() => {
    const onSync = (e: Event) => {
      const detail = (e as CustomEvent<Lang>).detail;
      if (detail === "en" || detail === "fr") setLangState(detail);
    };
    const onStorage = (e: StorageEvent) => {
      if (e.key === KEY && (e.newValue === "en" || e.newValue === "fr")) {
        setLangState(e.newValue);
      }
    };
    window.addEventListener(SYNC_EVENT, onSync);
    window.addEventListener("storage", onStorage);
    return () => {
      window.removeEventListener(SYNC_EVENT, onSync);
      window.removeEventListener("storage", onStorage);
    };
  }, []);

  const setLang = useCallback((next: Lang) => {
    setLangState(next);
    setAppLang(next);
  }, []);

  const t = useCallback((key: MessageKey) => MESSAGES[lang][key], [lang]);

  return { lang, setLang, t };
}
