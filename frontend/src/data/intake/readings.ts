import { useEffect, useSyncExternalStore } from "react";
import { api, ApiError } from "../../api/client";
import type { ReadResult } from "../../api/types";
import type { UploadRecord } from "./store";

export type Reading =
  | { state: "waiting" }
  | { state: "ready"; result: ReadResult }
  | { state: "failed"; reason: "failed" | "unavailable" };

// Held in memory only, so a reload fetches readings from the server again.
let cache: ReadonlyMap<string, Reading> = new Map();
const listeners = new Set<() => void>();
const busy = new Set<string>();
let session = 0;

/** Forget every reading, so another account never sees what this one fetched. */
export function clearReadings() {
  session += 1;
  busy.clear();
  cache = new Map();
  listeners.forEach((l) => l());
}

export function putReading(id: string, reading: Reading) {
  cache = new Map(cache).set(id, reading);
  listeners.forEach((l) => l());
}

const subscribe = (l: () => void) => {
  listeners.add(l);
  return () => listeners.delete(l);
};

async function fetchReading(id: string) {
  if (busy.has(id)) return;
  busy.add(id);
  const asked = session;
  /** Keep an answer only if the same account is still signed in. */
  const keep = (reading: Reading) => { if (asked === session) putReading(id, reading); };
  try {
    const { state } = await api.status(id);
    if (state === "Completed") keep({ state: "ready", result: (await api.result(id)).reading });
    else if (state === "Failed") keep({ state: "failed", reason: "failed" });
    else if (!cache.has(id)) keep({ state: "waiting" });
  } catch (err) {
    const status = err instanceof ApiError ? err.problem.status : 0;
    if (status >= 400 && status < 500 && status !== 409) {
      keep({ state: "failed", reason: "unavailable" });
    }
    // Other errors are temporary and are retried on the next round.
  } finally {
    busy.delete(id);
  }
}

/** Fetch the reading of each upload, checking again until every one has finished. */
export function useReadings(documents: UploadRecord[]) {
  const readings = useSyncExternalStore(subscribe, () => cache);
  useEffect(() => {
    const check = () => {
      const open = documents.filter((d) => {
        const r = cache.get(d.id);
        return !r || r.state === "waiting";
      });
      open.forEach((d) => void fetchReading(d.id));
      return open.length;
    };
    if (!check()) return;
    const timer = setInterval(() => { if (!check()) clearInterval(timer); }, 3000);
    return () => clearInterval(timer);
  }, [documents]);
  return readings;
}
