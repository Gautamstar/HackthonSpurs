import type { EvidenceType } from "../types";

/** What each kind of document can prove about origin, weakest first. */
export const PROOF: Record<string, { type: EvidenceType; rank: number }> = {
  Invoice: { type: "invoice_states_origin", rank: 1 },
  "Origin declaration": { type: "supplier_origin_certification", rank: 2 },
  "CUSMA certification": { type: "supplier_origin_certification", rank: 2 },
  "Mill certificate": { type: "lot_specific_mill_test_report", rank: 3 },
};

export const STRONG = new Set<EvidenceType>(["supplier_origin_certification", "lot_specific_mill_test_report"]);
