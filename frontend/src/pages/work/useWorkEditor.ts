import { useCallback, useEffect, useRef, useState } from "react";
import { ApiError } from "../../api/errors";
import { readWorkContinuation, sameWorkTarget, saveWorkContinuation,
  type WorkContinuationView, type WorkOperation, type WorkTarget } from "../../api/workContinuation";

type EditorState =
  | { kind: "loading" | "saving" | "idle" | "saved" | "changed" }
  | { kind: "loadError" | "rejected"; code: string }
  | { kind: "uncertain"; operation: WorkOperation };

/** Keep one mounted editor's acknowledged GET head and exact pending operation, never in browser storage. */
export function useWorkEditor() {
  const [head, setHead] = useState<WorkContinuationView>();
  const [state, setState] = useState<EditorState>({ kind: "loading" });
  const request = useRef<AbortController | null>(null);

  /** Explicitly load the current saved state; no loading path submits an operation. */
  const reload = useCallback(async () => {
    if (request.current) return;
    const controller = new AbortController();
    request.current = controller;
    setHead(undefined);
    setState({ kind: "loading" });
    try {
      const current = await readWorkContinuation(controller.signal);
      if (controller.signal.aborted) return;
      setHead(current);
      setState({ kind: "idle" });
    } catch (error) {
      if (!controller.signal.aborted)
        setState({ kind: "loadError", code: error instanceof ApiError ? error.problem.code : "unknown_error" });
    } finally {
      if (request.current === controller) request.current = null;
    }
  }, []);

  useEffect(() => {
    void reload();
    return () => { request.current?.abort(); request.current = null; };
  }, [reload]);

  /** Run one exact request and get authoritative state even when replay returns an older acknowledgement. */
  async function submit(operation: WorkOperation) {
    if (request.current) return;
    const controller = new AbortController();
    request.current = controller;
    let acknowledged = false;
    setState({ kind: "saving" });
    try {
      await saveWorkContinuation(operation, controller.signal);
      acknowledged = true;
      if (controller.signal.aborted) return;
      const current = await readWorkContinuation(controller.signal);
      if (controller.signal.aborted) return;
      setHead(current);
      setState({ kind: current.state === "ready" && sameWorkTarget(current.target, operation.target) ? "saved" : "changed" });
    } catch (error) {
      if (controller.signal.aborted) return;
      // Acknowledged writes with an unreadable head are also uncertain for the UI, so the same operation can be replayed.
      if (!acknowledged && error instanceof ApiError && [400, 401, 403, 409, 413].includes(error.problem.status)) {
        setState({ kind: "rejected", code: error.problem.code });
      } else {
        setState({ kind: "uncertain", operation });
      }
    } finally {
      if (request.current === controller) request.current = null;
    }
  }

  /** Capture the last GET version and create a UUID only for a new, explicit save. */
  function save(target: WorkTarget) {
    if (!head || head.state === "read_only" || (state.kind !== "idle" && state.kind !== "saved")) return;
    if (sameWorkTarget(head.target, target)) return;
    void submit({ target, operationId: crypto.randomUUID(), expectedVersion: head.version });
  }

  /** Retry the identical uncertain request without rebasing it on the current version. */
  function retry() {
    if (state.kind === "uncertain") void submit(state.operation);
  }

  return { head, state, reload, save, retry };
}
