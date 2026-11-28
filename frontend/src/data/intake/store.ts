import { useSyncExternalStore } from "react";
import type { ReviewDecision } from "../types";
import type { Decisions } from "./accept";
import type { Resolution } from "./hsCodes";

export interface UploadRecord {
  id: string;
  name: string;
  addedAt: string;
}

interface State {
  documents: UploadRecord[];
  decisions: Decisions;
  /** Chosen tariff codes by product and item. */
  resolutions: Record<string, Resolution>;
}

// Mock/fixture data only. Do not import pre-T7 records that may include real HTTP uploads or browser-local decisions.
const KEY = "origin-vault:fixture-intake";

function load(): State {
  try {
    const s = JSON.parse(localStorage.getItem(KEY) ?? "{}") as Partial<State>;
    return { documents: s.documents ?? [], decisions: s.decisions ?? {}, resolutions: s.resolutions ?? {} };
  } catch {
    return { documents: [], decisions: {}, resolutions: {} };
  }
}

let state = load();
const listeners = new Set<() => void>();

function commit(next: State) {
  state = next;
  try {
    localStorage.setItem(KEY, JSON.stringify(state));
  } catch {
    /* Storage blocked: keep working in memory. */
  }
  listeners.forEach((l) => l());
}

const subscribe = (l: () => void) => {
  listeners.add(l);
  return () => listeners.delete(l);
};

export const useIntakeState = () => useSyncExternalStore(subscribe, () => state);

/** Remember an upload so its values can be reviewed. */
export function registerDocument(id: string, name: string) {
  if (state.documents.some((d) => d.id === id)) return;
  commit({ ...state, documents: [{ id, name, addedAt: new Date().toISOString() }, ...state.documents] });
}

/** Drop an upload from this browser's review queue. The stored document is not deleted. */
export function removeDocument(id: string) {
  commit({
    ...state,
    documents: state.documents.filter((d) => d.id !== id),
    decisions: Object.fromEntries(Object.entries(state.decisions).filter(([k]) => !k.startsWith(`${id}/`))),
  });
}

export function saveDecisions(changes: Record<string, ReviewDecision>) {
  commit({ ...state, decisions: { ...state.decisions, ...changes } });
}

/** Record a chosen code, or withdraw the choice when none is given. */
export function saveResolution(key: string, resolution?: Resolution) {
  const resolutions = { ...state.resolutions };
  if (resolution) resolutions[key] = resolution;
  else delete resolutions[key];
  commit({ ...state, resolutions });
}
