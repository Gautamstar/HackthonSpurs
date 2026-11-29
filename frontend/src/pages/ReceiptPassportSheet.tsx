import { LogoIcon } from "../components/icons";
import { passportFieldValue, type PassportField } from "../data/dpp/lineQuantity";
import type { ObservedField } from "../api/observations";
import { passportValue } from "../data/dpp/receiptBuyer";
import { receiptLocation, sourceLabel } from "../data/ficheSource";
import { t } from "../i18n/messages";
import { term } from "./fiche/labels";
import "../components/PassportView.css";

const DOCUMENT_FIELDS = new Set(["documentType", "invoiceNumber", "documentDate", "partId", "productId",
  "description", "supplier", "supplierName"]);
const PREFERRED_FIELDS = ["declaredOrigin", "quantity", "unitCost", "extendedCost"];

/** Put origin, quantity and costs first, without changing the selection or combining distinct fields. */
function rank(field: ObservedField) {
  const rank = PREFERRED_FIELDS.indexOf(field.field);
  return rank < 0 ? PREFERRED_FIELDS.length : rank;
}

/** Print a selected literal with just its source coordinates, never an unselected excerpt or consent status. */
function SheetFact({ field }: { field: PassportField }) {
  return <div className="pp__field">
    <dt>{term(field.field)}</dt><dd>
      <span className={field.field === "lotId" ? "pp__value mono" : "pp__value"}>{passportFieldValue(field)}</span>
      {field.correctedFrom && <span className="pp__source">{t("reviewedPart.label")}</span>}
      <span className="pp__source">{t("passportView.source")} {field.evidence.filter(e => receiptLocation(e.locator))
        .map(e => sourceLabel(e.locator)).join(" · ")}</span>
    </dd>
  </div>;
}

/** Render the sample's buyer-sheet layout using only selected, provisional facts from the current receipt. */
export function ReceiptPassportSheet({ fields }: { fields: PassportField[] }) {
  const reviewed = fields.some(f => f.field === "partId" && !!f.correctedFrom);
  const code = passportValue(fields, ["partId", "productId"]);
  const description = passportValue(fields, ["description"]);
  const supplier = passportValue(fields, ["supplier", "supplierName"]);
  const hs = fields.find(f => f.field === "documentConfirmedHs");
  const lots = fields.filter(field => field.field === "lotId");
  const details = fields.filter(field => DOCUMENT_FIELDS.has(field.field));
  const product = fields.filter(field => field.field !== "lotId" && field.field !== "documentConfirmedHs" && !DOCUMENT_FIELDS.has(field.field))
    .sort((a, b) => rank(a) - rank(b));
  return <article className="pp receipt-pp__sheet" data-receipt-buyer-sheet>
    <header className="pp__head">
      <div className="pp__brand"><LogoIcon size={16} /><span>{supplier ? t("receiptPassport.declaredSupplier", supplier) : t("receiptPassport.title")}</span></div>
      <h3 className="pp__name">{description || code || t("receiptPassport.title")}</h3>
      {code && description && <div className="pp__id">{t("pp.dppFor")} <span className="mono">{code}</span></div>}
      {reviewed && <small>{t("reviewedPart.label")}</small>}
    </header>
    {(product.length > 0 || !fields.length) && <section className="pp__section">
      <h4>{t("pp.productData")}</h4>
      {product.length ? <dl className="pp__fields">
        {product.map((field, i) => <SheetFact field={field} key={i} />)}
      </dl> : <p className="pp__empty">{t("pp.noFields")}</p>}
    </section>}
    {hs && <section className="pp__section"><h4>{t("receiptPassport.documentHs")}</h4>
      <dl className="pp__fields"><SheetFact field={hs} /></dl></section>}
    {lots.length > 0 && <section className="pp__section">
      <h4>{t("receiptPassport.lots")}</h4>
      <dl className="pp__fields">{lots.map((field, i) => <SheetFact field={field} key={i} />)}</dl>
    </section>}
    {details.length > 0 && <details className="pp__section receipt-pp__identification">
      <summary>{t("receiptPassport.documentFields")}</summary>
      <dl className="pp__fields">{details.map((field, i) => <SheetFact field={field} key={i} />)}</dl>
    </details>}
    <footer className="pp__foot">{t("receiptPassport.previewNote")}</footer>
  </article>;
}
