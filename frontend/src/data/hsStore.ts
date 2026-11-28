import { useState } from "react";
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
}

/** Keep private confirmations inside the authenticated React tree; never persist evidence in browser storage. */
export function useConfirmedHsCodes() {
  const [items, setItems] = useState<ConfirmedHsCode[]>([]);

  /** Attach the advisory suggestion to productId for the current workspace session only. */
  function confirm(productId: string, suggestion: HsCodeSuggestion) {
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
    };
    setItems((previous) => [next, ...previous.filter((item) => item.key !== key)]);
  }

  /** Remove the current-session confirmation matching key. */
  function remove(key: string) {
    setItems((previous) => previous.filter((item) => item.key !== key));
  }

  return { items, confirm, remove };
}
