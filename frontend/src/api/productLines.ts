import type { TrackerOriginAuthorization } from "./trackerOriginAuthorization";
import { getJson, toProblem } from "./client";
import { ApiError } from "./errors";
import type { ReviewField, ReviewSource } from "./reviews";
import { workspaceFetch } from "./workspaceFetch";

export const comparisonFields = ["suggestedHs", "manufacturingOrigin", "declaredOrigin"] as const;
export type ComparisonField = typeof comparisonFields[number];
export type RelianceAction = "rely_on_source" | "keep_baseline" | "unresolved";
export type RelianceRestriction = "origin_type_unconfirmed" | "origin_validity_unconfirmed" | "source_expired" |
  "metadata_conflict" | "hs_basis_unconfirmed" | "source_not_current" | "source_scope_conflict" | "manual_baseline_uncited";

export interface ProductIdentity {
  productId: string;
  lineId: string;
  partId: string;
  lotId?: string | null;
  supplierId?: string | null;
}

export interface ProductValue {
  field: ReviewField;
  value: string;
  unit?: string | null;
  assertionId?: string | null;
  version?: number | null;
  source?: ReviewSource | null;
}

export interface ReviewedMetadataProof {
  field: "documentType" | "validFrom" | "validTo" | "documentDate";
  value: string;
  assertionId: string;
  version: number;
  source: ReviewSource;
}

export interface ProductSource {
  documentId: string;
  assertions: { assertionId: string; version: number }[];
}

export interface ProductLine {
  id: string;
  identity: ProductIdentity;
  basis: "manual" | "workbook";
  values: ProductValue[];
  source: ProductSource | null;
  reason: string;
  createdAt: string;
}

export interface ProductLink {
  location?: { sheet?: string; row?: number; headerRow?: number; page?: number } | null;
  reviewedBlanketSupplier?: boolean;
  uniquePartHsOnly?: boolean;
  id: string;
  reason: string;
  active: boolean;
  source: ProductSource;
  documentType: string | null;
  documentDate: string | null;
  validFrom?: string | null;
  certificate?: {
    eligibleForReliance: boolean;
    restriction: RelianceRestriction | null;
    reviewedProofs: ReviewedMetadataProof[];
  } | null;
  validTo: string | null;
}

export interface ProductEvidenceClaim {
  certificate?: ProductLink["certificate"];
  linkId: string;
  documentId: string;
  assertionId: string;
  version: number;
  value: string;
  unit?: string | null;
  source: ReviewSource;
  eligibleForReliance: boolean;
  restriction: RelianceRestriction | null;
  actorId: string;
  decidedAt: string;
}

export interface RelianceDecision {
  version: number;
  operationId: string;
  field: ComparisonField;
  revision: string;
  action: RelianceAction;
  reason: string;
  assertionId?: string | null;
  actorId: string;
  decidedAt: string;
  comparedBaseline?: ProductValue | null;
  comparedSources?: ProductEvidenceClaim[];
}

export interface ProductComparison {
  field: ComparisonField;
  status: "match" | "conflict" | "insufficient";
  revision: string;
  baseline: ProductValue | null;
  baselineEligibleForReliance: boolean;
  baselineRestriction: RelianceRestriction | null;
  sources: ProductEvidenceClaim[];
  decision: RelianceDecision | null;
  history: RelianceDecision[];
}

export interface ProductDetail {
  trackerOriginAuthorizations?: TrackerOriginAuthorization[];
  line: ProductLine;
  baselineActive: boolean;
  links: ProductLink[];
  comparisons: ProductComparison[];
}

export interface CreateProductLine {
  operationId: string;
  reason: string;
  identity?: ProductIdentity;
  values?: ProductValue[];
  source?: ProductSource;
}

export interface LinkProductSource {
  reviewedBlanketSupplier?: boolean;
  uniquePartHsOnly?: boolean;
  operationId: string;
  reason: string;
  source: ProductSource;
}

export interface SaveReliance {
  operationId: string;
  field: ComparisonField;
  revision: string;
  expectedVersion: number;
  action: RelianceAction;
  reason: string;
  assertionId?: string;
}

const base = "/api/product-lines";

/** Read one page of product lines with the private workspace session. */
export function getProductLines(offset: number, limit: number, signal: AbortSignal) {
  return getJson<ProductLine[]>(`${base}?offset=${offset}&limit=${limit}`, signal);
}

/** Read a product line and all available comparisons for its current source versions. */
export function getProductLine(id: string, signal: AbortSignal) {
  return getJson<ProductDetail>(`${base}/${encodeURIComponent(id)}`, signal);
}

/** Read the ascending audit page for the given line, field and exclusive lower version. */
export function getProductHistory(id: string, field: ComparisonField, afterVersion: number, limit: number,
  signal: AbortSignal) {
  const query = new URLSearchParams({ field, afterVersion: String(afterVersion), limit: String(limit) });
  return getJson<RelianceDecision[]>(`${base}/${encodeURIComponent(id)}/history?${query}`, signal);
}

/** Post an explicit private workspace operation, keeping API errors separate from a network failure. */
async function postProduct<T>(path: string, input: object) {
  const response = await workspaceFetch(path, {
    method: "POST",
    headers: { Accept: "application/json", "Content-Type": "application/json" },
    body: JSON.stringify(input),
  });
  if (!response.ok) throw new ApiError(await toProblem(response));
  return (await response.json()) as T;
}

/** Create a new product baseline from the provided administrator data or reviewed workbook row. */
export function createProductLine(input: CreateProductLine) {
  return postProduct<ProductLine>(base, input);
}

/** Link the exact reviewed assertions in input to the product line id. */
export function linkProductSource(id: string, input: LinkProductSource) {
  return postProduct<ProductDetail>(`${base}/${encodeURIComponent(id)}/links`, input);
}

/** Save one reliance action against the exact evidence revision and expected version in input. */
export function saveProductReliance(id: string, input: SaveReliance) {
  return postProduct<RelianceDecision>(`${base}/${encodeURIComponent(id)}/reliance`, input);
}

/** Link to a private durable product line rather than the synthetic product or a receipt route. */
export function productLineHref(id: string) {
  return "#/products/line/" + encodeURIComponent(id);
}
