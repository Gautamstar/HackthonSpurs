import { useEffect, useMemo, useState } from "react";
import { getDocumentDetail } from "../../api/search";
import { useLanguage } from "../../i18n/locale";
import { t as msg } from "../../i18n/messages";
import { extract } from "./extract";
import { findIssues } from "./issues";
import { moneyAtStake } from "./money";
import { promiseIssues } from "./promiseIssues";
import { useReadings } from "./readings";
import type { Scanned } from "./scanned";
import { useToday } from "./useToday";
import { word } from "./words";

/** File names stored with the receipts. A receipt without one is shown by the start of its id. */
function useFileNames(ids: string[]) {
  const [names, setNames] = useState<Record<string, string>>({});
  useEffect(() => {
    const controller = new AbortController();
    for (const id of ids) {
      void getDocumentDetail(id, controller.signal).then(({ sourceName }) => {
        if (sourceName) setNames((n) => ({ ...n, [id]: sourceName }));
      }).catch(() => { /* The id label stays. */ });
    }
    return () => controller.abort();
  }, [ids]);
  return names;
}

/** Stored receipts with their readings and the values the text rules found, held in memory only. */
export function useScannedReceipts(ids: string[], manufacturer: string) {
  const records = useMemo(() => ids.map((id) => ({ id, name: "", addedAt: "" })), [ids]);
  const readings = useReadings(records);
  const names = useFileNames(ids);
  // Fallback names are worded here, so a language change has to rebuild them.
  const language = useLanguage();

  return useMemo(() => {
    const docs = ids.flatMap((id): Scanned[] => {
      const r = readings.get(id);
      if (r?.state !== "ready") return [];
      const known = { parts: [], companies: manufacturer ? [manufacturer] : [] };
      const item = extract(id, names[id] ?? "", r.result, known);
      // Without a stored file name, a receipt is called by what it is, plus the start of its id.
      const file = names[id] || msg("scan.unnamed", word(item.docType), id.slice(0, 4));
      return [{ item: { ...item, file }, reading: r.result }];
    });
    return {
      language,
      docs,
      read: docs.length,
      failed: ids.filter((id) => readings.get(id)?.state === "failed").length,
      total: ids.length,
    };
  }, [ids, readings, names, language, manufacturer]);
}

/**
 * Run the text rules over stored receipts. Nothing here is reviewed, saved or applied to product
 * records: the results only point a person to the words they should check.
 */
export function useReceiptScan(ids: string[], manufacturer: string) {
  const { docs, language, read, failed, total } = useScannedReceipts(ids, manufacturer);
  const today = useToday();

  return useMemo(() => {
    const context = { items: docs.map((d) => d.item), decisions: {}, secondReviewer: false, today };
    const issues = [
      ...findIssues({ ...context, bom: [], manufacturer }),
      ...promiseIssues({ ...context, docs }),
    ].sort((a, b) => a.severity.localeCompare(b.severity));
    // Nothing here is reviewed, which the page says once instead of on every finding.
    const all = issues.map((i, n) => ({ ...i, body: i.body.replace(` ${msg("intake.unchecked")}`, ""), code: `S${n + 1}` }));
    return {
      language,
      // Reading notes point at pages to check by hand; they are kept apart so they never outnumber real issues.
      findings: all.filter((f) => f.topic !== "Reading"),
      readingNotes: all.filter((f) => f.topic === "Reading"),
      money: moneyAtStake(docs),
      read,
      failed,
      total,
    };
  }, [docs, today, language, manufacturer, read, failed, total]);
}
