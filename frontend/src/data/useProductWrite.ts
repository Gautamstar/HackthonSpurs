import { useEffect, useRef, useState } from "react";
import { ApiError } from "../api/client";

/** Send explicit product writes once and retain the exact input where delivery could not be confirmed. */
export function useProductWrite<T, R>(write: (input: T) => Promise<R>, onSaved: (result: R) => void) {
  const running = useRef(false);
  const mounted = useRef(false);
  const [pending, setPending] = useState<T>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<{ code: string; stale: boolean }>();

  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  /** Execute input once, reporting server rejection separately from ambiguous delivery. */
  async function submit(input: T) {
    if (running.current) return;
    running.current = true;
    setBusy(true);
    setError(undefined);
    try {
      const result = await write(input);
      if (!mounted.current) return;
      setPending(undefined);
      onSaved(result);
    } catch (err) {
      if (!mounted.current) return;
      const status = err instanceof ApiError ? err.problem.status : 0;
      setPending(status === 0 || status >= 500 ? input : undefined);
      setError({ code: err instanceof ApiError ? err.problem.code : "unknown_error", stale: status === 409 });
    } finally {
      running.current = false;
      if (mounted.current) setBusy(false);
    }
  }

  return { pending, busy, error, submit };
}
