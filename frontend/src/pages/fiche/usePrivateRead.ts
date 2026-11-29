import { useEffect, useState } from "react";
import { ApiError, getJson } from "../../api/client";

interface Snapshot<T> { url: string; data?: T; error?: string }

/** Cancel obsolete requests, suppress previous-source output, and optionally poll a pending publication. */
export function usePrivateRead<T>(url: string | null, pending?: (data: T) => boolean) {
  const [snapshot, setSnapshot] = useState<Snapshot<T>>();
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    if (!url) return;
    const controller = new AbortController();
    let timer: ReturnType<typeof setTimeout>;
    /** Re-read this mounted source; only a still-pending success schedules another bounded request. */
    async function read() {
      try {
        const data = await getJson<T>(url!, controller.signal);
        if (controller.signal.aborted) return;
        setSnapshot({ url: url!, data });
        if (pending?.(data)) timer = setTimeout(read, 2500);
      } catch (err) {
        if (!controller.signal.aborted)
          setSnapshot({ url: url!, error: err instanceof ApiError ? err.problem.code : "unknown_error" });
      }
    }
    void read();
    return () => { controller.abort(); clearTimeout(timer); };
  }, [url, attempt, pending]);
  return { ...(snapshot?.url === url ? snapshot : undefined), retry: () => setAttempt(n => n + 1) };
}
