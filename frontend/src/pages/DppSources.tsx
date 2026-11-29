import type { SourceRef } from "../data/types";

/** Where a value was read, linking to the stored document when there is one. */
export function DppSource({ source }: { source: SourceRef }) {
  const text = `${source.file}, ${source.where}`;
  return source.documentId
    ? <a className="dpp__source" href={`#/documents/${encodeURIComponent(source.documentId)}`}>{text}</a>
    : <span className="dpp__source">{text}</span>;
}
