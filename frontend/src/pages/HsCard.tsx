import { t as msg, type MessageKey } from "../i18n/messages";
import { useState } from "react";
import { hsCode, type HsItem, type HsStatus } from "../data/intake/hsCodes";
import { saveResolution } from "../data/intake/store";
import { currentActor, logActivity } from "../data/settings";
import { sourceHref } from "../data/sourceHref";

const STATUS: Record<HsStatus, MessageKey> = {
  conflict: "hs.statusConflict",
  reopened: "hs.statusReopened",
  suggested: "hs.statusSuggested",
  confirmed: "hs.statusConfirmed",
  missing: "hs.statusMissing",
};

const OTHER = "other";

/** One item's codes side by side. A person picks one; the others stay on record. */
export function HsCard({ item, canEdit }: { item: HsItem; canEdit: boolean }) {
  const [picked, setPicked] = useState(item.candidates.length === 1 ? item.candidates[0].code : "");
  const [own, setOwn] = useState("");
  const [reason, setReason] = useState("");
  const open = item.status !== "confirmed";
  const code = picked === OTHER ? hsCode(own) : picked;
  const needsReason = picked === OTHER || item.candidates.length > 1;
  const ready = !!code && (!needsReason || !!reason.trim());

  const confirm = () => {
    logActivity(msg("hs.logConfirmed"), `${item.key}: ${code}`);
    saveResolution(item.key, {
      code, reason: reason.trim(), by: currentActor(), at: new Date().toISOString(),
      seen: [...new Set([...item.candidates.map((c) => c.code), code])],
    });
  };
  const reopen = () => {
    logActivity(msg("hs.logReopened"), item.key);
    saveResolution(item.key);
  };

  return (
    <li className={`hs__item hs__item--${item.status}`}>
      <div className="hs__head">
        <h3>
          <span className="mono">{item.id}</span> {item.description}
        </h3>
        {item.finished ? <span className="muted small">{msg("hs.finished")}</span> : null}
        <span className={`stamp hs__status hs__status--${item.status}`}>{msg(STATUS[item.status])}</span>
      </div>
      {item.resolution ? (
        <p className="hs__chosen">
          {msg("hs.chosen", item.resolution.code, item.resolution.by, item.resolution.at.slice(0, 10))}
          {item.resolution.reason ? ` ${msg("hs.because", item.resolution.reason)}` : ""}
        </p>
      ) : null}
      {!item.candidates.length && open ? <p className="muted small">{msg("hs.none")}</p> : null}
      <ul className="hs__codes">
        {item.candidates.map((c) => (
          <li key={c.code}>
            <label className="hs__code">
              {canEdit && open ? (
                <input type="radio" name={item.key} checked={picked === c.code} onChange={() => setPicked(c.code)} />
              ) : null}
              <span className="mono">{c.code}</span>
            </label>
            <ul className="hs__sources">
              {c.evidence.map((e, n) => (
                <li key={n}>
                  {e.source ? (
                    <>
                      <a href={sourceHref(e.source)} className="mono">{e.source.file}</a>
                      <span className="muted">
                        {" "}{e.source.where} · {msg("hs.upload")}, {msg(e.reviewed ? "hs.reviewed" : "hs.unreviewed")}
                      </span>
                    </>
                  ) : <span className="muted">{msg("hs.productRecord")}</span>}
                  {e.quote ? <q className="hs__quote">{e.quote}</q> : null}
                </li>
              ))}
            </ul>
          </li>
        ))}
      </ul>
      {canEdit && open ? (
        <div className="hs__form">
          <label className="hs__code">
            <input type="radio" name={item.key} checked={picked === OTHER} onChange={() => setPicked(OTHER)} />
            {msg("hs.other")}
          </label>
          {picked === OTHER ? (
            <label>
              {msg("hs.otherLabel")}
              <input type="text" inputMode="decimal" value={own} onChange={(e) => setOwn(e.target.value)} placeholder="0000.00" />
            </label>
          ) : null}
          {picked ? (
            <label>
              {msg("hs.reason")}
              <input type="text" value={reason} maxLength={300} onChange={(e) => setReason(e.target.value)} />
            </label>
          ) : null}
          {picked && needsReason && !reason.trim() ? <p className="muted small">{msg("hs.reasonNeeded")}</p> : null}
          <button type="button" className="btn btn--sm btn--primary" disabled={!ready} onClick={confirm}>
            {msg("hs.confirm")}
          </button>
        </div>
      ) : null}
      {canEdit && item.resolution ? (
        <button type="button" className="btn btn--sm btn--ghost" onClick={reopen}>{msg("hs.reopen")}</button>
      ) : null}
    </li>
  );
}
