import { useLayoutEffect, useRef, useState, type RefObject } from "react";

export type ReviewResult = "saved" | "newer" | "changed";
interface ReviewFeedback { buttonId: string; result: ReviewResult }

export interface CaseReviewNavigation {
  activeId?: string;
  feedback?: ReviewFeedback;
  activate: (buttonId: string) => void;
  cancel: (buttonId: string) => void;
  complete: (buttonId: string, result: ReviewResult) => void;
}

/** Keep one active claim across both operands and restore its exact activator after an authoritative case reload. */
export function useCaseReviewNavigation(ready: boolean, reload: () => void, title: RefObject<HTMLHeadingElement | null>): CaseReviewNavigation {
  const [activeId, setActiveId] = useState<string>();
  const [feedback, setFeedback] = useState<ReviewFeedback>();
  const returning = useRef<string | null>(null);

  /** Reopen only the original disclosure and focus its surviving claim button after a fresh read. */
  useLayoutEffect(() => {
    if (!ready || !returning.current) return;
    const button = document.getElementById(returning.current);
    returning.current = null;
    const disclosure = button?.closest("details");
    if (disclosure) disclosure.open = true;
    (button ?? title.current)?.focus();
  }, [ready, title]);

  return {
    activeId, feedback,
    activate: (buttonId) => {
      setFeedback(undefined);
      setActiveId(buttonId);
    },
    cancel: (buttonId) => {
      setActiveId(undefined);
      document.getElementById(buttonId)?.focus();
    },
    complete: (buttonId, result) => {
      returning.current = buttonId;
      setFeedback({ buttonId, result });
      setActiveId(undefined);
      // Remain focused without jumping away while the old case snapshot is withdrawn.
      title.current?.focus({ preventScroll: true });
      reload();
    },
  };
}
