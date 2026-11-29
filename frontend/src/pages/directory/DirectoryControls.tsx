import { useState, type FormEvent } from "react";
import { DIRECTORY_SORTS, type DirectoryCollection, type DirectoryFilters, type DirectorySort } from "../../api/evidenceDirectory";
import { t } from "../../i18n/messages";
import { DEFAULT_DIRECTORY_FILTERS } from "../../data/directoryNavigation";
import { directoryKind } from "./presentation";

const DOC_KINDS = ["bill_of_materials", "supplier_declaration", "origin_certificate", "mixed_document", "document"];
const KIND_FILTERS: Partial<Record<DirectoryCollection, string[]>> = {
  documents: DOC_KINDS, certificates: ["supplier_declaration", "origin_certificate"],
  results: ["document_context", "material", "declaration", "source_row", "unmapped_reading"],
  exceptions: [...DOC_KINDS, "material", "declaration", "source_row", "unmapped_reading"],
};
const TERMINAL = ["available", "partial", "unclassified", "unavailable"] as const;
const STATUS_OPTIONS = {
  awaiting_reading: "directory.filter.waiting", awaiting_projection: "directory.filter.preparing",
  queued: "directory.filter.queued", processing: "directory.filter.processing", available: "directory.status.available",
  partial: "directory.filter.partial", unclassified: "directory.status.unclassified", unavailable: "directory.status.unavailable",
} as const;
const SORT_LABELS = {
  newest: "directory.sort.newest", oldest: "directory.sort.oldest", name: "directory.sort.name", "name-desc": "directory.sort.nameDesc",
} as const;

/** Offer server-supported search, type, status and sort controls for the current directory collection. */
export function DirectoryControls({ collection, initial, onApply }: {
  collection: DirectoryCollection; initial: DirectoryFilters; onApply: (filters: DirectoryFilters) => void;
}) {
  const [draft, setDraft] = useState(initial);
  const kinds = KIND_FILTERS[collection];
  const canClear = !!(draft.q || draft.status || draft.kind || draft.sort !== "newest");
  const statuses = collection === "documents" ?
    (["awaiting_reading", "awaiting_projection", "queued", "processing", ...TERMINAL] as const) : TERMINAL;

  /** Apply the entire search and filter tuple together so no old cursor is reused. */
  function apply(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    onApply({ ...draft, q: draft.q.trim() });
  }

  return <form className="directory__filters" data-kind-filter={!!kinds} role="search" aria-label={t("directory.searchTitle")} onSubmit={apply}>
    <label>{t("directory.search")}
      <input name="q" type="search" value={draft.q} maxLength={128}
        onChange={(e) => setDraft({ ...draft, q: e.target.value })} />
    </label>
    {kinds && <label>{t("directory.type")}
      <select name="kind" value={draft.kind} onChange={(e) => setDraft({ ...draft, kind: e.target.value })}>
        <option value="">{t("directory.allTypes")}</option>
        {kinds.map((kind) => <option key={kind} value={kind}>{directoryKind(kind)}</option>)}
      </select>
    </label>}
    <label>{t("directory.status")}
      <select name="status" value={draft.status} onChange={(e) => setDraft({ ...draft, status: e.target.value })}>
        <option value="">{t("directory.allStatuses")}</option>
        {statuses.map((status) => <option key={status} value={status}>{t(STATUS_OPTIONS[status])}</option>)}
      </select>
    </label>
    <label>{t("directory.sort")}
      <select name="sort" value={draft.sort} onChange={(e) => setDraft({ ...draft, sort: e.target.value as DirectorySort })}>
        {DIRECTORY_SORTS.map((sort) => <option key={sort} value={sort}>{t(SORT_LABELS[sort])}</option>)}
      </select>
    </label>
    <div className="directory__filter-actions">
      <button className="btn btn--primary" type="submit">{t("directory.apply")}</button>
      <button className="btn directory__clear" type="button" disabled={!canClear}
        onClick={() => { setDraft(DEFAULT_DIRECTORY_FILTERS); onApply(DEFAULT_DIRECTORY_FILTERS); }}>{t("directory.clear")}</button>
    </div>
  </form>;
}
