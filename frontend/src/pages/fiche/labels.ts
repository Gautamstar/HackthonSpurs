import en from "../../i18n/en.json";
import { t, type MessageKey } from "../../i18n/messages";

/** Translate known observation terms, reusing existing reviewed field names without translating source literals. */
export function term(code: string) {
  for (const prefix of ["fiche.term.", "receiptReview.field.", "privateProduct.type."]) {
    const key = prefix + code;
    if (Object.prototype.hasOwnProperty.call(en, key)) return t(key as MessageKey);
  }
  return t("fiche.otherCode", code);
}

/** Name only formats identified by their stored media type, not an inferred original filename. */
export function formatLabel(media: string) {
  if (media === "application/pdf") return "PDF";
  if (media === "text/csv") return "CSV";
  if (media === "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet") return "XLSX";
  return media || t("fiche.unknownFormat");
}
