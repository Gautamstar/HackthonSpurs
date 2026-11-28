import { t as msg } from "../i18n/messages";
import { useEffect, useRef } from "react";
import { useLang } from "../i18n";
import { BellIcon, LockIcon, LogoIcon, MenuIcon, SearchIcon } from "./icons";
import { LangToggle } from "./LangToggle";
import { ThemeToggle } from "./ThemeToggle";

interface TopBarProps {
  onToggleSidebar: () => void;
  sidebarOpen: boolean;
}

/** Render branding, the OCR search shortcut and the control for the given sidebar state and toggle action. */
export function TopBar({ onToggleSidebar, sidebarOpen }: TopBarProps) {
  const searchRef = useRef<HTMLAnchorElement>(null);
  const { t } = useLang();

  // "/" focuses the search shortcut unless the person is already typing in a field.
  useEffect(() => {
    /** Focus the search shortcut on an unmodified slash key event outside editable fields. */
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== "/" || e.metaKey || e.ctrlKey || e.altKey) return;
      const t = e.target as HTMLElement | null;
      if (t && (t.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(t.tagName))) return;
      e.preventDefault();
      searchRef.current?.focus();
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  return (
    <header className="topbar">
      <button
        type="button"
        className="icon-btn topbar__menu"
        onClick={onToggleSidebar}
        aria-label={sidebarOpen ? msg("topBar.closeNavigation") : msg("topBar.openNavigation")}
        aria-expanded={sidebarOpen}
        aria-controls="sidebar"
      >
        <MenuIcon />
      </button>

      <a href="#/products" className="brand">
        <LogoIcon size={20} className="brand__mark" />
        <span className="brand__name">Origin Vault</span>
      </a>

      <a href="#/documents" className="search" ref={searchRef} aria-keyshortcuts="/">
        <SearchIcon size={15} className="search__icon" />
        <input
          ref={searchRef}
          id="global-search"
          type="search"
          placeholder={t("topbar.searchPlaceholder")}
          aria-keyshortcuts="/"
        />
        <kbd className="search__key" aria-hidden="true">
          /
        </kbd>
      </form>

      <div className="topbar__right">
        <span className="vault-status" title={msg("topBar.filesStayInStorageTheCompanyControls")}>
          <LockIcon size={14} />
          <span className="vault-status__text">{t("topbar.localVault")}</span>
        </span>
        <LangToggle />
        <ThemeToggle />
        <button type="button" className="icon-btn" aria-label={msg("topBar.notifications")}>
          <BellIcon />
        </button>
      </div>
    </header>
  );
}
