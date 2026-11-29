import type { ReadResult } from "../api/types";

/** Index literal page lines only in a saved reading with explicit source and capture-date markers on that same page. */
export function websiteLines(reading: ReadResult) {
  return reading.fragments.flatMap((fragment, f) => {
    if (fragment.locator.kind !== "page") return [];
    const page = fragment.locator.page;
    const lines = fragment.text.split(/\r?\n/);
    const urls = lines.filter(x => /^\s*Source URL:\s*https?:\/\/[^\s]+\s*$/i.test(x));
    const dates = lines.filter(x => /^\s*Captured:\s*\d{4}-\d{2}-\d{2}\s*$/i.test(x));
    if (urls.length !== 1 || dates.length !== 1) return [];
    const captured = dates[0].slice(dates[0].indexOf(":") + 1).trim();
    const stamp = new Date(captured + "T00:00:00Z");
    if (!Number.isFinite(stamp.getTime()) || stamp.toISOString().slice(0, 10) !== captured) return [];
    return lines.flatMap((s, i) => !s.trim() || s === urls[0] || s === dates[0] ? [] :
      [{ index: `${f + 1}:${i + 1}`, page, quote: s, url: urls[0].slice(urls[0].indexOf(":") + 1).trim(),
        captured }]);
  });
}
