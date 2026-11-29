import { t as msg } from "../../i18n/messages";
import type { BomLine } from "../types";
import type { Issue } from "./issues";
import { UNPROVEN, type OriginConflict } from "./originConflicts";

/** Apply the choices that still stand. A reopened choice changes nothing. */
export function applyOriginChoices(bom: BomLine[], conflicts: OriginConflict[]): BomLine[] {
  const settled = new Map(conflicts.filter((x) => x.status === "resolved").map((x) => [x.line.componentId, x]));
  return bom.map((line) => {
    const x = settled.get(line.componentId);
    if (!x?.resolution) return line;
    const { by, reason, code } = x.resolution;
    const chosen = x.statements.find((s) => s.id === code);
    if (code === UNPROVEN || !chosen) {
      return { ...line, evidence: "unknown_origin", evidencedCountry: undefined, note: msg("origin.noteUnproven", by, reason) };
    }
    return {
      ...line, evidence: chosen.evidence ?? line.evidence, evidencedCountry: chosen.country,
      source: chosen.source ?? line.source, note: msg("origin.noteChosen", by, reason),
    };
  });
}

/** Disagreements become problems until a person has decided what to rely on. */
export function originConflictIssues(conflicts: OriginConflict[]): Issue[] {
  return conflicts.filter((x) => x.status !== "resolved").map((x) => {
    const sources = x.statements.flatMap((s) => s.source ?? []);
    return {
      topic: msg("origin.topic"),
      severity: "high",
      title: msg(x.status === "reopened" ? "origin.issueReopened" : "origin.issueConflict", x.line.componentId),
      body: msg("origin.issueBody", x.line.description),
      nextStep: msg("origin.issueNext"),
      sources,
      documents: [...new Set(sources.flatMap((s) => s.documentId ?? []))],
    };
  });
}
