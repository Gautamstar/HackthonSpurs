import { bucketOf } from "../evidence";
import type { Finding, ProductEvidence, ReviewItem, SourceRef } from "../types";
import { endDate, inForce, NEEDS_END_DATE, sourceOf, valuesOf, type Decisions } from "./accept";
import { SOON_DAYS, SUBJECT } from "./certificates";
import { claimIssues } from "./claimIssues";
import { findCountry, normalizeOrigin } from "./text";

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
export const unchecked = (accepted: boolean) => (accepted ? "" : " Read by a text rule and not yet reviewed.");

export function issue(documents: ReviewItem[], sources: SourceRef[], rest: Omit<Finding, "code" | "sources">): Issue {
  return { ...rest, sources, documents: documents.map((d) => d.id) };
}

function expiryIssues(c: IssueContext): Issue[] {
  const soon = new Date(`${c.today}T00:00:00Z`);
  soon.setUTCDate(soon.getUTCDate() + SOON_DAYS);
  const limit = soon.toISOString().slice(0, 10);
  return c.items.flatMap((item) => {
    const end = endDate(item, c.decisions, c.secondReviewer);
    if (!end || end.value > limit) return [];
    const expired = end.value < c.today;
    const what = SUBJECT[item.docType] ?? item.docType;
    return [issue([item], [sourceOf(item, end.field)], {
      topic: "Expiry", due: end.value,
      severity: expired ? "high" : "medium",
      title: `${what} ${expired ? "expired" : "expires"} ${end.value}`,
      body: `${item.supplier}, ${item.file}.${unchecked(end.accepted)}`,
      nextStep: expired ? "Request the renewed certificate and stop relying on this one." : "Request the renewal before it lapses.",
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
        title: `${item.docType} has no ${end ? "approved" : "readable"} end date`,
        body: `${item.supplier}, ${item.file}.${blocks ? " Its origin statement is not applied to the bill of materials." : ""}`,
        nextStep: end ? "Check the end date against the source and approve it." : "Check the original for a validity period.",
      }));
    }
    for (const w of item.warnings ?? []) {
      found.push(issue([item], [{ file: item.file, where: w.where, documentId: item.documentId }], {
        topic: "Reading", severity: "medium", title: `Part of ${item.file} could not be read`,
        body: w.message, nextStep: "Check the original page by hand.",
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
        title: `Origin unknown${parts.length ? ` for ${parts.join(", ")}` : ""}`,
        body: `${item.supplier} does not establish where the goods come from (${item.file}).${unchecked(gaps.every((v) => v.accepted))}`,
        nextStep: "Request an origin declaration naming the manufacturer.",
      }));
    }
    for (const v of origins.filter((o) => !normalizeOrigin(o.value))) {
      found.push(issue([item], [sourceOf(item, v.field)], {
        topic: "Origin", severity: "medium", title: `Origin "${v.value}" is not a recognised country`,
        body: `It is not applied to the bill of materials (${item.file}).`,
        nextStep: "Correct it to a country name, or to Unknown.",
      }));
    }
    for (const v of outside) {
      found.push(issue([item], [sourceOf(item, v.field)], {
        topic: "Origin", severity: "medium",
        title: /melt|cast/i.test(v.field.label) ? `Metal melted or cast in ${v.value}` : `Mill certificate states ${v.value}`,
        body: `Outside Canada, the United States and Mexico (${item.file}).${unchecked(v.accepted)}`,
        nextStep: "Check which lots went into the product before relying on a regional origin.",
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
