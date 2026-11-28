import { ApiError } from "./errors";
import { getJson, toProblem } from "./client";
import { workspaceFetch } from "./workspaceFetch";

export interface BucketObjectSummary {
  name: string;
  id?: string | null;
  size?: number | null;
  mimeType?: string | null;
  updatedAt?: string | null;
  createdAt?: string | null;
}

export interface BucketListResponse {
  configured: boolean;
  bucket: string;
  objects: BucketObjectSummary[];
}

export interface SignedUrlResponse {
  name: string;
  bucket: string;
  expiresInSeconds: number;
  signedUrl: string;
}

/** Read the separately configured administrator bucket; cancel when its view closes. */
export function listBucketObjects(signal?: AbortSignal): Promise<BucketListResponse> {
  return getJson("/api/storage/objects", signal);
}

/** Create an expiring link for the named object in the separate legacy bucket. */
export async function createSignedObjectUrl(name: string, expiresInSeconds = 600): Promise<SignedUrlResponse> {
  const res = await workspaceFetch(`/api/storage/objects/${encodeURIComponent(name)}/signed-url`, {
    method: "POST",
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify({ expiresInSeconds }),
  });
  if (!res.ok) throw new ApiError(await toProblem(res));
  return (await res.json()) as SignedUrlResponse;
}

/** Remove the named legacy bucket object; receipt originals are not addressed here. */
export async function deleteBucketObject(name: string): Promise<void> {
  const res = await workspaceFetch(`/api/storage/objects/${encodeURIComponent(name)}`, { method: "DELETE" });
  if (!res.ok && res.status !== 204) throw new ApiError(await toProblem(res));
}

/** Build a same-origin legacy bucket download link for the exact object name. */
export function bucketObjectUrl(name: string, download = false): string {
  return `/api/storage/objects/${encodeURIComponent(name)}${download ? "?download=1" : ""}`;
}

/** Build a same-origin receipt original link without exposing a storage object key. */
export function documentOriginalUrl(id: string, download = false): string {
  return `/api/documents/${encodeURIComponent(id)}/original${download ? "?download=1" : ""}`;
}
