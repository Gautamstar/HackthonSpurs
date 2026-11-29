import { t as msg } from "../../i18n/messages";
import { bucketOf } from "../evidence";
import type { Finding, ProductEvidence, ReviewItem, SourceRef } from "../types";
import { endDate, inForce, NEEDS_END_DATE, sourceOf, valuesOf, type Decisions } from "./accept";
import { SOON_DAYS, subjectOf } from "./certificates";
import { claimIssues } from "./claimIssues";
import { findCountry, normalizeOrigin } from "./text";
import { word } from "./words";

export interface Issue extends Omit<Finding, "code"> {
  /** Uploads the issue comes from, so the review queue can show it beside them. */
  documents: string[];
}

export interface IssueContext {
  items: ReviewItem[];
  decisions: Decisions;
  secondReviewer: boolean;
  manufacturer: string;
  bom: ProductEvidence["bom"];
  today: string;
}

const CUSMA_NAMES = new Set(["Canada", "United States", "Mexico"]);

export const outsideRegion = (country: string) => {
  const found = findCountry(country);
  return !!found && !CUSMA_NAMES.has(found.name);
};

/** Note added while nobody has checked the values an issue rests on. */
export const unchecked = (accepted: boolean) => (accepted ? "" : ` ${msg("intake.unchecked")}`);

export function issue(documents: ReviewItem[], sources: SourceRef[], rest: Omit<Finding, "code" | "sources">): Issue {
  return { ...rest, sources, documents: documents.map((d) => d.id) };
}

/** Whole days from one ISO date to another, negative when the second is earlier. */
const daysBetween = (from: string, to: string) => (Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000;

/** Who, what and how urgent, in one line. */
function expiryTitle(company: string, what: string, days: number) {
  if (days === 0) return msg("plain.expiresToday", company, what);
  const n = Math.abs(days);
  if (days < 0) return msg(n === 1 ? "plain.expiredDay" : "plain.expiredDays", company, what, n);
  return msg(n === 1 ? "plain.expiresDay" : "plain.expiresDays", company, what, n);
}

function expiryIssues(c: IssueContext): Issue[] {
  const soon = new Date(`${c.today}T00:00:00Z`);
  soon.setUTCDate(soon.getUTCDate() + SOON_DAYS);
  const limit = soon.toISOString().slice(0, 10);
  return c.items.flatMap((item) => {
    const end = endDate(item, c.decisions, c.secondReviewer);
    if (!end || end.value > limit) return [];
    const expired = end.value < c.today;
    const what = subjectOf(item.docType);
    return [issue([item], [sourceOf(item, end.field)], {
      topic: "Expiry", due: end.value,
      severity: expired ? "high" : "medium",
      title: expiryTitle(word(item.supplier), what, daysBetween(c.today, end.value)),
      body: `${msg("plain.endDate", end.value)}${unchecked(end.accepted)}`,
      nextStep: msg(expired ? "intake.replaceCertificate" : "intake.renewBeforeLapse"),
    })];
  });
}

const CERTIFICATE_TYPES = new Set(["ISO 9001 certificate", "CUSMA certification"]);

/** Documents whose force cannot be established, and pages the reader could not finish. */
function gapIssues(c: IssueContext): Issue[] {
  return c.items.flatMap((item) => {
    const end = endDate(item, c.decisions, c.secondReviewer);
    const countries = valuesOf(item, "origin", c.decisions, c.secondReviewer).filter((v) => v.value !== "Unknown");
    const expired = !!end && end.value < c.today;
    const blocks = NEEDS_END_DATE.has(item.docType) && countries.length > 0 && !expired
      && !inForce(item, c.decisions, c.secondReviewer, c.today);
    const found: Issue[] = [];
    // A value that is not a real date, for example a mistyped correction, must not vanish quietly.
    const unreadable = !end && valuesOf(item, "validTo", c.decisions, c.secondReviewer).length > 0;
    if (blocks || unreadable || (!end && CERTIFICATE_TYPES.has(item.docType))) {
      const lead = countries[0]?.field ?? item.fields[0];
      const source = lead ? sourceOf(item, lead) : { file: item.file, where: "p.1", documentId: item.documentId };
      found.push(issue([item], [source], {
        topic: "Expiry", severity: "medium",
        title: msg(end ? "intake.noApprovedEnd" : "intake.noReadableEnd", word(item.docType)),
        body: `${word(item.supplier)}, ${item.file}.${blocks ? ` ${msg("intake.originNotApplied")}` : ""}`,
        nextStep: msg(end ? "intake.approveEndDate" : "intake.findValidity"),
      }));
    }
    for (const w of item.warnings ?? []) {
      // A table whose rows OCR could not line up is a layout caution, not a missing page.
      const rows = w.code === "ocr_record_boundaries_unverified";
      found.push(issue([item], [{ file: item.file, where: w.where, documentId: item.documentId }], {
        topic: "Reading", severity: "medium",
        title: msg(rows ? "intake.checkRows" : "intake.partUnread", item.file),
        body: w.message, nextStep: msg("intake.checkPage"),
      }));
    }
    // Text that was read but matched none of the rules would otherwise fail silently. Spreadsheets
    // are left out: their cells are checked on their own screen, so an empty rule match is expected.
    if (!item.fields.length && item.previewLines.length && !item.spreadsheet) {
      found.push(issue([item], [{ file: item.file, where: "p.1", documentId: item.documentId }], {
        topic: "Extraction", severity: "medium", title: msg("intake.nothingRecognised", item.file),
        body: msg("intake.nothingRecognisedBody"), nextStep: msg("intake.checkByHand"),
      }));
    }
    return found;
  });
}

function originIssues(c: IssueContext): Issue[] {
  return c.items.flatMap((item) => {
    const origins = valuesOf(item, "origin", c.decisions, c.secondReviewer);
    const notes = valuesOf(item, "originNote", c.decisions, c.secondReviewer);
    const unknown = origins.filter((v) => v.value === "Unknown");
    const outside = origins.filter((v) =>
      (item.docType === "Mill certificate" || /melt|cast/i.test(v.field.label)) && outsideRegion(v.value));
    const found: Issue[] = [];
    const gaps = [...unknown, ...notes];
    if (gaps.length) {
      const parts = [...new Set(unknown.flatMap((v) => v.field.part ?? []))];
      found.push(issue([item], gaps.map((v) => sourceOf(item, v.field)), {
        topic: "Origin", severity: "high",
        title: parts.length ? msg("intake.originUnknownFor", parts.join(", ")) : msg("plain.originUnknown", word(item.supplier)),
        body: `${msg("plain.originBody")}${unchecked(gaps.every((v) => v.accepted))}`,
        nextStep: msg("intake.requestDeclaration"),
      }));
    }
    for (const v of origins.filter((o) => !normalizeOrigin(o.value))) {
      found.push(issue([item], [sourceOf(item, v.field)], {
        topic: "Origin", severity: "medium", title: msg("intake.unrecognisedCountry", v.value),
        body: msg("intake.notApplied", item.file),
        nextStep: msg("intake.correctCountry"),
      }));
    }
    for (const v of outside) {
      found.push(issue([item], [sourceOf(item, v.field)], {
        topic: "Origin", severity: "medium",
        title: msg(/melt|cast/i.test(v.field.label) ? "intake.metalCastIn" : "intake.millStates", v.value),
        body: `${msg("intake.outsideRegion", item.file)}${unchecked(v.accepted)}`,
        nextStep: msg("intake.checkLots"),
      }));
    }
    return found;
  });
}

/** Problems found in the uploaded documents. Each one cites the words it rests on. */
export function findIssues(c: IssueContext): Issue[] {
  const unproven = c.bom.filter((l) => bucketOf(l) === "unproven");
  return [...expiryIssues(c), ...gapIssues(c), ...originIssues(c), ...claimIssues(c, unproven)]
    .sort((a, b) => a.severity.localeCompare(b.severity));
}
