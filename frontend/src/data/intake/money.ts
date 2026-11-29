import type { SourceRef } from "../types";
import { companyWords } from "./company";
import { sectionsIn, type Scanned } from "./scanned";
import { amountOf, rowsOf, type Row } from "./tables";

/** Cash the documents suggest may be recoverable. Amounts are CAD unless the currency column says otherwise. */
export type MoneyItem = { id: string; amount: number; currency: string; sources: SourceRef[]; documents: string[] } & (
  | { kind: "duplicate"; vendor: string; invoice: string; replacement: string; credit: boolean }
  | { kind: "surtax"; rate: number; fee?: number }
);

interface Payment {
  vendor: string;
  invoice: string;
  amount: number;
  currency: string;
  /** The currency the invoice was raised in, which may differ from the amount's. */
  billed: string;
  /** A credit note, refund or voided entry. */
  reversal: boolean;
  source: SourceRef;
  document: string;
}

/** Column positions in a table that lists invoices and their payment, or undefined when it is not one. */
function columns(header: Row) {
  const find = (pattern: RegExp) => header.cells.findIndex((c) => pattern.test(c.trim()));
  // A name column is preferred, because "Vendor" alone often holds a short code.
  const named = find(/^(?:vendor|supplier) name$/i);
  const found = {
    vendor: named >= 0 ? named : find(/^(?:supplier|vendor)$/i),
    invoice: find(/^invoice (?:no\.?|number|#)$/i),
    total: find(/^total cad$/i),
    anyTotal: find(/^(?:total|amount)$/i),
    currency: find(/^(?:cur\.?|currency)$/i),
    paid: find(/^(?:paid date|date paid)$/i),
    status: find(/^status$/i),
    type: find(/^(?:type|entry type|document type)$/i),
  };
  return found.vendor >= 0 && found.invoice >= 0 && found.paid >= 0 && (found.total >= 0 || found.anyTotal >= 0)
    ? found : undefined;
}

const REVERSAL = /credit (?:memo|note)|refund|revers|void|cancel/i;

/** Invoice rows that record a payment date, and rows that take a charge back. */
function paymentsIn({ item, reading }: Scanned): Payment[] {
  const open = new Map<string, NonNullable<ReturnType<typeof columns>>>();
  return rowsOf(reading).flatMap((row) => {
    const header = columns(row);
    if (header) {
      open.set(row.table, header);
      return [];
    }
    const at = open.get(row.table);
    if (!at) return [];
    const cell = (i: number) => row.cells[i]?.trim() ?? "";
    const amount = amountOf(cell(at.total >= 0 ? at.total : at.anyTotal));
    const reversal = (amount ?? 0) < 0 || REVERSAL.test(`${cell(at.status)} ${cell(at.type)}`);
    if (!cell(at.vendor) || !cell(at.invoice) || !amount || (!cell(at.paid) && !reversal)) return [];
    return [{
      vendor: cell(at.vendor), invoice: cell(at.invoice), amount, reversal,
      currency: at.total >= 0 ? "CAD" : cell(at.currency) || "CAD", billed: cell(at.currency).toUpperCase(),
      source: { file: item.file, where: row.where, documentId: item.documentId }, document: item.id,
    }];
  });
}

/** "INV-1-R2" is revision 2 of "INV-1". */
function revisionOf(invoice: string) {
  // A separator and a short number are required, so ordinary numbers such as "AR1001" are left whole.
  const m = invoice.match(/^(.+?)[-/ ]R(\d{1,2})$/i);
  return m ? { base: m[1].toUpperCase(), revision: Number(m[2]) } : { base: invoice.toUpperCase(), revision: 0 };
}

/** A statement line showing the same amount as an unapplied credit. */
function creditFor(docs: Scanned[], payment: Payment) {
  const digits = payment.amount.toFixed(2);
  const grouped = digits.replace(/\B(?=(\d{3})+(?!\d)\.)/g, ",");
  const vendor = companyWords(payment.vendor).join(" ");
  const named = docs.filter((d) => d.item.id !== payment.document
    && sectionsIn([d]).some(({ section }) => section.flat.toLowerCase().includes(vendor)));
  return sectionsIn(named).find(({ section }) => {
    const at = section.flat.search(/unapplied/i);
    if (at < 0) return false;
    const near = section.flat.slice(Math.max(0, at - 120), at + 160);
    return near.includes(grouped) || near.includes(digits);
  });
}

/**
 * An invoice and its revision that were both paid. Repeats of one number are left alone, because
 * instalments and copied registers look the same.
 */
function duplicates(docs: Scanned[]): MoneyItem[] {
  const groups = new Map<string, Payment[]>();
  for (const p of docs.flatMap(paymentsIn)) {
    const key = `${companyWords(p.vendor).join(" ")}|${revisionOf(p.invoice).base}`;
    groups.set(key, [...(groups.get(key) ?? []), p]);
  }
  return [...groups.entries()].flatMap(([key, rows]): MoneyItem[] => {
    if (rows.some((p) => p.reversal)) return [];
    // One entry per number. A number seen with two amounts is being paid in parts.
    const numbers = new Map(rows.map((p) => [p.invoice.toUpperCase(), p]));
    if (rows.some((p) => numbers.get(p.invoice.toUpperCase())!.amount !== p.amount)) return [];
    const ordered = [...numbers.values()].sort((a, b) => revisionOf(a.invoice).revision - revisionOf(b.invoice).revision);
    const first = ordered[0];
    const second = ordered[ordered.length - 1];
    if (ordered.length < 2 || first.billed !== second.billed || first.currency !== second.currency) return [];
    const credit = creditFor(docs, first);
    const creditSource = credit && { file: credit.item.file, where: credit.section.where, documentId: credit.item.documentId };
    return [{
      id: `duplicate|${key}`, kind: "duplicate", vendor: first.vendor, invoice: first.invoice, replacement: second.invoice,
      amount: first.amount, currency: first.currency, credit: !!credit,
      sources: [first.source, second.source, ...(creditSource ? [creditSource] : [])],
      documents: [first.document, second.document, ...(credit ? [credit.item.id] : [])],
    }];
  });
}

const SURTAX = /surtax.{0,140}?(\d{1,2}) ?%\D{0,40}?((?:\d{1,3}(?:,\d{3})+|\d+)\.\d{2})/i;
/** The fee must follow talk of the application, so an ordinary brokerage fee is not picked up. */
const FEE = /(?:application|remission)(?:(?!brokerage).){0,120}?\bfee\b(?:(?!brokerage).){0,40}?CAD ?((?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d{2})?)/i;
/** Wording of an entry that charged duties, as opposed to a bulletin that describes them. */
const CHARGED = /duties and taxes (?:paid|payable)|total duties/i;
/** Words showing the number after a rate is the value it applies to, or a limit. */
const BASE = /\bvalue\b|\bon\b|\bworth\b|up to|exceed/i;

/** Surtax paid on an entry, with the quoted cost of asking for it back when a document states one. */
function surtaxes(docs: Scanned[]): MoneyItem[] {
  const sections = sectionsIn(docs);
  const offer = sections.find(({ section }) => /remission/i.test(section.flat) && FEE.test(section.flat));
  const fee = offer ? amountOf(offer.section.flat.match(FEE)![1]) : undefined;
  const found = new Map<string, MoneyItem>();
  const entries = new Set(sections.filter((s) => CHARGED.test(s.section.flat)).map((s) => s.item.id));
  for (const { item, section } of sections) {
    const m = section.flat.match(SURTAX);
    const amount = m && amountOf(m[2]);
    if (!m || !amount || !entries.has(item.id) || BASE.test(m[0].slice(m[0].indexOf("%"), -m[2].length))) continue;
    const id = `surtax|${amount}`;
    const sources = [{ file: item.file, where: section.where, documentId: item.documentId },
      ...(offer ? [{ file: offer.item.file, where: offer.section.where, documentId: offer.item.documentId }] : [])];
    found.set(id, {
      id, kind: "surtax", rate: Number(m[1]), fee, amount, currency: "CAD", sources,
      documents: [item.id, ...(offer ? [offer.item.id] : [])],
    });
  }
  return [...found.values()];
}

export const moneyAtStake = (docs: Scanned[]): MoneyItem[] =>
  [...duplicates(docs), ...surtaxes(docs)].sort((a, b) => b.amount - a.amount);
