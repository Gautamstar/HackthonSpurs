import { getJson } from "./client";
import type { ObservedField, ObservedLocation } from "./observations";

export const DIRECTORY_COLLECTIONS = ["documents", "results", "products", "materials", "suppliers", "certificates", "exceptions"] as const;
export type DirectoryCollection = typeof DIRECTORY_COLLECTIONS[number];
export const DIRECTORY_SORTS = ["newest", "oldest", "name", "name-desc"] as const;
export type DirectorySort = typeof DIRECTORY_SORTS[number];

export interface DirectoryScope { documentId: string; scopeKey?: string }
export interface DirectoryFilters {
  q: string;
  kind: string;
  status: string;
  sort: DirectorySort;
}
export interface DirectoryEntry {
  id: string;
  documentId: string;
  projectionVersion: number | null;
  rowKey: string | null;
  scopeKey: string | null;
  kind: string;
  label: string | null;
  locator: ObservedLocation | null;
  readingState: string;
  status: string;
  mediaType: string;
  createdAt: string;
  scopeCount: number | null;
  issues: string[];
  fields: ObservedField[];
}

export interface DirectoryPage { items: DirectoryEntry[]; nextCursor: string | null }

/** Check whether a private route names one of the actual server directory collections. */
export function isDirectoryCollection(value: string): value is DirectoryCollection {
  return DIRECTORY_COLLECTIONS.some((collection) => collection === value);
}

/** Read one authorized server-filtered page at the requested limit, forwarding the opaque cursor unchanged. */
export function getDirectoryPage(collection: DirectoryCollection, filters: DirectoryFilters,
  scope?: DirectoryScope, cursor?: string, signal?: AbortSignal, limit = 25) {
  const query = new URLSearchParams({ sort: filters.sort, limit: String(limit) });
  if (filters.q) query.set("q", filters.q);
  if (filters.kind) query.set("kind", filters.kind);
  if (filters.status) query.set("status", filters.status);
  if (scope) {
    query.set("documentId", scope.documentId);
    if (scope.scopeKey) query.set("scopeKey", scope.scopeKey);
  }
  if (cursor) query.set("cursor", cursor);
  return getJson<DirectoryPage>("/api/workspace/evidence/" + collection + "?" + query, signal);
}
