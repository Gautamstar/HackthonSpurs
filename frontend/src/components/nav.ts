import type { ComponentType, SVGProps } from "react";
import { AlertIcon, BoxIcon, CheckListIcon, FileIcon, KeyIcon, QrIcon, SearchIcon, SettingsIcon } from "./icons";

export type RouteId = "problems" | "products" | "review" | "documents" | "search" | "passports" | "access" | "users" | "settings";

export interface NavItem {
  id: RouteId;
  label: string;
  icon: ComponentType<SVGProps<SVGSVGElement> & { size?: number }>;
  /** Small count shown next to the label, e.g. items waiting for review. */
  badge?: number;
}

export const mainNav: NavItem[] = [
  { id: "problems", label: "Open problems", icon: AlertIcon },
  { id: "products", label: "Products", icon: BoxIcon },
  { id: "review", label: "Review queue", icon: CheckListIcon },
  { id: "documents", label: "Documents", icon: FileIcon },
  { id: "search", label: "Search", icon: SearchIcon },
  { id: "passports", label: "Passports", icon: QrIcon },
  { id: "access", label: "Buyer access", icon: KeyIcon },
];

/** The sidebar groups the main sections by job: building the evidence, then sharing it. */
export const navGroups: { label: string; items: NavItem[] }[] = [
  { label: "Evidence", items: mainNav.slice(0, 5) },
  { label: "Sharing", items: mainNav.slice(5) },
];

export const secondaryNav: NavItem[] = [
  { id: "users", label: "Users", icon: KeyIcon },
  { id: "settings", label: "Settings", icon: SettingsIcon },
];

export const allNav = [...mainNav, ...secondaryNav];
