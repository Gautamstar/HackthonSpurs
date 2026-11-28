import type { Fragment, WorkbookSheet } from "../api/types";

const absenceLabels = {
  blank: "Empty",
  formulaUnavailable: "Formula cache unavailable",
  formulaCachedEmptyText: "Formula cache contains empty text",
} satisfies Record<WorkbookSheet["nonValueCells"][number]["state"], string>;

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
  return <section aria-label="Native workbook evidence">
    <h3>Native workbook evidence</h3>
    <p>Stored cell values, not formatted Excel display. Formula caches can be stale; formulas were not calculated.</p>
    {sheets.map((sheet) => {
      const cells = values.get(sheet.name) ?? [];
      if (sheet.visibility !== "visible")
        return <p key={sheet.name}><strong>{sheet.name}</strong> · {sheet.visibility === "veryHidden" ? "Very hidden" : "Hidden"} · Not read</p>;
      return <details key={sheet.name} open={sheet.name === firstVisible}>
        <summary>{sheet.name} · {cells.length} stored values</summary>
        {cells.length > 0 && <table>
          <caption>Stored values in {sheet.name}</caption>
          <thead><tr><th scope="col">Cell</th><th scope="col">Value</th><th scope="col">Stored as</th></tr></thead>
          <tbody>{cells.map(({ address, text, cell }) => <tr key={address}>
            <th scope="row">{address}</th>
            <td style={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere" }}>{text}</td>
            <td>{cell.kind}{cell.source === "formulaCache" && " · Formula cache"}</td>
          </tr>)}</tbody>
        </table>}
        {sheet.nonValueCells.length > 0 && <>
          <h4>Explicit cells without a nonempty value</h4>
          <ul>{sheet.nonValueCells.map(({ address, state }) =>
            <li key={address}><strong>{address}</strong> · {absenceLabels[state]}</li>,
          )}</ul>
        </>}
      </details>;
    })}
  </section>;
}
