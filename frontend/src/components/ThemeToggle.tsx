import { t as msg } from "../i18n/messages";
import { updateSettings, useResolvedTheme } from "../data/settings";
import { MoonIcon, SunIcon } from "./icons";

/** Quick light and dark switch. Settings, Appearance also offers "Match my system". */
export function ThemeToggle() {
  const theme = useResolvedTheme();
  const next = theme === "dark" ? "light" : "dark";
  const label = next === "light" ? msg("appearanceSettings.light") : msg("appearanceSettings.dark");
  return (
    <button
      type="button"
      className="icon-btn"
      aria-label={msg("themeToggle.switchToTheme", label.toLowerCase())}
      title={msg("themeToggle.switchToTheme", label.toLowerCase())}
      onClick={() => updateSettings({ theme: next }, msg("appearanceSettings.themeSetTo", label.toLowerCase()))}
    >
      {theme === "dark" ? <SunIcon /> : <MoonIcon />}
    </button>
  );
}
