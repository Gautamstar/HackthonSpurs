import { type MessageKey } from "../i18n/messages";
import type { ComponentType, SVGProps } from "react";
import type { DirectoryCollection } from "../api/evidenceDirectory";
import { AlertIcon, BoxIcon, CheckListIcon, FileIcon, KeyIcon, MoneyIcon, QrIcon, SearchIcon, SettingsIcon } from "./icons";

export type RouteId = DirectoryCollection | "workspace" | "problems" | "money" | "review" | "search" | "passports" | "access" | "users" | "settings";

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
  { id: "results", label: "directory.results", icon: FileIcon },
  { id: "materials", label: "directory.materials", icon: BoxIcon },
  { id: "suppliers", label: "directory.suppliers", icon: CheckListIcon },
  { id: "certificates", label: "directory.certificates", icon: FileIcon },
  { id: "exceptions", label: "directory.exceptions", icon: AlertIcon },
];

/** The sidebar groups the main sections by job: building the evidence, then sharing it. */
export const navGroups: { label: MessageKey; items: NavItem[] }[] = [
  { label: "costLedger.evidence", items: mainNav.slice(0, 4) },
  { label: "hybrid.investigate", items: mainNav.slice(4, 7) },
  { label: "nav.sharing", items: mainNav.slice(7, 9) },
];

/** Order private navigation by evidence work without carrying synthetic fixtures into new tables. */
function businessItems(...ids: RouteId[]) {
  return ids.flatMap(id => mainNav.filter(item => item.id === id));
}

export const businessNavGroups: typeof navGroups = [
  { label: "demoUx.primary", items: businessItems("workspace", "documents", "products", "passports", "exceptions").map(item => ({
    ...item, label: item.id === "workspace" ? "demoUx.dashboard" : item.id === "products" ? "demoUx.products" :
      item.id === "exceptions" ? "demoUx.attention" : item.label,
  })) },
];

export const businessMoreGroups: typeof navGroups = [
  { label: "directory.nav.documents", items: businessItems("results", "certificates", "review") },
  { label: "directory.nav.products", items: businessItems("materials", "suppliers", "money") },
  { label: "hybrid.investigate", items: businessItems("search", "problems", "access") },
];

export const secondaryNav: NavItem[] = [
  { id: "users", label: "users.users", icon: KeyIcon },
  { id: "settings", label: "settings.settings", icon: SettingsIcon },
];

export const allNav = [...mainNav, ...secondaryNav];
