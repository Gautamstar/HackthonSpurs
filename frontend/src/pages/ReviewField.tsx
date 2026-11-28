import { t as msg, type MessageKey } from "../i18n/messages";
import { useState } from "react";
import { word } from "../data/intake/words";
import type { ExtractedField, ReviewDecision as Decision, ReviewStatus } from "../data/types";

const STATUS_LABEL: Record<ReviewStatus, MessageKey> = {
  pending: "reviewField.waiting",
  approved: "reviewField.approved",
  corrected: "reviewField.corrected",
  rejected: "reviewField.rejected",
};

/** Map the supplied technical confidence score to its UI band. */
function confidenceLevel(c: number): "high" | "mid" | "low" {
  if (c >= 0.95) return "high";
  if (c >= 0.9) return "mid";
  return "low";
}

/** Render a review field and its current decision; expose focus and decision actions and highlight if requested. */
export function FieldRow({
  field,
  decision,
  highlighted,
  onFocus,
  onDecide,
  needsSecond = false,
}: {
  field: ExtractedField;
  decision: Decision;
  highlighted: boolean;
  onFocus: () => void;
  onDecide?: (d: Decision) => void;
  needsSecond?: boolean;
}) {
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState(decision.value ?? field.value);
  const shown = decision.value ?? field.value;
  // Rules store English names and fixed values, so only those are translated for display.
  const display = (text: string) => (field.basis === "rule" ? word(text) : text);
  const level = confidenceLevel(field.confidence);
  const inputId = `edit-${field.id}`;

  return (
    <li
      className={`field field--${decision.status}${highlighted ? " field--hl" : ""}`}
      onMouseEnter={onFocus}
      onFocus={onFocus}
    >
      <div className="field__top">
        <span className="field__label">{display(field.label)}</span>
        {field.basis === "rule" ? (
          <span className="conf conf--mid" title={msg("intake.foundByRule")}>
            {msg("intake.checkSource")}
          </span>
        ) : (
          <span className={`conf conf--${level}`} title={msg("reviewField.howSureTheReaderWas")}>
            {Math.round(field.confidence * 100)}%
          </span>
        )}
      </div>

      {editing && onDecide ? (
        <form
          className="field__edit"
          onSubmit={(e) => {
            e.preventDefault();
            const v = draft.trim();
            if (v && v !== field.value) onDecide({ status: "corrected", value: v });
            else onDecide({ status: "approved" });
            setEditing(false);
          }}
        >
          <label htmlFor={inputId} className="visually-hidden">
            {msg("reviewField.correctedValueFor")} {display(field.label)}
          </label>
          <input id={inputId} value={draft} onChange={(e) => setDraft(e.target.value)} autoFocus />
          <button type="submit" className="btn btn--primary btn--sm">
            {msg("reviewField.save")}
          </button>
          <button type="button" className="btn btn--sm" onClick={() => setEditing(false)}>
            {msg("reviewField.cancel")}
          </button>
        </form>
      ) : (
        <div className="field__value">
          {decision.status === "corrected" ? <s className="muted">{display(field.value)}</s> : null}
          <span>{display(shown)}</span>
        </div>
      )}

      {field.quote ? (
        <div className="field__quote">
          <span className="mono">“{field.quote}”</span>
          {field.translation ? <span className="field__en muted">{msg("reviewField.english")} {field.translation}</span> : null}
        </div>
      ) : null}

      <div className="field__bottom">
        <span className="muted small">{field.where}</span>
        {!onDecide ? null : decision.status === "pending" ? (
          <div className="field__actions">
            <button type="button" className="btn btn--sm btn--ok" onClick={() => onDecide({ status: "approved" })}>
              {msg("reviewField.approve")}
            </button>
            <button type="button" className="btn btn--sm" onClick={() => setEditing(true)}>
              {msg("reviewField.edit")}
            </button>
            <button type="button" className="btn btn--sm btn--ghost" onClick={() => onDecide({ status: "rejected" })}>
              {msg("reviewField.reject")}
            </button>
          </div>
        ) : (
          <div className="field__actions">
            <span className={`stamp status status--${decision.status}`}>{needsSecond && decision.status === "corrected" ? msg("reviewField.correctedNeedsSecondReviewer") : msg(STATUS_LABEL[decision.status])}</span>
            <button type="button" className="btn btn--sm btn--ghost" onClick={() => onDecide({ status: "pending" })}>
              {msg("reviewField.undo")}
            </button>
          </div>
        )}
      </div>
    </li>
  );
}
