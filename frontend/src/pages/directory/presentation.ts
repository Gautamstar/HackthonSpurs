import type { DirectoryCollection, DirectoryEntry } from "../../api/evidenceDirectory";
import type { ObservedLocation } from "../../api/observations";
import { describeProblem } from "../../api/client";
import { t, type MessageKey } from "../../i18n/messages";

export const DIR_KINDS = {
  document: "directory.kind.document", bill_of_materials: "directory.kind.bom", mixed_document: "directory.kind.mixed",
  product_revision: "directory.kind.revision", supplier_mention: "directory.kind.supplier",
  origin_certificate: "directory.kind.certificate", supplier_declaration: "directory.kind.declaration",
  document_context: "directory.kind.context", unmapped_reading: "directory.kind.issue",
  material: "directory.kind.material", declaration: "directory.kind.declarationScope", source_row: "directory.kind.source",
  header: "directory.kind.header",
} as const satisfies Record<string, MessageKey>;

const STATUS_KEYS = {
  awaiting_reading: "directory.status.waiting", awaiting_projection: "directory.status.preparing",
  queued: "directory.status.preparing", processing: "directory.status.preparing", available: "directory.status.available",
  partial: "directory.status.partial", unclassified: "directory.status.unclassified", unavailable: "directory.status.unavailable",
} as const satisfies Record<string, MessageKey>;

const ISSUE_KEYS = {
  missing_fields: "directory.issue.missing", unmapped_fields: "directory.issue.unmapped",
  unresolved_fields: "directory.issue.unresolved", ambiguous_columns: "directory.issue.columns",
  unclassified_row: "directory.issue.unclassified", invalid_publication: "directory.issue.invalid",
  projection_limit: "directory.issue.limit", hidden_sheet_not_read: "directory.issue.hidden",
  no_visible_rows: "directory.issue.empty", unsupported_reader: "directory.issue.unsupported",
  ocr_record_boundaries_unverified: "fiche.term.ocr_record_boundaries_unverified",
  unattributed_text: "directory.issue.unattributed", incomplete_or_unclassified_text: "directory.issue.incomplete",
  cost_basis_unavailable: "directory.issue.basis",
} as const satisfies Record<string, MessageKey>;

const MEDIA_LABELS: Record<string, string> = {
  "application/pdf": "PDF", "text/csv": "CSV", "text/plain": "TXT", "image/png": "PNG", "image/jpeg": "JPEG",
  "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet": "XLSX",
  "application/vnd.openxmlformats-officedocument.wordprocessingml.document": "DOCX",
  "application/vnd.openxmlformats-officedocument.presentationml.presentation": "PPTX",
};

/** Use a known format label for the media type rather than a guessed file name. */
export function directoryFormat(mediaType: string) {
  return Object.prototype.hasOwnProperty.call(MEDIA_LABELS, mediaType) ? MEDIA_LABELS[mediaType] : t("directory.unknownFormat");
}

/** Display the localized evidence kind, with no inference from its words. */
export function directoryKind(kind: string) {
  return t(Object.prototype.hasOwnProperty.call(DIR_KINDS, kind) ? DIR_KINDS[kind as keyof typeof DIR_KINDS] : "directory.kind.unknown");
}

/** Explain business status without promoting a technical completion into approval. */
export function directoryStatus(entry: DirectoryEntry) {
  if (entry.status === "awaiting_reading" && entry.readingState === "Processing") return t("directory.status.reading");
  return t(Object.prototype.hasOwnProperty.call(STATUS_KEYS, entry.status) ? STATUS_KEYS[entry.status as keyof typeof STATUS_KEYS] : "directory.status.unknown");
}

/** Show a known observation reason or the centralized message for a reading failure. */
export function directoryIssue(issue: string, readingState: string) {
  const key = Object.prototype.hasOwnProperty.call(ISSUE_KEYS, issue) ? ISSUE_KEYS[issue as keyof typeof ISSUE_KEYS] : undefined;
  return key ? t(key) : readingState === "Failed" ? describeProblem(issue) : t("directory.issue.unknown");
}

/** Use a printed label if present, otherwise the known type or a format-based fallback. */
export function directoryTitle(entry: DirectoryEntry, collection: DirectoryCollection) {
  if (entry.label?.trim()) return entry.label;
  if (collection === "documents" || entry.rowKey === null)
    return entry.kind === "document" ? t("directory.untitled", directoryFormat(entry.mediaType)) : directoryKind(entry.kind);
  return directoryKind(entry.kind);
}

/** Display the actual location; a transcript line or band is not a physical workbook row. */
export function directoryLocation(location: ObservedLocation) {
  if (location.kind === "cells" && location.sheet && location.range) return `${location.sheet} · ${location.range}`;
  if (location.kind === "sheet" && location.sheet) return location.sheet;
  if (location.kind === "csvCell" && location.row && location.column) return t("directory.location.csv", location.row, location.column);
  if (location.kind === "page" && location.page) {
    const page = t("directory.location.page", location.page);
    const within = [location.fragment ? t("directory.location.fragment", location.fragment) : "",
      location.line ? t("directory.location.line", location.line) : "",
      location.row ? t("directory.location.band", location.row) : ""].filter(Boolean).join(" · ");
    return within ? page + " · " + within : page;
  }
  return t("directory.location.unknown");
}
