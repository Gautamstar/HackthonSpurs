import { useEffect } from "react";
import type { Citation, Span } from "../data/citedReading";
import { locationText } from "../data/receiptRoutes";
import { t as msg } from "../i18n/messages";

/** Mark the span selected by the verified locator or show the text unchanged. */
export function Highlighted({ text, span }: { text: string; span?: Span }) {
  if (!span) return <>{text}</>;
  return <>{text.slice(0, span.start)}<mark className="cited__mark">{text.slice(span.start, span.end)}</mark>{text.slice(span.end)}</>;
}

/** Bring the marked or selected quote at this fragment index into view in the private reading. */
function selectInTranscript(index: number, { start, end }: Span) {
  const node = document.querySelector<HTMLElement>("[data-cited-fragment='" + index + "']");
  if (node instanceof HTMLTextAreaElement) {
    node.focus({ preventScroll: true });
    node.setSelectionRange(start, end);
    const lineHeight = parseFloat(getComputedStyle(node).lineHeight) || 20;
    const line = node.value.slice(0, start).split("\n").length - 1;
    node.scrollTop = Math.max(0, (line - 2) * lineHeight);
    node.scrollIntoView({ block: "center" });
  } else if (node) {
    node.focus({ preventScroll: true });
    node.querySelector("mark.cited__mark")?.scrollIntoView({ block: "center" });
  }
}

/** Point out an exact reading citation or indicate that the words cannot be found at that source. */
export function CitedQuote({ quote, citation }: { quote: string; citation?: Citation }) {
  useEffect(() => {
    if (citation) selectInTranscript(citation.index, citation.span);
  }, [citation]);
  if (!citation) return <div className="cited cited--missing" role="status">
    <p className="cited__label">{msg("cited.title")}</p>
    <p className="cited__quote">“{quote}”</p>
    <p className="muted small">{msg("cited.notFound")}</p>
  </div>;
  const { fragment, index, span } = citation;
  const start = fragment.text.lastIndexOf("\n", span.start - 1) + 1;
  const end = fragment.text.indexOf("\n", span.end);
  return <div className="cited" role="status">
    <p className="cited__label">{msg("cited.title")} · {locationText(fragment.locator)}</p>
    <p className="cited__quote"><Highlighted text={fragment.text.slice(start, end < 0 ? undefined : end)}
      span={{ start: span.start - start, end: span.end - start }} /></p>
    <button type="button" className="btn btn--sm" onClick={() => selectInTranscript(index, span)}>{msg("cited.show")}</button>
  </div>;
}
