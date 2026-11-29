import { useMemo } from "react";
import { useLanguage } from "../../i18n/locale";
import { t as msg } from "../../i18n/messages";
import { useToday } from "./useToday";
import { useSettings } from "../settings";
import type { DemoData, ReviewItem } from "../types";
import { decisionKey } from "./accept";
import { applyToBom, applyToPassport } from "./apply";
import { certificateDates } from "./certificates";
import { extract } from "./extract";
import { hsItems, hsTargets, type Resolution } from "./hsCodes";
import { hsIssues } from "./hsIssues";
import { findIssues } from "./issues";
import { moneyAtStake } from "./money";
import { originConflicts } from "./originConflicts";
import { applyOriginChoices, originConflictIssues } from "./originDecisions";
import { promiseIssues } from "./promiseIssues";
import { useReadings } from "./readings";
import type { Scanned } from "./scanned";
import { useIntakeState, type UploadRecord } from "./store";

const noUploads: UploadRecord[] = [];
const noResolutions: Record<string, Resolution> = {};

/** Drop a trailing "town, province" so findings name the company alone. */
export const shortName = (name: string) => name.replace(/, [^,]+, [A-Z]{2}$/, "");

/**
 * Join synthetic mock uploads to demo records when includeUploads is enabled.
 * Never send or apply mock decisions to the persisted review path.
 */
export function useIntake(demo: DemoData, includeUploads: boolean) {
  const { documents: mockDocuments, decisions, resolutions: saved } = useIntakeState();
  const documents = includeUploads ? mockDocuments : noUploads;
  const resolutions = includeUploads ? saved : noResolutions;
  const { secondReviewer } = useSettings();
  const readings = useReadings(documents);
  const now = useToday();
  // Findings and notes are worded here, so a language change has to rebuild them.
  const language = useLanguage();

  const scanned = useMemo(() => {
    const manufacturer = shortName(demo.passport.manufacturer);
    const known = {
      parts: demo.product.bom.map((l) => l.componentId),
      companies: [...new Set([...demo.product.bom.map((l) => l.supplier), manufacturer])],
      hsTargets: hsTargets(demo.product),
    };
    return documents.flatMap((d): Scanned[] => {
      const r = readings.get(d.id);
      return r?.state === "ready" ? [{ item: extract(d.id, d.name, r.result, known), reading: r.result }] : [];
    });
  }, [documents, readings, demo]);

  return useMemo(() => {
    const uploads: ReviewItem[] = scanned.map((d) => d.item);
    const context = { items: uploads, decisions, secondReviewer, today: now };
    const product = { ...demo.product, bom: applyToBom(demo.product.bom, context) };
    const hs = hsItems({ ...context, product: demo.product, resolutions });
    const chosen = new Map(hs.flatMap((i) => (i.status === "confirmed" ? [[i.id, i.resolution!.code] as const] : [])));
    product.bom = product.bom.map((l) => (chosen.has(l.componentId)
      ? { ...l, suggestedHs: chosen.get(l.componentId)!, hsConfirmed: true } : l));
    const origin = originConflicts({ ...context, productId: demo.product.productId, bom: demo.product.bom, resolutions });
    product.bom = applyOriginChoices(product.bom, origin);
    const issues = [
      ...findIssues({ ...context, bom: product.bom, manufacturer: shortName(demo.passport.manufacturer) }),
      ...originConflictIssues(origin),
      ...hsIssues(hs),
      ...promiseIssues({ ...context, docs: scanned }),
    ];
    const findings = issues.map((i, n) => ({ ...i, code: `U${String(n + 1).padStart(2, "0")}` }));
    const review = [...uploads, ...demo.review];
    return {
      /** The language the findings and notes above were worded in. */
      language,
      review,
      issues,
      hs,
      origin,
      certificates: certificateDates(context),
      money: moneyAtStake(scanned),
      product: { ...product, findings: [...findings, ...product.findings] },
      passport: applyToPassport(demo.passport, {
        ...context,
        // Suppliers belong on the passport only when the bill of materials is for the same product.
        companies: [shortName(demo.passport.manufacturer),
          ...(demo.passport.productId === demo.product.productId ? demo.product.bom.map((l) => l.supplier) : [])],
      }),
      /** Uploads that have no values to review yet. */
      unread: documents.flatMap((d) => {
        const r = readings.get(d.id);
        if (r?.state === "ready") return [];
        const key = r?.state !== "failed" ? "intake.beingRead"
          : r.reason === "failed" ? "intake.readingFailed" : "intake.cannotOpen";
        return [{ ...d, message: msg(key) }];
      }),
      approved: uploads.reduce((n, item) => n + item.fields.filter((f) =>
        ["approved", ...(secondReviewer ? [] : ["corrected"])].includes(decisions[decisionKey(item.id, f.id)]?.status ?? "")).length, 0),
      pending: review.reduce((n, item) => n + item.fields.filter((f) =>
        (decisions[decisionKey(item.id, f.id)]?.status ?? "pending") === "pending").length, 0),
    };
  }, [demo, scanned, documents, readings, decisions, resolutions, secondReviewer, now, language]);
}
