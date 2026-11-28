import { useCallback, useEffect, useState } from "react";
import { MESSAGES, type Lang, type MessageKey } from "./messages";

export type { Lang, MessageKey };

const KEY = "origin-vault-lang";
const SYNC_EVENT = "origin-vault:lang-changed";

function isLang(value: string | null | undefined): value is Lang {
  return value === "en" || value === "fr" || value === "es";
}

function detectInitialLang(): Lang {
  const hashQuery = window.location.hash.split("?")[1];
  if (hashQuery) {
    const param = new URLSearchParams(hashQuery).get("lang");
    if (isLang(param)) return param;
  }
  try {
    const stored = localStorage.getItem(KEY);
    if (isLang(stored)) return stored;
  } catch {
    // ignore storage errors
  }
  const nav = navigator.language?.toLowerCase() ?? "";
  if (nav.startsWith("fr")) return "fr";
  if (nav.startsWith("es")) return "es";
  return "en";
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
      if (isLang(detail)) setLangState(detail);
    };
    const onStorage = (e: StorageEvent) => {
      if (e.key === KEY && isLang(e.newValue)) {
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
