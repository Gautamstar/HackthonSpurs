import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import { TOUR_EVENT, TOUR_STEPS } from "../data/tourSteps";
import { t as msg } from "../i18n/messages";
import "./Tour.css";

const GAP = 12;
const EDGE = 12;
const PHONE = 600;

interface Place { top: number; left: number; arrow: number; side: "above" | "below" | "center" | "docked"; ring?: DOMRect }

/** The first matching element that is actually on screen. */
function findTarget(selectors: string[]) {
  for (const s of selectors) {
    const el = Array.from(document.querySelectorAll<HTMLElement>(s)).find((e) => e.getClientRects().length > 0);
    if (el) return el;
  }
  return null;
}

/** Put the card below the target when it fits, otherwise above, kept inside the window. */
function place(target: HTMLElement | null, card: HTMLElement): Place {
  const w = card.offsetWidth, h = card.offsetHeight, vw = window.innerWidth, vh = window.innerHeight;
  if (!target) return { top: Math.max(EDGE, (vh - h) / 2), left: Math.max(EDGE, (vw - w) / 2), arrow: 0, side: "center" };
  const full = target.getBoundingClientRect();
  // On a phone the card docks at the bottom, where it covers the least, and the whole element is ringed.
  if (vw < PHONE) return { top: vh - h - EDGE, left: EDGE, arrow: 0, side: "docked", ring: full };
  // Point at the top of a tall element, where its heading is, rather than its middle.
  const tall = full.height > vh * 0.45;
  const r = tall ? new DOMRect(full.left, full.top, full.width, Math.min(full.height, 96)) : full;
  const below = r.bottom + GAP + h <= vh - EDGE || r.top - GAP - h < EDGE;
  const top = below ? Math.min(r.bottom + GAP, vh - h - EDGE) : r.top - GAP - h;
  const left = Math.min(Math.max(EDGE, r.left + r.width / 2 - w / 2), vw - w - EDGE);
  const arrow = Math.min(Math.max(16, r.left + r.width / 2 - left), w - 16);
  return { top, left, arrow, side: below ? "below" : "above", ring: r };
}

/** A step-by-step tour of tooltips that point at parts of the workspace. */
export function Tour({ userId }: { userId: string }) {
  const doneKey = "origin-vault:tour-done:" + userId;
  const [step, setStep] = useState<number | null>(null);
  const [target, setTarget] = useState<HTMLElement | null>(null);
  const [searching, setSearching] = useState(false);
  const [pos, setPos] = useState<Place>();
  const card = useRef<HTMLDivElement>(null);
  const returnFocus = useRef<Element | null>(null);

  const close = useCallback(() => {
    setStep(null);
    try { localStorage.setItem(doneKey, "1"); } catch { /* The tour may show again next time. */ }
    if (returnFocus.current instanceof HTMLElement) returnFocus.current.focus();
  }, [doneKey]);

  // Start from the top bar button, or once for an account that has never seen it.
  useEffect(() => {
    const start = () => { returnFocus.current = document.activeElement; setStep(0); };
    window.addEventListener(TOUR_EVENT, start);
    let seen = true;
    try { seen = localStorage.getItem(doneKey) === "1"; } catch { /* Storage blocked: do not insist. */ }
    if (!seen) start();
    return () => window.removeEventListener(TOUR_EVENT, start);
  }, [doneKey]);

  // Open the step's page, then wait briefly for its content to load.
  useEffect(() => {
    if (step === null) return;
    const s = TOUR_STEPS[step];
    if (window.location.hash.split("?")[0] !== s.route) window.location.hash = s.route;
    setTarget(null);
    setSearching(true);
    let tries = 0;
    const timer = window.setInterval(() => {
      const el = findTarget(s.targets);
      if (el || ++tries > 12) {
        window.clearInterval(timer);
        const tall = el && el.getBoundingClientRect().height > window.innerHeight * 0.45;
        el?.scrollIntoView({ block: tall || window.innerWidth < PHONE ? "start" : "center", behavior: "auto" });
        if (tall || window.innerWidth < PHONE) document.getElementById("main")?.scrollBy(0, -16);
        setTarget(el);
        setSearching(false);
      }
    }, 160);
    return () => window.clearInterval(timer);
  }, [step]);

  // Follow the target while the page scrolls, resizes or loads more content.
  useLayoutEffect(() => {
    if (step === null || !card.current) return;
    // While the page loads, keep the card visible in the middle instead of hiding it.
    if (searching) { setPos(place(null, card.current)); return; }
    let frame = 0;
    const update = () => {
      if (card.current) {
        const next = place(target, card.current);
        setPos((prev) => prev && JSON.stringify(prev) === JSON.stringify(next) ? prev : next);
      }
      frame = requestAnimationFrame(update);
    };
    update();
    card.current.focus({ preventScroll: true });
    return () => cancelAnimationFrame(frame);
  }, [step, target, searching]);

  if (step === null) return null;
  const s = TOUR_STEPS[step];
  const last = step === TOUR_STEPS.length - 1;
  const onKey = (e: React.KeyboardEvent) => {
    if (e.key === "Escape") close();
    else if (e.key === "ArrowRight" && !last) setStep(step + 1);
    else if (e.key === "ArrowLeft" && step > 0) setStep(step - 1);
  };

  return (
    <>
      {pos?.ring && !searching ? <div className="tour__ring" aria-hidden="true"
        style={{ top: pos.ring.top - 4, left: pos.ring.left - 4, width: pos.ring.width + 8, height: pos.ring.height + 8 }} /> : null}
      <div ref={card} className={`tour tour--${pos?.side ?? "center"}`} role="dialog" aria-modal="false"
        aria-labelledby="tour-title" aria-describedby="tour-body" tabIndex={-1} onKeyDown={onKey}
        style={{ top: pos?.top ?? -9999, left: pos?.left ?? -9999 }} aria-busy={searching}>
        {pos && (pos.side === "above" || pos.side === "below") ? <span className="tour__arrow" style={{ left: pos.arrow }} aria-hidden="true" /> : null}
        <p className="tour__count">{msg("tour.count", step + 1, TOUR_STEPS.length)}</p>
        <h2 id="tour-title" className="tour__title">{msg(s.title)}</h2>
        <p id="tour-body" className="tour__body">{msg(s.body)}</p>
        {!target && !searching ? <p className="tour__missing">{msg("tour.missing")}</p> : null}
        <div className="tour__actions">
          {last ? <span /> : <button type="button" className="btn btn--sm btn--ghost" onClick={close}>{msg("tour.skip")}</button>}
          <span className="tour__nav">
            {step > 0 ? <button type="button" className="btn btn--sm" onClick={() => setStep(step - 1)}>{msg("tour.back")}</button> : null}
            <button type="button" className="btn btn--sm btn--primary" onClick={() => last ? close() : setStep(step + 1)}>
              {msg(last ? "tour.done" : "tour.next")}
            </button>
          </span>
        </div>
      </div>
    </>
  );
}
