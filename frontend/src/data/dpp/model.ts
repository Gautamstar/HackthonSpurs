import type { SourceRef } from "../types";

/** A value read from one place in one document. */
export interface Fact {
  value: string;
  source: SourceRef;
}

export interface BomRow {
  part: string;
  description: string;
  quantity: string;
  unit: string;
  supplier: string;
  origin: string;
  source: SourceRef;
}

export interface Product {
  id: string;
  rows: BomRow[];
}

/** What documents say about one material lot. Lists keep every statement, so disagreements show. */
export interface Lot {
  id: string;
  parts: string[];
  recycled: Fact[];
  carbon: Fact[];
  cast: Fact[];
  received: Fact[];
}
