import { removeDocument, type UploadRecord } from "../data/intake/store";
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
    <nav className="rq__list" aria-label="Documents waiting for review">
      <h2 className="rq__colhead">Documents</h2>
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
                  {it.documentId ? "Upload. " : ""}{it.docType}, {it.supplier}
                  {it.language === "fr" ? (
                    <span className="lang" title="French source">
                      FR
                    </span>
                  ) : null}
                </span>
                <span className={`doc-btn__count${pending ? "" : " doc-btn__count--done"}`}>
                  {pending ? `${pending} to review` : it.fields.length ? "Done" : "No values found"}
                </span>
              </button>
            </li>
          );
        })}
      </ul>
      {unread.length ? (
        <ul className="rq__unread" aria-label="Uploads without values yet">
          {unread.map((u) => (
            <li key={u.id}>
              <a href={`#/documents/${u.id}`} className="mono"><FileName name={u.name} /></a>
              <span className="muted small">{u.message}</span>
              {canRemove ? (
                <button type="button" className="btn btn--sm btn--ghost" onClick={() => removeDocument(u.id)}
                  aria-label={`Remove ${u.name} from the queue`}>
                  Remove
                </button>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
    </nav>
  );
}
