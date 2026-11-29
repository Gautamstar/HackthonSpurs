import { useState } from "react";
import { trackerHref, type TrackerSelection } from "../data/trackerAddress";
import { t } from "../i18n/messages";
import { KpiStrip } from "./KpiStrip";
import { WorkspaceAutomation } from "./WorkspaceAutomation";
import { WorkspaceEvidence } from "./WorkspaceEvidence";
import { ResumeWork } from "./work/ResumeWork";
import { StartHere } from "./StartHere";
import "./PrivateProducts.css";

/** Read first-page diagnostics only after an administrator opens the disclosure. */
function FirstPageAnalysis({ manufacturer }: { manufacturer: string }) {
  const [open, setOpen] = useState(false);
  return (
    <details className="panel workspace-overview__legacy" onToggle={(event) => setOpen(event.currentTarget.open)}>
      <summary>{t("automation.legacyTitle")}</summary>
      <p>{t("automation.legacyScope")}</p>
      {open && <KpiStrip manufacturer={manufacturer} />}
    </details>
  );
}

/** Open the core work areas without manufacturing a product revision or a pending review count. */
export function WorkspaceOverview({ real, lastScope, manufacturer = "", canScan = false, canUpload = canScan }: {
  real: boolean; lastScope?: TrackerSelection; manufacturer?: string; canScan?: boolean; canUpload?: boolean;
}) {
  return <section className="private-proof workspace-overview"><header className="workspace-overview__header">
    <div><h1>{t(real ? "demoUx.dashboard" : "hybrid.workspace")}</h1>
      <p>{t("hybrid.workspaceIntro")}</p></div>
    {real && canUpload && <a className="btn btn--primary" href="#/documents?upload=1">{t("demoUx.uploadDocuments")}</a>}</header>
  {real && canScan && <ResumeWork />}
  {real && <><WorkspaceAutomation /><WorkspaceEvidence lastScope={lastScope} canManage={canScan} /></>}
  {!real && <p>{t("documents.mockModeResultsAreInventedKeptIn")}</p>}
  <div className="workspace-overview__areas">
    <section className="panel private-proof"><h2>{t("productEvidence.products")}</h2>
      <a className="btn" href={lastScope ? trackerHref(lastScope) : "#/products"}>{lastScope ? t("hybrid.resume", lastScope.productKey, lastScope.revision) : t("hybrid.openProducts")}</a>
    </section>
    <section className="panel private-proof"><h2>{t("automation.humanReview")}</h2>
      <a href="#/review">{t("reviewQueue.reviewQueue")}</a>
    </section>
  </div>
  <StartHere canUpload={canUpload} />
  {!real && <a href="#/documents">{t("automation.openDocuments")}</a>}
  {real && canScan && <FirstPageAnalysis manufacturer={manufacturer} />}
  </section>;
}
