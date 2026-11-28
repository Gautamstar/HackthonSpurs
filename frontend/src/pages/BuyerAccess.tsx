import { t as msg, type MessageKey } from "../i18n/messages";
import { getLanguage } from "../i18n/locale";
import { useState, type FormEvent } from "react";
import { publicPassportUrl } from "../data/passportUrl";
import { logActivity, useSettings } from "../data/settings";
import type { Passport } from "../data/types";
import "./BuyerAccess.css";

type AccessState = "active" | "expired" | "revoked";

interface Grant {
  id: string;
  company: string;
  contact: string;
  expires: string;
  lastOpened: string | null;
  state: AccessState;
}

// Fictional buyers for the demo workspace.
const SEED: Grant[] = [
  { id: "g1", company: "Northgate Assembly", contact: "purchasing@northgate.example", expires: "2027-03-31", lastOpened: "2026-11-26", state: "active" },
  { id: "g2", company: "Laurier Fleet Parts", contact: "j.ouellet@laurierfleet.example", expires: "2027-01-15", lastOpened: null, state: "active" },
  { id: "g3", company: "Harbour Rail Systems", contact: "audit@harbourrail.example", expires: "2026-10-31", lastOpened: "2026-10-02", state: "expired" },
];

const STATE_LABEL: Record<AccessState, MessageKey> = { active: "buyerAccess.active", expired: "buyerAccess.expired", revoked: "buyerAccess.revoked" };
const STATE_CLASS: Record<AccessState, string> = { active: "verified", expired: "pending", revoked: "missing" };

const fmt = (iso: string) =>
  new Date(`${iso}T12:00:00`).toLocaleDateString(getLanguage(), { year: "numeric", month: "short", day: "numeric" });

function inDays(n: number) {
  const d = new Date();
  d.setDate(d.getDate() + n);
  return d.toISOString().slice(0, 10);
}

export function BuyerAccess({ passport }: { passport: Passport }) {
  const [grants, setGrants] = useState<Grant[]>(SEED);
  const [company, setCompany] = useState("");
  const [contact, setContact] = useState("");
  const { defaultAccessDays } = useSettings();
  const [days, setDays] = useState(String(defaultAccessDays));
  const [copied, setCopied] = useState<string | null>(null);

  const sharedIdx = passport.fields.flatMap((f, i) => (f.status === "verified" || f.status === "missing" ? [i] : []));
  const url = publicPassportUrl(passport.productId, sharedIdx, true);
  const active = grants.filter((g) => g.state === "active").length;

  const invite = (e: FormEvent) => {
    e.preventDefault();
    if (!company.trim() || !contact.trim()) return;
    const g: Grant = { id: `g${Date.now()}`, company: company.trim(), contact: contact.trim(), expires: inDays(Number(days)), lastOpened: null, state: "active" };
    logActivity(msg("buyerAccess.gaveBuyerAccess"), msg("buyerAccess.1Until2", g.company, g.contact, g.expires));
    setGrants((prev) => [g, ...prev]);
    setCompany("");
    setContact("");
  };

  const revoke = (id: string) => {
    const g = grants.find((x) => x.id === id);
    if (g) logActivity(msg("buyerAccess.revokedBuyerAccess"), g.company);
    setGrants((prev) => prev.map((g) => (g.id === id ? { ...g, state: "revoked" } : g)));
  };

  const copy = async (id: string) => {
    try {
      await navigator.clipboard.writeText(url);
      logActivity(msg("buyerAccess.copiedBuyerLink"), grants.find((g) => g.id === id)?.company ?? id);
      setCopied(id);
      setTimeout(() => setCopied(null), 2000);
    } catch {
      setCopied(null);
    }
  };

  return (
    <div className="ba">
      <div className="ba__head">
        <p className="ba__kind">{msg("buyerAccess.buyerAccess")}</p>
        <h1>
          <span className="ba__id">{passport.productId}</span> {passport.name}
        </h1>
        <p className="muted">
          {active} {active === 1 ? msg("buyerAccess.buyerHas") : msg("buyerAccess.buyersHave")} {msg("buyerAccess.accessEachBuyerSeesThe")} {sharedIdx.length} {msg("buyerAccess.fieldsSetOnThePassportsScreen")}
        </p>
      </div>

      <section className="panel ba__invite" aria-labelledby="invite-title">
        <h2 id="invite-title">{msg("buyerAccess.giveABuyerAccess")}</h2>
        <form className="ba__form" onSubmit={invite}>
          <label>
            <span>{msg("buyerAccess.company")}</span>
            <input value={company} onChange={(e) => setCompany(e.target.value)} required />
          </label>
          <label>
            <span>{msg("buyerAccess.contactEmail")}</span>
            <input type="email" value={contact} onChange={(e) => setContact(e.target.value)} required />
          </label>
          <label>
            <span>{msg("buyerAccess.accessLasts")}</span>
            <select value={days} onChange={(e) => setDays(e.target.value)}>
              <option value="30">{msg("buyerAccess.30Days")}</option>
              <option value="90">{msg("buyerAccess.90Days")}</option>
              <option value="365">{msg("buyerAccess.1Year")}</option>
            </select>
          </label>
          <button type="submit" className="btn btn--primary">{msg("buyerAccess.giveAccess")}</button>
        </form>
      </section>

      <section className="panel panel--flush" aria-labelledby="grants-title">
        <div className="ba__bar">
          <h2 id="grants-title">{msg("buyerAccess.buyersWithAccess")}</h2>
          <span className="muted small">{grants.length} {msg("buyerAccess.total")}</span>
        </div>
        <table className="ba__table">
          <thead>
            <tr>
              <th scope="col">{msg("buyerAccess.buyer")}</th>
              <th scope="col">{msg("buyerAccess.status")}</th>
              <th scope="col">{msg("buyerAccess.expires")}</th>
              <th scope="col">{msg("buyerAccess.lastOpened")}</th>
              <th scope="col"><span className="visually-hidden">{msg("buyerAccess.actions")}</span></th>
            </tr>
          </thead>
          <tbody>
            {grants.map((g) => (
              <tr key={g.id} className={g.state === "active" ? "" : "ba__row--off"}>
                <td data-label={msg("buyerAccess.buyer")}>
                  <div className="strong">{g.company}</div>
                  <div className="muted small ba__contact">{g.contact}</div>
                </td>
                <td data-label={msg("buyerAccess.status")}>
                  <span className={`stamp pp__status pp__status--${STATE_CLASS[g.state]}`}>{msg(STATE_LABEL[g.state])}</span>
                </td>
                <td data-label={msg("buyerAccess.expires")}>{fmt(g.expires)}</td>
                <td data-label={msg("buyerAccess.lastOpened")}>{g.lastOpened ? fmt(g.lastOpened) : <span className="muted">{msg("buyerAccess.notOpenedYet")}</span>}</td>
                <td className="ba__actions">
                  {g.state === "active" ? (
                    <>
                      <button type="button" className="btn btn--sm" onClick={() => copy(g.id)}>
                        {copied === g.id ? msg("buyerAccess.linkCopied") : msg("buyerAccess.copyLink")}
                      </button>
                      <button type="button" className="btn btn--sm btn--ghost" onClick={() => revoke(g.id)}>
                        {msg("buyerAccess.revoke")}
                      </button>
                    </>
                  ) : null}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </div>
  );
}
