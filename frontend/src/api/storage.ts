import { ApiError } from "./errors";
import type { Problem } from "./types";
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

async function readProblem(res: Response): Promise<Problem> {
  try {
    const body = (await res.json()) as Partial<Problem>;
    if (typeof body.code === "string") {
      return { status: res.status, code: body.code, title: body.title ?? "Storage request failed" };
    }
  } catch {
    // fallback below
  }
  return { status: res.status, code: "storage_error", title: `Storage request failed (${res.status})` };
}

export async function listBucketObjects(): Promise<BucketListResponse> {
  const res = await workspaceFetch("/api/storage/objects", { headers: { Accept: "application/json" } });
  if (!res.ok) throw new ApiError(await readProblem(res));
  return (await res.json()) as BucketListResponse;
}

export async function createSignedObjectUrl(name: string, expiresInSeconds = 600): Promise<SignedUrlResponse> {
  const res = await workspaceFetch(`/api/storage/objects/${encodeURIComponent(name)}/signed-url`, {
    method: "POST",
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify({ expiresInSeconds }),
  });
  if (!res.ok) throw new ApiError(await readProblem(res));
  return (await res.json()) as SignedUrlResponse;
}

export async function deleteBucketObject(name: string): Promise<void> {
  const res = await workspaceFetch(`/api/storage/objects/${encodeURIComponent(name)}`, { method: "DELETE" });
  if (!res.ok && res.status !== 204) throw new ApiError(await readProblem(res));
}

export function bucketObjectUrl(name: string, download = false): string {
  return `/api/storage/objects/${encodeURIComponent(name)}${download ? "?download=1" : ""}`;
}

export function documentOriginalUrl(id: string, download = false): string {
  return `/api/documents/${encodeURIComponent(id)}/original${download ? "?download=1" : ""}`;
}
