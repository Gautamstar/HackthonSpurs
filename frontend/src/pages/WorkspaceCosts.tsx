import type { DirectoryEntry, DirectoryPage } from "../api/evidenceDirectory";
import type { ObservedField } from "../api/observations";
import { dashboardPageSize } from "../data/dashboardEvidence";
import { ficheSourceHref, sourceLabel } from "../data/ficheSource";
import { ficheHref } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { directoryFormat, directoryTitle } from "./directory/presentation";
import "./WorkspaceCosts.css";


/** Show one literal amount with its stated basis, currency and exact value citation when available. */
function ObservedCost({ entry, field }: { entry: DirectoryEntry; field: ObservedField }) {
  const locator = field.evidence[0]?.locator;
  const selection = entry.rowKey && entry.projectionVersion
    ? { documentId: entry.documentId, rowKey: entry.rowKey, projectionVersion: entry.projectionVersion } : undefined;
  const href = selection && locator ? ficheSourceHref(selection, locator) : undefined;
  const currency = field.status !== "conflict" && field.unit ? field.unit : t("directory.costUnitMissing");
  const label = field.field === "unitCost" ? "directory.field.unitCost" : "directory.field.extendedCost";

  return <div className="workspace-costs__amount">
    <dt>{t(label)}</dt>
    <dd>
      <strong>{field.literal}</strong> <span>{currency}</span>
      {field.status === "conflict" && <span className="workspace-costs__note">{t("fiche.term.conflict")}</span>}
      {field.status === "unresolved" && <span className="workspace-costs__note">{t("fiche.term.unresolved")}</span>}
      <span className="workspace-costs__note">{href && locator ? <a href={href}>{sourceLabel(locator)}</a>
        : t("directory.noLocation")}</span>
    </dd>
  </div>;
}

/** Keep one observed material row and its independent cost readings together without summing the currencies. */
function CostMaterial({ entry }: { entry: DirectoryEntry }) {
  const amounts = entry.fields.filter((field) =>
    (field.field === "unitCost" || field.field === "extendedCost") && field.literal?.trim());
  const href = ficheHref(entry.documentId, entry.rowKey, entry.projectionVersion);
  return <li>
    <p><a href={href}>{directoryTitle(entry, "materials")}</a> <span>{directoryFormat(entry.mediaType)}</span></p>
    {amounts.length ? <dl>
      {amounts.map((field, index) => <ObservedCost key={index} entry={entry} field={field} />)}
    </dl> : <p className="workspace-costs__note">{t("demoCosts.withoutAmount")}</p>}
  </li>;
}

/** Offer an authenticated sample of source-stated costs, distinct from totals and the actual recovery leads. */
export function WorkspaceCosts({ sample: { state, reload } }: { sample: ReturnType<typeof usePrivateQuery<DirectoryPage>> }) {

  return <section className="panel private-proof workspace-costs" aria-labelledby="workspace-costs-title">
    <header>
      <h2 id="workspace-costs-title">{t("demoCosts.title")}</h2>
      <p>{t("demoCosts.scope", dashboardPageSize)}</p>
    </header>
    {state.kind === "loading" && <p role="status">{t("demoCosts.loading")}</p>}
    {state.kind === "error" && <div>
      <p role="alert">{t("demoCosts.unavailable")}</p>
      <button type="button" className="btn" onClick={reload}>{t("directory.retry")}</button>
    </div>}
    {state.kind === "ready" && (state.data.items.length ? <ul className="workspace-costs__sample">
      {state.data.items.map((entry) => <CostMaterial key={entry.id} entry={entry} />)}
    </ul> : <p>{t("demoCosts.empty")}</p>)}
    <a className="btn" href="#/materials">{t("demoCosts.materials")}</a>
  </section>;
}
