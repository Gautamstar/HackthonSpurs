import { bucketOf } from "../evidence";
import type { BomLine, ReviewItem } from "../types";
import { endDate, sourceOf, valuesOf, type Value } from "./accept";
import { ISO_CLAIM, REGION_CLAIM } from "./classify";
import { companyWords, sameCompany } from "./company";
import { normalizeOrigin } from "./text";
import { issue, outsideRegion, unchecked, type Issue, type IssueContext } from "./issues";

interface Claim {
  item: ReviewItem;
  claim: Value;
}

/** Documents about this company's ISO 9001 certificate: certificates, and notices that mention the standard. */
function isoDocuments(c: IssueContext, company: string) {
  return c.items.filter((i) => {
    const about = i.docType === "ISO 9001 certificate"
      || (i.docType === "Supplier notice" && i.fields.some((f) => f.key === "standard"));
    const names = [i.supplier, ...valuesOf(i, "organization", c.decisions, c.secondReviewer).map((v) => v.value)];
    return about && names.some((name) => sameCompany(name, company));
  });
}

/** A certificate supports a claim only while its stated end date has not passed. */
function isoSupported(c: IssueContext, company: string) {
  return isoDocuments(c, company).some((i) => {
    const end = endDate(i, c.decisions, c.secondReviewer);
    return i.docType === "ISO 9001 certificate" && !!end?.accepted && end.value >= c.today;
  });
}

function isoIssue(c: IssueContext, claims: Claim[]): Issue {
  const company = claims[0].item.supplier;
  const expired = isoDocuments(c, company).flatMap((item) => {
    const end = endDate(item, c.decisions, c.secondReviewer);
    return end && end.value < c.today ? [{ item, end }] : [];
  });
  const documents = [...claims.map((x) => x.item), ...expired.map((x) => x.item)];
  const sources = [...claims.map((x) => sourceOf(x.item, x.claim.field)), ...expired.map((x) => sourceOf(x.item, x.end.field))];
  return issue(documents, sources, {
    topic: "Claim", severity: "high",
    title: `ISO 9001 claim by ${company} is not supported`,
    body: (expired.length
      ? `The certificate uploaded for this company expired ${expired[0].end.value}.`
      : "No uploaded ISO 9001 certificate for this company has an approved end date that is still current.")
      + unchecked(claims.every((x) => x.claim.accepted)),
    nextStep: "Upload a current certificate, or withdraw the claim.",
  });
}

function regionIssue(c: IssueContext, claims: Claim[], unproven: BomLine[]): Issue | undefined {
  const against = c.items.flatMap((item) => valuesOf(item, "origin", c.decisions, c.secondReviewer)
    .filter((v) => outsideRegion(v.value)).map((v) => ({ item, v })));
  const lines = c.bom.filter((l) => bucketOf(l) === "stated_outside");
  if (!against.length && !lines.length && !unproven.length) return undefined;
  const contradicted = against.length > 0 || lines.length > 0;
  const countries = [...new Set([...against.map((a) => a.v.value),
    ...lines.map((l) => normalizeOrigin(l.evidencedCountry!) ?? l.evidencedCountry!)])];
  return issue(
    [...claims.map((x) => x.item), ...against.map((a) => a.item)],
    [...claims.map((x) => sourceOf(x.item, x.claim.field)), ...against.map((a) => sourceOf(a.item, a.v.field)), ...lines.map((l) => l.source)],
    {
      topic: "Claim", severity: contradicted ? "high" : "medium",
      title: contradicted ? "Regional supply claim conflicts with the documents" : "Regional supply claim is not demonstrated",
      body: (contradicted
        ? `Documents state origin in ${countries.join(", ")}.`
        : `${unproven.length} BOM lines have no proof of CUSMA origin.`) + unchecked(claims.every((x) => x.claim.accepted)),
      nextStep: "Correct the claim, or collect evidence for every material.",
    });
}

/** Statements in company material that certificates and origin records do not back up. */
export function claimIssues(c: IssueContext, unproven: BomLine[]): Issue[] {
  const all: Claim[] = c.items.flatMap((item) =>
    valuesOf(item, "claim", c.decisions, c.secondReviewer).map((claim) => ({ item, claim })));
  const found: Issue[] = [];
  const iso = new Map<string, Claim[]>();
  for (const x of all.filter((x) => x.claim.field.value === ISO_CLAIM)) {
    const key = companyWords(x.item.supplier).join(" ");
    iso.set(key, [...(iso.get(key) ?? []), x]);
  }
  for (const claims of iso.values()) {
    if (!isoSupported(c, claims[0].item.supplier)) found.push(isoIssue(c, claims));
  }
  const region = all.filter((x) => x.claim.field.value === REGION_CLAIM
    && sameCompany(x.item.supplier, c.manufacturer));
  const regional = region.length ? regionIssue(c, region, unproven) : undefined;
  return regional ? [...found, regional] : found;
}
