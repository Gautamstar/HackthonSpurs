import type { MessageKey } from "../i18n/messages";
import type { Finding } from "./types";

export type GroupId = "now" | "renew" | "check";

export const GROUP_LABEL: Record<GroupId, MessageKey> = { now: "plain.fixNow", renew: "plain.renewSoon", check: "plain.check" };

/** Sort findings by what to do: serious ones first, then renewals still ahead, then the rest. */
export function groupFindings(findings: Finding[]) {
  const groups: Record<GroupId, Finding[]> = { now: [], renew: [], check: [] };
  for (const f of findings) groups[f.severity === "high" ? "now" : f.due ? "renew" : "check"].push(f);
  groups.renew.sort((a, b) => a.due!.localeCompare(b.due!));
  return (["now", "renew", "check"] as const).map((id) => ({ id, findings: groups[id] }));
}
