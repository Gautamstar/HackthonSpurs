import { automationBuckets, getAutomationSummary, type AutomationSummary } from "../api/automationSummary";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { decimal } from "../i18n/number";
import "./WorkspaceAutomation.css";

/** Present exact counts from the snapshot; the decorative strip shows their proportions. */
function Distribution({ summary }: { summary: AutomationSummary }) {
  return (
    <div className="workspace-automation__distribution">
      <dl className="workspace-automation__total">
        <dt>{t("automation.total")}</dt>
        <dd>{decimal(summary.totalDocuments, 0)}</dd>
      </dl>
      <div className="workspace-automation__breakdown">
        {summary.totalDocuments > 0 && <div className="workspace-automation__strip" aria-hidden="true">
          {automationBuckets.map((bucket) => summary[bucket] > 0 && (
            <span key={bucket} data-status={bucket} style={{ flexGrow: summary[bucket] }} />
          ))}
        </div>}
        <dl className="workspace-automation__counts">
          {automationBuckets.map((bucket) => <div key={bucket} data-status={bucket}>
            <dt>{t(`automation.${bucket}`)}</dt>
            <dd>{decimal(summary[bucket], 0)}</dd>
          </div>)}
        </dl>
      </div>
    </div>
  );
}

/** Show the same automatic processing snapshot to both authenticated workspace roles. */
export function WorkspaceAutomation() {
  const { state, reload } = usePrivateQuery(getAutomationSummary);
  const loading = state.kind === "loading";
  return (
    <section className="panel private-proof workspace-automation" id="workspace-automation-summary"
      aria-labelledby="workspace-automation-title">
      <header>
        <h2 id="workspace-automation-title">{t("automation.title")}</h2>
        <p>{t("automation.scope")} <strong>{t("automation.notReview")}</strong></p>
      </header>
      <div className="workspace-automation__data">
        {loading && <p role="status">{t("automation.loading")}</p>}
        {state.kind === "error" && <p role="alert">{t("automation.unavailable")}</p>}
        {state.kind === "ready" && <>
          <Distribution summary={state.data} />
          {state.data.totalDocuments === 0 && <p>{t("automation.empty")}</p>}
        </>}
      </div>
      <div className="private-proof__controls workspace-automation__actions">
        <a className="btn" href="#/documents">{t("automation.openDocuments")}</a>
        <button className="btn" type="button" aria-disabled={loading} onClick={() => { if (!loading) reload(); }}>
          {t("automation.refresh")}
        </button>
      </div>
    </section>
  );
}
