import { t as msg } from "../i18n/messages";

/** One line saying how much was checked, or where to start when nothing has been uploaded. */
export function ScanStatus({ scan }: { scan: { read: number; total: number; failed: number } }) {
  if (!scan.total) {
    return (
      <div className="pr__empty">
        <p>{msg("scan.none")}</p>
        <a className="btn" href="#/documents">{msg("scan.upload")}</a>
      </div>
    );
  }
  return (
    <p className="notice" role="status">
      {msg("scan.notice", scan.read, scan.total)}{scan.failed ? ` ${msg("scan.failed", scan.failed)}` : ""}
    </p>
  );
}
