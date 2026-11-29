import { useCallback, useMemo } from "react";
import { getDirectoryPage } from "../api/evidenceDirectory";
import { DEFAULT_DIRECTORY_FILTERS } from "../data/directoryNavigation";
import type { PassportAnchor } from "../data/dpp/anchor";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { Dpp } from "./Dpp";
import { ReadProblem } from "./fiche/ReadProblem";
import type { DraftPublication } from "./PrivatePassportQr";

/** Refuse a multi-revision sheet rather than passing merged revisions into the existing sheet-based DPP builder. */
export function DppScope({ anchor, publication }: { anchor: PassportAnchor; publication?: DraftPublication }) {
  const { documentId, sheet } = anchor;
  const ids = useMemo(() => [documentId], [documentId]);
  const read = useCallback((signal: AbortSignal) => getDirectoryPage("products", DEFAULT_DIRECTORY_FILTERS,
    { documentId, scopeKey: sheet }, undefined, signal, 2), [documentId, sheet]);
  const { state, reload } = usePrivateQuery(read);
  if (state.kind === "loading") return <p role="status">{t("fiche.loading")}</p>;
  if (state.kind === "error") return <ReadProblem code={state.code} retry={reload} />;
  const page = state.data;
  if (page.nextCursor || page.items.length > 1 || page.items.some(item => item.documentId !== documentId ||
    item.scopeKey !== sheet || item.fields.filter(f => f.field === "productId").some(f => f.literal?.trim() !== sheet)))
    return <p className="notice">{t("demoPassport.ambiguous")}</p>;
  return <Dpp receipts={ids} anchor={anchor} publication={publication} />;
}
