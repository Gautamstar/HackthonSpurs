import { useCallback, useState } from "react";
import { api, describeProblem } from "../api/client";
import { readingHref } from "../data/receiptRoutes";
import { trackerHref, type TrackerSelection } from "../data/trackerAddress";
import { websiteLines } from "../data/trackerWebsite";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { DocumentInventory } from "./DocumentInventory";

type Ref = { receipt: string; line: string };

/** Label each saved line with its literal, capture date and printed-source context so identical text stays distinguishable. */
export function WebsiteClaimChoices({ lines }: { lines: ReturnType<typeof websiteLines> }) {
  return <>{lines.map(x => {
    const [excerpt, line] = x.index.split(":");
    return <option key={x.index} value={x.index}>
      {t("tracker.webCaptureChoice", x.quote, x.captured, new URL(x.url).host, x.page, excerpt, line)}
    </option>;
  })}</>;
}

/** Reopen an immutable literal web claim from a private saved receipt; never fetch a URL from the document. */
function SavedClaim({ receipt, scope, index }: { receipt: string; scope: TrackerSelection; index?: string }) {
  const read = useCallback(async (signal: AbortSignal) =>
    websiteLines((await api.result(receipt, signal)).reading), [receipt]);
  const { state } = usePrivateQuery(read);
  const [picked, setPicked] = useState("");
  if (state.kind === "error") return <p role="alert">{describeProblem(state.code)}</p>;
  if (state.kind === "loading") return <p role="status">{t("tracker.loading")}</p>;
  const line = state.data.find(x => x.index === (index ?? picked));
  return <>
    {!index && state.data.length > 0 && <label>{t("tracker.webPickLine")} <select value={picked} onChange={e => setPicked(e.target.value)}>
      <option value="">{t("tracker.webChoose")}</option>
      <WebsiteClaimChoices lines={state.data} />
    </select></label>}
    {(index && !line || !state.data.length) && <p role="status">{t("tracker.webUnavailable")}</p>}
    {line && <>
      <blockquote>{line.quote}</blockquote>
      <p>{line.url} · <time dateTime={line.captured}>{line.captured}</time> · <a href={readingHref(receipt, { kind: "page", page: line.page })}>
        {t("tracker.webOpenPage", line.page)}</a></p>
      {!index && <a href={trackerHref(scope) + "&" + new URLSearchParams({ webReceiptId: receipt, webLine: line.index })}>
        {t("tracker.webInclude")}</a>}
    </>}
  </>;
}

/** Keep the selected website citation explicit, privately reproducible by URL and separate from origin/value proof. */
export function TrackerWebsite({ scope, reference }: { scope: TrackerSelection; reference?: Ref }) {
  const [open, setOpen] = useState(false);
  const [receipt, setReceipt] = useState("");
  return <section className="panel private-proof">
    <h2>{t("tracker.webTitle")}</h2>
    <p>{t("tracker.webBoundary")}</p>
    {reference ? <>
      <SavedClaim key={reference.receipt} receipt={reference.receipt} index={reference.line} scope={scope} />
      <a href={trackerHref(scope)}>{t("tracker.webRemove")}</a>
    </> : <details open={open} onToggle={e => setOpen(e.currentTarget.open)}>
      <summary>{t("tracker.webAdd")}</summary>
      {open && <><p>{t("tracker.webFormat")}</p>
        <DocumentInventory screen="source" onSelect={item => setReceipt(item.id)} />
        {receipt && <SavedClaim key={receipt} receipt={receipt} scope={scope} />}
      </>}
    </details>}
  </section>;
}
