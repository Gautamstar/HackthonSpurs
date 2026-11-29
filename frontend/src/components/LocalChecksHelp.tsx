import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import "./LocalChecksHelp.css";

/** Explain a personal-check action without performing it, including on touch-only devices. */
export function LocalChecksHelp({ label, text }: { label: string; text: string }) {
  const id = useId();
  const trigger = useRef<HTMLButtonElement>(null);
  const bubble = useRef<HTMLSpanElement>(null);
  const closeTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const [open, setOpen] = useState(false);
  const pinned = useRef(false);
  const [position, setPosition] = useState({ left: 0, top: 0 });

  /** Cancel a pending pointer-exit dismissal when moving between the trigger and the tip. */
  function keep() { clearTimeout(closeTimer.current); }

  /** Dismiss without moving focus or changing the adjacent document selection. */
  const close = useCallback(() => { clearTimeout(closeTimer.current); pinned.current = false; setOpen(false); }, []);

  /** Allow pointer travel across the gap; keep a pinned or keyboard-focused explanation visible. */
  function leave() {
    keep();
    if (!pinned.current && trigger.current !== document.activeElement)
      closeTimer.current = setTimeout(() => setOpen(false), 140);
  }

  useEffect(() => () => clearTimeout(closeTimer.current), []);
  useLayoutEffect(() => {
    if (!open) return;
    /** Place the tip inside the viewport even if the trigger is in a horizontally scrolling table. */
    function place() {
      const rect = trigger.current?.getBoundingClientRect();
      const tip = bubble.current?.getBoundingClientRect();
      if (!rect || !tip) return;
      const below = rect.bottom + 4;
      const left = Math.min(rect.left, document.documentElement.clientWidth - tip.width - 8);
      setPosition({ left: Math.max(8, left), top: below + tip.height <= window.innerHeight - 8 ?
        below : Math.max(8, rect.top - tip.height - 4) });
    }
    /** Escape dismisses a mouse-opened tip even when keyboard focus is elsewhere. */
    function escape(event: KeyboardEvent) { if (event.key === "Escape") close(); }
    /** A tap outside the help closes it without cancelling the target action. */
    function outside(event: PointerEvent) {
      if (event.target instanceof Node && !trigger.current?.contains(event.target) && !bubble.current?.contains(event.target)) close();
    }
    place();
    window.addEventListener("resize", place);
    document.addEventListener("scroll", place, true);
    document.addEventListener("keydown", escape);
    document.addEventListener("pointerdown", outside);
    return () => {
      window.removeEventListener("resize", place);
      document.removeEventListener("scroll", place, true);
      document.removeEventListener("keydown", escape);
      document.removeEventListener("pointerdown", outside);
    };
  }, [open, text, close]);
  return <>
    <button ref={trigger} className="local-checks-help" type="button" aria-label={label} aria-describedby={open ? id : undefined}
      onFocus={() => { keep(); setOpen(true); }} onBlur={close}
      onPointerEnter={event => { if (event.pointerType !== "touch") { keep(); setOpen(true); } }}
      onPointerLeave={leave} onClick={() => {
        if (pinned.current) close();
        else { keep(); pinned.current = true; setOpen(true); }
      }}>
      <svg viewBox="0 0 20 20" width="18" height="18" fill="none" stroke="currentColor" aria-hidden="true">
        <circle cx="10" cy="10" r="7.5" /><path d="M10 9v5m0-8v1" strokeWidth="1.6" />
      </svg>
    </button>
    {open && createPortal(<span ref={bubble} role="tooltip" id={id} className="local-checks-tip" style={position}
      onPointerEnter={keep} onPointerLeave={leave}>{text}</span>, document.body)}
  </>;
}
