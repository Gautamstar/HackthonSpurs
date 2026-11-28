import type { Lang } from "../i18n";

/** Build a synthetic preview link with the product ID, selected field indexes, lot visibility and language. */
export function publicPassportUrl(productId: string, sharedIdx: number[], lots: boolean, lang: Lang = "en") {
  const q = new URLSearchParams({ share: sharedIdx.join(","), lots: lots ? "1" : "0", lang });
  return `${window.location.origin}${window.location.pathname}#/p/${encodeURIComponent(productId)}?${q}`;
}
