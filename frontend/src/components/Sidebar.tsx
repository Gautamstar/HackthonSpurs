import { useLang, type MessageKey } from "../i18n";
import type { NavItem, RouteId } from "./nav";
import { navGroups, secondaryNav } from "./nav";
import { UserCard, type CurrentUser } from "./UserCard";

/** Live counts shown next to a section, e.g. values waiting for review. */
export type NavBadges = Partial<Record<RouteId, number>>;

interface SidebarProps {
  active: RouteId;
  badges?: NavBadges;
  open: boolean;
  user: CurrentUser;
  onNavigate: () => void;
}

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
  const { t } = useLang();
  return (
    <ul className="nav-list">
      {items.map(({ id, label, icon: Icon, badge: fixed }) => {
        const badge = badges?.[id] ?? fixed;
        const translated = t(`nav.${id}` as MessageKey) || label;
        return (
        <li key={id}>
          <a
            href={`#/${id}`}
            className="nav-link"
            aria-current={active === id ? "page" : undefined}
            onClick={onNavigate}
          >
            <Icon size={18} />
            <span className="nav-link__label">{translated}</span>
            {badge ? (
              <span className="nav-link__badge">
                {badge}
                <span className="visually-hidden"> waiting</span>
              </span>
            ) : null}
          </a>
        </li>
        );
      })}
    </ul>
  );
}

export function Sidebar({ active, badges, open, user, onNavigate }: SidebarProps) {
  const { t } = useLang();
  return (
    <aside id="sidebar" className={`sidebar${open ? " sidebar--open" : ""}`} aria-label="Sections">
      <nav className="sidebar__nav" aria-label="Main">
        {navGroups.map((g) => (
          <div key={g.label} className="nav-group">
            <div className="nav-group__label" id={`nav-${g.label}`}>
              {t(`nav.group.${g.label}` as MessageKey) || g.label}
            </div>
            <div aria-labelledby={`nav-${g.label}`} role="group">
              <NavLinks items={g.items} active={active} badges={badges} onNavigate={onNavigate} />
            </div>
          </div>
        ))}
      </nav>
      <div className="sidebar__bottom">
        <nav aria-label="Secondary">
          <NavLinks items={secondaryNav} active={active} onNavigate={onNavigate} />
        </nav>
        <UserCard user={user} />
      </div>
    </aside>
  );
}
