import { decimal } from "../i18n/number";
import { t as msg, type MessageKey } from "../i18n/messages";
import { bucketOf } from "./evidence";
import type { ProductEvidence } from "./types";

// Items follow the minimum data elements of CUSMA Annex 5-A. The ninth, the signed and
// dated certifying statement, is completed on the exported draft rather than in the app.

export type ItemKey = "role" | "certifier" | "exporter" | "producer" | "importer" | "goods" | "criterion" | "period";
export type ItemStatus = "ready" | "review" | "missing";

export interface Entry {
  value: string;
  /** A person has checked this value. Any change clears it. */
  confirmed: boolean;
}

export type Draft = Record<ItemKey, Entry>;

export interface Option {
  value: string;
  /** Translated display label; value remains the stable draft representation. */
  label: MessageKey;
  /** Plain explanation shown under the menu once chosen. */
  detail?: MessageKey;
}

export interface ItemSpec {
  key: ItemKey;
  label: MessageKey;
  help: MessageKey;
  options?: Option[];
}

/** Facts from the product record that the checks compare against. */
export interface CertContext {
  productId: string;
  prefill: Draft;
  /** Components whose CUSMA origin is not proven, with their share of material cost. */
  unproven: { ids: string[]; pct: number };
  /** HS codes listed for components, which must not stand in for the finished good. */
  componentHs: Map<string, string>;
}

// Letters are for reference only; the treaty labels these paragraphs (a) to (d) of Article 4.2.
export const CRITERIA: Option[] = [
  { value: "A: wholly obtained or produced", label: "certification.aWhollyObtainedOrProduced", detail: "certification.article42AWhollyObtainedOr" },
  { value: "B: meets the product-specific rule", label: "certification.bMeetsTheProductSpecificRule", detail: "certification.article42BMadeInThe" },
  { value: "C: made only from originating materials", label: "certification.cMadeOnlyFromOriginatingMaterials", detail: "certification.article42CMadeInThe" },
  { value: "D: regional value content fallback", label: "certification.dRegionalValueContentFallback", detail: "certification.article42DNotForTextiles" },
];

export const ITEMS: ItemSpec[] = [
  { key: "role", label: "certification.whoIsCertifying", help: "certification.theImporterExporterOrProducer", options: [{ value: "Exporter", label: "certification.exporter" }, { value: "Producer", label: "certification.producer" }, { value: "Importer", label: "certification.importer" }] },
  { key: "certifier", label: "certification.certifierDetails", help: "certification.nameTitleAddressWithCountryPhoneAnd" },
  { key: "exporter", label: "certification.exporter", help: "certification.nameAddressWithCountryPhoneAndEmail" },
  { key: "producer", label: "certification.producer", help: "certification.nameAddressWithCountryPhoneAndEmailLabel" },
  { key: "importer", label: "certification.importer", help: "certification.theImporterOfRecordWhichMayNot" },
  { key: "goods", label: "certification.descriptionAndHSCode", help: "certification.describeTheGoodsAndIncludeThe6" },
  { key: "criterion", label: "certification.originCriterion", help: "certification.aQualifiedPersonChoosesThisTheApp", options: CRITERIA },
  { key: "period", label: "certification.shipmentsCovered", help: "certification.oneShipmentWithItsInvoiceNumberIf" },
];

export const SINGLE_SHIPMENT = "Single shipment";
const PLACEHOLDERS = /^(unknown|various)$/i;

/** Read the period entry: one shipment with an optional invoice number, or a blanket date range. */
export function parsePeriod(value: string) {
  if (value.startsWith(SINGLE_SHIPMENT)) return { kind: "single" as const, invoice: value.split(", invoice ")[1] ?? "" };
  if (value.includes(" to ")) {
    const [from = "", to = ""] = value.split(" to ");
    return { kind: "blanket" as const, from, to };
  }
  return { kind: "none" as const };
}

export function contextFor(product: ProductEvidence, manufacturer: string): CertContext {
  const total = product.bom.reduce((s, l) => s + l.costCad, 0);
  const open = product.bom.filter((l) => bucketOf(l) !== "evidenced_cusma");
  const openCost = open.reduce((s, l) => s + l.costCad, 0);
  return {
    productId: product.productId,
    prefill: newDraft(product, manufacturer),
    unproven: { ids: open.map((l) => l.componentId), pct: total ? (openCost / total) * 100 : 0 },
    componentHs: new Map(product.bom.map((l) => [l.suggestedHs.replace(".", ""), l.componentId])),
  };
}

/** Start a draft, prefilling only what the product record states. Prefilled values still need confirmation. */
export function newDraft(product: ProductEvidence, manufacturer: string): Draft {
  const draft = Object.fromEntries(ITEMS.map((i) => [i.key, { value: "", confirmed: false }])) as Draft;
  draft.producer.value = manufacturer;
  draft.importer.value = product.customer;
  draft.goods.value = `${product.productId} ${product.description}`;
  return draft;
}

/** Explain what blocks a value from being confirmed, or return an empty string. */
export function problemWith(key: ItemKey, value: string, ctx: CertContext) {
  if (!value.trim()) return msg("certification.enterAValueFirst");
  const isParty = key === "certifier" || key === "exporter" || key === "producer" || key === "importer";
  if (isParty && !PLACEHOLDERS.test(value.trim()) && value.trim() === ctx.prefill[key].value) {
    return msg("certification.onlyANameIsFilledInAdd");
  }
  if (key === "goods") {
    const hs = value.match(/(?:^|\D)(\d{4})\.?(\d{2})(?!\d)/);
    if (!hs) return msg("certification.addThe6DigitHSCodeOf");
    const part = ctx.componentHs.get(hs[1] + hs[2]);
    if (part) return msg("certification.1IsTheCodeListedForComponent", hs[1], hs[2], part);
  }
  if (key === "criterion" && value.startsWith("C:") && ctx.unproven.ids.length) {
    return msg("certification.criterionCNeedsEveryMaterialToBe", ctx.unproven.ids.join(", "), decimal(ctx.unproven.pct, 1));
  }
  if (key === "period") {
    const p = parsePeriod(value);
    if (p.kind === "none") return msg("certification.chooseOneShipmentOrABlanketPeriod");
    if (p.kind === "blanket") {
      if (!p.from || !p.to) return msg("certification.chooseBothDates");
      if (p.to < p.from) return msg("certification.theEndDateIsBeforeTheStart");
      const limit = new Date(`${p.from}T00:00:00Z`);
      limit.setUTCFullYear(limit.getUTCFullYear() + 1);
      if (new Date(`${p.to}T00:00:00Z`) >= limit) return msg("certification.aBlanketPeriodCannotExceed12Months");
    }
  }
  return "";
}

export function statusOf(key: ItemKey, entry: Entry, ctx: CertContext): ItemStatus {
  if (!entry.value.trim()) return "missing";
  return entry.confirmed && !problemWith(key, entry.value, ctx) ? "ready" : "review";
}

export function draftText(productId: string, draft: Draft) {
  const shown = (key: ItemKey) => {
    const v = draft[key].value;
    if (key === "period" && parsePeriod(v).kind === "single" && !v.includes(", invoice ")) return msg("certification.invoiceNumberUnknown", v);
    const choice = ITEMS.find((item) => item.key === key)?.options?.find((option) => option.value === v);
    if (key === "criterion" && choice?.detail) return msg(choice.detail).split(". ")[0] + ", " + msg(choice.label);
    return choice ? msg(choice.label) : v;
  };
  const lines = ITEMS.map((i, n) => `${n + 1}. ${msg(i.label)}\n${shown(i.key)}`);
  return [
    msg("certification.dRAFTCUSMACertificationOfOrigin", productId),
    msg("certification.notSignedNotADeterminationThatThe"),
    ...lines,
    msg("certification.9CertifyingStatementSignatureAndDateAdd"),
    msg("certification.keepThisCertificationAndItsSupportingRecords"),
  ].join("\n\n");
}

const storageKey = (productId: string) => `origin-vault:certification:${productId}`;

/** Load a saved draft, dropping choices that are no longer offered. */
export function loadDraft(ctx: CertContext): Draft {
  try {
    const raw = localStorage.getItem(storageKey(ctx.productId));
    if (!raw) return ctx.prefill;
    const draft = { ...ctx.prefill, ...(JSON.parse(raw) as Partial<Draft>) };
    for (const item of ITEMS) {
      if (item.options && draft[item.key].value && !item.options.some((o) => o.value === draft[item.key].value)) {
        draft[item.key] = { value: "", confirmed: false };
      }
    }
    return draft;
  } catch {
    return ctx.prefill;
  }
}

export function saveDraft(productId: string, draft: Draft) {
  try {
    localStorage.setItem(storageKey(productId), JSON.stringify(draft));
  } catch {
    /* Storage blocked: the draft lasts until the page changes. */
  }
}
