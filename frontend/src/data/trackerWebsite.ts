import type { ReadResult } from "../api/types";

/** Validate a transcribed public-web locator without requesting it or accepting embedded login credentials. */
function isWebAddress(value: string) {
  if (!/^https?:\/\/[^\s\\]+$/i.test(value)) return false;
  try {
    const url = new URL(value);
    return !!url.hostname && !url.username && !url.password;
  } catch { return false; }
}

/** Index literal lines only when their own page fragment has exactly one unambiguous source and calendar date. */
export function websiteLines(reading: ReadResult) {
  return reading.fragments.flatMap((fragment, f) => {
    if (fragment.locator.kind !== "page") return [];
    const page = fragment.locator.page;
    const lines = fragment.text.split(/\r?\n/);
    const urls = lines.filter(x => /^\s*Source\s+URL\s*:/i.test(x));
    const dates = lines.filter(x => /^\s*Captured\s*:/i.test(x));
    if (urls.length !== 1 || dates.length !== 1) return [];
    const url = urls[0].slice(urls[0].indexOf(":") + 1).trim();
    const captured = dates[0].slice(dates[0].indexOf(":") + 1).trim();
    if (!isWebAddress(url) || !/^\d{4}-\d{2}-\d{2}$/.test(captured)) return [];
    const stamp = new Date(captured + "T00:00:00Z");
    if (!Number.isFinite(stamp.getTime()) || stamp.toISOString().slice(0, 10) !== captured) return [];
    return lines.flatMap((s, i) => !s.trim() || s === urls[0] || s === dates[0] ? [] :
      [{ index: `${f + 1}:${i + 1}`, page, quote: s, url, captured }]);
  });
}
