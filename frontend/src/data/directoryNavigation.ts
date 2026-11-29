import type { DirectoryCollection, DirectoryFilters, DirectoryScope } from "../api/evidenceDirectory";
import { isReceiptId } from "./receiptRoutes";

export interface DirectoryView {
  filters: DirectoryFilters;
  cursors: (string | undefined)[];
  page: number;
  focusId?: string;
}

export interface DirectoryOrigin {
  collection: DirectoryCollection;
  href: string;
}

export interface DirectoryNavigation {
  read(href: string, initial?: DirectoryFilters): DirectoryView;
  save(href: string, view: DirectoryView): void;
  link(receipt: string, origin: DirectoryOrigin): void;
  origin(receipt: string): DirectoryOrigin | undefined;
}

const VIEW_LIMIT = 20;
export const CURSOR_HISTORY_LIMIT = 50;
export const DEFAULT_DIRECTORY_FILTERS: DirectoryFilters = { q: "", kind: "", status: "", sort: "newest" };

/** Create an authenticated, mounted-workspace navigation cache; never persist queries or excerpts in browser storage. */
export function createDirectoryNavigation(): DirectoryNavigation {
  const views = new Map<string, DirectoryView>();
  const origins = new Map<string, DirectoryOrigin>();
  /** Store one association while bounding the number of recently used entries. */
  function store<T>(map: Map<string, T>, id: string, value: T) {
    map.delete(id);
    map.set(id, value);
    if (map.size > VIEW_LIMIT) {
      const first = map.keys().next().value;
      if (first !== undefined) map.delete(first);
    }
  }
  return {
    read: (href, initial = DEFAULT_DIRECTORY_FILTERS) => views.get(href) ?? { filters: initial, cursors: [undefined], page: 1 },
    save: (href, view) => store(views, href, view),
    link: (receipt, origin) => store(origins, receipt, origin),
    origin: (receipt) => origins.get(receipt),
  };
}

/** Connect a first-party directory route to an optional validated receipt and physical scope, never a return URL. */
export function directoryHref(collection: DirectoryCollection, scope?: DirectoryScope) {
  if (!scope) return "#/" + collection;
  const query = new URLSearchParams({ documentId: scope.documentId });
  if (scope.scopeKey) query.set("scopeKey", scope.scopeKey);
  return "#/" + collection + "?" + query;
}

/** Build the articles landing tab or its product revisions sibling with the same document scope. */
export function catalogHref(revisions: boolean, scope?: DirectoryScope) {
  const href = directoryHref("products", scope);
  return revisions ? href.replace("#/products", "#/products/revisions") : href;
}

/** Parse only recognized scope options; reject duplicate, missing, oversized or unsafe coordinates. */
export function parseDirectoryScope(query: string): DirectoryScope | undefined | false {
  const params = new URLSearchParams(query);
  if (params.size === 0) return undefined;
  const documentId = params.get("documentId") ?? "";
  const scopeKey = params.get("scopeKey");
  if ([...params.keys()].some((key) => key !== "documentId" && key !== "scopeKey") ||
      params.getAll("documentId").length !== 1 || params.getAll("scopeKey").length > 1 ||
      !isReceiptId(documentId) || documentId === "00000000-0000-0000-0000-000000000000" ||
      scopeKey !== null && (!scopeKey.trim() || new TextEncoder().encode(scopeKey).length > 256 ||
        Array.from(scopeKey).some(char => char.charCodeAt(0) < 32 || char.charCodeAt(0) === 127)))
    return false;
  return { documentId, scopeKey: scopeKey ?? undefined };
}
