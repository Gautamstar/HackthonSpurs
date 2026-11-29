import type { MouseEvent } from "react";
import { ficheHref, isReceiptId, parseDocumentAddress } from "./receiptRoutes";

import { currentFicheTrail, ficheCursor } from "./fichePaging";

/** Build a private, same-document row return and propagate its bounded page cursor instead of accepting a return URL. */
export function backToBusinessHref(id: string, rowKey?: string, version?: number, issue?: string | null) {
  const base = ficheHref(id, rowKey, version);
  const cursor = ficheCursor(new URLSearchParams(window.location.hash.split("?")[1]).get("after"));
  const context = new URLSearchParams();
  if (cursor) context.set("after", cursor);
  if (rowKey && issue) context.set("issue", issue);
  return context.size ? base + (base.includes("?") ? "&" : "?") + context : base;
}

/** Hash navigation coordinates locally for focus restoration only; never store names, evidence excerpts or an arbitrary URL. */
function mark(value: string) {
  let hash = 2166136261;
  for (let i = 0; i < value.length; i++) hash = Math.imul(hash ^ value.charCodeAt(i), 16777619);
  return (hash >>> 0).toString(16);
}

const routeMark = /^[a-f\d]{1,8}$/;
const linkMark = /^[a-f\d]{1,8}\.\d{1,5}$/;
let returningInline = false;

/** Derive an opaque disclosure marker from its recorded relationship or exact proposed counterpart, not its label. */
export function comparisonDisclosureKey(parts: readonly (string | number)[]) {
  return mark(JSON.stringify(parts));
}

/** Accept only a pinned private fiche or technical citation, not another path or an arbitrary destination. */
function pinnedRoute(hash: string, kind: "fiche" | "reading") {
  const [path, query = ""] = hash.split("?");
  const [root, section, ...parts] = path.split("/");
  if (root !== "#" || section !== "documents") return false;
  const [receipt, ...addressParts] = parts;
  if (!receipt || !isReceiptId(receipt)) return false;
  const address = parseDocumentAddress(addressParts, query);
  return address.kind === kind && !!address.rowKey && !!address.projectionVersion &&
    (address.kind === "fiche" || !!address.locator);
}

/** Identify the occurrence of one link, preserving focus when the same cell is cited in several fields. */
export function focusKey(link: HTMLAnchorElement, root: Element) {
  const matches = [...root.querySelectorAll<HTMLAnchorElement>("a[href]")].filter(other => other.hash === link.hash);
  return mark(link.hash) + "." + matches.indexOf(link);
}

/** Locate a previous anchor occurrence in a single pass, including repeated citations on large rows. */
export function previousFicheLink(root: Element, wanted: string) {
  const [signature, ordinal] = wanted.split(".");
  let count = 0;
  return [...root.querySelectorAll<HTMLAnchorElement>("a[href]")].find(link =>
    mark(link.hash) === signature && count++ === Number(ordinal));
}

interface ComparisonFocus { route: string; disclosure: string; key: string }

/** Scope the inline return to the issuing hash and the exact disclosure's occurrence of the cited link. */
export function previousComparisonFocus(): ComparisonFocus | undefined {
  const value = history.state?.ficheComparisonFocus;
  if (value && typeof value.route === "string" && value.route === mark(window.location.hash) &&
    typeof value.disclosure === "string" && routeMark.test(value.disclosure) &&
    typeof value.key === "string" && linkMark.test(value.key)) return value;
}

/** Find an exact link inside one matching comparison, even if neighboring comparisons changed order. */
export function previousComparisonLink(root: Element, focus: ComparisonFocus) {
  const disclosures = [...root.querySelectorAll<HTMLDetailsElement>("details[data-fiche-comparison]")].filter(
    disclosure => disclosure.dataset.ficheComparison === focus.disclosure);
  if (disclosures.length === 1) return previousFicheLink(disclosures[0], focus.key);
}

/** Reopen the link's disclosures and restore focus to the visible activation point. */
export function revealFicheLink(link: HTMLAnchorElement, root: Element) {
  for (let node = link.parentElement; node && node !== root; node = node.parentElement)
    if (node instanceof HTMLDetailsElement) node.open = true;
  link.focus({ preventScroll: true });
  link.scrollIntoView({ block: "center", inline: "nearest" });
  return document.activeElement === link;
}

interface TrailItem { route: string; key: string }

/** Handle ordinary same-origin private hash navigation, retaining a bounded set of focus keys for in-app and browser Back. */
export function followFicheLink(event: MouseEvent<HTMLElement>) {
  if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
  const node = event.target instanceof Element ? event.target.closest("a[href]") : undefined;
  if (!(node instanceof HTMLAnchorElement) || node.hasAttribute("download") || node.target ||
    !node.getAttribute("href")?.startsWith("#/documents/") || node.origin !== window.location.origin) return;
  const here = mark(window.location.hash), to = mark(node.hash);
  if (node.hasAttribute("data-fiche-return") && history.state?.ficheInlineReading === here &&
    history.length > 1 && pinnedRoute(window.location.hash, "reading")) {
    event.preventDefault();
    if (!returningInline) {
      returningInline = true;
      window.addEventListener("popstate", () => { returningInline = false; }, { once: true });
      history.back();
    }
    return;
  }
  const comparison = node.closest<HTMLDetailsElement>("details[data-fiche-comparison]");
  const marker = comparison?.dataset.ficheComparison;
  const inline = comparison && marker && routeMark.test(marker) && event.currentTarget.contains(comparison) &&
    pinnedRoute(window.location.hash, "fiche") && pinnedRoute(node.hash, "reading")
    ? { route: here, disclosure: marker, key: focusKey(node, comparison) } : undefined;
  const key = focusKey(node, event.currentTarget);
  const trail: TrailItem[] = Array.isArray(history.state?.ficheTrail) ? history.state.ficheTrail.filter((i: TrailItem) =>
    typeof i?.route === "string" && routeMark.test(i.route) && linkMark.test(i.key)) : [];
  const returning = node.hasAttribute("data-fiche-return") ? trail.find(i => i.route === to)?.key : undefined;
  const updated = [...trail.filter(i => i.route !== here), { route: here, key }].slice(-8);
  history.replaceState({ ...history.state, ficheFocus: key, ficheTrail: updated, ficheComparisonFocus: inline }, "");
  event.preventDefault();
  history.pushState({ fichePages: currentFicheTrail(), ficheFocus: returning, ficheTrail: updated,
    ficheInlineReading: inline ? to : undefined }, "", node.hash);
  window.dispatchEvent(new HashChangeEvent("hashchange"));
}
