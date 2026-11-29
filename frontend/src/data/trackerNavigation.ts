import type { TrackerObservation } from "../api/productTracker";
import type { ObservationPage } from "../api/observations";
import { sameCaseRow, validCaseRow } from "../api/proofCases";
import { ficheHref, isAssertionId, type DocumentAddress } from "./receiptRoutes";
import { parseTrackerAddress, trackerContextQuery, trackerHref, type TrackerContext } from "./trackerAddress";

export interface TrackerFocus {
  channel: "priority" | "material";
  pin: TrackerObservation;
}
export interface TrackerOrigin { context: TrackerContext; focus: TrackerFocus }

/** Validate a source pin against the same BOM receipt, not a supplier, part name or display label. */
export function trackerPin(pin: TrackerObservation | null | undefined, bomReceiptId: string) {
  return pin && typeof pin.documentId === "string" && validCaseRow(pin) &&
    pin.documentId.toLowerCase() === bomReceiptId.toLowerCase() &&
    typeof pin.sourceFingerprint === "string" && isAssertionId(pin.sourceFingerprint) ? pin : undefined;
}

/** Compare immutable source coordinates and publication fingerprint for focus only. */
export function sameTrackerPin(left: TrackerObservation, right: TrackerObservation) {
  return sameCaseRow(left, right) && left.sourceFingerprint === right.sourceFingerprint;
}

/** Verify the exact published material, never falling back to another row or the newest generation. */
export function matchesTrackerObservation(page: ObservationPage | undefined, pin: TrackerObservation) {
  return !!page && typeof page.documentId === "string" && page.sourceFingerprint === pin.sourceFingerprint &&
    page.documentId.toLowerCase() === pin.documentId.toLowerCase() && page.projectionVersion === pin.projectionVersion &&
    Array.isArray(page.items) && page.items.length === 1 && page.items[0].kind === "material" && page.items[0].rowKey === pin.rowKey;
}

/** Carry tracker selection and focus channel as structured fields on a pinned material href. */
export function withTrackerOrigin(href: string, origin: TrackerOrigin | undefined) {
  if (!origin) return href;
  const query = trackerContextQuery(origin.context);
  query.set("trackerFrom", origin.focus.channel);
  query.set("trackerFingerprint", origin.focus.pin.sourceFingerprint);
  return href + (href.includes("?") ? "&" : "?") + query;
}

/** Build a same-origin material link; the server rechecks the row and no action is selected. */
export function trackerMaterialHref({ context, focus }: TrackerOrigin) {
  return withTrackerOrigin(ficheHref(focus.pin.documentId, focus.pin.rowKey, focus.pin.projectionVersion), { context, focus });
}

/** Extract optional, bounded return context only from an exact pin to the selected BOM. */
export function trackerOrigin(documentId: string, address: DocumentAddress | undefined, raw: string | undefined): TrackerOrigin | false | undefined {
  if (!raw) return;
  const query = new URLSearchParams(raw);
  const channels = query.getAll("trackerFrom"), fingerprints = query.getAll("trackerFingerprint");
  if (!channels.length && !fingerprints.length) return;
  if (!address || address.kind === "invalid" || !address.rowKey || !address.projectionVersion || raw.length > 16384) return false;
  const [channel] = channels, [sourceFingerprint] = fingerprints;
  if (channels.length !== 1 || fingerprints.length !== 1 || channel !== "priority" && channel !== "material") return false;
  const context = parseTrackerAddress(raw);
  if (context.kind !== "result") return false;
  const pin = trackerPin({ documentId, rowKey: address.rowKey, projectionVersion: address.projectionVersion, sourceFingerprint },
    context.selection.bomReceiptId);
  return pin ? { context, focus: { channel, pin } } : false;
}

/** Link back to the same tracker with the immutable launcher identity, never a raw return URL. */
export function trackerReturnHref({ context, focus }: TrackerOrigin) {
  return trackerHref(context.selection, context.website) + "&" + new URLSearchParams({
    focus: focus.channel, focusRow: focus.pin.rowKey, focusVersion: String(focus.pin.projectionVersion),
    focusFingerprint: focus.pin.sourceFingerprint,
  });
}

/** Remember a validated launcher for the current history entry; this is not durable account state. */
export function rememberTrackerFocus(origin: TrackerOrigin) {
  const raw = trackerReturnHref(origin).split("?")[1];
  history.replaceState({ ...history.state, trackerFocus: raw }, "");
}

/** Resolve one exact focus token only when it names the displayed tracker selection and optional capture. */
export function requestedTrackerFocus(context: TrackerContext, raw: string | undefined): TrackerFocus | undefined {
  for (const source of [history.state?.trackerFocus, raw]) {
    if (typeof source !== "string" || source.length > 16384) continue;
    const parsed = parseTrackerAddress(source);
    if (parsed.kind !== "result" || trackerContextQuery(parsed).toString() !== trackerContextQuery(context).toString()) continue;
    const query = new URLSearchParams(source);
    const keys = ["focus", "focusRow", "focusVersion", "focusFingerprint"];
    if (keys.some(key => query.getAll(key).length !== 1)) continue;
    const [channel, rowKey, version, sourceFingerprint] = keys.map(key => query.get(key)!);
    if (channel !== "priority" && channel !== "material" || !/^[1-9]\d{0,9}$/.test(version)) continue;
    const pin = trackerPin({ documentId: context.selection.bomReceiptId, rowKey,
      projectionVersion: Number(version), sourceFingerprint }, context.selection.bomReceiptId);
    if (pin) return { channel, pin };
  }
}
