// View models for the evidence screens. These are UI shapes, not a backend contract yet.

export type EvidenceType =
  | "lot_specific_mill_test_report"
  | "supplier_origin_certification"
  | "invoice_states_origin"
  | "lot_dependent"
  | "purchase_without_origin"
  | "unknown_origin";

export interface SourceRef {
  file: string;
  /** Human-readable locator: "p.1", "Cover!A9", "row 5". */
  where: string;
  /** Receipt id when the source is an upload, so it can be opened. */
  documentId?: string;
  /** Exact text the value was read from, so the reading can point it out. */
  quote?: string;
}

export interface BomLine {
  componentId: string;
  description: string;
  supplier: string;
  originPerBom: string;
  suggestedHs: string;
  /** A person has chosen this code. */
  hsConfirmed?: boolean;
  evidence: EvidenceType;
  evidencedCountry?: string;
  note: string;
  costCad: number;
  source: SourceRef;
}

export interface Finding {
  code: string;
  topic: string;
  severity: "high" | "medium";
  title: string;
  body: string;
  sources: SourceRef[];
  nextStep: string;
  /** End date the finding is about, when it is about one. */
  due?: string;
}

export interface ProductEvidence {
  productId: string;
  description: string;
  customer: string;
  customerPart: string;
  drawing: string;
  bom: BomLine[];
  findings: Finding[];
  costing?: Costing;
}

export type SaleCurrency = "CAD" | "USD" | "EUR";

/** A selling price written in one document, per finished unit in the sale currency. */
export interface PriceRecord {
  kind: "list" | "quote" | "order" | "invoice";
  price: number;
  source: SourceRef;
}

/** A charge on one purchased line that the planned cost does not include. */
export interface Surtax {
  componentId: string;
  /** Share added to the line cost, for example 0.25. */
  rate: number;
  /** Date the charge took effect. */
  from: string;
  source: SourceRef;
  /** Where a possible refund is discussed. */
  remission?: SourceRef;
}

/** Prices and planning assumptions behind a product's margin. */
export interface Costing {
  currency: SaleCurrency;
  price: number;
  /** Planned CAD for one unit of the sale currency. */
  fx: number;
  /** Labour and overhead per unit, in CAD. */
  conversionCad: number;
  source: SourceRef;
  prices: PriceRecord[];
  /** Lines bought in the sale currency, so their CAD cost moves with the rate. */
  fxLines: string[];
  surtaxes: Surtax[];
}

export type ReviewStatus = "pending" | "approved" | "corrected" | "rejected";

export interface ReviewDecision {
  status: ReviewStatus;
  /** Set when a person corrected the value. */
  value?: string;
}

export interface ExtractedField {
  id: string;
  label: string;
  value: string;
  /** Original-language quote the value came from. */
  quote?: string;
  translation?: string;
  confidence: number;
  where: string;
  /** Meaning of a value pulled from an upload, used to carry it into other records. */
  key?: FieldKey;
  /** Component the value is about, when the document ties it to one. */
  part?: string;
  /** Set when a text rule found the value. There is no reader score, so a person must check it. */
  basis?: "rule";
}

export type FieldKey =
  | "certificate" | "standard" | "organization" | "validFrom" | "validTo"
  | "part" | "origin" | "originNote" | "lot" | "grade" | "recycled" | "claim" | "hs";

export interface ReviewItem {
  id: string;
  file: string;
  docType: string;
  supplier: string;
  language: "en" | "fr";
  method: "native" | "ocr";
  /** True when the reading came from worksheet or CSV cells, which the text rules are not written for. */
  spreadsheet?: boolean;
  /** Lines shown in the source preview; `hit` marks the field it supports. */
  previewLines: { text: string; hit?: string }[];
  fields: ExtractedField[];
  /** Receipt id when the item was read from an upload. */
  documentId?: string;
  /** Places the reader reported it could not finish. */
  warnings?: { where: string; message: string; code?: string }[];
}

export interface PassportLot {
  lot: string;
  form: string;
  recycledPct?: number;
  co2PerKg?: number;
  castingCountry?: string;
  source: SourceRef;
}

export interface PassportField {
  label: string;
  value: string;
  status: "verified" | "pending" | "missing" | "flagged";
  note?: string;
  source?: SourceRef;
}

export interface Passport {
  productId: string;
  name: string;
  manufacturer: string;
  fields: PassportField[];
  lots: PassportLot[];
  allocationNote: string;
}

export interface DemoData {
  label: string;
  product: ProductEvidence;
  review: ReviewItem[];
  passport: Passport;
}
