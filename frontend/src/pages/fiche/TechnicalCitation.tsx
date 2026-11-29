import { containsCoordinate } from "../../data/technicalCoordinate";
import { useEffect, useRef } from "react";
import type { ReadResult } from "../../api/types";
import type { ObservationPage } from "../../api/observations";
import { observationsUrl } from "../../api/observations";
import { sourceContext } from "../../data/ficheSource";
import { locationText, type ReceiptLocator } from "../../data/receiptRoutes";
import { t } from "../../i18n/messages";
import { usePrivateRead } from "./usePrivateRead";
import { ReadProblem } from "./ReadProblem";

/** Focus a quoted CSV cell, transcript line, or projected visual band without converting geometry to text line numbers. */
export function TechnicalCitation({ result, locator, id }: { result: ReadResult; locator: ReceiptLocator; id: string }) {
  const context = sourceContext(id, new URLSearchParams(window.location.hash.split("?")[1]));
  const section = useRef<HTMLElement>(null);
  const selection = context?.selection;
  const fragment = context?.fragment ? result.fragments[context.fragment - 1] : undefined;
  const isPage = locator.kind === "page" && fragment?.locator.kind === "page" && fragment.locator.page === locator.page;
  const visual = isPage && !!context?.row && !context.line;
  const observed = usePrivateRead<ObservationPage>(visual && selection ?
    observationsUrl(id, selection.projectionVersion, selection.rowKey) : null);
  const texts: string[] = [];
  if (locator.kind === "csvCell") {
    const value = result.fragments.find(({ locator: l }) => l.kind === "csvCell" && l.row === locator.row && l.column === locator.column);
    if (value) texts.push(value.text);
    else if (containsCoordinate(result, locator)) texts.push(t("fiche.blank"));
  } else if (isPage && context?.line && !context.row) {
    const exact = fragment!.text.split(/\r\n|[\n\r]/)[context.line - 1];
    if (exact !== undefined) texts.push(exact);
  } else if (visual) {
    for (const row of observed.data?.items ?? []) for (const field of row.fields) for (const e of field.evidence)
      if (e.locator.kind === "page" && e.locator.page === locator.page && e.locator.fragment === context.fragment &&
        e.locator.row === context.row && !e.locator.line && !texts.includes(e.excerpt)) texts.push(e.excerpt);
  } else if (isPage && context?.fragment) texts.push(fragment!.text);
  const present = locator.kind === "csvCell" || locator.kind === "page" && Boolean(context?.fragment);
  const waiting = visual && !observed.data && !observed.error;
  useEffect(() => { if (present && !waiting) section.current?.focus(); }, [present, waiting, locator, result]);
  if (!present || waiting) return null;
  const qualifier = context?.line ? t("fiche.line", context.line) : context?.row ? t("fiche.band", context.row) : null;
  return <section ref={section} className="fiche-citation fiche-source-target" tabIndex={-1} aria-label={t("fiche.cited")}>
    <h3>{t("fiche.cited")} Â· {locationText(locator)}{qualifier && " Â· " + qualifier}</h3>
    {visual && <p>{t("fiche.bandNote")}</p>}
    {observed.error ? <ReadProblem code={observed.error} retry={observed.retry} /> : texts.length ?
      texts.map((txt, i) => <blockquote key={i}>{txt}</blockquote>) : <p>{t("fiche.unavailableLocation")}</p>}
  </section>;
}
