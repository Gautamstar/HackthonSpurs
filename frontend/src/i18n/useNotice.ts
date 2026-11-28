import { useCallback, useState } from "react";

type RenderMessage = () => string;

/** Retain how to describe a notice, not text captured in the language of an earlier request. */
export function useNotice(): [string, (message: RenderMessage | null) => void] {
  const [render, setRender] = useState<RenderMessage | null>(null);
  const update = useCallback((message: RenderMessage | null) => setRender(() => message), []);
  return [render?.() ?? "", update];
}
