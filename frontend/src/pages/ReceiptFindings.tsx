import { GROUP_LABEL, groupFindings, type GroupId } from "../data/findingGroups";
import { useReceiptScan } from "../data/intake/useReceiptScan";
import { t as msg } from "../i18n/messages";
import { FindingList } from "./FindingList";
import { ScanStatus } from "./ScanStatus";
import "./Problems.css";

const TONE: Record<GroupId, string> = { now: "pr__tone--high", renew: "pr__tone--medium", check: "" };

/** Bring a group into view. The address names the page, so it cannot also carry a position. */
function show(id: GroupId) {
  const heading = document.getElementById(`pr-group-${id}`);
  heading?.scrollIntoView({ block: "start" });
  heading?.focus({ preventScroll: true });
}

/** What the text rules notice in this browser's receipts, clearly apart from reviewed evidence. */
export function ReceiptFindings({ receipts, manufacturer, onForget }: {
  receipts: string[]; manufacturer: string; onForget?: (id: string) => void;
}) {
  const scan = useReceiptScan(receipts, manufacturer);
  const groups = groupFindings(scan.findings);
  return (
    <>
      <ScanStatus scan={scan} />
      {scan.total ? (
        <ul className="pr__tiles">
          {groups.map((g) => (
            <li key={g.id}>
              <button type="button" disabled={!g.findings.length} onClick={() => show(g.id)}
                className={g.findings.length ? TONE[g.id] : undefined}>
                <strong>{g.findings.length}</strong> <span>{msg(GROUP_LABEL[g.id])}</span>
              </button>
            </li>
          ))}
          <li>
            <a href="#/money"><strong>{scan.money.length}</strong> <span>{msg("money.found")}</span></a>
          </li>
        </ul>
      ) : null}
      {groups.filter((g) => g.findings.length).map((g) => (
        <section key={g.id} className="panel pr__panel" aria-labelledby={`pr-group-${g.id}`}>
          <h2 id={`pr-group-${g.id}`} tabIndex={-1}>{msg(GROUP_LABEL[g.id])}</h2>
          <FindingList findings={g.findings} onForget={onForget} />
        </section>
      ))}
      {scan.readingNotes.length ? (
        <details className="panel pr__panel pr__notes">
          <summary>{msg("intake.readingNotes", scan.readingNotes.length)}</summary>
          <p className="muted">{msg("intake.readingNotesHint")}</p>
          <FindingList findings={scan.readingNotes} onForget={onForget} />
        </details>
      ) : null}
      {scan.read && !scan.findings.length ? <p className="muted">{msg("intake.noneFound")}</p> : null}
    </>
  );
}
