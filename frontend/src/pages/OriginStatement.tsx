import { t as msg, type MessageKey } from "../i18n/messages";
import { EVIDENCE } from "../data/evidence";
import { countryName, type Blocked, type Statement } from "../data/intake/originConflicts";
import { word } from "../data/intake/words";
import { sourceHref } from "../data/sourceHref";

const BLOCKED: Record<Blocked, MessageKey> = {
  bom: "origin.blockedBom",
  notProof: "origin.blockedNotProof",
  unreviewed: "origin.blockedUnreviewed",
  notInForce: "origin.blockedNotInForce",
  unknown: "origin.blockedUnknown",
  oneLot: "origin.blockedOneLot",
};

interface Props {
  statement: Statement;
  group: string;
  checked: boolean;
  /** Absent when the viewer may not choose. */
  onPick?: () => void;
}

/** One source's statement, with why it can or cannot be relied on. */
export function OriginStatement({ statement: s, group, checked, onPick }: Props) {
  const kind = s.docType ? word(s.docType) : msg(s.id.startsWith("bom|") ? "origin.fromBom" : "hs.productRecord");
  return (
    <li>
      <label className="hs__code">
        {onPick ? <input type="radio" name={group} checked={checked} disabled={!!s.blocked} onChange={onPick} /> : null}
        <span>{countryName(s.country)}</span>
      </label>
      <div className="hs__sources">
        <span>
          {kind}
          {s.evidence && !s.docType ? `, ${msg(EVIDENCE[s.evidence].label)}` : ""}
        </span>
        {s.source ? (
          <span>
            <a href={sourceHref(s.source)} className="mono">{s.source.file}</a> <span className="muted">{s.source.where}</span>
          </span>
        ) : null}
        {s.quote ? <q className="hs__quote">{s.quote}</q> : null}
        {s.blocked ? <span className="muted">{msg(BLOCKED[s.blocked])}</span> : null}
      </div>
    </li>
  );
}
