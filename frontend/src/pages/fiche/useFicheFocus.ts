import { useEffect, useRef } from "react";
import { previousComparisonFocus, previousComparisonLink, previousFicheLink, revealFicheLink } from "../../data/ficheNavigation";

/** Restore the exact prior link after asynchronous relationships load, without interrupting subsequent user interaction. */
export function useFicheFocus(route: string, ready: boolean, rowKey?: string) {
  const panel = useRef<HTMLElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    const root = panel.current;
    if (!ready || !root) return;
    const comparison = previousComparisonFocus();
    const wanted = typeof history.state?.ficheFocus === "string" ? history.state.ficheFocus : undefined;
    if (!comparison && !wanted) { if (rowKey) heading.current?.focus(); return; }
    /** Focus a link only when the same occurrence and local destination are present on this restored screen. */
    function restore() {
      if (comparison) {
        const citation = previousComparisonLink(root!, comparison);
        return !!citation && revealFicheLink(citation, root!);
      }
      const found = previousFicheLink(root!, wanted);
      if (found?.closest("details:not([open])")) return revealFicheLink(found, root!);
      if (found) { found.focus(); return true; }
      return false;
    }
    if (restore()) return;
    if (comparison) heading.current?.focus({ preventScroll: true });
    const observer = new MutationObserver(() => { if (restore()) observer.disconnect(); });
    observer.observe(root, { childList: true, subtree: true });
    const stop = () => observer.disconnect();
    window.addEventListener("pointerdown", stop, { once: true });
    window.addEventListener("keydown", stop, { once: true });
    return () => { stop(); window.removeEventListener("pointerdown", stop); window.removeEventListener("keydown", stop); };
  }, [route, ready, rowKey]);
  return { panel, heading };
}
