import type { TrackerLine } from "../api/productTracker";
import type { TrackerContext } from "../data/trackerAddress";
import { trackerPin } from "../data/trackerNavigation";
import { originAction, trackerAmount, trackerLineLabel } from "../data/trackerPresentation";
import { getLanguage } from "../i18n/locale";
import { t, type MessageKey } from "../i18n/messages";
import { TrackerInputDetails } from "./TrackerInputDetails";
import { TrackerMaterialAction } from "./TrackerMaterialAction";

const columns = ["tracker.materialColumn", "tracker.supplierLotColumn", "tracker.extendedCost", "tracker.originColumn",
  "tracker.nextColumn"] satisfies MessageKey[];

/** Show reported quantity and unit without inventing either if the BOM omitted it. */
function quantityText(quantity: number | null, unit: string | null) {
  const number = quantity == null ? t("tracker.unknown") :
    new Intl.NumberFormat(getLanguage(), { maximumFractionDigits: 8 }).format(quantity);
  return `${number} · ${unit ?? t("tracker.unitUnknown")}`;
}

interface InputsProps {
  lines: TrackerLine[];
  context?: TrackerContext;
  openIndex?: number;
  inspect?: (index: number) => void;
  close?: () => void;
}

/** Render one business row and its optional source disclosure. A source pin is never fabricated for a legacy input. */
function InputRecord({ line, index, context, openIndex, inspect, close }: Omit<InputsProps, "lines"> & { line: TrackerLine; index: number }) {
  const supplier = [line.supplier, line.supplierId].filter(Boolean).join(" · ");
  const label = trackerLineLabel(line, index);
  const expanded = openIndex === index;
  const exact = context && trackerPin(line.observation, context.selection.bomReceiptId);
  const cost = line.extendedCost;
  const detailsId = `tracker-details-${index}`;
  return <tbody role="rowgroup">
    <tr role="row">
      <th role="rowheader" scope="row">
        <strong>{label}</strong>
        {line.description && <span>{line.description}</span>}
        <small>{t("tracker.quantity")}: {quantityText(line.quantity, line.unit)}</small>
      </th>
      <td role="cell">
        <span className="tracker-mobile-label" aria-hidden="true">{t(columns[1])}</span>
        <span>{supplier || t("tracker.unknown")}</span>
        <small>{t("tracker.lot")}: {line.lotId ?? t("tracker.unknown")}</small>
      </td>
      <td role="cell" className="tracker-input-cost">
        <span className="tracker-mobile-label" aria-hidden="true">{t(columns[2])}</span>
        <strong>{trackerAmount(cost?.amount ?? null, cost?.currency ?? null)}</strong>
        <small>{cost ? t(`tracker.basis.${cost.basis}`) : t("tracker.gap.lineCost")}</small>
      </td>
      <td role="cell" className="tracker-input-origin">
        <span className="tracker-mobile-label" aria-hidden="true">{t(columns[3])}</span>
        <strong>{t(`tracker.origin.${line.originStatus}`)}</strong>
        {line.originCountry && line.originStatus !== "unknown" && <small>{t("tracker.country")}: {line.originCountry}</small>}
        {line.originStatus === "unknown" && <small>{originAction(line)}</small>}
      </td>
      <td role="cell" className="tracker-input-actions">
        <span className="tracker-mobile-label" aria-hidden="true">{t(columns[4])}</span>
        <TrackerMaterialAction line={line} index={index} context={context} channel="material"
          inspect={() => expanded ? close?.() : inspect?.(index)} expanded={expanded} />
        {exact && <button type="button" className="btn btn--sm" aria-controls={detailsId} aria-expanded={expanded}
          onClick={() => expanded ? close?.() : inspect?.(index)}>{t("tracker.detailsFor", label)}</button>}
      </td>
    </tr>
    <tr role="row" className="tracker-detail-row" hidden={!expanded} id={detailsId}>
      <td role="cell" colSpan={columns.length}>{expanded && <TrackerInputDetails line={line} index={index} />}</td>
    </tr>
  </tbody>;
}

/** Keep every selected BOM input in physical order, including zero, missing costs and unresolved proof. */
export function TrackerInputs({ lines, ...options }: InputsProps) {
  return <section className="panel private-proof tracker-table-panel" aria-labelledby="tracker-inputs">
    <h2 id="tracker-inputs">{t("tracker.inputs", lines.length)}</h2>
    {lines.length > 0 ? <table className="tracker-table" role="table" aria-labelledby="tracker-inputs">
      <thead role="rowgroup"><tr role="row">{columns.map(key => <th key={key} role="columnheader" scope="col">{t(key)}</th>)}</tr></thead>
      {lines.map((line, index) => <InputRecord key={index} line={line} index={index} {...options} />)}
    </table> : <p>{t("tracker.noInputs")}</p>}
  </section>;
}
