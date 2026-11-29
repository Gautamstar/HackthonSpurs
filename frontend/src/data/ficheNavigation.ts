import type { MouseEvent } from "react";
import { ficheHref } from "./receiptRoutes";

/** Accept only an opaque observation cursor; the server checks its receipt and generation on use. */
export function ficheCursor(value: unknown) {
  return typeof value === "string" && /^[A-Za-z0-9_-]{32}$/.test(value) ? value : undefined;
}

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

interface TrailItem { route: string; key: string }

/** Handle ordinary same-origin private hash navigation, retaining a bounded set of focus keys for in-app and browser Back. */
export function followFicheLink(event: MouseEvent<HTMLElement>) {
  if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
  const node = event.target instanceof Element ? event.target.closest("a[href]") : undefined;
  if (!(node instanceof HTMLAnchorElement) || node.hasAttribute("download") || node.target ||
    !node.getAttribute("href")?.startsWith("#/documents/") || node.origin !== window.location.origin) return;
  const here = mark(window.location.hash), to = mark(node.hash);
  const key = focusKey(node, event.currentTarget);
  const trail: TrailItem[] = Array.isArray(history.state?.ficheTrail) ? history.state.ficheTrail.filter((i: TrailItem) =>
    typeof i?.route === "string" && /^[a-f\d]{1,8}$/.test(i.route) && /^[a-f\d]{1,8}\.\d{1,5}$/.test(i.key)) : [];
  const returning = node.hasAttribute("data-fiche-return") ? trail.find(i => i.route === to)?.key : undefined;
  const updated = [...trail.filter(i => i.route !== here), { route: here, key }].slice(-8);
  history.replaceState({ ...history.state, ficheFocus: key, ficheTrail: updated }, "");
  event.preventDefault();
  history.pushState({ ficheFocus: returning, ficheTrail: updated }, "", node.hash);
  window.dispatchEvent(new HashChangeEvent("hashchange"));
}
