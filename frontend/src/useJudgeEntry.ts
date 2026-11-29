import { useEffect, useRef, useState } from "react";
import { enterJudge, getJudgeWindow, type WorkspaceUser } from "./api/auth";
import { ApiError } from "./api/errors";

/** Offer public entry only to a guest while the server's configured window is open. */
export function useJudgeEntry(guest: boolean, accept: (user: WorkspaceUser) => void) {
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const pending = useRef(false);

  useEffect(() => {
    if (!guest) return;
    const controller = new AbortController();
    let timer: number | undefined;
    void getJudgeWindow(controller.signal).then((remaining) => {
      if (controller.signal.aborted) return;
      setOpen(remaining > 0);
      if (remaining > 0) timer = window.setTimeout(() => setOpen(false), remaining);
    }).catch(() => { if (!controller.signal.aborted) setOpen(false); });
    return () => { controller.abort(); window.clearTimeout(timer); };
  }, [guest]);

  /** Exchange one public click for the verified evaluation account. */
  async function enter() {
    if (!open || pending.current) return;
    pending.current = true;
    setBusy(true);
    setFailed(false);
    try {
      accept(await enterJudge());
    } catch (error) {
      if (error instanceof ApiError && error.problem.status === 401) setOpen(false);
      setFailed(true);
    } finally {
      pending.current = false;
      setBusy(false);
    }
  }

  return { open: guest && open, busy, failed, enter };
}
