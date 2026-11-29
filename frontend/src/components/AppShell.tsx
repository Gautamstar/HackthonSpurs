import { t as msg } from "../i18n/messages";
import { useEffect, useState, type ReactNode } from "react";
import type { WorkspaceUser } from "../api/auth";
import { Sidebar, type NavBadges } from "./Sidebar";
import { TopBar } from "./TopBar";
import { Tour } from "./Tour";
import type { RouteId } from "./nav";
import "./AppShell.css";

interface AppShellProps {
  active: RouteId;
  badges?: NavBadges;
  user: WorkspaceUser;
  onSignOut: () => Promise<void>;
  signingOut: boolean;
  children: ReactNode;
}

/** Render the top bar and navigation around the active route's children, with the current user and optional count badges. */
export function AppShell({ active, badges, user, onSignOut, signingOut, children }: AppShellProps) {
  const [open, setOpen] = useState(false);

  // Close the mobile drawer with Escape.
  useEffect(() => {
    if (!open) return;
    /** Close the open navigation drawer if the keyboard event is Escape. */
    const menu = document.querySelector<HTMLButtonElement>(".topbar__menu");
    document.querySelector<HTMLAnchorElement>("#sidebar .nav-link[aria-current=page], #sidebar .nav-link")?.focus();
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") { setOpen(false); menu?.focus(); return; }
      if (e.key !== "Tab") return;
      const links = Array.from(document.querySelectorAll<HTMLElement>("#sidebar a[href], #sidebar button:not(:disabled), #sidebar select, #sidebar summary")).filter(el => el.checkVisibility());
      const first = links[0], last = links[links.length - 1];
      if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last?.focus(); }
      if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first?.focus(); }
    };
    const wide = window.matchMedia("(min-width: 861px)");
    const syncWidth = () => { if (wide.matches) setOpen(false); };
    wide.addEventListener("change", syncWidth);
    window.addEventListener("keydown", onKey);
    return () => { window.removeEventListener("keydown", onKey); wide.removeEventListener("change", syncWidth); };
  }, [open]);

  return (
    <div className="shell">
      <a href="#main" className="skip-link" onClick={(e) => { e.preventDefault(); document.getElementById("main")?.focus(); }}>
        {msg("appShell.skipToContent")}
      </a>
      <TopBar sidebarOpen={open} onToggleSidebar={() => { if (open) document.querySelector<HTMLButtonElement>(".topbar__menu")?.focus(); setOpen(!open); }} />
      <div className="shell__body">
        <Sidebar active={active} badges={badges} open={open} user={user} onDismiss={() => { setOpen(false); document.querySelector<HTMLButtonElement>(".topbar__menu")?.focus(); }} onNavigate={() => { if (open) { setOpen(false); requestAnimationFrame(() => document.getElementById("main")?.focus()); } }}
          onSignOut={onSignOut} signingOut={signingOut} />
        {open ? <div className="scrim" onClick={() => { setOpen(false); document.querySelector<HTMLButtonElement>(".topbar__menu")?.focus(); }} aria-hidden="true" /> : null}
        <main inert={open} id="main" className="shell__main" tabIndex={-1}>
          {children}
        </main>
      </div>
      <Tour userId={user.id} />
    </div>
  );
}
