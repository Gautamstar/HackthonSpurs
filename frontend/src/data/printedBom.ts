import type { DirectoryEntry } from "../api/evidenceDirectory";

/** Identify a BOM component explicitly published from this printed table, not a generic OCR source row. */
export function isPrintedComponent(entry: DirectoryEntry) {
  return entry.kind === "material" && entry.rowKey?.endsWith("/printed-bom-component") === true;
}
