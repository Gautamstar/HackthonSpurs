import { t as msg, type MessageKey } from "../../i18n/messages";
import { namedIn } from "../intake/company";
import type { Scanned } from "../intake/scanned";
import type { Certification } from "./certs";
import type { Fact, Lot, Product } from "./model";
import { ADDRESS, CUSTOMER_PART, DRAWING, FASTENERS, MASS, productsIn, statements } from "./product";

/** "incomplete" waits for a lot choice, so it cannot be approved yet. */
export type Status = "found" | "partial" | "incomplete" | "missing" | "conflict";

export interface PassportItem {
  id: string;
  title: MessageKey;
  status: Status;
  /** Answers, each with its source. */
  facts: (Fact & { label?: string })[];
  /** What is missing or doubtful, in plain words. */
  gap?: string;
}

export interface ItemContext {
  docs: Scanned[];
  product: Product;
  /** The company named on the engineering documents. */
  maker?: string;
  /** Lot chosen for each part; parts without a choice have no lot values. */
  chosen: Record<string, string>;
  lots: Lot[];
  certifications: Certification[];
}

/** An answer can be approved when it holds something and its sources agree. */
export const canApprove = (item: PassportItem) => item.status === "found" || item.status === "partial";

const once = (facts: Fact[]) => [...new Map(facts.map((f) => [`${f.value}|${f.source.file}`, f])).values()];
const plain = (value: string) => value.toLowerCase().replace(/rev|[\s:.]+/g, "");
/** One line for each different value, however many documents repeat it. */
const each = (facts: Fact[]) => facts.filter((f, i) => facts.findIndex((g) => plain(g.value) === plain(f.value)) === i);

function item(id: string, facts: PassportItem["facts"], gap?: string, status?: Status): PassportItem {
  return { id, title: `dpp.item.${id}` as MessageKey, facts, gap, status: status ?? (!facts.length ? "missing" : gap ? "partial" : "found") };
}

const distinct = (facts: Fact[]) => each(facts).length;

/** Values of one kind for the chosen lots, and what stands in the way of an answer. */
function fromLots(c: ItemContext, key: "recycled" | "carbon" | "cast") {
  const parts = [...new Set(c.lots.flatMap((l) => l.parts))];
  const facts: PassportItem["facts"] = [];
  const gaps: string[] = parts.length ? [] : [msg("dpp.noLots")];
  let conflict = false;
  let waiting = false;
  for (const part of parts) {
    const lot = c.lots.find((l) => l.id === c.chosen[part] && l.parts.includes(part));
    if (!lot) {
      waiting = true;
      gaps.push(msg("dpp.chooseLot", part));
    }
    else if (!lot[key].length) gaps.push(msg("dpp.lotSilent", lot.id));
    else {
      conflict ||= distinct(lot[key]) > 1;
      facts.push(...lot[key].map((f) => ({ ...f, label: msg("dpp.partLot", part, lot.id) })));
    }
  }
  const status: Status | undefined = conflict ? "conflict" : waiting ? "incomplete" : undefined;
  return { facts, gaps, status };
}

/** The twelve things an EU buyer asked for, each answered only as far as the documents go. */
export function passportItems(c: ItemContext): PassportItem[] {
  const { docs, product, maker } = c;
  const read = (pattern: RegExp, label?: string) => once(statements(docs, product.id, pattern)).map((f) => ({ ...f, label }));
  const drawing = each(read(DRAWING, msg("dpp.drawing")));
  const customer = each(read(CUSTOMER_PART, msg("dpp.customerPart")));
  // One company, one site: any current engineering document of the maker may state the address.
  const stated = read(ADDRESS, msg("dpp.site"));
  const address = stated.length ? stated : productsIn(docs)
    .flatMap((p) => statements(docs, p.id, ADDRESS)).map((f) => ({ ...f, label: msg("dpp.site") }));
  const mass = read(MASS);
  const massDiffers = new Set(mass.map((f) => Number.parseFloat(f.value.replace(",", ".")))).size > 1;
  const revisions = new Set(drawing.flatMap((f) => f.value.match(/rev:? ?([a-z0-9])$/i)?.[1].toUpperCase() ?? []));
  const suppliers = [...new Set(product.rows.map((r) => r.supplier))];
  const materials = product.rows.map((r) => ({ label: r.part, value: `${r.description}, ${r.quantity} ${r.unit}`, source: r.source }));
  const recycled = fromLots(c, "recycled");
  const carbon = fromLots(c, "carbon");
  const cast = fromLots(c, "cast");
  const origin = product.rows.map((r) => ({ label: r.part, value: msg("dpp.supplierOrigin", r.supplier, r.origin || "?"), source: r.source }));
  const certificates = c.certifications.map((x) => ({
    label: x.company,
    value: [x.standard, x.end && msg(x.expired ? "dpp.expired" : "dpp.validTo", x.end), x.limit && msg("dpp.limit", x.limit)].filter(Boolean).join(", "),
    source: x.source,
  }));
  const makerIso = c.certifications.some((x) => x.standard === "ISO 9001" && !x.expired && x.matched === maker);
  const fasteners = each(read(FASTENERS));
  const unlisted = suppliers.filter((s) => !c.certifications.some((x) => namedIn(s, x.company)));

  const items = [
    item("identifier", [...(maker ? [{ label: msg("dpp.partNumber"), value: product.id, source: product.rows[0].source }] : []), ...customer, ...drawing],
      revisions.size > 1 ? msg("dpp.revisionDiffers") : !drawing.length ? msg("dpp.noDrawing")
        : !customer.length ? msg("dpp.noCustomerPart") : undefined, revisions.size > 1 ? "conflict" : undefined),
    item("manufacturer", [...(maker && address.length ? [{ label: msg("dpp.legalName"), value: maker, source: address[0].source }] : []), ...address.slice(0, 1)],
      address.length ? undefined : msg("dpp.noAddress")),
    item("composition", materials, msg("dpp.noShares")),
    item("mass", mass, massDiffers ? msg("dpp.massDiffers") : undefined, massDiffers ? "conflict" : undefined),
    item("recycled", recycled.facts, [...recycled.gaps, msg("dpp.noSplit")].join(" "), recycled.status),
    item("carbon", carbon.facts, [...carbon.gaps, msg("dpp.noMethod")].join(" "), carbon.status),
    item("origin", [...origin, ...cast.facts.map((f) => ({ ...f, label: `${msg("dpp.castIn")} ${f.label}` }))],
      cast.gaps.join(" ") || undefined, cast.status),
    item("certifications", certificates, [makerIso ? "" : msg("dpp.noMakerIso"), unlisted.length ? msg("dpp.noCertFor", unlisted.join(", ")) : ""]
      .filter(Boolean).join(" ") || undefined),
    item("substances", [], msg("dpp.askSubstances", suppliers.join(", "))),
    item("repair", fasteners, fasteners.length ? msg("dpp.noRemovalSteps") : msg("dpp.noRepair")),
    item("recyclability", [], msg("dpp.noRecyclability")),
  ];
  const sources = new Map(items.flatMap((i) => i.facts.map((f) => [f.source.file, f.source] as const)));
  const evidence = [...sources].map(([file, source]) => ({ value: file, source }));
  return [...items, item("evidence", evidence, msg("dpp.evidenceCopies"))];
}
