import { useEffect, useState } from "react";
import { ApiError } from "../api/client";

type QueryResult<T> = { kind: "loading" } | { kind: "ready"; data: T } | { kind: "error"; code: string };
type Read<T> = (signal: AbortSignal) => Promise<T>;

/** Read private data only for the current read function, with cancellation and explicit reloading. */
export function usePrivateQuery<T>(read: Read<T>) {
  const [version, setVersion] = useState(0);
  const [result, setResult] = useState<{ read: Read<T>; version: number; state: QueryResult<T> }>();

  useEffect(() => {
    const controller = new AbortController();
    void read(controller.signal).then((data) => {
      if (!controller.signal.aborted) setResult({ read, version, state: { kind: "ready", data } });
    }).catch((error: unknown) => {
      const code = error instanceof ApiError ? error.problem.code : "unknown_error";
      if (!controller.signal.aborted) setResult({ read, version, state: { kind: "error", code } });
    });
    return () => controller.abort();
  }, [read, version]);

  const state: QueryResult<T> = result && result.read === read && result.version === version
    ? result.state : { kind: "loading" };
  /** Refresh the active query without retaining stale private rows. */
  const reload = () => setVersion((current) => current + 1);

  return { state, reload };
}
