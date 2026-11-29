import { t as msg } from "../i18n/messages";
import { useState, type ReactNode } from "react";
import type { ProductEvidence as Product } from "../data/types";
import { cad, numberSources, summarize } from "../data/evidence";
import { BomTable, SourcesList } from "./BomTable";
import { CertificationDraft } from "./CertificationDraft";
import { CostLedger } from "./CostLedger";
import { FindingsPanel } from "./FindingCard";
import { GapPlanner } from "./GapPlanner";
import { HsCodes } from "./HsCodes";
import { Margin } from "./Margin";
import type { HsItem } from "../data/intake/hsCodes";
import { OriginConflicts } from "./OriginConflicts";
import type { OriginConflict } from "../data/intake/originConflicts";
import { SupplierView } from "./SupplierView";
import "./ProductEvidence.css";

type TabId = "plan" | "suppliers" | "bom" | "sources" | "certification" | "hs" | "origin" | "margin";

/** Focus the element at the supplied ID after rendering and position it using the selected block alignment. */
function focusLater(id: string, block: ScrollLogicalPosition) {
  window.requestAnimationFrame(() => {
    const el = document.getElementById(id);
    if (!el) return;
    el.scrollIntoView({ block, behavior: "smooth" });
    el.focus({ preventScroll: true });
  });
}

/** Render the given product's evidence, findings, cost and supplier workspaces. */
export function ProductEvidence({ product, hs, origin, manufacturer, canEdit, canDecide, receiptPanel }: {
  product: Product; hs: HsItem[]; origin: OriginConflict[]; manufacturer: string; canEdit: boolean;
  /** Whether HS code and origin choices can be recorded in this browser. */
  canDecide: boolean; receiptPanel?: ReactNode;
}) {
  const { total, byBucket } = summarize(product.bom);
  const highCount = product.findings.filter((f) => f.severity === "high").length;
  const bom = [...product.bom].sort((a, b) => b.costCad - a.costCad);
  const { list: sources, numberOf } = numberSources(bom, product.findings);

  const [tab, setTab] = useState<TabId>("plan");
  /** Open the evidence tab and focus the citation with the given number. */
  const goToSource = (n: number) => {
    setTab("sources");
    focusLater(`src-${n}`, "center");
  };
  /** Open the supplier section and focus its content. */
  const goToSuppliers = () => {
    setTab("suppliers");
    focusLater("tabs", "start");
  };
  /** Open the certification checklist and focus its section. */
  const goToCertification = () => {
    setTab("certification");
    focusLater("tabs", "start");
  };
  const tabs: { id: TabId; label: string; count?: number }[] = [
    { id: "plan", label: msg("productEvidence.substantiationPlan") },
    { id: "suppliers", label: msg("productEvidence.supplierDeclarations") },
    { id: "bom", label: msg("bomTable.billOfMaterials"), count: product.bom.length },
    // Prices are shown to administrators only.
    ...(canEdit && product.costing ? [{ id: "margin" as const, label: msg("margin.tab") }] : []),
    { id: "origin", label: msg("origin.tab"), count: origin.filter((x) => x.status !== "resolved").length },
    { id: "hs", label: msg("hs.tab"), count: hs.filter((i) => i.status === "conflict" || i.status === "reopened").length },
    { id: "sources", label: msg("bomTable.sources"), count: sources.length },
    { id: "certification", label: msg("productEvidence.certificationDraft") },
  ];

  return (
    <div className="pe">
      <header className="pe__head">
        <div className="crumbs">
          <a href="#/products">{msg("productEvidence.products")}</a>
          <span aria-hidden="true">/</span>
          <span>{product.productId}</span>
        </div>
        <div className="pe__titlerow">
          <div>
            <p className="pe__kind">{msg("productEvidence.product")}</p>
            <h1>
              <span className="pe__id">{product.productId}</span> {product.description}
            </h1>
          </div>
          <div className="pe__actions">
            <button type="button" className="btn" onClick={goToSuppliers}>
              {msg("productEvidence.draftSupplierRequests")}
            </button>
            <button type="button" className="btn btn--primary" onClick={goToCertification}>
              {msg("productEvidence.prepareCertificationDraft")}
            </button>
          </div>
        </div>
      </header>

      {receiptPanel}

      <section className="panel recform" aria-label={msg("productEvidence.productDetails")}>
        <dl className="recform__grid">
          <div>
            <dt>{msg("productEvidence.customer")}</dt>
            <dd>{product.customer}</dd>
          </div>
          <div>
            <dt>{msg("productEvidence.customerPart")}</dt>
            <dd className="mono">{product.customerPart}</dd>
          </div>
          <div>
            <dt>{msg("productEvidence.drawing")}</dt>
            <dd className="mono">{product.drawing}</dd>
          </div>
          <div>
            <dt>{msg("productEvidence.bOMLines")}</dt>
            <dd>{product.bom.length}</dd>
          </div>
          <div>
            <dt>{msg("productEvidence.standardMaterialCost")}</dt>
            <dd>{cad(total)} {msg("productEvidence.unit")}</dd>
          </div>
          <div>
            <dt>{msg("productEvidence.openFindings")}</dt>
            <dd>
              {product.findings.length} ({highCount} {msg("productEvidence.high")}
            </dd>
          </div>
        </dl>
        <p className="pe__caveat">{msg("productEvidence.notAnRVCResultOrACustoms")}</p>
      </section>

      <div className="pe__top">
        <CostLedger bom={product.bom} />

        <FindingsPanel findings={product.findings} numberOf={numberOf} onOpenSource={goToSource} />
      </div>

      <div className="panel panel--flush rectabs">
        <div className="tabs" role="tablist" aria-label={msg("productEvidence.productRecords")} id="tabs" tabIndex={-1}>
          {tabs.map((t) => (
            <button
              key={t.id}
              type="button"
              role="tab"
              id={`tab-${t.id}`}
              aria-selected={tab === t.id}
              aria-controls={`panel-${t.id}`}
              className="tab"
              onClick={() => setTab(t.id)}
            >
              {t.label}
              {t.count !== undefined ? <span className="tab__count">{t.count}</span> : null}
            </button>
          ))}
        </div>
        <div className="tabpanel" role="tabpanel" id={`panel-${tab}`} aria-labelledby={`tab-${tab}`}>
          {tab === "plan" ? (
            <GapPlanner bom={product.bom} total={total} proven={byBucket.evidenced_cusma} />
          ) : null}
          {tab === "suppliers" ? (
            <SupplierView bom={product.bom} productId={product.productId} />
          ) : null}
          {tab === "bom" ? (
            <BomTable bom={bom} total={total} numberOf={numberOf} onOpenSource={goToSource} />
          ) : null}
          {tab === "margin" && canEdit && product.costing ? <Margin bom={product.bom} costing={product.costing} /> : null}
          {tab === "origin" ? <OriginConflicts conflicts={origin} canEdit={canDecide} /> : null}
          {tab === "hs" ? <HsCodes items={hs} canEdit={canDecide} /> : null}
          {tab === "sources" ? (
            <SourcesList sources={sources} />
          ) : null}
          {tab === "certification" ? (
            <CertificationDraft key={product.productId} product={product} manufacturer={manufacturer} canEdit={canEdit}
              onOpenSuppliers={goToSuppliers} />
          ) : null}
        </div>
      </div>
    </div>
  );
}
