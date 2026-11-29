import { t as msg } from "../i18n/messages";
import type { WorkspaceUser } from "../api/auth";
import { apiMode } from "../api/client";
import type { NavItem, RouteId } from "./nav";
import { businessMoreGroups, businessNavGroups, navGroups, secondaryNav } from "./nav";
import { UserCard } from "./UserCard";

/** Live counts shown next to a section, e.g. values waiting for review. */
export type NavBadges = Partial<Record<RouteId, number>>;

interface SidebarProps {
  active: RouteId;
  badges?: NavBadges;
  open: boolean;
  user: WorkspaceUser;
  onDismiss: () => void;
  onNavigate: () => void;
  onSignOut: () => Promise<void>;
  signingOut: boolean;
}

/** Render the given navigation items with active route, optional count badges, and the action to run after navigation. */
function NavLinks({
  items,
  active,
  badges,
  onNavigate,
}: {
  items: NavItem[];
  active: RouteId;
  badges?: NavBadges;
  onNavigate: () => void;
}) {
  return (
    <ul className="nav-list">
      {items.map(({ id, label, icon: Icon, badge: fixed }) => {
        const badge = badges?.[id] ?? fixed;
        return (
          <li key={id}>
            <a
              href={`#/${id}`}
              className="nav-link"
              aria-current={active === id ? "page" : undefined}
              onClick={onNavigate}
            >
              <Icon size={18} />
              <span className="nav-link__label">{msg(label)}</span>
              {badge ? (
                <span className="nav-link__badge">
                  {badge}
                  <span className="visually-hidden"> {msg("sidebar.waiting")}</span>
                </span>
              ) : null}
            </a>
          </li>
        );
      })}
    </ul>
  );
}

/** Show navigation and the current user; use the active route, badge counts and drawer state to render it, then invoke the navigation callback. */
export function Sidebar({ active, badges, open, user, onDismiss, onNavigate, onSignOut, signingOut }: SidebarProps) {
  const primary = apiMode === "http" ? businessNavGroups : navGroups.slice(0, 1);
  const more = !primary.some(g => g.items.some(item => item.id === active));
  const group = (g: typeof navGroups[number]) => (
    <div key={g.label} className="nav-group">
      <div className="nav-group__label" id={`nav-${g.label}`}>
        {msg(g.label)}
      </div>
      <div aria-labelledby={`nav-${g.label}`} role="group">
        <NavLinks items={g.items} active={active} badges={badges} onNavigate={onNavigate} />
      </div>
    </div>
  );
  return (
    <aside id="sidebar" role={open ? "dialog" : undefined} aria-modal={open || undefined} className={`sidebar${open ? " sidebar--open" : ""}`} aria-label={msg("sidebar.sections")}>
      {open && <button className="btn sidebar-close" onClick={onDismiss}>
        {msg("topBar.closeNavigation")}</button>}
      <nav className="sidebar__nav" aria-label={msg("sidebar.main")}>
        {primary.map(group)}
        <details className="hybrid-more" key={String(more)} open={more || undefined}>
          <summary>{msg("hybrid.moreTools")}</summary>
          {(apiMode === "http" ? businessMoreGroups : navGroups.slice(1)).map(group)}
          <NavLinks items={secondaryNav.filter((item) => item.id !== "users" || user.role === "admin")}
            active={active} onNavigate={onNavigate} />
        </details>
      </nav>
      <div className="sidebar__bottom">
        <UserCard user={user} onSignOut={onSignOut} signingOut={signingOut} />
      </div>
    </aside>
  );
}
