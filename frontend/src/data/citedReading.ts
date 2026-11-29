import type { ReadResult } from "../api/types";

export interface Span { start: number; end: number }
export type Citation = { fragment: ReadResult["fragments"][number]; index: number; span: Span };

/** Escape cited words as literal text, treating straight and curly apostrophes as the same. */
function wordPattern(word: string) {
  return word.replace(/[.*+?^${}()|[\]\\]/g, "\\$&").replace(/['’]/g, "['’]");
}

/** Find the contiguous cited words, allowing whitespace and visible OCR table separators. */
function findQuote(text: string, quote: string): Span | undefined {
  const terms = quote.trim().split(/\s+/).filter(Boolean);
  if (!terms.length) return;
  const match = new RegExp(terms.map(wordPattern).join("[\\s|:;·]+"), "i").exec(text);
  return match ? { start: match.index, end: match.index + match[0].length } : undefined;
}

/** Locate one exact fragment on the requested page, never substituting another page or a numeric token. */
export function findCitation(result: ReadResult, quote: string, page?: number): Citation | undefined {
  const matches = result.fragments.flatMap((fragment, index) => {
    if (page !== undefined && (fragment.locator.kind !== "page" || fragment.locator.page !== page)) return [];
    const span = findQuote(fragment.text, quote);
    return span ? [{ fragment, index, span }] : [];
  });
  return matches.length === 1 ? matches[0] : undefined;
}
