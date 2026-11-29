import { useEffect, useRef } from "react";
import { previousFicheLink } from "../../data/ficheNavigation";

/** Restore the exact prior link after asynchronous relationships load, without interrupting subsequent user interaction. */
export function useFicheFocus(route: string, ready: boolean, rowKey?: string) {
  const panel = useRef<HTMLElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    const root = panel.current;
    if (!ready || !root) return;
    const wanted = history.state?.ficheFocus;
    if (!wanted) { if (rowKey) heading.current?.focus(); return; }
    /** Focus a link only when the same occurrence and local destination are present on this restored screen. */
    function restore() {
      const found = previousFicheLink(root!, wanted);
      if (found) { found.focus(); return true; }
      return false;
    }
    if (restore()) return;
    const observer = new MutationObserver(() => { if (restore()) observer.disconnect(); });
    observer.observe(root, { childList: true, subtree: true });
    const stop = () => observer.disconnect();
    window.addEventListener("pointerdown", stop, { once: true });
    window.addEventListener("keydown", stop, { once: true });
    return () => { stop(); window.removeEventListener("pointerdown", stop); window.removeEventListener("keydown", stop); };
  }, [route, ready, rowKey]);
  return { panel, heading };
}
