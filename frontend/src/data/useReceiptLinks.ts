import { useCallback, useEffect, useState } from "react";
import { isReceiptId } from "./receiptRoutes";

const limit = 20;

/** Load only well-formed receipt bookmarks from the verified account's own storage key. */
function readLinks(key: string): string[] {
  try {
    const saved: unknown = JSON.parse(window.localStorage.getItem(key) ?? "[]");
    return Array.isArray(saved) ? saved.filter((id): id is string => typeof id === "string" && isReceiptId(id)).slice(0, limit) : [];
  } catch {
    return [];
  }
}

/** Remember verified receipt IDs per account for navigation only. No filenames, content or decisions are stored. */
export function useReceiptLinks(actorId: string, enabled: boolean) {
  const key = "origin-vault:receipt-links:" + actorId;
  const [ids, setIds] = useState(() => enabled ? readLinks(key) : []);
  useEffect(() => {
    // An empty list is saved too, so removing the last receipt survives a reload.
    if (!enabled) return;
    try { window.localStorage.setItem(key, JSON.stringify(ids)); } catch { /* in-memory navigation still works */ }
  }, [enabled, ids, key]);
  const remember = useCallback((receipt: string) => {
    if (!isReceiptId(receipt)) return;
    setIds((current) => {
      const id = receipt.toLowerCase();
      if (current[0] === id) return current;
      return [id, ...current.filter((entry) => entry !== id)].slice(0, limit);
    });
  }, []);
  /** Drop a receipt from this browser's list. The server keeps the document; it can be added back. */
  const forget = useCallback((receipt: string) => {
    const id = receipt.toLowerCase();
    setIds((current) => current.filter((entry) => entry !== id));
  }, []);
  return { ids, remember, forget };
}
