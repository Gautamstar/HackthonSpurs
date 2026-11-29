import { t, type MessageKey } from "../i18n/messages";
import { useEffect, useRef } from "react";
import type { Fragment, WorkbookSheet } from "../api/types";

const absenceLabels = {
  blank: "workbook.blank",
  formulaUnavailable: "workbook.formulaUnavailable",
  formulaCachedEmptyText: "workbook.formulaCachedEmptyText",
} satisfies Record<WorkbookSheet["nonValueCells"][number]["state"], MessageKey>;

/** Present native worksheet values and explicit absence separately from printed OCR.
 * @param props - Workbook tab metadata and fragments returned by this receipt.
 */
export function WorkbookReading({ sheets, fragments, target }: { sheets: WorkbookSheet[]; fragments: Fragment[];
  target?: { sheet: string; range: string } }) {
  const targetCell = useRef<HTMLTableCellElement>(null);
  const blankTarget = useRef<HTMLLIElement>(null);
  const targetSheet = target?.sheet;
  const targetRange = target?.range;
  useEffect(() => {
    const cell = targetCell.current ?? blankTarget.current;
    if (!cell || !targetSheet || !targetRange) return;
    const details = cell.closest("details");
    if (details) details.open = true;
    cell.focus();
  }, [targetSheet, targetRange, fragments]);
  const values = new Map<string, { address: string; text: string; cell: NonNullable<Fragment["cell"]> }[]>();
  for (const fragment of fragments) {
    const { locator, cell, text } = fragment;
    if (locator.kind !== "cells" || !cell) continue;
    if (!values.has(locator.sheet)) values.set(locator.sheet, []);
    values.get(locator.sheet)?.push({ address: locator.range, text, cell });
  }
  const firstVisible = sheets.find((sheet) => sheet.visibility === "visible")?.name;
  return <section aria-label={t("workbook.title")}>
    <h3>{t("workbook.title")}</h3>
    <p>{t("workbook.intro")}</p>
    {sheets.map((sheet) => {
      const cells = values.get(sheet.name) ?? [];
      if (sheet.visibility !== "visible")
        return <p key={sheet.name}><strong>{sheet.name}</strong> · {t(sheet.visibility === "veryHidden" ? "workbook.veryHidden" : "workbook.hidden")} · {t("workbook.notRead")}</p>;
      return <details key={sheet.name} open={sheet.name === firstVisible}>
        <summary>{sheet.name} · {t("workbook.count", cells.length)}</summary>
        {cells.length > 0 && <table>
          <caption>{t("workbook.caption", sheet.name)}</caption>
          <thead><tr><th scope="col">{t("workbook.cell")}</th><th scope="col">{t("workbook.value")}</th><th scope="col">{t("workbook.storedAs")}</th></tr></thead>
          <tbody>{cells.map(({ address, text, cell }) => <tr key={address}>
            <th scope="row" ref={sheet.name === targetSheet && address === targetRange ? targetCell : undefined}
              tabIndex={-1} data-reading-cell={address}>{address}</th>
            <td style={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere" }}>{text}</td>
            <td>{t(`workbook.${cell.kind}`)}{cell.source === "formulaCache" && " · " + t("workbook.cache")}</td>
          </tr>)}</tbody>
        </table>}
        {sheet.nonValueCells.length > 0 && <>
          <h4>{t("workbook.emptyHeading")}</h4>
          <ul>{sheet.nonValueCells.map(({ address, state }) =>
            <li key={address} tabIndex={-1} data-reading-cell={address}
              ref={sheet.name === targetSheet && address === targetRange ? blankTarget : undefined}><strong>{address}</strong> · {t(absenceLabels[state])}</li>,
          )}</ul>
        </>}
      </details>;
    })}
  </section>;
}
