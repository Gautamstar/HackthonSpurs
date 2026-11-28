import { t, type MessageKey } from "../i18n/messages";
import type { Fragment, WorkbookSheet } from "../api/types";

const absenceLabels = {
  blank: "workbook.blank",
  formulaUnavailable: "workbook.formulaUnavailable",
  formulaCachedEmptyText: "workbook.formulaCachedEmptyText",
} satisfies Record<WorkbookSheet["nonValueCells"][number]["state"], MessageKey>;

/** Present native worksheet values and explicit absence separately from printed OCR.
 * @param props - Workbook tab metadata and fragments returned by this receipt.
 */
export function WorkbookReading({ sheets, fragments }: { sheets: WorkbookSheet[]; fragments: Fragment[] }) {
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
            <th scope="row">{address}</th>
            <td style={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere" }}>{text}</td>
            <td>{t(`workbook.${cell.kind}`)}{cell.source === "formulaCache" && " · " + t("workbook.cache")}</td>
          </tr>)}</tbody>
        </table>}
        {sheet.nonValueCells.length > 0 && <>
          <h4>{t("workbook.emptyHeading")}</h4>
          <ul>{sheet.nonValueCells.map(({ address, state }) =>
            <li key={address}><strong>{address}</strong> · {t(absenceLabels[state])}</li>,
          )}</ul>
        </>}
      </details>;
    })}
  </section>;
}
