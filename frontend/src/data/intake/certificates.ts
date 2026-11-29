import { t as msg } from "../../i18n/messages";
import type { ReviewItem, SourceRef } from "../types";
import { endDate, sourceOf, type Decisions } from "./accept";
import { word } from "./words";

/** Days before its end date at which a document counts as expiring soon. */
export const SOON_DAYS = 60;

/** What the end date belongs to. A notice or a generic certificate is not itself the thing expiring. */
export function subjectOf(docType: string) {
  if (docType === "Supplier notice") return msg("intake.subjectNotice");
  return docType === "Certificate" ? msg("intake.subjectCertificate") : word(docType);
}

export interface CertificateDate {
  id: string;
  subject: string;
  company: string;
  end: string;
  /** Whole days from today to the end date. Negative once it has passed. */
  days: number;
  /** A person has approved the end date. */
  approved: boolean;
  source: SourceRef;
}

const dayNumber = (iso: string) => Date.parse(`${iso}T00:00:00Z`) / 86_400_000;

/** Every uploaded document with a readable end date, soonest first. */
export function certificateDates(c: { items: ReviewItem[]; decisions: Decisions; secondReviewer: boolean; today: string }) {
  return c.items.flatMap((item): CertificateDate[] => {
    const end = endDate(item, c.decisions, c.secondReviewer);
    return end ? [{
      id: item.id, subject: subjectOf(item.docType), company: word(item.supplier), end: end.value,
      days: dayNumber(end.value) - dayNumber(c.today), approved: end.accepted, source: sourceOf(item, end.field),
    }] : [];
  }).sort((a, b) => a.end.localeCompare(b.end));
}
