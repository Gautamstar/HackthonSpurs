import { UNMATCHED } from "../intake/company";
import { extract } from "../intake/extract";
import type { Scanned } from "../intake/scanned";
import { certificationsFor } from "./certs";
import { currentDocs } from "./current";
import { draftProblems } from "./draft";
import { passportItems } from "./items";
import { lotsFor } from "./lots";
import type { Product } from "./model";
import { engineeringDocs, MASS, productsIn, statements } from "./product";

/** Everything one product's passport says, from the uploads and the chosen lots. */
export function buildPassport(docs: Scanned[], product: Product, chosen: Record<string, string>, today: string) {
  const usable = currentDocs(docs);
  const makerIn = (productId: string) =>
    engineeringDocs(usable, productId).map((d) => d.item.supplier).filter((name) => name !== UNMATCHED);
  // The maker is the same company for every product, so another product's drawings can name it.
  const own = makerIn(product.id);
  const maker = own[0] ?? productsIn(usable).flatMap((p) => makerIn(p.id))[0];
  const companies = [...new Set([...(maker ? [maker] : []), ...own, ...product.rows.map((r) => r.supplier)])];
  // Read the documents again now that the product says which companies matter to it.
  const known = usable.map((d) => ({
    ...d, item: { ...extract(d.item.id, d.item.file, d.reading, { parts: [], companies }), file: d.item.file },
  }));
  const lots = lotsFor(known, product.rows);
  const certifications = certificationsFor(known, companies, today);
  const items = passportItems({ docs: usable, product, maker, lots, certifications, chosen });
  const draft = draftProblems(docs, product.id,
    { mass: statements(usable, product.id, MASS), lots, certifications, chosen });
  return { lots, items, draft };
}
