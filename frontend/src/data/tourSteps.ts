import type { MessageKey } from "../i18n/messages";

export interface TourStep {
  /** Page to open first, as a hash route. */
  route: string;
  /** CSS selectors tried in order; the first visible match is pointed at. */
  targets: string[];
  title: MessageKey;
  body: MessageKey;
}

/** The guided tour, in the order a first-time visitor would use the workspace. */
export const TOUR_STEPS: TourStep[] = [
  { route: "#/workspace", targets: ["#workspace-automation-title", ".private-proof header"], title: "tour.kpis.title", body: "tour.kpis.body" },
  { route: "#/workspace", targets: [".hybrid-more > summary", ".topbar__menu"], title: "tour.more.title", body: "tour.more.body" },
  { route: "#/documents", targets: [".docs__dropzone", "#document-file"], title: "tour.upload.title", body: "tour.upload.body" },
  { route: "#/documents", targets: ["#hybrid-inventory", ".docs__metrics"], title: "tour.inventory.title", body: "tour.inventory.body" },
  { route: "#/review", targets: [".rq__colhead", ".rq", "main .panel"], title: "tour.review.title", body: "tour.review.body" },
  { route: "#/products", targets: [".private-proof .btn--primary", "main .panel"], title: "tour.products.title", body: "tour.products.body" },
  { route: "#/problems", targets: [".pr__tiles", ".pr__pages"], title: "tour.problems.title", body: "tour.problems.body" },
  { route: "#/problems", targets: [".pr__panel .pr__file", ".pr__panel"], title: "tour.source.title", body: "tour.source.body" },
  { route: "#/money", targets: [".pr__amount", ".pr__panel", ".pr"], title: "tour.money.title", body: "tour.money.body" },
  { route: "#/passports", targets: [".dpp__lots", ".dpp__progress", ".pr__pages"], title: "tour.passport.title", body: "tour.passport.body" },
  { route: "#/access", targets: [".ba__form", ".ba"], title: "tour.access.title", body: "tour.access.body" },
  { route: "#/workspace", targets: [".topbar .search", ".topbar__menu"], title: "tour.search.title", body: "tour.search.body" },
  { route: "#/workspace", targets: [".lang-toggle", ".tour-start"], title: "tour.language.title", body: "tour.language.body" },
];

/** Event emitted only when the workspace toolbar help control is activated. */
export const TOUR_EVENT = "origin-vault:start-tour";

/** Start the optional tour and identify the launcher to receive focus on close. */
export function startTour(launcher: HTMLButtonElement) {
  window.dispatchEvent(new CustomEvent(TOUR_EVENT, { detail: launcher }));
}
