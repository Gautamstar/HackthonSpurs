import { useCallback, useEffect, useState } from "react";
import type { HsCodeSuggestion } from "../api/types";

export interface ConfirmedHsCode {
  key: string;
  productId: string;
  code: string;
  description: string;
  relation: string;
  confidence: number;
  reasoning: string;
  documentId?: string;
  sourceName?: string;
  locator?: string;
  confirmedAt: string;
}

const STORAGE_KEY = "origin-vault.confirmed-hs-codes.v1";
const SYNC_EVENT = "origin-vault:hs-codes-updated";

function readStore(): ConfirmedHsCode[] {
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) return [];
    const parsed = JSON.parse(raw) as unknown;
    return Array.isArray(parsed) ? (parsed as ConfirmedHsCode[]) : [];
  } catch {
    return [];
  }
}

function writeStore(items: ConfirmedHsCode[]) {
  try {
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(items));
    window.dispatchEvent(new Event(SYNC_EVENT));
  } catch {
    // ignore storage quota errors
  }
}

export function useConfirmedHsCodes() {
  const [items, setItems] = useState<ConfirmedHsCode[]>(() => readStore());

  useEffect(() => {
    const sync = () => setItems(readStore());
    window.addEventListener(SYNC_EVENT, sync);
    window.addEventListener("storage", sync);
    return () => {
      window.removeEventListener(SYNC_EVENT, sync);
      window.removeEventListener("storage", sync);
    };
  }, []);

  const confirm = useCallback((productId: string, suggestion: HsCodeSuggestion) => {
    const key = `hs:${productId}:${suggestion.code}`;
    const primary = suggestion.sources[0];
    const next: ConfirmedHsCode = {
      key,
      productId,
      code: suggestion.code,
      description: suggestion.description,
      relation: suggestion.relation,
      confidence: suggestion.confidence,
      reasoning: suggestion.reasoning,
      documentId: primary?.documentId,
      sourceName: primary?.sourceName,
      locator: primary?.locator,
      confirmedAt: new Date().toISOString(),
    };
    writeStore([next, ...readStore().filter((i) => i.key !== key)]);
  }, []);

  const remove = useCallback((key: string) => {
    writeStore(readStore().filter((i) => i.key !== key));
  }, []);

  return { items, confirm, remove };
}
