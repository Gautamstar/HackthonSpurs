import { isReceiptId } from "./receiptRoutes";

export interface TrackerSelection {
  bomReceiptId: string;
  costingReceiptId?: string;
  productKey: string;
  revision: string;
}

export interface TrackerWebsiteRef { receipt: string; line: string }
export interface TrackerContext { selection: TrackerSelection; website?: TrackerWebsiteRef }

export type TrackerAddress = { kind: "pick" } | { kind: "invalid" } | ({ kind: "result" } & TrackerContext);

const trackerPath = "#/products/tracker";

/** Encode only the source and scope identifiers needed to re-run the selection. */
export function trackerQuery({ bomReceiptId, costingReceiptId, productKey, revision }: TrackerSelection) {
  const query = new URLSearchParams({ bomReceiptId, productKey, revision });
  if (costingReceiptId) query.set("costingReceiptId", costingReceiptId);
  return query;
}

/** Serialize optional capture coordinates for private navigation only, not the tracker API. */
export function trackerContextQuery({ selection, website }: TrackerContext) {
  const query = trackerQuery(selection);
  if (website) {
    query.set("webReceiptId", website.receipt);
    query.set("webLine", website.line);
  }
  return query;
}

/** Link to the private picker or reopen the exact workspace sources, revision and optional capture. */
export function trackerHref(selection?: TrackerSelection, website?: TrackerWebsiteRef) {
  return selection ? trackerPath + "?" + trackerContextQuery({ selection, website }) : trackerPath;
}

/** Apply the exact scope key bounds used by the tracker endpoint, without modifying the printed key. */
function validKey(value: string) {
  return !!value.length && value.length <= 512 && value.trim() === value &&
    !Array.from(value).some(char => {
      const code = char.charCodeAt(0);
      return code < 32 || code >= 127 && code <= 159;
    });
}

/** Reject an empty receipt sentinel as well as malformed opaque identifiers. */
function validReceipt(id: string) {
  return isReceiptId(id) && id !== "00000000-0000-0000-0000-000000000000";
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
  if (!validReceipt(bomReceiptId) || costingReceiptId !== undefined && !validReceipt(costingReceiptId) ||
    !validKey(productKey) || !validKey(revision)) return { kind: "invalid" };
  const websiteId = params.get("webReceiptId"), line = params.get("webLine");
  if (websiteId !== null || line !== null) {
    if (params.getAll("webReceiptId").length !== 1 || params.getAll("webLine").length !== 1 ||
        !websiteId || !validReceipt(websiteId) || !line || !/^[1-9]\d{0,5}:[1-9]\d{0,5}$/.test(line)) return { kind: "invalid" };
    return { kind: "result", selection: { bomReceiptId, costingReceiptId, productKey, revision }, website: { receipt: websiteId, line } };
  }
  return { kind: "result", selection: { bomReceiptId, costingReceiptId, productKey, revision } };
}
