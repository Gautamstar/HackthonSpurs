import type { BomLine, Costing } from "./types";

/** What-if assumptions typed by a person. They are never saved. */
export interface Scenario {
  /** CAD for one unit of the sale currency. */
  rate: number;
  /** Include the surtaxes on record. */
  surtax: boolean;
  /** A replacement cost for one line, per finished unit in CAD. */
  swap?: { componentId: string; costCad: number };
}

/** The planning view: the planned rate with nothing added or replaced. */
export const planned = (c: Costing): Scenario => ({ rate: c.fx, surtax: false });

/** A line's cost per unit under the scenario, with any surtax kept separate. A replaced line carries neither. */
export function lineCost(line: BomLine, c: Costing, s: Scenario) {
  if (s.swap?.componentId === line.componentId) return { base: s.swap.costCad, surtax: 0 };
  const base = c.fxLines.includes(line.componentId) ? (line.costCad * s.rate) / c.fx : line.costCad;
  const rate = s.surtax ? c.surtaxes.find((x) => x.componentId === line.componentId)?.rate ?? 0 : 0;
  return { base, surtax: base * rate };
}

/** Revenue, cost and margin per finished unit, in CAD. */
export function margin(bom: BomLine[], c: Costing, s: Scenario) {
  const lines = bom.map((line) => lineCost(line, c, s));
  const material = lines.reduce((sum, l) => sum + l.base, 0);
  const surtax = lines.reduce((sum, l) => sum + l.surtax, 0);
  const cost = material + surtax + c.conversionCad;
  const revenue = c.price * s.rate;
  return { revenue, material, surtax, cost, margin: revenue - cost, share: revenue ? (revenue - cost) / revenue : 0 };
}

/** The lowest price, in the sale currency, that reaches the target margin share. */
export function minimumPrice(cost: number, target: number, rate: number) {
  return target >= 0 && target < 1 && rate > 0 ? cost / (1 - target) / rate : undefined;
}
