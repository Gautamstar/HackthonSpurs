import { isReceiptId } from "./receiptRoutes";

export interface TrackerSelection {
  bomReceiptId: string;
  costingReceiptId?: string;
  productKey: string;
  revision: string;
}

export type TrackerAddress = { kind: "pick" } | { kind: "invalid" } |
  { kind: "result"; selection: TrackerSelection; website?: { receipt: string; line: string } };

const trackerPath = "#/products/tracker";

/** Encode only the source and scope identifiers needed to re-run the selection. */
export function trackerQuery({ bomReceiptId, costingReceiptId, productKey, revision }: TrackerSelection) {
  const query = new URLSearchParams({ bomReceiptId, productKey, revision });
  if (costingReceiptId) query.set("costingReceiptId", costingReceiptId);
  return query;
}

/** Link to the private picker or reopen the exact workspace sources and revision. */
export function trackerHref(selection?: TrackerSelection) {
  return selection ? trackerPath + "?" + trackerQuery(selection) : trackerPath;
}

/** Reject incomplete or ambiguous navigation parameters without making a private request. */
export function parseTrackerAddress(query: string): TrackerAddress {
  if (!query) return { kind: "pick" };
  const params = new URLSearchParams(query);
  const keys = ["bomReceiptId", "costingReceiptId", "productKey", "revision"];
  if (keys.some((key) => params.getAll(key).length > 1)) return { kind: "invalid" };
  const bomReceiptId = params.get("bomReceiptId") ?? "";
  const costingReceiptId = params.get("costingReceiptId") ?? undefined;
  const productKey = params.get("productKey") ?? "";
  const revision = params.get("revision") ?? "";
  if (!isReceiptId(bomReceiptId) || costingReceiptId !== undefined && !isReceiptId(costingReceiptId) ||
    !productKey.trim() || !revision.trim()) return { kind: "invalid" };
  const websiteId = params.get("webReceiptId"), line = params.get("webLine");
  if (websiteId !== null || line !== null) {
    if (params.getAll("webReceiptId").length !== 1 || params.getAll("webLine").length !== 1 ||
        !websiteId || !isReceiptId(websiteId) || !line || !/^[1-9]\d{0,5}:[1-9]\d{0,5}$/.test(line)) return { kind: "invalid" };
    return { kind: "result", selection: { bomReceiptId, costingReceiptId, productKey, revision }, website: { receipt: websiteId, line } };
  }
  return { kind: "result", selection: { bomReceiptId, costingReceiptId, productKey, revision } };
}
