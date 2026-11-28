import { t as msg, type MessageKey } from "../i18n/messages";
import { useState } from "react";
import { countryName, UNPROVEN, type OriginConflict, type OriginStatus } from "../data/intake/originConflicts";
import { saveResolution } from "../data/intake/store";
import { currentActor, logActivity } from "../data/settings";
import { OriginStatement } from "./OriginStatement";

const STATUS: Record<OriginStatus, MessageKey> = {
  conflict: "origin.statusConflict",
  reopened: "origin.statusReopened",
  resolved: "origin.statusResolved",
};

/** One component's differing statements. A person relies on a document that can prove it, or on none. */
export function OriginCard({ conflict, canEdit }: { conflict: OriginConflict; canEdit: boolean }) {
  const [picked, setPicked] = useState("");
  const [reason, setReason] = useState("");
  const { line, statements, resolution, key, status } = conflict;
  const open = status !== "resolved";
  const usable = picked === UNPROVEN || statements.some((s) => s.id === picked && !s.blocked);
  const chosen = statements.find((s) => s.id === resolution?.code);

  const confirm = () => {
    logActivity(msg("origin.logResolved"), `${line.componentId}: ${reason.trim()}`);
    saveResolution(key, {
      code: picked, reason: reason.trim(), by: currentActor(), at: new Date().toISOString(),
      seen: statements.map((s) => s.id),
    });
  };
  const reopen = () => {
    logActivity(msg("origin.logReopened"), line.componentId);
    saveResolution(key);
  };

  return (
    <li className={`hs__item origin__item--${status}`}>
      <div className="hs__head">
        <h3>
          <span className="mono">{line.componentId}</span> {line.description}
        </h3>
        <span className="muted small">{line.supplier}</span>
        <span className={`stamp hs__status hs__status--${status === "resolved" ? "confirmed" : status}`}>{msg(STATUS[status])}</span>
      </div>
      {resolution ? (
        <p className="hs__chosen">
          {resolution.code === UNPROVEN
            ? msg("origin.keptUnproven", resolution.by, resolution.at.slice(0, 10))
            : msg("origin.relied", countryName(chosen?.country ?? resolution.code.split("|")[1]), resolution.by, resolution.at.slice(0, 10))}
          {` ${msg("hs.because", resolution.reason)}`}
        </p>
      ) : null}
      <ul className="hs__codes">
        {statements.map((s) => (
          <OriginStatement key={s.id} statement={s} group={key} checked={picked === s.id}
            onPick={canEdit && open ? () => setPicked(s.id) : undefined} />
        ))}
      </ul>
      {canEdit && open ? (
        <div className="hs__form">
          <label className="hs__code">
            <input type="radio" name={key} checked={picked === UNPROVEN} onChange={() => setPicked(UNPROVEN)} />
            {msg("origin.keepUnproven")}
          </label>
          <label>
            {msg("origin.reason")}
            <input type="text" value={reason} maxLength={300} onChange={(e) => setReason(e.target.value)} />
          </label>
          {!usable || !reason.trim() ? <p className="muted small">{msg("origin.needed")}</p> : null}
          <button type="button" className="btn btn--sm btn--primary" disabled={!usable || !reason.trim()} onClick={confirm}>
            {msg("origin.confirm")}
          </button>
        </div>
      ) : null}
      {canEdit && resolution ? (
        <button type="button" className="btn btn--sm btn--ghost" onClick={reopen}>{msg("hs.reopen")}</button>
      ) : null}
    </li>
  );
}
