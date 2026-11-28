import { useState } from "react";
import { decisionKey } from "../data/intake/accept";
import type { Issue } from "../data/intake/issues";
import { removeDocument, saveDecisions, useIntakeState } from "../data/intake/store";
import { logActivity, useSettings } from "../data/settings";
import type { ReviewDecision as Decision, ReviewItem } from "../data/types";
import { FileName, ReviewDocList, type Unread } from "./ReviewDocList";
import { FieldRow } from "./ReviewField";
import { ReviewIssues } from "./ReviewIssues";
import "./ReviewQueue.css";

const ACTION: Record<Decision["status"], string> = {
  pending: "Undid decision",
  approved: "Approved value",
  corrected: "Corrected value",
  rejected: "Rejected value",
};

interface Props {
  items: ReviewItem[];
  issues: Issue[];
  unread: Unread[];
  /** Document to show first, from the address. */
  openId?: string;
  canReview: boolean;
}

/** Review extracted values against their source. Decisions are kept in this browser, if the role allows them. */
export function ReviewQueue({ items, issues, unread, openId, canReview }: Props) {
  const [selectedId, setSelectedId] = useState(openId);
  const { decisions } = useIntakeState();
  const [hoverField, setHoverField] = useState<string | undefined>();
  const { autoApproveAt, secondReviewer } = useSettings();

  const item = items.find((i) => i.id === selectedId) ?? items[0];

  /** Retrieve the decision for the supplied item and field or mark it pending. */
  const decisionFor = (itemId: string, fieldId: string): Decision =>
    decisions[decisionKey(itemId, fieldId)] ?? { status: "pending" };

  /** Count the fields still pending on the supplied review item. */
  const pendingIn = (it: ReviewItem) => it.fields.filter((f) => decisionFor(it.id, f.id).status === "pending").length;

  const statuses = items.flatMap((it) => it.fields.map((f) => decisionFor(it.id, f.id).status));
  const totals = {
    all: statuses.length,
    done: statuses.filter((s) => s !== "pending" && !(secondReviewer && s === "corrected")).length,
  };

  if (!item) {
    return unread.length ? (
      <div className="rq">
        <h1>Review queue</h1>
        <ReviewDocList items={items} unread={unread} pendingIn={pendingIn} onSelect={setSelectedId} canRemove={canReview} />
      </div>
    ) : <p className="muted">Nothing is waiting for review.</p>;
  }

  /** Apply the supplied decision to the selected item's indicated field, and log it. */
  const decide = (fieldId: string, d: Decision) => {
    const f = item.fields.find((x) => x.id === fieldId);
    logActivity(ACTION[d.status], `${f?.label ?? fieldId} in ${item.file}${d.value ? `, now "${d.value}"` : ""}`);
    saveDecisions({ [decisionKey(item.id, fieldId)]: d });
  };

  const pct = Math.round(autoApproveAt * 100);
  // Values found by text rules have no reader score, so they are never approved in bulk.
  const confident = item.fields.filter((f) => !f.basis && autoApproveAt > 0 && f.confidence >= autoApproveAt
    && decisionFor(item.id, f.id).status === "pending");

  /** Approve high-confidence pending fields for the currently selected item. */
  const approveConfident = () => {
    logActivity("Bulk approved", `${confident.length} values at ${pct}% or higher in ${item.file}`);
    saveDecisions(Object.fromEntries(confident.map((f) => [decisionKey(item.id, f.id), { status: "approved" } as Decision])));
  };

  return (
    <div className="rq">
      <div className="rq__head">
        <div>
          <h1>Review queue</h1>
          <p className="muted">
            {totals.done} of {totals.all} values reviewed
          </p>
        </div>
        <div
          className="progress"
          role="progressbar"
          aria-label="Values reviewed"
          aria-valuemin={0}
          aria-valuemax={totals.all}
          aria-valuenow={totals.done}
        >
          <div style={{ width: `${totals.all ? (totals.done / totals.all) * 100 : 0}%` }} />
        </div>
      </div>

      <div className="rq__grid">
        <ReviewDocList items={items} unread={unread} selectedId={item.id} pendingIn={pendingIn} canRemove={canReview}
          onSelect={(id) => {
            setSelectedId(id);
            setHoverField(undefined);
          }} />

        <section className="rq__preview" aria-labelledby="preview-title">
          <div className="rq__preview-head">
            <h2 id="preview-title" className="rq__colhead mono preview-title">
              <FileName name={item.file} />
            </h2>
            <span className="muted small">
              {item.documentId ? "Reading" : "Page 1"}, {item.method === "ocr" ? "scanned (OCR)" : "text layer"}
            </span>
          </div>
          {item.documentId ? (
            <p className="rq__origin small">
              <a href={`#/documents/${item.documentId}`}>Open the receipt</a>
              {canReview ? (
                <button type="button" className="btn btn--sm btn--ghost" onClick={() => removeDocument(item.documentId!)}>
                  Remove from queue
                </button>
              ) : null}
            </p>
          ) : null}
          <ReviewIssues issues={issues.filter((i) => i.documents.includes(item.id))} />
          <div className="paper" lang={item.language}>
            {item.previewLines.map((line, i) => (
              <p key={i} className={line.hit && line.hit === hoverField ? "paper__hit" : undefined}>
                {line.text}
              </p>
            ))}
          </div>
        </section>

        <section className="rq__fields" aria-labelledby="fields-title">
          <div className="rq__fields-head">
            <h2 id="fields-title" className="rq__colhead">
              Extracted values
            </h2>
            {canReview && autoApproveAt > 0 && item.fields.some((f) => !f.basis) ? (
              <button type="button" className="btn btn--sm" disabled={!confident.length} onClick={approveConfident}>
                Approve {confident.length} at {pct}%+
              </button>
            ) : null}
          </div>
          {!item.fields.length ? <p className="muted small">The text rules found no values. Check the reading by hand.</p> : null}
          <ul className="fields">
            {item.fields.map((f) => (
              <FieldRow
                key={`${item.id}/${f.id}`}
                field={f}
                decision={decisionFor(item.id, f.id)}
                highlighted={hoverField === f.id}
                onFocus={() => setHoverField(f.id)}
                onDecide={canReview ? (d) => decide(f.id, d) : undefined}
                needsSecond={secondReviewer}
              />
            ))}
          </ul>
        </section>
      </div>
    </div>
  );
}
