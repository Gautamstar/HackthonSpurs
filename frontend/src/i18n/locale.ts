import { useSyncExternalStore } from "react";

export const languages = ["en", "es", "fr"] as const;
export type Language = typeof languages[number];
const prefix = "origin-vault:language:";
const listeners = new Set<() => void>();
let account: string | undefined;
let language: Language = browserLanguage();

/** Resolve the preferred supported browser language without inheriting another user's choice. */
function browserLanguage(): Language {
  return navigator.languages.map((value) => value.toLowerCase().split("-")[0]).find(isLanguage) ?? "en";
}

/** Verify that candidate matches one of the bundled catalogs. */
export function isLanguage(candidate: unknown): candidate is Language {
  return languages.some((value) => value === candidate);
}

/** Read the stored preference for userId; inaccessible storage leaves browser defaults intact. */
function read(userId?: string): Language {
  try {
    const saved = userId && localStorage.getItem(prefix + userId);
    if (isLanguage(saved)) return saved;
  } catch { /* Private browsing can disable storage. */ }
  return browserLanguage();
}

/** Notify active views when next changes, without remounting controls. */
function apply(next: Language) {
  document.documentElement.lang = next;
  if (language === next) return;
  language = next;
  listeners.forEach((notify) => notify());
}

/** Switch to the verified userId, or browser language outside an authenticated workspace. */
export function selectLanguageAccount(userId?: string) {
  if (userId === account) return;
  account = userId;
  apply(read(account));
}

/** Apply the optional public link language without reading a private account or saving a preference. */
export function setPublicLanguage(value?: Language) {
  account = undefined;
  apply(value ?? browserLanguage());
}

/** Persist next for the current account only; keep the session usable if storage is blocked. */
export function setLanguage(next: Language) {
  if (!account) return;
  try { localStorage.setItem(prefix + account, next); } catch { /* Continue in memory. */ }
  apply(next);
}

/** Read the active language for a render or a new HTTP request. */
export function getLanguage(): Language { return language; }

/** Subscribe notify while a view is interested in language changes. */
function subscribe(notify: () => void) {
  listeners.add(notify);
  return () => { listeners.delete(notify); };
}

/** Subscribe the application root so changing language never resets the current React tree. */
export function useLanguage() {
  return useSyncExternalStore(subscribe, getLanguage);
}

window.addEventListener("storage", (event) => {
  if (account && (event.key === prefix + account || event.key === null)) apply(read(account));
});
document.documentElement.lang = language;
