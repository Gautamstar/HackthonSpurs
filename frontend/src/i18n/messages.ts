import en from "./en.json";
import { ES_MESSAGES as es } from "./es";
import fr from "./fr.json";
import { getLanguage, type Language } from "./locale";

export type MessageKey = keyof typeof en;
const catalogs: Record<Language, Record<MessageKey, string>> = { en, es, fr };

/** Render the localized template for key, inserting plain text values without interpreting markup. */
export function t(key: MessageKey, ...values: (string | number)[]): string {
  return catalogs[getLanguage()][key].replace(/\{(\d+)\}/g, (_, index: string) => String(values[Number(index)]));
}
