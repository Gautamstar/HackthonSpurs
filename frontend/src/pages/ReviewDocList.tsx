import { removeDocument, type UploadRecord } from "../data/intake/store";
import { word } from "../data/intake/words";
import { t as msg } from "../i18n/messages";
import type { ReviewItem } from "../data/types";

/** Wrap the supplied filename after common separators without changing the name. */
export function FileName({ name }: { name: string }) {
  const parts = name.split(/(?<=[_.-])/);
  return (
    <>
      {parts.map((p, i) => (
        <span key={i}>
          {p}
          {i < parts.length - 1 ? <wbr /> : null}
        </span>
      ))}
    </>
  );
}

export type Unread = UploadRecord & { message: string };

interface Props {
  items: ReviewItem[];
  unread: Unread[];
  selectedId?: string;
  pendingIn: (item: ReviewItem) => number;
  onSelect: (id: string) => void;
  canRemove: boolean;
}

/** List the documents in the queue, followed by uploads that have nothing to review yet. */
export function ReviewDocList({ items, unread, selectedId, pendingIn, onSelect, canRemove }: Props) {
  return (
    <nav className="rq__list" aria-label={msg("reviewQueue.documentsWaitingForReview")}>
      <h2 className="rq__colhead">{msg("documents.documents")}</h2>
      <ul>
        {items.map((it) => {
          const pending = pendingIn(it);
          return (
            <li key={it.id}>
              <button type="button" className="doc-btn" aria-current={it.id === selectedId ? "true" : undefined}
                onClick={() => onSelect(it.id)}>
                <span className="doc-btn__name mono">
                  <FileName name={it.file} />
                </span>
                <span className="doc-btn__meta">
                  {it.documentId ? `${msg("intake.upload")} ${word(it.docType)}, ${word(it.supplier)}` : `${it.docType}, ${it.supplier}`}
                  {it.language === "fr" ? (
                    <span className="lang" title={msg("reviewQueue.frenchSource")}>
                      {msg("reviewQueue.fR")}
                    </span>
                  ) : null}
                </span>
                <span className={`doc-btn__count${pending ? "" : " doc-btn__count--done"}`}>
                  {pending ? msg("reviewQueue.toReview", pending) : msg(it.fields.length ? "reviewQueue.done" : "intake.noValues")}
                </span>
              </button>
            </li>
          );
        })}
      </ul>
      {unread.length ? (
        <ul className="rq__unread" aria-label={msg("intake.uploadsWithoutValues")}>
          {unread.map((u) => (
            <li key={u.id}>
              <a href={`#/documents/${u.id}`} className="mono"><FileName name={u.name} /></a>
              <span className="muted small">{u.message}</span>
              {canRemove ? (
                <button type="button" className="btn btn--sm btn--ghost" onClick={() => removeDocument(u.id)}
                  aria-label={msg("intake.removeNamed", u.name)}>
                  {msg("intake.remove")}
                </button>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
    </nav>
  );
}
