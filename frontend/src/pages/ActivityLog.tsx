import { t as msg } from "../i18n/messages";
import { getLanguage } from "../i18n/locale";
import { useState } from "react";
import type { LogEntry } from "../data/settings";

const when = (iso: string) =>
  new Date(iso).toLocaleString(getLanguage(), { month: "short", day: "numeric", hour: "numeric", minute: "2-digit" });

function toCsv(rows: LogEntry[]) {
  const esc = (v: string) => `"${v.replace(/"/g, '""')}"`;
  const lines = rows.map((r) => [r.at, r.who, r.action, r.detail].map(esc).join(","));
  return [msg("activityLog.timeWhoActionDetail"), ...lines].join("\n");
}

export function ActivityLog({ entries }: { entries: LogEntry[] }) {
  const [filter, setFilter] = useState("all");
  const actions = [...new Set(entries.map((e) => e.action))].sort();
  const shown = filter === "all" ? entries : entries.filter((e) => e.action === filter);

  const download = () => {
    const blob = new Blob([toCsv(shown)], { type: "text/csv" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = "origin-vault-activity.csv";
    a.click();
    URL.revokeObjectURL(a.href);
  };

  if (!entries.length) {
    return (
      <div className="st__empty">
        <div className="strong">{msg("activityLog.noActivityYet")}</div>
        <p className="muted">{msg("activityLog.approveAValueInTheReviewQueue")}</p>
      </div>
    );
  }

  return (
    <>
      <div className="st__bar">
        <select className="st__select" aria-label={msg("activityLog.filterByAction")} value={filter} onChange={(e) => setFilter(e.target.value)}>
          <option value="all">{msg("activityLog.allActions")}</option>
          {actions.map((a) => (
            <option key={a} value={a}>{a}</option>
          ))}
        </select>
        <button type="button" className="btn btn--sm" onClick={download}>{msg("activityLog.exportCSV")}</button>
      </div>
      <table className="st__log">
        <thead>
          <tr>
            <th scope="col">{msg("activityLog.time")}</th>
            <th scope="col">{msg("activityLog.who")}</th>
            <th scope="col">{msg("activityLog.action")}</th>
            <th scope="col">{msg("activityLog.detail")}</th>
          </tr>
        </thead>
        <tbody>
          {shown.map((e, i) => (
            <tr key={`${e.at}-${i}`}>
              <td data-label={msg("activityLog.time")} className="st__time">{when(e.at)}</td>
              <td data-label={msg("activityLog.who")}>{e.who}</td>
              <td data-label={msg("activityLog.action")} className="strong">{e.action}</td>
              <td data-label={msg("activityLog.detail")} className="st__detail">{e.detail}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
