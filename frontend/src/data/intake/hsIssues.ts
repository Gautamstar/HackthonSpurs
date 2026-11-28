import { t as msg } from "../../i18n/messages";
import type { HsItem } from "./hsCodes";
import type { Issue } from "./issues";

/** Disagreeing codes become problems until a person has chosen between them. */
export function hsIssues(items: HsItem[]): Issue[] {
  return items.filter((i) => i.status === "conflict" || i.status === "reopened").map((i) => {
    const evidence = i.candidates.flatMap((c) => c.evidence);
    return {
      topic: msg("hs.topic"),
      severity: i.finished ? "high" : "medium",
      title: msg(i.status === "reopened" ? "hs.issueReopened" : "hs.issueConflict", i.id),
      body: msg("hs.issueBody", i.candidates.map((c) => c.code).join(", ")),
      nextStep: msg("hs.issueNext"),
      sources: evidence.flatMap((e) => e.source ?? []),
      documents: [...new Set(evidence.flatMap((e) => e.source?.documentId ?? []))],
    };
  });
}
