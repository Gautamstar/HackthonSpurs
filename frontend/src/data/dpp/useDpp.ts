import { useMemo, useState } from "react";
import { useLanguage } from "../../i18n/locale";
import { useScannedReceipts } from "../intake/useReceiptScan";
import { useToday } from "../intake/useToday";
import { anchoredProduct, type PassportAnchor } from "./anchor";
import { buildPassport } from "./build";
import type { PassportItem } from "./items";
import { isDraft, productsIn } from "./product";

/** What an approval covers. A new source, lot choice or status asks for approval again. */
const covered = (item: PassportItem) =>
  JSON.stringify([item.status, item.gap, item.facts.map((f) => [f.source.documentId, f.source.where, f.label, f.value])]);

/** Build a product passport from stored receipts. Choices stay in memory and nothing is saved. */
export function useDpp(ids: string[], anchor?: PassportAnchor) {
  const { docs, read, total, failed } = useScannedReceipts(ids, "");
  const today = useToday();
  const language = useLanguage();
  const [picked, setPicked] = useState("");
  const [chosen, setChosen] = useState<Record<string, string>>({});
  const [approvals, setApprovals] = useState<Record<string, string>>({});
  const products = useMemo(() => productsIn(docs), [docs]);
  // Without a choice, start with the product someone has already drafted a passport for.
  const drafted = products.find((p) => docs.some((d) => isDraft(d)
    && d.reading.fragments.some((f) => f.text.includes(p.id))));
  const product = anchor ? anchoredProduct(products, anchor) : products.find((p) => p.id === picked) ?? drafted ?? products[0];

  // A lot choice only counts for the product it was made on. Wording follows the language.
  const built = useMemo(() => product && { language, ...buildPassport(docs, product, chosen, today) },
    [docs, product, chosen, today, language]);

  const key = (item: PassportItem) => `${product?.id}/${item.id}`;
  return {
    read, total, failed, products, product, built, chosen,
    isApproved: (item: PassportItem) => approvals[key(item)] === covered(item),
    approve: (item: PassportItem, yes: boolean) =>
      setApprovals((a) => ({ ...a, [key(item)]: yes ? covered(item) : "" })),
    pickProduct: (id: string) => { setPicked(id); setChosen({}); },
    pickLot: (part: string, lot: string) => setChosen((c) => ({ ...c, [part]: lot })),
  };
}
