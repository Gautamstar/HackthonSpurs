import { getLanguage } from "./locale";

/** Format a displayed quantity using the active language and the requested precision. */
export function decimal(quantity: number, digits: number) {
  return new Intl.NumberFormat(getLanguage(), { minimumFractionDigits: digits, maximumFractionDigits: digits }).format(quantity);
}
