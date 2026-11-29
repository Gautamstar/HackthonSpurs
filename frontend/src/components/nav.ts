import { type MessageKey } from "../i18n/messages";
import type { ComponentType, SVGProps } from "react";
import { AlertIcon, BoxIcon, CheckListIcon, FileIcon, KeyIcon, MoneyIcon, QrIcon, SearchIcon, SettingsIcon } from "./icons";

export type RouteId = "workspace" | "problems" | "money" | "products" | "review" | "documents" | "search" | "passports" | "access" | "users" | "settings";

export interface NavItem {
  id: RouteId;
  label: MessageKey;
  icon: ComponentType<SVGProps<SVGSVGElement> & { size?: number }>;
  /** Small count shown next to the label, e.g. items waiting for review. */
  badge?: number;
}

export const mainNav: NavItem[] = [
  { id: "workspace", label: "hybrid.workspace", icon: BoxIcon },
  { id: "products", label: "productEvidence.products", icon: BoxIcon },
  { id: "documents", label: "documents.documents", icon: FileIcon },
  { id: "review", label: "reviewQueue.reviewQueue", icon: CheckListIcon },
  { id: "problems", label: "intake.openProblems", icon: AlertIcon },
  { id: "money", label: "money.title", icon: MoneyIcon },
  { id: "search", label: "documentsSearch.search", icon: SearchIcon },
  { id: "passports", label: "nav.passports", icon: QrIcon },
  { id: "access", label: "buyerAccess.buyerAccess", icon: KeyIcon },
];

/** The sidebar groups the main sections by job: building the evidence, then sharing it. */
export const navGroups: { label: MessageKey; items: NavItem[] }[] = [
  { label: "costLedger.evidence", items: mainNav.slice(0, 4) },
  { label: "hybrid.investigate", items: mainNav.slice(4, 7) },
  { label: "nav.sharing", items: mainNav.slice(7) },
];

export const secondaryNav: NavItem[] = [
  { id: "users", label: "users.users", icon: KeyIcon },
  { id: "settings", label: "settings.settings", icon: SettingsIcon },
];

export const allNav = [...mainNav, ...secondaryNav];
