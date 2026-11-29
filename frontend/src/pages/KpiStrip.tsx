import type { ReactNode } from "react";
import { canApprove } from "../data/dpp/items";
import { useDpp } from "../data/dpp/useDpp";
import { GROUP_LABEL, groupFindings } from "../data/findingGroups";
import type { MoneyItem } from "../data/intake/money";
import type { Finding } from "../data/types";
import { decimal } from "../i18n/number";
import { t as msg } from "../i18n/messages";
import "./KpiStrip.css";

type Tone = "plain" | "high";

interface Kpi {
  id: string;
  tone: Tone;
  label: string;
  value: string;
  note?: string;
  href?: string;
  visual?: ReactNode;
}

/** Add up possible recoveries per currency, so amounts in different currencies are never mixed. */
function totals(items: MoneyItem[]) {
  const sums = new Map<string, number>();
  for (const m of items) sums.set(m.currency, (sums.get(m.currency) ?? 0) + m.amount);
  return [...sums].map(([currency, amount]) => `${currency} ${decimal(amount, 2)}`);
}

/** A thin bar split into coloured parts, with a key underneath. */
function Split({ parts }: { parts: { id: string; count: number; label: string }[] }) {
  const sum = parts.reduce((n, p) => n + p.count, 0);
  return (
    <div className="kpi__split">
      <div className="kpi__bar" aria-hidden="true">
        {sum ? parts.map((p) => p.count ? <span key={p.id} className={`kpi__seg kpi__seg--${p.id}`} style={{ flexGrow: p.count }} /> : null) : null}
      </div>
      <ul className="kpi__key">
        {parts.map((p) => <li key={p.id}><span className={`kpi__dot kpi__seg--${p.id}`} />{p.count} {p.label}</li>)}
      </ul>
    </div>
  );
}

/** Headline numbers for the workspace, each one linking to the page that explains it. */
export function KpiStrip({ receipts, scan }: {
  receipts: string[];
  scan: { read: number; total: number; failed: number; findings: Finding[]; money: MoneyItem[] };
}) {
  const dpp = useDpp(receipts);
  const items = dpp.built?.items ?? [];
  const answered = items.filter(canApprove).length;
  const groups = groupFindings(scan.findings);
  const high = groups[0].findings.length;
  const amounts = totals(scan.money);
  const waiting = Math.max(scan.total - scan.read - scan.failed, 0);

  const kpis: Kpi[] = [
    {
      id: "read", tone: "plain",
      label: msg("kpi.documentsChecked"),
      value: msg("kpi.ofTotal", scan.read, scan.total),
      href: "#/documents",
      visual: <Split parts={[
        { id: "ok", count: scan.read, label: msg("kpi.read") },
        { id: "wait", count: waiting, label: msg("kpi.waiting") },
        { id: "high", count: scan.failed, label: msg("kpi.failed") },
      ].filter((p) => p.id === "ok" || p.count)} />,
    },
    {
      id: "issues", tone: high ? "high" : "plain",
      label: msg("kpi.issuesFound"),
      value: String(scan.findings.length),
      visual: <Split parts={groups.map((g) => ({
        id: g.id === "now" ? "high" : g.id === "renew" ? "medium" : "info",
        count: g.findings.length,
        label: msg(GROUP_LABEL[g.id]),
      }))} />,
    },
    {
      id: "money", tone: "plain",
      label: msg("money.found"),
      value: amounts[0] ?? msg("kpi.none"),
      note: amounts.length > 1 ? amounts.slice(1).join(", ") : msg("kpi.leads", scan.money.length),
      href: "#/money",
    },
    {
      id: "passport", tone: "plain",
      label: msg("kpi.passportAnswered"),
      value: items.length ? msg("kpi.ofTotal", answered, items.length) : "—",
      note: dpp.product?.id ?? msg("kpi.noPassport"),
      href: "#/passports",
      visual: items.length ? <Split parts={[
        { id: "ok", count: answered, label: msg("kpi.sourced") },
        { id: "wait", count: items.length - answered, label: msg("kpi.open") },
      ]} /> : undefined,
    },
  ];

  return (
    <section aria-label={msg("kpi.heading")}>
      <ul className="kpi">
        {kpis.map((k) => {
          const body = (
            <>
              <span className="kpi__label">{k.label}</span>
              <strong className="kpi__value">{k.value}</strong>
              {k.note ? <span className="kpi__note">{k.note}</span> : null}
              {k.visual}
            </>
          );
          return (
            <li key={k.id} className={`kpi__card kpi--${k.tone}`}>
              {k.href ? <a href={k.href}>{body}</a> : <div>{body}</div>}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
