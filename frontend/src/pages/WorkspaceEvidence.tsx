import type { DirectoryPage } from "../api/evidenceDirectory";
import { dashboardPageSize, readDashboardCertificates, readDashboardExceptions, readDashboardMaterials,
  readDashboardProducts } from "../data/dashboardEvidence";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t, type MessageKey } from "../i18n/messages";
import { WorkspaceCosts } from "./WorkspaceCosts";
import { WorkspaceValue } from "./WorkspaceValue";
import type { TrackerSelection } from "../data/trackerAddress";
import "./WorkspaceEvidence.css";

type CatalogRead = ReturnType<typeof usePrivateQuery<DirectoryPage>>["state"];

/** Present a truthful exact count, a lower bound, or no count from a single private catalog page. */
function Indicator({ title, href, state }: { title: MessageKey; href: string; state?: CatalogRead }) {
  const amount = state?.kind === "ready" ? state.data.items.length : undefined;
  return <div className="workspace-evidence__indicator">
    <dt><a href={href}>{t(title)}</a></dt>
    <dd data-unavailable={amount === undefined || undefined}>{amount === undefined ? t(state?.kind === "loading" ? "demoCosts.countLoading" : "demoCosts.nd")
      : state?.kind === "ready" && state.data.nextCursor ? t("demoCosts.atLeast", amount) : amount}</dd>
  </div>;
}

/** Load one page per existing catalog; the cost preview shares the same material response. */
export function WorkspaceEvidence({ lastScope, canManage }: { lastScope?: TrackerSelection; canManage: boolean }) {
  const products = usePrivateQuery(readDashboardProducts);
  const materials = usePrivateQuery(readDashboardMaterials);
  const certificates = usePrivateQuery(readDashboardCertificates);
  const exceptions = usePrivateQuery(readDashboardExceptions);

  return <>
    <WorkspaceValue products={products.state.kind === "ready" ? products.state.data : undefined} lastScope={lastScope} />
    <section className="panel private-proof workspace-evidence" aria-labelledby="workspace-catalog-title">
      <h2 id="workspace-catalog-title">{t("demoCosts.catalogTitle")}</h2>
      <p>{t("demoCosts.catalogScope", dashboardPageSize)} {t("demoCosts.passportCountBoundary")}</p>
      <dl className="workspace-evidence__indicators">
        <Indicator title="demoCosts.productCount" href="#/products/revisions" state={products.state} />
        <Indicator title="demoCosts.materialCount" href="#/materials" state={materials.state} />
        <Indicator title="demoCosts.certificateCount" href="#/certificates" state={certificates.state} />
        <Indicator title="demoCosts.exceptionCount" href="#/exceptions" state={exceptions.state} />
        <Indicator title="demoCosts.passportCount" href={canManage ? "#/passports" : "#/products"} />
      </dl>
      <a className="btn" href="#/results">{t("directory.results")}</a>
    </section>
    <WorkspaceCosts sample={materials} />
  </>;
}
