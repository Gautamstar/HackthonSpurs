import { useEffect } from "react";
import type { ReadResult } from "../api/types";
import { locationText } from "../data/receiptRoutes";
import { t as msg } from "../i18n/messages";

const escape = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

/** Match one word, treating straight and curly apostrophes as the same. */
const wordPattern = (word: string) => escape(word).replace(/['’]/g, "['’]");

/**
 * Find a quote in reading text, ignoring case and how OCR spaced, wrapped or split the words into
 * table cells. When a label and its value are not side by side, the value alone is pointed out.
 */
function findQuote(text: string, quote: string): { start: number; end: number } | undefined {
  const words = quote.trim().split(/\s+/).filter(Boolean);
  if (!words.length) return undefined;
  // Words may be separated by spaces, line breaks or the pipes and colons of a transcribed table.
  const whole = new RegExp(words.map(wordPattern).join("[\\s|:;·]+"), "i").exec(text);
  if (whole) return { start: whole.index, end: whole.index + whole[0].length };
  const value = [...words].reverse().find((w) => /\d/.test(w) && w.length >= 3);
  const part = value ? new RegExp(wordPattern(value), "i").exec(text) : null;
  return part ? { start: part.index, end: part.index + part[0].length } : undefined;
}

/** Show reading text with the cited words marked, or the text unchanged when they are not on it. */
export function Highlighted({ text, quote }: { text: string; quote?: string }) {
  const at = quote ? findQuote(text, quote) : undefined;
  if (!at) return <>{text}</>;
  return <>{text.slice(0, at.start)}<mark className="cited__mark">{text.slice(at.start, at.end)}</mark>{text.slice(at.end)}</>;
}

/**
 * Bring the cited words into view. Older OCR readings sit in a read-only transcript box, where the
 * words are selected; newer ones show each page as a paragraph with the words already marked.
 */
function selectInTranscript(page: number, quote: string) {
  const box = document.getElementById("ocr-transcript-page-" + page);
  if (!(box instanceof HTMLTextAreaElement)) {
    const paragraph = document.getElementById("reading-page-" + page);
    // The callout repeats the marked words, so its own mark is skipped.
    const mark = paragraph?.querySelector("mark.cited__mark")
      ?? [...document.querySelectorAll("mark.cited__mark")].find((m) => !m.closest(".cited"));
    paragraph?.focus({ preventScroll: true });
    mark?.scrollIntoView({ block: "center" });
    return;
  }
  const at = findQuote(box.value, quote);
  if (!at) return;
  box.focus({ preventScroll: true });
  box.setSelectionRange(at.start, at.end);
  const lineHeight = parseFloat(getComputedStyle(box).lineHeight) || 20;
  const line = box.value.slice(0, at.start).split("\n").length - 1;
  box.scrollTop = Math.max(0, (line - 2) * lineHeight);
  box.scrollIntoView({ block: "center" });
}

/**
 * Point out the text a finding was read from: the cited words and their page at the top of the
 * reading, and the same words selected in the transcript. Says so plainly when they cannot be found.
 */
export function CitedQuote({ quote, result, page }: { quote: string; result: ReadResult; page?: number }) {
  const fragments = result.fragments.map((f, index) => ({ f, index }));
  // Prefer the cited page, then any fragment that contains the words.
  const hit = fragments.find(({ f }) => (page === undefined || (f.locator.kind === "page" && f.locator.page === page))
    && findQuote(f.text, quote)) ?? fragments.find(({ f }) => findQuote(f.text, quote));
  const target = hit ? (hit.f.locator.kind === "page" ? hit.f.locator.page : hit.index) : undefined;

  useEffect(() => {
    if (target !== undefined) selectInTranscript(target, quote);
  }, [target, quote]);

  if (!hit) {
    return <div className="cited cited--missing" role="status">
      <p className="cited__label">{msg("cited.title")}</p>
      <p className="cited__quote">“{quote}”</p>
      <p className="muted small">{msg("cited.notFound")}</p>
    </div>;
  }
  const at = findQuote(hit.f.text, quote)!;
  // Show the whole line the words sit on, so the value is read in context.
  const lineStart = hit.f.text.lastIndexOf("\n", at.start - 1) + 1;
  const lineEnd = hit.f.text.indexOf("\n", at.end);
  const line = hit.f.text.slice(lineStart, lineEnd < 0 ? undefined : lineEnd);
  return <div className="cited" role="status">
    <p className="cited__label">{msg("cited.title")} · {locationText(hit.f.locator)}</p>
    <p className="cited__quote"><Highlighted text={line} quote={quote} /></p>
    {target !== undefined && <button type="button" className="btn btn--sm" onClick={() => selectInTranscript(target, quote)}>
      {msg("cited.show")}
    </button>}
  </div>;
}
